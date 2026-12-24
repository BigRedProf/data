using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogReaderTests
	{
		#region reader tests
		[Fact]
		public async Task IndependentReadersDoNotShareMutablePosition()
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
					await writer.AppendAsync(new Code("10111001"));
				}

				await using(ILogReader first = await log.OpenReaderAsync(0))
				await using(ILogReader second = await log.OpenReaderAsync(0))
				{
					Assert.Equal(new Code("101"), await first.ReadAvailableAsync(3));
					Assert.Equal(new Code("10111"), await second.ReadAvailableAsync(5));
					Assert.Equal(new Code("110"), await first.ReadAvailableAsync(3));
					Assert.Equal(6, first.BitOffset);
					Assert.Equal(5, second.BitOffset);
					Assert.Equal(new Code("01"), await first.ReadAvailableAsync(2));
				}
			}
		}

		[Fact]
		public async Task FailedReadDoesNotAdvanceTheCursor()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogReader reader = await log.OpenReaderAsync(0))
				{
					await Assert.ThrowsAsync<System.ArgumentOutOfRangeException>(
						async () =>
						{
							await reader.ReadAvailableAsync(0);
						}
					);
					Assert.Equal(0, reader.BitOffset);
				}
			}
		}

		[Fact]
		public async Task OpeningPastTheCommittedLengthIsRejected()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await Assert.ThrowsAsync<LogInvalidRangeException>(
					async () =>
					{
						await log.OpenReaderAsync(1);
					}
				);
			}
		}

		[Fact]
		public async Task WaitForContentCompletesWhenAnAppendPublishesBits()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogReader reader = await log.OpenReaderAsync(0))
				{
					Task waitTask = reader.WaitForContentAsync().AsTask();
					Assert.False(waitTask.IsCompleted);

					await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
					{
						await writer.AppendAsync(new Code("1"));
					}

					await waitTask;
					Assert.Equal(new Code("1"), await reader.ReadAvailableAsync(1));
				}
			}
		}

		[Fact]
		public async Task CancelledWaitDoesNotMoveTheCursor()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogReader reader = await log.OpenReaderAsync(0))
				{
					using(CancellationTokenSource cancellation = new CancellationTokenSource())
					{
						Task waitTask = reader.WaitForContentAsync(cancellation.Token).AsTask();
						cancellation.Cancel();
						await Assert.ThrowsAnyAsync<System.OperationCanceledException>(
							async () =>
							{
								await waitTask;
							}
						);
					}

					Assert.Equal(0, reader.BitOffset);
				}
			}
		}

		[Fact]
		public async Task DestroyWakesWaitersWithATerminalError()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogReader reader = await log.OpenReaderAsync(0))
				{
					Task waitTask = reader.WaitForContentAsync().AsTask();
					ILogReplica replica = ((LogHandle)log).Replica;
					await replica.DestroyAsync();
					await Assert.ThrowsAsync<LogDestroyedException>(
						async () =>
						{
							await waitTask;
						}
					);
				}
			}
		}
		#endregion
	}
}
