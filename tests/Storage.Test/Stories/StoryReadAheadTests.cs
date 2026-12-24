using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryReadAheadTests
	{
		#region constants
		private const int ReadChunkBits = 4096;
		private const int BacklogBitCount = 20000;
		#endregion

		#region read-ahead tests
		[Fact]
		public async Task ReplayStopsReadingOnceACompleteScribbleIsBuffered()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();

			await using(ILogWriter writer = await innerLog.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				Story writerStory = new Story(innerLog, piedPiper);
				IScribe<bool> scribe = writerStory.GetScribe<bool>(
					writer,
					CoreSchema.Boolean
				);
				for(int i = 0; i < BacklogBitCount; ++i)
					await scribe.ScribbleAsync((i % 2) == 0);
			}

			StoryCountingLog countingLog = new StoryCountingLog(innerLog);
			Story story = new Story(countingLog, piedPiper);

			await using(IStoryteller<bool> teller = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean
			))
			{
				Assert.True(await teller.HasScribbleForMeAsync());
				Assert.Equal(1, countingLog.ReadAvailableCount);
				Assert.Equal(ReadChunkBits, countingLog.BitsRead);
				Assert.Equal(0, teller.BitOffset);

				Assert.True(await teller.TellAsync());
				Assert.Equal(1, teller.BitOffset);
				Assert.Equal(1, countingLog.ReadAvailableCount);
				Assert.Equal(ReadChunkBits, countingLog.BitsRead);

				for(int i = 1; i < ReadChunkBits; ++i)
				{
					bool observation = await teller.TellAsync();
					Assert.Equal((i % 2) == 0, observation);
				}

				Assert.Equal(ReadChunkBits, teller.BitOffset);
				Assert.Equal(1, countingLog.ReadAvailableCount);
				Assert.Equal(ReadChunkBits, countingLog.BitsRead);

				Assert.True(await teller.HasScribbleForMeAsync());
				Assert.Equal(2, countingLog.ReadAvailableCount);
				Assert.Equal(ReadChunkBits * 2, countingLog.BitsRead);
			}
		}

		[Fact]
		public async Task LargeCommittedBacklogReplaysWithoutDrainingEveryBitUpFront()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();

			await using(ILogWriter writer = await innerLog.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				Story writerStory = new Story(innerLog, piedPiper);
				IScribe<bool> scribe = writerStory.GetScribe<bool>(
					writer,
					CoreSchema.Boolean
				);
				for(int i = 0; i < BacklogBitCount; ++i)
					await scribe.ScribbleAsync((i % 2) == 0);
			}

			StoryCountingLog countingLog = new StoryCountingLog(innerLog);
			Story story = new Story(countingLog, piedPiper);

			await using(IStoryteller<bool> teller = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean
			))
			{
				for(int i = 0; i < BacklogBitCount; ++i)
				{
					bool observation = await teller.TellAsync();
					Assert.Equal((i % 2) == 0, observation);
				}

				Assert.Equal(BacklogBitCount, teller.BitOffset);
				Assert.False(await teller.HasScribbleForMeAsync());
			}

			int expectedReads = (BacklogBitCount + ReadChunkBits - 1) / ReadChunkBits;
			Assert.Equal(BacklogBitCount, countingLog.BitsRead);
			Assert.True(countingLog.ReadAvailableCount >= expectedReads);
			Assert.True(countingLog.ReadAvailableCount <= expectedReads + 1);
		}

		[Fact]
		public async Task LargeCompositeScribbleAmortizesDecodeRetries()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			TextTrail trail = CreateLargeTextTrail();
			Code packed = StoryTestHelpers.PackModel(
				piedPiper,
				trail,
				CoreSchema.TextTrail
			);
			Assert.True(packed.Length >= 262144);

			await using(ILogWriter writer = await innerLog.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				Story writerStory = new Story(innerLog, piedPiper);
				IScribe<TextTrail> scribe = writerStory.GetScribe<TextTrail>(
					writer,
					CoreSchema.TextTrail
				);
				Assert.Equal(packed.Length, await scribe.ScribbleAsync(trail));
			}

			CountingPackRat<TextTrail> countingPackRat = new CountingPackRat<TextTrail>(
				piedPiper,
				piedPiper.GetPackRat<TextTrail>(CoreSchema.TextTrail)
			);
			IPiedPiper countingPiedPiper = StoryTestHelpers.CreatePiedPiper();
			countingPiedPiper.RegisterPackRat(
				countingPackRat,
				StoryTestSchemas.CountingTextTrail
			);

			StoryCountingLog countingLog = new StoryCountingLog(innerLog);
			Story story = new Story(countingLog, countingPiedPiper);

			await using(IStoryteller<TextTrail> teller = await story.GetStorytellerAsync<TextTrail>(
				StoryTestSchemas.CountingTextTrail
			))
			{
				Assert.True(await teller.HasScribbleForMeAsync());
				TextTrail told = await teller.TellAsync();
				Assert.True(trail.Equals(told));
				Assert.Equal(packed.Length, teller.BitOffset);
			}

			Assert.True(countingPackRat.DecodeCount <= 10);
			Assert.True(countingPackRat.DecodeCount >= 1);
			Assert.Equal(packed.Length, countingLog.BitsRead);
		}
		#endregion

		#region private functions
		private static TextTrail CreateLargeTextTrail()
		{
			string[] segments = new string[6000];
			for(int i = 0; i < segments.Length; ++i)
				segments[i] = "trail-segment-" + i.ToString("D4");

			return new TextTrail(segments);
		}
		#endregion
	}
}
