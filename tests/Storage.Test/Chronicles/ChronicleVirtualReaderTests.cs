using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleVirtualReaderTests
	{
		#region virtual reader tests
		[Fact]
		public async Task PartialTransactionHidesACompletedFirstEntry()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog source = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			long genesisLength;
			await using(Chronicle created = await Chronicle.CreateAsync(
				source,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				genesisLength = await source.GetCommittedBitLengthAsync();
				ChronicleDraft draft = created.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.CrowdId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(0));
				await draft.PublishAsync();
			}

			long fullLength = await source.GetCommittedBitLengthAsync();
			Assert.True(fullLength > genesisLength + 1);

			ILog follower = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.SecondaryLogId
			);
			int partial = (int)(genesisLength + 1);
			await ChronicleTestHelpers.CopyPrefixAsync(source, follower, partial);

			await using(Chronicle opened = await Chronicle.OpenAsync(follower, piedPiper))
			{
				await using(IStoryteller<MutablePayload> gameTeller =
					await opened.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.False(await gameTeller.HasScribbleForMeAsync());
					Assert.Equal(0, gameTeller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task LogicalBitOffsetExcludesFramingTokensAndLengths()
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
				new ChronicleStoryDefinition[]
				{
					new ChronicleStoryDefinition(
						ChronicleTestHelpers.ScoringId,
						ChronicleTestHelpers.ScoringToken,
						new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
					)
				}
			))
			{
				ChronicleDraft draft = chronicle.CreateDraft();
				DraftScribe<MutablePayload> scoring = draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.ScoringId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				);
				scoring.Scribble(new MutablePayload(1));
				scoring.Scribble(new MutablePayload(2));
				scoring.Scribble(new MutablePayload(3));
				await draft.PublishAsync();

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.ScoringId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(0, teller.BitOffset);
					await teller.TellAsync();
					Assert.Equal(8, teller.BitOffset);
					await teller.TellAsync();
					Assert.Equal(16, teller.BitOffset);
					await teller.TellAsync();
					Assert.Equal(24, teller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task UnrelatedTransactionsLeaveConstituentBitOffsetUnchanged()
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
				ChronicleDraft scoring = chronicle.CreateDraft();
				scoring.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(7));
				await scoring.PublishAsync();

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(7, (await teller.TellAsync()).Value);
					Assert.Equal(8, teller.BitOffset);

					ChronicleDraft crowd = chronicle.CreateDraft();
					crowd.GetDraftScribe<MutablePayload>(
						ChronicleTestHelpers.CrowdId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					).Scribble(new MutablePayload(1));
					await crowd.PublishAsync();

					Assert.False(await teller.HasScribbleForMeAsync());
					Assert.Equal(8, teller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task GetBookmarkMatchesAnIndependentlyMaterializedConstituentLog()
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
				MutablePayload first = new MutablePayload(4);
				MutablePayload second = new MutablePayload(5);
				ChronicleDraft draft = chronicle.CreateDraft();
				DraftScribe<MutablePayload> game = draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				);
				game.Scribble(first);
				game.Scribble(second);
				await draft.PublishAsync();

				Code firstBits = ChronicleTestHelpers.PackModel(
					piedPiper,
					new MutablePayload(4),
					ChronicleTestHelpers.MutablePayloadSchemaId
				);
				Code secondBits = ChronicleTestHelpers.PackModel(
					piedPiper,
					new MutablePayload(5),
					ChronicleTestHelpers.MutablePayloadSchemaId
				);

				Guid logicalId = ChronicleIdentity.DeriveConstituentLogId(
					log.Definition.LogId,
					ChronicleTestHelpers.GameId,
					piedPiper
				);
				ILog materialized = await ChronicleTestHelpers.CreateLogAsync(
					provider,
					logicalId
				);
				await using(ILogWriter writer = await materialized.OpenWriterAsync(
					ChronicleTestHelpers.EmptyToken()
				))
				{
					await writer.AppendAsync(firstBits);
					await writer.AppendAsync(secondBits);
				}

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					await teller.TellAsync();
					await teller.TellAsync();
					LogBookmark virtualBookmark = await teller.GetBookmarkAsync();
					LogBookmark materializedBookmark =
						await materialized.Integrity.GetBookmarkAsync(teller.BitOffset);
					Assert.Equal(materializedBookmark.LogId, virtualBookmark.LogId);
					Assert.Equal(materializedBookmark.BitOffset, virtualBookmark.BitOffset);
					Assert.Equal(materializedBookmark.Checksum, virtualBookmark.Checksum);
				}
			}
		}

		[Fact]
		public async Task SkipsUnrelatedUnknownSchemaPayloadsWithoutTheirPackRat()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper writerPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle writer = await Chronicle.CreateAsync(
				log,
				writerPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				TextTrail unknownStoryId = new TextTrail("Football", "UnknownPayload");
				ChronicleDraft draft = writer.CreateDraft();
				draft.DefineToken(
					unknownStoryId,
					new Code("00001010"),
					new Guid(ChronicleTestHelpers.UnknownPayloadSchemaId)
				);
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				draft.GetDraftScribe<Code>(
					unknownStoryId,
					ChronicleTestHelpers.UnknownPayloadSchemaId
				).Scribble(new Code("1010101"));
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(0));
				await draft.PublishAsync();
			}

			PiedPiper readerPiper = new PiedPiper();
			readerPiper.RegisterCorePackRats();
			readerPiper.RegisterPackRat(
				new MutablePayloadPackRat(readerPiper),
				ChronicleTestHelpers.MutablePayloadSchemaId
			);
			await using(Chronicle reader = await Chronicle.OpenAsync(log, readerPiper))
			{
				await using(IStoryteller<MutablePayload> teller =
					await reader.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(1, (await teller.TellAsync()).Value);
					Assert.Equal(0, (await teller.TellAsync()).Value);
					Assert.Equal(16, teller.BitOffset);
				}
			}
		}

		[Fact]
		public async Task LargeBacklogReplaysWithoutQuadraticWork()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle writer = await Chronicle.CreateAsync(
				innerLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				for(int i = 0; i < 200; ++i)
				{
					ChronicleDraft draft = writer.CreateDraft();
					draft.GetDraftScribe<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					).Scribble(new MutablePayload((i % 2) == 0 ? 1 : 0));
					draft.GetDraftScribe<MutablePayload>(
						ChronicleTestHelpers.CrowdId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					).Scribble(new MutablePayload((i % 2) == 1 ? 1 : 0));
					await draft.PublishAsync();
				}
			}

			ChronicleCountingLog countingLog = new ChronicleCountingLog(innerLog);
			await using(Chronicle reader = await Chronicle.OpenAsync(countingLog, piedPiper))
			{
				int readsAfterOpen = countingLog.ReadAvailableCount;
				long bitsAfterOpen = countingLog.BitsRead;

				await using(IStoryteller<MutablePayload> teller =
					await reader.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					for(int i = 0; i < 200; ++i)
					{
						MutablePayload value = await teller.TellAsync();
						Assert.Equal((i % 2) == 0 ? 1 : 0, value.Value);
					}

					Assert.Equal(200 * 8, teller.BitOffset);
				}

				long committed = await innerLog.GetCommittedBitLengthAsync();
				Assert.True(countingLog.BitsRead < committed * 4);
				Assert.True(countingLog.ReadAvailableCount < 200);
				Assert.True(countingLog.ReadAvailableCount >= readsAfterOpen);
				Assert.True(countingLog.BitsRead >= bitsAfterOpen);
			}
		}
		#endregion
	}
}
