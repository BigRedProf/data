using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log
{
	public class MemoryLogIntegrityTests
	{
		#region integrity tests
		[Fact]
		public async Task WorkedExampleBookmarksAndSegmentDigestsMatchTheAppendix()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken(),
				LogIntegrityProfile.WholePrefixVersion
			);

			await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(new Code("101"));
				await writer.AppendAsync(new Code("1100101"));
				await writer.AppendAsync(new Code("00"));
			}

			LogBookmark bookmark0 = await log.Integrity.GetBookmarkAsync(0);
			LogBookmark bookmark3 = await log.Integrity.GetBookmarkAsync(3);
			LogBookmark bookmark10 = await log.Integrity.GetBookmarkAsync(10);
			LogBookmark bookmark12 = await log.Integrity.GetBookmarkAsync(12);

			Assert.Equal(
				"dc4c8669df128318c5790c414c870cc76c585268552851e78d3ee8604dbec0e3",
				LogTestHelpers.ToHex(bookmark0.Checksum.Digest)
			);
			Assert.Equal(
				"d7ddaa1417b01c662fcfdab2ce7a86a88170fb00aaa0a0b7c6126c4cc1ae418b",
				LogTestHelpers.ToHex(bookmark3.Checksum.Digest)
			);
			Assert.Equal(
				"e97a396cbde054e6248924392c18433a290d78e6f2523b4b35eb17f9f5a42d20",
				LogTestHelpers.ToHex(bookmark10.Checksum.Digest)
			);
			Assert.Equal(
				"46b866f65807282e129d3649fbd500a51827dc63618dea927b3d02e8bff7888b",
				LogTestHelpers.ToHex(bookmark12.Checksum.Digest)
			);

			SegmentDigests segment0 = await log.Integrity.GetSegmentDigestsAsync(0);
			Assert.Equal(
				"93b3726875bfd1de6779c1b57a1dac4f455ca9d66506578a8898240bf39858da",
				LogTestHelpers.ToHex(segment0.Content.Digest)
			);
			Assert.Equal(
				"6555de02aadedde973462f3fe56c5325c6dcb7ce8ce93bd21718ecc986f73ed2",
				LogTestHelpers.ToHex(segment0.Head.Digest)
			);

			await log.Integrity.VerifyAsync(bookmark12);
		}

		[Fact]
		public async Task VerificationRejectsAWrongLogId()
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

			LogBookmark bookmark = await log.Integrity.GetBookmarkAsync(3);
			LogBookmark wrongId = new LogBookmark(
				LogTestHelpers.SecondaryLogId,
				bookmark.BitOffset,
				bookmark.Checksum
			);

			await Assert.ThrowsAsync<LogIntegrityMismatchException>(
				async () =>
				{
					await log.Integrity.VerifyAsync(wrongId);
				}
			);
		}

		[Fact]
		public async Task VerificationRejectsDivergentSameLengthContent()
		{
			MemoryLogProvider firstProvider = new MemoryLogProvider();
			MemoryLogProvider secondProvider = new MemoryLogProvider();
			ILog first = await LogTestHelpers.CreateLogAsync(
				firstProvider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);
			ILog second = await LogTestHelpers.CreateLogAsync(
				secondProvider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);

			await using(ILogWriter firstWriter = await first.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await firstWriter.AppendAsync(new Code("101"));
			}

			await using(ILogWriter secondWriter = await second.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await secondWriter.AppendAsync(new Code("111"));
			}

			LogBookmark firstBookmark = await first.Integrity.GetBookmarkAsync(3);
			await Assert.ThrowsAsync<LogIntegrityMismatchException>(
				async () =>
				{
					await second.Integrity.VerifyAsync(firstBookmark);
				}
			);
		}

		[Fact]
		public async Task AV1BookmarkIsRejectedAgainstAV2LogWithTheSameBits()
		{
			MemoryLogProvider v1Provider = new MemoryLogProvider();
			MemoryLogProvider v2Provider = new MemoryLogProvider();
			ILog v1Log = await LogTestHelpers.CreateLogAsync(
				v1Provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken(),
				LogIntegrityProfile.WholePrefixVersion
			);
			ILog v2Log = await LogTestHelpers.CreateLogAsync(
				v2Provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken(),
				LogIntegrityProfile.HistoryTreeVersion
			);

			await using(ILogWriter v1Writer = await v1Log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await v1Writer.AppendAsync(new Code("101110010100"));
			}

			await using(ILogWriter v2Writer = await v2Log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await v2Writer.AppendAsync(new Code("101110010100"));
			}

			LogBookmark v1Bookmark = await v1Log.Integrity.GetBookmarkAsync(12);
			await Assert.ThrowsAsync<LogIntegrityMismatchException>(
				async () =>
				{
					await v2Log.Integrity.VerifyAsync(v1Bookmark);
				}
			);
		}

		[Fact]
		public async Task VerificationRejectsAnOutOfRangeOffsetAsReplicaBehind()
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

			LogBookmark future = new LogBookmark(
				LogTestHelpers.PrimaryLogId,
				4,
				LogIntegrityProfile.ComputeBookmarkChecksum(new Code("1010"))
			);

			await Assert.ThrowsAsync<LogReplicaBehindException>(
				async () =>
				{
					await log.Integrity.VerifyAsync(future);
				}
			);
		}

		[Fact]
		public async Task DifferentIdsWithTheSameBitsShareCanonicalChecksums()
		{
			MemoryLogProvider firstProvider = new MemoryLogProvider();
			MemoryLogProvider secondProvider = new MemoryLogProvider();
			ILog first = await LogTestHelpers.CreateLogAsync(
				firstProvider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);
			ILog second = await LogTestHelpers.CreateLogAsync(
				secondProvider,
				LogTestHelpers.SecondaryLogId,
				9,
				LogTestHelpers.EmptyToken()
			);

			await using(ILogWriter firstWriter = await first.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await firstWriter.AppendAsync(new Code("101110010100"));
			}

			await using(ILogWriter secondWriter = await second.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await secondWriter.AppendAsync(new Code("101110010100"));
			}

			LogBookmark firstBookmark = await first.Integrity.GetBookmarkAsync(12);
			LogBookmark secondBookmark = await second.Integrity.GetBookmarkAsync(12);
			Assert.Equal(firstBookmark.Checksum, secondBookmark.Checksum);
			Assert.NotEqual(firstBookmark.LogId, secondBookmark.LogId);
		}

		[Fact]
		public async Task OneAppendAndBitByBitAppendsProduceTheSameBookmark()
		{
			MemoryLogProvider firstProvider = new MemoryLogProvider();
			MemoryLogProvider secondProvider = new MemoryLogProvider();
			ILog first = await LogTestHelpers.CreateLogAsync(
				firstProvider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);
			ILog second = await LogTestHelpers.CreateLogAsync(
				secondProvider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken()
			);

			await using(ILogWriter firstWriter = await first.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await firstWriter.AppendAsync(new Code("101110010100"));
			}

			await using(ILogWriter secondWriter = await second.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				string bits = "101110010100";
				for(int i = 0; i < bits.Length; ++i)
					await secondWriter.AppendAsync(new Code(bits.Substring(i, 1)));
			}

			LogBookmark firstBookmark = await first.Integrity.GetBookmarkAsync(12);
			LogBookmark secondBookmark = await second.Integrity.GetBookmarkAsync(12);
			Assert.Equal(firstBookmark.Checksum, secondBookmark.Checksum);

			SegmentDigests firstSegment = await first.Integrity.GetSegmentDigestsAsync(0);
			SegmentDigests secondSegment = await second.Integrity.GetSegmentDigestsAsync(0);
			Assert.Equal(firstSegment.Head, secondSegment.Head);
		}

		[Fact]
		public async Task IncrementalIntegrityHashingStreamsBoundedChunks()
		{
			TrackingReadHook hook = new TrackingReadHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await LogTestHelpers.CreateLogAsync(
				provider,
				LogTestHelpers.PrimaryLogId,
				8,
				LogTestHelpers.EmptyToken(),
				LogIntegrityProfile.WholePrefixVersion
			);

			await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(new Code("101110010100"));
			}

			LogIntegrity integrity = (LogIntegrity)log.Integrity;
			integrity.ReadChunkBits = 4;
			hook.Bind(integrity);

			LogBookmark bookmark = await log.Integrity.GetBookmarkAsync(12);
			Assert.Equal(
				"46b866f65807282e129d3649fbd500a51827dc63618dea927b3d02e8bff7888b",
				LogTestHelpers.ToHex(bookmark.Checksum.Digest)
			);
			Assert.Equal(3, hook.ReadCount);
			Assert.Equal(3, hook.HashedCount);
			Assert.Equal(1, hook.MaxOutstandingChunks);

			((MemoryLogReplica)((LogHandle)log).Replica).Store.ForgetDigests();
			hook.Reset();
			SegmentDigests segment0 = await log.Integrity.GetSegmentDigestsAsync(0);
			Assert.Equal(
				"93b3726875bfd1de6779c1b57a1dac4f455ca9d66506578a8898240bf39858da",
				LogTestHelpers.ToHex(segment0.Content.Digest)
			);
			Assert.Equal(2, hook.ReadCount);
			Assert.Equal(2, hook.HashedCount);
			Assert.Equal(1, hook.MaxOutstandingChunks);
		}
		#endregion

		#region nested types
		private sealed class TrackingReadHook : ILogFaultHook
		{
			private int _outstanding;

			public int ReadCount
			{
				get;
				private set;
			}

			public int HashedCount
			{
				get;
				private set;
			}

			public int MaxOutstandingChunks
			{
				get;
				private set;
			}

			public void Bind(LogIntegrity integrity)
			{
				integrity.AfterChunkHashed = OnChunkHashed;
			}

			public void Reset()
			{
				ReadCount = 0;
				HashedCount = 0;
				MaxOutstandingChunks = 0;
				_outstanding = 0;
			}

			public ValueTask OnBoundaryAsync(
				LogFaultPoint point,
				CancellationToken cancellationToken
			)
			{
				if(point == LogFaultPoint.BeforeRead)
				{
					ReadCount++;
					_outstanding++;
					if(_outstanding > MaxOutstandingChunks)
						MaxOutstandingChunks = _outstanding;
				}

				return default;
			}

			private void OnChunkHashed()
			{
				HashedCount++;
				_outstanding--;
			}
		}
		#endregion
	}
}
