using BigRedProf.Data.Core;
using System;
using System.Text;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// A named synthetic payload with exact bit length and independently computed identity.
	/// </summary>
	public sealed class FixtureCode
	{
		#region constructors
		/// <summary>
		/// Captures <paramref name="code"/> together with its independently computed identity.
		/// </summary>
		/// <param name="name">Stable fixture name. Must not be null or whitespace.</param>
		/// <param name="code">The payload bits. Must not be null.</param>
		public FixtureCode(string name, Code code)
		{
			if(string.IsNullOrWhiteSpace(name))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(name));

			ArgumentNullException.ThrowIfNull(code);

			Name = name;
			Code = code;
			BitLength = code.Length;
			Sha256Digest = IndependentContentHash.ComputeSha256Digest(code);
			Sha256Hex = IndependentContentHash.ComputeSha256Hex(code);
			Multihash = IndependentContentHash.ComputeMultihash(code);
		}
		#endregion

		#region properties
		public string Name
		{
			get;
		}

		public Code Code
		{
			get;
		}

		public int BitLength
		{
			get;
		}

		public byte[] Sha256Digest
		{
			get;
		}

		public string Sha256Hex
		{
			get;
		}

		public Multihash Multihash
		{
			get;
		}
		#endregion

		#region functions
		/// <summary>
		/// Builds a deterministic code of <paramref name="bitLength"/> bits from a repeating seed.
		/// </summary>
		/// <param name="name">Stable fixture name. Must not be null or whitespace.</param>
		/// <param name="bitLength">Exact bit length. Must be nonnegative.</param>
		/// <param name="seed">Deterministic byte seed.</param>
		public static FixtureCode FromSeed(string name, int bitLength, byte seed)
		{
			if(bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength));

			int byteCount = (bitLength + 7) / 8;
			byte[] bytes = new byte[byteCount];
			for(int i = 0; i < byteCount; ++i)
				bytes[i] = (byte)(seed + (i * 17));

			Code code = new Code(bytes, bitLength);
			return new FixtureCode(name, code);
		}

		/// <summary>
		/// Builds a byte-aligned code from the UTF-8 encoding of <paramref name="text"/>.
		/// </summary>
		/// <param name="name">Stable fixture name. Must not be null or whitespace.</param>
		/// <param name="text">Payload text. Must not be null.</param>
		public static FixtureCode FromUtf8(string name, string text)
		{
			ArgumentNullException.ThrowIfNull(text);

			byte[] bytes = Encoding.UTF8.GetBytes(text);
			Code code = new Code(bytes);
			return new FixtureCode(name, code);
		}

		/// <summary>
		/// Builds a code from a literal bit string of '0' and '1' characters.
		/// </summary>
		/// <param name="name">Stable fixture name. Must not be null or whitespace.</param>
		/// <param name="bits">Bit string. Must not be null.</param>
		public static FixtureCode FromBits(string name, string bits)
		{
			ArgumentNullException.ThrowIfNull(bits);

			Code code = new Code(bits);
			return new FixtureCode(name, code);
		}
		#endregion
	}
}
