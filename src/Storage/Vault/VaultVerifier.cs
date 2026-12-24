using BigRedProf.Data.Core;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Shared identity and integrity checks for Vault deposit and retrieval.
	/// Disk Vault and Preservation reuse this helper so every provider hashes
	/// the same packed bits and exact length as <see cref="Multihash.FromCode"/>.
	/// </summary>
	internal static class VaultVerifier
	{
		#region constants
		internal const MultihashAlgorithm DefaultAlgorithm = MultihashAlgorithm.Sha256;
		private const int Sha256DigestLength = 32;
		#endregion

		#region functions
		/// <summary>
		/// Reject algorithms this Vault profile does not support.
		/// </summary>
		/// <param name="algorithm">The algorithm to check.</param>
		public static void EnsureSupportedAlgorithm(MultihashAlgorithm algorithm)
		{
			if (algorithm != DefaultAlgorithm)
			{
				throw new ArgumentException(
					"Only the SHA-256 Vault identity profile is supported.",
					nameof(algorithm)
				);
			}
		}

		/// <summary>
		/// Reject a multihash whose algorithm is not supported.
		/// </summary>
		/// <param name="id">The identity to check.</param>
		public static void EnsureSupportedIdentity(Multihash id)
		{
			if (id == null)
				throw new ArgumentNullException(nameof(id));
			EnsureSupportedAlgorithm(id.Algorithm);
		}

		/// <summary>
		/// Compute the Vault identity of packed bits and an exact bit length.
		/// Matches <see cref="Multihash.FromCode"/> for every in-memory Code.
		/// </summary>
		/// <param name="packedBytes">Canonical packed bytes.</param>
		/// <param name="bitLength">Exact logical length in bits.</param>
		/// <returns>The multihash.</returns>
		public static Multihash ComputeIdentity(byte[] packedBytes, long bitLength)
		{
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			byte[] digest = ComputeDigest(packedBytes, bitLength, DefaultAlgorithm);
			return MultihashFromDigest(digest, DefaultAlgorithm);
		}

		/// <summary>
		/// Compute the Vault identity by streaming packed content. The hasher
		/// carries partial bytes and finalizes once at the logical end.
		/// </summary>
		/// <param name="packedBytes">Canonical packed bytes.</param>
		/// <param name="bitLength">Exact logical length in bits.</param>
		/// <param name="algorithm">The identity algorithm.</param>
		/// <returns>The raw digest of the Vault identity.</returns>
		public static byte[] ComputeDigest(
			byte[] packedBytes,
			long bitLength,
			MultihashAlgorithm algorithm
		)
		{
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			EnsureSupportedAlgorithm(algorithm);

			int packedByteCount = VaultBitTransfer.GetPackedByteCount(bitLength);
			if (packedBytes.Length < packedByteCount)
			{
				throw new VaultIntegrityException(
					"Packed bytes are shorter than the declared bit length."
				);
			}

			using (VaultIdentityHasher hasher = new VaultIdentityHasher(algorithm))
			{
				hasher.AppendPackedBytes(packedBytes, 0, packedByteCount);
				return hasher.FinalizeDigest(bitLength);
			}
		}

		/// <summary>
		/// True when packed bits and exact length produce <paramref name="expected"/>.
		/// </summary>
		/// <param name="expected">The claimed identity.</param>
		/// <param name="packedBytes">Canonical packed bytes.</param>
		/// <param name="bitLength">Exact logical length in bits.</param>
		/// <returns>True on a match.</returns>
		public static bool Matches(Multihash expected, byte[] packedBytes, long bitLength)
		{
			EnsureSupportedIdentity(expected);
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			byte[] actualDigest = ComputeDigest(packedBytes, bitLength, expected.Algorithm);
			return DigestsEqual(expected.Digest, actualDigest);
		}

		/// <summary>
		/// Require that packed bits and exact length produce <paramref name="expected"/>.
		/// </summary>
		/// <param name="expected">The claimed identity.</param>
		/// <param name="packedBytes">Canonical packed bytes.</param>
		/// <param name="bitLength">Exact logical length in bits.</param>
		public static void RequireMatch(Multihash expected, byte[] packedBytes, long bitLength)
		{
			if (!Matches(expected, packedBytes, bitLength))
			{
				throw new VaultIntegrityException(
					"The bits and bit length do not match the claimed multihash."
				);
			}
		}

		/// <summary>
		/// Require that two packed Codes are identical in length and bytes.
		/// </summary>
		/// <param name="leftBytes">First packed bytes.</param>
		/// <param name="leftLength">First bit length.</param>
		/// <param name="rightBytes">Second packed bytes.</param>
		/// <param name="rightLength">Second bit length.</param>
		public static void RequireIdenticalContent(
			byte[] leftBytes,
			long leftLength,
			byte[] rightBytes,
			long rightLength
		)
		{
			if (leftBytes == null)
				throw new ArgumentNullException(nameof(leftBytes));
			if (rightBytes == null)
				throw new ArgumentNullException(nameof(rightBytes));
			if (leftLength != rightLength)
			{
				throw new VaultIntegrityException(
					"The existing Code and the new deposit have different bit lengths."
				);
			}

			int packedByteCount = VaultBitTransfer.GetPackedByteCount(leftLength);
			if (leftBytes.Length < packedByteCount || rightBytes.Length < packedByteCount)
			{
				throw new VaultIntegrityException(
					"Packed bytes are shorter than the declared bit length."
				);
			}

			for (int i = 0; i < packedByteCount; ++i)
			{
				if (leftBytes[i] != rightBytes[i])
				{
					throw new VaultIntegrityException(
						"The existing Code and the new deposit have different bits."
					);
				}
			}
		}

		/// <summary>
		/// Reconstruct a <see cref="Multihash"/> from a digest. Core's constructor
		/// is internal, so this uses the public Parse path.
		/// </summary>
		/// <param name="digest">The digest bytes.</param>
		/// <param name="algorithm">The algorithm.</param>
		/// <returns>The multihash.</returns>
		public static Multihash MultihashFromDigest(byte[] digest, MultihashAlgorithm algorithm)
		{
			if (digest == null)
				throw new ArgumentNullException(nameof(digest));
			EnsureSupportedAlgorithm(algorithm);

			if (digest.Length != Sha256DigestLength)
			{
				throw new ArgumentException(
					"SHA-256 digest length must be 32 bytes.",
					nameof(digest)
				);
			}

			StringBuilder hex = new StringBuilder(2 + 4 + (digest.Length * 2));
			hex.Append('f');
			hex.Append("1220");
			for (int i = 0; i < digest.Length; ++i)
			{
				hex.Append(digest[i].ToString("x2"));
			}

			return Multihash.Parse(hex.ToString());
		}

		internal static bool DigestsEqual(byte[] left, byte[] right)
		{
			if (left.Length != right.Length)
				return false;

			int difference = 0;
			for (int i = 0; i < left.Length; ++i)
				difference |= left[i] ^ right[i];

			return difference == 0;
		}
		#endregion

		#region nested types
		/// <summary>
		/// Incremental hasher over packed Code bytes. Finalize applies the Core
		/// partial-byte procedure: aligned Codes hash raw bytes; otherwise the
		/// identity is Combine(H(rawBytes), H(length_be_64)).
		/// </summary>
		internal sealed class VaultIdentityHasher : IDisposable
		{
			#region fields
			private readonly SHA256 _sha256;
			private readonly MultihashAlgorithm _algorithm;
			private long _packedByteCount;
			private bool _finalized;
			private bool _disposed;
			#endregion

			#region constructors
			public VaultIdentityHasher(MultihashAlgorithm algorithm)
			{
				VaultVerifier.EnsureSupportedAlgorithm(algorithm);
				_algorithm = algorithm;
				_sha256 = SHA256.Create();
				_packedByteCount = 0;
				_finalized = false;
				_disposed = false;
			}
			#endregion

			#region methods
			public void AppendPackedBytes(byte[] buffer, int offset, int count)
			{
				ThrowIfDisposed();
				if (_finalized)
					throw new InvalidOperationException("The hasher has already been finalized.");

				if (buffer == null)
					throw new ArgumentNullException(nameof(buffer));
				if (offset < 0 || count < 0 || offset + count > buffer.Length)
					throw new ArgumentOutOfRangeException(nameof(count));

				if (count == 0)
					return;

				_sha256.TransformBlock(buffer, offset, count, null, 0);
				_packedByteCount = checked(_packedByteCount + count);
			}

			public byte[] FinalizeDigest(long bitLength)
			{
				ThrowIfDisposed();
				if (_finalized)
					throw new InvalidOperationException("The hasher has already been finalized.");

				long expectedPackedByteCount = VaultBitTransfer.GetPackedByteCount64(bitLength);
				if (_packedByteCount != expectedPackedByteCount)
				{
					throw new VaultIntegrityException(
						"Hashed packed byte count does not match the declared bit length."
					);
				}

				_sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
				byte[]? hash = _sha256.Hash;
				if (hash == null)
					throw new InvalidOperationException("SHA-256 did not produce a digest.");

				byte[] rawDigest = hash;
				_finalized = true;

				if (bitLength % 8 == 0)
					return rawDigest;

				byte[] lengthBytes = UInt64ToBigEndian((ulong)bitLength);
				byte[] lengthDigest;
				using (SHA256 lengthHasher = SHA256.Create())
				{
					lengthDigest = lengthHasher.ComputeHash(lengthBytes);
				}

				byte[] combined = new byte[rawDigest.Length + lengthDigest.Length];
				Buffer.BlockCopy(rawDigest, 0, combined, 0, rawDigest.Length);
				Buffer.BlockCopy(lengthDigest, 0, combined, rawDigest.Length, lengthDigest.Length);

				using (SHA256 combinedHasher = SHA256.Create())
				{
					return combinedHasher.ComputeHash(combined);
				}
			}

			public void Dispose()
			{
				if (_disposed)
					return;

				_sha256.Dispose();
				_disposed = true;
			}

			private void ThrowIfDisposed()
			{
				if (_disposed)
					throw new ObjectDisposedException(nameof(VaultIdentityHasher));
			}

			private static byte[] UInt64ToBigEndian(ulong value)
			{
				byte[] bytes = new byte[8];
				for (int i = 7; i >= 0; i--)
				{
					bytes[i] = (byte)(value & 0xFF);
					value >>= 8;
				}

				return bytes;
			}
			#endregion
		}
		#endregion
	}
}
