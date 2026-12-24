using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Write-only <see cref="BitStream"/> that hashes retrieved bits incrementally.
	/// Retains only a partial byte, the hasher state, and the logical bit count.
	/// </summary>
	internal sealed class VaultHashingBitStream : BitStream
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
		private readonly VaultVerifier.VaultIdentityHasher _hasher;
		private readonly MultihashAlgorithm _algorithm;
		private byte _currentByte;
		private int _offsetIntoCurrentByte;
		private long _bitLength;
		private byte[]? _digest;
		#endregion

		#region constructors
		public VaultHashingBitStream(MultihashAlgorithm algorithm)
		{
			VaultVerifier.EnsureSupportedAlgorithm(algorithm);
			_algorithm = algorithm;
			_hasher = new VaultVerifier.VaultIdentityHasher(algorithm);
			_currentByte = 0;
			_offsetIntoCurrentByte = 0;
			_bitLength = 0;
			_digest = null;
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
		/// Finalize the identity after a successful retrieval. aligned Codes hash
		/// raw packed bytes; partial Codes use H(H(rawBytes) || H(length_be_64)).
		/// </summary>
		/// <returns>The digest of the retrieved bits.</returns>
		public byte[] Complete()
		{
			ThrowIfDisposed();
			ThrowIfFaulted();

			if (_digest != null)
				return _digest;

			if (_offsetIntoCurrentByte != 0)
			{
				byte[] lastByte = new byte[] { _currentByte };
				_hasher.AppendPackedBytes(lastByte, 0, 1);
				_offsetIntoCurrentByte = 0;
				_currentByte = 0;
			}

			_digest = _hasher.FinalizeDigest(_bitLength);
			return _digest;
		}

		/// <summary>
		/// True when the completed digest matches <paramref name="expected"/>.
		/// </summary>
		/// <param name="expected">The requested identity.</param>
		/// <returns>True on a match.</returns>
		public bool Matches(Multihash expected)
		{
			VaultVerifier.EnsureSupportedIdentity(expected);
			byte[] digest = Complete();
			return VaultVerifier.DigestsEqual(expected.Digest, digest);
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
			if (_digest != null)
				throw new InvalidOperationException("The hashing destination has already been finalized.");

			if (code.Length == 0)
				return;

			RunIo(
				delegate()
				{
					AppendCode(code);
					_bitLength = checked(_bitLength + code.Length);
					AdvancePosition(code.Length);
				}
			);
		}

		public override void AlignToNextByteBoundary()
		{
			PrepareOperation();
			throw new NotSupportedException(
				"A hashing destination cannot align, because padding would change the Code identity."
			);
		}

		public override void Flush()
		{
			base.Flush();
		}
		#endregion

		#region BitStream methods (dispose)
		protected override void Dispose(bool disposing)
		{
			if (!disposing)
				return;

			_hasher.Dispose();
		}
		#endregion

		#region private methods
		private void AppendCode(Code code)
		{
			int bitIndex = 0;
			if (_offsetIntoCurrentByte == 0)
			{
				int fullByteCount = code.Length / 8;
				if (fullByteCount > 0)
				{
					byte[] fullBytes = new byte[fullByteCount];
					code.CopyTo(fullBytes, 0, 0, fullByteCount);
					_hasher.AppendPackedBytes(fullBytes, 0, fullByteCount);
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
				byte[] completed = new byte[] { _currentByte };
				_hasher.AppendPackedBytes(completed, 0, 1);
				_currentByte = 0;
				_offsetIntoCurrentByte = 0;
			}
		}
		#endregion
	}
}
