using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleMediaReviewFixTests
	{
		#region complete removal
		[Fact]
		public async Task DestroyedCodeStillPresentReportsOutstandingRemovalAndIncompleteRemoval()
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
					"present-after-destroy"
				);
				await recorder.RecordAsync(evidence, null);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy-final",
					"remove the final claim"
				);
				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();
				Assert.True(vault.Exists(evidence.ContentId));

				MediaPreservationReport report = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkD,
					true,
					OnlineCopies(vault),
					pending
				);
				Assert.Single(report.Findings);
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

		[Fact]
		public async Task DestroyedCodeVerifiedAbsentReportsIntentionalRemovalAndCompleteRemoval()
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
					"absent-after-destroy"
				);
				await recorder.RecordAsync(evidence, null);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy-final",
					"remove the final claim"
				);
				vault.Destroy(evidence.ContentId);
				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();
				Assert.False(vault.Exists(evidence.ContentId));
				Assert.False(MediaCatalogScanner.RequiresPendingReconciliation(pending));

				MediaPreservationReport report = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkD,
					true,
					OnlineCopies(vault),
					pending
				);
				Assert.Single(report.Findings);
				Assert.Equal(
					MediaContentDiagnosis.IntentionallyDestroyed,
					report.Findings[0].Diagnosis
				);
				Assert.True(report.Findings[0].HonorRemoval);
				Assert.True(report.CompleteRemovalClaimed);
				Assert.Empty(report.UnresolvedCopies);
			}
		}
		#endregion

		#region destruction boundary
		[Fact]
		public async Task ConcurrentDestroyAfterBoundaryCaptureKeepsReportAlignedWithD()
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
					"boundary-race"
				);
				await recorder.RecordAsync(evidence, null);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				ChronicleBookmark tailBeforeDestroy = bookmarkB;

				ControllablePreservationHook hook = new ControllablePreservationHook();
				Task<MediaPreservationReport> evaluateTask = MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					null,
					true,
					OnlineCopies(),
					pending,
					hook
				).AsTask();
				await hook.WaitUntilReachedAsync();

				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy-during-evaluate",
					"remove the final claim"
				);
				ChronicleBookmark tailAfterDestroy = await chronicle.GetTailBookmarkAsync();
				Assert.True(tailAfterDestroy.BitOffset > tailBeforeDestroy.BitOffset);

				hook.Release();
				MediaPreservationReport report = await evaluateTask;
				Assert.Equal(bookmarkB.BitOffset, report.HistoryBookmark.BitOffset);
				Assert.Equal(tailBeforeDestroy.BitOffset, report.DestructionBookmark!.BitOffset);
				Assert.True(report.DestructionBookmark.BitOffset < tailAfterDestroy.BitOffset);
				Assert.Single(report.Findings);
				Assert.False(report.Findings[0].HonorRemoval);
				Assert.Equal(
					MediaContentDiagnosis.RetainedPresent,
					report.Findings[0].Diagnosis
				);

				MediaPreservationReport afterDestroy =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						null,
						true,
						OnlineCopies(),
						pending
					);
				Assert.Equal(tailAfterDestroy.BitOffset, afterDestroy.DestructionBookmark!.BitOffset);
				Assert.True(afterDestroy.Findings[0].HonorRemoval);
				Assert.False(
					MediaPreservationEvaluator.MayExpose(
						afterDestroy,
						ChronicleC2TestHelpers.RussellResourceId
					)
				);
			}
		}

		[Fact]
		public async Task DestructionBoundaryOrderingIsValidatedAgainstHistoryBoundary()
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
					"ordering"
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

				MediaPreservationReport equal = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkB,
					true,
					OnlineCopies(),
					pending
				);
				Assert.Equal(bookmarkB.BitOffset, equal.DestructionBookmark!.BitOffset);
				Assert.False(equal.Findings[0].HonorRemoval);
				Assert.True(
					MediaPreservationEvaluator.MayExpose(
						equal,
						ChronicleC2TestHelpers.RussellResourceId
					)
				);

				MediaPreservationReport later = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkD,
					true,
					OnlineCopies(),
					pending
				);
				Assert.Equal(bookmarkD.BitOffset, later.DestructionBookmark!.BitOffset);
				Assert.True(later.Findings[0].HonorRemoval);
				Assert.False(
					MediaPreservationEvaluator.MayExpose(
						later,
						ChronicleC2TestHelpers.RussellResourceId
					)
				);

				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await MediaPreservationEvaluator.EvaluateAsync(
							chronicle,
							vault,
							bookmarkD,
							bookmarkB,
							true,
							OnlineCopies(),
							pending
						);
					}
				);
			}
		}
		#endregion

		#region planned length
		[Fact]
		public async Task PlanWithKnownLengthAndNoContentIdentityRoundTripsAndRejectsMismatchedRecord()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			ChronicleHistory.EnsurePackRats(piedPiper);
			PackRat<MediaResourceRecord> packRat =
				piedPiper.GetPackRat<MediaResourceRecord>(
					ChronicleConstants.MediaResourceRecordSchemaId
				);

			MediaResourceRecord planned = MediaResourceRecord.Plan(
				ChronicleC2TestHelpers.RussellResourceId,
				null,
				7,
				null,
				"known-length"
			);
			Code packed = ChronicleBitCodec.PackModel(packRat, planned);
			MediaResourceRecord unpacked = ChronicleBitCodec.UnpackModel(packRat, packed);
			Assert.Equal(MediaLifecycleKind.Plan, unpacked.Kind);
			Assert.Null(unpacked.ContentId);
			Assert.Equal(7, unpacked.BitLength);

			MediaClaimLedger ledger = new MediaClaimLedger();
			ledger.Apply(unpacked);
			MediaResourceState plannedState = ledger.GetRequiredResource(
				ChronicleC2TestHelpers.RussellResourceId
			);
			Assert.Equal(7, plannedState.BitLength);
			Assert.Null(plannedState.ContentId);

			Code photo = ChronicleC2TestHelpers.PhotoX();
			Multihash photoId = Multihash.FromCode(photo, MultihashAlgorithm.Sha256);
			Assert.Throws<ChronicleMediaException>(
				() =>
				{
					ledger.Apply(
						MediaResourceRecord.Record(
							ChronicleC2TestHelpers.RussellResourceId,
							photoId,
							8,
							null,
							null
						)
					);
				}
			);

			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			VaultStore vault = new VaultStore(vaultProvider);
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
				await recorder.PlanAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					7,
					null,
					"known-length"
				);
			}

			await using(Chronicle reopened = await Chronicle.OpenAsync(log, piedPiper))
			{
				MediaClaimLedger replayed = reopened.GetMediaLedger();
				MediaResourceState replayedPlan = replayed.GetRequiredResource(
					ChronicleC2TestHelpers.RussellResourceId
				);
				Assert.Null(replayedPlan.ContentId);
				Assert.Equal(7, replayedPlan.BitLength);
				Assert.Throws<ChronicleMediaException>(
					() =>
					{
						replayed.Apply(
							MediaResourceRecord.Record(
								ChronicleC2TestHelpers.RussellResourceId,
								photoId,
								8,
								null,
								null
							)
						);
					}
				);
			}
		}
		#endregion

		#region private methods
		private static MediaManagedCopy[] OnlineCopies()
		{
			return OnlineCopies(null);
		}

		private static MediaManagedCopy[] OnlineCopies(VaultStore? vault)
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

	internal sealed class ControllablePreservationHook : IMediaPreservationHook
	{
		#region fields
		private readonly TaskCompletionSource<bool> _reached;
		private readonly TaskCompletionSource<bool> _release;
		#endregion

		#region constructors
		public ControllablePreservationHook()
		{
			_reached = new TaskCompletionSource<bool>(
				TaskCreationOptions.RunContinuationsAsynchronously
			);
			_release = new TaskCompletionSource<bool>(
				TaskCreationOptions.RunContinuationsAsynchronously
			);
		}
		#endregion

		#region methods
		public Task WaitUntilReachedAsync()
		{
			return _reached.Task;
		}

		public void Release()
		{
			_release.TrySetResult(true);
		}
		#endregion

		#region IMediaPreservationHook methods
		public async ValueTask AfterBoundariesCapturedAsync(
			ChronicleBookmark historyBookmark,
			ChronicleBookmark destructionBookmark,
			CancellationToken cancellationToken
		)
		{
			_reached.TrySetResult(true);
			using(cancellationToken.Register(() => _release.TrySetCanceled(cancellationToken)))
			{
				await _release.Task.ConfigureAwait(false);
			}
		}
		#endregion
	}
}
