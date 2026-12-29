using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleDraftTests
	{
		#region draft tests
		[Fact]
		public async Task InterleavedGameCrowdGameKeepsCapturedValuesAfterMutation()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				MutablePayload game1 = new MutablePayload(11);
				MutablePayload crowd = new MutablePayload(22);
				MutablePayload game2 = new MutablePayload(33);
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(game1);
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.CrowdId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(crowd);
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(game2);
				game1.Value = 99;
				crowd.Value = 98;
				game2.Value = 97;
				await draft.PublishAsync();

				await using(IStoryteller<MutablePayload> gameTeller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						new TextTrail("Football", "Game"),
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(11, (await gameTeller.TellAsync()).Value);
					Assert.Equal(33, (await gameTeller.TellAsync()).Value);
				}

				await using(ChronicleTransactionReader reader =
					await chronicle.OpenTransactionReaderAsync())
				{
					Assert.True(await reader.HasTransactionAsync());
					await reader.ReadAsync();
					ChronicleCommittedTransaction published = await reader.ReadAsync();
					Assert.Equal(3, published.Transaction.Entries.Count);
					Assert.Equal(
						ChronicleTestHelpers.GameId,
						published.Transaction.Entries[0].StoryId
					);
					Assert.Equal(
						ChronicleTestHelpers.CrowdId,
						published.Transaction.Entries[1].StoryId
					);
					Assert.Equal(
						ChronicleTestHelpers.GameId,
						published.Transaction.Entries[2].StoryId
					);
				}
			}
		}

		[Fact]
		public async Task AbandonedDraftAddsNothing()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				long tail = await log.GetCommittedBitLengthAsync();
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task ZeroEntryAndZeroBitConstituentScribblesAreRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				long tail = await log.GetCommittedBitLengthAsync();
				ChronicleDraft empty = chronicle.CreateDraft();
				await Assert.ThrowsAsync<ChronicleEmptyTransactionException>(
					async () =>
					{
						await empty.PublishAsync();
					}
				);

				ChronicleDraft zeroBit = chronicle.CreateDraft();
				TextTrail zeroBitStoryId = new TextTrail("Football", "ZeroBit");
				zeroBit.DefineToken(
					zeroBitStoryId,
					new Code("00001010"),
					new Guid(ChronicleTestHelpers.ZeroBitSchemaId)
				);
				Assert.Throws<ChronicleZeroBitScribbleException>(
					() =>
					{
						zeroBit.GetDraftScribe<int>(
							zeroBitStoryId,
							ChronicleTestHelpers.ZeroBitSchemaId
						).Scribble(1);
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task DoublePublishIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				await draft.PublishAsync();
				await Assert.ThrowsAsync<ChronicleDraftSubmittedException>(
					async () =>
					{
						await draft.PublishAsync();
					}
				);
			}
		}

		[Fact]
		public async Task PackingFailureAddsNothing()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				ChronicleDraft draft = chronicle.CreateDraft();
				TextTrail throwingStoryId = new TextTrail("Football", "Throwing");
				draft.DefineToken(
					throwingStoryId,
					new Code("00001010"),
					new Guid(ChronicleTestHelpers.ThrowingSchemaId)
				);
				Assert.Throws<InvalidOperationException>(
					() =>
					{
						draft.GetDraftScribe<int>(
							throwingStoryId,
							ChronicleTestHelpers.ThrowingSchemaId
						).Scribble(1);
					}
				);

				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(0));
				await draft.PublishAsync();

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(0, (await teller.TellAsync()).Value);
					Assert.False(await teller.HasScribbleForMeAsync());
				}
			}
		}

		[Fact]
		public async Task ConcurrentUnconditionalDraftsSerializeIntoWholeTransactions()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				ChronicleDraft first = chronicle.CreateDraft();
				first.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				ChronicleDraft second = chronicle.CreateDraft();
				second.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.CrowdId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(0));

				Task<ChronicleBookmark> firstPublish = first.PublishAsync().AsTask();
				Task<ChronicleBookmark> secondPublish = second.PublishAsync().AsTask();
				ChronicleBookmark[] bookmarks = await Task.WhenAll(firstPublish, secondPublish);
				Assert.NotEqual(bookmarks[0].BitOffset, bookmarks[1].BitOffset);

				await using(ChronicleTransactionReader reader =
					await chronicle.OpenTransactionReaderAsync())
				{
					await reader.ReadAsync();
					ChronicleCommittedTransaction tx1 = await reader.ReadAsync();
					ChronicleCommittedTransaction tx2 = await reader.ReadAsync();
					Assert.Single(tx1.Transaction.Entries);
					Assert.Single(tx2.Transaction.Entries);
					Assert.True(
						tx1.Bookmark.Equals(bookmarks[0])
						|| tx1.Bookmark.Equals(bookmarks[1])
					);
					Assert.True(
						tx2.Bookmark.Equals(bookmarks[0])
						|| tx2.Bookmark.Equals(bookmarks[1])
					);
					Assert.False(tx1.Bookmark.Equals(tx2.Bookmark));
				}
			}
		}

		[Fact]
		public async Task CompetingConditionalDraftsAtTheSameBookmarkProduceOneWinner()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				ChronicleDraft first = chronicle.CreateDraft();
				first.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				ChronicleDraft second = chronicle.CreateDraft();
				second.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(0));

				Task<ChronicleBookmark> firstPublish = first.PublishAsync(bookmarkB).AsTask();
				Task<ChronicleBookmark> secondPublish = second.PublishAsync(bookmarkB).AsTask();
				int successCount = 0;
				int conflictCount = 0;
				try
				{
					await firstPublish;
					successCount++;
				}
				catch(ChronicleBookmarkConflictException)
				{
					conflictCount++;
				}

				try
				{
					await secondPublish;
					successCount++;
				}
				catch(ChronicleBookmarkConflictException)
				{
					conflictCount++;
				}

				Assert.Equal(1, successCount);
				Assert.Equal(1, conflictCount);
			}
		}

		[Fact]
		public async Task UnrelatedInterveningTransactionInvalidatesTheExpectedBookmark()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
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
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				ChronicleDraft unrelated = chronicle.CreateDraft();
				unrelated.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.CrowdId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				await unrelated.PublishAsync();

				long tail = await log.GetCommittedBitLengthAsync();
				ChronicleDraft stale = chronicle.CreateDraft();
				stale.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				await Assert.ThrowsAsync<ChronicleBookmarkConflictException>(
					async () =>
					{
						await stale.PublishAsync(bookmarkB);
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task CrossChronicleBookmarkAtEqualOffsetIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog firstLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ILog secondLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.SecondaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle first = await Chronicle.CreateAsync(
				firstLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			await using(Chronicle second = await Chronicle.CreateAsync(
				secondLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				ChronicleBookmark firstTail = await first.GetTailBookmarkAsync();
				ChronicleBookmark secondTail = await second.GetTailBookmarkAsync();
				Assert.Equal(firstTail.BitOffset, secondTail.BitOffset);

				long tail = await secondLog.GetCommittedBitLengthAsync();
				ChronicleDraft draft = second.CreateDraft();
				draft.DefineToken(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.GameToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				);
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await draft.PublishAsync(firstTail);
					}
				);
				Assert.Equal(tail, await secondLog.GetCommittedBitLengthAsync());
			}
		}
		#endregion
	}
}
