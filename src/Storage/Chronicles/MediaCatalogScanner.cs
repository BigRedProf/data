using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Classifies Vault catalog entries against claims and pending work.
	/// </summary>
	internal static class MediaCatalogScanner
	{
		#region functions
		/// <summary>
		/// Scans the Vault catalog. Pending deposits are never classified as orphans.
		/// </summary>
		/// <param name="vault">The Vault. Must not be null.</param>
		/// <param name="ledger">The claim ledger. Must not be null.</param>
		/// <param name="pendingWork">The pending-work ledger. Must not be null.</param>
		/// <returns>Catalog classifications.</returns>
		public static IReadOnlyList<MediaCatalogEntry> Scan(
			VaultStore vault,
			MediaClaimLedger ledger,
			MediaPendingWork pendingWork
		)
		{
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(ledger == null)
				throw new ArgumentNullException(nameof(ledger));
			if(pendingWork == null)
				throw new ArgumentNullException(nameof(pendingWork));

			List<MediaCatalogEntry> entries = new List<MediaCatalogEntry>();
			foreach(Multihash id in vault.Enumerate())
			{
				MediaContentDiagnosis diagnosis;
				if(pendingWork.Protects(id))
					diagnosis = MediaContentDiagnosis.PendingDeposit;
				else if(ledger.HasClaim(id))
					diagnosis = MediaContentDiagnosis.RetainedPresent;
				else if(ledger.GetDestroyRecords(id).Count > 0)
					diagnosis = MediaContentDiagnosis.OutstandingRemovalObligation;
				else
					diagnosis = MediaContentDiagnosis.StaleOrUnknownDestructionEvidence;

				entries.Add(new MediaCatalogEntry(id, diagnosis));
			}

			return entries;
		}

		/// <summary>
		/// Returns true when a naive scan would be unsafe because pending work remains.
		/// </summary>
		/// <param name="pendingWork">The pending-work ledger. Must not be null.</param>
		/// <returns>True when pending work must be reconciled first.</returns>
		public static bool RequiresPendingReconciliation(MediaPendingWork pendingWork)
		{
			if(pendingWork == null)
				throw new ArgumentNullException(nameof(pendingWork));

			return pendingWork.Snapshot().Count > 0;
		}
		#endregion
	}

	/// <summary>
	/// One catalog classification.
	/// </summary>
	internal sealed class MediaCatalogEntry
	{
		#region constructors
		/// <summary>
		/// Creates a catalog entry.
		/// </summary>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <param name="diagnosis">The diagnosis.</param>
		public MediaCatalogEntry(
			Multihash contentId,
			MediaContentDiagnosis diagnosis
		)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));
			ContentId = contentId;
			Diagnosis = diagnosis;
		}
		#endregion

		#region properties
		/// <summary>
		/// The content identity.
		/// </summary>
		public Multihash ContentId
		{
			get;
		}

		/// <summary>
		/// The diagnosis.
		/// </summary>
		public MediaContentDiagnosis Diagnosis
		{
			get;
		}
		#endregion
	}
}
