using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Concrete Vault wrapping an <see cref="IVaultProvider"/>. Supplies in-memory
	/// <see cref="Code"/> overloads and independent verification over the ordinary
	/// retrieval path.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class Vault
	{
		#region fields
		private readonly IVaultProvider _provider;
		#endregion

		#region constructors
		public Vault(IVaultProvider provider)
		{
			if (provider == null)
				throw new ArgumentNullException(nameof(provider));
			_provider = provider;
		}
		#endregion

		#region methods
		/// <summary>
		/// Deposit an in-memory <see cref="Code"/>.
		/// </summary>
		/// <param name="code">The Code to publish.</param>
		/// <param name="expected">Optional expected identity.</param>
		/// <returns>The Code identity.</returns>
		public Multihash Deposit(Code code, Multihash? expected = null)
		{
			if (code == null)
				throw new ArgumentNullException(nameof(code));
			byte[] packedBytes = VaultBitTransfer.PackCode(code);
			MemoryStream stream = new MemoryStream(packedBytes, writable: false);
			using (StreamBitReader reader = new StreamBitReader(stream, leaveOpen: true))
			{
				return Deposit(reader, code.Length, expected);
			}
		}

		/// <summary>
		/// Deposit exactly <paramref name="bitLength"/> bits from <paramref name="source"/>.
		/// The caller owns <paramref name="source"/> and delimits it with the bit length.
		/// </summary>
		/// <param name="source">The bit source. Left open.</param>
		/// <param name="bitLength">Exact logical length in bits.</param>
		/// <param name="expected">Optional expected identity.</param>
		/// <returns>The Code identity.</returns>
		public Multihash Deposit(BitStream source, long bitLength, Multihash? expected = null)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));
			return _provider.Deposit(source, bitLength, expected);
		}

		/// <summary>
		/// Retrieve a Code into memory. Oversized results fail with guidance to use
		/// the streaming overload.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <returns>An independent copy of the Code.</returns>
		public Code Retrieve(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);

			VaultBoundedCodeBitStream destination = new VaultBoundedCodeBitStream();
			try
			{
				_provider.Retrieve(id, destination);
				return destination.ToCode();
			}
			finally
			{
				destination.Dispose();
			}
		}

		/// <summary>
		/// Retrieve committed bits into <paramref name="destination"/>. The caller
		/// owns the destination and must discard failed output.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <param name="destination">The bit destination. Left open.</param>
		public void Retrieve(Multihash id, BitStream destination)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			if (destination == null)
				throw new ArgumentNullException(nameof(destination));
			_provider.Retrieve(id, destination);
		}

		/// <summary>
		/// Cheap membership check.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <returns>True when present.</returns>
		public bool Exists(Multihash id)
		{
			return _provider.Exists(id);
		}

		/// <summary>
		/// Remove a present Code.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <returns>True if this call removed the Code; false if it was already absent.</returns>
		public bool Destroy(Multihash id)
		{
			return _provider.Destroy(id);
		}

		/// <summary>
		/// Enumerate committed identities.
		/// </summary>
		/// <returns>The identities.</returns>
		public IEnumerable<Multihash> Enumerate()
		{
			return _provider.Enumerate();
		}

		/// <summary>
		/// Stream ordinary retrieval into a bounded hashing destination and compare
		/// the resulting identity with <paramref name="id"/>. Returns false only for
		/// a completed comparison that differs. Missing content and unavailability
		/// throw.
		/// </summary>
		/// <param name="id">The Code identity.</param>
		/// <returns>True when the retrieved bits match <paramref name="id"/>.</returns>
		public bool Verify(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);

			VaultHashingBitStream destination = new VaultHashingBitStream(id.Algorithm);
			try
			{
				_provider.Retrieve(id, destination);
				return destination.Matches(id);
			}
			finally
			{
				destination.Dispose();
			}
		}
		#endregion
	}
}
