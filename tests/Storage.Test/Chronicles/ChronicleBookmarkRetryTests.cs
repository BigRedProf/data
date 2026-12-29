using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleBookmarkRetryTests
	{
		#region retry tests
		[Fact]
		public async Task TransactionReaderRetryAfterBookmarkFailureDeliversTheSameTransactionOnce()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ChronicleBookmarkFaultLog log = new ChronicleBookmarkFaultLog(innerLog);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				await chronicle.DefineTokenAsync(
					ChronicleTestHelpers.ScoringId,
					ChronicleTestHelpers.ScoringToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				);

				await using(ChronicleTransactionReader reader =
					await chronicle.OpenTransactionReaderAsync())
				{
					ChronicleCommittedTransaction genesis = await reader.ReadAsync();
					Assert.True(genesis.Transaction.Entries.Count >= 1);

					log.FailNextBookmark();
					await Assert.ThrowsAsync<InvalidOperationException>(
						async () =>
						{
							await reader.ReadAsync();
						}
					);

					Assert.True(await reader.HasTransactionAsync());
					ChronicleCommittedTransaction retried = await reader.ReadAsync();
					Assert.Equal(
						ChronicleConstants.StoryDefinitionsId,
						retried.Transaction.Entries[0].StoryId
					);
					ChronicleStoryDefinition definition = ChronicleHistory.UnpackDefinition(
						piedPiper.GetPackRat<ChronicleStoryDefinition>(
							ChronicleConstants.StoryDefinitionSchemaId
						),
						retried.Transaction.Entries[0].Scribble
					);
					Assert.Equal(ChronicleTestHelpers.ScoringId, definition.StoryId);
					Assert.Equal(ChronicleTestHelpers.ScoringToken, definition.Token);
					Assert.Equal(retried.EndBitOffset, reader.BitOffset);

					Code scoringToken;
					Assert.True(
						reader.Tokens.TryGetToken(
							ChronicleTestHelpers.ScoringId,
							out scoringToken
						)
					);
					Assert.Equal(ChronicleTestHelpers.ScoringToken, scoringToken);
					Assert.Equal(5, reader.Tokens.Count);

					LogBookmark expected = await log.Integrity.GetBookmarkAsync(
						retried.EndBitOffset
					);
					Assert.True(retried.Bookmark.LogBookmark.Equals(expected));
					Assert.False(await reader.HasTransactionAsync());
				}
			}
		}

		[Fact]
		public async Task TransactionReaderRetryAfterBookmarkCancellationDeliversTheSameTransactionOnce()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ChronicleBookmarkFaultLog log = new ChronicleBookmarkFaultLog(innerLog);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				await using(ChronicleTransactionReader reader =
					await chronicle.OpenTransactionReaderAsync())
				{
					log.ArmBookmarkPause();
					using(CancellationTokenSource cancellation = new CancellationTokenSource())
					{
						Task<ChronicleCommittedTransaction> readTask = reader.ReadAsync(
							cancellation.Token
						).AsTask();
						await log.WaitUntilBookmarkPausedAsync();
						cancellation.Cancel();
						await Assert.ThrowsAnyAsync<OperationCanceledException>(
							async () =>
							{
								await readTask;
							}
						);
					}

					log.ReleaseBookmarkPause();
					Assert.True(await reader.HasTransactionAsync());
					ChronicleCommittedTransaction retried = await reader.ReadAsync();
					Assert.Equal(
						ChronicleConstants.StoryDefinitionsId,
						retried.Transaction.Entries[0].StoryId
					);
					ChronicleStoryDefinition definition = ChronicleHistory.UnpackDefinition(
						piedPiper.GetPackRat<ChronicleStoryDefinition>(
							ChronicleConstants.StoryDefinitionSchemaId
						),
						retried.Transaction.Entries[0].Scribble
					);
					Assert.Equal(
						ChronicleConstants.MediaResourceHistoryId,
						definition.StoryId
					);
					Assert.Equal(retried.EndBitOffset, reader.BitOffset);

					Code mediaToken;
					Assert.True(
						reader.Tokens.TryGetToken(
							ChronicleConstants.MediaResourceHistoryId,
							out mediaToken
						)
					);
					Assert.Equal(
						ChronicleConstants.DefaultMediaResourceHistoryToken,
						mediaToken
					);
					Assert.Equal(2, reader.Tokens.Count);
				}
			}
		}

		[Fact]
		public async Task VirtualStorytellerRetryAfterBookmarkFailureDeliversTheScribbleOnce()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ChronicleBookmarkFaultLog log = new ChronicleBookmarkFaultLog(innerLog);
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

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					log.FailNextBookmark();
					await Assert.ThrowsAsync<InvalidOperationException>(
						async () =>
						{
							await teller.TellAsync();
						}
					);

					Assert.Equal(0, teller.BitOffset);
					Assert.True(await teller.HasScribbleForMeAsync());
					Assert.Equal(1, (await teller.TellAsync()).Value);
					Assert.Equal(8, teller.BitOffset);
					Assert.False(await teller.HasScribbleForMeAsync());
				}
			}
		}

		[Fact]
		public async Task PublishSettlesCommittedStateBeforeBookmarkFailure()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ChronicleBookmarkFaultLog log = new ChronicleBookmarkFaultLog(innerLog);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				log.FailNextBookmark();
				ChronicleUnknownOutcomeException unknown =
					await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
						async () =>
						{
							await chronicle.DefineTokenAsync(
								ChronicleTestHelpers.ScoringId,
								ChronicleTestHelpers.ScoringToken,
								new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
							);
						}
					);
				Assert.IsType<InvalidOperationException>(unknown.InnerException);

				Code scoringToken;
				Assert.True(
					chronicle.TryResolveToken(
						ChronicleTestHelpers.ScoringId,
						out scoringToken
					)
				);
				Assert.Equal(ChronicleTestHelpers.ScoringToken, scoringToken);

				ChronicleBookmark tail = await chronicle.GetTailBookmarkAsync();
				Assert.Equal(await log.GetCommittedBitLengthAsync(), tail.BitOffset);

				ChronicleDraft next = chronicle.CreateDraft();
				next.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				ChronicleBookmark published = await next.PublishAsync();
				Assert.True(published.BitOffset > tail.BitOffset);

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(1, (await teller.TellAsync()).Value);
				}
			}
		}
		#endregion
	}
}
