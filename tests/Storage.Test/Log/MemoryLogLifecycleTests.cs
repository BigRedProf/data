using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log
{
	public class MemoryLogLifecycleTests
	{
		#region lifecycle tests
		[Fact]
		public async Task CreateFailsWhenTheLogIdAlreadyExists()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			LogDefinition definition = LogTestHelpers.CreateDefinition(
				LogTestHelpers.PrimaryLogId,
				8
			);
			await provider.CreateAsync(definition, LogTestHelpers.EmptyToken());

			await Assert.ThrowsAsync<ArgumentException>(
				async () =>
				{
					await provider.CreateAsync(definition, LogTestHelpers.EmptyToken());
				}
			);
		}

		[Fact]
		public async Task DestroyInvalidatesOpenHandlesAndAllowsANewIncarnation()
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
			}

			ILogReplica stale = ((LogHandle)log).Replica;
			await stale.DestroyAsync();

			await Assert.ThrowsAsync<LogDestroyedException>(
				async () =>
				{
					await stale.GetCommittedBitLengthAsync();
				}
			);
			await Assert.ThrowsAsync<LogDestroyedException>(
				async () =>
				{
					await log.GetCommittedBitLengthAsync();
				}
			);

			ILog replacement = await LogTestHelpers.CreateLogAsync(
				provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);
			Assert.Equal(0, await replacement.GetCommittedBitLengthAsync());
			await Assert.ThrowsAsync<LogDestroyedException>(
				async () =>
				{
					await stale.GetCommittedBitLengthAsync();
				}
			);
		}

		[Fact]
		public async Task OpenReturnsAnIndependentHandleToTheSameReplica()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			await LogTestHelpers.CreateLogAsync(
				provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);

			ILog opened = await provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
			await using(ILogWriter writer = await opened.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(new Code("11"));
			}

			Assert.Equal(2, await opened.GetCommittedBitLengthAsync());
		}

		[Fact]
		public async Task TwoReplicaHandlesShareCommittedBitsButKeepSeparateIntegrityBindings()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog first = await LogTestHelpers.CreateLogAsync(
				provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);
			ILog second = await provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);

			await using(ILogWriter writer = await first.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(new Code("101"));
			}

			Assert.Equal(3, await second.GetCommittedBitLengthAsync());
			LogBookmark bookmark = await first.Integrity.GetBookmarkAsync(3);
			await second.Integrity.VerifyAsync(bookmark);
			Assert.NotSame(first.Integrity, second.Integrity);
		}
		#endregion
	}
}
