using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An append-only bit buffer used by the in-memory replica.
	/// </summary>
	internal sealed class LogBitBuffer
	{
		#region fields
		private byte[] _bytes;
		private long _length;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty buffer.
		/// </summary>
		public LogBitBuffer()
		{
			_bytes = Array.Empty<byte>();
			_length = 0;
		}
		#endregion

		#region properties
		/// <summary>
		/// The number of committed bits.
		/// </summary>
		public long Length
		{
			get
			{
				return _length;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Appends every bit of <paramref name="content"/> to the tail.
		/// </summary>
		/// <param name="content">The bits to append. Must not be null.</param>
		public void Append(Code content)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			if(content.Length == 0)
				return;

			long newLength = LogSegmentMath.AddBitCount(_length, content.Length);
			EnsureCapacity(newLength);

			for(int i = 0; i < content.Length; ++i)
			{
				SetBit(_length, content[i]);
				_length++;
			}
		}

		/// <summary>
		/// Reads an exact range of bits.
		/// </summary>
		/// <param name="bitOffset">The starting offset.</param>
		/// <param name="bitCount">The number of bits to read.</param>
		/// <returns>The requested bits.</returns>
		public Code Read(
			long bitOffset,
			int bitCount
		)
		{
			if(bitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Bit offset cannot be negative."
				);
			}

			if(bitCount < 0)
			{
				throw new LogInvalidRangeException(
					"Bit count cannot be negative."
				);
			}

			if(bitCount > Code.MaxLength)
			{
				throw new LogInvalidRangeException(
					"A single read cannot exceed Code.MaxLength bits."
				);
			}

			long endOffset = LogSegmentMath.AddBitCount(bitOffset, bitCount);
			if(endOffset > _length)
			{
				throw new LogInvalidRangeException(
					"The requested range extends past the committed length."
				);
			}

			if(bitCount == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(bitCount);
			for(int i = 0; i < bitCount; ++i)
				builder[i] = GetBit(bitOffset + i);

			return builder.Build();
		}
		#endregion

		#region private methods
		private void EnsureCapacity(long bitLength)
		{
			long requiredBytes = (bitLength + 7) / 8;
			if(requiredBytes <= _bytes.Length)
				return;

			long newSize = _bytes.Length == 0 ? 16 : _bytes.Length;
			while(newSize < requiredBytes)
			{
				long doubled = newSize * 2;
				if(doubled < newSize)
				{
					newSize = requiredBytes;
					break;
				}

				newSize = doubled;
			}

			if(newSize > int.MaxValue)
			{
				throw new LogInvalidRangeException(
					"The in-memory log exceeded the maximum buffer size."
				);
			}

			byte[] grown = new byte[(int)newSize];
			Array.Copy(_bytes, grown, _bytes.Length);
			_bytes = grown;
		}

		private Bit GetBit(long bitOffset)
		{
			int byteIndex = (int)(bitOffset / 8);
			int mask = 1 << (int)(bitOffset % 8);
			return (_bytes[byteIndex] & mask) == 0 ? Bit.Zero : Bit.One;
		}

		private void SetBit(
			long bitOffset,
			Bit bit
		)
		{
			int byteIndex = (int)(bitOffset / 8);
			int mask = 1 << (int)(bitOffset % 8);
			if(bit == Bit.One)
				_bytes[byteIndex] |= (byte)mask;
			else
				_bytes[byteIndex] &= (byte)~mask;
		}
		#endregion
	}
}
