using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.IO;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class DiskVaultRestartTests
	{
		#region restart
		[Fact]
		public void Reopen_CleansAbandonedStaging_AndDoesNotPublishIt()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code published = new Code("1110001");
				Multihash publishedId = vault.Deposit(published);

				string stagingDirectory = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.StagingDirectoryName,
					"abandoned-staging"
				);
				Directory.CreateDirectory(stagingDirectory);
				File.WriteAllBytes(Path.Combine(stagingDirectory, DiskVaultLayout.DataFileName), new byte[] { 0x05 });
				DiskVaultLayout.WriteBitLength(
					Path.Combine(stagingDirectory, DiskVaultLayout.LengthFileName),
					3
				);

				Vault reopened = harness.Reopen();
				Assert.True(reopened.Exists(publishedId));
				Assert.Equal(published, reopened.Retrieve(publishedId));
				Assert.False(Directory.Exists(stagingDirectory));

				int count = 0;
				foreach (Multihash id in reopened.Enumerate())
				{
					Assert.Equal(publishedId, id);
					count++;
				}

				Assert.Equal(1, count);
			}
		}

		[Fact]
		public void Retrieve_RehashesOnRead_AndThrowsOnAFlippedByte()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code original = new Code("10110011");
				Multihash id = vault.Deposit(original);

				byte[] damaged = VaultBitTransfer.PackCode(original);
				damaged[0] ^= 0x01;
				harness.DamageStoredContent(id, damaged, original.Length);

				VaultIntegrityException exception = Assert.Throws<VaultIntegrityException>(
					delegate()
					{
						vault.Retrieve(id);
					}
				);
				Assert.Contains("multihash", exception.Message);
			}
		}

		[Fact]
		public void Crash_MidStaging_LeavesNoVisibleCodeAfterReopen()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultTestHook hook = new VaultTestHook();
				hook.FailAt(
					VaultFaultPoint.DepositAfterTransfer,
					new VaultUnavailableException("Simulated crash after staging transfer.")
				);
				Vault vault = harness.CreateVault(hook);
				Code code = new Code("1011001");
				Multihash id = VaultTestCodes.IdentityOf(code);

				Assert.Throws<VaultUnavailableException>(
					delegate()
					{
						vault.Deposit(code);
					}
				);

				Vault reopened = harness.Reopen();
				Assert.False(reopened.Exists(id));
				Assert.Throws<VaultNotFoundException>(
					delegate()
					{
						reopened.Retrieve(id);
					}
				);
				Assert.Empty(reopened.Enumerate());
			}
		}

		[Fact]
		public void Crash_AfterValidationBeforePublish_LeavesNoVisibleCodeAfterReopen()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultTestHook hook = new VaultTestHook();
				hook.FailAt(
					VaultFaultPoint.DepositBeforePublication,
					new VaultUnavailableException("Simulated crash before publication.")
				);
				Vault vault = harness.CreateVault(hook);
				Code code = new Code("00011101");
				Multihash id = VaultTestCodes.IdentityOf(code);

				Assert.Throws<VaultUnavailableException>(
					delegate()
					{
						vault.Deposit(code);
					}
				);

				Assert.False(vault.Exists(id));

				Vault reopened = harness.Reopen();
				Assert.False(reopened.Exists(id));
				Assert.Empty(reopened.Enumerate());
			}
		}

		[Fact]
		public void Crash_AfterPublishBeforeAck_RecoversCompleteCode()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultTestHook hook = new VaultTestHook();
				hook.FailAt(
					VaultFaultPoint.DepositAfterPublication,
					new VaultUnavailableException("Simulated lost reply after publication.")
				);
				Vault vault = harness.CreateVault(hook);
				Code code = new Code("101100111");
				Multihash id = VaultTestCodes.IdentityOf(code);

				Assert.Throws<VaultUnavailableException>(
					delegate()
					{
						vault.Deposit(code);
					}
				);

				Vault reopened = harness.Reopen();
				Assert.True(reopened.Exists(id));
				Assert.Equal(code, reopened.Retrieve(id));
				Assert.True(reopened.Verify(id));
			}
		}

		[Fact]
		public void Crash_MidRetrieval_LeavesCommittedCodeIntact()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("1011001110001");
				Multihash id = vault.Deposit(code);

				VaultTestHook hook = new VaultTestHook();
				hook.FailAt(
					VaultFaultPoint.RetrieveDuringTransfer,
					new VaultTransferException("Simulated crash during retrieval.")
				);
				Vault retrieving = harness.CreateVault(hook);

				Assert.Throws<VaultTransferException>(
					delegate()
					{
						retrieving.Retrieve(id);
					}
				);

				Vault reopened = harness.Reopen();
				Assert.True(reopened.Exists(id));
				Assert.Equal(code, reopened.Retrieve(id));
				Assert.True(reopened.Verify(id));
			}
		}

		[Fact]
		public void V10_InterruptedDestroy_DoesNotMaskPendingCleanup()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("11001100");
				Multihash id = vault.Deposit(code);

				VaultTestHook hook = new VaultTestHook();
				hook.FailAt(
					VaultFaultPoint.RemoveAfterMark,
					new VaultUnavailableException("Simulated crash after marking removal.")
				);
				Vault destroying = harness.CreateVault(hook);

				Assert.Throws<VaultUnavailableException>(
					delegate()
					{
						destroying.Destroy(id);
					}
				);

				DiskVaultProvider interrupted = (DiskVaultProvider)harness.Provider;
				Assert.True(interrupted.HasPendingRemoval(id));
				Assert.False(destroying.Exists(id));

				hook.ClearFaults();
				bool committedBeforeRetry = interrupted.HasCommittedDirectory(id);
				bool retryResult = destroying.Destroy(id);
				if (committedBeforeRetry)
					Assert.True(retryResult);
				else
					Assert.False(retryResult);
				Assert.False(interrupted.HasCommittedDirectory(id));
				Assert.False(interrupted.HasPendingRemoval(id));
				Assert.False(destroying.Exists(id));

				Vault reopened = harness.Reopen();
				Assert.False(reopened.Exists(id));
				Assert.Throws<VaultNotFoundException>(
					delegate()
					{
						reopened.Retrieve(id);
					}
				);

				Vault reopenedAgain = harness.Reopen();
				Assert.False(reopenedAgain.Exists(id));

				Multihash deposited = reopenedAgain.Deposit(code);
				Assert.Equal(id, deposited);
				Assert.Equal(code, reopenedAgain.Retrieve(id));
			}
		}

		[Fact]
		public void V10_ReopenCompletesPendingRemovalTwice()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code code = new Code("10101");
				Multihash id = vault.Deposit(code);
				string digestHex = DiskVaultLayout.ToDigestHex(id);

				string pendingPath = Path.Combine(
					harness.RootDirectory,
					DiskVaultLayout.PendingRemovalDirectoryName,
					digestHex
				);
				File.WriteAllBytes(pendingPath, Array.Empty<byte>());

				Vault firstReopen = harness.Reopen();
				Assert.False(firstReopen.Exists(id));
				Assert.False(File.Exists(pendingPath));
				Assert.False(
					Directory.Exists(
						Path.Combine(harness.RootDirectory, DiskVaultLayout.CommittedDirectoryName, digestHex)
					)
				);

				Vault secondReopen = harness.Reopen();
				Assert.False(secondReopen.Exists(id));
				Assert.Equal(id, secondReopen.Deposit(code));
			}
		}

		[Fact]
		public void DuplicateDeposit_RejectsMismatchedExpectedEvenWhenExpectedExists()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				Vault vault = harness.Vault;
				Code original = new Code("1011001");
				Code other = new Code("0001110");
				Multihash originalId = vault.Deposit(original);

				Assert.Throws<VaultIntegrityException>(
					delegate()
					{
						vault.Deposit(other, originalId);
					}
				);

				Vault reopened = harness.Reopen();
				Assert.Equal(original, reopened.Retrieve(originalId));
				Assert.False(reopened.Exists(VaultTestCodes.IdentityOf(other)));
			}
		}
		#endregion
	}
}
