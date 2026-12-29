using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleFaultTests
	{
		#region fault tests
		[Fact]
		public async Task HeldFlushWithSecondDraftWaitingShowsNoSpeculativeVisibility()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				long genesisLength = await log.GetCommittedBitLengthAsync();
				hook.ArmPause(LogFaultPoint.BeforeAppend);

				ChronicleDraft first = chronicle.CreateDraft();
				first.GetDraftScribe<bool>(
					ChronicleTestHelpers.GameId,
					CoreSchema.Boolean
				).Scribble(true);
				Task<ChronicleBookmark> firstPublish = first.PublishAsync().AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

				ChronicleDraft second = chronicle.CreateDraft();
				second.GetDraftScribe<bool>(
					ChronicleTestHelpers.CrowdId,
					CoreSchema.Boolean
				).Scribble(false);
				Task<ChronicleBookmark> secondPublish = second.PublishAsync().AsTask();

				Assert.Equal(genesisLength, await log.GetCommittedBitLengthAsync());
				Assert.False(firstPublish.IsCompleted);
				Assert.False(secondPublish.IsCompleted);

				await using(IStoryteller<bool> gameTeller =
					await chronicle.GetStorytellerAsync<bool>(
						ChronicleTestHelpers.GameId,
						CoreSchema.Boolean
					))
				{
					Assert.False(await gameTeller.HasScribbleForMeAsync());
				}

				hook.Release(LogFaultPoint.BeforeAppend);
				ChronicleBookmark firstBookmark = await firstPublish;
				ChronicleBookmark secondBookmark = await secondPublish;
				Assert.True(firstBookmark.BitOffset > genesisLength);
				Assert.True(secondBookmark.BitOffset > firstBookmark.BitOffset);
			}
		}

		[Fact]
		public async Task CrashBeforeDurabilityLeavesALegalPrefix()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			long genesisLength;
			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				genesisLength = await log.GetCommittedBitLengthAsync();
				hook.ArmFailure(
					LogFaultPoint.BeforeAppend,
					new LogUnknownOutcomeException("crash before durability")
				);
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<bool>(
					ChronicleTestHelpers.GameId,
					CoreSchema.Boolean
				).Scribble(true);
				await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
					async () =>
					{
						await draft.PublishAsync();
					}
				);
			}

			Assert.Equal(genesisLength, await log.GetCommittedBitLengthAsync());
			await using(Chronicle reopened = await Chronicle.OpenAsync(log, piedPiper))
			{
				await using(IStoryteller<bool> teller =
					await reopened.GetStorytellerAsync<bool>(
						ChronicleTestHelpers.GameId,
						CoreSchema.Boolean
					))
				{
					Assert.False(await teller.HasScribbleForMeAsync());
				}
			}
		}

		[Fact]
		public async Task LostReplyAfterDurabilityLeavesTheTransactionExactlyOnceAndBlocksBlindRetry()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				hook.ArmFailure(
					LogFaultPoint.AfterAppend,
					new InvalidOperationException("lost reply")
				);
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<bool>(
					ChronicleTestHelpers.GameId,
					CoreSchema.Boolean
				).Scribble(true);
				await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
					async () =>
					{
						await draft.PublishAsync();
					}
				);

				ChronicleDraft retry = chronicle.CreateDraft();
				retry.GetDraftScribe<bool>(
					ChronicleTestHelpers.GameId,
					CoreSchema.Boolean
				).Scribble(true);
				await Assert.ThrowsAsync<ChronicleWriterFaultedException>(
					async () =>
					{
						await retry.PublishAsync();
					}
				);
			}

			await using(Chronicle reopened = await Chronicle.OpenAsync(log, piedPiper))
			{
				await using(IStoryteller<bool> teller =
					await reopened.GetStorytellerAsync<bool>(
						ChronicleTestHelpers.GameId,
						CoreSchema.Boolean
					))
				{
					Assert.True(await teller.TellAsync());
					Assert.False(await teller.HasScribbleForMeAsync());
				}
			}
		}

		[Fact]
		public async Task SwappedWriterTokenAtTheSameLengthFailsWithoutChangingBits()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId,
				ChronicleTestHelpers.WriterTokenA()
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.WriterTokenA(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				long tail = await log.GetCommittedBitLengthAsync();
				ILog admin = await provider.OpenLogAsync(ChronicleTestHelpers.PrimaryLogId);
				LogHandle adminHandle = (LogHandle)admin;
				await adminHandle.Replica.ChangeWriterAsync(
					ChronicleTestHelpers.WriterTokenA(),
					ChronicleTestHelpers.WriterTokenB()
				);

				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<bool>(
					ChronicleTestHelpers.GameId,
					CoreSchema.Boolean
				).Scribble(true);
				await Assert.ThrowsAsync<LogStaleSessionException>(
					async () =>
					{
						await draft.PublishAsync();
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task StaleOffsetWithValidTokenFailsWithoutChangingBits()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId,
				ChronicleTestHelpers.WriterTokenA()
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.WriterTokenA(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
			}

			long tail = await log.GetCommittedBitLengthAsync();
			await using(ILogWriter writer = await log.OpenWriterAsync(
				ChronicleTestHelpers.WriterTokenA()
			))
			{
				await Assert.ThrowsAsync<LogOffsetMismatchException>(
					async () =>
					{
						await writer.AppendAsync(0, new Code("1"));
					}
				);
			}

			Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
		}
		#endregion
	}
}
