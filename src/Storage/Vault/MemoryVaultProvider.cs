using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Reference in-memory Vault provider. Publication is an atomic dictionary
	/// insert of a complete, verified Code. Staging never appears in Exists,
	/// Retrieve, or Enumerate.
	/// </summary>
	internal sealed class MemoryVaultProvider : IVaultProvider
	{
		#region fields
		private readonly object _sync;
		private readonly Dictionary<Multihash, StoredCode> _codes;
		private readonly IVaultFaultHook? _faultHook;
		private bool _unavailable;
		#endregion

		#region constructors
		public MemoryVaultProvider()
			: this(null)
		{
		}

		public MemoryVaultProvider(IVaultFaultHook? faultHook)
		{
			_sync = new object();
			_codes = new Dictionary<Multihash, StoredCode>();
			_faultHook = faultHook;
			_unavailable = false;
		}
		#endregion

		#region IVaultProvider methods
		public Multihash Deposit(BitStream source, long bitLength, Multihash? expected)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));
			ThrowIfUnavailable();

			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			if (expected != null)
				VaultVerifier.EnsureSupportedIdentity(expected);

			byte[] stagedBytes = VaultBitTransfer.ReadExactPacked(source, bitLength);
			Hit(VaultFaultPoint.DepositAfterTransfer, expected);

			Multihash identity = VaultVerifier.ComputeIdentity(stagedBytes, bitLength);
			if (expected != null && expected != identity)
			{
				throw new VaultIntegrityException(
					"The computed multihash does not match the expected identity."
				);
			}

			VaultVerifier.RequireMatch(identity, stagedBytes, bitLength);
			Hit(VaultFaultPoint.DepositAfterValidation, identity);
			Hit(VaultFaultPoint.DepositBeforePublication, identity);

			lock (_sync)
			{
				ThrowIfUnavailable();

				StoredCode? existing;
				if (_codes.TryGetValue(identity, out existing))
				{
					Debug.Assert(existing != null, "A stored Code must not be null.");
					VaultVerifier.RequireMatch(identity, existing.PackedBytes, existing.BitLength);
					VaultVerifier.RequireIdenticalContent(
						existing.PackedBytes,
						existing.BitLength,
						stagedBytes,
						bitLength
					);
				}
				else
				{
					byte[] publishedBytes = new byte[stagedBytes.Length];
					Array.Copy(stagedBytes, 0, publishedBytes, 0, stagedBytes.Length);
					_codes.Add(identity, new StoredCode(publishedBytes, bitLength));
				}
			}

			Hit(VaultFaultPoint.DepositAfterPublication, identity);
			return identity;
		}

		public void Retrieve(Multihash id, BitStream destination)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			if (destination == null)
				throw new ArgumentNullException(nameof(destination));
			ThrowIfUnavailable();

			byte[] copy;
			long bitLength;
			lock (_sync)
			{
				ThrowIfUnavailable();

				StoredCode? stored;
				if (!_codes.TryGetValue(id, out stored))
				{
					throw new VaultNotFoundException(
						"The requested Code is not present in this Vault."
					);
				}

				Debug.Assert(stored != null, "A stored Code must not be null.");
				copy = new byte[stored.PackedBytes.Length];
				Array.Copy(stored.PackedBytes, 0, copy, 0, stored.PackedBytes.Length);
				bitLength = stored.BitLength;
			}

			Hit(VaultFaultPoint.RetrieveAfterAdmission, id);
			VaultBitTransfer.WriteExact(
				destination,
				copy,
				bitLength,
				delegate()
				{
					Hit(VaultFaultPoint.RetrieveDuringTransfer, id);
				}
			);
		}

		public bool Exists(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			ThrowIfUnavailable();
			Hit(VaultFaultPoint.Exists, id);

			lock (_sync)
			{
				ThrowIfUnavailable();
				return _codes.ContainsKey(id);
			}
		}

		public bool Destroy(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			ThrowIfUnavailable();
			Hit(VaultFaultPoint.RemoveBefore, id);

			bool removed;
			lock (_sync)
			{
				ThrowIfUnavailable();
				removed = _codes.Remove(id);
			}

			Hit(VaultFaultPoint.RemoveAfter, id);
			return removed;
		}

		public IEnumerable<Multihash> Enumerate()
		{
			ThrowIfUnavailable();
			Hit(VaultFaultPoint.Enumerate, null);

			Multihash[] snapshot;
			lock (_sync)
			{
				ThrowIfUnavailable();
				snapshot = new Multihash[_codes.Count];
				_codes.Keys.CopyTo(snapshot, 0);
			}

			for (int i = 0; i < snapshot.Length; ++i)
				yield return snapshot[i];
		}
		#endregion

		#region methods
		/// <summary>
		/// Mark the provider unavailable so tests can distinguish outage from emptiness.
		/// </summary>
		/// <param name="unavailable">True to fault every subsequent operation.</param>
		public void SetUnavailable(bool unavailable)
		{
			lock (_sync)
			{
				_unavailable = unavailable;
			}
		}

		/// <summary>
		/// Replace stored bytes while keeping the directory entry, for integrity tests.
		/// </summary>
		/// <param name="id">The existing identity.</param>
		/// <param name="packedBytes">Replacement packed bytes.</param>
		/// <param name="bitLength">Replacement bit length.</param>
		public void ReplaceStoredContent(Multihash id, byte[] packedBytes, long bitLength)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			lock (_sync)
			{
				if (!_codes.ContainsKey(id))
				{
					throw new VaultNotFoundException(
						"The requested Code is not present in this Vault."
					);
				}

				byte[] copy = new byte[packedBytes.Length];
				Array.Copy(packedBytes, 0, copy, 0, packedBytes.Length);
				_codes[id] = new StoredCode(copy, bitLength);
			}
		}

		/// <summary>
		/// Read a copy of stored packed bytes and length, for tests.
		/// </summary>
		/// <param name="id">The identity.</param>
		/// <param name="packedBytes">The packed bytes copy.</param>
		/// <param name="bitLength">The stored bit length.</param>
		/// <returns>True when present.</returns>
		public bool TryGetStoredContent(Multihash id, out byte[] packedBytes, out long bitLength)
		{
			VaultVerifier.EnsureSupportedIdentity(id);

			lock (_sync)
			{
				StoredCode? stored;
				if (!_codes.TryGetValue(id, out stored))
				{
					packedBytes = Array.Empty<byte>();
					bitLength = 0;
					return false;
				}

				Debug.Assert(stored != null, "A stored Code must not be null.");
				packedBytes = new byte[stored.PackedBytes.Length];
				Array.Copy(stored.PackedBytes, 0, packedBytes, 0, stored.PackedBytes.Length);
				bitLength = stored.BitLength;
				return true;
			}
		}
		#endregion

		#region private methods
		private void Hit(VaultFaultPoint point, Multihash? id)
		{
			if (_faultHook != null)
				_faultHook.OnPoint(point, id);
		}

		private void ThrowIfUnavailable()
		{
			if (_unavailable)
			{
				throw new VaultUnavailableException(
					"The Vault is unavailable."
				);
			}
		}
		#endregion

		#region nested types
		private sealed class StoredCode
		{
			#region fields
			private readonly byte[] _packedBytes;
			private readonly long _bitLength;
			#endregion

			#region constructors
			public StoredCode(byte[] packedBytes, long bitLength)
			{
				_packedBytes = packedBytes;
				_bitLength = bitLength;
			}
			#endregion

			#region properties
			public byte[] PackedBytes
			{
				get
				{
					return _packedBytes;
				}
			}

			public long BitLength
			{
				get
				{
					return _bitLength;
				}
			}
			#endregion
		}
		#endregion
	}
}
