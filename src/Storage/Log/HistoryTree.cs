using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A Merkle tree over the bits of a growing history.
	/// </summary>
	/// <remarks>
	/// Cut the history into leaves of <see cref="LeafBits"/> bits. Hash each full leaf. Hash
	/// neighbors together in pairs, and pairs of pairs, exactly as RFC 9162 describes for an
	/// append-only log. The checksum of a prefix binds its exact bit length, the root of its
	/// full leaves, and the bits left over.
	///
	/// The result depends on the prefix alone. How the bits were appended, copied or stored
	/// cannot change it. Unlike a hash of the whole prefix, it never has to look back: a
	/// checksum costs one partial leaf and one hash per level of the tree.
	/// </remarks>
	internal sealed class HistoryTree
	{
		#region constants
		/// <summary>
		/// The bits in one leaf. Part of the integrity profile, so it can never vary by replica.
		/// </summary>
		public const int LeafBits = 8 * 1024 * 8;

		private const int LeafBytes = LeafBits / 8;
		private const byte LeafTag = 0x10;
		private const byte NodeTag = 0x11;
		private const byte EmptyTag = 0x12;
		private const byte ChecksumTag = 0x13;
		#endregion

		#region fields
		private readonly List<List<byte[]>> _levels;
		private readonly byte[] _tail;
		private int _tailBits;
		#endregion

		#region constructors
		/// <summary>
		/// Creates the tree of an empty history.
		/// </summary>
		public HistoryTree()
		{
			_levels = new List<List<byte[]>>();
			_levels.Add(new List<byte[]>());
			_tail = new byte[LeafBytes];
			_tailBits = 0;
		}
		#endregion

		#region properties
		/// <summary>
		/// The number of bits in the history.
		/// </summary>
		public long Length
		{
			get
			{
				return (LeafCount * LeafBits) + _tailBits;
			}
		}

		/// <summary>
		/// The number of full leaves.
		/// </summary>
		public long LeafCount
		{
			get
			{
				return _levels[0].Count;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Appends bits to the history.
		/// </summary>
		/// <param name="content">The bits to append. Must not be null.</param>
		public void Append(Code content)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));

			int copied = 0;
			while(copied < content.Length)
			{
				int take = Math.Min(LeafBits - _tailBits, content.Length - copied);
				BitCopy.Copy(content.AsSpan(), copied, _tail, _tailBits, take);
				copied += take;
				_tailBits += take;
				if(_tailBits == LeafBits)
				{
					AddNode(0, HashLeaf(_tail));
					Array.Clear(_tail, 0, _tail.Length);
					_tailBits = 0;
				}
			}
		}

		/// <summary>
		/// Computes the checksum of the whole history.
		/// </summary>
		/// <returns>The checksum.</returns>
		public Multihash GetChecksum()
		{
			return ComputeChecksum(Length, GetRoot(LeafCount), _tail);
		}

		/// <summary>
		/// Computes the checksum of a prefix whose leftover bits the caller supplies.
		/// </summary>
		/// <param name="bitLength">The prefix length. Must not exceed <see cref="Length"/>.</param>
		/// <param name="leftover">The prefix bits after its last full leaf. Must not be null.</param>
		/// <returns>The checksum.</returns>
		public Multihash GetChecksum(long bitLength, Code leftover)
		{
			if(leftover == null)
				throw new ArgumentNullException(nameof(leftover));
			if(bitLength < 0 || bitLength > Length)
				throw new ArgumentOutOfRangeException(nameof(bitLength));
			if(leftover.Length != bitLength % LeafBits)
				throw new ArgumentException("The leftover bits do not complete the prefix.", nameof(leftover));

			return ComputeChecksum(bitLength, GetRoot(bitLength / LeafBits), leftover.AsSpan());
		}

		/// <summary>
		/// Finds the first full leaf at which two histories differ, comparing one hash per level.
		/// </summary>
		/// <param name="other">The other history. Must not be null.</param>
		/// <returns>The leaf number, or null when every full leaf they share agrees.</returns>
		public long? FindFirstDifferentLeaf(HistoryTree other)
		{
			if(other == null)
				throw new ArgumentNullException(nameof(other));

			long shared = Math.Min(LeafCount, other.LeafCount);
			long start = 0;
			while(start < shared)
			{
				// The largest complete subtree that starts here and lies within both histories.
				int level = 0;
				while(start % (2L << level) == 0 && start + (2L << level) <= shared)
					++level;

				if(AreEqual(GetNode(level, start >> level), other.GetNode(level, start >> level)))
				{
					start += 1L << level;
					continue;
				}

				while(level > 0)
				{
					--level;
					if(AreEqual(GetNode(level, start >> level), other.GetNode(level, start >> level)))
						start += 1L << level;
				}

				return start;
			}

			return null;
		}

		/// <summary>
		/// Proves that one prefix of this history is the beginning of a longer one.
		/// </summary>
		/// <param name="olderLeafCount">The full leaves in the older prefix.</param>
		/// <param name="newerLeafCount">The full leaves in the newer prefix.</param>
		/// <returns>The RFC 9162 consistency path, which grows with the depth of the tree.</returns>
		public IReadOnlyList<byte[]> ProveGrowth(long olderLeafCount, long newerLeafCount)
		{
			if(olderLeafCount <= 0 || olderLeafCount > newerLeafCount)
				throw new ArgumentOutOfRangeException(nameof(olderLeafCount));
			if(newerLeafCount > LeafCount)
				throw new ArgumentOutOfRangeException(nameof(newerLeafCount));

			List<byte[]> proof = new List<byte[]>();
			ProveSubtree(olderLeafCount, 0, newerLeafCount, true, proof);
			return proof;
		}

		/// <summary>
		/// Computes the root over the first <paramref name="leafCount"/> full leaves.
		/// </summary>
		/// <param name="leafCount">The number of full leaves.</param>
		/// <returns>The root digest.</returns>
		public byte[] GetRoot(long leafCount)
		{
			if(leafCount < 0 || leafCount > LeafCount)
				throw new ArgumentOutOfRangeException(nameof(leafCount));
			if(leafCount == 0)
				return Hash(new byte[] { EmptyTag });

			return HashRange(0, leafCount);
		}
		#endregion

		#region functions
		/// <summary>
		/// Checks a growth proof knowing only the two roots.
		/// </summary>
		/// <param name="olderLeafCount">The full leaves in the older prefix.</param>
		/// <param name="olderRoot">The older root. Must not be null.</param>
		/// <param name="newerLeafCount">The full leaves in the newer prefix.</param>
		/// <param name="newerRoot">The newer root. Must not be null.</param>
		/// <param name="proof">The proof. Must not be null.</param>
		/// <returns>True when the newer history begins with the older one.</returns>
		public static bool VerifyGrowth(
			long olderLeafCount,
			byte[] olderRoot,
			long newerLeafCount,
			byte[] newerRoot,
			IReadOnlyList<byte[]> proof
		)
		{
			if(olderRoot == null)
				throw new ArgumentNullException(nameof(olderRoot));
			if(newerRoot == null)
				throw new ArgumentNullException(nameof(newerRoot));
			if(proof == null)
				throw new ArgumentNullException(nameof(proof));
			if(olderLeafCount <= 0 || olderLeafCount > newerLeafCount)
				return false;
			if(olderLeafCount == newerLeafCount)
				return proof.Count == 0 && AreEqual(olderRoot, newerRoot);

			// RFC 9162 section 2.1.4.2.
			int next = 0;
			byte[] seed;
			if((olderLeafCount & (olderLeafCount - 1)) == 0)
			{
				seed = olderRoot;
			}
			else
			{
				if(proof.Count == 0)
					return false;
				seed = proof[next++];
			}

			long older = olderLeafCount - 1;
			long newer = newerLeafCount - 1;
			while((older & 1) == 1)
			{
				older >>= 1;
				newer >>= 1;
			}

			byte[] rebuiltOlder = seed;
			byte[] rebuiltNewer = seed;
			for(; next < proof.Count; ++next)
			{
				if(newer == 0)
					return false;

				byte[] node = proof[next];
				if((older & 1) == 1 || older == newer)
				{
					rebuiltOlder = HashNode(node, rebuiltOlder);
					rebuiltNewer = HashNode(node, rebuiltNewer);
					while((older & 1) == 0 && older != 0)
					{
						older >>= 1;
						newer >>= 1;
					}
				}
				else
				{
					rebuiltNewer = HashNode(rebuiltNewer, node);
				}

				older >>= 1;
				newer >>= 1;
			}

			return newer == 0
				&& AreEqual(rebuiltOlder, olderRoot)
				&& AreEqual(rebuiltNewer, newerRoot);
		}
		#endregion

		#region private methods
		private void AddNode(int level, byte[] digest)
		{
			if(level == _levels.Count)
				_levels.Add(new List<byte[]>());

			List<byte[]> nodes = _levels[level];
			nodes.Add(digest);
			if(nodes.Count % 2 == 0)
				AddNode(level + 1, HashNode(nodes[nodes.Count - 2], digest));
		}

		private byte[] GetNode(int level, long index)
		{
			return _levels[level][(int)index];
		}

		private byte[] HashRange(long start, long count)
		{
			long split = GetSplit(count);
			if(split == count)
				return GetNode(GetLevel(count), start / count);

			return HashNode(HashRange(start, split), HashRange(start + split, count - split));
		}

		private void ProveSubtree(
			long olderCount,
			long start,
			long count,
			bool isWholeOlderTree,
			List<byte[]> proof
		)
		{
			if(olderCount == count)
			{
				if(!isWholeOlderTree)
					proof.Add(HashRange(start, count));
				return;
			}

			long split = GetSplit(count);
			if(split == count)
				split = count / 2;

			if(olderCount <= split)
			{
				ProveSubtree(olderCount, start, split, isWholeOlderTree, proof);
				proof.Add(HashRange(start + split, count - split));
			}
			else
			{
				ProveSubtree(olderCount - split, start + split, count - split, false, proof);
				proof.Add(HashRange(start, split));
			}
		}
		#endregion

		#region private functions
		private static long GetSplit(long count)
		{
			long split = 1;
			while(split * 2 <= count)
				split *= 2;

			return split;
		}

		private static int GetLevel(long powerOfTwo)
		{
			int level = 0;
			while((1L << level) < powerOfTwo)
				++level;

			return level;
		}

		private static Multihash ComputeChecksum(long bitLength, byte[] root, ReadOnlySpan<byte> leftover)
		{
			int leftoverBytes = (int)(((bitLength % LeafBits) + 7) / 8);
			byte[] input = new byte[1 + 8 + root.Length + leftoverBytes];
			input[0] = ChecksumTag;
			LogIntegrityProfile.EncodeUnsignedBigEndian(bitLength).CopyTo(input, 1);
			root.CopyTo(input, 9);
			leftover.Slice(0, leftoverBytes).CopyTo(input.AsSpan(9 + root.Length));
			return LogIntegrityProfile.FromSha256Digest(Hash(input));
		}

		private static byte[] HashLeaf(byte[] leaf)
		{
			byte[] input = new byte[1 + leaf.Length];
			input[0] = LeafTag;
			leaf.CopyTo(input, 1);
			return Hash(input);
		}

		private static byte[] HashNode(byte[] left, byte[] right)
		{
			byte[] input = new byte[1 + left.Length + right.Length];
			input[0] = NodeTag;
			left.CopyTo(input, 1);
			right.CopyTo(input, 1 + left.Length);
			return Hash(input);
		}

		private static byte[] Hash(byte[] input)
		{
			using(SHA256 sha256 = SHA256.Create())
				return sha256.ComputeHash(input);
		}

		private static bool AreEqual(byte[] left, byte[] right)
		{
			return left.AsSpan().SequenceEqual(right);
		}
		#endregion
	}
}
