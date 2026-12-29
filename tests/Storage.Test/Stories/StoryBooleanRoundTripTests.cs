using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryBooleanRoundTripTests
	{
		#region boolean round trip tests
		[Fact]
		public async Task OneThousandBooleansOccupyExactlyOneThousandBits()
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
				for(int i = 0; i < 1000; ++i)
				{
					bool observation = (i % 2) == 0;
					long endOffset = await scribe.ScribbleAsync(observation);
					Assert.Equal(i + 1, endOffset);
				}
			}

			Assert.Equal(1000, await log.GetCommittedBitLengthAsync());

			await using(IStoryteller<bool> teller = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean
			))
			{
				for(int i = 0; i < 1000; ++i)
				{
					Assert.True(await teller.HasScribbleForMeAsync());
					bool observation = await teller.TellAsync();
					Assert.Equal((i % 2) == 0, observation);
					Assert.Equal(i + 1, teller.BitOffset);
				}

				Assert.False(await teller.HasScribbleForMeAsync());
				Assert.Equal(1000, teller.BitOffset);
			}
		}
		#endregion
	}
}
