using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Stories
{
	public class StoryFailureTests
	{
		#region failure distinction tests
		[Fact]
		public async Task ZeroBitScribbleIsRejectedOnWrite()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			piedPiper.RegisterPackRat(
				new ZeroBitPackRat(piedPiper),
				StoryTestSchemas.ZeroBit
			);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				IScribe<int> scribe = story.GetScribe<int>(writer, StoryTestSchemas.ZeroBit);
				await Assert.ThrowsAsync<StoryZeroBitScribbleException>(
					async () =>
					{
						await scribe.ScribbleAsync(1);
					}
				);
			}

			Assert.Equal(0, await log.GetCommittedBitLengthAsync());
		}

		[Fact]
		public async Task ZeroProgressDecoderIsRejectedOnRead()
		{
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			piedPiper.RegisterPackRat(
				new ZeroProgressPackRat(piedPiper),
				StoryTestSchemas.ZeroProgress
			);

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			Story story = new Story(log, piedPiper);

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(new Code("1"));
			}

			await using(IStoryteller<int> teller = await story.GetStorytellerAsync<int>(
				StoryTestSchemas.ZeroProgress
			))
			{
				CancellationTokenSource cancellation = new CancellationTokenSource();
				cancellation.CancelAfter(TimeSpan.FromSeconds(5));

				await Assert.ThrowsAsync<StoryZeroProgressException>(
					async () =>
					{
						await teller.HasScribbleForMeAsync(cancellation.Token);
					}
				);
				await Assert.ThrowsAsync<StoryZeroProgressException>(
					async () =>
					{
						await teller.TellAsync(cancellation.Token);
					}
				);
				Assert.Equal(0, teller.BitOffset);
			}
		}

		[Fact]
		public async Task MalformedEncodingIsRejectedWithoutWaiting()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await StoryTestHelpers.CreateLogAsync(
				provider,
				StoryTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = StoryTestHelpers.CreatePiedPiper();
			Story story = new Story(log, piedPiper);

			// EfficientWholeNumber31 encodes values below 1052708 with a leading 0 only
			// for the unused 32-bit form, which Unpack rejects as an invalid code.
			Code invalidLengthHeader = new Code("00000000000000000000000000000000");

			await using(ILogWriter writer = await log.OpenWriterAsync(StoryTestHelpers.EmptyToken()))
			{
				await writer.AppendAsync(invalidLengthHeader);
			}

			await using(IStoryteller<Code> teller = await story.GetStorytellerAsync<Code>(
				CoreSchema.Code
			))
			{
				CancellationTokenSource cancellation = new CancellationTokenSource();
				cancellation.CancelAfter(TimeSpan.FromSeconds(5));

				await Assert.ThrowsAsync<InvalidOperationException>(
					async () =>
					{
						await teller.HasScribbleForMeAsync(cancellation.Token);
					}
				);
				await Assert.ThrowsAsync<InvalidOperationException>(
					async () =>
					{
						await teller.TellAsync(cancellation.Token);
					}
				);
				Assert.Equal(0, teller.BitOffset);
			}
		}

		[Fact]
		public async Task LogIoFaultPropagatesWithoutBecomingAnIndefiniteWait()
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
				await scribe.ScribbleAsync(true);
			}

			await using(IStoryteller<bool> teller = await story.GetStorytellerAsync<bool>(
				CoreSchema.Boolean
			))
			{
				hook.ArmFailure(
					LogFaultPoint.BeforeRead,
					new InvalidOperationException("injected read failure")
				);

				CancellationTokenSource cancellation = new CancellationTokenSource();
				cancellation.CancelAfter(TimeSpan.FromSeconds(5));

				InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
					async () =>
					{
						await teller.TellAsync(cancellation.Token);
					}
				);
				Assert.Equal("injected read failure", failure.Message);
				Assert.Equal(0, teller.BitOffset);
			}
		}

		[Fact]
		public async Task MissingAndIncompatibleSchemasFailWhenOpening()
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
				Assert.Throws<ArgumentException>(
					() =>
					{
						story.GetScribe<bool>(
							writer,
							"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
						);
					}
				);
				Assert.Throws<InvalidOperationException>(
					() =>
					{
						story.GetScribe<int>(writer, CoreSchema.Boolean);
					}
				);
			}

			await Assert.ThrowsAsync<ArgumentException>(
				async () =>
				{
					await story.GetStorytellerAsync<bool>(
						"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
					);
				}
			);
			await Assert.ThrowsAsync<InvalidOperationException>(
				async () =>
				{
					await story.GetStorytellerAsync<int>(CoreSchema.Boolean);
				}
			);
		}
		#endregion
	}
}
