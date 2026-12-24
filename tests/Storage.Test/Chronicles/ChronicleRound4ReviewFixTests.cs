using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System.Threading.Tasks;
using Xunit;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleRound4ReviewFixTests
	{
		#region publication deduplication
		[Fact]
		public async Task ConcurrentPublishWithSameRequestIdCommitsOnceAndReturnsTheSameBookmark()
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

				ChronicleDraft second = chronicle.CreateDraft();
				reconciler.ScribbleRequest(second, ChronicleC2TestHelpers.RequestLostReply);
				second.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));

				hook.ArmPause(LogFaultPoint.BeforeAppend);
				Task<ChronicleBookmark> firstPublish = reconciler.PublishAsync(
					first,
					ChronicleC2TestHelpers.RequestLostReply
				).AsTask();
				await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

				Task<ChronicleBookmark> secondPublish = reconciler.PublishAsync(
					second,
					ChronicleC2TestHelpers.RequestLostReply
				).AsTask();
				Assert.False(secondPublish.IsCompleted);

				hook.Release(LogFaultPoint.BeforeAppend);
				ChronicleBookmark firstBookmark = await firstPublish;
				ChronicleBookmark secondBookmark = await secondPublish;
				Assert.True(firstBookmark.Equals(secondBookmark));
				Assert.Equal(
					1,
					await reconciler.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);
			}
		}
		#endregion

		#region boundary checksums
		[Fact]
		public async Task TamperedHistoryAndDestructionChecksumsAreRejected()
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
					"checksum"
				);
				await recorder.RecordAsync(evidence, null);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy",
					"remove the final claim"
				);
				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();

				ChronicleBookmark tamperedB = TamperChecksum(bookmarkB);
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await MediaPreservationEvaluator.EvaluateAsync(
							chronicle,
							vault,
							tamperedB,
							bookmarkD,
							true,
							VerifiedCopies(vault),
							pending
						);
					}
				);

				ChronicleBookmark tamperedD = TamperChecksum(bookmarkD);
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await MediaPreservationEvaluator.EvaluateAsync(
							chronicle,
							vault,
							bookmarkB,
							tamperedD,
							true,
							VerifiedCopies(vault),
							pending
						);
					}
				);
			}
		}
		#endregion

		#region shared code claims
		[Fact]
		public async Task SharedCodeRetainedByLiveResourceDoesNotBlockCompleteRemoval()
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
				MediaVerifiedEvidence russell = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.RussellResourceId,
					photo,
					"russell"
				);
				await recorder.RecordAsync(russell, null);
				await recorder.CreateAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					null
				);
				MediaVerifiedEvidence joey = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.JoeyResourceId,
					photo,
					"joey"
				);
				await recorder.RecordAsync(joey, null);
				await recorder.CreateAsync(
					ChronicleC2TestHelpers.JoeyResourceId,
					null,
					null
				);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.JoeyResourceId,
					null,
					"destroy-joey",
					"remove Joey claim; Russell still retains the Code"
				);
				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();
				Assert.True(vault.Exists(russell.ContentId));

				MediaPreservationReport report = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkD,
					true,
					VerifiedCopies(vault),
					pending
				);

				MediaResourceFinding? joeyFinding = null;
				MediaResourceFinding? russellFinding = null;
				for(int i = 0; i < report.Findings.Count; ++i)
				{
					if(report.Findings[i].ResourceId == ChronicleC2TestHelpers.JoeyResourceId)
						joeyFinding = report.Findings[i];
					if(report.Findings[i].ResourceId == ChronicleC2TestHelpers.RussellResourceId)
						russellFinding = report.Findings[i];
				}

				Assert.NotNull(joeyFinding);
				Assert.NotNull(russellFinding);
				Assert.True(joeyFinding!.HonorRemoval);
				Assert.Equal(MediaContentDiagnosis.RetainedPresent, joeyFinding.Diagnosis);
				Assert.False(russellFinding!.HonorRemoval);
				Assert.Equal(MediaContentDiagnosis.RetainedPresent, russellFinding.Diagnosis);
				Assert.False(
					MediaPreservationEvaluator.MayExpose(
						report,
						ChronicleC2TestHelpers.JoeyResourceId
					)
				);
				Assert.True(
					MediaPreservationEvaluator.MayExpose(
						report,
						ChronicleC2TestHelpers.RussellResourceId
					)
				);

				// CompleteRemovalClaimed is true because every unshared removal
				// obligation is met. The shared Code remains only because Russell
				// still holds a live claim, which is intentional retention.
				Assert.True(report.CompleteRemovalClaimed);
				Assert.Empty(report.UnresolvedCopies);
			}
		}
		#endregion

		#region private methods
		private static ChronicleBookmark TamperChecksum(ChronicleBookmark bookmark)
		{
			Multihash tampered = Multihash.FromBytes(
				new byte[] { 0x01, 0x02, 0x03, 0x04 },
				MultihashAlgorithm.Sha256
			);
			LogBookmark logBookmark = new LogBookmark(
				bookmark.ChronicleLogId,
				bookmark.BitOffset,
				tampered
			);
			return new ChronicleBookmark(bookmark.ChronicleLogId, logBookmark);
		}

		private static MediaManagedCopy[] VerifiedCopies(VaultStore vault)
		{
			return new MediaManagedCopy[]
			{
				new MediaManagedCopy(
					ChronicleC2TestHelpers.CopyOnlineId,
					true,
					"online",
					vault
				)
			};
		}
		#endregion
	}
}
