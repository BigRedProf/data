using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogAuthorityTests
	{
		#region authority tests
		[Fact]
		public async Task StaleWriterTokenIsRejectedAtTheSameLength()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				Code tokenT = new Code("1010");
				Code tokenU = new Code("0101");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					tokenT
				);

				ILogWriter writer = await log.OpenWriterAsync(tokenT);
				Assert.Equal(3, await writer.AppendAsync(new Code("101")));
				Assert.Equal(10, await writer.AppendAsync(new Code("1100101")));

				ILogReplica replica = ((LogHandle)log).Replica;
				await replica.ChangeWriterAsync(tokenT, tokenU);

				await Assert.ThrowsAsync<LogStaleSessionException>(
					async () =>
					{
						await writer.AppendAsync(10, new Code("00"));
					}
				);
				await writer.DisposeAsync();

				await Assert.ThrowsAsync<LogTokenMismatchException>(
					async () =>
					{
						await log.OpenWriterAsync(tokenT);
					}
				);

				Assert.Equal(10, await log.GetCommittedBitLengthAsync());
				Assert.Equal(new Code("1011100101"), await replica.ReadExactlyAsync(0, 10));

				await using(ILogWriter successor = await log.OpenWriterAsync(tokenU))
				{
					Assert.Equal(12, await successor.AppendAsync(10, new Code("00")));
				}
			}
		}

		[Fact]
		public async Task OldOffsetWithNewTokenIsRejectedWithoutMutation()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				Code tokenT = new Code("11");
				Code tokenU = new Code("00");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					tokenT
				);

				await using(ILogWriter first = await log.OpenWriterAsync(tokenT))
				{
					await first.AppendAsync(new Code("101"));
				}

				ILogReplica replica = ((LogHandle)log).Replica;
				await replica.ChangeWriterAsync(tokenT, tokenU);

				await using(ILogWriter successor = await log.OpenWriterAsync(tokenU))
				{
					await Assert.ThrowsAsync<LogOffsetMismatchException>(
						async () =>
						{
							await successor.AppendAsync(0, new Code("111"));
						}
					);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
				Assert.Equal(new Code("101"), await replica.ReadExactlyAsync(0, 3));
			}
		}

		[Fact]
		public async Task FailedConditionalAppendDoesNotMutateTheLog()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("101"));
					await Assert.ThrowsAsync<LogOffsetMismatchException>(
						async () =>
						{
							await writer.AppendAsync(0, new Code("11111"));
						}
					);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Equal(new Code("101"), await replica.ReadExactlyAsync(0, 3));
			}
		}

		[Fact]
		public async Task SecondWriterAcquisitionIsBusyUntilTheFirstSessionCloses()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				ILogWriter first = await log.OpenWriterAsync(LogTestHelpers.EmptyToken());
				await Assert.ThrowsAsync<LogWriterBusyException>(
					async () =>
					{
						await log.OpenWriterAsync(LogTestHelpers.EmptyToken());
					}
				);

				await first.DisposeAsync();

				await using(ILogWriter second = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(1, await second.AppendAsync(new Code("1")));
				}
			}
		}

		[Fact]
		public async Task IdenticalTokenReplacementIsRejected()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				Code token = new Code("101");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					token
				);

				ILogReplica replica = ((LogHandle)log).Replica;
				await Assert.ThrowsAsync<System.ArgumentException>(
					async () =>
					{
						await replica.ChangeWriterAsync(token, new Code("101"));
					}
				);

				WriterState state = await replica.GetWriterStateAsync();
				Assert.Equal(token, state.WriterToken);
			}
		}

		[Fact]
		public async Task ConcurrentConditionalAppendsAtTheSameTailAdmitAtMostOneWinner()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Task<long> first = writer.AppendAsync(0, new Code("101")).AsTask();
					Task<long> second = writer.AppendAsync(0, new Code("111")).AsTask();

					int successCount = 0;
					int mismatchCount = 0;
					try
					{
						await first;
						successCount++;
					}
					catch(LogOffsetMismatchException)
					{
						mismatchCount++;
					}

					try
					{
						await second;
						successCount++;
					}
					catch(LogOffsetMismatchException)
					{
						mismatchCount++;
					}

					Assert.Equal(1, successCount);
					Assert.Equal(1, mismatchCount);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task StaleTokensAndSupersededSessionsAreRejectedAfterReopen()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				Code tokenT = new Code("1010");
				Code tokenU = new Code("0101");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					tokenT
				);
				ILogWriter staleWriter = await log.OpenWriterAsync(tokenT);
				Assert.Equal(3, await staleWriter.AppendAsync(new Code("101")));

				ILogReplica replica = ((LogHandle)log).Replica;
				await replica.ChangeWriterAsync(tokenT, tokenU);

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				ILogReplica reopenedReplica = ((LogHandle)reopened).Replica;
				WriterState state = await reopenedReplica.GetWriterStateAsync();
				Assert.Equal(tokenU, state.WriterToken);
				Assert.Equal(3, state.CommittedBitLength);

				await Assert.ThrowsAsync<System.ObjectDisposedException>(
					async () =>
					{
						await staleWriter.AppendAsync(new Code("00"));
					}
				);
				await staleWriter.DisposeAsync();

				await Assert.ThrowsAsync<LogTokenMismatchException>(
					async () =>
					{
						await reopened.OpenWriterAsync(tokenT);
					}
				);

				await using(ILogWriter successor = await reopened.OpenWriterAsync(tokenU))
				{
					Assert.Equal(5, await successor.AppendAsync(3, new Code("00")));
				}
			}
		}
		#endregion
	}
}
