using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryLegacyGoldenTests
	{
		#region constants
		private static readonly Code ByteAlignedPayload = new Code(
			"010000101001001011100010010010101010001000100010"
		);
		private static readonly Code MidBytePayload = new Code("101");
		private static readonly Code ZeroBitPayload = new Code(0);
		private static readonly Code BackToBackPayload = new Code("1010101111111000");
		#endregion

		#region golden comparison tests
		[Fact]
		public async Task GoldenCodesMatchLegacyBitLengthsAndReplayFromEveryCheckpoint()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Code byteAligned = StoryTestHelpers.PackModel(
				piedPiper,
				ByteAlignedPayload,
				CoreSchema.Code
			);
			Code midByte = StoryTestHelpers.PackModel(
				piedPiper,
				MidBytePayload,
				CoreSchema.Code
			);
			Code zeroBit = StoryTestHelpers.PackModel(
				piedPiper,
				ZeroBitPayload,
				CoreSchema.Code
			);
			Code backToBack = StoryTestHelpers.PackModel(
				piedPiper,
				BackToBackPayload,
				CoreSchema.Code
			);

			Assert.Equal(48, ByteAlignedPayload.Length);
			Assert.Equal(64, byteAligned.Length);
			Assert.Equal(3, MidBytePayload.Length);
			Assert.Equal(7, midByte.Length);
			Assert.Equal(0, ZeroBitPayload.Length);
			Assert.Equal(4, zeroBit.Length);
			Assert.Equal(16, BackToBackPayload.Length);
			Assert.Equal(24, backToBack.Length);

			Code concatenated = StoryTestHelpers.Concatenate(
				byteAligned,
				midByte,
				zeroBit,
				backToBack
			);
			Assert.Equal(99, concatenated.Length);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				IScribe<Code> scribe = story.GetScribe<Code>(writer, CoreSchema.Code);
				Assert.Equal(64, await scribe.ScribbleAsync(ByteAlignedPayload));
				Assert.Equal(71, await scribe.ScribbleAsync(MidBytePayload));
				Assert.Equal(75, await scribe.ScribbleAsync(ZeroBitPayload));
				Assert.Equal(99, await scribe.ScribbleAsync(BackToBackPayload));
			}

			Assert.Equal(
				concatenated,
				await StoryTestHelpers.ReadLogBitsAsync(log, 0, 99)
			);

			long[] checkpoints = new long[] { 0, 64, 71, 75, 99 };
			Code[] payloads = new Code[]
			{
				ByteAlignedPayload,
				MidBytePayload,
				ZeroBitPayload,
				BackToBackPayload
			};

			for(int startIndex = 0; startIndex < checkpoints.Length; ++startIndex)
			{
				await using(IStoryteller<Code> teller = await story.GetStorytellerAsync<Code>(
					CoreSchema.Code,
					checkpoints[startIndex]
				))
				{
					Assert.Equal(checkpoints[startIndex], teller.BitOffset);
					for(int payloadIndex = startIndex; payloadIndex < payloads.Length; ++payloadIndex)
					{
						Assert.True(await teller.HasScribbleForMeAsync());
						Code told = await teller.TellAsync();
						Assert.Equal(payloads[payloadIndex], told);
						Assert.Equal(checkpoints[payloadIndex + 1], teller.BitOffset);
					}

					Assert.False(await teller.HasScribbleForMeAsync());
					Assert.Equal(99, teller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task DoubleFramingProducesADifferentBitSequenceThanSingleFraming()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Code single = StoryTestHelpers.PackModel(
				piedPiper,
				ByteAlignedPayload,
				CoreSchema.Code
			);
			Code doubled = StoryTestHelpers.PackModel(
				piedPiper,
				single,
				CoreSchema.Code
			);

			Assert.Equal(64, single.Length);
			Assert.True(doubled.Length > single.Length);
			Assert.NotEqual(single, doubled);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				IScribe<Code> scribe = story.GetScribe<Code>(writer, CoreSchema.Code);
				await scribe.ScribbleAsync(ByteAlignedPayload);
			}

			Code stored = await StoryTestHelpers.ReadLogBitsAsync(log, 0, 64);
			Assert.Equal(single, stored);
			Assert.NotEqual(doubled.Length, stored.Length);
		}
		#endregion
	}
}
