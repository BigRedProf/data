using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogIntegrityTests
	{
		#region integrity tests
		[Fact]
		public async Task WorkedExampleBookmarksAndSegmentDigestsMatchTheAppendix()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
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
		}

		[Fact]
		public async Task IncrementalIntegrityHashingStreamsBoundedChunks()
		{
			TrackingReadHook hook = new TrackingReadHook();
			using(DiskLogTestHarness harness = new DiskLogTestHarness(hook))
			{
				ILog log = await harness.CreateLogAsync(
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

				string digestPath = DiskLogLayout.GetDigestPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
					0
				);
				if(DiskLogLayout.FileExists(digestPath))
					File.Delete(digestPath);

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
		}

		[Fact]
		public async Task ReplicaToReplicaCopyMatchesBookmarksAndGoldenVectors()
		{
			using(DiskLogTestHarness sourceHarness = new DiskLogTestHarness())
			using(DiskLogTestHarness destinationHarness = new DiskLogTestHarness())
			{
				ILog source = await sourceHarness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken(),
					LogIntegrityProfile.WholePrefixVersion
				);

				await using(ILogWriter writer = await source.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("101"));
					await writer.AppendAsync(new Code("1100101"));
					await writer.AppendAsync(new Code("00"));
				}

				ILog destination = await destinationHarness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken(),
					LogIntegrityProfile.WholePrefixVersion
				);

				ILogReplica sourceReplica = ((LogHandle)source).Replica;
				await using(ILogWriter destinationWriter = await destination.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Code first = await sourceReplica.ReadExactlyAsync(0, 5);
					Assert.Equal(5, await destinationWriter.AppendAsync(0, first));
					Code second = await sourceReplica.ReadExactlyAsync(5, 5);
					Assert.Equal(10, await destinationWriter.AppendAsync(5, second));
					Code third = await sourceReplica.ReadExactlyAsync(10, 2);
					Assert.Equal(12, await destinationWriter.AppendAsync(10, third));
				}

				LogBookmark sourceBookmark = await source.Integrity.GetBookmarkAsync(12);
				LogBookmark destinationBookmark = await destination.Integrity.GetBookmarkAsync(12);
				Assert.Equal(sourceBookmark.Checksum, destinationBookmark.Checksum);
				Assert.Equal(
					"46b866f65807282e129d3649fbd500a51827dc63618dea927b3d02e8bff7888b",
					LogTestHelpers.ToHex(destinationBookmark.Checksum.Digest)
				);
				await destination.Integrity.VerifyAsync(sourceBookmark);

				SegmentDigests sourceSegment = await source.Integrity.GetSegmentDigestsAsync(0);
				SegmentDigests destinationSegment = await destination.Integrity.GetSegmentDigestsAsync(0);
				Assert.Equal(sourceSegment.Head, destinationSegment.Head);
			}
		}

		[Fact]
		public async Task MissingDigestRecordsAreDistinctFromDamagedDigestRecords()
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

				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Null(await replica.FindDigestsAsync(0));

				SegmentDigests computed = await log.Integrity.GetSegmentDigestsAsync(0);
				await replica.StoreDigestsAsync(computed);
				await replica.StoreDigestsAsync(computed);

				SegmentDigests? stored = await replica.FindDigestsAsync(0);
				Assert.NotNull(stored);
				Assert.True(computed.Equals(stored));

				SegmentDigests conflict = new SegmentDigests(
					0,
					computed.Parent,
					computed.Parent,
					computed.Head
				);
				await Assert.ThrowsAsync<LogReplicaDivergedException>(
					async () =>
					{
						await replica.StoreDigestsAsync(conflict);
					}
				);

				string digestPath = DiskLogLayout.GetDigestPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
					0
				);
				File.WriteAllBytes(digestPath, new byte[] { 1, 2, 3, 4 });

				await Assert.ThrowsAsync<LogCorruptStorageException>(
					async () =>
					{
						await replica.FindDigestsAsync(0);
					}
				);
			}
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
