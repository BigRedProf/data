using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log
{
	public class MemoryLogAuthorityTests
	{
		#region authority tests
		[Fact]
		public async Task StaleWriterTokenIsRejectedAtTheSameLength()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			Code tokenT = new Code("1010");
			Code tokenU = new Code("0101");
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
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

		[Fact]
		public async Task OldOffsetWithNewTokenIsRejectedWithoutMutation()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			Code tokenT = new Code("11");
			Code tokenU = new Code("00");
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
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

		[Fact]
		public async Task FailedConditionalAppendDoesNotMutateTheLog()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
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

		[Fact]
		public async Task SecondWriterAcquisitionIsBusyUntilTheFirstSessionCloses()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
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

		[Fact]
		public async Task IdenticalTokenReplacementIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			Code token = new Code("101");
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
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

		[Fact]
		public async Task ConcurrentConditionalAppendsAtTheSameTailAdmitAtMostOneWinner()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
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
		#endregion
	}
}
