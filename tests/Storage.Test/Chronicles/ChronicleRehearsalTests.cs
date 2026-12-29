using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleRehearsalTests
	{
		#region A1
		[Fact]
		public async Task A1_GenesisGameCrowdGameReopensOriginalOrderAndAbandonedDraftAddsNothing()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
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

				long tail = await log.GetCommittedBitLengthAsync();
				ChronicleDraft abandoned = chronicle.CreateDraft();
				abandoned.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(44));
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}

			await using(Chronicle reopened = await Chronicle.OpenAsync(log, piedPiper))
			{
				await using(ChronicleTransactionReader reader =
					await reopened.OpenTransactionReaderAsync())
				{
					await reader.ReadAsync();
					ChronicleCommittedTransaction published = await reader.ReadAsync();
					Assert.Equal(3, published.Transaction.Entries.Count);
					Assert.Equal(
						new TextTrail("Football", "Game"),
						published.Transaction.Entries[0].StoryId
					);
					Assert.Equal(
						new TextTrail("Football", "Crowd"),
						published.Transaction.Entries[1].StoryId
					);
					Assert.Equal(
						new TextTrail("Football", "Game"),
						published.Transaction.Entries[2].StoryId
					);
				}

				await using(IStoryteller<MutablePayload> gameTeller =
					await reopened.GetStorytellerAsync<MutablePayload>(
						new TextTrail("Football", "Game"),
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(11, (await gameTeller.TellAsync()).Value);
					Assert.Equal(33, (await gameTeller.TellAsync()).Value);
					Assert.False(await gameTeller.HasScribbleForMeAsync());
				}
			}
		}
		#endregion

		#region A2
		[Fact]
		public async Task A2_TwoDanasAtBookmarkBProduceOneWinnerAndUnrelatedPublicationInvalidatesBoth()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				ChronicleDraft first = chronicle.CreateDraft();
				first.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				ChronicleDraft second = chronicle.CreateDraft();
				second.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));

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

				ChronicleBookmark staleB = await chronicle.GetTailBookmarkAsync();
				ChronicleDraft unrelated = chronicle.CreateDraft();
				unrelated.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.RoomsId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Kitchen"));
				await unrelated.PublishAsync();

				ChronicleDraft staleFirst = chronicle.CreateDraft();
				staleFirst.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Joey"));
				ChronicleDraft staleSecond = chronicle.CreateDraft();
				staleSecond.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Joey"));
				await Assert.ThrowsAsync<ChronicleBookmarkConflictException>(
					async () =>
					{
						await staleFirst.PublishAsync(staleB);
					}
				);
				await Assert.ThrowsAsync<ChronicleBookmarkConflictException>(
					async () =>
					{
						await staleSecond.PublishAsync(staleB);
					}
				);
			}
		}
		#endregion

		#region A3
		[Fact]
		public async Task A3_SequentialUserDanaAcceptsRussellAndJoeyAndRejectsDuplicateRussell()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
				int accepted = 0;
				int rejected = 0;
				string[] requests = new string[] { "Russell", "Joey", "Russell" };
				for(int i = 0; i < requests.Length; ++i)
				{
					if(names.Contains(requests[i]))
					{
						rejected++;
						continue;
					}

					ChronicleDraft userDraft = chronicle.CreateDraft();
					userDraft.GetDraftScribe<UserName>(
						ChronicleC2TestHelpers.UsersId,
						ChronicleC2TestHelpers.UserSchemaId
					).Scribble(new UserName(requests[i]));
					await userDraft.PublishAsync();
					names.Add(requests[i]);
					accepted++;

					ChronicleDraft roomDraft = chronicle.CreateDraft();
					roomDraft.GetDraftScribe<UserName>(
						ChronicleC2TestHelpers.RoomsId,
						ChronicleC2TestHelpers.UserSchemaId
					).Scribble(new UserName("Room-" + i));
					await roomDraft.PublishAsync();
				}

				Assert.Equal(2, accepted);
				Assert.Equal(1, rejected);

				await using(IStoryteller<UserName> users =
					await chronicle.GetStorytellerAsync<UserName>(
						ChronicleC2TestHelpers.UsersId,
						ChronicleC2TestHelpers.UserSchemaId
					))
				{
					Assert.Equal("Russell", (await users.TellAsync()).Value);
					Assert.Equal("Joey", (await users.TellAsync()).Value);
					Assert.False(await users.HasScribbleForMeAsync());
				}

				await using(IStoryteller<UserName> rooms =
					await chronicle.GetStorytellerAsync<UserName>(
						ChronicleC2TestHelpers.RoomsId,
						ChronicleC2TestHelpers.UserSchemaId
					))
				{
					Assert.Equal("Room-0", (await rooms.TellAsync()).Value);
					Assert.Equal("Room-1", (await rooms.TellAsync()).Value);
					Assert.False(await rooms.HasScribbleForMeAsync());
				}
			}
		}
		#endregion

		#region A4
		[Fact]
		public async Task A4_HeldBarrierHidesPendingHistoryAndLostReplyReconcilesExactlyOnce()
		{
			ControllableLogFaultHook hook = new ControllableLogFaultHook();
			MemoryLogProvider provider = new MemoryLogProvider(hook);
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				long genesisLength = await log.GetCommittedBitLengthAsync();
				hook.ArmPause(LogFaultPoint.BeforeAppend);
				ChroniclePublicationReconciler reconciler = new ChroniclePublicationReconciler(
					log,
					piedPiper,
					ChronicleC2TestHelpers.RequestsId
				);
				reconciler.AttachWriter(chronicle);

				ChronicleDraft first = chronicle.CreateDraft();
				reconciler.ScribbleRequest(first, ChronicleC2TestHelpers.RequestLostReply);
				first.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				Task<ChronicleBookmark> firstPublish = reconciler.PublishAsync(
					first,
					ChronicleC2TestHelpers.RequestLostReply
				).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

				ChronicleDraft second = chronicle.CreateDraft();
				reconciler.ScribbleRequest(second, ChronicleC2TestHelpers.RequestDependent);
				second.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Joey"));
				Task<ChronicleBookmark> secondPublish = second.PublishAsync().AsTask();

				Assert.Equal(genesisLength, await log.GetCommittedBitLengthAsync());
				Assert.False(firstPublish.IsCompleted);
				Assert.False(secondPublish.IsCompleted);
				await using(IStoryteller<UserName> users =
					await chronicle.GetStorytellerAsync<UserName>(
						ChronicleC2TestHelpers.UsersId,
						ChronicleC2TestHelpers.UserSchemaId
					))
				{
					Assert.False(await users.HasScribbleForMeAsync());
				}

				hook.Release(LogFaultPoint.BeforeAppend);
				await firstPublish;
				await secondPublish;
			}

			ControllableLogFaultHook crashHook = new ControllableLogFaultHook();
			MemoryLogProvider crashProvider = new MemoryLogProvider(crashHook);
			ILog crashLog = await ChronicleTestHelpers.CreateLogAsync(
				crashProvider,
				ChronicleTestHelpers.SecondaryLogId
			);
			long crashGenesis;
			await using(Chronicle crashWriter = await Chronicle.CreateAsync(
				crashLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				crashGenesis = await crashLog.GetCommittedBitLengthAsync();
				crashHook.ArmFailure(
					LogFaultPoint.BeforeAppend,
					new LogUnknownOutcomeException("crash before durability")
				);
				ChroniclePublicationReconciler crashReconciler =
					new ChroniclePublicationReconciler(
						crashLog,
						piedPiper,
						ChronicleC2TestHelpers.RequestsId
					);
				crashReconciler.AttachWriter(crashWriter);
				ChronicleDraft crashDraft = crashWriter.CreateDraft();
				crashReconciler.ScribbleRequest(
					crashDraft,
					ChronicleC2TestHelpers.RequestLostReply
				);
				crashDraft.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
					async () =>
					{
						await crashReconciler.PublishAsync(
							crashDraft,
							ChronicleC2TestHelpers.RequestLostReply
						);
					}
				);
				Assert.True(crashReconciler.IsPaused);
				ChronicleDraft dependent = crashWriter.CreateDraft();
				await Assert.ThrowsAsync<ChroniclePublicationPausedException>(
					async () =>
					{
						await crashReconciler.PublishAsync(
							dependent,
							ChronicleC2TestHelpers.RequestDependent
						);
					}
				);
			}

			Assert.Equal(crashGenesis, await crashLog.GetCommittedBitLengthAsync());
			ChroniclePublicationReconciler crashRecovery = new ChroniclePublicationReconciler(
				crashLog,
				piedPiper,
				ChronicleC2TestHelpers.RequestsId
			);
			crashRecovery.MarkPending(ChronicleC2TestHelpers.RequestLostReply);
			ChronicleReconciliationResult crashResult =
				await crashRecovery.RecoverAndReconcileAsync();
			Assert.False(crashResult.Committed);
			Assert.Equal(
				0,
				await crashRecovery.CountCommittedOccurrencesAsync(
					ChronicleC2TestHelpers.RequestLostReply
				)
			);

			await using(Chronicle crashReopened = await Chronicle.OpenWriterAsync(
				crashLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				crashRecovery.AttachWriter(crashReopened);
				ChronicleDraft retry = crashReopened.CreateDraft();
				crashRecovery.ScribbleRequest(retry, ChronicleC2TestHelpers.RequestLostReply);
				retry.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				await crashRecovery.PublishAsync(
					retry,
					ChronicleC2TestHelpers.RequestLostReply
				);
				Assert.Equal(
					1,
					await crashRecovery.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);
			}

			ControllableLogFaultHook lostHook = new ControllableLogFaultHook();
			MemoryLogProvider lostProvider = new MemoryLogProvider(lostHook);
			ILog lostLog = await ChronicleTestHelpers.CreateLogAsync(
				lostProvider,
				new Guid("c1c10000-0000-4000-8000-000000000004")
			);
			await using(Chronicle lostWriter = await Chronicle.CreateAsync(
				lostLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				lostHook.ArmFailure(
					LogFaultPoint.AfterAppend,
					new InvalidOperationException("lost reply")
				);
				ChroniclePublicationReconciler lostReconciler =
					new ChroniclePublicationReconciler(
						lostLog,
						piedPiper,
						ChronicleC2TestHelpers.RequestsId
					);
				lostReconciler.AttachWriter(lostWriter);
				ChronicleDraft lostDraft = lostWriter.CreateDraft();
				lostReconciler.ScribbleRequest(
					lostDraft,
					ChronicleC2TestHelpers.RequestLostReply
				);
				lostDraft.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
					async () =>
					{
						await lostReconciler.PublishAsync(
							lostDraft,
							ChronicleC2TestHelpers.RequestLostReply
						);
					}
				);
				Assert.True(lostReconciler.IsPaused);
			}

			ChroniclePublicationReconciler lostRecovery = new ChroniclePublicationReconciler(
				lostLog,
				piedPiper,
				ChronicleC2TestHelpers.RequestsId
			);
			lostRecovery.MarkPending(ChronicleC2TestHelpers.RequestLostReply);
			ChronicleReconciliationResult lostResult =
				await lostRecovery.RecoverAndReconcileAsync();
			Assert.True(lostResult.Committed);
			Assert.Equal(
				1,
				await lostRecovery.CountCommittedOccurrencesAsync(
					ChronicleC2TestHelpers.RequestLostReply
				)
			);

			await using(Chronicle lostReopened = await Chronicle.OpenWriterAsync(
				lostLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				lostRecovery.AttachWriter(lostReopened);
				ChronicleBookmark? committed;
				Assert.True(
					lostRecovery.TryGetCommitted(
						ChronicleC2TestHelpers.RequestLostReply,
						out committed
					)
				);
				Assert.NotNull(committed);
				ChronicleDraft dependent = lostReopened.CreateDraft();
				lostRecovery.ScribbleRequest(
					dependent,
					ChronicleC2TestHelpers.RequestDependent
				);
				dependent.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Joey"));
				await lostRecovery.PublishAsync(
					dependent,
					ChronicleC2TestHelpers.RequestDependent
				);
				Assert.Equal(
					1,
					await lostRecovery.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);
			}
		}
		#endregion

		#region A5
		[Fact]
		public async Task A5_SwappedWriterTokenAndStaleOffsetAreRejectedWithoutMutatingHistory()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId,
				ChronicleTestHelpers.WriterTokenA()
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.WriterTokenA(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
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
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				await Assert.ThrowsAsync<LogStaleSessionException>(
					async () =>
					{
						await draft.PublishAsync();
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}

			ILog staleLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.SecondaryLogId,
				ChronicleTestHelpers.WriterTokenA()
			);
			await using(Chronicle staleChronicle = await Chronicle.CreateAsync(
				staleLog,
				piedPiper,
				ChronicleTestHelpers.WriterTokenA(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
			}

			long staleTail = await staleLog.GetCommittedBitLengthAsync();
			await using(ILogWriter writer = await staleLog.OpenWriterAsync(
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

			Assert.Equal(staleTail, await staleLog.GetCommittedBitLengthAsync());
		}
		#endregion

		#region A6
		[Fact]
		public async Task A6_ProjectionInterruptAndCompetingWorkerCommitOneSetOfEffects()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				ChronicleDraft first = chronicle.CreateDraft();
				first.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(11));
				await first.PublishAsync();
				ChronicleDraft second = chronicle.CreateDraft();
				second.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.CrowdId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(22));
				await second.PublishAsync();

				InMemoryChronicleProjectionStore<CountingProjectionState> store =
					new InMemoryChronicleProjectionStore<CountingProjectionState>(
						new CountingProjectionState(),
						CountingProjectionState.Clone
					);
				ControllableProjectionHook beforeHook = new ControllableProjectionHook();
				beforeHook.FailBeforeCommit();
				ChronicleProjectionCoordinator<CountingProjectionState> interruptedBefore =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						chronicle,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						beforeHook
					);
				await Assert.ThrowsAsync<InvalidOperationException>(
					async () =>
					{
						await interruptedBefore.CatchUpAsync(null);
					}
				);
				Assert.Null(store.GetCommittedBookmark());
				Assert.Equal(0, store.GetCommittedState().AppliedTransactions);

				ControllableProjectionHook afterHook = new ControllableProjectionHook();
				afterHook.FailAfterCommit();
				ChronicleProjectionCoordinator<CountingProjectionState> interruptedAfter =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						chronicle,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						afterHook
					);
				await Assert.ThrowsAsync<InvalidOperationException>(
					async () =>
					{
						await interruptedAfter.CatchUpAsync(null);
					}
				);
				Assert.NotNull(store.GetCommittedBookmark());
				int committedCount = store.GetCommittedState().AppliedTransactions;
				Assert.True(committedCount >= 3);

				await using(IStoryteller<MutablePayload> readerAhead =
					await chronicle.GetStorytellerAsync<MutablePayload>(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.MutablePayloadSchemaId
					))
				{
					Assert.Equal(11, (await readerAhead.TellAsync()).Value);
				}

				ChronicleProjectionCoordinator<CountingProjectionState> resume =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						chronicle,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						null
					);
				await resume.CatchUpAsync(null);
				Assert.Equal(committedCount, store.GetCommittedState().AppliedTransactions);

				InMemoryChronicleProjectionStore<CountingProjectionState> competingStore =
					new InMemoryChronicleProjectionStore<CountingProjectionState>(
						new CountingProjectionState(),
						CountingProjectionState.Clone
					);
				ChronicleProjectionCoordinator<CountingProjectionState> workerA =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						chronicle,
						competingStore,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						null
					);
				await workerA.CatchUpAsync(null);
				int winnerCount = competingStore.GetCommittedState().AppliedTransactions;
				ChronicleBookmark? winnerBookmark = competingStore.GetCommittedBookmark();

				CountingProjectionState staleWorking = CountingProjectionState.Clone(
					new CountingProjectionState()
				);
				staleWorking.AppliedTransactions = 99;
				bool swapped = competingStore.TryCommit(
					null,
					winnerBookmark!,
					staleWorking
				);
				Assert.False(swapped);
				Assert.Equal(winnerCount, competingStore.GetCommittedState().AppliedTransactions);
				Assert.True(competingStore.GetCommittedBookmark()!.Equals(winnerBookmark));
			}
		}
		#endregion
	}
}
