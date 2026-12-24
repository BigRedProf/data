using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Restores required media into an isolated destination Vault without mutating the
	/// source, honoring destruction decisions through D and reporting what was exposed.
	/// </summary>
	internal static class ChronicleIsolatedRestoreCoordinator
	{
		#region functions
		/// <summary>
		/// Evaluates preservation through B/D and copies only exposable required Codes from
		/// <paramref name="sourceVault"/> into <paramref name="destinationVault"/>, verifying
		/// each one in the destination. The source is only read, never modified.
		/// </summary>
		/// <param name="chronicle">The source Chronicle. Must not be null.</param>
		/// <param name="sourceVault">The source Vault. Must not be null.</param>
		/// <param name="destinationVault">The isolated destination Vault. Must not be null.</param>
		/// <param name="historyBookmark">Boundary B. Must not be null.</param>
		/// <param name="destructionBookmark">Boundary D, or null to use the current tail.</param>
		/// <param name="destructionEvidenceFresh">False when destruction evidence is stale or unknown.</param>
		/// <param name="managedCopies">Managed copies consulted for offline removal evidence. Must not be null.</param>
		/// <param name="pendingWork">Pending work, or null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The restore result.</returns>
		public static async ValueTask<ChronicleIsolatedRestoreResult> RestoreAsync(
			Chronicle chronicle,
			VaultStore sourceVault,
			VaultStore destinationVault,
			ChronicleBookmark historyBookmark,
			ChronicleBookmark? destructionBookmark,
			bool destructionEvidenceFresh,
			IReadOnlyList<MediaManagedCopy> managedCopies,
			MediaPendingWork? pendingWork,
			CancellationToken cancellationToken = default
		)
		{
			if(destinationVault == null)
				throw new ArgumentNullException(nameof(destinationVault));

			MediaPreservationReport report = await MediaPreservationEvaluator.EvaluateAsync(
				chronicle,
				sourceVault,
				historyBookmark,
				destructionBookmark,
				destructionEvidenceFresh,
				managedCopies,
				pendingWork,
				cancellationToken
			).ConfigureAwait(false);

			List<Guid> exposed = new List<Guid>();
			List<Guid> suppressed = new List<Guid>();
			List<Guid> unresolved = new List<Guid>();

			for(int i = 0; i < report.Findings.Count; ++i)
			{
				MediaResourceFinding finding = report.Findings[i];
				if(finding.ContentId == null)
					continue;

				bool mayExpose = MediaPreservationEvaluator.MayExpose(report, finding.ResourceId);
				if(!mayExpose)
				{
					if(finding.HonorRemoval)
						suppressed.Add(finding.ResourceId);
					else
						unresolved.Add(finding.ResourceId);

					continue;
				}

				Code bits = sourceVault.Retrieve(finding.ContentId);
				destinationVault.Deposit(bits, finding.ContentId);
				if(!destinationVault.Verify(finding.ContentId))
				{
					throw new ChronicleHistoryException(
						"Restored content for resource '" + finding.ResourceId + "' failed verification."
					);
				}

				exposed.Add(finding.ResourceId);
			}

			return new ChronicleIsolatedRestoreResult(report, exposed, suppressed, unresolved);
		}
		#endregion
	}

	/// <summary>
	/// Result of one isolated restore pass.
	/// </summary>
	internal sealed class ChronicleIsolatedRestoreResult
	{
		#region constructors
		/// <summary>
		/// Creates an isolated restore result.
		/// </summary>
		/// <param name="report">The preservation report this restore was based on. Must not be null.</param>
		/// <param name="exposedResourceIds">Resources restored into the destination and verified. Must not be null.</param>
		/// <param name="suppressedResourceIds">Resources withheld because a later Destroy must be honored. Must not be null.</param>
		/// <param name="unresolvedResourceIds">Resources withheld for another reason, for example missing or damaged content. Must not be null.</param>
		public ChronicleIsolatedRestoreResult(
			MediaPreservationReport report,
			IReadOnlyList<Guid> exposedResourceIds,
			IReadOnlyList<Guid> suppressedResourceIds,
			IReadOnlyList<Guid> unresolvedResourceIds
		)
		{
			if(report == null)
				throw new ArgumentNullException(nameof(report));
			if(exposedResourceIds == null)
				throw new ArgumentNullException(nameof(exposedResourceIds));
			if(suppressedResourceIds == null)
				throw new ArgumentNullException(nameof(suppressedResourceIds));
			if(unresolvedResourceIds == null)
				throw new ArgumentNullException(nameof(unresolvedResourceIds));

			Report = report;
			ExposedResourceIds = exposedResourceIds;
			SuppressedResourceIds = suppressedResourceIds;
			UnresolvedResourceIds = unresolvedResourceIds;
		}
		#endregion

		#region properties
		/// <summary>
		/// The preservation report this restore was based on.
		/// </summary>
		public MediaPreservationReport Report
		{
			get;
		}

		/// <summary>
		/// Resources whose content was restored into the destination and verified.
		/// </summary>
		public IReadOnlyList<Guid> ExposedResourceIds
		{
			get;
		}

		/// <summary>
		/// Resources withheld because a later Destroy through D must be honored.
		/// </summary>
		public IReadOnlyList<Guid> SuppressedResourceIds
		{
			get;
		}

		/// <summary>
		/// Resources withheld for another reason, for example missing or damaged content,
		/// a pending deposit, or an unresolved copy.
		/// </summary>
		public IReadOnlyList<Guid> UnresolvedResourceIds
		{
			get;
		}
		#endregion
	}
}
