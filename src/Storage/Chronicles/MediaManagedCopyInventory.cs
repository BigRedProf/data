using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Tracks managed copies by a stable identity separate from the Chronicle identity.
	/// Recording a result here is bookkeeping only and grants no write authority over
	/// any copy's storage.
	/// </summary>
	internal sealed class MediaManagedCopyInventory
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<Guid, MediaManagedCopy> _copies;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty inventory.
		/// </summary>
		public MediaManagedCopyInventory()
		{
			_gate = new object();
			_copies = new Dictionary<Guid, MediaManagedCopy>();
		}
		#endregion

		#region methods
		/// <summary>
		/// Registers a new managed copy.
		/// </summary>
		/// <param name="copy">The copy. Must not be null.</param>
		public void Register(MediaManagedCopy copy)
		{
			if(copy == null)
				throw new ArgumentNullException(nameof(copy));

			lock(_gate)
			{
				if(_copies.ContainsKey(copy.CopyId))
				{
					throw new ArgumentException(
						"A managed copy with this identity is already registered.",
						nameof(copy)
					);
				}

				_copies.Add(copy.CopyId, copy);
			}
		}

		/// <summary>
		/// Returns the current record for a registered copy.
		/// </summary>
		/// <param name="copyId">The copy identity.</param>
		/// <returns>The current record.</returns>
		public MediaManagedCopy Get(Guid copyId)
		{
			lock(_gate)
			{
				MediaManagedCopy? copy;
				if(!_copies.TryGetValue(copyId, out copy))
				{
					throw new ArgumentException(
						"No managed copy with this identity is registered.",
						nameof(copyId)
					);
				}

				return copy;
			}
		}

		/// <summary>
		/// Returns true and the current record when the copy is registered.
		/// </summary>
		/// <param name="copyId">The copy identity.</param>
		/// <param name="copy">The current record when found.</param>
		/// <returns>True when the copy is registered.</returns>
		public bool TryGet(Guid copyId, out MediaManagedCopy? copy)
		{
			lock(_gate)
			{
				return _copies.TryGetValue(copyId, out copy);
			}
		}

		/// <summary>
		/// Lists every registered copy.
		/// </summary>
		/// <returns>A snapshot of the registered copies.</returns>
		public IReadOnlyList<MediaManagedCopy> List()
		{
			lock(_gate)
			{
				List<MediaManagedCopy> snapshot = new List<MediaManagedCopy>(_copies.Count);
				foreach(MediaManagedCopy copy in _copies.Values)
					snapshot.Add(copy);

				return snapshot;
			}
		}

		/// <summary>
		/// Records the online/offline state for a registered copy.
		/// </summary>
		/// <param name="copyId">The copy identity.</param>
		/// <param name="isOnline">The new online state.</param>
		public void SetOnline(Guid copyId, bool isOnline)
		{
			lock(_gate)
			{
				MediaManagedCopy current = Get(copyId);
				_copies[copyId] = current.WithOnline(isOnline);
			}
		}

		/// <summary>
		/// Records the result of an integrity check for a registered copy.
		/// </summary>
		/// <param name="copyId">The copy identity.</param>
		/// <param name="verifiedBookmark">The boundary verified. Must not be null.</param>
		/// <param name="checkedAt">When the check ran.</param>
		/// <param name="succeeded">Whether the check succeeded.</param>
		public void RecordIntegrityResult(
			Guid copyId,
			ChronicleBookmark verifiedBookmark,
			DateTimeOffset checkedAt,
			bool succeeded
		)
		{
			if(verifiedBookmark == null)
				throw new ArgumentNullException(nameof(verifiedBookmark));

			lock(_gate)
			{
				MediaManagedCopy current = Get(copyId);
				_copies[copyId] = current.WithIntegrityResult(verifiedBookmark, checkedAt, succeeded);
			}
		}

		/// <summary>
		/// Records the result of an isolated restore rehearsal for a registered copy.
		/// </summary>
		/// <param name="copyId">The copy identity.</param>
		/// <param name="rehearsedAt">When the rehearsal ran.</param>
		/// <param name="succeeded">Whether the rehearsal succeeded.</param>
		public void RecordRestoreRehearsal(
			Guid copyId,
			DateTimeOffset rehearsedAt,
			bool succeeded
		)
		{
			lock(_gate)
			{
				MediaManagedCopy current = Get(copyId);
				_copies[copyId] = current.WithRestoreRehearsal(rehearsedAt, succeeded);
			}
		}
		#endregion
	}
}
