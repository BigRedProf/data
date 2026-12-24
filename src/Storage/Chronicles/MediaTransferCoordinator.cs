using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Copies a Code between Vaults and reconciles in-flight transfers after Destroy.
	/// </summary>
	internal sealed class MediaTransferCoordinator
	{
		#region fields
		private readonly object _gate;
		private Multihash? _inFlightId;
		private bool _sourceMissing;
		private bool _lateDestinationWrite;
		private bool _unexplainedMiss;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an idle transfer coordinator.
		/// </summary>
		public MediaTransferCoordinator()
		{
			_gate = new object();
			_inFlightId = null;
			_sourceMissing = false;
			_lateDestinationWrite = false;
			_unexplainedMiss = false;
		}
		#endregion

		#region properties
		/// <summary>
		/// True when a transfer is in flight.
		/// </summary>
		public bool HasInFlightTransfer
		{
			get
			{
				lock(_gate)
				{
					return _inFlightId != null;
				}
			}
		}

		/// <summary>
		/// True when the source Code was missing during transfer.
		/// </summary>
		public bool SourceMissing
		{
			get
			{
				lock(_gate)
				{
					return _sourceMissing;
				}
			}
		}

		/// <summary>
		/// True when a destination write completed after the final claim ended.
		/// </summary>
		public bool LateDestinationWrite
		{
			get
			{
				lock(_gate)
				{
					return _lateDestinationWrite;
				}
			}
		}

		/// <summary>
		/// True when a miss had no Destroy evidence and must not be treated as intentional.
		/// </summary>
		public bool UnexplainedMiss
		{
			get
			{
				lock(_gate)
				{
					return _unexplainedMiss;
				}
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Copies <paramref name="contentId"/> from <paramref name="source"/> to <paramref name="destination"/>.
		/// </summary>
		/// <param name="source">The source Vault. Must not be null.</param>
		/// <param name="destination">The destination Vault. Must not be null.</param>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <param name="ledger">The claim ledger. Must not be null.</param>
		/// <returns>The transfer outcome.</returns>
		public MediaTransferOutcome Copy(
			VaultStore source,
			VaultStore destination,
			Multihash contentId,
			MediaClaimLedger ledger
		)
		{
			return Copy(source, destination, contentId, ledger, null);
		}

		/// <summary>
		/// Copies <paramref name="contentId"/> from <paramref name="source"/> to <paramref name="destination"/>.
		/// </summary>
		/// <param name="source">The source Vault. Must not be null.</param>
		/// <param name="destination">The destination Vault. Must not be null.</param>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <param name="ledger">The claim ledger. Must not be null.</param>
		/// <param name="pendingWork">Pending deposits that must not be cleaned up, or null.</param>
		/// <returns>The transfer outcome.</returns>
		public MediaTransferOutcome Copy(
			VaultStore source,
			VaultStore destination,
			Multihash contentId,
			MediaClaimLedger ledger,
			MediaPendingWork? pendingWork
		)
		{
			if(source == null)
				throw new ArgumentNullException(nameof(source));
			if(destination == null)
				throw new ArgumentNullException(nameof(destination));
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));
			if(ledger == null)
				throw new ArgumentNullException(nameof(ledger));

			lock(_gate)
			{
				_inFlightId = contentId;
				_sourceMissing = false;
				_lateDestinationWrite = false;
				_unexplainedMiss = false;
			}

			try
			{
				Code bits;
				try
				{
					bits = source.Retrieve(contentId);
				}
				catch(VaultNotFoundException)
				{
					lock(_gate)
					{
						_sourceMissing = true;
						_unexplainedMiss = ledger.GetDestroyRecords(contentId).Count == 0;
					}

					return MediaTransferOutcome.SourceMissing;
				}

				destination.Deposit(bits, contentId);
				bool claimed = ledger.HasClaim(contentId);
				bool pending = pendingWork != null && pendingWork.Protects(contentId);
				if(!claimed && !pending)
				{
					destination.Destroy(contentId);
					lock(_gate)
					{
						_lateDestinationWrite = true;
					}

					return MediaTransferOutcome.LateDestinationWriteRemoved;
				}

				return MediaTransferOutcome.Copied;
			}
			finally
			{
				lock(_gate)
				{
					_inFlightId = null;
				}
			}
		}

		/// <summary>
		/// Reconciles destination copies after the final claim ends.
		/// </summary>
		/// <param name="destination">The destination Vault. Must not be null.</param>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <param name="ledger">The claim ledger. Must not be null.</param>
		/// <returns>True when an unclaimed destination copy was removed.</returns>
		public bool ReconcileUnclaimedDestination(
			VaultStore destination,
			Multihash contentId,
			MediaClaimLedger ledger
		)
		{
			return ReconcileUnclaimedDestination(
				destination,
				contentId,
				ledger,
				null
			);
		}

		/// <summary>
		/// Reconciles destination copies after the final claim ends.
		/// </summary>
		/// <param name="destination">The destination Vault. Must not be null.</param>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <param name="ledger">The claim ledger. Must not be null.</param>
		/// <param name="pendingWork">Pending deposits that must not be cleaned up, or null.</param>
		/// <returns>True when an unclaimed destination copy was removed.</returns>
		public bool ReconcileUnclaimedDestination(
			VaultStore destination,
			Multihash contentId,
			MediaClaimLedger ledger,
			MediaPendingWork? pendingWork
		)
		{
			if(destination == null)
				throw new ArgumentNullException(nameof(destination));
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));
			if(ledger == null)
				throw new ArgumentNullException(nameof(ledger));

			if(ledger.HasClaim(contentId))
				return false;

			if(pendingWork != null && pendingWork.Protects(contentId))
				return false;

			if(!destination.Exists(contentId))
				return false;

			destination.Destroy(contentId);
			lock(_gate)
			{
				_lateDestinationWrite = true;
			}

			return true;
		}

		/// <summary>
		/// Classifies a missing source. Unexplained loss is never intentional.
		/// </summary>
		/// <param name="ledger">The claim ledger. Must not be null.</param>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <returns>The diagnosis.</returns>
		public static MediaContentDiagnosis ClassifyMissingSource(
			MediaClaimLedger ledger,
			Multihash contentId
		)
		{
			if(ledger == null)
				throw new ArgumentNullException(nameof(ledger));
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));

			if(ledger.HasClaim(contentId))
				return MediaContentDiagnosis.MissingRequired;

			if(ledger.GetDestroyRecords(contentId).Count > 0)
				return MediaContentDiagnosis.IntentionallyDestroyed;

			return MediaContentDiagnosis.MissingRequired;
		}
		#endregion
	}

	/// <summary>
	/// Outcome of one media transfer.
	/// </summary>
	internal enum MediaTransferOutcome
	{
		/// <summary>
		/// The Code was copied and remains claimed.
		/// </summary>
		Copied = 1,

		/// <summary>
		/// The source Code was missing.
		/// </summary>
		SourceMissing = 2,

		/// <summary>
		/// A late destination write was removed because no claim remained.
		/// </summary>
		LateDestinationWriteRemoved = 3
	}
}
