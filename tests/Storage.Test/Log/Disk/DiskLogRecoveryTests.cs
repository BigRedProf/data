using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogRecoveryTests
	{
		#region recovery tests
		[Fact]
		public async Task ReopenRecoversTheCommittedPrefixAndWriterToken()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				Code token = new Code("1010");
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					token,
					LogIntegrityProfile.WholePrefixVersion
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(token))
				{
					await writer.AppendAsync(new Code("101"));
					await writer.AppendAsync(new Code("1100101"));
					await writer.AppendAsync(new Code("00"));
				}

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(12, await reopened.GetCommittedBitLengthAsync());

				ILogReplica replica = ((LogHandle)reopened).Replica;
				Assert.Equal(new Code("101110010100"), await replica.ReadExactlyAsync(0, 12));
				WriterState state = await replica.GetWriterStateAsync();
				Assert.Equal(token, state.WriterToken);

				LogBookmark bookmark = await reopened.Integrity.GetBookmarkAsync(12);
				Assert.Equal(
					"46b866f65807282e129d3649fbd500a51827dc63618dea927b3d02e8bff7888b",
					LogTestHelpers.ToHex(bookmark.Checksum.Digest)
				);
			}
		}

		[Fact]
		public async Task ReopenIgnoresTornStagingAndUncommittedTailBytes()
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

				string logDirectory = harness.GetLogDirectory(LogTestHelpers.PrimaryLogId);
				string stagingDirectory = DiskLogLayout.GetStagingDirectory(logDirectory);
				File.WriteAllBytes(
					Path.Combine(stagingDirectory, "segment-0000000000000000-torn"),
					new byte[] { 0xFF, 0xFF }
				);
				File.WriteAllBytes(
					Path.Combine(stagingDirectory, "manifest-torn"),
					new byte[] { 0x00, 0x01 }
				);

				string segmentPath = DiskLogLayout.GetSegmentPath(logDirectory, 0);
				Assert.False(File.Exists(segmentPath));
				File.WriteAllBytes(segmentPath, new byte[] { 0xFF, 0xAA });

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(3, await reopened.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)reopened).Replica;
				Assert.Equal(new Code("101"), await replica.ReadExactlyAsync(0, 3));

				await using(ILogWriter successor = await reopened.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(5, await successor.AppendAsync(3, new Code("00")));
				}

				Assert.Equal(new Code("10100"), await replica.ReadExactlyAsync(0, 5));
			}
		}

		[Fact]
		public async Task InterruptedRolloverLeavesCommittedBitsIntact()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					7,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("1011001"));
				}

				string logDirectory = harness.GetLogDirectory(LogTestHelpers.PrimaryLogId);
				string stagingDirectory = DiskLogLayout.GetStagingDirectory(logDirectory);
				File.WriteAllBytes(
					Path.Combine(stagingDirectory, "segment-0000000000000001-partial"),
					new byte[] { 0x07 }
				);
				File.WriteAllBytes(
					DiskLogLayout.GetSegmentPath(logDirectory, 1),
					new byte[] { 0x07 }
				);

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(7, await reopened.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)reopened).Replica;
				Assert.Equal(new Code("1011001"), await replica.ReadExactlyAsync(0, 7));

				await Assert.ThrowsAsync<LogReplicaBehindException>(
					async () =>
					{
						await replica.ReadExactlyAsync(7, 1);
					}
				);

				await using(ILogWriter successor = await reopened.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(10, await successor.AppendAsync(7, new Code("011")));
				}

				Assert.Equal(new Code("1011001011"), await replica.ReadExactlyAsync(0, 10));
			}
		}

		[Fact]
		public async Task SingleBitFlipAnywhereInTheOpenSegmentsCommittedRangeIsDetectedOnReopen()
		{
			// Two blocks per segment so a full finished block lands in a segment that
			// is still open (committed length 1 block < capacity 2 blocks). A tiny,
			// test-convention capacity (as other recovery tests use) can never exercise
			// this: a block only finishes when it is full or its segment is, so below
			// DiskLogLayout.BlockBits every mid-segment byte stays manifest-only tail.
			const long segmentCapacityBits = 2 * DiskLogLayout.BlockBits;
			byte[] contentPattern = new byte[] { 0xA5, 0x3C, 0xF0, 0x0F, 0x99, 0x66, 0x12, 0xED };
			byte[] contentBytes = new byte[DiskLogLayout.BlockBits / 8];
			for(int i = 0; i < contentBytes.Length; ++i)
				contentBytes[i] = contentPattern[i % contentPattern.Length];
			Code content = new Code(contentBytes, (int)DiskLogLayout.BlockBits);

			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					segmentCapacityBits,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(content);
				}

				string segmentPath = DiskLogLayout.GetSegmentPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
					0
				);
				byte[] committedBytes = File.ReadAllBytes(segmentPath);
				Assert.Equal(contentBytes.Length, committedBytes.Length);

				int[] flippedByteOffsets = new int[]
				{
					0, 1, 7, 511, 512, 2047, 2048, 3583, 4094, 4095
				};
				foreach(int byteOffset in flippedByteOffsets)
				{
					byte[] flipped = (byte[])committedBytes.Clone();
					flipped[byteOffset] ^= 0x01;
					File.WriteAllBytes(segmentPath, flipped);

					harness.Reopen();
					await Assert.ThrowsAsync<LogCorruptStorageException>(
						async () =>
						{
							await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
						}
					);
				}

				File.WriteAllBytes(segmentPath, committedBytes);
				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(DiskLogLayout.BlockBits, await reopened.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task SingleBitFlipAnywhereInASealedSegmentIsDetectedOnReopen()
		{
			// The #168 repro: a segment capacity that seals after exactly two 4 KiB
			// appends (BlockBits is exactly 4 KiB), so by the time the log reopens the
			// corrupted bytes sit in a sealed segment, not the open one already covered
			// by SingleBitFlipAnywhereInTheOpenSegmentsCommittedRangeIsDetectedOnReopen.
			const long segmentCapacityBits = 2 * DiskLogLayout.BlockBits;
			byte[] contentBytes = new byte[DiskLogLayout.BlockBits / 8];
			for(int i = 0; i < contentBytes.Length; ++i)
				contentBytes[i] = (byte)(0xA5 ^ i);
			Code content = new Code(contentBytes, (int)DiskLogLayout.BlockBits);

			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					segmentCapacityBits,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					// First block leaves segment 0 open; the second seals it exactly.
					await writer.AppendAsync(content);
					await writer.AppendAsync(content);
					// Third block lands in segment 1, which stays open on reopen.
					await writer.AppendAsync(content);
				}

				string sealedSegmentPath = DiskLogLayout.GetSegmentPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
					0
				);
				byte[] sealedBytes = File.ReadAllBytes(sealedSegmentPath);
				Assert.Equal(contentBytes.Length * 2, sealedBytes.Length);
				sealedBytes[100] ^= 0x01;
				File.WriteAllBytes(sealedSegmentPath, sealedBytes);

				harness.Reopen();
				LogCorruptStorageException exception = await Assert.ThrowsAsync<LogCorruptStorageException>(
					async () =>
					{
						await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
					}
				);

				Assert.Contains(LogTestHelpers.PrimaryLogId.ToString("N"), exception.Message);
				Assert.Contains(sealedSegmentPath, exception.Message);
			}
		}

		[Fact]
		public async Task BitFlipInAnOlderSealedSegmentPassesReopenUnnoticedButIsCaughtOnFirstRead()
		{
			// Only the most recently sealed segment is re-verified eagerly on reopen
			// (see SingleBitFlipAnywhereInASealedSegmentIsDetectedOnReopen). An older
			// sealed segment is instead verified lazily, once, the first time a read
			// touches it. Six one-block appends into a two-block segment seal segments
			// 0, 1 and 2 in turn, with none left open, so segment 0 is an "older" sealed
			// segment once segment 2 seals.
			const long segmentCapacityBits = 2 * DiskLogLayout.BlockBits;
			byte[] contentBytes = new byte[DiskLogLayout.BlockBits / 8];
			for(int i = 0; i < contentBytes.Length; ++i)
				contentBytes[i] = (byte)(0xA5 ^ i);
			Code content = new Code(contentBytes, (int)DiskLogLayout.BlockBits);

			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					segmentCapacityBits,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					for(int i = 0; i < 6; ++i)
						await writer.AppendAsync(content);
				}

				string logDirectory = harness.GetLogDirectory(LogTestHelpers.PrimaryLogId);
				string olderSealedSegmentPath = DiskLogLayout.GetSegmentPath(logDirectory, 0);
				byte[] olderSealedBytes = File.ReadAllBytes(olderSealedSegmentPath);
				olderSealedBytes[100] ^= 0x01;
				File.WriteAllBytes(olderSealedSegmentPath, olderSealedBytes);

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(6 * DiskLogLayout.BlockBits, await reopened.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)reopened).Replica;

				LogCorruptStorageException exception = await Assert.ThrowsAsync<LogCorruptStorageException>(
					async () =>
					{
						await replica.ReadExactlyAsync(0, (int)DiskLogLayout.BlockBits);
					}
				);

				Assert.Contains(LogTestHelpers.PrimaryLogId.ToString("N"), exception.Message);
				Assert.Contains(olderSealedSegmentPath, exception.Message);
			}
		}

		[Fact]
		public async Task AnOlderSealedSegmentIsNotReVerifiedOnASecondRead()
		{
			// Same setup as BitFlipInAnOlderSealedSegmentPassesReopenUnnoticedButIsCaughtOnFirstRead,
			// but clean: the first read of segment 0 verifies it and caches the result for
			// this incarnation. Corrupting segment 0 only after that first read, and then
			// reading it again, proves the second read does not re-hash it: each sealed
			// segment pays the verification cost at most once per incarnation.
			const long segmentCapacityBits = 2 * DiskLogLayout.BlockBits;
			byte[] contentBytes = new byte[DiskLogLayout.BlockBits / 8];
			for(int i = 0; i < contentBytes.Length; ++i)
				contentBytes[i] = (byte)(0xA5 ^ i);
			Code content = new Code(contentBytes, (int)DiskLogLayout.BlockBits);

			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					segmentCapacityBits,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					for(int i = 0; i < 6; ++i)
						await writer.AppendAsync(content);
				}

				string logDirectory = harness.GetLogDirectory(LogTestHelpers.PrimaryLogId);
				string segmentPath = DiskLogLayout.GetSegmentPath(logDirectory, 0);

				harness.Reopen();
				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				ILogReplica replica = ((LogHandle)reopened).Replica;

				Code firstRead = await replica.ReadExactlyAsync(0, (int)DiskLogLayout.BlockBits);
				Assert.Equal(content, firstRead);

				byte[] segmentBytes = File.ReadAllBytes(segmentPath);
				segmentBytes[100] ^= 0x01;
				File.WriteAllBytes(segmentPath, segmentBytes);

				Code secondRead = await replica.ReadExactlyAsync(0, (int)DiskLogLayout.BlockBits);
				Assert.NotEqual(content, secondRead);
			}
		}

		[Fact]
		public async Task AppendDetectsACorruptedOpenSegmentPrefixBeforePublishingANewChecksum()
		{
			// Two blocks per segment so a full finished block lands in a segment that
			// is still open (committed length 1 block < capacity 2 blocks), matching
			// the setup in SingleBitFlipAnywhereInTheOpenSegmentsCommittedRangeIsDetectedOnReopen.
			const long segmentCapacityBits = 2 * DiskLogLayout.BlockBits;
			byte[] contentBytes = new byte[DiskLogLayout.BlockBits / 8];
			for(int i = 0; i < contentBytes.Length; ++i)
				contentBytes[i] = (byte)(0xA5 ^ i);
			Code content = new Code(contentBytes, (int)DiskLogLayout.BlockBits);

			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					segmentCapacityBits,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(content);

					// Flip a byte in the already-committed finished block while the writer
					// session stays open, without reopening the store. The next append must
					// catch this itself: it is the only remaining chance before the damaged
					// prefix is folded into a newly published, matching checksum.
					string segmentPath = DiskLogLayout.GetSegmentPath(
						harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
						0
					);
					byte[] committedBytes = File.ReadAllBytes(segmentPath);
					committedBytes[0] ^= 0x01;
					File.WriteAllBytes(segmentPath, committedBytes);

					await Assert.ThrowsAsync<LogCorruptStorageException>(
						async () =>
						{
							await writer.AppendAsync(new Code("0"));
						}
					);
				}
			}
		}

		[Fact]
		public async Task TruncatedCommittedSegmentIsReportedWithoutInventingZeros()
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

				string segmentPath = DiskLogLayout.GetSegmentPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
					0
				);
				File.WriteAllBytes(segmentPath, new byte[0]);

				harness.Reopen();
				await Assert.ThrowsAsync<LogCorruptStorageException>(
					async () =>
					{
						await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
					}
				);
			}
		}

		[Fact]
		public async Task CorruptStorageExceptionNamesTheLogIdAndFilePath()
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

				string logDirectory = harness.GetLogDirectory(LogTestHelpers.PrimaryLogId);
				string manifestPath = DiskLogLayout.GetManifestPath(logDirectory);
				byte[] manifestBytes = File.ReadAllBytes(manifestPath);
				manifestBytes[0] ^= 0xFF;
				File.WriteAllBytes(manifestPath, manifestBytes);

				harness.Reopen();
				LogCorruptStorageException exception = await Assert.ThrowsAsync<LogCorruptStorageException>(
					async () =>
					{
						await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
					}
				);

				Assert.Contains(LogTestHelpers.PrimaryLogId.ToString("N"), exception.Message);
				Assert.Contains(manifestPath, exception.Message);
			}
		}
		#endregion
	}
}
