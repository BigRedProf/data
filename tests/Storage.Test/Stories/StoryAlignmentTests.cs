using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryAlignmentTests
	{
		#region alignment tests
		[Fact]
		public async Task MultihashScribbleMatchesIndependentPackingAtEveryBitOffsetModuloEight()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			byte[] digest = new byte[]
			{
				0x10, 0x21, 0x32, 0x43, 0x54, 0x65, 0x76, 0x87,
				0x98, 0xa9, 0xba, 0xcb, 0xdc, 0xed, 0xfe, 0x0f,
				0x1e, 0x2d, 0x3c, 0x4b, 0x5a, 0x69, 0x78, 0x87,
				0x96, 0xa5, 0xb4, 0xc3, 0xd2, 0xe1, 0xf0, 0x0a
			};
			Multihash model = Multihash.FromBytes(digest, MultihashAlgorithm.Sha256);
			PackRat<Multihash> packRat = piedPiper.GetPackRat<Multihash>(CoreSchema.MultihashSchema);
			Code independentlyPacked = StoryTestHelpers.PackIndependently(packRat, model);

			for(int prefixBits = 0; prefixBits < 8; ++prefixBits)
			{
				MemoryLogProvider provider = new MemoryLogProvider();
				ILog log = await StoryTestHelpers.CreateLogAsync(
					provider,
					StoryTestHelpers.PrimaryLogId
				);
				Story story = new Story(log, piedPiper);

				await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
				{
					if(prefixBits > 0)
					{
						IScribe<bool> booleanScribe = story.GetScribe<bool>(
							writer,
							CoreSchema.Boolean
						);
						for(int i = 0; i < prefixBits; ++i)
							await booleanScribe.ScribbleAsync(true);
					}

					IScribe<Multihash> scribe = story.GetScribe<Multihash>(
						writer,
						CoreSchema.MultihashSchema
					);
					long endOffset = await scribe.ScribbleAsync(model);
					Assert.Equal(prefixBits + independentlyPacked.Length, endOffset);
				}

				Code stored = await StoryTestHelpers.ReadLogBitsAsync(
					log,
					prefixBits,
					independentlyPacked.Length
				);
				Assert.Equal(independentlyPacked, stored);

				await using(IStoryteller<Multihash> teller = await story.GetStorytellerAsync<Multihash>(
					CoreSchema.MultihashSchema,
					prefixBits
				))
				{
					Assert.True(await teller.HasScribbleForMeAsync());
					Multihash told = await teller.TellAsync();
					Assert.Equal(model, told);
					Assert.Equal(prefixBits + independentlyPacked.Length, teller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task DecodeUsesExactCommittedBitsWithoutPaddingZeros()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			piedPiper.RegisterPackRat(
				new ReadUntilEndPackRat(piedPiper),
				StoryTestSchemas.ReadUntilEnd
			);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(new Code("101"));
			}

			await using(IStoryteller<int> teller = await story.GetStorytellerAsync<int>(
				StoryTestSchemas.ReadUntilEnd
			))
			{
				Assert.True(await teller.HasScribbleForMeAsync());
				Assert.Equal(3, await teller.TellAsync());
				Assert.Equal(3, teller.BitOffset);
			}
		}
		#endregion
	}
}
