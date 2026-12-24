using BigRedProf.Data.Storage.Vault;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class DiskVaultConformanceTests
	{
		#region conformance
		[Fact]
		public void V01_RoundTripPreservesExactBitsIncludingTrailingZeros()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertRoundTripExactBits(harness);
			}
		}

		[Fact]
		public void V03_BoundedStreamingStaysWithinChunkBuffer()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertBoundedStreamingBeyondChunkBuffer(harness);
			}
		}

		[Fact]
		public void V04_PausedDepositAfterTransferIsInvisible()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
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
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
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
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertWrongExpectedIdentityDoesNotPublish(harness);
			}
		}

		[Fact]
		public void V05_InterruptedDuplicateLeavesOriginal()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertInterruptedDuplicateLeavesOriginal(harness);
			}
		}

		[Fact]
		public void V06_ConcurrentIdenticalDepositsShareOneMember()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertConcurrentIdenticalDepositsShareOneMember(harness);
			}
		}

		[Fact]
		public void V06_ConcurrentIndependentDepositsSucceed()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertConcurrentIndependentDeposits(harness);
			}
		}

		[Fact]
		public void V07_PublicationIsVisibleBeforeReply()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertPublicationVisibleBeforeReply(harness);
			}
		}

		[Fact]
		public void V08_DepositDestroyOrdersAndBooleans()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertDepositDestroyOrdersAndBoolean(harness);
			}
		}

		[Fact]
		public void V08_TwoDestroysYieldOneTrue()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertTwoDestroysYieldOneTrue(harness);
			}
		}

		[Fact]
		public void V08_DestroyAfterPublicationWins()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertForcedDepositDestroyOrders(harness);
			}
		}

		[Fact]
		public void V09_RetrieveAdmittedBeforeDestroyFinishesOrFailsExplicitly()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertRetrieveAdmittedBeforeDestroyCanFinish(harness);
			}
		}

		[Fact]
		public void V09_InterruptedDestinationDoesNotSucceed()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertInterruptedDestinationDoesNotSucceed(harness);
			}
		}

		[Fact]
		public void V09_MissingRetrieveWritesNoBits()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertMissingRetrieveWritesNoBits(harness);
			}
		}

		[Fact]
		public void V11_DamagedContentIsNotVerified()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertDamagedContentIsNotVerified(harness);
			}
		}

		[Fact]
		public void V11_CorruptDuplicateLeavesDamagedEntry()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertCorruptDuplicateLeavesDamagedEntry(harness);
			}
		}

		[Fact]
		public void V11_UnavailableIsDistinctFromAbsence()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertUnavailableIsDistinct(harness);
			}
		}

		[Fact]
		public void V12_EnumerateOmitsStagingAndIncludesContinuousMembers()
		{
			using (DiskVaultConformanceHarness harness = new DiskVaultConformanceHarness())
			{
				VaultProviderConformance.AssertEnumerateOmitsStagingAndReportsContinuousMembers(harness);
			}
		}
		#endregion
	}
}
