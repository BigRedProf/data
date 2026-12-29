using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using BigRedProf.Data.StorageTest;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleMediaLifecycleTests
	{
		#region shared photo lifecycle
		[Fact]
		public async Task MemoryVaultSharedPhotoLifecycleHonorsClaimsPendingWorkAndDestruction()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			VaultStore vault = new VaultStore(provider);
			await RunSharedPhotoLifecycleAsync(vault, provider, null);
		}

		[Fact]
		public async Task DiskVaultSharedPhotoLifecycleHonorsClaimsPendingWorkAndDestruction()
		{
			string root = ChronicleC2TestHelpers.CreateDiskVaultRoot("shared-photo");
			try
			{
				DiskVaultProvider provider = new DiskVaultProvider(root);
				VaultStore vault = new VaultStore(provider);
				await RunSharedPhotoLifecycleAsync(vault, null, provider);
			}
			finally
			{
				ChronicleC2TestHelpers.DeleteDiskVaultRoot(root);
			}
		}

		[Fact]
		public async Task MemoryVaultDiagnosesMissingDamagedUnavailableAndDestroyedContent()
		{
			MemoryVaultProvider provider = new MemoryVaultProvider();
			VaultStore vault = new VaultStore(provider);
			await RunDiagnosisCasesAsync(vault, provider, null);
		}

		[Fact]
		public async Task DiskVaultDiagnosesMissingDamagedUnavailableAndDestroyedContent()
		{
			string root = ChronicleC2TestHelpers.CreateDiskVaultRoot("diagnosis");
			try
			{
				DiskVaultProvider provider = new DiskVaultProvider(root);
				VaultStore vault = new VaultStore(provider);
				await RunDiagnosisCasesAsync(vault, null, provider);
			}
			finally
			{
				ChronicleC2TestHelpers.DeleteDiskVaultRoot(root);
			}
		}

		[Fact]
		public async Task NonByteAlignedSyntheticMediaRoundTripsThroughVaultAndHistory()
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
			Assert.NotEqual(0, photo.Length % 8);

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
					"non-byte-aligned"
				);
				Assert.Equal(photo.Length, evidence.BitLength);
				await recorder.RecordAsync(evidence, null);
				await recorder.CreateAsync(
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					null
				);
				Code retrieved = recorder.RetrieveClaimed(
					ChronicleC2TestHelpers.RussellResourceId
				);
				Assert.Equal(photo, retrieved);
				Assert.Equal(photo.Length, retrieved.Length);
			}

			string root = ChronicleC2TestHelpers.CreateDiskVaultRoot("nonaligned");
			try
			{
				DiskVaultProvider diskProvider = new DiskVaultProvider(root);
				VaultStore diskVault = new VaultStore(diskProvider);
				Multihash id = diskVault.Deposit(photo);
				Assert.True(diskVault.Verify(id));
				Assert.Equal(photo, diskVault.Retrieve(id));
			}
			finally
			{
				ChronicleC2TestHelpers.DeleteDiskVaultRoot(root);
			}
		}
		#endregion

		#region private methods
		private static async Task RunSharedPhotoLifecycleAsync(
			VaultStore vault,
			MemoryVaultProvider? memoryProvider,
			DiskVaultProvider? diskProvider
		)
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			Code photo = ChronicleC2TestHelpers.PhotoX();
			Multihash photoId = Multihash.FromCode(photo, MultihashAlgorithm.Sha256);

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
					photoId,
					photo.Length,
					null,
					"plan-russell"
				);
				MediaClaimLedger afterPlan = recorder.GetLedger();
				Assert.Equal(0, afterPlan.CountClaims(photoId));
				Assert.False(
					afterPlan.GetRequiredResource(
						ChronicleC2TestHelpers.RussellResourceId
					).HasRetentionClaim
				);

				MediaVerifiedEvidence russellEvidence = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.RussellResourceId,
					photo,
					"deposit-russell"
				);
				Assert.True(MediaCatalogScanner.RequiresPendingReconciliation(pending));
				IReadOnlyList<MediaCatalogEntry> pendingScan = MediaCatalogScanner.Scan(
					vault,
					recorder.GetLedger(),
					pending
				);
				Assert.Single(pendingScan);
				Assert.Equal(
					MediaContentDiagnosis.PendingDeposit,
					pendingScan[0].Diagnosis
				);

				await recorder.RecordAsync(russellEvidence, null);
				Assert.False(MediaCatalogScanner.RequiresPendingReconciliation(pending));
				MediaClaimLedger afterRecord = recorder.GetLedger();
				Assert.Equal(1, afterRecord.CountClaims(photoId));
				Assert.False(
					afterRecord.GetRequiredResource(
						ChronicleC2TestHelpers.RussellResourceId
					).InOrdinaryUse
				);

				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();

				ChronicleDraft createDraft = chronicle.CreateDraft();
				createDraft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(7));
				recorder.ScribbleCreate(
					createDraft,
					ChronicleC2TestHelpers.RussellResourceId,
					null,
					"create-with-game"
				);
				await createDraft.PublishAsync();
				Assert.True(
					recorder.GetLedger().GetRequiredResource(
						ChronicleC2TestHelpers.RussellResourceId
					).InOrdinaryUse
				);

				MediaVerifiedEvidence joeyEvidence = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.JoeyResourceId,
					photo,
					"deposit-joey"
				);
				await recorder.RecordAsync(joeyEvidence, null);
				await recorder.CreateAsync(
					ChronicleC2TestHelpers.JoeyResourceId,
					null,
					null
				);
				Assert.Equal(2, recorder.GetLedger().CountClaims(photoId));

				await recorder.DeleteAsync(
					ChronicleC2TestHelpers.JoeyResourceId,
					null,
					null
				);
				MediaResourceState joeyDeleted = recorder.GetLedger().GetRequiredResource(
					ChronicleC2TestHelpers.JoeyResourceId
				);
				Assert.False(joeyDeleted.InOrdinaryUse);
				Assert.True(joeyDeleted.HasRetentionClaim);
				Assert.Equal(photo, recorder.RetrieveClaimed(ChronicleC2TestHelpers.JoeyResourceId));

				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.JoeyResourceId,
					null,
					"destroy-joey",
					"remove Joey claim; retain Code while Russell still claims it"
				);
				Assert.Equal(1, recorder.GetLedger().CountClaims(photoId));
				Assert.Equal(
					photo,
					recorder.RetrieveClaimed(ChronicleC2TestHelpers.RussellResourceId)
				);
				Assert.Throws<ChronicleMediaException>(
					() =>
					{
						recorder.RetrieveClaimed(ChronicleC2TestHelpers.JoeyResourceId);
					}
				);

				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();
				MediaManagedCopy[] copies = new MediaManagedCopy[]
				{
					new MediaManagedCopy(
						ChronicleC2TestHelpers.CopyOnlineId,
						true,
						"online",
						vault
					),
					new MediaManagedCopy(
						ChronicleC2TestHelpers.CopyOfflineId,
						false,
						"offline"
					)
				};
				MediaPreservationReport restoreReport =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						bookmarkD,
						true,
						copies,
						pending
					);
				Assert.Equal(bookmarkB.BitOffset, restoreReport.HistoryBookmark.BitOffset);
				Assert.Equal(bookmarkD.BitOffset, restoreReport.DestructionBookmark!.BitOffset);
				Assert.NotNull(restoreReport.DestructionEvidence);
				Assert.Single(restoreReport.UnresolvedCopies);
				Assert.False(restoreReport.CompleteRemovalClaimed);
				Assert.True(
					MediaPreservationEvaluator.MayExpose(
						restoreReport,
						ChronicleC2TestHelpers.RussellResourceId
					)
				);
				Assert.False(
					MediaPreservationEvaluator.MayExpose(
						restoreReport,
						ChronicleC2TestHelpers.JoeyResourceId
					)
				);

				vault.Destroy(photoId);
				MediaPreservationReport missingReport =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						bookmarkD,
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
				bool sawMissingRequired = false;
				for(int i = 0; i < missingReport.Findings.Count; ++i)
				{
					if(
						missingReport.Findings[i].ResourceId
						== ChronicleC2TestHelpers.RussellResourceId
					)
					{
						Assert.Equal(
							MediaContentDiagnosis.MissingRequired,
							missingReport.Findings[i].Diagnosis
						);
						sawMissingRequired = true;
					}
				}

				Assert.True(sawMissingRequired);

				MediaPreservationReport staleReport =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						bookmarkD,
						false,
						copies,
						pending
					);
				Assert.Equal(
					MediaContentDiagnosis.StaleOrUnknownDestructionEvidence,
					staleReport.Findings[0].Diagnosis
				);
			}

			await RunFinalClaimTransferAsync(
				vault,
				memoryProvider,
				diskProvider,
				photo,
				photoId
			);
		}

		private static async Task RunFinalClaimTransferAsync(
			VaultStore source,
			MemoryVaultProvider? memoryProvider,
			DiskVaultProvider? diskProvider,
			Code photo,
			Multihash photoId
		)
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.SecondaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			string? destinationRoot = null;
			VaultStore destination;
			if(diskProvider != null)
			{
				destinationRoot = ChronicleC2TestHelpers.CreateDiskVaultRoot("transfer-dest");
				destination = new VaultStore(new DiskVaultProvider(destinationRoot));
			}
			else
			{
				destination = new VaultStore(new MemoryVaultProvider());
			}

			try
			{
				if(!source.Exists(photoId))
					source.Deposit(photo, photoId);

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
					MediaVerifiedEvidence evidence = recorder.DepositAndVerify(
						ChronicleC2TestHelpers.RussellResourceId,
						photo,
						"final-claim"
					);
					await recorder.RecordAsync(evidence, null);
					await recorder.CreateAsync(
						ChronicleC2TestHelpers.RussellResourceId,
						null,
						null
					);

					MediaTransferCoordinator transfer = new MediaTransferCoordinator();
					MediaClaimLedger claimed = recorder.GetLedger();
					Assert.Equal(
						MediaTransferOutcome.Copied,
						transfer.Copy(source, destination, photoId, claimed)
					);
					Assert.True(destination.Exists(photoId));

					await recorder.DestroyAsync(
						ChronicleC2TestHelpers.RussellResourceId,
						null,
						"destroy-final",
						"remove the final claim"
					);
					source.Destroy(photoId);
					MediaClaimLedger destroyed = recorder.GetLedger();
					Assert.Equal(0, destroyed.CountClaims(photoId));
					Assert.True(
						transfer.ReconcileUnclaimedDestination(
							destination,
							photoId,
							destroyed
						)
					);
					Assert.False(destination.Exists(photoId));
					Assert.Equal(
						MediaContentDiagnosis.IntentionallyDestroyed,
						MediaTransferCoordinator.ClassifyMissingSource(destroyed, photoId)
					);

					MediaTransferCoordinator missingSource = new MediaTransferCoordinator();
					Assert.Equal(
						MediaTransferOutcome.SourceMissing,
						missingSource.Copy(source, destination, photoId, destroyed)
					);
					Assert.True(missingSource.SourceMissing);
					Assert.False(missingSource.UnexplainedMiss);

					MediaClaimLedger unexplained = new MediaClaimLedger();
					Assert.Equal(
						MediaContentDiagnosis.MissingRequired,
						MediaTransferCoordinator.ClassifyMissingSource(unexplained, photoId)
					);

					source.Deposit(photo, photoId);
					MediaVerifiedEvidence joeyEvidence = recorder.DepositAndVerify(
						ChronicleC2TestHelpers.JoeyResourceId,
						photo,
						"late-transfer"
					);
					await recorder.RecordAsync(joeyEvidence, null);
					await recorder.CreateAsync(
						ChronicleC2TestHelpers.JoeyResourceId,
						null,
						null
					);
					VaultTestHook hook = new VaultTestHook();
					hook.PauseAt(VaultFaultPoint.DepositBeforePublication);
					VaultStore pausedDestination;
					string? pausedRoot = null;
					if(diskProvider != null)
					{
						pausedRoot = ChronicleC2TestHelpers.CreateDiskVaultRoot("late-dest");
						pausedDestination = new VaultStore(
							new DiskVaultProvider(pausedRoot, hook)
						);
					}
					else
					{
						pausedDestination = new VaultStore(new MemoryVaultProvider(hook));
					}

					try
					{
						MediaClaimLedger stillClaimed = recorder.GetLedger();
						Task<MediaTransferOutcome> lateCopy = Task.Run(
							() =>
							{
								MediaTransferCoordinator lateTransfer =
									new MediaTransferCoordinator();
								return lateTransfer.Copy(
									source,
									pausedDestination,
									photoId,
									stillClaimed
								);
							}
						);
						hook.WaitUntilReached(VaultFaultPoint.DepositBeforePublication);
						await recorder.DestroyAsync(
							ChronicleC2TestHelpers.JoeyResourceId,
							null,
							"destroy-during-transfer",
							"remove the final claim during transfer"
						);
						hook.Release(VaultFaultPoint.DepositBeforePublication);
						MediaTransferOutcome lateOutcome = await lateCopy;
						Assert.Equal(MediaTransferOutcome.Copied, lateOutcome);
						Assert.True(pausedDestination.Exists(photoId));
						MediaClaimLedger destroyedDuringTransfer = recorder.GetLedger();
						MediaTransferCoordinator reconcileLate = new MediaTransferCoordinator();
						Assert.True(
							reconcileLate.ReconcileUnclaimedDestination(
								pausedDestination,
								photoId,
								destroyedDuringTransfer
							)
						);
						Assert.False(pausedDestination.Exists(photoId));
					}
					finally
					{
						if(pausedRoot != null)
							ChronicleC2TestHelpers.DeleteDiskVaultRoot(pausedRoot);
					}
				}
			}
			finally
			{
				if(destinationRoot != null)
					ChronicleC2TestHelpers.DeleteDiskVaultRoot(destinationRoot);
			}

			_ = memoryProvider;
		}

		private static async Task RunDiagnosisCasesAsync(
			VaultStore vault,
			MemoryVaultProvider? memoryProvider,
			DiskVaultProvider? diskProvider
		)
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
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
					"diagnose"
				);
				await recorder.RecordAsync(evidence, null);
				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				MediaManagedCopy[] online = new MediaManagedCopy[]
				{
					new MediaManagedCopy(
						ChronicleC2TestHelpers.CopyOnlineId,
						true,
						"online"
					)
				};

				MediaPreservationReport present =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						bookmarkB,
						true,
						online,
						pending
					);
				Assert.Equal(
					MediaContentDiagnosis.RetainedPresent,
					present.Findings[0].Diagnosis
				);

				if(memoryProvider != null)
				{
					memoryProvider.ReplaceStoredContent(
						evidence.ContentId,
						new byte[] { 0x00 },
						8
					);
				}
				else
				{
					diskProvider!.ReplaceStoredContent(
						evidence.ContentId,
						new byte[] { 0x00 },
						8
					);
				}

				MediaPreservationReport damaged =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						bookmarkB,
						true,
						online,
						pending
					);
				Assert.Equal(
					MediaContentDiagnosis.Damaged,
					damaged.Findings[0].Diagnosis
				);

				vault.Destroy(evidence.ContentId);
				vault.Deposit(photo, evidence.ContentId);
				if(memoryProvider != null)
					memoryProvider.SetUnavailable(true);
				else
					diskProvider!.SetUnavailable(true);

				MediaPreservationReport unavailable =
					await MediaPreservationEvaluator.EvaluateAsync(
						chronicle,
						vault,
						bookmarkB,
						bookmarkB,
						true,
						online,
						pending
					);
				Assert.Equal(
					MediaContentDiagnosis.VaultUnavailable,
					unavailable.Findings[0].Diagnosis
				);

				if(memoryProvider != null)
					memoryProvider.SetUnavailable(false);
				else
					diskProvider!.SetUnavailable(false);
			}
		}
		#endregion
	}
}
