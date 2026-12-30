using BigRedProf.Data.Core;
using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// The provisional v1 SHA-256 integrity profile from the durable-log appendix.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public static class LogIntegrityProfile
	{
		#region constants
		/// <summary>
		/// Bookmarks hash the whole prefix. Every bookmark costs a read of all history before it.
		/// </summary>
		public const int WholePrefixVersion = 1;

		/// <summary>
		/// Bookmarks come from a <see cref="HistoryTree"/> and cost one hash per level.
		/// </summary>
		public const int HistoryTreeVersion = 2;

		/// <summary>
		/// The version new Logs use.
		/// </summary>
		public const int CurrentVersion = HistoryTreeVersion;

		private const byte BaselineTag = 0x00;
		private const byte ContentTag = 0x01;
		private const byte HeadTag = 0x02;
		private const byte BookmarkTag = 0x03;
		private const byte OpenSegmentTag = 0x04;
		#endregion

		#region functions
		/// <summary>
		/// Computes the baseline digest for a segment capacity.
		/// </summary>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <returns>The baseline digest as a SHA-256 multihash.</returns>
		internal static Multihash ComputeBaseline(long segmentCapacityBits)
		{
			byte[] input = Concat(
				new byte[] { BaselineTag },
				EncodeUnsignedBigEndian(segmentCapacityBits)
			);
			return Hash(input);
		}

		/// <summary>
		/// Computes the content digest of one sealed segment.
		/// </summary>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="segmentBits">The exact segment bits. Must not be null and must have length equal to the capacity, unless the capacity exceeds <see cref="Code.MaxLength"/>.</param>
		/// <returns>The content digest.</returns>
		internal static Multihash ComputeSegmentContent(
			long segmentCapacityBits,
			Code segmentBits
		)
		{
			if(segmentBits == null)
				throw new ArgumentNullException(nameof(segmentBits));
			if(segmentCapacityBits <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(segmentCapacityBits),
					"Segment capacity must be a positive bit count."
				);
			}

			if(segmentBits.Length != segmentCapacityBits)
			{
				throw new ArgumentException(
					"Segment content length must equal the segment capacity.",
					nameof(segmentBits)
				);
			}

			return ComputeSegmentContent(
				segmentCapacityBits,
				delegate(long bitOffset, int bitCount)
				{
					return segmentBits[(int)bitOffset, bitCount];
				}
			);
		}

		/// <summary>
		/// Computes the content digest of one sealed segment by streaming its bits.
		/// </summary>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="readBits">A reader for ranges within the segment. Must not be null.</param>
		/// <returns>The content digest.</returns>
		internal static Multihash ComputeSegmentContent(
			long segmentCapacityBits,
			Func<long, int, Code> readBits
		)
		{
			if(readBits == null)
				throw new ArgumentNullException(nameof(readBits));
			if(segmentCapacityBits <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(segmentCapacityBits),
					"Segment capacity must be a positive bit count."
				);
			}

			using(SHA256 sha256 = SHA256.Create())
			{
				AppendBytes(sha256, new byte[] { ContentTag });
				AppendBytes(sha256, EncodeUnsignedBigEndian(segmentCapacityBits));
				AppendPackedBits(sha256, 0, segmentCapacityBits, readBits);
				return Finish(sha256);
			}
		}

		/// <summary>
		/// Computes the checksum of the committed bytes in the currently open (unsealed)
		/// segment, so corruption there is detectable before the segment seals and
		/// becomes eligible for <see cref="ComputeSegmentContent(long, Code)"/>.
		/// </summary>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="finishedBitsInSegment">The finished bit count within the open segment.</param>
		/// <param name="readBits">A reader for ranges within the open segment. Must not be null.</param>
		/// <returns>The open-segment checksum.</returns>
		internal static Multihash ComputeOpenSegmentChecksum(
			long segmentCapacityBits,
			long finishedBitsInSegment,
			Func<long, int, Code> readBits
		)
		{
			if(readBits == null)
				throw new ArgumentNullException(nameof(readBits));
			if(segmentCapacityBits <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(segmentCapacityBits),
					"Segment capacity must be a positive bit count."
				);
			}

			if(finishedBitsInSegment < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(finishedBitsInSegment),
					"Finished bits cannot be negative."
				);
			}

			using(SHA256 sha256 = SHA256.Create())
			{
				AppendBytes(sha256, new byte[] { OpenSegmentTag });
				AppendBytes(sha256, EncodeUnsignedBigEndian(segmentCapacityBits));
				AppendPackedBits(sha256, 0, finishedBitsInSegment, readBits);
				AppendBytes(sha256, EncodeUnsignedBigEndian(finishedBitsInSegment));
				return Finish(sha256);
			}
		}

		/// <summary>
		/// Computes the cumulative head from a parent digest and a content digest.
		/// </summary>
		/// <param name="parent">The parent digest. Must not be null.</param>
		/// <param name="content">The content digest. Must not be null.</param>
		/// <returns>The head digest.</returns>
		internal static Multihash ComputeHead(
			Multihash parent,
			Multihash content
		)
		{
			if(parent == null)
				throw new ArgumentNullException(nameof(parent));
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			byte[] input = Concat(
				new byte[] { HeadTag },
				parent.Digest,
				content.Digest
			);
			return Hash(input);
		}

		/// <summary>
		/// Computes the canonical bookmark checksum of an exact prefix.
		/// </summary>
		/// <param name="prefixBits">The prefix bits. Must not be null. The code length is the exclusive end offset.</param>
		/// <returns>The bookmark checksum.</returns>
		internal static Multihash ComputeBookmarkChecksum(Code prefixBits)
		{
			if(prefixBits == null)
				throw new ArgumentNullException(nameof(prefixBits));
			return ComputeBookmarkChecksum(
				prefixBits.Length,
				delegate(long bitOffset, int bitCount)
				{
					return prefixBits[(int)bitOffset, bitCount];
				}
			);
		}

		/// <summary>
		/// Computes the canonical bookmark checksum by streaming bounded reads.
		/// </summary>
		/// <param name="bitOffset">The exclusive end offset. Must be nonnegative.</param>
		/// <param name="chunkBits">The positive maximum bits per read.</param>
		/// <param name="readBits">An async reader for committed ranges. Must not be null.</param>
		/// <param name="afterChunkHashed">Optional callback invoked after each chunk is hashed and released.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bookmark checksum.</returns>
		internal static async ValueTask<Multihash> ComputeBookmarkChecksumAsync(
			long bitOffset,
			int chunkBits,
			Func<long, int, CancellationToken, ValueTask<Code>> readBits,
			Action? afterChunkHashed,
			CancellationToken cancellationToken
		)
		{
			if(readBits == null)
				throw new ArgumentNullException(nameof(readBits));
			if(bitOffset < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitOffset),
					"Bookmark offset cannot be negative."
				);
			}

			using(SHA256 sha256 = SHA256.Create())
			{
				AppendBytes(sha256, new byte[] { BookmarkTag });
				await AppendPackedBitsAsync(
					sha256,
					0,
					bitOffset,
					chunkBits,
					readBits,
					afterChunkHashed,
					cancellationToken
				).ConfigureAwait(false);
				AppendBytes(sha256, EncodeUnsignedBigEndian(bitOffset));
				return Finish(sha256);
			}
		}

		/// <summary>
		/// Computes a sealed-segment content digest by streaming bounded reads.
		/// </summary>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="chunkBits">The positive maximum bits per read.</param>
		/// <param name="readBits">An async reader for ranges within the segment. Must not be null.</param>
		/// <param name="afterChunkHashed">Optional callback invoked after each chunk is hashed and released.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The content digest.</returns>
		internal static async ValueTask<Multihash> ComputeSegmentContentAsync(
			long segmentCapacityBits,
			int chunkBits,
			Func<long, int, CancellationToken, ValueTask<Code>> readBits,
			Action? afterChunkHashed,
			CancellationToken cancellationToken
		)
		{
			if(readBits == null)
				throw new ArgumentNullException(nameof(readBits));
			if(segmentCapacityBits <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(segmentCapacityBits),
					"Segment capacity must be a positive bit count."
				);
			}

			using(SHA256 sha256 = SHA256.Create())
			{
				AppendBytes(sha256, new byte[] { ContentTag });
				AppendBytes(sha256, EncodeUnsignedBigEndian(segmentCapacityBits));
				await AppendPackedBitsAsync(
					sha256,
					0,
					segmentCapacityBits,
					chunkBits,
					readBits,
					afterChunkHashed,
					cancellationToken
				).ConfigureAwait(false);
				return Finish(sha256);
			}
		}

		/// <summary>
		/// Computes the canonical bookmark checksum of the prefix <c>[0, bitOffset)</c>.
		/// </summary>
		/// <param name="bitOffset">The exclusive end offset. Must be nonnegative.</param>
		/// <param name="readBits">A reader for committed ranges. Must not be null.</param>
		/// <returns>The bookmark checksum.</returns>
		internal static Multihash ComputeBookmarkChecksum(
			long bitOffset,
			Func<long, int, Code> readBits
		)
		{
			if(readBits == null)
				throw new ArgumentNullException(nameof(readBits));
			if(bitOffset < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitOffset),
					"Bookmark offset cannot be negative."
				);
			}

			using(SHA256 sha256 = SHA256.Create())
			{
				AppendBytes(sha256, new byte[] { BookmarkTag });
				AppendPackedBits(sha256, 0, bitOffset, readBits);
				AppendBytes(sha256, EncodeUnsignedBigEndian(bitOffset));
				return Finish(sha256);
			}
		}

		/// <summary>
		/// Encodes a nonnegative bit count as eight-byte big-endian <c>U(n)</c>.
		/// </summary>
		/// <param name="value">The nonnegative value.</param>
		/// <returns>The eight-byte encoding.</returns>
		internal static byte[] EncodeUnsignedBigEndian(long value)
		{
			if(value < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					"The encoded value cannot be negative."
				);
			}

			ulong unsignedValue = (ulong)value;
			byte[] bytes = new byte[8];
			bytes[0] = (byte)(unsignedValue >> 56);
			bytes[1] = (byte)(unsignedValue >> 48);
			bytes[2] = (byte)(unsignedValue >> 40);
			bytes[3] = (byte)(unsignedValue >> 32);
			bytes[4] = (byte)(unsignedValue >> 24);
			bytes[5] = (byte)(unsignedValue >> 16);
			bytes[6] = (byte)(unsignedValue >> 8);
			bytes[7] = (byte)unsignedValue;
			return bytes;
		}
		#endregion

		#region private methods
		private static void AppendPackedBits(
			SHA256 sha256,
			long startOffset,
			long bitCount,
			Func<long, int, Code> readBits
		)
		{
			LogBitPacker packer = new LogBitPacker();
			long remaining = bitCount;
			long offset = startOffset;
			while(remaining > 0)
			{
				int chunk = remaining > Code.MaxLength ? Code.MaxLength : (int)remaining;
				Code bits = readBits(offset, chunk);
				if(bits == null)
					throw new InvalidOperationException("The bit reader returned null.");

				if(bits.Length != chunk)
				{
					throw new InvalidOperationException(
						"The bit reader returned a different length than requested."
					);
				}

				packer.Append(bits, sha256);
				offset = LogSegmentMath.AddBitCount(offset, chunk);
				remaining -= chunk;
			}

			packer.Flush(sha256);
		}

		private static async ValueTask AppendPackedBitsAsync(
			SHA256 sha256,
			long startOffset,
			long bitCount,
			int chunkBits,
			Func<long, int, CancellationToken, ValueTask<Code>> readBits,
			Action? afterChunkHashed,
			CancellationToken cancellationToken
		)
		{
			if(chunkBits <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(chunkBits),
					"The integrity chunk size must be positive."
				);
			}

			LogBitPacker packer = new LogBitPacker();
			long remaining = bitCount;
			long offset = startOffset;
			while(remaining > 0)
			{
				int chunk = remaining > chunkBits ? chunkBits : (int)remaining;
				Code bits = await readBits(offset, chunk, cancellationToken).ConfigureAwait(false);
				if(bits == null)
					throw new InvalidOperationException("The bit reader returned null.");

				if(bits.Length != chunk)
				{
					throw new InvalidOperationException(
						"The bit reader returned a different length than requested."
					);
				}

				packer.Append(bits, sha256);
				if(afterChunkHashed != null)
					afterChunkHashed();

				offset = LogSegmentMath.AddBitCount(offset, chunk);
				remaining -= chunk;
			}

			packer.Flush(sha256);
		}

		private static Multihash Hash(byte[] input)
		{
			using(SHA256 sha256 = SHA256.Create())
			{
				byte[] digest = sha256.ComputeHash(input);
				return FromSha256Digest(digest);
			}
		}

		private static Multihash Finish(SHA256 sha256)
		{
			sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			byte[]? digest = sha256.Hash;
			if(digest == null)
				throw new InvalidOperationException("SHA-256 produced no digest.");

			return FromSha256Digest(digest);
		}

		/// <summary>
		/// Wraps a raw SHA-256 digest as a <see cref="Multihash"/>.
		/// </summary>
		/// <remarks>
		/// Core's digest constructor is internal to <c>BigRedProf.Data.Core</c>, so this
		/// profile rebuilds the public multibase form and parses it. The digest bytes
		/// themselves remain the appendix values.
		/// </remarks>
		/// <param name="digest">The 32-byte SHA-256 digest. Must not be null.</param>
		/// <returns>The SHA-256 multihash.</returns>
		internal static Multihash FromSha256Digest(byte[] digest)
		{
			if(digest == null)
				throw new ArgumentNullException(nameof(digest));
			if(digest.Length != 32)
			{
				throw new ArgumentException(
					"A SHA-256 digest must be 32 bytes.",
					nameof(digest)
				);
			}

			byte[] binary = new byte[34];
			binary[0] = 0x12;
			binary[1] = 0x20;
			Buffer.BlockCopy(digest, 0, binary, 2, digest.Length);
			return Multihash.Parse("f" + ToHexLower(binary));
		}

		private static string ToHexLower(byte[] bytes)
		{
			char[] chars = new char[bytes.Length * 2];
			for(int i = 0; i < bytes.Length; ++i)
			{
				int value = bytes[i];
				chars[i * 2] = GetHexChar(value >> 4);
				chars[(i * 2) + 1] = GetHexChar(value & 0x0F);
			}

			return new string(chars);
		}

		private static char GetHexChar(int value)
		{
			if(value < 10)
				return (char)('0' + value);

			return (char)('a' + (value - 10));
		}

		private static void AppendBytes(
			SHA256 sha256,
			byte[] bytes
		)
		{
			if(bytes.Length == 0)
				return;

			sha256.TransformBlock(bytes, 0, bytes.Length, null, 0);
		}

		private static byte[] Concat(params byte[][] parts)
		{
			int length = 0;
			for(int i = 0; i < parts.Length; ++i)
				length += parts[i].Length;

			byte[] result = new byte[length];
			int offset = 0;
			for(int i = 0; i < parts.Length; ++i)
			{
				Buffer.BlockCopy(parts[i], 0, result, offset, parts[i].Length);
				offset += parts[i].Length;
			}

			return result;
		}
		#endregion

		#region nested types
		private sealed class LogBitPacker
		{
			#region fields
			private byte _currentByte;
			private int _bitsInCurrentByte;
			#endregion

			#region methods
			public void Append(
				Code bits,
				SHA256 sha256
			)
			{
				for(int i = 0; i < bits.Length; ++i)
				{
					if(bits[i] == Bit.One)
						_currentByte |= (byte)(1 << _bitsInCurrentByte);

					_bitsInCurrentByte++;
					if(_bitsInCurrentByte == 8)
					{
						byte[] emitted = new byte[] { _currentByte };
						sha256.TransformBlock(emitted, 0, 1, null, 0);
						_currentByte = 0;
						_bitsInCurrentByte = 0;
					}
				}
			}

			public void Flush(SHA256 sha256)
			{
				if(_bitsInCurrentByte == 0)
					return;

				byte[] emitted = new byte[] { _currentByte };
				sha256.TransformBlock(emitted, 0, 1, null, 0);
				_currentByte = 0;
				_bitsInCurrentByte = 0;
			}
			#endregion
		}
		#endregion
	}
}
