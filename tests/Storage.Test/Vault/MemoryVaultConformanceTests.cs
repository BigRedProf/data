using BigRedProf.Data.Storage.Vault;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class MemoryVaultConformanceTests
	{
		#region conformance
		[Fact]
		public void V01_RoundTripPreservesExactBitsIncludingTrailingZeros()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertRoundTripExactBits(harness);
			}
		}

		[Fact]
		public void V03_BoundedStreamingStaysWithinChunkBuffer()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertBoundedStreamingBeyondChunkBuffer(harness);
			}
		}

		[Fact]
		public void V04_PausedDepositAfterTransferIsInvisible()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertPausedDepositIsInvisible(
					harness,
					VaultFaultPoint.DepositAfterTransfer
				);
			}
		}

		[Fact]
		public void V04_PausedDepositAfterValidationIsInvisible()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertPausedDepositIsInvisible(
					harness,
					VaultFaultPoint.DepositAfterValidation
				);
			}
		}

		[Fact]
		public void V05_WrongExpectedIdentityDoesNotPublish()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertWrongExpectedIdentityDoesNotPublish(harness);
			}
		}

		[Fact]
		public void V05_InterruptedDuplicateLeavesOriginal()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertInterruptedDuplicateLeavesOriginal(harness);
			}
		}

		[Fact]
		public void V06_ConcurrentIdenticalDepositsShareOneMember()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertConcurrentIdenticalDepositsShareOneMember(harness);
			}
		}

		[Fact]
		public void V06_ConcurrentIndependentDepositsSucceed()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertConcurrentIndependentDeposits(harness);
			}
		}

		[Fact]
		public void V07_PublicationIsVisibleBeforeReply()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertPublicationVisibleBeforeReply(harness);
			}
		}

		[Fact]
		public void V08_DepositDestroyOrdersAndBooleans()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertDepositDestroyOrdersAndBoolean(harness);
			}
		}

		[Fact]
		public void V08_TwoDestroysYieldOneTrue()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertTwoDestroysYieldOneTrue(harness);
			}
		}

		[Fact]
		public void V08_DestroyAfterPublicationWins()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertForcedDepositDestroyOrders(harness);
			}
		}

		[Fact]
		public void V09_RetrieveAdmittedBeforeDestroyFinishesOrFailsExplicitly()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertRetrieveAdmittedBeforeDestroyCanFinish(harness);
			}
		}

		[Fact]
		public void V09_InterruptedDestinationDoesNotSucceed()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertInterruptedDestinationDoesNotSucceed(harness);
			}
		}

		[Fact]
		public void V09_MissingRetrieveWritesNoBits()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertMissingRetrieveWritesNoBits(harness);
			}
		}

		[Fact]
		public void V11_DamagedContentIsNotVerified()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertDamagedContentIsNotVerified(harness);
			}
		}

		[Fact]
		public void V11_CorruptDuplicateLeavesDamagedEntry()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertCorruptDuplicateLeavesDamagedEntry(harness);
			}
		}

		[Fact]
		public void V11_UnavailableIsDistinctFromAbsence()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertUnavailableIsDistinct(harness);
			}
		}

		[Fact]
		public void V12_EnumerateOmitsStagingAndIncludesContinuousMembers()
		{
			using (MemoryVaultConformanceHarness harness = new MemoryVaultConformanceHarness())
			{
				VaultProviderConformance.AssertEnumerateOmitsStagingAndReportsContinuousMembers(harness);
			}
		}
		#endregion
	}
}
