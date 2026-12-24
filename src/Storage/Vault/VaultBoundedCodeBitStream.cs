using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Write-only <see cref="BitStream"/> that buffers a Code only up to
	/// <see cref="Code.MaxLength"/>. A write that would exceed that limit throws
	/// before any bits past the limit are stored.
	/// </summary>
	internal sealed class VaultBoundedCodeBitStream : BitStream
	{
		#region static fields
		private static readonly byte[] _bitMask = new byte[]
		{
			0b00000001,
			0b00000010,
			0b00000100,
			0b00001000,
			0b00010000,
			0b00100000,
			0b01000000,
			0b10000000
		};
		#endregion

		#region fields
		private byte[] _packedBytes;
		private byte _currentByte;
		private int _offsetIntoCurrentByte;
		private int _completedByteCount;
		private long _bitLength;
		#endregion

		#region constructors
		public VaultBoundedCodeBitStream()
		{
			_packedBytes = Array.Empty<byte>();
			_currentByte = 0;
			_offsetIntoCurrentByte = 0;
			_completedByteCount = 0;
			_bitLength = 0;
		}
		#endregion

		#region properties
		public long BitLength
		{
			get
			{
				ThrowIfDisposed();
				return _bitLength;
			}
		}

		internal int PackedByteCapacity
		{
			get
			{
				return _packedBytes.Length;
			}
		}
		#endregion

		#region BitStream properties
		public override bool CanRead
		{
			get
			{
				return false;
			}
		}

		public override bool CanWrite
		{
			get
			{
				return !IsDisposed;
			}
		}

		public override bool CanSeek
		{
			get
			{
				return false;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// The bits written so far, at their exact length.
		/// </summary>
		/// <returns>An independent Code copy.</returns>
		public Code ToCode()
		{
			ThrowIfDisposed();
			ThrowIfFaulted();

			byte[] packedBytes = SnapshotPackedBytes();
			return VaultBitTransfer.ToCode(packedBytes, _bitLength);
		}
		#endregion

		#region BitStream methods
		public override Code ReadBits(int bitCount)
		{
			PrepareRead(bitCount);
			return new Code(0);
		}

		public override void WriteBits(Code code)
		{
			PrepareWrite(code);
			if (code.Length == 0)
				return;

			long nextLength = checked(_bitLength + code.Length);
			if (nextLength > Code.MaxLength)
			{
				throw new ArgumentOutOfRangeException(
					nameof(code),
					"The Code exceeds the in-memory Code.MaxLength. Use the streaming Retrieve overload."
				);
			}

			RunIo(
				delegate()
				{
					EnsureCapacity(nextLength);
					AppendCode(code);
					_bitLength = nextLength;
					AdvancePosition(code.Length);
				}
			);
		}

		public override void AlignToNextByteBoundary()
		{
			PrepareOperation();
			throw new NotSupportedException(
				"A bounded Code destination cannot align, because padding would change the retrieved length."
			);
		}

		public override void Flush()
		{
			base.Flush();
		}
		#endregion

		#region private methods
		private void EnsureCapacity(long bitLength)
		{
			int requiredByteCount = VaultBitTransfer.GetPackedByteCount(bitLength);
			if (_packedBytes.Length >= requiredByteCount)
				return;

			int maxByteCount = VaultBitTransfer.GetPackedByteCount(Code.MaxLength);
			int grownByteCount = _packedBytes.Length == 0 ? requiredByteCount : _packedBytes.Length * 2;
			if (grownByteCount < requiredByteCount)
				grownByteCount = requiredByteCount;
			if (grownByteCount > maxByteCount)
				grownByteCount = maxByteCount;

			byte[] grown = new byte[grownByteCount];
			if (_completedByteCount > 0)
				Array.Copy(_packedBytes, 0, grown, 0, _completedByteCount);
			if (_offsetIntoCurrentByte != 0)
				grown[_completedByteCount] = _currentByte;
			_packedBytes = grown;
		}

		private void AppendCode(Code code)
		{
			int bitIndex = 0;
			if (_offsetIntoCurrentByte == 0)
			{
				int fullByteCount = code.Length / 8;
				if (fullByteCount > 0)
				{
					code.CopyTo(_packedBytes, _completedByteCount, 0, fullByteCount);
					_completedByteCount += fullByteCount;
					bitIndex = fullByteCount * 8;
				}
			}

			while (bitIndex < code.Length)
			{
				WriteBit(code[bitIndex]);
				bitIndex++;
			}
		}

		private void WriteBit(Bit bit)
		{
			if (bit == 1)
			{
				byte bitMask = _bitMask[_offsetIntoCurrentByte];
				_currentByte |= bitMask;
			}

			++_offsetIntoCurrentByte;
			if (_offsetIntoCurrentByte == 8)
			{
				_packedBytes[_completedByteCount] = _currentByte;
				_completedByteCount++;
				_currentByte = 0;
				_offsetIntoCurrentByte = 0;
			}
			else
			{
				_packedBytes[_completedByteCount] = _currentByte;
			}
		}

		private byte[] SnapshotPackedBytes()
		{
			int packedByteCount = VaultBitTransfer.GetPackedByteCount(_bitLength);
			byte[] copy = new byte[packedByteCount];
			if (packedByteCount > 0)
				Array.Copy(_packedBytes, 0, copy, 0, packedByteCount);
			return copy;
		}
		#endregion
	}
}
