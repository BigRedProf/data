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
		private async ValueTask<Multihash> ComputePrefixChecksumAsync(
			long bitOffset,
			CancellationToken cancellationToken
		)
		{
			Code[] chunks = await ReadRangeChunksAsync(
				0,
				bitOffset,
				cancellationToken
			).ConfigureAwait(false);
			int chunkIndex = 0;
			int chunkOffset = 0;
			return LogIntegrityProfile.ComputeBookmarkChecksum(
				bitOffset,
				delegate(long requestedOffset, int bitCount)
				{
					return ReadFromChunks(
						chunks,
						ref chunkIndex,
						ref chunkOffset,
						requestedOffset,
						bitCount
					);
				}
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
			Code[] chunks = await ReadRangeChunksAsync(
				startOffset,
				_replica.Definition.SegmentCapacityBits,
				cancellationToken
			).ConfigureAwait(false);
			int chunkIndex = 0;
			int chunkOffset = 0;
			Multihash content = LogIntegrityProfile.ComputeSegmentContent(
				_replica.Definition.SegmentCapacityBits,
				delegate(long relativeOffset, int bitCount)
				{
					return ReadFromChunks(
						chunks,
						ref chunkIndex,
						ref chunkOffset,
						relativeOffset,
						bitCount
					);
				}
			);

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

		private async ValueTask<Code[]> ReadRangeChunksAsync(
			long startOffset,
			long bitCount,
			CancellationToken cancellationToken
		)
		{
			if(bitCount == 0)
				return Array.Empty<Code>();

			int chunkCount = 0;
			long remaining = bitCount;
			while(remaining > 0)
			{
				chunkCount++;
				int chunk = remaining > Code.MaxLength ? Code.MaxLength : (int)remaining;
				remaining -= chunk;
			}

			Code[] chunks = new Code[chunkCount];
			long offset = startOffset;
			remaining = bitCount;
			for(int i = 0; i < chunkCount; ++i)
			{
				int chunk = remaining > Code.MaxLength ? Code.MaxLength : (int)remaining;
				chunks[i] = await _replica.ReadExactlyAsync(
					offset,
					chunk,
					cancellationToken
				).ConfigureAwait(false);
				offset = LogSegmentMath.AddBitCount(offset, chunk);
				remaining -= chunk;
			}

			return chunks;
		}

		private static Code ReadFromChunks(
			Code[] chunks,
			ref int chunkIndex,
			ref int chunkOffset,
			long requestedOffset,
			int bitCount
		)
		{
			if(chunkIndex >= chunks.Length)
			{
				throw new InvalidOperationException(
					"The integrity reader exhausted the buffered prefix."
				);
			}

			Code chunk = chunks[chunkIndex];
			if(chunkOffset + bitCount > chunk.Length)
			{
				throw new InvalidOperationException(
					"The integrity reader requested bits across an unexpected chunk boundary."
				);
			}

			Code bits = chunk[chunkOffset, bitCount];
			chunkOffset += bitCount;
			if(chunkOffset == chunk.Length)
			{
				chunkIndex++;
				chunkOffset = 0;
			}

			return bits;
		}
		#endregion
	}
}
