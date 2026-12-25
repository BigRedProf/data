using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.KeepsakeConsumer.Test
{
	/// <summary>
	/// Issue #152 (Christmas Keepsake wave 1): proves, from an external consumer's position --
	/// restoring BigRedProf.Data.Storage and BigRedProf.Data.Core as PackageReferences from the
	/// local-only feed built by script/keepsake-wave1-proof.ps1, never a ProjectReference into
	/// src/Data.sln -- that a real disk Vault and Chronicle recover a keepsake's model, input,
	/// and texture bytes through a bookmark after a simulated process restart, and that resource
	/// identity, duplicate content, verify-before-commit, and an interrupted upload all behave as
	/// BigRedProf/digihouse#695 needs them to before Digihouse builds its own adapter on top.
	/// </summary>
	public class KeepsakeWave1Tests
	{
		#region constants
		private static readonly Guid LogId = new Guid("152c0000-0000-4000-8000-000000000001");
		private const long SegmentCapacityBits = 4096;

		private static readonly Guid ModelResourceId = new Guid("152c0000-0000-4000-8000-000000000011");
		private static readonly Guid InputResourceId = new Guid("152c0000-0000-4000-8000-000000000012");
		private static readonly Guid TextureOwnerAResourceId = new Guid("152c0000-0000-4000-8000-000000000013");
		private static readonly Guid TextureOwnerBResourceId = new Guid("152c0000-0000-4000-8000-000000000014");
		private static readonly Guid AbandonedUploadResourceId = new Guid("152c0000-0000-4000-8000-000000000015");
		#endregion

		#region test
		[Fact]
		public async Task ModelInputAndTextureBytesSurviveReplayAfterRestartAlongsideDedupeAndAnInterruptedUpload()
		{
			string logRoot = CreateDiskRoot("log");
			string vaultRoot = CreateDiskRoot("vault");
			try
			{
				Code writerToken = new Code(0);
				Code modelBytes = SyntheticBytes(0x3D, 256);
				Code inputBytes = SyntheticBytes(0x17, 512);
				Code textureBytes = SyntheticBytes(0x7E, 1024);
				Code abandonedBytes = SyntheticBytes(0xAB, 64);

				Multihash modelContentId;
				Multihash textureContentId;
				ChronicleBookmark tail;

				// ---- session 1: the keepsake is recorded ----------------------------------
				{
					DiskLogProvider logProvider = new DiskLogProvider(logRoot);
					ILog log = await logProvider.CreateLogAsync(
						new LogDefinition(LogId, SegmentCapacityBits, LogIntegrityProfile.CurrentVersion),
						writerToken
					);
					DiskVaultProvider vaultProvider = new DiskVaultProvider(vaultRoot);
					VaultStore vault = new VaultStore(vaultProvider);

					await using(Chronicle chronicle = await Chronicle.CreateAsync(log, CreatePiedPiper(), writerToken))
					{
						MediaPendingWork pending = new MediaPendingWork();
						MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(chronicle, vault, pending);

						// Verify bytes BEFORE committing any reference to them: DepositAndVerify
						// writes to the Vault and checks the SHA-256 identity and a fresh read
						// back, all before a single Chronicle record exists for the resource.
						MediaVerifiedEvidence modelEvidence = recorder.DepositAndVerify(ModelResourceId, modelBytes, "model");
						Assert.Equal(Multihash.FromCode(modelBytes, MultihashAlgorithm.Sha256), modelEvidence.ContentId);
						Assert.True(vault.Verify(modelEvidence.ContentId));
						Assert.Equal(0, recorder.GetLedger().CountClaims(modelEvidence.ContentId));
						await recorder.RecordAsync(modelEvidence, null);
						await recorder.CreateAsync(ModelResourceId, null, null);

						MediaVerifiedEvidence inputEvidence = recorder.DepositAndVerify(InputResourceId, inputBytes, "input");
						await recorder.RecordAsync(inputEvidence, null);
						await recorder.CreateAsync(InputResourceId, null, null);

						// Duplicate content, separate owners: two resource IDs depositing the
						// identical texture bytes share one Vault content address but keep
						// independent resource identities and independent retention claims.
						MediaVerifiedEvidence textureAEvidence = recorder.DepositAndVerify(TextureOwnerAResourceId, textureBytes, "texture-owner-a");
						await recorder.RecordAsync(textureAEvidence, null);
						await recorder.CreateAsync(TextureOwnerAResourceId, null, null);

						MediaVerifiedEvidence textureBEvidence = recorder.DepositAndVerify(TextureOwnerBResourceId, textureBytes, "texture-owner-b");
						Assert.Equal(textureAEvidence.ContentId, textureBEvidence.ContentId);
						await recorder.RecordAsync(textureBEvidence, null);
						await recorder.CreateAsync(TextureOwnerBResourceId, null, null);

						textureContentId = textureAEvidence.ContentId;
						Assert.Equal(2, recorder.GetLedger().CountClaims(textureContentId));
						Assert.NotEqual(
							(Multihash?)null,
							recorder.GetLedger().GetRequiredResource(TextureOwnerAResourceId).ContentId
						);

						// Destroying one owner's claim must not disturb the other owner's bytes --
						// resource identity, not shared content, is what retention tracks.
						await recorder.DestroyAsync(
							TextureOwnerBResourceId,
							null,
							"owner-b-done",
							"owner B released its copy of this keepsake texture"
						);
						Assert.Equal(1, recorder.GetLedger().CountClaims(textureContentId));
						Assert.Equal(textureBytes, recorder.RetrieveClaimed(TextureOwnerAResourceId));
						Assert.Throws<ChronicleMediaException>(() => recorder.RetrieveClaimed(TextureOwnerBResourceId));

						// Interrupted upload: deposit and verify, but the process ends (this
						// session scope closes) before RecordAsync ever commits a durable claim.
						MediaVerifiedEvidence abandonedEvidence = recorder.DepositAndVerify(
							AbandonedUploadResourceId,
							abandonedBytes,
							"abandoned"
						);
						Assert.True(MediaCatalogScanner.RequiresPendingReconciliation(pending));
						IReadOnlyList<MediaCatalogEntry> liveScan = MediaCatalogScanner.Scan(vault, recorder.GetLedger(), pending);
						MediaCatalogEntry abandonedLiveEntry = Find(liveScan, abandonedEvidence.ContentId);
						Assert.Equal(MediaContentDiagnosis.PendingDeposit, abandonedLiveEntry.Diagnosis);
						Assert.Equal(0, recorder.GetLedger().CountClaims(abandonedEvidence.ContentId));

						modelContentId = modelEvidence.ContentId;
						tail = await chronicle.GetTailBookmarkAsync();
					}
					// `chronicle`, `log`, and the writer disposed here -- simulating the consumer
					// process ending. Deliberately NOT calling RecordAsync for the abandoned
					// upload above: it is still sitting in the Vault with no claim on it.
				}

				// ---- session 2: a fresh process reopens the same disk roots ----------------
				{
					DiskLogProvider logProvider = new DiskLogProvider(logRoot);
					ILog log = await logProvider.OpenLogAsync(LogId);
					DiskVaultProvider vaultProvider = new DiskVaultProvider(vaultRoot);
					VaultStore vault = new VaultStore(vaultProvider);

					await using(Chronicle chronicle = await Chronicle.OpenWriterAsync(log, CreatePiedPiper(), writerToken))
					{
						ChronicleBookmark reopenedTail = await chronicle.GetTailBookmarkAsync();
						Assert.Equal(tail.BitOffset, reopenedTail.BitOffset);

						// Replaying the ledger from durable history alone (a brand-new, empty
						// pending-work ledger -- nothing in-memory survived the restart) is
						// enough to recover every committed keepsake resource byte-for-byte.
						MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(
							chronicle,
							vault,
							new MediaPendingWork()
						);

						Assert.Equal(modelBytes, recorder.RetrieveClaimed(ModelResourceId));
						Assert.Equal(inputBytes, recorder.RetrieveClaimed(InputResourceId));
						Assert.Equal(textureBytes, recorder.RetrieveClaimed(TextureOwnerAResourceId));
						Assert.Throws<ChronicleMediaException>(() => recorder.RetrieveClaimed(TextureOwnerBResourceId));

						Assert.True(vault.Verify(modelContentId));

						// The abandoned deposit survived on disk (the Vault never rolls back a
						// write on its own), but it is not reachable through ANY resource -- no
						// phantom keepsake was ever created for it -- and a fresh scan, with no
						// pending-work memory of it, now correctly reports it as orphaned content
						// rather than silently treating it as retained or still in flight. This is
						// the one guarantee this prototype does NOT supply on its own: pending-work
						// is in-memory and per-process, so detecting "this upload never finished"
						// across a restart is this StaleOrUnknownDestructionEvidence fallback
						// classification, not a resumed PendingDeposit state.
						Assert.Throws<ChronicleMediaException>(
							() => recorder.RetrieveClaimed(AbandonedUploadResourceId)
						);
						IReadOnlyList<MediaCatalogEntry> restartScan = MediaCatalogScanner.Scan(
							vault,
							recorder.GetLedger(),
							new MediaPendingWork()
						);
						Multihash abandonedContentId = Multihash.FromCode(abandonedBytes, MultihashAlgorithm.Sha256);
						MediaCatalogEntry abandonedRestartEntry = Find(restartScan, abandonedContentId);
						Assert.Equal(
							MediaContentDiagnosis.StaleOrUnknownDestructionEvidence,
							abandonedRestartEntry.Diagnosis
						);
					}
				}
			}
			finally
			{
				DeleteDiskRoot(logRoot);
				DeleteDiskRoot(vaultRoot);
			}
		}
		#endregion

		#region private methods
		private static IPiedPiper CreatePiedPiper()
		{
			IPiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterCorePackRats();
			return piedPiper;
		}

		private static Code SyntheticBytes(byte seed, int count)
		{
			byte[] bytes = new byte[count];
			for(int i = 0; i < count; ++i)
				bytes[i] = (byte)(seed + i);

			return new Code(bytes);
		}

		private static string CreateDiskRoot(string suffix)
		{
			string root = Path.Combine(
				Path.GetTempPath(),
				"brp-keepsake-152-" + suffix
			);
			if(Directory.Exists(root))
				Directory.Delete(root, true);

			Directory.CreateDirectory(root);
			return root;
		}

		private static void DeleteDiskRoot(string root)
		{
			try
			{
				if(Directory.Exists(root))
					Directory.Delete(root, true);
			}
			catch(IOException)
			{
			}
			catch(UnauthorizedAccessException)
			{
			}
		}

		private static MediaCatalogEntry Find(IReadOnlyList<MediaCatalogEntry> entries, Multihash contentId)
		{
			for(int i = 0; i < entries.Count; ++i)
			{
				if(entries[i].ContentId.Equals(contentId))
					return entries[i];
			}

			throw new InvalidOperationException("Content id not found in catalog scan: " + contentId);
		}
		#endregion
	}
}
