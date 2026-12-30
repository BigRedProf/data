using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogLifecycleTests
	{
		#region lifecycle tests
		[Fact]
		public async Task CreateFailsWhenTheLogIdAlreadyExists()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				LogDefinition definition = LogTestHelpers.CreateDefinition(
					LogTestHelpers.PrimaryLogId,
					8
				);
				await harness.Provider.CreateAsync(definition, 8, LogTestHelpers.EmptyToken());

				await Assert.ThrowsAsync<ArgumentException>(
					async () =>
					{
						await harness.Provider.CreateAsync(definition, 8, LogTestHelpers.EmptyToken());
					}
				);
			}
		}

		[Fact]
		public async Task DestroyInvalidatesOpenHandlesAndAllowsANewIncarnation()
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

				ILog replacement = await harness.CreateLogAsync(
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
		}

		[Fact]
		public async Task OpenReturnsAnIndependentHandleToTheSameReplica()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				ILog opened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				await using(ILogWriter writer = await opened.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("11"));
				}

				Assert.Equal(2, await opened.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task TwoReplicaHandlesShareCommittedBitsButKeepSeparateIntegrityBindings()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog first = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);
				ILog second = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);

				await using(ILogWriter writer = await first.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("101"));
				}

				Assert.Equal(3, await second.GetCommittedBitLengthAsync());
				LogBookmark bookmark = await first.Integrity.GetBookmarkAsync(3);
				await second.Integrity.VerifyAsync(bookmark);
				Assert.NotSame(first.Integrity, second.Integrity);
			}
		}

		[Fact]
		public async Task OpenMissingLogIsDistinctFromUnavailableStorage()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				await Assert.ThrowsAsync<LogInvalidRangeException>(
					async () =>
					{
						await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
					}
				);
			}
		}
		#endregion
	}
}
