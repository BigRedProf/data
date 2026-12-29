using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Tracks deposit-before-Record work so a catalog scan cannot treat it as an orphan.
	/// </summary>
	internal sealed class MediaPendingWork
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<Guid, MediaPendingDeposit> _byResource;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty pending-work ledger.
		/// </summary>
		public MediaPendingWork()
		{
			_gate = new object();
			_byResource = new Dictionary<Guid, MediaPendingDeposit>();
		}
		#endregion

		#region methods
		/// <summary>
		/// Records that a deposit for <paramref name="resourceId"/> is in flight or awaiting Record.
		/// </summary>
		/// <param name="resourceId">The resource identity. Must not be empty.</param>
		/// <param name="contentId">The expected or published content identity. Must not be null.</param>
		/// <param name="bitLength">The exact bit length.</param>
		public void Begin(
			Guid resourceId,
			Multihash contentId,
			long bitLength
		)
		{
			if(resourceId == Guid.Empty)
			{
				throw new ArgumentException(
					"A media resource identity cannot be empty.",
					nameof(resourceId)
				);
			}

			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));
			if(bitLength < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitLength),
					"Bit length cannot be negative."
				);
			}

			lock(_gate)
			{
				_byResource[resourceId] = new MediaPendingDeposit(
					resourceId,
					contentId,
					bitLength,
					false
				);
			}
		}

		/// <summary>
		/// Marks pending work verified after Vault deposit and verification.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="contentId">The verified content identity. Must not be null.</param>
		/// <param name="bitLength">The exact bit length.</param>
		public void MarkVerified(
			Guid resourceId,
			Multihash contentId,
			long bitLength
		)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));

			lock(_gate)
			{
				_byResource[resourceId] = new MediaPendingDeposit(
					resourceId,
					contentId,
					bitLength,
					true
				);
			}
		}

		/// <summary>
		/// Returns true when verified pending work exists for <paramref name="resourceId"/>.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="deposit">The pending deposit when found.</param>
		/// <returns>True when verified pending work exists.</returns>
		public bool TryGetVerified(
			Guid resourceId,
			out MediaPendingDeposit deposit
		)
		{
			lock(_gate)
			{
				MediaPendingDeposit? found;
				if(
					_byResource.TryGetValue(resourceId, out found)
					&& found != null
					&& found.IsVerified
				)
				{
					deposit = found;
					return true;
				}
			}

			deposit = null!;
			return false;
		}

		/// <summary>
		/// Returns true when any pending work still names <paramref name="contentId"/>.
		/// </summary>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <returns>True when pending work protects the Code.</returns>
		public bool Protects(Multihash contentId)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));

			lock(_gate)
			{
				foreach(KeyValuePair<Guid, MediaPendingDeposit> pair in _byResource)
				{
					if(pair.Value.ContentId.Equals(contentId))
						return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Completes pending work after Record commits.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		public void Complete(Guid resourceId)
		{
			lock(_gate)
			{
				_byResource.Remove(resourceId);
			}
		}

		/// <summary>
		/// Returns a snapshot of pending deposits.
		/// </summary>
		/// <returns>The pending deposits.</returns>
		public IReadOnlyList<MediaPendingDeposit> Snapshot()
		{
			lock(_gate)
			{
				List<MediaPendingDeposit> snapshot = new List<MediaPendingDeposit>();
				foreach(KeyValuePair<Guid, MediaPendingDeposit> pair in _byResource)
					snapshot.Add(pair.Value);

				return snapshot;
			}
		}
		#endregion
	}

	/// <summary>
	/// One deposit that has not yet been claimed by a committed Record.
	/// </summary>
	internal sealed class MediaPendingDeposit
	{
		#region constructors
		/// <summary>
		/// Creates a pending deposit.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="contentId">The content identity. Must not be null.</param>
		/// <param name="bitLength">The exact bit length.</param>
		/// <param name="isVerified">True after Vault verification.</param>
		public MediaPendingDeposit(
			Guid resourceId,
			Multihash contentId,
			long bitLength,
			bool isVerified
		)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));
			ResourceId = resourceId;
			ContentId = contentId;
			BitLength = bitLength;
			IsVerified = isVerified;
		}
		#endregion

		#region properties
		/// <summary>
		/// The resource identity.
		/// </summary>
		public Guid ResourceId
		{
			get;
		}

		/// <summary>
		/// The content identity.
		/// </summary>
		public Multihash ContentId
		{
			get;
		}

		/// <summary>
		/// The exact bit length.
		/// </summary>
		public long BitLength
		{
			get;
		}

		/// <summary>
		/// True after Vault verification.
		/// </summary>
		public bool IsVerified
		{
			get;
		}
		#endregion
	}
}
