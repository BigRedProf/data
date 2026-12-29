using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryCursorIsolationTests
	{
		#region cursor isolation tests
		[Fact]
		public async Task DisposingOneStorytellerLeavesAnotherUsable()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				IScribe<bool> scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);
				await scribe.ScribbleAsync(true);
				await scribe.ScribbleAsync(false);
			}

			IStoryteller<bool> first = await story.GetStorytellerAsync<bool>(CoreSchema.Boolean);
			IStoryteller<bool> second = await story.GetStorytellerAsync<bool>(CoreSchema.Boolean);

			Assert.True(await first.TellAsync());
			await first.DisposeAsync();

			Assert.True(await second.TellAsync());
			Assert.False(await second.TellAsync());
			Assert.Equal(2, second.BitOffset);
			await second.DisposeAsync();
		}

		[Fact]
		public async Task AvailabilityChecksDoNotAdvanceOffsetOrBookmark()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				IScribe<bool> scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);
				await scribe.ScribbleAsync(false);
				await scribe.ScribbleAsync(true);
			}

			await using(IStoryteller<bool> teller = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean
			))
			{
				LogBookmark initial = await teller.GetBookmarkAsync();
				Assert.Equal(0, teller.BitOffset);
				Assert.Equal(0, initial.BitOffset);

				Assert.True(await teller.HasScribbleForMeAsync());
				Assert.True(await teller.HasScribbleForMeAsync());
				Assert.Equal(0, teller.BitOffset);
				LogBookmark afterCheck = await teller.GetBookmarkAsync();
				Assert.Equal(initial.BitOffset, afterCheck.BitOffset);
				Assert.Equal(initial.Checksum, afterCheck.Checksum);

				Assert.False(await teller.TellAsync());
				Assert.Equal(1, teller.BitOffset);

				Assert.True(await teller.HasScribbleForMeAsync());
				Assert.Equal(1, teller.BitOffset);
				LogBookmark afterSecondCheck = await teller.GetBookmarkAsync();
				Assert.Equal(1, afterSecondCheck.BitOffset);

				Assert.True(await teller.TellAsync());
				Assert.Equal(2, teller.BitOffset);
			}
		}
		#endregion
	}
}
