using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogTailTests
	{
		#region unit tests
		[Theory]
		[InlineData(7)]
		[InlineData(4096)]
		[InlineData(32768)]
		[InlineData(32771)]
		[InlineData(100001)]
		public async Task ReopenAfterEveryAppendMatchesTheModelDespiteCrashDebris(long segmentCapacityBits)
		{
			Random random = new Random((int)segmentCapacityBits);
			int largest = segmentCapacityBits == 7 ? 40 : 90000;
			LogBitBuffer model = new LogBitBuffer();
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(LogTestHelpers.PrimaryLogId, segmentCapacityBits, new Code(0));
				for(int round = 0; round < 12; ++round)
				{
					await using(ILogWriter writer = await log.OpenWriterAsync(new Code(0)))
					{
						for(int i = 0; i < 3; ++i)
						{
							byte[] bytes = new byte[(largest / 8) + 1];
							random.NextBytes(bytes);
							Code content = new Code(bytes, random.Next(1, largest));
							model.Append(content);
							Assert.Equal(model.Length, await writer.AppendAsync(content));
						}
					}

					LeaveDebris(harness.GetLogDirectory(LogTestHelpers.PrimaryLogId), model.Length, segmentCapacityBits, random);
					harness.Reopen();
					log = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					Assert.Equal(model.Length, await log.GetCommittedBitLengthAsync());
					ILogReplica replica = ((LogHandle)log).Replica;
					Assert.True(model.Read(0, (int)model.Length) == await replica.ReadExactlyAsync(0, (int)model.Length));
					for(int i = 0; i < 10; ++i)
					{
						int start = random.Next((int)model.Length);
						int count = random.Next(1, (int)model.Length - start + 1);
						Assert.True(model.Read(start, count) == await replica.ReadExactlyAsync(start, count));
					}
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
		public async Task VerifyReadsTheDiskAndCatchesDamageThatARememberedBookmarkCannot()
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

				Assert.Equal(bookmark, await log.Integrity.GetBookmarkAsync(80000));
				await Assert.ThrowsAsync<LogIntegrityMismatchException>(
					async () => await log.Integrity.VerifyAsync(bookmark)
				);
			}
		}
		#endregion

		#region private functions
		private static void LeaveDebris(string logDirectory, long length, long segmentCapacityBits, Random random)
		{
			// What a writer killed between its block writes and its manifest commit leaves behind.
			long position = length % segmentCapacityBits;
			long finished = position - (position % DiskLogLayout.BlockBits);
			byte[] debris = new byte[5000];
			random.NextBytes(debris);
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
