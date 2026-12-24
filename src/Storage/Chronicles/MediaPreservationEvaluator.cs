using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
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
		public static ValueTask<MediaPreservationReport> EvaluateAsync(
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
			return EvaluateAsync(
				chronicle,
				vault,
				historyBookmark,
				destructionBookmark,
				destructionEvidenceFresh,
				managedCopies,
				pendingWork,
				null,
				cancellationToken
			);
		}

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
		/// <param name="hook">Optional barrier invoked after B and D are captured.</param>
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
			IMediaPreservationHook? hook,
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
			await ValidateBookmarkAsync(
				chronicle,
				historyBookmark,
				"B",
				cancellationToken
			).ConfigureAwait(false);

			ChronicleBookmark destructionBoundary;
			if(destructionBookmark != null)
			{
				await ValidateBookmarkAsync(
					chronicle,
					destructionBookmark,
					"D",
					cancellationToken
				).ConfigureAwait(false);
				destructionBoundary = destructionBookmark;
			}
			else
			{
				destructionBoundary = await chronicle.GetTailBookmarkAsync(
					cancellationToken
				).ConfigureAwait(false);
			}

			if(destructionBoundary.BitOffset < historyBookmark.BitOffset)
			{
				throw new ChronicleInvalidBookmarkException(
					"Destruction boundary D cannot precede historical boundary B."
				);
			}

			if(hook != null)
			{
				await hook.AfterBoundariesCapturedAsync(
					historyBookmark,
					destructionBoundary,
					cancellationToken
				).ConfigureAwait(false);
			}

			ChronicleHistory.ChronicleReplayResult replay =
				await ReplayCoveringAsync(
					chronicle,
					historyBookmark.BitOffset,
					destructionBoundary.BitOffset,
					cancellationToken
				).ConfigureAwait(false);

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
				if(!managedCopies[i].IsOnline || managedCopies[i].Vault == null)
					unresolved.Add(managedCopies[i]);
			}

			List<MediaResourceFinding> findings = new List<MediaResourceFinding>();
			HashSet<Guid> reportedResources = new HashSet<Guid>();
			IReadOnlyList<MediaResourceState> resourcesAtB = atB.GetResources();
			for(int i = 0; i < resourcesAtB.Count; ++i)
			{
				MediaResourceState historical = resourcesAtB[i];
				if(!historical.HasRetentionClaim || historical.ContentId == null)
					continue;

				AddClaimFinding(
					findings,
					reportedResources,
					historical,
					atD,
					vault,
					pendingWork,
					destructionEvidenceFresh,
					false
				);
			}

			IReadOnlyList<MediaResourceState> resourcesAtD = atD.GetResources();
			for(int i = 0; i < resourcesAtD.Count; ++i)
			{
				MediaResourceState destroyed = resourcesAtD[i];
				if(destroyed.Phase != MediaResourcePhase.Destroyed || destroyed.ContentId == null)
					continue;
				if(reportedResources.Contains(destroyed.ResourceId))
					continue;

				AddDestroyedFinding(
					findings,
					reportedResources,
					destroyed,
					atD,
					vault,
					pendingWork,
					destructionEvidenceFresh,
					false,
					"Destroy through D ended this resource claim before or at B."
				);
			}

			InspectManagedCopies(
				findings,
				managedCopies,
				unresolved,
				pendingWork,
				atD
			);

			// CompleteRemovalClaimed means every unshared removal obligation is met.
			// A destroyed resource may still share a Code with a live claim; those
			// bytes are intentionally retained, so HonorRemoval stays true for
			// MayExpose while CompleteRemovalClaimed can still become true.
			bool completeRemoval = unresolved.Count == 0 && destructionEvidenceFresh;
			if(completeRemoval)
			{
				for(int i = 0; i < findings.Count; ++i)
				{
					if(!findings[i].HonorRemoval || findings[i].ContentId == null)
						continue;
					if(atD.HasClaim(findings[i].ContentId!))
						continue;
					if(findings[i].Diagnosis != MediaContentDiagnosis.IntentionallyDestroyed)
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
		private static void InspectManagedCopies(
			List<MediaResourceFinding> findings,
			IReadOnlyList<MediaManagedCopy> managedCopies,
			List<MediaManagedCopy> unresolved,
			MediaPendingWork? pendingWork,
			MediaClaimLedger atD
		)
		{
			for(int findingIndex = 0; findingIndex < findings.Count; ++findingIndex)
			{
				MediaResourceFinding finding = findings[findingIndex];
				if(!finding.HonorRemoval || finding.ContentId == null)
					continue;
				if(atD.HasClaim(finding.ContentId))
					continue;

				MediaContentDiagnosis copyDiagnosis = finding.Diagnosis;
				for(int copyIndex = 0; copyIndex < managedCopies.Count; ++copyIndex)
				{
					MediaManagedCopy copy = managedCopies[copyIndex];
					if(!copy.IsOnline || copy.Vault == null)
					{
						if(copyDiagnosis == MediaContentDiagnosis.IntentionallyDestroyed)
							copyDiagnosis = MediaContentDiagnosis.UnresolvedCopy;
						continue;
					}

					MediaContentDiagnosis inspected = InspectCopyVault(
						copy.Vault,
						finding.ContentId,
						pendingWork
					);
					if(inspected == MediaContentDiagnosis.VaultUnavailable)
					{
						if(!ContainsCopy(unresolved, copy.CopyId))
							unresolved.Add(copy);
						copyDiagnosis = MediaContentDiagnosis.UnresolvedCopy;
					}
					else if(inspected == MediaContentDiagnosis.OutstandingRemovalObligation)
					{
						copyDiagnosis = MediaContentDiagnosis.OutstandingRemovalObligation;
					}
					else if(
						inspected != MediaContentDiagnosis.IntentionallyDestroyed
						&& copyDiagnosis == MediaContentDiagnosis.IntentionallyDestroyed
					)
					{
						copyDiagnosis = inspected;
					}
				}

				if(copyDiagnosis != finding.Diagnosis)
				{
					findings[findingIndex] = new MediaResourceFinding(
						finding.ResourceId,
						finding.ContentId,
						copyDiagnosis,
						finding.HonorRemoval,
						finding.Detail
					);
				}
			}
		}

		private static MediaContentDiagnosis InspectCopyVault(
			VaultStore vault,
			Multihash contentId,
			MediaPendingWork? pendingWork
		)
		{
			if(pendingWork != null && pendingWork.Protects(contentId))
				return MediaContentDiagnosis.PendingDeposit;

			try
			{
				if(!vault.Exists(contentId))
					return MediaContentDiagnosis.IntentionallyDestroyed;

				bool verified = vault.Verify(contentId);
				if(!verified)
					return MediaContentDiagnosis.Damaged;

				return MediaContentDiagnosis.OutstandingRemovalObligation;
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

		private static bool ContainsCopy(
			List<MediaManagedCopy> copies,
			Guid copyId
		)
		{
			for(int i = 0; i < copies.Count; ++i)
			{
				if(copies[i].CopyId == copyId)
					return true;
			}

			return false;
		}

		private static void AddClaimFinding(
			List<MediaResourceFinding> findings,
			HashSet<Guid> reportedResources,
			MediaResourceState historical,
			MediaClaimLedger atD,
			VaultStore vault,
			MediaPendingWork? pendingWork,
			bool destructionEvidenceFresh,
			bool unresolvedCopy
		)
		{
			MediaResourceState? current;
			atD.TryGetResource(historical.ResourceId, out current);
			bool destroyedLater = current != null && current.Phase == MediaResourcePhase.Destroyed;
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
				reportedResources.Add(historical.ResourceId);
				return;
			}

			if(destroyedLater)
			{
				AddDestroyedFinding(
					findings,
					reportedResources,
					historical,
					atD,
					vault,
					pendingWork,
					destructionEvidenceFresh,
					unresolvedCopy,
					"Later Destroy through D ends this resource claim."
				);
				return;
			}

			MediaContentDiagnosis required = DiagnoseRequired(
				vault,
				historical.ContentId!,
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
			reportedResources.Add(historical.ResourceId);
		}

		private static void AddDestroyedFinding(
			List<MediaResourceFinding> findings,
			HashSet<Guid> reportedResources,
			MediaResourceState resource,
			MediaClaimLedger atD,
			VaultStore vault,
			MediaPendingWork? pendingWork,
			bool destructionEvidenceFresh,
			bool unresolvedCopy,
			string detail
		)
		{
			if(!destructionEvidenceFresh)
			{
				findings.Add(
					new MediaResourceFinding(
						resource.ResourceId,
						resource.ContentId,
						MediaContentDiagnosis.StaleOrUnknownDestructionEvidence,
						true,
						"Destruction evidence is stale or unknown."
					)
				);
				reportedResources.Add(resource.ResourceId);
				return;
			}

			bool stillClaimed = resource.ContentId != null && atD.HasClaim(resource.ContentId);
			MediaContentDiagnosis diagnosis;
			if(stillClaimed)
			{
				diagnosis = DiagnoseRequired(
					vault,
					resource.ContentId!,
					resource.BitLength
				);
				detail = "This resource was destroyed, but another resource still claims the Code.";
			}
			else
			{
				diagnosis = DiagnoseUnclaimed(
					vault,
					resource.ContentId!,
					resource.BitLength,
					pendingWork,
					unresolvedCopy
				);
			}

			findings.Add(
				new MediaResourceFinding(
					resource.ResourceId,
					resource.ContentId,
					diagnosis,
					true,
					detail
				)
			);
			reportedResources.Add(resource.ResourceId);
		}

		private static async ValueTask ValidateBookmarkAsync(
			Chronicle chronicle,
			ChronicleBookmark bookmark,
			string boundaryName,
			CancellationToken cancellationToken
		)
		{
			if(bookmark.ChronicleLogId != chronicle.ChronicleLogId)
			{
				throw new ChronicleInvalidBookmarkException(
					"Boundary " + boundaryName + " belongs to a different Chronicle history."
				);
			}

			LogBookmark actual = await chronicle.Log.Integrity.GetBookmarkAsync(
				bookmark.BitOffset,
				cancellationToken
			).ConfigureAwait(false);
			if(!actual.Equals(bookmark.LogBookmark))
			{
				throw new ChronicleInvalidBookmarkException(
					"Boundary " + boundaryName + " checksum does not match this Chronicle prefix."
				);
			}
		}

		private static async ValueTask<ChronicleHistory.ChronicleReplayResult> ReplayCoveringAsync(
			Chronicle chronicle,
			long historyOffset,
			long destructionOffset,
			CancellationToken cancellationToken
		)
		{
			ChronicleHistory.ChronicleReplayResult replay =
				await ChronicleHistory.ReplayCommittedAsync(
					chronicle.Log,
					chronicle.PiedPiper,
					cancellationToken
				).ConfigureAwait(false);
			if(
				ReplayCovers(replay, historyOffset)
				&& ReplayCovers(replay, destructionOffset)
			)
			{
				return replay;
			}

			replay = await ChronicleHistory.ReplayCommittedAsync(
				chronicle.Log,
				chronicle.PiedPiper,
				cancellationToken
			).ConfigureAwait(false);
			if(
				!ReplayCovers(replay, historyOffset)
				|| !ReplayCovers(replay, destructionOffset)
			)
			{
				throw new ChronicleInvalidBookmarkException(
					"The replayed Chronicle prefix does not cover boundaries B and D."
				);
			}

			return replay;
		}

		private static bool ReplayCovers(
			ChronicleHistory.ChronicleReplayResult replay,
			long bitOffset
		)
		{
			if(bitOffset == 0)
				return true;

			for(int i = 0; i < replay.EndOffsets.Count; ++i)
			{
				if(replay.EndOffsets[i] == bitOffset)
					return true;
			}

			return false;
		}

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

				return MediaContentDiagnosis.OutstandingRemovalObligation;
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

	/// <summary>
	/// Optional barrier invoked after preservation boundaries B and D are captured.
	/// </summary>
	internal interface IMediaPreservationHook
	{
		#region methods
		/// <summary>
		/// Called after B and D are captured and before history is replayed.
		/// </summary>
		/// <param name="historyBookmark">Boundary B. Must not be null.</param>
		/// <param name="destructionBookmark">Boundary D. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when evaluation may continue.</returns>
		ValueTask AfterBoundariesCapturedAsync(
			ChronicleBookmark historyBookmark,
			ChronicleBookmark destructionBookmark,
			CancellationToken cancellationToken
		);
		#endregion
	}
}
