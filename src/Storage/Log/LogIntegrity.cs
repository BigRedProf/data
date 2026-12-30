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
		private readonly SemaphoreSlim _treeGate;
		private readonly HistoryTree _tree;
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
			_treeGate = new SemaphoreSlim(1, 1);
			_tree = new HistoryTree();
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

			Multihash checksum = IsHistoryTree
				? await RememberPrefixChecksumAsync(bitOffset, cancellationToken).ConfigureAwait(false)
				: await ComputePrefixChecksumAsync(bitOffset, cancellationToken).ConfigureAwait(false);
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

			// Verification always reads the stored bits. Remembered hashes cannot see later damage.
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
		private bool IsHistoryTree
		{
			get
			{
				return _replica.Definition.IntegrityVersion == LogIntegrityProfile.HistoryTreeVersion;
			}
		}

		private async ValueTask<Multihash> RememberPrefixChecksumAsync(
			long bitOffset,
			CancellationToken cancellationToken
		)
		{
			await _treeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				// Committed bits never change, so only bits past the remembered end need reading.
				await ExtendAsync(_tree, bitOffset, cancellationToken).ConfigureAwait(false);
				if(bitOffset == _tree.Length)
					return _tree.GetChecksum();

				int leftoverBits = (int)(bitOffset % HistoryTree.LeafBits);
				Code leftover = leftoverBits == 0
					? new Code(0)
					: await ReadReplicaBitsAsync(
						bitOffset - leftoverBits,
						leftoverBits,
						cancellationToken
					).ConfigureAwait(false);
				return _tree.GetChecksum(bitOffset, leftover);
			}
			finally
			{
				_treeGate.Release();
			}
		}

		private async ValueTask ExtendAsync(
			HistoryTree tree,
			long bitOffset,
			CancellationToken cancellationToken
		)
		{
			int chunkBits = Math.Min(ReadChunkBits, HistoryTree.LeafBits * 128);
			while(tree.Length < bitOffset)
			{
				int bitCount = (int)Math.Min(chunkBits, bitOffset - tree.Length);
				Code bits = await ReadReplicaBitsAsync(
					tree.Length,
					bitCount,
					cancellationToken
				).ConfigureAwait(false);
				tree.Append(bits);
				if(AfterChunkHashed != null)
					AfterChunkHashed();
			}
		}

		private async ValueTask<Multihash> ComputePrefixChecksumAsync(
			long bitOffset,
			CancellationToken cancellationToken
		)
		{
			if(IsHistoryTree)
			{
				HistoryTree tree = new HistoryTree();
				await ExtendAsync(tree, bitOffset, cancellationToken).ConfigureAwait(false);
				return tree.GetChecksum();
			}

			return await LogIntegrityProfile.ComputeBookmarkChecksumAsync(
				bitOffset,
				ReadChunkBits,
				ReadReplicaBitsAsync,
				AfterChunkHashed,
				cancellationToken
			).ConfigureAwait(false);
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
