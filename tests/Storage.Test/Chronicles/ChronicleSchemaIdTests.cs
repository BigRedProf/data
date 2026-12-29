using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleSchemaIdTests
	{
		#region round-trip and rejection
		[Fact]
		public void SchemaIdRoundTripsWithoutAPresenceBit()
		{
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			ChronicleHistory.EnsurePackRats(piedPiper);
			Guid schemaId = new Guid(ChronicleTestHelpers.MutablePayloadSchemaId);
			ChronicleStoryDefinition definition = new ChronicleStoryDefinition(
				ChronicleTestHelpers.GameId,
				ChronicleTestHelpers.GameToken,
				schemaId
			);

			PackRat<ChronicleStoryDefinition> definitionPackRat =
				piedPiper.GetPackRat<ChronicleStoryDefinition>(
					ChronicleConstants.StoryDefinitionSchemaId
				);
			Code packed = ChronicleBitCodec.PackModel(definitionPackRat, definition);
			ChronicleStoryDefinition roundTripped = ChronicleBitCodec.UnpackModel(
				definitionPackRat,
				packed
			);

			Assert.Equal(schemaId, roundTripped.SchemaId);
			Assert.Equal(definition.StoryId, roundTripped.StoryId);
			Assert.Equal(definition.Token, roundTripped.Token);
		}

		[Fact]
		public void EmptySchemaIdIsRejectedAtConstruction()
		{
			Assert.Throws<ArgumentException>(
				() =>
				{
					new ChronicleStoryDefinition(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.GameToken,
						Guid.Empty
					);
				}
			);
		}

		[Fact]
		public void EmptySchemaIdIsRejectedByTheTokenTable()
		{
			ChronicleTokenTable tokens = new ChronicleTokenTable();
			Assert.Throws<ArgumentException>(
				() =>
				{
					tokens.DefineToken(
						ChronicleTestHelpers.GameToken,
						ChronicleTestHelpers.GameId,
						Guid.Empty
					);
				}
			);
		}
		#endregion

		#region genesis protocol schemas
		[Fact]
		public async Task GenesisRecordsTheProtocolSchemaIdsForBothReservedStories()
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
				ChronicleTestHelpers.EmptyToken()
			))
			{
				ChronicleDraft storyDefinitionsDraft = chronicle.CreateDraft();
				Assert.Throws<ChronicleSchemaMismatchException>(
					() =>
					{
						storyDefinitionsDraft.GetDraftScribe<int>(
							ChronicleConstants.StoryDefinitionsId,
							ChronicleTestHelpers.MutablePayloadSchemaId
						);
					}
				);

				ChronicleDraft mediaDraft = chronicle.CreateDraft();
				Assert.Throws<ChronicleSchemaMismatchException>(
					() =>
					{
						mediaDraft.GetDraftScribe<int>(
							ChronicleConstants.MediaResourceHistoryId,
							ChronicleTestHelpers.MutablePayloadSchemaId
						);
					}
				);
			}
		}
		#endregion

		#region validation on read and write
		[Fact]
		public async Task MismatchedSchemaIsRejectedOnWriteAgainstAKnownStory()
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
				Assert.Throws<ChronicleSchemaMismatchException>(
					() =>
					{
						draft.GetDraftScribe<int>(
							ChronicleTestHelpers.GameId,
							ChronicleTestHelpers.ThrowingSchemaId
						);
					}
				);
			}
		}

		[Fact]
		public async Task MismatchedSchemaIsRejectedOnReadAgainstAKnownStory()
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
				await Assert.ThrowsAsync<ChronicleSchemaMismatchException>(
					async () =>
					{
						await chronicle.GetStorytellerAsync<int>(
							ChronicleTestHelpers.GameId,
							ChronicleTestHelpers.ThrowingSchemaId
						);
					}
				);
			}
		}

		[Fact]
		public async Task MismatchedSchemaWithinTheSamePendingDraftIsRejected()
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
				ChronicleTestHelpers.EmptyToken()
			))
			{
				TextTrail freshStoryId = new TextTrail("Football", "FreshStory");
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.DefineToken(
					freshStoryId,
					new Code("00001100"),
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				);

				Assert.Throws<ChronicleSchemaMismatchException>(
					() =>
					{
						draft.GetDraftScribe<int>(
							freshStoryId,
							ChronicleTestHelpers.ThrowingSchemaId
						);
					}
				);
			}
		}

		[Fact]
		public async Task DeferredMismatchIsDetectedWhenTheLateDefinitionReplays()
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
				ChronicleTestHelpers.EmptyToken()
			))
			{
				TextTrail lateStoryId = new TextTrail("Football", "LateSchema");

				// Opened before the Story is defined, so the up-front check in
				// GetStorytellerAsync cannot yet see any recorded schema to compare against.
				await using(IStoryteller<int> teller = await chronicle.GetStorytellerAsync<int>(
					lateStoryId,
					ChronicleTestHelpers.ThrowingSchemaId
				))
				{
					await chronicle.DefineTokenAsync(
						lateStoryId,
						new Code("00001101"),
						new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
					);

					ChronicleDraft draft = chronicle.CreateDraft();
					draft.GetDraftScribe<MutablePayload>(
						lateStoryId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					).Scribble(new MutablePayload(5));
					await draft.PublishAsync();

					await Assert.ThrowsAsync<ChronicleSchemaMismatchException>(
						async () =>
						{
							await teller.TellAsync();
						}
					);
				}
			}
		}

		[Fact]
		public async Task DeferredMismatchIsDetectedWhenNoScribbleFollowsTheLateDefinition()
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
				ChronicleTestHelpers.EmptyToken()
			))
			{
				TextTrail lateStoryId = new TextTrail("Football", "LateSchemaNoScribble");

				// Opened before the Story is defined, so the up-front check in
				// GetStorytellerAsync cannot yet see any recorded schema to compare against.
				await using(IStoryteller<int> teller = await chronicle.GetStorytellerAsync<int>(
					lateStoryId,
					ChronicleTestHelpers.ThrowingSchemaId
				))
				{
					// Only the definition replays; no scribble for this Story ever follows
					// it, so the mismatch must surface from the definition alone.
					await chronicle.DefineTokenAsync(
						lateStoryId,
						new Code("00001110"),
						new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
					);

					await Assert.ThrowsAsync<ChronicleSchemaMismatchException>(
						async () =>
						{
							await teller.TellAsync();
						}
					);
				}
			}
		}
		#endregion

		#region deferred mismatch and a shared transaction
		[Fact]
		public async Task DeferredMismatchSurvivesACaughtRetryWhenAScribbleSharesTheDefiningTransaction()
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
				ChronicleTestHelpers.EmptyToken()
			))
			{
				TextTrail lateStoryId = new TextTrail("Football", "LateSchemaWithScribble");

				// Opened before the Story is defined, so the up-front check in
				// GetStorytellerAsync cannot yet see any recorded schema to compare against.
				await using(IStoryteller<int> teller = await chronicle.GetStorytellerAsync<int>(
					lateStoryId,
					ChronicleTestHelpers.ThrowingSchemaId
				))
				{
					// The definition and a scribble for the same Story replay together in a
					// single transaction, so the queueing and the schema check race within
					// one call to EnqueueMatching.
					ChronicleDraft draft = chronicle.CreateDraft();
					draft.DefineToken(
						lateStoryId,
						new Code("00001111"),
						new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
					);
					draft.GetDraftScribe<MutablePayload>(
						lateStoryId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					).Scribble(new MutablePayload(7));
					await draft.PublishAsync();

					await Assert.ThrowsAsync<ChronicleSchemaMismatchException>(
						async () =>
						{
							await teller.TellAsync();
						}
					);

					// A caller that catches the mismatch and tries again must see the same
					// mismatch, not a model quietly decoded with the wrong PackRat from a
					// scribble that slipped into the queue before the check ran.
					await Assert.ThrowsAsync<ChronicleSchemaMismatchException>(
						async () =>
						{
							await teller.TellAsync();
						}
					);
				}
			}
		}
		#endregion

		#region immutability on redefinition
		[Fact]
		public async Task RedefinitionWithADifferentSchemaIsRejected()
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
				await Assert.ThrowsAsync<ChronicleTokenConflictException>(
					async () =>
					{
						await chronicle.DefineTokenAsync(
							ChronicleTestHelpers.GameId,
							ChronicleTestHelpers.ScoringToken,
							new Guid(ChronicleTestHelpers.ThrowingSchemaId)
						);
					}
				);

				Code stillTheOriginalToken;
				Assert.True(
					chronicle.TryResolveToken(ChronicleTestHelpers.GameId, out stillTheOriginalToken)
				);
				Assert.Equal(ChronicleTestHelpers.GameToken, stillTheOriginalToken);
			}
		}
		#endregion

		#region a new constituent Story can still be defined later
		[Fact]
		public async Task AConstituentStoryDefinedLaterRoundTripsThroughItsDeclaredSchema()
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
				await chronicle.DefineTokenAsync(
					ChronicleTestHelpers.ScoringId,
					ChronicleTestHelpers.ScoringToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				);

				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.ScoringId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(6));
				await draft.PublishAsync();

				await using(IStoryteller<MutablePayload> teller =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.ScoringId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(6, (await teller.TellAsync()).Value);
				}
			}
		}
		#endregion

		#region no per-scribble overhead
		[Fact]
		public void ConstituentScribbleEncodingCarriesNoSchemaOverhead()
		{
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			Code scribble = ChronicleTestHelpers.PackModel(
				piedPiper,
				new MutablePayload(42),
				ChronicleTestHelpers.MutablePayloadSchemaId
			);

			// The scribble is exactly the MutablePayload's own 8-bit encoding. Only the
			// StoryDefinitions record (packed once, when the Story is defined) carries the
			// schema identifier.
			Assert.Equal(8, scribble.Length);
		}
		#endregion

		#region schema-agnostic copy
		[Fact]
		public async Task CopyingDoesNotRequireAnyConstituentSchemaPackRat()
		{
			Guid logId = new Guid("5c4e0000-0000-4000-8000-000000000001");
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId);
			IPiedPiper writerPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle writer = await Chronicle.CreateAsync(
				sourceLog,
				writerPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				ChronicleDraft draft = writer.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(9));
				await draft.PublishAsync();
			}

			// A core-only PiedPiper never registers MutablePayload's PackRat, proving the
			// copier needs no knowledge of any constituent Story's declared schema.
			PiedPiper coreOnlyPiper = new PiedPiper();
			coreOnlyPiper.RegisterCorePackRats();
			await using(Chronicle schemaAgnosticReader = await Chronicle.OpenAsync(
				sourceLog,
				coreOnlyPiper
			))
			{
				MemoryLogProvider destinationProvider = new MemoryLogProvider();
				ILog destinationLog = await ChronicleTestHelpers.CreateLogAsync(
					destinationProvider,
					logId,
					ChronicleTestHelpers.WriterTokenA()
				);

				await using(ILogWriter destinationWriter = await destinationLog.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenA()
				))
				{
					ChronicleCopyProgress progress = await ChronicleHistoryCopier.CopyAsync(
						schemaAgnosticReader,
						destinationWriter,
						0,
						null
					);
					Assert.Equal(2, progress.TransactionsCopied);

					long sourceLength = await sourceLog.GetCommittedBitLengthAsync();
					long destinationLength = await destinationLog.GetCommittedBitLengthAsync();
					Assert.Equal(sourceLength, destinationLength);

					LogBookmark sourceBookmark = await sourceLog.Integrity.GetBookmarkAsync(
						sourceLength
					);
					LogBookmark destinationBookmark = await destinationLog.Integrity.GetBookmarkAsync(
						destinationLength
					);
					Assert.Equal(sourceBookmark, destinationBookmark);
				}
			}
		}
		#endregion
	}
}
