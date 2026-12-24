using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryWriterSafetyTests
	{
		#region writer and offset safety tests
		[Fact]
		public async Task MismatchedWriterIsRejectedBeforeAnyWrite()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog firstLog = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			ILog secondLog = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.SecondaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(firstLog, piedPiper);

			await using(ILogWriter writer = await secondLog.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				Assert.Throws<StoryWriterMismatchException>(
					() =>
					{
						story.GetScribe<bool>(writer, CoreSchema.Boolean);
					}
				);
			}

			Assert.Equal(0, await firstLog.GetCommittedBitLengthAsync());
			Assert.Equal(0, await secondLog.GetCommittedBitLengthAsync());
		}

		[Fact]
		public async Task StaleWriterTokenIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			Code tokenT = new Code("1010");
			Code tokenU = new Code("0101");
			LogDefinition definition = new LogDefinition(
				StoryTestHelpers.PrimaryLogId,
				StoryTestHelpers.SegmentCapacityBits,
				LogIntegrityProfile.CurrentVersion
			);
			ILog log = await provider.CreateLogAsync(definition, tokenT);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(log, piedPiper);

			ILogWriter writer = await log.OpenWriterAsync(tokenT);
			IScribe<bool> scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);
			Assert.Equal(1, await scribe.ScribbleAsync(true));

			LogHandle handle = (LogHandle)log;
			await handle.Replica.ChangeWriterAsync(tokenT, tokenU);

			await Assert.ThrowsAsync<LogStaleSessionException>(
				async () =>
				{
					await scribe.ScribbleAsync(false);
				}
			);
			await writer.DisposeAsync();
			Assert.Equal(1, await log.GetCommittedBitLengthAsync());
		}

		[Fact]
		public async Task StaleExpectedOffsetIsRejectedWithoutAppending()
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
				Assert.Equal(1, await scribe.ScribbleAsync(true));

				await Assert.ThrowsAsync<LogOffsetMismatchException>(
					async () =>
					{
						await scribe.ScribbleAsync(0, false);
					}
				);
				Assert.Equal(1, await log.GetCommittedBitLengthAsync());
				Assert.Equal(2, await scribe.ScribbleAsync(1, false));
			}
		}

		[Fact]
		public async Task UnconditionalAppendReturnsItsOwnEndOffsetWhenAnotherScribbleFollows()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				IScribe<bool> scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);
				hook.ArmPause(LogFaultPoint.BeforeAppend);
				Task<long> first = scribe.ScribbleAsync(true).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);
				Task<long> second = scribe.ScribbleAsync(false).AsTask();

				Assert.Equal(0, await log.GetCommittedBitLengthAsync());
				Assert.False(first.IsCompleted);
				Assert.False(second.IsCompleted);

				hook.Release(LogFaultPoint.BeforeAppend);
				Assert.Equal(1, await first);
				Assert.Equal(2, await second);
			}

			Assert.Equal(2, await log.GetCommittedBitLengthAsync());
		}

		[Fact]
		public async Task StorytellerRejectsNegativeAndPastTailOffsets()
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
			}

			await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
				async () =>
				{
					await story.GetStorytellerAsync<bool>(CoreSchema.Boolean, -1);
				}
			);
			await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
				async () =>
				{
					await story.GetStorytellerAsync<bool>(CoreSchema.Boolean, 2);
				}
			);

			await using(IStoryteller<bool> atTail = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean,
				1
			))
			{
				Assert.Equal(1, atTail.BitOffset);
				Assert.False(await atTail.HasScribbleForMeAsync());
			}
		}
		#endregion
	}
}
