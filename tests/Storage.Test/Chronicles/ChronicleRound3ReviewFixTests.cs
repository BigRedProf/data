using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System.Threading.Tasks;
using Xunit;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleRound3ReviewFixTests
	{
		#region managed copies
		[Fact]
		public async Task UninspectedOnlineCopyKeepsCompleteRemovalFalse()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			MemoryVaultProvider evaluatedProvider = new MemoryVaultProvider();
			VaultStore evaluatedVault = new VaultStore(evaluatedProvider);
			MemoryVaultProvider otherProvider = new MemoryVaultProvider();
			VaultStore otherVault = new VaultStore(otherProvider);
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
					evaluatedVault,
					pending
				);
				MediaVerifiedEvidence evidence = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.RussellResourceId,
					photo,
					"copy-uninspected"
				);
				await recorder.RecordAsync(evidence, null);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy-final",
					"remove the final claim"
				);
				evaluatedVault.Destroy(evidence.ContentId);
				otherVault.Deposit(photo, evidence.ContentId);
				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();

				MediaPreservationReport uninspected =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						evaluatedVault,
						bookmarkB,
						bookmarkD,
						true,
						new MediaManagedCopy[]
						{
							new MediaManagedCopy(
								ChronicleC2TestHelpers.CopyOnlineId,
								true,
								"online-uninspected"
							)
						},
						pending
					);
				Assert.False(uninspected.CompleteRemovalClaimed);
				Assert.Single(uninspected.UnresolvedCopies);
				Assert.True(
					uninspected.Findings[0].Diagnosis == MediaContentDiagnosis.UnresolvedCopy
					|| uninspected.Findings[0].Diagnosis
						== MediaContentDiagnosis.OutstandingRemovalObligation
				);

				MediaPreservationReport stillHeld =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						evaluatedVault,
						bookmarkB,
						bookmarkD,
						true,
						new MediaManagedCopy[]
						{
							new MediaManagedCopy(
								ChronicleC2TestHelpers.CopyOnlineId,
								true,
								"online-holds-code",
								otherVault
							)
						},
						pending
					);
				Assert.False(stillHeld.CompleteRemovalClaimed);
				Assert.Equal(
					MediaContentDiagnosis.OutstandingRemovalObligation,
					stillHeld.Findings[0].Diagnosis
				);

				otherVault.Destroy(evidence.ContentId);
				MediaPreservationReport verifiedAbsent =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						evaluatedVault,
						bookmarkB,
						bookmarkD,
						true,
						new MediaManagedCopy[]
						{
							new MediaManagedCopy(
								ChronicleC2TestHelpers.CopyOnlineId,
								true,
								"online-verified",
								evaluatedVault
							),
							new MediaManagedCopy(
								ChronicleC2TestHelpers.CopyOfflineId,
								true,
								"second-verified",
								otherVault
							)
						},
						pending
					);
				Assert.Equal(
					MediaContentDiagnosis.IntentionallyDestroyed,
					verifiedAbsent.Findings[0].Diagnosis
				);
				Assert.True(verifiedAbsent.CompleteRemovalClaimed);
				Assert.Empty(verifiedAbsent.UnresolvedCopies);
			}
		}
		#endregion

		#region pending deposits
		[Fact]
		public async Task PendingDepositSurvivesUnclaimedDestinationCleanupAndCanRecord()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			MemoryVaultProvider sourceProvider = new MemoryVaultProvider();
			VaultStore source = new VaultStore(sourceProvider);
			MemoryVaultProvider destinationProvider = new MemoryVaultProvider();
			VaultStore destination = new VaultStore(destinationProvider);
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
					source,
					pending
				);
				MediaVerifiedEvidence russell = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.RussellResourceId,
					photo,
					"resource-a"
				);
				await recorder.RecordAsync(russell, null);
				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"destroy-a",
					"remove the final claim"
				);

				MediaDepositHelper.DepositAndVerify(
					destination,
					pending,
					ChronicleC2TestHelpers.JoeyResourceId,
					photo,
					"resource-b-pending"
				);
				Assert.True(pending.Protects(russell.ContentId));
				Assert.True(destination.Exists(russell.ContentId));

				MediaTransferCoordinator transfer = new MediaTransferCoordinator();
				MediaClaimLedger destroyed = recorder.GetLedger();
				Assert.False(
					transfer.ReconcileUnclaimedDestination(
						destination,
						russell.ContentId,
						destroyed,
						pending
					)
				);
				Assert.True(destination.Exists(russell.ContentId));

				Assert.Equal(
					MediaTransferOutcome.Copied,
					transfer.Copy(
						source,
						destination,
						russell.ContentId,
						destroyed,
						pending
					)
				);
				Assert.True(destination.Exists(russell.ContentId));

				MediaVerifiedEvidence joey = new MediaVerifiedEvidence(
					ChronicleC2TestHelpers.JoeyResourceId,
					russell.ContentId,
					photo.Length,
					"resource-b-pending"
				);
				MediaRecordingCoordinator destinationRecorder =
					new MediaRecordingCoordinator(
						chronicle,
						destination,
						pending
					);
				await destinationRecorder.RecordAsync(joey, null);
				Assert.Equal(1, destinationRecorder.GetLedger().CountClaims(russell.ContentId));
				Assert.Equal(
					photo,
					destination.Retrieve(russell.ContentId)
				);
			}
		}
		#endregion
	}
}
