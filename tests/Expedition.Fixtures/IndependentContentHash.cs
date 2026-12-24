using BigRedProf.Data.Core;
using System;
using System.Security.Cryptography;
using System.Text;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// SHA-256 content identity computed from raw <see cref="Code"/> bits.
	/// Independent of Log, Vault and Chronicle implementations.
	/// </summary>
	public static class IndependentContentHash
	{
		#region functions
		/// <summary>
		/// Computes the SHA-256 digest of <paramref name="code"/> using the same
		/// byte-aligned / length-disambiguated rule as Core, implemented here with
		/// <see cref="SHA256"/> directly so fixture expectations stay independent.
		/// </summary>
		/// <param name="code">The code whose canonical bits are hashed. Must not be null.</param>
		public static byte[] ComputeSha256Digest(Code code)
		{
			ArgumentNullException.ThrowIfNull(code);

			byte[] rawBytes = code.ToByteArray();
			byte[] digest = HashBytes(rawBytes);

			if(code.Length % 8 == 0)
				return digest;

			byte[] lengthBe = UInt64ToBigEndian((ulong)code.Length);
			byte[] lengthDigest = HashBytes(lengthBe);
			byte[] combined = new byte[digest.Length + lengthDigest.Length];
			Buffer.BlockCopy(digest, 0, combined, 0, digest.Length);
			Buffer.BlockCopy(lengthDigest, 0, combined, digest.Length, lengthDigest.Length);

			return HashBytes(combined);
		}

		/// <summary>
		/// Returns the lowercase hex encoding of <see cref="ComputeSha256Digest"/>.
		/// </summary>
		/// <param name="code">The code to hash. Must not be null.</param>
		public static string ComputeSha256Hex(Code code)
		{
			byte[] digest = ComputeSha256Digest(code);
			return ToHex(digest);
		}

		/// <summary>
		/// Builds a Core <see cref="Multihash"/> from the independently computed digest
		/// and confirms it matches <see cref="Multihash.FromCode"/>.
		/// </summary>
		/// <param name="code">The code to hash. Must not be null.</param>
		public static Multihash ComputeMultihash(Code code)
		{
			ArgumentNullException.ThrowIfNull(code);

			Multihash fromCore = Multihash.FromCode(code, MultihashAlgorithm.Sha256);
			byte[] independent = ComputeSha256Digest(code);
			byte[] coreDigest = fromCore.Digest;

			if(independent.Length != coreDigest.Length)
				throw new InvalidOperationException("Independent SHA-256 digest length does not match Core.");

			for(int i = 0; i < independent.Length; ++i)
			{
				if(independent[i] != coreDigest[i])
					throw new InvalidOperationException("Independent SHA-256 digest does not match Core Multihash.FromCode.");
			}

			return fromCore;
		}

		private static byte[] HashBytes(byte[] bytes)
		{
			using(SHA256 sha256 = SHA256.Create())
				return sha256.ComputeHash(bytes);
		}

		private static byte[] UInt64ToBigEndian(ulong value)
		{
			byte[] bytes = new byte[8];
			for(int i = 7; i >= 0; --i)
			{
				bytes[i] = (byte)(value & 0xFF);
				value >>= 8;
			}

			return bytes;
		}

		private static string ToHex(byte[] bytes)
		{
			StringBuilder builder = new StringBuilder(bytes.Length * 2);
			for(int i = 0; i < bytes.Length; ++i)
			{
				builder.Append(bytes[i].ToString("x2"));
			}

			return builder.ToString();
		}
		#endregion
	}
}
