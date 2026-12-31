using System;
using System.Diagnostics;
using System.IO;

namespace BigRedProf.Data.Core
{
	/// <summary>
	/// A read-only <see cref="BitStream"/> over an exact bit range. Unused padding bits in the
	/// final byte are never exposed as input, and <see cref="BitStream"/> fault semantics are
	/// preserved.
	/// </summary>
	public sealed class BoundedBitReader : BitStream
	{
		#region fields
		private readonly ReadOnlyMemory<byte> _bytes;
		private readonly int _bitOffset;
		private readonly int _bitLength;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a reader bounded to the exact length of <paramref name="code"/>.
		/// </summary>
		/// <param name="code">The code to read. Must not be null.</param>
		public BoundedBitReader(Code code)
		{
			if (code == null)
				throw new ArgumentNullException(nameof(code));

			_bytes = code.AsMemory();
			_bitOffset = 0;
			_bitLength = code.Length;
		}

		/// <summary>
		/// Creates a reader bounded to <paramref name="bitLength"/> bits starting at
		/// <paramref name="bitOffset"/> within <paramref name="bytes"/>, without copying the
		/// underlying buffer.
		/// </summary>
		/// <param name="bytes">The backing byte buffer containing the bit range.</param>
		/// <param name="bitOffset">Zero-based offset of the first readable bit.</param>
		/// <param name="bitLength">Exact number of readable bits.</param>
		public BoundedBitReader(
			ReadOnlyMemory<byte> bytes,
			int bitOffset,
			int bitLength
		)
		{
			if (bitOffset < 0)
				throw new ArgumentOutOfRangeException(nameof(bitOffset), "The bit offset cannot be negative.");

			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "The bit length cannot be negative.");

			long availableBits = (long)bytes.Length * 8;
			if (bitOffset > availableBits)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitOffset),
					"The bit offset exceeds the available bits."
				);
			}

			if ((long)bitOffset + bitLength > availableBits)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitLength),
					"The bit offset and length exceed the available bits."
				);
			}

			_bytes = bytes;
			_bitOffset = bitOffset;
			_bitLength = bitLength;
		}
		#endregion

		#region BitStream properties
		/// <inheritdoc/>
		public override bool CanRead
		{
			get
			{
				return !IsDisposed;
			}
		}

		/// <inheritdoc/>
		public override bool CanWrite
		{
			get
			{
				return false;
			}
		}

		/// <inheritdoc/>
		public override bool CanSeek
		{
			get
			{
				return false;
			}
		}
		#endregion

		#region BitStream methods
		/// <inheritdoc/>
		public override Code ReadBits(int bitCount)
		{
			PrepareRead(bitCount);
			if (bitCount == 0)
				return new Code(0);

			Code code = null!;
			RunIo(
				delegate()
				{
					long remaining = _bitLength - Position;
					if (bitCount > remaining)
						throw new EndOfStreamException();

					code = ReadExactBits(Position, bitCount);
					AdvancePosition(bitCount);
				}
			);

			return code;
		}

		/// <inheritdoc/>
		public override void WriteBits(Code code)
		{
			PrepareWrite(code);
		}

		/// <inheritdoc/>
		public override void AlignToNextByteBoundary()
		{
			PrepareOperation();

			int offsetIntoByte = (int)(Position % 8);
			if (offsetIntoByte == 0)
				return;

			int skipped = 8 - offsetIntoByte;
			RunIo(
				delegate()
				{
					long remaining = _bitLength - Position;
					if (skipped > remaining)
						throw new EndOfStreamException();

					AdvancePosition(skipped);
				}
			);
		}

		/// <inheritdoc/>
		public override void Flush()
		{
			// No I/O. The base method enforces the disposed and faulted checks.
			base.Flush();
		}
		#endregion

		#region private methods
		private Code ReadExactBits(
			long relativeBitOffset,
			int bitCount
		)
		{
			Debug.Assert(bitCount >= 1);
			Debug.Assert(relativeBitOffset >= 0);

			ReadOnlySpan<byte> span = _bytes.Span;
			long absoluteBitOffset = (long)_bitOffset + relativeBitOffset;
			if ((absoluteBitOffset % 8) == 0)
			{
				int startByte = (int)(absoluteBitOffset / 8);
				int fullBytes = bitCount / 8;
				int tailBits = bitCount % 8;
				int totalBytes = tailBits == 0 ? fullBytes : fullBytes + 1;
				byte[] resultBytes = new byte[totalBytes];
				if (fullBytes > 0)
					span.Slice(startByte, fullBytes).CopyTo(resultBytes);

				if (tailBits > 0)
				{
					byte mask = (byte)((1 << tailBits) - 1);
					resultBytes[fullBytes] = (byte)(span[startByte + fullBytes] & mask);
				}

				return new Code(resultBytes, bitCount);
			}

			CodeBuilder builder = new CodeBuilder(bitCount);
			for (int i = 0; i < bitCount; ++i)
			{
				long bitIndex = absoluteBitOffset + i;
				int byteIndex = (int)(bitIndex / 8);
				int mask = 1 << (int)(bitIndex % 8);
				builder[i] = (span[byteIndex] & mask) == 0 ? 0 : 1;
			}

			return builder.Build();
		}
		#endregion
	}
}
