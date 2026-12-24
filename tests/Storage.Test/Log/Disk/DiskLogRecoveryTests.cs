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
					token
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
				byte[] committed = File.ReadAllBytes(segmentPath);
				byte[] torn = new byte[committed.Length + 2];
				committed.CopyTo(torn, 0);
				torn[committed.Length] = 0xFF;
				torn[committed.Length + 1] = 0xAA;
				File.WriteAllBytes(segmentPath, torn);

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
		#endregion
	}
}
