using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogStoreGuardTests
	{
		#region store guard tests
		[Fact]
		public async Task ClosedReplicaCannotDestroyAReopenedLog()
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
					Assert.Equal(3, await writer.AppendAsync(new Code("101")));
				}

				ILogReplica stale = ((LogHandle)log).Replica;
				harness.Reopen();

				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(3, await reopened.GetCommittedBitLengthAsync());

				await Assert.ThrowsAsync<System.ObjectDisposedException>(
					async () =>
					{
						await stale.DestroyAsync();
					}
				);

				string destroyedPath = DiskLogLayout.GetDestroyedPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId)
				);
				Assert.False(DiskLogLayout.FileExists(destroyedPath));

				ILogReplica live = ((LogHandle)reopened).Replica;
				Assert.Equal(3, await live.GetCommittedBitLengthAsync());
				Assert.Equal(new Code("101"), await live.ReadExactlyAsync(0, 3));

				harness.Reopen();
				ILog again = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(3, await again.GetCommittedBitLengthAsync());
				ILogReplica againReplica = ((LogHandle)again).Replica;
				Assert.Equal(new Code("101"), await againReplica.ReadExactlyAsync(0, 3));
			}
		}

		[Fact]
		public async Task ExactReadPausedAcrossDisposeReopenAndRecreateFailsClosed()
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
					Assert.Equal(3, await writer.AppendAsync(new Code("111")));
				}

				ILogReplica stale = ((LogHandle)log).Replica;
				TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> release = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				((DiskLogReplica)stale).Store.AfterReadLengthSnapshot = delegate
				{
					reached.TrySetResult(true);
					release.Task.GetAwaiter().GetResult();
				};

				Task<Code> readTask = Task.Run(
					() => stale.ReadExactlyAsync(0, 3).AsTask()
				);
				await reached.Task;

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				ILogReplica reopenedReplica = ((LogHandle)reopened).Replica;
				await reopenedReplica.DestroyAsync();

				ILog replacement = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);
				await using(ILogWriter replacementWriter = await replacement.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(3, await replacementWriter.AppendAsync(new Code("000")));
				}

				release.TrySetResult(true);
				await Assert.ThrowsAsync<System.ObjectDisposedException>(
					async () =>
					{
						await readTask;
					}
				);

				ILogReplica live = ((LogHandle)replacement).Replica;
				Assert.Equal(new Code("000"), await live.ReadExactlyAsync(0, 3));
			}
		}

		[Fact]
		public async Task ExactReadPausedAcrossDestroyAndRecreateFailsDestroyed()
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
					Assert.Equal(3, await writer.AppendAsync(new Code("111")));
				}

				ILogReplica stale = ((LogHandle)log).Replica;
				TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> release = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				((DiskLogReplica)stale).Store.AfterReadLengthSnapshot = delegate
				{
					reached.TrySetResult(true);
					release.Task.GetAwaiter().GetResult();
				};

				Task<Code> readTask = Task.Run(
					() => stale.ReadExactlyAsync(0, 3).AsTask()
				);
				await reached.Task;

				await stale.DestroyAsync();
				ILog replacement = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);
				await using(ILogWriter replacementWriter = await replacement.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(3, await replacementWriter.AppendAsync(new Code("000")));
				}

				release.TrySetResult(true);
				await Assert.ThrowsAsync<LogDestroyedException>(
					async () =>
					{
						await readTask;
					}
				);

				ILogReplica live = ((LogHandle)replacement).Replica;
				Assert.Equal(new Code("000"), await live.ReadExactlyAsync(0, 3));
			}
		}

		#endregion
	}
}
