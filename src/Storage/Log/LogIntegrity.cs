using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Replica-bound integrity operations.
	/// </summary>
	internal sealed class LogIntegrity : ILogIntegrity
	{
		#region fields
		private readonly ILogReplica _replica;
		#endregion

		#region constructors
		/// <summary>
		/// Binds integrity operations to one replica handle.
		/// </summary>
		/// <param name="replica">The replica handle. Must not be null.</param>
		public LogIntegrity(ILogReplica replica)
		{
			if(replica == null)
				throw new ArgumentNullException(nameof(replica));
			_replica = replica;
			ReadChunkBits = Code.MaxLength;
		}
		#endregion

		#region properties
		/// <summary>
		/// The maximum bits read in one integrity chunk. Tests may lower this value.
		/// </summary>
		internal int ReadChunkBits
		{
			get;
			set;
		}

		/// <summary>
		/// Optional callback invoked after each integrity chunk is hashed and released.
		/// </summary>
		internal Action? AfterChunkHashed
		{
			get;
			set;
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public async ValueTask<LogBookmark> GetBookmarkAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		)
		{
			if(bitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Bit offset cannot be negative."
				);
			}

			long committedBitLength = await _replica.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(bitOffset > committedBitLength)
				throw new LogReplicaBehindException(bitOffset, committedBitLength);

			Multihash checksum = await ComputePrefixChecksumAsync(
				bitOffset,
				cancellationToken
			).ConfigureAwait(false);
			return new LogBookmark(_replica.Definition.LogId, bitOffset, checksum);
		}

		/// <inheritdoc/>
		public async ValueTask VerifyAsync(
			LogBookmark bookmark,
			CancellationToken cancellationToken = default
		)
		{
			if(bookmark == null)
				throw new ArgumentNullException(nameof(bookmark));
			if(bookmark.LogId != _replica.Definition.LogId)
			{
				throw new LogIntegrityMismatchException(
					"The bookmark log ID does not match this replica."
				);
			}

			long committedBitLength = await _replica.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(bookmark.BitOffset > committedBitLength)
			{
				throw new LogReplicaBehindException(
					bookmark.BitOffset,
					committedBitLength
				);
			}

			Multihash checksum = await ComputePrefixChecksumAsync(
				bookmark.BitOffset,
				cancellationToken
			).ConfigureAwait(false);
			if(checksum != bookmark.Checksum)
			{
				throw new LogIntegrityMismatchException(
					"The replica prefix does not match the bookmark checksum."
				);
			}
		}

		/// <inheritdoc/>
		public async ValueTask<SegmentDigests> GetSegmentDigestsAsync(
			long segmentNumber,
			CancellationToken cancellationToken = default
		)
		{
			if(segmentNumber < 0)
			{
				throw new LogInvalidRangeException(
					"Segment number cannot be negative."
				);
			}

			long committedBitLength = await _replica.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(!LogSegmentMath.IsSegmentSealed(
				segmentNumber,
				committedBitLength,
				_replica.Definition.SegmentCapacityBits
			))
			{
				throw new LogInvalidRangeException(
					"Digest evidence is defined only for a sealed segment."
				);
			}

			SegmentDigests? stored = await _replica.FindDigestsAsync(
				segmentNumber,
				cancellationToken
			).ConfigureAwait(false);
			if(stored != null)
				return stored;

			SegmentDigests computed = await ComputeSegmentDigestsAsync(
				segmentNumber,
				cancellationToken
			).ConfigureAwait(false);
			await _replica.StoreDigestsAsync(computed, cancellationToken).ConfigureAwait(false);
			return computed;
		}
		#endregion

		#region private methods
		private ValueTask<Multihash> ComputePrefixChecksumAsync(
			long bitOffset,
			CancellationToken cancellationToken
		)
		{
			return LogIntegrityProfile.ComputeBookmarkChecksumAsync(
				bitOffset,
				ReadChunkBits,
				ReadReplicaBitsAsync,
				AfterChunkHashed,
				cancellationToken
			);
		}

		private async ValueTask<SegmentDigests> ComputeSegmentDigestsAsync(
			long segmentNumber,
			CancellationToken cancellationToken
		)
		{
			long startOffset = LogSegmentMath.GetSegmentStartOffset(
				segmentNumber,
				_replica.Definition.SegmentCapacityBits
			);
			Multihash content = await LogIntegrityProfile.ComputeSegmentContentAsync(
				_replica.Definition.SegmentCapacityBits,
				ReadChunkBits,
				delegate(long relativeOffset, int bitCount, CancellationToken readCancellation)
				{
					long absoluteOffset = LogSegmentMath.AddBitCount(startOffset, relativeOffset);
					return ReadReplicaBitsAsync(absoluteOffset, bitCount, readCancellation);
				},
				AfterChunkHashed,
				cancellationToken
			).ConfigureAwait(false);

			Multihash parent;
			if(segmentNumber == 0)
			{
				parent = LogIntegrityProfile.ComputeBaseline(
					_replica.Definition.SegmentCapacityBits
				);
			}
			else
			{
				SegmentDigests previous = await GetSegmentDigestsAsync(
					segmentNumber - 1,
					cancellationToken
				).ConfigureAwait(false);
				parent = previous.Head;
			}

			Multihash head = LogIntegrityProfile.ComputeHead(parent, content);
			return new SegmentDigests(segmentNumber, content, parent, head);
		}

		private ValueTask<Code> ReadReplicaBitsAsync(
			long bitOffset,
			int bitCount,
			CancellationToken cancellationToken
		)
		{
			return _replica.ReadExactlyAsync(bitOffset, bitCount, cancellationToken);
		}
		#endregion
	}
}
