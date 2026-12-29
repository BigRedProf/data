using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class VaultBoundedRetrievalTests
	{
		#region verify
		[Fact]
		public void Verify_HashesRetrievedBitsWithoutRequiringABufferedCopy()
		{
			int[] lengths = new int[] { 0, 1, 7, 8, 9, 15, 16, 17 };
			Vault vault = new Vault(new MemoryVaultProvider());

			for (int i = 0; i < lengths.Length; ++i)
			{
				Code code = CreateDeterministicCode(lengths[i]);
				Multihash id = vault.Deposit(code);
				Assert.True(vault.Verify(id));
			}
		}

		[Fact]
		public void HashingDestination_MatchesFromCode_ForPartialAndAlignedLengths()
		{
			int[] lengths = new int[] { 0, 1, 7, 8, 9, 15, 16, 17 };
			for (int i = 0; i < lengths.Length; ++i)
			{
				Code code = CreateDeterministicCode(lengths[i]);
				Multihash expected = Multihash.FromCode(code, MultihashAlgorithm.Sha256);
				VaultHashingBitStream destination = new VaultHashingBitStream(MultihashAlgorithm.Sha256);
				destination.WriteBits(code);
				Assert.Equal(code.Length, destination.BitLength);
				Assert.True(destination.Matches(expected));
				destination.Dispose();
			}
		}

		[Fact]
		public void Verify_ReturnsFalse_WhenRetrievedBitsAreCorrupt()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			Vault vault = new Vault(provider);
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);
			provider.ReplaceStoredContent(id, new byte[] { 0x00 }, original.Length);

			Assert.True(vault.Exists(id));
			Assert.False(vault.Verify(id));
		}

		[Fact]
		public void Verify_ThrowsNotFound_WhenCodeIsMissing()
		{
			Vault vault = new Vault(new MemoryVaultProvider());
			Multihash missing = Multihash.FromCode(new Code("1110001"), MultihashAlgorithm.Sha256);

			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Verify(missing);
				}
			);
		}

		[Fact]
		public void Verify_ThrowsUnavailable_WhenProviderIsFaulted()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			Vault vault = new Vault(provider);
			Code code = new Code("1010");
			Multihash id = vault.Deposit(code);
			provider.SetUnavailable(true);

			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Verify(id);
				}
			);
		}
		#endregion

		#region retrieve limit
		[Fact]
		public void Retrieve_RejectsWriteAsSoonAsItExceedsMaxLength()
		{
			OversizedRetrieveProvider provider = new OversizedRetrieveProvider();
			Vault vault = new Vault(provider);
			Multihash id = Multihash.FromCode(new Code("1"), MultihashAlgorithm.Sha256);

			ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);

			Assert.Contains("streaming Retrieve overload", exception.Message);
			Assert.True(provider.StoppedAfterLimit);
			Assert.Equal(Code.MaxLength, provider.AcceptedBitCount);
			Assert.True(provider.RejectedWriteAttempted);
			Assert.True(provider.MaxObservedPackedCapacity <= GetGrownCapacityLimit());
		}

		[Fact]
		public void BoundedDestination_DoesNotStoreBitsPastMaxLength()
		{
			VaultBoundedCodeBitStream destination = new VaultBoundedCodeBitStream();
			Code chunk = new Code(1_000_000);
			long written = 0;
			while (written + chunk.Length <= Code.MaxLength)
			{
				destination.WriteBits(chunk);
				written += chunk.Length;
			}

			int remaining = (int)(Code.MaxLength - written);
			if (remaining > 0)
			{
				destination.WriteBits(new Code(remaining));
				written += remaining;
			}

			Assert.Equal(Code.MaxLength, destination.BitLength);
			Assert.True(destination.PackedByteCapacity <= GetGrownCapacityLimit());
			Assert.True(destination.PackedByteCapacity >= VaultBitTransfer.GetPackedByteCount(Code.MaxLength));

			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					destination.WriteBits(new Code("1"));
				}
			);
			Assert.Equal(Code.MaxLength, destination.BitLength);
			Assert.True(destination.PackedByteCapacity <= GetGrownCapacityLimit());
			destination.Dispose();
		}
		#endregion

		#region helpers
		private static int GetGrownCapacityLimit()
		{
			int required = VaultBitTransfer.GetPackedByteCount(Code.MaxLength);
			int grown = 1;
			while (grown < required)
			{
				if (grown > int.MaxValue / 2)
					return required;
				grown *= 2;
			}

			return grown;
		}

		private static Code CreateDeterministicCode(int length)
		{
			if (length == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(length);
			for (int i = 0; i < length; ++i)
			{
				if ((i % 2) == 0)
					builder[i] = 1;
			}

			return builder.Build();
		}
		#endregion

		#region nested types
		private sealed class OversizedRetrieveProvider : IVaultProvider
		{
			#region fields
			private long _acceptedBitCount;
			private int _maxObservedPackedCapacity;
			private bool _stoppedAfterLimit;
			private bool _rejectedWriteAttempted;
			#endregion

			#region properties
			public long AcceptedBitCount
			{
				get
				{
					return _acceptedBitCount;
				}
			}

			public int MaxObservedPackedCapacity
			{
				get
				{
					return _maxObservedPackedCapacity;
				}
			}

			public bool StoppedAfterLimit
			{
				get
				{
					return _stoppedAfterLimit;
				}
			}

			public bool RejectedWriteAttempted
			{
				get
				{
					return _rejectedWriteAttempted;
				}
			}
			#endregion

			#region IVaultProvider methods
			public Multihash Deposit(BitStream source, long bitLength, Multihash? expected)
			{
				throw new NotSupportedException();
			}

			public void Retrieve(Multihash id, BitStream destination)
			{
				Code chunk = new Code(1_000_000);
				try
				{
					while (_acceptedBitCount + chunk.Length <= Code.MaxLength)
					{
						destination.WriteBits(chunk);
						_acceptedBitCount += chunk.Length;
						ObserveCapacity(destination);
					}

					int remaining = (int)(Code.MaxLength - _acceptedBitCount);
					if (remaining > 0)
					{
						destination.WriteBits(new Code(remaining));
						_acceptedBitCount += remaining;
						ObserveCapacity(destination);
					}

					_rejectedWriteAttempted = true;
					destination.WriteBits(new Code("1"));
					_acceptedBitCount += 1;
				}
				catch (ArgumentOutOfRangeException)
				{
					_stoppedAfterLimit = true;
					throw;
				}
			}

			public bool Exists(Multihash id)
			{
				return true;
			}

			public bool Destroy(Multihash id)
			{
				return false;
			}

			public IEnumerable<Multihash> Enumerate()
			{
				return Array.Empty<Multihash>();
			}
			#endregion

			#region private methods
			private void ObserveCapacity(BitStream destination)
			{
				VaultBoundedCodeBitStream? bounded = destination as VaultBoundedCodeBitStream;
				if (bounded != null && bounded.PackedByteCapacity > _maxObservedPackedCapacity)
					_maxObservedPackedCapacity = bounded.PackedByteCapacity;
			}
			#endregion
		}
		#endregion
	}
}
