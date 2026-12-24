using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System.Threading.Tasks;
using Xunit;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleRound2ReviewFixTests
	{
		#region preservation
		[Fact]
		public async Task DestroyedBeforeBStillChecksVaultBeforeCertifyingCompleteRemoval()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			VaultStore vault = new VaultStore(vaultProvider);
			Code photo = ChronicleC2TestHelpers.PhotoX();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				MediaPendingWork pending = new MediaPendingWork();
				MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(
					chronicle,
					vault,
					pending
				);
				MediaVerifiedEvidence evidence = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.RussellResourceId,
					photo,
					"destroyed-before-b"
				);
				await recorder.RecordAsync(evidence, null);
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy-before-b",
					"remove the final claim"
				);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				Assert.True(vault.Exists(evidence.ContentId));

				MediaPreservationReport report = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkB,
					true,
					new MediaManagedCopy[]
					{
						new MediaManagedCopy(
							ChronicleC2TestHelpers.CopyOnlineId,
							true,
							"online",
							vault
						)
					},
					pending
				);
				Assert.Single(report.Findings);
				Assert.Equal(
					ChronicleC2TestHelpers.RussellResourceId,
					report.Findings[0].ResourceId
				);
				Assert.Equal(
					MediaContentDiagnosis.OutstandingRemovalObligation,
					report.Findings[0].Diagnosis
				);
				Assert.True(report.Findings[0].HonorRemoval);
				Assert.False(report.CompleteRemovalClaimed);
				Assert.False(
					MediaPreservationEvaluator.MayExpose(
						report,
						ChronicleC2TestHelpers.RussellResourceId
					)
				);
			}
		}
		#endregion

		#region projection checkpoints
		[Fact]
		public async Task ForeignChronicleCheckpointIsRejectedWithoutMixingState()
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
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle first = await Chronicle.CreateAsync(
				firstLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			await using(Chronicle second = await Chronicle.CreateAsync(
				secondLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				ChronicleDraft draft = first.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(11));
				await draft.PublishAsync();

				InMemoryChronicleProjectionStore<CountingProjectionState> store =
					new InMemoryChronicleProjectionStore<CountingProjectionState>(
						new CountingProjectionState(),
						CountingProjectionState.Clone
					);
				ChronicleProjectionCoordinator<CountingProjectionState> firstCoordinator =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						first,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						null
					);
				await firstCoordinator.CatchUpAsync(null);
				ChronicleBookmark? committed = store.GetCommittedBookmark();
				int applied = store.GetCommittedState().AppliedTransactions;
				Assert.NotNull(committed);
				Assert.True(applied > 0);

				ChronicleProjectionCoordinator<CountingProjectionState> secondCoordinator =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						second,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						null
					);
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await secondCoordinator.CatchUpAsync(null);
					}
				);
				Assert.True(store.GetCommittedBookmark()!.Equals(committed));
				Assert.Equal(applied, store.GetCommittedState().AppliedTransactions);
			}
		}

		[Fact]
		public async Task NonBoundaryCheckpointOffsetIsRejected()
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
				long genesisLength = await log.GetCommittedBitLengthAsync();
				Assert.True(genesisLength > 1);
				LogBookmark inside = await log.Integrity.GetBookmarkAsync(1);
				ChronicleBookmark nonBoundary = new ChronicleBookmark(
					log.Definition.LogId,
					inside
				);

				InMemoryChronicleProjectionStore<CountingProjectionState> store =
					new InMemoryChronicleProjectionStore<CountingProjectionState>(
						new CountingProjectionState(),
						CountingProjectionState.Clone
					);
				Assert.True(
					store.TryCommit(
						null,
						nonBoundary,
						new CountingProjectionState()
					)
				);

				ChronicleProjectionCoordinator<CountingProjectionState> coordinator =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						chronicle,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						null
					);
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await coordinator.CatchUpAsync(null);
					}
				);
				Assert.True(store.GetCommittedBookmark()!.Equals(nonBoundary));
				Assert.Equal(0, store.GetCommittedState().AppliedTransactions);
			}
		}

		[Fact]
		public async Task ForeignOrNonBoundaryTargetBookmarkIsRejected()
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
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();

			await using(Chronicle first = await Chronicle.CreateAsync(
				firstLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			await using(Chronicle second = await Chronicle.CreateAsync(
				secondLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleC2TestHelpers.RehearsalDefinitions()
			))
			{
				InMemoryChronicleProjectionStore<CountingProjectionState> store =
					new InMemoryChronicleProjectionStore<CountingProjectionState>(
						new CountingProjectionState(),
						CountingProjectionState.Clone
					);
				ChronicleProjectionCoordinator<CountingProjectionState> coordinator =
					new ChronicleProjectionCoordinator<CountingProjectionState>(
						first,
						store,
						CountingProjectionState.Clone,
						CountingProjectionState.Apply,
						null
					);

				ChronicleBookmark foreignTarget = await second.GetTailBookmarkAsync();
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await coordinator.CatchUpAsync(foreignTarget);
					}
				);
				Assert.Null(store.GetCommittedBookmark());
				Assert.Equal(0, store.GetCommittedState().AppliedTransactions);

				LogBookmark inside = await firstLog.Integrity.GetBookmarkAsync(1);
				ChronicleBookmark nonBoundaryTarget = new ChronicleBookmark(
					firstLog.Definition.LogId,
					inside
				);
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await coordinator.CatchUpAsync(nonBoundaryTarget);
					}
				);
				Assert.Null(store.GetCommittedBookmark());
				Assert.Equal(0, store.GetCommittedState().AppliedTransactions);
			}
		}
		#endregion
	}
}
