using BigRedProf.Data.Core;
using System;
using System.IO;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Packed-bit segment files. Each logical segment restarts bit indexing at zero.
	/// </summary>
	internal static class DiskLogBitStorage
	{
		#region functions
		/// <summary>
		/// Reads an exact committed range, streaming across segment files.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="committedBitLength">The committed length fence.</param>
		/// <param name="bitOffset">The starting offset.</param>
		/// <param name="bitCount">The exact bit count.</param>
		/// <returns>The requested bits.</returns>
		public static Code ReadExactly(
			string logDirectory,
			long segmentCapacityBits,
			long committedBitLength,
			long bitOffset,
			int bitCount
		)
		{
			if(logDirectory == null)
				throw new ArgumentNullException(nameof(logDirectory));
			if(bitCount <= 0)
			{
				throw new LogInvalidRangeException(
					"An exact read requires a positive bit count."
				);
			}

			if(bitCount > Code.MaxLength)
			{
				throw new LogInvalidRangeException(
					"A single read cannot exceed Code.MaxLength bits."
				);
			}

			if(bitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Bit offset cannot be negative."
				);
			}

			long endOffset = LogSegmentMath.AddBitCount(bitOffset, bitCount);
			if(endOffset > committedBitLength)
				throw new LogReplicaBehindException(endOffset, committedBitLength);

			byte[] result = new byte[(int)DiskLogLayout.GetPackedByteCount(bitCount)];
			int written = 0;
			long remaining = bitCount;
			long current = bitOffset;
			while(remaining > 0)
			{
				long segmentNumber = LogSegmentMath.GetSegmentNumber(current, segmentCapacityBits);
				long segmentStart = LogSegmentMath.GetSegmentStartOffset(
					segmentNumber,
					segmentCapacityBits
				);
				long positionInSegment = current - segmentStart;
				long bitsLeftInSegment = segmentCapacityBits - positionInSegment;
				int take = remaining > bitsLeftInSegment ? (int)bitsLeftInSegment : (int)remaining;
				if(take > DiskLogLayout.StreamChunkBits)
					take = DiskLogLayout.StreamChunkBits;

				Code chunk = ReadSegmentBits(
					logDirectory,
					segmentNumber,
					positionInSegment,
					take,
					GetCommittedBitsInSegment(
						segmentNumber,
						committedBitLength,
						segmentCapacityBits
					)
				);

				BitCopy.Copy(chunk.AsSpan(), 0, result, written, chunk.Length);

				written += chunk.Length;
				current = LogSegmentMath.AddBitCount(current, chunk.Length);
				remaining -= chunk.Length;
			}

			return new Code(result, bitCount);
		}

		/// <summary>
		/// Writes finished blocks at their final position and makes them durable. Nothing refers
		/// to them until the manifest commits, and no committed byte is ever written again.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentNumber">The segment number.</param>
		/// <param name="positionInSegment">The byte-aligned bit position in the segment.</param>
		/// <param name="content">The packed source bytes. Must not be null.</param>
		/// <param name="contentBit">The first source bit.</param>
		/// <param name="bitCount">The bits to write.</param>
		public static void WriteBlocks(
			string logDirectory,
			long segmentNumber,
			long positionInSegment,
			byte[] content,
			long contentBit,
			long bitCount
		)
		{
			if(logDirectory == null)
				throw new ArgumentNullException(nameof(logDirectory));
			if(content == null)
				throw new ArgumentNullException(nameof(content));

			byte[] packed = new byte[(int)DiskLogLayout.GetPackedByteCount(bitCount)];
			BitCopy.Copy(content, contentBit, packed, 0, bitCount);
			using(FileStream stream = new FileStream(
				DiskLogLayout.GetSegmentPath(logDirectory, segmentNumber),
				FileMode.OpenOrCreate,
				FileAccess.Write,
				FileShare.ReadWrite | FileShare.Delete
			))
			{
				stream.Seek(positionInSegment / 8, SeekOrigin.Begin);
				stream.Write(packed, 0, packed.Length);
				stream.Flush(true);
			}
		}

		/// <summary>
		/// Returns the committed bit count stored in one segment at the given length.
		/// </summary>
		/// <param name="segmentNumber">The segment number.</param>
		/// <param name="committedBitLength">The committed length.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <returns>The bit count in that segment.</returns>
		public static long GetCommittedBitsInSegment(
			long segmentNumber,
			long committedBitLength,
			long segmentCapacityBits
		)
		{
			long segmentStart = LogSegmentMath.GetSegmentStartOffset(
				segmentNumber,
				segmentCapacityBits
			);
			if(committedBitLength <= segmentStart)
				return 0;

			long available = committedBitLength - segmentStart;
			if(available > segmentCapacityBits)
				return segmentCapacityBits;

			return available;
		}

		/// <summary>
		/// Verifies that committed segment files cover the committed length without inventing bits.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="committedBitLength">The committed length.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		public static void RequireCommittedCoverage(
			string logDirectory,
			long committedBitLength,
			long segmentCapacityBits
		)
		{
			if(committedBitLength == 0)
				return;

			long lastSegment = LogSegmentMath.GetSegmentNumber(
				committedBitLength - 1,
				segmentCapacityBits
			);

			for(long segmentNumber = 0; segmentNumber <= lastSegment; ++segmentNumber)
			{
				long bits = GetCommittedBitsInSegment(
					segmentNumber,
					committedBitLength,
					segmentCapacityBits
				);
				RequireSegmentFileCovers(logDirectory, segmentNumber, bits);
			}
		}
		#endregion

		#region private methods
		private static Code ReadSegmentBits(
			string logDirectory,
			long segmentNumber,
			long positionInSegment,
			int bitCount,
			long committedBitsInSegment
		)
		{
			if(bitCount <= 0)
				return new Code(0);

			long end = LogSegmentMath.AddBitCount(positionInSegment, bitCount);
			if(end > committedBitsInSegment)
			{
				throw new LogCorruptStorageException(
					"A committed read requested bits past the segment fence."
				);
			}

			string path = DiskLogLayout.GetSegmentPath(logDirectory, segmentNumber);
			if(!DiskLogLayout.FileExists(path))
			{
				throw new LogCorruptStorageException(
					"A committed segment file is missing."
				);
			}

			long startByte = positionInSegment / 8;
			long endByteExclusive = DiskLogLayout.GetPackedByteCount(end);
			int byteCount = (int)(endByteExclusive - startByte);
			byte[] packed = new byte[byteCount];

			try
			{
				using(FileStream stream = new FileStream(
					path,
					FileMode.Open,
					FileAccess.Read,
					FileShare.ReadWrite | FileShare.Delete
				))
				{
					long requiredBytes = DiskLogLayout.GetPackedByteCount(committedBitsInSegment);
					if(stream.Length < requiredBytes)
					{
						throw new LogCorruptStorageException(
							"A committed segment file is shorter than the committed length."
						);
					}

					stream.Seek(startByte, SeekOrigin.Begin);
					int read = 0;
					while(read < packed.Length)
					{
						int chunk = stream.Read(packed, read, packed.Length - read);
						if(chunk == 0)
						{
							throw new LogCorruptStorageException(
								"A committed segment file ended during a read."
							);
						}

						read += chunk;
					}
				}
			}
			catch(LogException)
			{
				throw;
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read committed segment bits.",
					exception
				);
			}

			byte[] bits = new byte[(int)DiskLogLayout.GetPackedByteCount(bitCount)];
			BitCopy.Copy(packed, positionInSegment - (startByte * 8), bits, 0, bitCount);
			return new Code(bits, bitCount);
		}

		private static void RequireSegmentFileCovers(
			string logDirectory,
			long segmentNumber,
			long committedBits
		)
		{
			if(committedBits <= 0)
				return;

			string path = DiskLogLayout.GetSegmentPath(logDirectory, segmentNumber);
			if(!DiskLogLayout.FileExists(path))
			{
				throw new LogCorruptStorageException(
					"A committed segment file is missing."
				);
			}

			try
			{
				using(FileStream stream = new FileStream(
					path,
					FileMode.Open,
					FileAccess.Read,
					FileShare.ReadWrite | FileShare.Delete
				))
				{
					long requiredBytes = DiskLogLayout.GetPackedByteCount(committedBits);
					if(stream.Length < requiredBytes)
					{
						throw new LogCorruptStorageException(
							"A committed segment file is shorter than the committed length."
						);
					}
				}
			}
			catch(LogException)
			{
				throw;
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not inspect a committed segment file.",
					exception
				);
			}
		}
		#endregion
	}
}
