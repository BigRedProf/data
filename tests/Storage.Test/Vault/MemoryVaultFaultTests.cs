using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Threading;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class MemoryVaultFaultTests
	{
		#region publication barriers
		[Fact]
		public void Deposit_PausedAfterTransfer_IsInvisible()
		{
			VaultTestHook hook = new VaultTestHook();
			hook.PauseAt(VaultFaultPoint.DepositAfterTransfer);
			Vault vault = new Vault(new MemoryVaultProvider(hook));
			Code code = new Code("1011001");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(code);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.DepositAfterTransfer);

			Assert.False(vault.Exists(id));
			Assert.False(vault.Destroy(id));
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);

			hook.Release(VaultFaultPoint.DepositAfterTransfer);
			depositThread.Join();
			Assert.Null(depositError);
			Assert.True(vault.Exists(id));
			Assert.Equal(code, vault.Retrieve(id));
		}

		[Fact]
		public void Deposit_PausedAfterValidation_IsInvisibleAndDestroyReportsAbsence()
		{
			VaultTestHook hook = new VaultTestHook();
			hook.PauseAt(VaultFaultPoint.DepositAfterValidation);
			Vault vault = new Vault(new MemoryVaultProvider(hook));
			Code code = new Code("1011001");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(code);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.DepositAfterValidation);

			Assert.False(vault.Exists(id));
			Assert.False(vault.Destroy(id));
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);

			hook.Release(VaultFaultPoint.DepositAfterValidation);
			depositThread.Join();
			Assert.Null(depositError);
			Assert.True(vault.Exists(id));
			Assert.Equal(code, vault.Retrieve(id));
		}

		[Fact]
		public void Deposit_PausedAfterPublication_IsVisibleBeforeReply()
		{
			VaultTestHook hook = new VaultTestHook();
			hook.PauseAt(VaultFaultPoint.DepositAfterPublication);
			Vault vault = new Vault(new MemoryVaultProvider(hook));
			Code code = new Code("00011101");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Exception? depositError = null;
			Thread depositThread = new Thread(
				delegate()
				{
					try
					{
						vault.Deposit(code);
					}
					catch (Exception exception)
					{
						depositError = exception;
					}
				}
			);
			depositThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.DepositAfterPublication);

			Assert.True(vault.Exists(id));
			Assert.Equal(code, vault.Retrieve(id));
			Assert.True(vault.Verify(id));

			hook.Release(VaultFaultPoint.DepositAfterPublication);
			depositThread.Join();
			Assert.Null(depositError);
		}

		[Fact]
		public void DepositThenDestroy_AndDestroyThenDeposit_MatchSpecifiedBooleans()
		{
			Vault vault = new Vault(new MemoryVaultProvider());
			Code code = new Code("1110001");
			Multihash id = vault.Deposit(code);
			Assert.True(vault.Destroy(id));
			Assert.False(vault.Exists(id));

			Assert.False(vault.Destroy(id));
			Multihash deposited = vault.Deposit(code);
			Assert.Equal(id, deposited);
			Assert.True(vault.Exists(id));
		}

		[Fact]
		public void ConcurrentIdenticalDeposits_ShareOneLogicalMember()
		{
			Vault vault = new Vault(new MemoryVaultProvider());
			Code code = new Code("11001100");
			Multihash expected = VaultTestCodes.IdentityOf(code);
			Multihash? first = null;
			Multihash? second = null;
			Exception? firstError = null;
			Exception? secondError = null;

			Thread firstThread = new Thread(
				delegate()
				{
					try
					{
						first = vault.Deposit(code);
					}
					catch (Exception exception)
					{
						firstError = exception;
					}
				}
			);
			Thread secondThread = new Thread(
				delegate()
				{
					try
					{
						second = vault.Deposit(code);
					}
					catch (Exception exception)
					{
						secondError = exception;
					}
				}
			);
			firstThread.Start();
			secondThread.Start();
			firstThread.Join();
			secondThread.Join();

			Assert.Null(firstError);
			Assert.Null(secondError);
			Assert.Equal(expected, first);
			Assert.Equal(expected, second);
			Assert.Equal(code, vault.Retrieve(expected));

			int count = 0;
			foreach (Multihash id in vault.Enumerate())
			{
				Assert.Equal(expected, id);
				count++;
			}

			Assert.Equal(1, count);
		}

		[Fact]
		public void Retrieve_AdmittedBeforeDestroy_CanFinishWithExactBits()
		{
			VaultTestHook hook = new VaultTestHook();
			Vault vault = new Vault(new MemoryVaultProvider(hook));
			Code code = new Code("1011001110001");
			Multihash id = vault.Deposit(code);
			hook.PauseAt(VaultFaultPoint.RetrieveAfterAdmission);

			Code? retrieved = null;
			Exception? retrieveError = null;
			Thread retrieveThread = new Thread(
				delegate()
				{
					try
					{
						retrieved = vault.Retrieve(id);
					}
					catch (Exception exception)
					{
						retrieveError = exception;
					}
				}
			);
			retrieveThread.Start();
			hook.WaitUntilReached(VaultFaultPoint.RetrieveAfterAdmission);

			Assert.True(vault.Destroy(id));
			Assert.False(vault.Exists(id));

			hook.Release(VaultFaultPoint.RetrieveAfterAdmission);
			retrieveThread.Join();
			Assert.Null(retrieveError);
			Assert.Equal(code, retrieved);
			Assert.Throws<VaultNotFoundException>(
				delegate()
				{
					vault.Retrieve(id);
				}
			);
		}

		[Fact]
		public void TwoDestroys_YieldExactlyOneTrueAndOneFalse()
		{
			Vault vault = new Vault(new MemoryVaultProvider());
			Code code = new Code("10101");
			Multihash id = vault.Deposit(code);

			bool first = false;
			bool second = false;
			Thread firstThread = new Thread(
				delegate()
				{
					first = vault.Destroy(id);
				}
			);
			Thread secondThread = new Thread(
				delegate()
				{
					second = vault.Destroy(id);
				}
			);
			firstThread.Start();
			secondThread.Start();
			firstThread.Join();
			secondThread.Join();

			Assert.True(first ^ second);
			Assert.False(vault.Exists(id));
		}

		[Fact]
		public void FailedDepositAfterTransfer_DoesNotPublish()
		{
			VaultTestHook hook = new VaultTestHook();
			hook.FailAt(
				VaultFaultPoint.DepositAfterTransfer,
				new VaultUnavailableException("Injected deposit fault.")
			);
			Vault vault = new Vault(new MemoryVaultProvider(hook));
			Code code = new Code("1001");
			Multihash id = VaultTestCodes.IdentityOf(code);

			Assert.Throws<VaultUnavailableException>(
				delegate()
				{
					vault.Deposit(code);
				}
			);
			Assert.False(vault.Exists(id));
		}

		[Fact]
		public void InterruptedDuplicate_LeavesOriginalReadable()
		{
			VaultTestHook hook = new VaultTestHook();
			Vault vault = new Vault(new MemoryVaultProvider(hook));
			Code original = new Code("10110011");
			Multihash id = vault.Deposit(original);

			hook.FailAt(
				VaultFaultPoint.DepositAfterValidation,
				new VaultTransferException("Injected duplicate interrupt.")
			);

			Assert.Throws<VaultTransferException>(
				delegate()
				{
					vault.Deposit(original, id);
				}
			);

			Assert.Equal(original, vault.Retrieve(id));
			Assert.True(vault.Verify(id));
		}
		#endregion
	}
}
