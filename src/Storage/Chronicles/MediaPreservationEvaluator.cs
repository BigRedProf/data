using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Evaluates required media at B while honoring later destruction through D.
	/// </summary>
	internal static class MediaPreservationEvaluator
	{
		#region functions
		/// <summary>
		/// Replays history through B, applies destruction through D, and inspects the Vault.
		/// </summary>
		/// <param name="chronicle">The Chronicle. Must not be null.</param>
		/// <param name="vault">The Vault. Must not be null.</param>
		/// <param name="historyBookmark">Boundary B. Must not be null.</param>
		/// <param name="destructionBookmark">Boundary D, or null to use the current tail.</param>
		/// <param name="destructionEvidenceFresh">False when destruction evidence is stale or unknown.</param>
		/// <param name="managedCopies">Managed copies. Must not be null.</param>
		/// <param name="pendingWork">Pending work, or null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The preservation report.</returns>
		public static async ValueTask<MediaPreservationReport> EvaluateAsync(
			Chronicle chronicle,
			VaultStore vault,
			ChronicleBookmark historyBookmark,
			ChronicleBookmark? destructionBookmark,
			bool destructionEvidenceFresh,
			IReadOnlyList<MediaManagedCopy> managedCopies,
			MediaPendingWork? pendingWork,
			CancellationToken cancellationToken = default
		)
		{
			if(chronicle == null)
				throw new ArgumentNullException(nameof(chronicle));
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(historyBookmark == null)
				throw new ArgumentNullException(nameof(historyBookmark));
			if(managedCopies == null)
				throw new ArgumentNullException(nameof(managedCopies));

			ChronicleHistory.EnsurePackRats(chronicle.PiedPiper);
			ChronicleHistory.ChronicleReplayResult replay =
				await ChronicleHistory.ReplayCommittedAsync(
					chronicle.Log,
					chronicle.PiedPiper,
					cancellationToken
				).ConfigureAwait(false);

			ChronicleBookmark tail = await chronicle.GetTailBookmarkAsync(
				cancellationToken
			).ConfigureAwait(false);
			ChronicleBookmark destructionBoundary = destructionBookmark ?? tail;

			MediaClaimLedger atB = ReplayThrough(
				replay,
				chronicle.PiedPiper,
				historyBookmark.BitOffset
			);
			MediaClaimLedger atD = ReplayThrough(
				replay,
				chronicle.PiedPiper,
				destructionBoundary.BitOffset
			);

			List<MediaManagedCopy> unresolved = new List<MediaManagedCopy>();
			for(int i = 0; i < managedCopies.Count; ++i)
			{
				if(!managedCopies[i].IsOnline)
					unresolved.Add(managedCopies[i]);
			}

			List<MediaResourceFinding> findings = new List<MediaResourceFinding>();
			IReadOnlyList<MediaResourceState> resourcesAtB = atB.GetResources();
			for(int i = 0; i < resourcesAtB.Count; ++i)
			{
				MediaResourceState historical = resourcesAtB[i];
				if(!historical.HasRetentionClaim || historical.ContentId == null)
					continue;

				MediaResourceState? current;
				atD.TryGetResource(historical.ResourceId, out current);
				bool destroyedLater = current != null && current.Phase == MediaResourcePhase.Destroyed;
				bool stillClaimed = atD.HasClaim(historical.ContentId);

				if(!destructionEvidenceFresh)
				{
					findings.Add(
						new MediaResourceFinding(
							historical.ResourceId,
							historical.ContentId,
							MediaContentDiagnosis.StaleOrUnknownDestructionEvidence,
							destroyedLater,
							"Destruction evidence is stale or unknown."
						)
					);
					continue;
				}

				if(destroyedLater && !stillClaimed)
				{
					MediaContentDiagnosis removalDiagnosis = DiagnoseUnclaimed(
						vault,
						historical.ContentId,
						historical.BitLength,
						pendingWork,
						unresolved.Count > 0
					);
					findings.Add(
						new MediaResourceFinding(
							historical.ResourceId,
							historical.ContentId,
							removalDiagnosis,
							true,
							"Later Destroy through D ends this resource claim."
						)
					);
					continue;
				}

				if(destroyedLater && stillClaimed)
				{
					MediaContentDiagnosis remaining = DiagnoseRequired(
						vault,
						historical.ContentId,
						historical.BitLength
					);
					findings.Add(
						new MediaResourceFinding(
							historical.ResourceId,
							historical.ContentId,
							remaining,
							true,
							"This resource was destroyed, but another resource still claims the Code."
						)
					);
					continue;
				}

				MediaContentDiagnosis required = DiagnoseRequired(
					vault,
					historical.ContentId,
					historical.BitLength
				);
				findings.Add(
					new MediaResourceFinding(
						historical.ResourceId,
						historical.ContentId,
						required,
						false,
						"The resource still holds a retention claim."
					)
				);
			}

			bool completeRemoval = unresolved.Count == 0 && destructionEvidenceFresh;
			if(completeRemoval)
			{
				for(int i = 0; i < findings.Count; ++i)
				{
					if(
						findings[i].HonorRemoval
						&& findings[i].Diagnosis != MediaContentDiagnosis.IntentionallyDestroyed
					)
					{
						completeRemoval = false;
						break;
					}
				}
			}

			string evidence = "Evaluated destruction through offset "
				+ destructionBoundary.BitOffset
				+ ".";
			return new MediaPreservationReport(
				historyBookmark,
				destructionBoundary,
				evidence,
				findings,
				unresolved,
				completeRemoval
			);
		}

		/// <summary>
		/// Restores a historical view of B after honoring removals through D.
		/// </summary>
		/// <param name="report">The preservation report. Must not be null.</param>
		/// <param name="resourceId">The resource identity.</param>
		/// <returns>True when the resource may be exposed.</returns>
		public static bool MayExpose(
			MediaPreservationReport report,
			Guid resourceId
		)
		{
			if(report == null)
				throw new ArgumentNullException(nameof(report));

			for(int i = 0; i < report.Findings.Count; ++i)
			{
				MediaResourceFinding finding = report.Findings[i];
				if(finding.ResourceId != resourceId)
					continue;

				if(finding.HonorRemoval)
					return false;
				if(finding.Diagnosis != MediaContentDiagnosis.RetainedPresent)
					return false;

				return true;
			}

			return false;
		}
		#endregion

		#region private methods
		private static MediaClaimLedger ReplayThrough(
			ChronicleHistory.ChronicleReplayResult replay,
			IPiedPiper piedPiper,
			long bitOffset
		)
		{
			List<ChronicleTransaction> prefix = new List<ChronicleTransaction>();
			for(int i = 0; i < replay.Transactions.Count; ++i)
			{
				if(replay.EndOffsets[i] > bitOffset)
					break;

				prefix.Add(replay.Transactions[i]);
			}

			return MediaClaimLedger.Replay(prefix, piedPiper);
		}

		private static MediaContentDiagnosis DiagnoseRequired(
			VaultStore vault,
			Multihash contentId,
			long bitLength
		)
		{
			try
			{
				if(!vault.Exists(contentId))
					return MediaContentDiagnosis.MissingRequired;

				bool verified = vault.Verify(contentId);
				if(!verified)
					return MediaContentDiagnosis.Damaged;

				Code retrieved = vault.Retrieve(contentId);
				if(retrieved.Length != bitLength)
					return MediaContentDiagnosis.Damaged;

				return MediaContentDiagnosis.RetainedPresent;
			}
			catch(VaultUnavailableException)
			{
				return MediaContentDiagnosis.VaultUnavailable;
			}
			catch(VaultIntegrityException)
			{
				return MediaContentDiagnosis.Damaged;
			}
			catch(VaultNotFoundException)
			{
				return MediaContentDiagnosis.MissingRequired;
			}
		}

		private static MediaContentDiagnosis DiagnoseUnclaimed(
			VaultStore vault,
			Multihash contentId,
			long bitLength,
			MediaPendingWork? pendingWork,
			bool unresolvedCopy
		)
		{
			if(unresolvedCopy)
				return MediaContentDiagnosis.UnresolvedCopy;

			if(pendingWork != null && pendingWork.Protects(contentId))
				return MediaContentDiagnosis.PendingDeposit;

			try
			{
				if(!vault.Exists(contentId))
					return MediaContentDiagnosis.IntentionallyDestroyed;

				bool verified = vault.Verify(contentId);
				if(!verified)
					return MediaContentDiagnosis.Damaged;

				Code retrieved = vault.Retrieve(contentId);
				if(retrieved.Length != bitLength)
					return MediaContentDiagnosis.Damaged;

				return MediaContentDiagnosis.IntentionallyDestroyed;
			}
			catch(VaultUnavailableException)
			{
				return MediaContentDiagnosis.VaultUnavailable;
			}
			catch(VaultIntegrityException)
			{
				return MediaContentDiagnosis.Damaged;
			}
			catch(VaultNotFoundException)
			{
				return MediaContentDiagnosis.IntentionallyDestroyed;
			}
		}
		#endregion
	}
}
