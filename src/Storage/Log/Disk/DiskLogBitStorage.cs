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

			CodeBuilder builder = new CodeBuilder(bitCount);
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

				for(int i = 0; i < chunk.Length; ++i)
					builder[written + i] = chunk[i];

				written += chunk.Length;
				current = LogSegmentMath.AddBitCount(current, chunk.Length);
				remaining -= chunk.Length;
			}

			return builder.Build();
		}

		/// <summary>
		/// Writes a staging copy of one segment covering the supplied committed bits.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="stagingPath">The staging file path. Must not be null.</param>
		/// <param name="segmentNumber">The segment number.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="previousCommittedBitLength">The committed length before this append.</param>
		/// <param name="newCommittedBitLength">The committed length after this append.</param>
		/// <param name="appendStartOffset">The append start offset.</param>
		/// <param name="content">The bits being appended. Must not be null.</param>
		public static void WriteStagingSegment(
			string logDirectory,
			string stagingPath,
			long segmentNumber,
			long segmentCapacityBits,
			long previousCommittedBitLength,
			long newCommittedBitLength,
			long appendStartOffset,
			Code content
		)
		{
			if(logDirectory == null)
				throw new ArgumentNullException(nameof(logDirectory));
			if(stagingPath == null)
				throw new ArgumentNullException(nameof(stagingPath));
			if(content == null)
				throw new ArgumentNullException(nameof(content));

			long segmentStart = LogSegmentMath.GetSegmentStartOffset(
				segmentNumber,
				segmentCapacityBits
			);
			long previousBits = GetCommittedBitsInSegment(
				segmentNumber,
				previousCommittedBitLength,
				segmentCapacityBits
			);
			long newBits = GetCommittedBitsInSegment(
				segmentNumber,
				newCommittedBitLength,
				segmentCapacityBits
			);

			using(FileStream destination = new FileStream(
				stagingPath,
				FileMode.Create,
				FileAccess.Write,
				FileShare.None
			))
			{
				PackedBitWriter writer = new PackedBitWriter(destination);
				long copied = 0;
				while(copied < previousBits)
				{
					int take = RemainingChunk(previousBits - copied);
					Code chunk = ReadSegmentBits(
						logDirectory,
						segmentNumber,
						copied,
						take,
						previousBits
					);
					writer.Append(chunk);
					copied += take;
				}

				long appendEnd = LogSegmentMath.AddBitCount(appendStartOffset, content.Length);
				long copyFrom = segmentStart + previousBits;
				if(copyFrom < segmentStart)
					copyFrom = segmentStart;
				if(copyFrom < appendStartOffset)
					copyFrom = appendStartOffset;

				long copyTo = segmentStart + newBits;
				if(copyTo > appendEnd)
					copyTo = appendEnd;

				long relative = copyFrom - appendStartOffset;
				long toCopy = copyTo - copyFrom;
				long copiedNew = 0;
				while(copiedNew < toCopy)
				{
					int take = RemainingChunk(toCopy - copiedNew);
					Code chunk = content[(int)(relative + copiedNew), take];
					writer.Append(chunk);
					copiedNew += take;
				}

				writer.Flush();
				destination.Flush(true);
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

			CodeBuilder builder = new CodeBuilder(bitCount);
			for(int i = 0; i < bitCount; ++i)
			{
				long absolute = positionInSegment + i;
				int byteIndex = (int)((absolute / 8) - startByte);
				int mask = 1 << (int)(absolute % 8);
				builder[i] = (packed[byteIndex] & mask) == 0 ? Bit.Zero : Bit.One;
			}

			return builder.Build();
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

		private static int RemainingChunk(long remaining)
		{
			if(remaining > DiskLogLayout.StreamChunkBits)
				return DiskLogLayout.StreamChunkBits;

			return (int)remaining;
		}
		#endregion

		#region nested types
		private sealed class PackedBitWriter
		{
			#region fields
			private readonly Stream _stream;
			private byte _currentByte;
			private int _bitsInCurrentByte;
			#endregion

			#region constructors
			public PackedBitWriter(Stream stream)
			{
				_stream = stream;
				_currentByte = 0;
				_bitsInCurrentByte = 0;
			}
			#endregion

			#region methods
			public void Append(Code bits)
			{
				for(int i = 0; i < bits.Length; ++i)
				{
					if(bits[i] == Bit.One)
						_currentByte |= (byte)(1 << _bitsInCurrentByte);

					_bitsInCurrentByte++;
					if(_bitsInCurrentByte == 8)
					{
						_stream.WriteByte(_currentByte);
						_currentByte = 0;
						_bitsInCurrentByte = 0;
					}
				}
			}

			public void Flush()
			{
				if(_bitsInCurrentByte == 0)
					return;

				_stream.WriteByte(_currentByte);
				_currentByte = 0;
				_bitsInCurrentByte = 0;
			}
			#endregion
		}
		#endregion
	}
}
