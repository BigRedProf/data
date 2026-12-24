using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// A decode buffer of exact committed bits. Deliveries advance a head offset
	/// instead of recopying the remaining suffix on every scribble.
	/// </summary>
	internal sealed class StoryBitBuffer
	{
		#region constants
		private const int CompactHeadBits = 4096;
		private const int MinimumCapacityBits = 64;
		#endregion

		#region fields
		private byte[] _bytes;
		private int _headBit;
		private int _length;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty buffer.
		/// </summary>
		public StoryBitBuffer()
		{
			_bytes = Array.Empty<byte>();
			_headBit = 0;
			_length = 0;
		}
		#endregion

		#region properties
		/// <summary>
		/// The number of buffered bits still available for decoding.
		/// </summary>
		public int Length
		{
			get
			{
				return _length;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns the bit at <paramref name="relativeOffset"/> from the current head.
		/// </summary>
		/// <param name="relativeOffset">The offset from the first remaining bit.</param>
		/// <returns>The requested bit.</returns>
		public Bit GetBit(int relativeOffset)
		{
			if(relativeOffset < 0 || relativeOffset >= _length)
			{
				throw new ArgumentOutOfRangeException(
					nameof(relativeOffset),
					"The bit offset must be within the buffered length."
				);
			}

			int absoluteOffset = _headBit + relativeOffset;
			int mask = 1 << (absoluteOffset % 8);
			if((_bytes[absoluteOffset / 8] & mask) == 0)
				return 0;

			return 1;
		}

		/// <summary>
		/// Appends every bit of <paramref name="content"/>.
		/// </summary>
		/// <param name="content">The bits to append. Must not be null.</param>
		public void Append(Code content)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			if(content.Length == 0)
				return;

			int newLength = checked(_length + content.Length);
			if(newLength > Code.MaxLength)
			{
				throw new InvalidOperationException(
					"A Story decode buffer cannot exceed Code.MaxLength bits."
				);
			}

			EnsureCapacity(checked(_headBit + newLength));
			for(int i = 0; i < content.Length; ++i)
				SetBit(_headBit + _length + i, content[i]);

			_length = newLength;
		}

		/// <summary>
		/// Drops the first <paramref name="bitCount"/> bits after a successful delivery.
		/// </summary>
		/// <param name="bitCount">The number of bits to drop.</param>
		public void DropPrefix(int bitCount)
		{
			if(bitCount < 0 || bitCount > _length)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitCount),
					"The drop count must be within the buffered length."
				);
			}

			if(bitCount == 0)
				return;

			_headBit += bitCount;
			_length -= bitCount;
			if(_length == 0)
			{
				_headBit = 0;
				return;
			}

			if(_headBit >= CompactHeadBits && _headBit >= _length)
				Compact();
		}
		#endregion

		#region private methods
		private void EnsureCapacity(int requiredBits)
		{
			int currentCapacityBits = _bytes.Length * 8;
			if(requiredBits <= currentCapacityBits)
				return;

			if(_headBit > 0)
			{
				int headBeforeCompact = _headBit;
				Compact();
				requiredBits -= headBeforeCompact;
				currentCapacityBits = _bytes.Length * 8;
				if(requiredBits <= currentCapacityBits)
					return;
			}

			int grownCapacityBits = currentCapacityBits == 0
				? MinimumCapacityBits
				: currentCapacityBits;
			while(grownCapacityBits < requiredBits)
			{
				int doubled = grownCapacityBits * 2;
				if(doubled < grownCapacityBits)
				{
					grownCapacityBits = requiredBits;
					break;
				}

				grownCapacityBits = doubled;
			}

			if(grownCapacityBits > Code.MaxLength)
				grownCapacityBits = Code.MaxLength;

			int grownByteCount = (grownCapacityBits + 7) / 8;
			byte[] grown = new byte[grownByteCount];
			int occupiedByteCount = (_headBit + _length + 7) / 8;
			if(occupiedByteCount > 0)
				Array.Copy(_bytes, 0, grown, 0, occupiedByteCount);

			_bytes = grown;
		}

		private void Compact()
		{
			if(_headBit == 0)
				return;

			byte[] compacted = new byte[_bytes.Length];
			for(int i = 0; i < _length; ++i)
			{
				Bit bit = GetBit(i);
				if(bit == 1)
					compacted[i / 8] |= (byte)(1 << (i % 8));
			}

			_bytes = compacted;
			_headBit = 0;
		}

		private void SetBit(
			int absoluteOffset,
			Bit bit
		)
		{
			int byteIndex = absoluteOffset / 8;
			int mask = 1 << (absoluteOffset % 8);
			if(bit == 1)
				_bytes[byteIndex] |= (byte)mask;
			else
				_bytes[byteIndex] &= (byte)~mask;
		}
		#endregion
	}
}
