using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class MemoryVaultTests
	{
		#region round trip
		[Fact]
		public void DepositAndRetrieve_PreserveExactBits_ForFixedLengthsIncludingPartialBytes()
		{
			int[] lengths = new int[] { 0, 1, 7, 8, 9, 15, 16, 17 };
			Vault vault = CreateVault();

			for (int i = 0; i < lengths.Length; ++i)
			{
				Code original = CreateDeterministicCode(lengths[i]);
				Multihash id = vault.Deposit(original);
				Assert.Equal(VaultTestCodes.IdentityOf(original), id);
				Assert.True(vault.Exists(id));

				Code retrieved = vault.Retrieve(id);
				Assert.Equal(original, retrieved);
				Assert.Equal(original.Length, retrieved.Length);
				Assert.True(vault.Verify(id));

				MemoryStream destinationStream = new MemoryStream();
				StreamBitWriter destination = new StreamBitWriter(destinationStream, leaveOpen: true);
				vault.Retrieve(id, destination);
				Assert.Equal(original.Length, destination.Position);
				destination.Dispose();

				Code streamed = VaultBitTransfer.ToCode(destinationStream.ToArray(), original.Length);
				Assert.Equal(original, streamed);
			}
		}

		[Fact]
		public void Retrieve_ReturnsIndependentCopy_ThatCannotMutateStoredState()
		{
			Vault vault = CreateVault();
			Code original = new Code("101100111");
			Multihash id = vault.Deposit(original);

			MemoryStream destinationStream = new MemoryStream();
			StreamBitWriter destination = new StreamBitWriter(destinationStream, leaveOpen: true);
			vault.Retrieve(id, destination);
			destination.Dispose();

			byte[] retrievedBytes = destinationStream.ToArray();
			retrievedBytes[0] ^= 0xFF;
			destinationStream.Position = 0;
			destinationStream.Write(retrievedBytes, 0, retrievedBytes.Length);

			Code second = vault.Retrieve(id);
			Assert.Equal(original, second);
		}
		#endregion

		#region truncated transfers
		[Fact]
		public void Deposit_RejectsTruncatedSource_WithoutPublishing()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			Vault vault = new Vault(provider);
			Code complete = new Code("101100111");
			byte[] packedBytes = complete.ToByteArray();
			byte[] truncated = new byte[] { packedBytes[0] };

			MemoryStream stream = new MemoryStream(truncated, writable: false);
			using (StreamBitReader reader = new StreamBitReader(stream, leaveOpen: true))
			{
				Assert.Throws<VaultTransferException>(
					delegate()
					{
						vault.Deposit(reader, complete.Length);
					}
				);
			}

			Assert.Empty(vault.Enumerate());
			Assert.False(vault.Exists(VaultTestCodes.IdentityOf(complete)));
		}

		[Fact]
		public void Retrieve_MissingCode_FailsBeforeWritingBits()
		{
			Vault vault = CreateVault();
			Code missing = new Code("1110001");
			Multihash id = VaultTestCodes.IdentityOf(missing);

			MemoryStream destinationStream = new MemoryStream();
			StreamBitWriter destination = new StreamBitWriter(destinationStream, leaveOpen: true);
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id, destination);
				}
			);
			Assert.Equal(0, destination.Position);
			destination.Dispose();
			Assert.Empty(destinationStream.ToArray());
		}
		#endregion

		#region duplicates
		[Fact]
		public void DuplicateDeposit_IsIdempotent_WhenBitsAndLengthMatch()
		{
			Vault vault = CreateVault();
			Code code = new Code("1011001");
			Multihash first = vault.Deposit(code);
			Multihash second = vault.Deposit(code, first);

			Assert.Equal(first, second);
			Assert.Equal(code, vault.Retrieve(first));

			int count = 0;
			foreach (Multihash id in vault.Enumerate())
			{
				Assert.Equal(first, id);
				count++;
			}

			Assert.Equal(1, count);
		}

		[Fact]
		public void DuplicateDeposit_Fails_WhenExpectedIdentityDoesNotMatchInput()
		{
			Vault vault = CreateVault();
			Code original = new Code("1011001");
			Code other = new Code("0001110");
			Multihash originalId = vault.Deposit(original);

			Assert.Throws<VaultIntegrityException>(
				delegate()
				{
					vault.Deposit(other, originalId);
				}
			);

			Assert.Equal(original, vault.Retrieve(originalId));
			Assert.False(vault.Exists(VaultTestCodes.IdentityOf(other)));
		}

		[Fact]
		public void DuplicateDeposit_Fails_WhenStoredBytesNoLongerMatchIdentity()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			Vault vault = new Vault(provider);
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);

			byte[] damaged = new byte[] { 0x00 };
			provider.ReplaceStoredContent(id, damaged, original.Length);

			Assert.Throws<VaultIntegrityException>(
				delegate()
				{
					vault.Deposit(original, id);
				}
			);
			Assert.True(vault.Exists(id));
			Assert.False(vault.Verify(id));
		}
		#endregion

		#region destroy and presence
		[Fact]
		public void Destroy_ReturnsTrueThenFalse_AndRetrieveReportsNotFound()
		{
			Vault vault = CreateVault();
			Code code = new Code("11001");
			Multihash id = vault.Deposit(code);

			Assert.True(vault.Destroy(id));
			Assert.False(vault.Exists(id));
			Assert.False(vault.Destroy(id));
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Verify(id);
				}
			);
		}

		[Fact]
		public void UnavailableVault_DoesNotLookEmptyOrAbsent()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			Vault vault = new Vault(provider);
			Code code = new Code("1010");
			Multihash id = vault.Deposit(code);
			provider.SetUnavailable(true);

			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Exists(id);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Destroy(id);
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					foreach (Multihash ignored in vault.Enumerate())
					{
					}
				}
			);
			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Verify(id);
				}
			);
		}

		[Fact]
		public void Verify_ReturnsFalse_WhenStoredBitsAreDamagedButEntryRemains()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			Vault vault = new Vault(provider);
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);

			provider.ReplaceStoredContent(id, new byte[] { 0x00 }, original.Length);

			Assert.True(vault.Exists(id));
			Assert.False(vault.Verify(id));
		}
		#endregion

		#region enumeration
		[Fact]
		public void Enumerate_YieldsCommittedCodes_AndOmitsUnpublishedStaging()
		{
			VaultTestHook hook = new VaultTestHook();
			MemoryVaultProvider provider = new MemoryVaultProvider(hook);
			Vault vault = new Vault(provider);

			Code published = new Code("111");
			Multihash publishedId = vault.Deposit(published);
			hook.PauseAt(VaultFaultPoint.DepositAfterValidation);

			Code staging = new Code("000111");
			Multihash stagingId = VaultTestCodes.IdentityOf(staging);
			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(staging);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.DepositAfterValidation);

			Assert.True(vault.Exists(publishedId));
			Assert.False(vault.Exists(stagingId));

			List<Multihash> listed = new List<Multihash>();
			foreach (Multihash id in vault.Enumerate())
				listed.Add(id);

			Assert.Single(listed);
			Assert.Equal(publishedId, listed[0]);

			hook.Release(VaultFaultPoint.DepositAfterValidation);
			depositThread.Join();
			Assert.Null(depositError);
			Assert.True(vault.Exists(stagingId));
		}
		#endregion

		#region helpers
		private static Vault CreateVault()
		{
			return new Vault(new MemoryVaultProvider());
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
	}
}
