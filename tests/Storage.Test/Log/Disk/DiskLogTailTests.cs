using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogTailTests
	{
		#region private fields
		// A fixed repeating pattern stands in for "arbitrary" append content. Per
		// CODING_GUIDELINES.md ("never use randomness in unit tests; always use
		// deterministic values"), bytes are tiled from this constant instead of a
		// seeded Random.
		private static readonly byte[] _contentPattern = new byte[]
		{
			0xA5, 0x3C, 0xF0, 0x0F, 0x99, 0x66, 0x12, 0xED
		};

		// A single fixed byte stands in for leftover write debris; it only needs to
		// differ from _contentPattern so a mismatch is easy to recognize.
		private const byte _debrisByte = 0xCC;
		#endregion

		#region unit tests
		[Theory]
		[InlineData(7)]
		[InlineData(4096)]
		[InlineData(32768)]
		[InlineData(32771)]
		[InlineData(100001)]
		public async Task ReopenAfterEveryAppendMatchesTheModelDespiteCrashDebris(long segmentCapacityBits)
		{
			// Fixed, explicit append lengths (bits) replacing a randomized sweep, chosen
			// to land below, at, and above DiskLogLayout.BlockBits (32768) -- the
			// finished-block boundary -- once and twice over, plus small and near-capacity
			// sizes. The tiny capacity (7 bits) can't hold most of these, so it gets its
			// own small, explicit list of capacity-relative sizes instead.
			long[] appendLengthsInBits = segmentCapacityBits == 7
				? new long[] { 1, 3, 6, 7, 8, 14, 15, 17, 21, 28, 35, 39 }
				: new long[]
				{
					1, 100, 4095,
					DiskLogLayout.BlockBits - 1, DiskLogLayout.BlockBits, DiskLogLayout.BlockBits + 1,
					(2 * DiskLogLayout.BlockBits) - 1, 2 * DiskLogLayout.BlockBits, (2 * DiskLogLayout.BlockBits) + 1,
					12345, 45000, 89999
				};

			LogBitBuffer model = new LogBitBuffer();
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, segmentCapacityBits, new Code(0));
				int lengthIndex = 0;
				for(int round = 0; round < 4; ++round)
				{
					await using(ILogWriter writer = await log.OpenWriterAsync(new Code(0)))
					{
						for(int i = 0; i < 3; ++i)
						{
							long contentLength = appendLengthsInBits[lengthIndex++];
							byte[] bytes = BuildPatternBytes(_contentPattern, (int)(contentLength / 8) + 1);
							Code content = new Code(bytes, (int)contentLength);
							model.Append(content);
							Assert.Equal(model.Length, await writer.AppendAsync(content));
						}
					}

					LeaveDebris(harness.GetLogDirectory(LogTestHelpers.PrimaryLogId), model.Length, segmentCapacityBits);
					harness.Reopen();
					log = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					Assert.Equal(model.Length, await log.GetCommittedBitLengthAsync());
					ILogReplica replica = ((LogHandle)log).Replica;
					Assert.True(model.Read(0, (int)model.Length) == await replica.ReadExactlyAsync(0, (int)model.Length));

					// Explicit boundary reads (first bit, last bit, first half, second
					// half) replace a randomized sweep of partial reads.
					int length = (int)model.Length;
					(int start, int count)[] boundaryReads = new (int start, int count)[]
					{
						(0, 1),
						(length - 1, 1),
						(0, length / 2),
						(length / 2, length - (length / 2))
					};
					foreach((int start, int count) in boundaryReads)
						Assert.True(model.Read(start, count) == await replica.ReadExactlyAsync(start, count));
				}
			}
		}

		[Fact]
		public async Task EverySingleBitOfManifestDamageIsDetected()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 4096, new Code("1011"));
				await using(ILogWriter writer = await log.OpenWriterAsync(new Code("1011")))
					await writer.AppendAsync(new Code("110010111"));

				string path = DiskLogLayout.GetManifestPath(harness.GetLogDirectory(LogTestHelpers.PrimaryLogId));
				byte[] original = File.ReadAllBytes(path);
				for(int bit = 0; bit < original.Length * 8; ++bit)
				{
					byte[] damaged = (byte[])original.Clone();
					damaged[bit / 8] ^= (byte)(1 << (bit % 8));
					File.WriteAllBytes(path, damaged);
					harness.Reopen();
					await Assert.ThrowsAsync<LogCorruptStorageException>(
						async () => await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId)
					);
				}
			}
		}

		[Fact]
		public async Task VerifyDetectsSegmentDamageAfterAWriteOnceAppend()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 1 << 20, new Code(0));
				await using(ILogWriter writer = await log.OpenWriterAsync(new Code(0)))
					await writer.AppendAsync(new Code(new byte[10000]));

				LogBookmark bookmark = await log.Integrity.GetBookmarkAsync(80000);
				await log.Integrity.VerifyAsync(bookmark);

				string path = DiskLogLayout.GetSegmentPath(harness.GetLogDirectory(LogTestHelpers.PrimaryLogId), 0);
				byte[] bytes = File.ReadAllBytes(path);
				bytes[500] ^= 4;
				File.WriteAllBytes(path, bytes);

				await Assert.ThrowsAsync<LogIntegrityMismatchException>(
					async () => await log.Integrity.VerifyAsync(bookmark)
				);
			}
		}

		[Fact]
		public async Task ReadWithinTheFinishedPortionIgnoresTheManifestOnlyTail()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				// Capacity 100001 with 32769 committed bits leaves exactly one bit of open
				// block in the manifest tail, past the 32768-bit finished (file-backed) length.
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 100001, new Code(0));
				byte[] bytes = BuildPatternBytes(_contentPattern, (32769 / 8) + 1);
				Code content = new Code(bytes, 32769);

				await using(ILogWriter writer = await log.OpenWriterAsync(new Code(0)))
					Assert.Equal(32769, await writer.AppendAsync(content));

				ILogReplica replica = ((LogHandle)log).Replica;
				Code finished = await replica.ReadExactlyAsync(0, 32768);
				for(int i = 0; i < 32768; ++i)
					Assert.Equal(content[i], finished[i]);
			}
		}

		[Fact]
		public async Task DisposeWaitsForAnInFlightAppendBeforeReleasingTheRoot()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				ILogWriter writer = await log.OpenWriterAsync(new Code(0));
				DiskLogStore store = ((DiskLogReplica)((LogHandle)log).Replica).Store;

				TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> release = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				store.AfterAppendAcceptedBeforeWrite = delegate
				{
					reached.TrySetResult(true);
					release.Task.GetAwaiter().GetResult();
				};

				Task<long> appendTask = Task.Run(() => writer.AppendAsync(new Code("111")).AsTask());
				await reached.Task;

				Task disposeTask = Task.Run(() => harness.Provider.Dispose());
				await Task.Delay(50);
				Assert.False(disposeTask.IsCompleted);

				release.TrySetResult(true);
				await Assert.ThrowsAsync<LogStaleSessionException>(async () => await appendTask);
				await disposeTask;

				using(DiskLogProvider reopenedProvider = new DiskLogProvider(harness.RootDirectory))
				{
					ILog reopened = await reopenedProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					Assert.Equal(0, await reopened.GetCommittedBitLengthAsync());
				}
			}
		}

		[Fact]
		public async Task DestroyWaitsForAnInFlightAppendBeforeTheLogCanBeRecreated()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				ILogWriter writer = await log.OpenWriterAsync(new Code(0));
				ILogReplica replica = ((LogHandle)log).Replica;
				DiskLogStore store = ((DiskLogReplica)replica).Store;

				TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> release = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> marked = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				store.AfterAppendAcceptedBeforeWrite = delegate
				{
					reached.TrySetResult(true);
					release.Task.GetAwaiter().GetResult();
				};
				store.AfterDestroyMarkedBeforeDrain = delegate
				{
					marked.TrySetResult(true);
				};

				Task<long> appendTask = Task.Run(() => writer.AppendAsync(new Code("111")).AsTask());
				await reached.Task;

				Task destroyTask = Task.Run(() => replica.DestroyAsync().AsTask());
				// Destroy marks the replica destroyed (clearing the active session) before it
				// drains the in-flight append. Waiting for that mark, rather than a fixed delay,
				// guarantees the append's second check below observes it instead of racing a
				// starved thread pool.
				await marked.Task;
				Assert.False(destroyTask.IsCompleted);

				release.TrySetResult(true);
				await Assert.ThrowsAsync<LogStaleSessionException>(async () => await appendTask);
				await destroyTask;

				ILog recreated = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				Assert.Equal(0, await recreated.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task DisposeWaitsForAnInFlightDestroyToPublishItsMarkerBeforeReleasingTheRoot()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				ILogReplica replica = ((LogHandle)log).Replica;
				DiskLogStore store = ((DiskLogReplica)replica).Store;

				TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> release = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				store.BeforePublishDestroyedMarker = delegate
				{
					reached.TrySetResult(true);
					release.Task.GetAwaiter().GetResult();
				};

				Task destroyTask = Task.Run(() => replica.DestroyAsync().AsTask());
				await reached.Task;

				// The last provider for this root disposing concurrently must not release
				// root ownership (and let a successor recover this directory) until the
				// in-flight destroy above has durably published its marker.
				Task disposeTask = Task.Run(() => harness.Provider.Dispose());
				await Task.Delay(50);
				Assert.False(disposeTask.IsCompleted);

				release.TrySetResult(true);
				await destroyTask;
				await disposeTask;

				harness.Reopen();
				ILog recreated = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				Assert.Equal(0, await recreated.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task DestroyRevertsToOpenWhenTheMarkerCannotBePublished()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				ILogReplica replica = ((LogHandle)log).Replica;

				// A directory occupying the destroyed-marker path makes publishing it fail,
				// the same way a disk-full or permission failure would.
				string destroyedPath = DiskLogLayout.GetDestroyedPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId)
				);
				Directory.CreateDirectory(destroyedPath);

				await Assert.ThrowsAsync<LogUnavailableException>(
					async () => await replica.DestroyAsync()
				);

				Directory.Delete(destroyedPath);

				// The replica stayed open: it still accepts writes, and a later destroy
				// (once the marker can actually be published) still succeeds.
				await using(ILogWriter writer = await log.OpenWriterAsync(new Code(0)))
					Assert.Equal(3, await writer.AppendAsync(new Code("111")));

				await replica.DestroyAsync();

				ILog recreated = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, 8, new Code(0));
				Assert.Equal(0, await recreated.GetCommittedBitLengthAsync());
			}
		}
		#endregion

		#region private functions
		private static byte[] BuildPatternBytes(byte[] pattern, int byteCount)
		{
			byte[] bytes = new byte[byteCount];
			for(int i = 0; i < byteCount; ++i)
				bytes[i] = pattern[i % pattern.Length];
			return bytes;
		}

		private static void LeaveDebris(string logDirectory, long length, long segmentCapacityBits)
		{
			// What a writer killed between its block writes and its manifest commit leaves behind.
			long position = length % segmentCapacityBits;
			long finished = position - (position % DiskLogLayout.BlockBits);
			byte[] debris = new byte[5000];
			Array.Fill(debris, _debrisByte);
			using(FileStream stream = new FileStream(
				DiskLogLayout.GetSegmentPath(logDirectory, length / segmentCapacityBits),
				FileMode.OpenOrCreate
			))
			{
				stream.Seek(finished / 8, SeekOrigin.Begin);
				stream.Write(debris, 0, debris.Length);
			}
		}
		#endregion
	}
}
