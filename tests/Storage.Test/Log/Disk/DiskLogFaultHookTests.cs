using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogFaultHookTests
	{
		#region fault hook tests
		[Fact]
		public async Task PauseBeforeAppendLeavesTheCommittedLengthUnchangedUntilRelease()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					hook.ArmPause(LogFaultPoint.BeforeAppend);
					Task<long> appendTask = writer.AppendAsync(new Code("101")).AsTask();
					await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

					Assert.Equal(0, await log.GetCommittedBitLengthAsync());
					Assert.False(appendTask.IsCompleted);

					hook.Release(LogFaultPoint.BeforeAppend);
					Assert.Equal(3, await appendTask);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task FailureBeforeAppendDoesNotMutateTheLog()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("101"));
					hook.ArmFailure(
						LogFaultPoint.BeforeAppend,
						new InvalidOperationException("injected append failure")
					);

					await Assert.ThrowsAsync<InvalidOperationException>(
						async () =>
						{
							await writer.AppendAsync(new Code("00"));
						}
					);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Equal(new Code("101"), await replica.ReadExactlyAsync(0, 3));
			}
		}

		[Fact]
		public async Task FailureAfterAppendReportsUnknownOutcomeAfterPublication()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					hook.ArmFailure(
						LogFaultPoint.AfterAppend,
						new InvalidOperationException("injected acknowledgment failure")
					);

					await Assert.ThrowsAsync<LogUnknownOutcomeException>(
						async () =>
						{
							await writer.AppendAsync(new Code("101"));
						}
					);

					await Assert.ThrowsAsync<LogStaleSessionException>(
						async () =>
						{
							await writer.AppendAsync(new Code("00"));
						}
					);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task PipelinedUnconditionalAppendsCommitInSubmissionOrder()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					hook.ArmPause(LogFaultPoint.BeforeAppend);
					Task<long> first = writer.AppendAsync(new Code("101")).AsTask();
					await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);
					Task<long> second = writer.AppendAsync(new Code("00")).AsTask();

					Assert.Equal(0, await log.GetCommittedBitLengthAsync());
					Assert.False(first.IsCompleted);
					Assert.False(second.IsCompleted);

					hook.Release(LogFaultPoint.BeforeAppend);
					Assert.Equal(3, await first);
					Assert.Equal(5, await second);
				}

				Assert.Equal(5, await log.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Equal(new Code("10100"), await replica.ReadExactlyAsync(0, 5));
			}
		}

		[Fact]
		public async Task DisposeWaitsForAnAppendPausedAfterCommit()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken());
				hook.ArmPause(LogFaultPoint.AfterAppend);
				Task<long> appendTask = writer.AppendAsync(new Code("101")).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.AfterAppend);

				Task disposeTask = writer.DisposeAsync().AsTask();
				Assert.False(disposeTask.IsCompleted);
				Assert.Equal(3, await log.GetCommittedBitLengthAsync());

				hook.Release(LogFaultPoint.AfterAppend);
				Assert.Equal(3, await appendTask);
				await disposeTask;
			}
		}

		[Fact]
		public async Task ReplacementSessionAppendsWhileRevokedAfterAppendRemainsPaused()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				Code tokenT = new Code("1010");
				Code tokenU = new Code("0101");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					tokenT
				);

				ILogWriter oldWriter = await log.OpenWriterAsync(tokenT);
				hook.ArmPause(LogFaultPoint.AfterAppend);
				Task<long> oldAppend = oldWriter.AppendAsync(new Code("101")).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.AfterAppend);
				Assert.Equal(3, await log.GetCommittedBitLengthAsync());

				ILogReplica replica = ((LogHandle)log).Replica;
				await replica.ChangeWriterAsync(tokenT, tokenU);
				ILogWriter successor = await log.OpenWriterAsync(tokenU);
				Task<long> successorAppend = successor.AppendAsync(new Code("00")).AsTask();
				Assert.Equal(5, await successorAppend);
				Assert.False(oldAppend.IsCompleted);

				hook.Release(LogFaultPoint.AfterAppend);
				Assert.Equal(3, await oldAppend);
				await Assert.ThrowsAsync<LogStaleSessionException>(
					async () =>
					{
						await oldWriter.AppendAsync(new Code("1"));
					}
				);

				Assert.Equal(5, await log.GetCommittedBitLengthAsync());
				Assert.Equal(new Code("10100"), await replica.ReadExactlyAsync(0, 5));

				await successor.DisposeAsync();
				await oldWriter.DisposeAsync();
			}
		}

		[Fact]
		public async Task ReplacementSessionAppendsWhileRevokedBeforeAppendRemainsPaused()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				Code tokenT = new Code("1010");
				Code tokenU = new Code("0101");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					tokenT
				);

				ILogWriter oldWriter = await log.OpenWriterAsync(tokenT);
				hook.ArmPause(LogFaultPoint.BeforeAppend);
				Task<long> oldAppend = oldWriter.AppendAsync(new Code("101")).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);
				Assert.Equal(0, await log.GetCommittedBitLengthAsync());

				ILogReplica replica = ((LogHandle)log).Replica;
				await replica.ChangeWriterAsync(tokenT, tokenU);
				ILogWriter successor = await log.OpenWriterAsync(tokenU);
				Assert.Equal(2, await successor.AppendAsync(new Code("00")));
				Assert.False(oldAppend.IsCompleted);

				hook.Release(LogFaultPoint.BeforeAppend);
				await Assert.ThrowsAsync<LogStaleSessionException>(
					async () =>
					{
						await oldAppend;
					}
				);

				Assert.Equal(2, await log.GetCommittedBitLengthAsync());
				Assert.Equal(new Code("00"), await replica.ReadExactlyAsync(0, 2));

				await successor.DisposeAsync();
				await oldWriter.DisposeAsync();
			}
		}

		[Fact]
		public async Task DisposeWaitsForAnAppendStartedConcurrentlyBeforeAdmission()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken());
				hook.ArmPause(LogFaultPoint.BeforeAppend);
				Task<long> appendTask = writer.AppendAsync(new Code("101")).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

				Task disposeTask = writer.DisposeAsync().AsTask();
				Assert.False(disposeTask.IsCompleted);
				Assert.False(appendTask.IsCompleted);

				hook.Release(LogFaultPoint.BeforeAppend);
				Assert.Equal(3, await appendTask);
				await disposeTask;
				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task PauseBeforeReadDoesNotReturnBitsUntilRelease()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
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

				ILogReplica replica = ((LogHandle)log).Replica;
				hook.ArmPause(LogFaultPoint.BeforeRead);
				Task<Code> readTask = replica.ReadExactlyAsync(0, 3).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeRead);
				Assert.False(readTask.IsCompleted);

				hook.Release(LogFaultPoint.BeforeRead);
				Assert.Equal(new Code("101"), await readTask);
			}
		}

		[Fact]
		public async Task FailureBeforeReadDoesNotAdvanceAConsumerCursor()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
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

				await using(ILogReader reader = await log.OpenReaderAsync(0))
				{
					hook.ArmFailure(
						LogFaultPoint.BeforeRead,
						new InvalidOperationException("injected read failure")
					);

					await Assert.ThrowsAsync<InvalidOperationException>(
						async () =>
						{
							await reader.ReadAvailableAsync(3);
						}
					);
					Assert.Equal(0, reader.BitOffset);
				}
			}
		}
		#endregion
	}
}
