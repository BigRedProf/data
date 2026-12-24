using BigRedProf.Data.Core;
using System;
using System.Diagnostics;
using System.IO;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Bounded packing, unpacking, and transfer of logical Code bits.
	/// </summary>
	internal static class VaultBitTransfer
	{
		#region constants
		internal const int ChunkBitCount = 4096;
		#endregion

		#region functions
		/// <summary>
		/// Packed byte count for a nonnegative bit length, using checked arithmetic.
		/// </summary>
		/// <param name="bitLength">Logical length in bits.</param>
		/// <returns>The number of packed bytes, including a partial final byte.</returns>
		public static int GetPackedByteCount(long bitLength)
		{
			long byteCount = GetPackedByteCount64(bitLength);
			if (byteCount > int.MaxValue)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Packed byte count exceeds the supported buffer size.");

			return (int)byteCount;
		}

		/// <summary>
		/// Packed byte count as a 64-bit value, for streaming paths that do not
		/// materialize the whole Code in one buffer.
		/// </summary>
		/// <param name="bitLength">Logical length in bits.</param>
		/// <returns>The number of packed bytes, including a partial final byte.</returns>
		public static long GetPackedByteCount64(long bitLength)
		{
			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			return checked((bitLength + 7) / 8);
		}

		/// <summary>
		/// Consume exactly <paramref name="bitLength"/> bits from <paramref name="source"/>
		/// and write canonical packed bytes to <paramref name="destination"/> using a
		/// bounded buffer. The caller owns both streams.
		/// </summary>
		/// <param name="source">The bit source. Left open.</param>
		/// <param name="bitLength">Exact bits to consume.</param>
		/// <param name="destination">The packed-byte destination. Left open.</param>
		/// <param name="onPackedBytes">Optional callback after each packed write, used for incremental hashing.</param>
		public static void CopySourceToPackedStream(
			BitStream source,
			long bitLength,
			Stream destination,
			Action<byte[], int, int>? onPackedBytes
		)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));
			if (destination == null)
				throw new ArgumentNullException(nameof(destination));
			if (!source.CanRead)
				throw new ArgumentException("The source stream does not support reading.", nameof(source));
			if (!destination.CanWrite)
				throw new ArgumentException("The destination stream does not support writing.", nameof(destination));
			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			byte[] buffer = new byte[ChunkBitCount / 8 + 2];
			int bufferedByteCount = 0;
			byte currentByte = 0;
			int offsetIntoCurrentByte = 0;
			long remaining = bitLength;

			while (remaining > 0)
			{
				int chunkBitCount = remaining > ChunkBitCount ? ChunkBitCount : (int)remaining;
				Code chunk;
				try
				{
					chunk = source.ReadBits(chunkBitCount);
				}
				catch (EndOfStreamException exception)
				{
					throw new VaultTransferException(
						"The source ended before the declared bit length.",
						exception
					);
				}
				catch (VaultException)
				{
					throw;
				}
				catch (Exception exception)
				{
					throw new VaultTransferException(
						"The source transfer failed before the declared bit length.",
						exception
					);
				}

				if (chunk.Length != chunkBitCount)
				{
					throw new VaultTransferException(
						"The source returned fewer bits than requested."
					);
				}

				for (int i = 0; i < chunk.Length; ++i)
				{
					if (chunk[i] == 1)
						currentByte |= (byte)(1 << offsetIntoCurrentByte);

					++offsetIntoCurrentByte;
					if (offsetIntoCurrentByte == 8)
					{
						buffer[bufferedByteCount] = currentByte;
						++bufferedByteCount;
						currentByte = 0;
						offsetIntoCurrentByte = 0;

						if (bufferedByteCount == buffer.Length)
						{
							FlushPackedBuffer(destination, buffer, bufferedByteCount, onPackedBytes);
							bufferedByteCount = 0;
						}
					}
				}

				remaining -= chunkBitCount;
			}

			if (offsetIntoCurrentByte != 0)
			{
				buffer[bufferedByteCount] = currentByte;
				++bufferedByteCount;
			}

			if (bufferedByteCount > 0)
				FlushPackedBuffer(destination, buffer, bufferedByteCount, onPackedBytes);
		}

		/// <summary>
		/// Read exactly the packed bytes for <paramref name="bitLength"/> from
		/// <paramref name="source"/> and write those bits to <paramref name="destination"/>
		/// using a bounded buffer. Extra trailing packed bytes are treated as corruption.
		/// </summary>
		/// <param name="source">The packed-byte source. Left open.</param>
		/// <param name="bitLength">Exact logical length in bits.</param>
		/// <param name="destination">The bit destination. Left open.</param>
		/// <param name="onChunkWritten">Optional callback after each chunk, used by the fault seam.</param>
		public static void CopyPackedStreamToDestination(
			Stream source,
			long bitLength,
			BitStream destination,
			Action? onChunkWritten
		)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));
			if (destination == null)
				throw new ArgumentNullException(nameof(destination));
			if (!source.CanRead)
				throw new ArgumentException("The source stream does not support reading.", nameof(source));
			if (!destination.CanWrite)
				throw new ArgumentException("The destination stream does not support writing.", nameof(destination));
			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			long remainingBits = bitLength;
			byte[] buffer = new byte[ChunkBitCount / 8];

			while (remainingBits > 0)
			{
				int chunkBitCount = remainingBits > ChunkBitCount ? ChunkBitCount : (int)remainingBits;
				int chunkByteCount = (chunkBitCount + 7) / 8;
				int readByteCount;
				try
				{
					readByteCount = ReadFull(source, buffer, chunkByteCount);
				}
				catch (IOException)
				{
					throw;
				}
				catch (UnauthorizedAccessException)
				{
					throw;
				}

				if (readByteCount != chunkByteCount)
				{
					throw new VaultIntegrityException(
						"Stored packed bytes ended before the declared bit length."
					);
				}

				if (remainingBits == chunkBitCount)
				{
					int usedBitsInLastByte = (int)(chunkBitCount % 8);
					if (usedBitsInLastByte != 0)
						buffer[chunkByteCount - 1] &= (byte)((1 << usedBitsInLastByte) - 1);
				}

				try
				{
					Code chunk = ExtractCode(buffer, 0, chunkBitCount);
					destination.WriteBits(chunk);
				}
				catch (VaultException)
				{
					throw;
				}
				catch (ArgumentOutOfRangeException)
				{
					throw;
				}
				catch (Exception exception)
				{
					throw new VaultTransferException(
						"The destination transfer failed before the complete Code was written.",
						exception
					);
				}

				remainingBits -= chunkBitCount;

				if (onChunkWritten != null)
					onChunkWritten();
			}

			try
			{
				if (source.ReadByte() != -1)
				{
					throw new VaultIntegrityException(
						"Stored packed bytes are longer than the declared bit length."
					);
				}
			}
			catch (VaultException)
			{
				throw;
			}
			catch (IOException)
			{
				throw;
			}

			try
			{
				destination.Flush();
			}
			catch (VaultException)
			{
				throw;
			}
			catch (Exception exception)
			{
				throw new VaultTransferException(
					"The destination transfer failed before the complete Code was written.",
					exception
				);
			}
		}

		/// <summary>
		/// Consume exactly <paramref name="bitLength"/> bits from <paramref name="source"/>
		/// into a canonical packed buffer. A truncated source fails without returning
		/// a partial buffer to the caller.
		/// </summary>
		/// <param name="source">The bit source. Left open.</param>
		/// <param name="bitLength">Exact bits to consume.</param>
		/// <returns>Packed bytes with unused high bits of the last byte zeroed.</returns>
		public static byte[] ReadExactPacked(BitStream source, long bitLength)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));
			if (!source.CanRead)
				throw new ArgumentException("The source stream does not support reading.", nameof(source));

			int packedByteCount = GetPackedByteCount(bitLength);
			byte[] packedBytes = new byte[packedByteCount];
			long remaining = bitLength;
			long writtenBits = 0;

			try
			{
				while (remaining > 0)
				{
					int chunkBitCount = remaining > ChunkBitCount ? ChunkBitCount : (int)remaining;
					Code chunk = source.ReadBits(chunkBitCount);
					if (chunk.Length != chunkBitCount)
					{
						throw new VaultTransferException(
							"The source returned fewer bits than requested."
						);
					}

					AppendCode(packedBytes, writtenBits, chunk);
					writtenBits += chunkBitCount;
					remaining -= chunkBitCount;
				}
			}
			catch (EndOfStreamException exception)
			{
				throw new VaultTransferException(
					"The source ended before the declared bit length.",
					exception
				);
			}
			catch (VaultException)
			{
				throw;
			}
			catch (Exception exception)
			{
				throw new VaultTransferException(
					"The source transfer failed before the declared bit length.",
					exception
				);
			}

			ZeroUnusedBits(packedBytes, bitLength);
			return packedBytes;
		}

		/// <summary>
		/// Write exactly <paramref name="bitLength"/> bits from a packed buffer to
		/// <paramref name="destination"/>. The destination is left open.
		/// </summary>
		/// <param name="destination">The bit destination.</param>
		/// <param name="packedBytes">Canonical packed bytes.</param>
		/// <param name="bitLength">Exact bits to write.</param>
		/// <param name="onChunkWritten">Optional callback after each chunk, used by the fault seam.</param>
		public static void WriteExact(
			BitStream destination,
			byte[] packedBytes,
			long bitLength,
			Action? onChunkWritten
		)
		{
			if (destination == null)
				throw new ArgumentNullException(nameof(destination));
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			if (!destination.CanWrite)
				throw new ArgumentException("The destination stream does not support writing.", nameof(destination));

			int packedByteCount = GetPackedByteCount(bitLength);
			if (packedBytes.Length < packedByteCount)
			{
				throw new VaultIntegrityException(
					"Packed bytes are shorter than the declared bit length."
				);
			}

			long remaining = bitLength;
			long offset = 0;

			try
			{
				while (remaining > 0)
				{
					int chunkBitCount = remaining > ChunkBitCount ? ChunkBitCount : (int)remaining;
					Code chunk = ExtractCode(packedBytes, offset, chunkBitCount);
					destination.WriteBits(chunk);
					offset += chunkBitCount;
					remaining -= chunkBitCount;

					if (onChunkWritten != null)
						onChunkWritten();
				}

				destination.Flush();
			}
			catch (VaultException)
			{
				throw;
			}
			catch (ArgumentOutOfRangeException)
			{
				throw;
			}
			catch (Exception exception)
			{
				throw new VaultTransferException(
					"The destination transfer failed before the complete Code was written.",
					exception
				);
			}
		}

		/// <summary>
		/// Build an in-memory <see cref="Code"/> from packed bytes when the length
		/// fits Core's in-memory limit.
		/// </summary>
		/// <param name="packedBytes">Canonical packed bytes.</param>
		/// <param name="bitLength">Exact logical length.</param>
		/// <returns>The Code.</returns>
		public static Code ToCode(byte[] packedBytes, long bitLength)
		{
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			if (bitLength > Code.MaxLength)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitLength),
					"The Code exceeds the in-memory Code.MaxLength. Use the streaming Retrieve overload."
				);
			}

			int packedByteCount = GetPackedByteCount(bitLength);
			if (packedBytes.Length < packedByteCount)
			{
				throw new VaultIntegrityException(
					"Packed bytes are shorter than the declared bit length."
				);
			}

			byte[] copy = new byte[packedByteCount];
			Array.Copy(packedBytes, 0, copy, 0, packedByteCount);
			ZeroUnusedBits(copy, bitLength);
			return new Code(copy, (int)bitLength);
		}

		/// <summary>
		/// Copy a Code into a canonical packed buffer.
		/// </summary>
		/// <param name="code">The Code.</param>
		/// <returns>Packed bytes.</returns>
		public static byte[] PackCode(Code code)
		{
			if (code == null)
				throw new ArgumentNullException(nameof(code));
			byte[] packedBytes = code.ToByteArray();
			ZeroUnusedBits(packedBytes, code.Length);
			return packedBytes;
		}

		private static void FlushPackedBuffer(
			Stream destination,
			byte[] buffer,
			int count,
			Action<byte[], int, int>? onPackedBytes
		)
		{
			destination.Write(buffer, 0, count);
			if (onPackedBytes != null)
				onPackedBytes(buffer, 0, count);
		}

		private static int ReadFull(Stream source, byte[] buffer, int count)
		{
			int total = 0;
			while (total < count)
			{
				int read = source.Read(buffer, total, count - total);
				if (read == 0)
					return total;
				total += read;
			}

			return total;
		}

		private static void AppendCode(byte[] packedBytes, long bitOffset, Code chunk)
		{
			Debug.Assert(packedBytes != null, "packedBytes must not be null.");
			Debug.Assert(chunk != null, "chunk must not be null.");

			for (int i = 0; i < chunk.Length; ++i)
			{
				if (chunk[i] == 1)
				{
					long absolute = bitOffset + i;
					int byteIndex = (int)(absolute / 8);
					int bitIndex = (int)(absolute % 8);
					packedBytes[byteIndex] |= (byte)(1 << bitIndex);
				}
			}
		}

		private static Code ExtractCode(byte[] packedBytes, long bitOffset, int bitCount)
		{
			Debug.Assert(packedBytes != null, "packedBytes must not be null.");
			Debug.Assert(bitCount >= 0, "bitCount must be nonnegative.");

			if (bitCount == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(bitCount);
			for (int i = 0; i < bitCount; ++i)
			{
				long absolute = bitOffset + i;
				int byteIndex = (int)(absolute / 8);
				int bitIndex = (int)(absolute % 8);
				int mask = 1 << bitIndex;
				builder[i] = (packedBytes[byteIndex] & mask) == 0 ? 0 : 1;
			}

			return builder.Build();
		}

		private static void ZeroUnusedBits(byte[] packedBytes, long bitLength)
		{
			Debug.Assert(packedBytes != null, "packedBytes must not be null.");

			if (packedBytes.Length == 0)
				return;

			int usedBitsInLastByte = (int)(bitLength % 8);
			if (usedBitsInLastByte != 0)
			{
				int lastIndex = packedBytes.Length - 1;
				packedBytes[lastIndex] &= (byte)((1 << usedBitsInLastByte) - 1);
			}
		}
		#endregion
	}
}
