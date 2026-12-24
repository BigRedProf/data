using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Replays MediaResourceHistory and tracks per-resource claims on shared Codes.
	/// </summary>
	internal sealed class MediaClaimLedger
	{
		#region fields
		private readonly Dictionary<Guid, MediaResourceState> _resources;
		private readonly List<MediaResourceRecord> _history;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty ledger.
		/// </summary>
		public MediaClaimLedger()
		{
			_resources = new Dictionary<Guid, MediaResourceState>();
			_history = new List<MediaResourceRecord>();
		}

		private MediaClaimLedger(
			Dictionary<Guid, MediaResourceState> resources,
			List<MediaResourceRecord> history
		)
		{
			_resources = resources;
			_history = history;
		}
		#endregion

		#region properties
		/// <summary>
		/// The number of known resource identities.
		/// </summary>
		public int ResourceCount
		{
			get
			{
				return _resources.Count;
			}
		}

		/// <summary>
		/// The applied lifecycle records in order.
		/// </summary>
		public IReadOnlyList<MediaResourceRecord> History
		{
			get
			{
				return _history;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Applies one lifecycle record, rejecting illegal transitions.
		/// </summary>
		/// <param name="record">The record. Must not be null.</param>
		public void Apply(MediaResourceRecord record)
		{
			if(record == null)
				throw new ArgumentNullException(nameof(record));

			MediaResourceState? existing;
			_resources.TryGetValue(record.ResourceId, out existing);

			if(record.Kind == MediaLifecycleKind.Plan)
			{
				ApplyPlan(record, existing);
			}
			else if(record.Kind == MediaLifecycleKind.Record)
			{
				ApplyRecord(record, existing);
			}
			else if(record.Kind == MediaLifecycleKind.Create)
			{
				ApplyCreate(record, existing);
			}
			else if(record.Kind == MediaLifecycleKind.Delete)
			{
				ApplyDelete(record, existing);
			}
			else if(record.Kind == MediaLifecycleKind.Destroy)
			{
				ApplyDestroy(record, existing);
			}
			else
			{
				throw new ChronicleMediaException(
					"The media lifecycle kind is not recognized."
				);
			}

			_history.Add(record);
		}

		/// <summary>
		/// Returns true when <paramref name="resourceId"/> is known.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="state">The state when found.</param>
		/// <returns>True when the resource is known.</returns>
		public bool TryGetResource(
			Guid resourceId,
			out MediaResourceState state
		)
		{
			MediaResourceState? found;
			if(_resources.TryGetValue(resourceId, out found) && found != null)
			{
				state = found;
				return true;
			}

			state = null!;
			return false;
		}

		/// <summary>
		/// Returns the required resource state or throws.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <returns>The state.</returns>
		public MediaResourceState GetRequiredResource(Guid resourceId)
		{
			MediaResourceState state;
			if(!TryGetResource(resourceId, out state))
			{
				throw new ChronicleMediaException(
					"The media resource identity is unknown."
				);
			}

			return state;
		}

		/// <summary>
		/// Counts distinct resource IDs that still claim <paramref name="contentId"/>.
		/// </summary>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <returns>The remaining claim count.</returns>
		public int CountClaims(Multihash contentId)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));

			int count = 0;
			foreach(KeyValuePair<Guid, MediaResourceState> pair in _resources)
			{
				MediaResourceState state = pair.Value;
				if(
					state.HasRetentionClaim
					&& state.ContentId != null
					&& state.ContentId.Equals(contentId)
				)
				{
					count++;
				}
			}

			return count;
		}

		/// <summary>
		/// Returns true when any remaining resource still claims <paramref name="contentId"/>.
		/// </summary>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <returns>True when a claim remains.</returns>
		public bool HasClaim(Multihash contentId)
		{
			return CountClaims(contentId) > 0;
		}

		/// <summary>
		/// Returns every resource that currently holds a retention claim.
		/// </summary>
		/// <returns>The claimed resources.</returns>
		public IReadOnlyList<MediaResourceState> GetClaimedResources()
		{
			List<MediaResourceState> claimed = new List<MediaResourceState>();
			foreach(KeyValuePair<Guid, MediaResourceState> pair in _resources)
			{
				if(pair.Value.HasRetentionClaim)
					claimed.Add(pair.Value);
			}

			return claimed;
		}

		/// <summary>
		/// Returns every known resource.
		/// </summary>
		/// <returns>The resources.</returns>
		public IReadOnlyList<MediaResourceState> GetResources()
		{
			List<MediaResourceState> resources = new List<MediaResourceState>();
			foreach(KeyValuePair<Guid, MediaResourceState> pair in _resources)
				resources.Add(pair.Value);

			return resources;
		}

		/// <summary>
		/// Returns Destroy records that ended a claim on <paramref name="contentId"/>.
		/// </summary>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <returns>The matching Destroy records.</returns>
		public IReadOnlyList<MediaResourceRecord> GetDestroyRecords(Multihash contentId)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));

			List<MediaResourceRecord> destroys = new List<MediaResourceRecord>();
			Dictionary<Guid, Multihash> contentByResource = new Dictionary<Guid, Multihash>();
			for(int i = 0; i < _history.Count; ++i)
			{
				MediaResourceRecord record = _history[i];
				if(record.Kind == MediaLifecycleKind.Record && record.ContentId != null)
					contentByResource[record.ResourceId] = record.ContentId;

				if(record.Kind != MediaLifecycleKind.Destroy)
					continue;

				Multihash? recorded;
				if(
					contentByResource.TryGetValue(record.ResourceId, out recorded)
					&& recorded != null
					&& recorded.Equals(contentId)
				)
				{
					destroys.Add(record);
				}
			}

			return destroys;
		}

		/// <summary>
		/// Copies this ledger.
		/// </summary>
		/// <returns>An independent copy.</returns>
		public MediaClaimLedger Clone()
		{
			Dictionary<Guid, MediaResourceState> resources =
				new Dictionary<Guid, MediaResourceState>();
			foreach(KeyValuePair<Guid, MediaResourceState> pair in _resources)
				resources.Add(pair.Key, pair.Value.Clone());

			List<MediaResourceRecord> history = new List<MediaResourceRecord>();
			for(int i = 0; i < _history.Count; ++i)
				history.Add(_history[i]);

			return new MediaClaimLedger(resources, history);
		}

		/// <summary>
		/// Replays MediaResourceHistory entries from committed transactions.
		/// </summary>
		/// <param name="transactions">The committed transactions. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <returns>The replayed ledger.</returns>
		public static MediaClaimLedger Replay(
			IReadOnlyList<ChronicleTransaction> transactions,
			IPiedPiper piedPiper
		)
		{
			if(transactions == null)
				throw new ArgumentNullException(nameof(transactions));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));

			ChronicleHistory.EnsurePackRats(piedPiper);
			PackRat<MediaResourceRecord> packRat =
				piedPiper.GetPackRat<MediaResourceRecord>(
					ChronicleConstants.MediaResourceRecordSchemaId
				);
			MediaClaimLedger ledger = new MediaClaimLedger();
			for(int i = 0; i < transactions.Count; ++i)
			{
				ChronicleTransaction transaction = transactions[i];
				ApplyTransaction(ledger, transaction, packRat);
			}

			return ledger;
		}

		/// <summary>
		/// Applies MediaResourceHistory entries from one transaction.
		/// </summary>
		/// <param name="ledger">The ledger. Must not be null.</param>
		/// <param name="transaction">The transaction. Must not be null.</param>
		/// <param name="packRat">The media PackRat. Must not be null.</param>
		public static void ApplyTransaction(
			MediaClaimLedger ledger,
			ChronicleTransaction transaction,
			PackRat<MediaResourceRecord> packRat
		)
		{
			if(ledger == null)
				throw new ArgumentNullException(nameof(ledger));
			if(transaction == null)
				throw new ArgumentNullException(nameof(transaction));
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));

			for(int i = 0; i < transaction.Entries.Count; ++i)
			{
				ChronicleEntry entry = transaction.Entries[i];
				if(
					entry.StoryId == null
					|| !entry.StoryId.Equals(ChronicleConstants.MediaResourceHistoryId)
				)
				{
					continue;
				}

				MediaResourceRecord record;
				try
				{
					record = ChronicleBitCodec.UnpackModel(packRat, entry.Scribble);
				}
				catch(Exception exception)
				{
					throw new ChronicleHistoryException(
						"A MediaResourceHistory scribble could not be decoded.",
						exception
					);
				}

				try
				{
					ledger.Apply(record);
				}
				catch(ChronicleMediaException exception)
				{
					throw new ChronicleHistoryException(
						"Committed MediaResourceHistory violated a lifecycle invariant.",
						exception
					);
				}
			}
		}
		#endregion

		#region private methods
		private void ApplyPlan(
			MediaResourceRecord record,
			MediaResourceState? existing
		)
		{
			if(existing != null)
			{
				throw new ChronicleMediaException(
					"Plan cannot reuse an existing media resource identity."
				);
			}

			_resources.Add(
				record.ResourceId,
				new MediaResourceState(
					record.ResourceId,
					MediaResourcePhase.Planned,
					record.ContentId,
					record.BitLength,
					false,
					false,
					null,
					record.Evidence
				)
			);
		}

		private void ApplyRecord(
			MediaResourceRecord record,
			MediaResourceState? existing
		)
		{
			if(record.ContentId == null || record.BitLength < 0)
			{
				throw new ChronicleMediaException(
					"Record requires a content identity and exact bit length."
				);
			}

			if(existing != null && existing.Phase != MediaResourcePhase.Planned)
			{
				throw new ChronicleMediaException(
					"Record requires an unused or planned media resource identity."
				);
			}

			if(
				existing != null
				&& existing.ContentId != null
				&& !existing.ContentId.Equals(record.ContentId)
			)
			{
				throw new ChronicleMediaException(
					"Record content identity does not match the planned identity."
				);
			}

			if(
				existing != null
				&& existing.BitLength >= 0
				&& existing.BitLength != record.BitLength
			)
			{
				throw new ChronicleMediaException(
					"Record bit length does not match the planned length."
				);
			}

			_resources[record.ResourceId] = new MediaResourceState(
				record.ResourceId,
				MediaResourcePhase.Recorded,
				record.ContentId,
				record.BitLength,
				false,
				true,
				null,
				record.Evidence
			);
		}

		private void ApplyCreate(
			MediaResourceRecord record,
			MediaResourceState? existing
		)
		{
			if(existing == null || existing.Phase != MediaResourcePhase.Recorded)
			{
				throw new ChronicleMediaException(
					"Create requires a recorded media resource that is not yet created."
				);
			}

			_resources[record.ResourceId] = new MediaResourceState(
				existing.ResourceId,
				MediaResourcePhase.Created,
				existing.ContentId,
				existing.BitLength,
				true,
				true,
				null,
				record.Evidence ?? existing.LastEvidence
			);
		}

		private void ApplyDelete(
			MediaResourceRecord record,
			MediaResourceState? existing
		)
		{
			if(existing == null || existing.Phase != MediaResourcePhase.Created)
			{
				throw new ChronicleMediaException(
					"Delete requires a created media resource in ordinary use."
				);
			}

			_resources[record.ResourceId] = new MediaResourceState(
				existing.ResourceId,
				MediaResourcePhase.Deleted,
				existing.ContentId,
				existing.BitLength,
				false,
				true,
				null,
				record.Evidence ?? existing.LastEvidence
			);
		}

		private void ApplyDestroy(
			MediaResourceRecord record,
			MediaResourceState? existing
		)
		{
			if(
				existing == null
				|| (
					existing.Phase != MediaResourcePhase.Recorded
					&& existing.Phase != MediaResourcePhase.Created
					&& existing.Phase != MediaResourcePhase.Deleted
				)
			)
			{
				throw new ChronicleMediaException(
					"Destroy requires a recorded media resource whose claim is still held."
				);
			}

			if(record.RemovalObligation == null)
			{
				throw new ChronicleMediaException(
					"Destroy must record a removal obligation."
				);
			}

			_resources[record.ResourceId] = new MediaResourceState(
				existing.ResourceId,
				MediaResourcePhase.Destroyed,
				existing.ContentId,
				existing.BitLength,
				false,
				false,
				record.RemovalObligation,
				record.Evidence ?? existing.LastEvidence
			);
		}
		#endregion
	}
}
