using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogAppendReadTests
	{
		#region append and read tests
		[Fact]
		public async Task WorkedExampleCommitsArbitraryBitPrefixes()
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
					Assert.Equal(10, await writer.AppendAsync(new Code("1100101")));
					Assert.Equal(12, await writer.AppendAsync(new Code("00")));
				}

				Assert.Equal(12, await log.GetCommittedBitLengthAsync());

				await using(ILogReader reader = await log.OpenReaderAsync(0))
				{
					Code first = await reader.ReadAvailableAsync(5);
					Code second = await reader.ReadAvailableAsync(5);
					Code third = await reader.ReadAvailableAsync(2);
					Code tail = await reader.ReadAvailableAsync(4);

					Assert.Equal(new Code("10111"), first);
					Assert.Equal(new Code("00101"), second);
					Assert.Equal(new Code("00"), third);
					Assert.Equal(0, tail.Length);
					Assert.Equal(12, reader.BitOffset);
				}
			}
		}

		[Fact]
		public async Task NonByteAlignedReadsAtArbitraryOffsetsReturnExactBits()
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
					await writer.AppendAsync(new Code("011"));
				}

				ILogReplica replica = ((LogHandle)log).Replica;
				Code middle = await replica.ReadExactlyAsync(3, 5);
				Assert.Equal(new Code("10010"), middle);
			}
		}

		[Fact]
		public async Task EmptyAppendIsRejectedWithoutMutation()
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
					await Assert.ThrowsAsync<ArgumentException>(
						async () =>
						{
							await writer.AppendAsync(new Code(0));
						}
					);
				}

				Assert.Equal(3, await log.GetCommittedBitLengthAsync());
				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Equal(new Code("101"), await replica.ReadExactlyAsync(0, 3));
			}
		}

		[Fact]
		public async Task ExactReadPastTheTailFailsWithoutPadding()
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

				ILogReplica replica = ((LogHandle)log).Replica;
				await Assert.ThrowsAsync<LogReplicaBehindException>(
					async () =>
					{
						await replica.ReadExactlyAsync(0, 4);
					}
				);
			}
		}

		[Theory]
		[InlineData(1)]
		[InlineData(7)]
		[InlineData(8)]
		[InlineData(9)]
		[InlineData(31)]
		public async Task AppendSpanningSegmentsSealsOnlyCompleteSegments(long capacity)
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					capacity,
					LogTestHelpers.EmptyToken()
				);

				int payloadLength = (int)(capacity + 3);
				Code payload = new Code(payloadLength);
				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(payloadLength, await writer.AppendAsync(payload));
				}

				Assert.Equal(payloadLength, await log.GetCommittedBitLengthAsync());
				SegmentDigests sealedSegment = await log.Integrity.GetSegmentDigestsAsync(0);
				Assert.Equal(0, sealedSegment.SegmentNumber);

				long unsealedSegmentNumber = payloadLength / capacity;
				await Assert.ThrowsAsync<LogInvalidRangeException>(
					async () =>
					{
						await log.Integrity.GetSegmentDigestsAsync(unsealedSegmentNumber);
					}
				);
			}
		}

		[Fact]
		public async Task PartialLastByteDoesNotLeakPaddingIntoComparisons()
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

				ILogReplica replica = ((LogHandle)log).Replica;
				Code bits = await replica.ReadExactlyAsync(0, 3);
				Assert.Equal(3, bits.Length);
				Assert.Equal((byte)0b00000101, bits.ToByteArray()[0]);
			}
		}

		[Fact]
		public async Task NonByteAlignedAppendsCrossSegmentBoundaries()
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
					Assert.Equal(3, await writer.AppendAsync(new Code("101")));
					Assert.Equal(10, await writer.AppendAsync(new Code("1001011")));
				}

				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Equal(new Code("1011001"), await replica.ReadExactlyAsync(0, 7));
				Assert.Equal(new Code("011"), await replica.ReadExactlyAsync(7, 3));
				Assert.Equal(new Code("1011001011"), await replica.ReadExactlyAsync(0, 10));
			}
		}
		#endregion
	}
}
