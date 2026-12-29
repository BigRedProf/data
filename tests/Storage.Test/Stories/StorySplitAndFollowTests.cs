using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StorySplitAndFollowTests
	{
		#region split and follow tests
		[Fact]
		public async Task VariableWidthSequenceSplitAtEveryBitNeverEmitsPartialScribbles()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Code[] payloads = CreateGoldenPayloads();
			Code[] packed = PackPayloads(piedPiper, payloads);
			Code concatenated = StoryTestHelpers.Concatenate(packed);
			Assert.Equal(99, concatenated.Length);

			int[] ends = new int[] { 64, 71, 75, 99 };

			for(int split = 0; split <= concatenated.Length; ++split)
			{
				MemoryLogProvider provider = new MemoryLogProvider();
				ILog log = await StoryTestHelpers.CreateLogAsync(
					provider,
					StoryTestHelpers.PrimaryLogId
				);
				Story story = new Story(log, piedPiper);

				await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
				{
					if(split > 0)
						await writer.AppendAsync(StoryTestHelpers.Prefix(concatenated, split));

					await using(IStoryteller<Code> teller = await story.GetStorytellerAsync<Code>(
						CoreSchema.Code
					))
					{
						int delivered = 0;
						while(delivered < payloads.Length && ends[delivered] <= split)
						{
							Assert.True(await teller.HasScribbleForMeAsync());
							Assert.True(await teller.HasScribbleForMeAsync());
							LogBookmark before = await teller.GetBookmarkAsync();
							Assert.Equal(teller.BitOffset, before.BitOffset);
							Code told = await teller.TellAsync();
							Assert.Equal(payloads[delivered], told);
							Assert.Equal(ends[delivered], teller.BitOffset);
							delivered++;
						}

						Assert.False(await teller.HasScribbleForMeAsync());
						Assert.False(await teller.HasScribbleForMeAsync());
						LogBookmark caughtUp = await teller.GetBookmarkAsync();
						Assert.Equal(teller.BitOffset, caughtUp.BitOffset);

						if(split < concatenated.Length)
						{
							await writer.AppendAsync(
								concatenated[split, concatenated.Length - split]
							);
						}

						while(delivered < payloads.Length)
						{
							Assert.True(await teller.HasScribbleForMeAsync());
							Code told = await teller.TellAsync();
							Assert.Equal(payloads[delivered], told);
							Assert.Equal(ends[delivered], teller.BitOffset);
							delivered++;
						}

						Assert.False(await teller.HasScribbleForMeAsync());
						Assert.Equal(99, teller.BitOffset);
					}
				}
			}
		}

		[Fact]
		public async Task CancelledTellLeavesTheDeliveredPositionUnchanged()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Code payload = new Code("101");
			Code packed = StoryTestHelpers.PackModel(piedPiper, payload, CoreSchema.Code);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(StoryTestHelpers.Prefix(packed, 3));

				await using(IStoryteller<Code> teller = await story.GetStorytellerAsync<Code>(
					CoreSchema.Code
				))
				{
					Assert.False(await teller.HasScribbleForMeAsync());
					Assert.Equal(0, teller.BitOffset);

					CancellationTokenSource cancellation = new CancellationTokenSource();
					Task<Code> tellTask = teller.TellAsync(cancellation.Token).AsTask();
					cancellation.Cancel();

					await Assert.ThrowsAnyAsync<OperationCanceledException>(
						async () =>
						{
							await tellTask;
						}
					);
					Assert.Equal(0, teller.BitOffset);

					await writer.AppendAsync(packed[3, packed.Length - 3]);
					Assert.True(await teller.HasScribbleForMeAsync());
					Assert.Equal(payload, await teller.TellAsync());
					Assert.Equal(packed.Length, teller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task RestartAtPublicBookmarkFinishesWithoutGapsOrDuplicates()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Code[] payloads = CreateGoldenPayloads();
			Code[] packed = PackPayloads(piedPiper, payloads);
			Code concatenated = StoryTestHelpers.Concatenate(packed);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(StoryTestHelpers.Prefix(concatenated, 71));
			}

			LogBookmark bookmark;
			await using(IStoryteller<Code> first = await story.GetStorytellerAsync<Code>(
				CoreSchema.Code
			))
			{
				Assert.Equal(payloads[0], await first.TellAsync());
				Assert.Equal(payloads[1], await first.TellAsync());
				Assert.Equal(71, first.BitOffset);
				Assert.False(await first.HasScribbleForMeAsync());
				bookmark = await first.GetBookmarkAsync();
				Assert.Equal(71, bookmark.BitOffset);
			}

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(concatenated[71, concatenated.Length - 71]);
			}

			await using(IStoryteller<Code> restarted = await story.GetStorytellerAsync<Code>(
				CoreSchema.Code,
				bookmark.BitOffset
			))
			{
				Assert.Equal(payloads[2], await restarted.TellAsync());
				Assert.Equal(payloads[3], await restarted.TellAsync());
				Assert.Equal(99, restarted.BitOffset);
				Assert.False(await restarted.HasScribbleForMeAsync());
			}
		}

		[Fact]
		public async Task TellObservesBitsAppendedBetweenAvailabilityCheckAndWait()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(log, piedPiper);

			await using(IStoryteller<bool> teller = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean
			))
			{
				Assert.False(await teller.HasScribbleForMeAsync());

				hook.ArmPause(LogFaultPoint.BeforeRead);
				Task<bool> tellTask = teller.TellAsync().AsTask();

				await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
				{
					IScribe<bool> scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);
					Assert.Equal(1, await scribe.ScribbleAsync(true));
				}

				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeRead);
				Assert.False(tellTask.IsCompleted);
				Assert.Equal(0, teller.BitOffset);

				hook.Release(LogFaultPoint.BeforeRead);
				Assert.True(await tellTask);
				Assert.Equal(1, teller.BitOffset);
			}
		}
		#endregion

		#region private functions
		private static Code[] CreateGoldenPayloads()
		{
			return new Code[]
			{
				new Code("010000101001001011100010010010101010001000100010"),
				new Code("101"),
				new Code(0),
				new Code("1010101111111000")
			};
		}

		private static Code[] PackPayloads(
			IPiedPiper piedPiper,
			Code[] payloads
		)
		{
			Code[] packed = new Code[payloads.Length];
			for(int i = 0; i < payloads.Length; ++i)
			{
				packed[i] = StoryTestHelpers.PackModel(
					piedPiper,
					payloads[i],
					CoreSchema.Code
				);
			}

			return packed;
		}
		#endregion
	}
}
