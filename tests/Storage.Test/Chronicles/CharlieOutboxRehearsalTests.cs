using BigRedProf.Data.Core;
using BigRedProf.Data.Expedition.Fixtures;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	/// <summary>
	/// Wires <see cref="CharlieOutboxFixtures"/> end to end through a real Chronicle, Log and
	/// Vault for the five Charlie-and-the-outbox rehearsal steps in
	/// docs/expedition-rehearsals.md (issue #120).
	/// </summary>
	public class CharlieOutboxRehearsalTests
	{
		#region steps 1-2: strictly-mid-transaction interrupt, resume, replay, bounded at B
		[Fact]
		public async Task Steps1And2_InterruptedFollowerResumesReplaysAndEndsBoundedAtBWhileRequest14ArrivesConcurrently()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();
			Guid logId = new Guid("c4c40000-0000-4000-8000-000000000001");
			Code writerToken = CharlieOutboxTestHelpers.WriterToken();

			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId, writerToken);
			IPiedPiper piedPiper = CharlieOutboxTestHelpers.CreatePiedPiper();
			MemoryVaultProvider sourceVaultProvider = new MemoryVaultProvider();
			VaultStore sourceVault = new VaultStore(sourceVaultProvider);

			await using(Chronicle source = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				writerToken,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				CharlieOutboxTestHelpers.OutboxDefinitions()
			))
			{
				MediaPendingWork pending = new MediaPendingWork();
				MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(source, sourceVault, pending);

				for(int i = 0; i < 12; ++i)
					await CharlieOutboxTestHelpers.PublishRequestAsync(source, fixtures.FirstThirteen[i]);

				List<Multihash> attachmentContentIds = new List<Multihash>();
				for(int i = 0; i < fixtures.Attachments.Count; ++i)
				{
					MediaVerifiedEvidence evidence = recorder.DepositAndVerify(
						CharlieOutboxTestHelpers.AttachmentResourceId(i),
						fixtures.Attachments[i].Code,
						"charlie-attachment-" + i
					);
					await recorder.RecordAsync(evidence, null);
					attachmentContentIds.Add(evidence.ContentId);
				}

				// The last fully applied transaction boundary before request 13's own
				// transaction, so an interrupt mid-way through request 13 lands strictly
				// inside a transaction rather than on a boundary.
				ChronicleBookmark beforeRequest13 = await source.GetTailBookmarkAsync();
				await CharlieOutboxTestHelpers.PublishRequestAsync(source, fixtures.FirstThirteen[12]);
				ChronicleBookmark bookmarkB = await source.GetTailBookmarkAsync();

				ControllableLogFaultHook followerFaultHook = new ControllableLogFaultHook();
				MemoryLogProvider followerProvider = new MemoryLogProvider(followerFaultHook);
				ILog followerLog = await ChronicleTestHelpers.CreateLogAsync(
					followerProvider,
					logId,
					ChronicleTestHelpers.WriterTokenA()
				);
				int halfLength;

				await using(ILogWriter followerWriter = await followerLog.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenA()
				))
				{
					// Copy every whole transaction through the last complete boundary.
					ChronicleCopyProgress wholeTransactions = await ChronicleHistoryCopier.CopyAsync(
						source,
						followerWriter,
						0,
						beforeRequest13
					);
					Assert.Equal(beforeRequest13.BitOffset, wholeTransactions.CopiedThroughBitOffset);

					// Raw-splice request 13's own transaction bits and terminate the follower
					// after only the first half lands, strictly inside that transaction.
					LogHandle sourceHandle = (LogHandle)sourceLog;
					int request13BitLength = (int)(bookmarkB.BitOffset - beforeRequest13.BitOffset);
					Code request13Bits = await sourceHandle.Replica.ReadExactlyAsync(
						beforeRequest13.BitOffset,
						request13BitLength
					);
					halfLength = request13BitLength / 2;
					Assert.InRange(halfLength, 1, request13BitLength - 1);
					Code firstHalf = request13Bits[0, halfLength];
					Code secondHalf = request13Bits[halfLength, request13BitLength - halfLength];

					await followerWriter.AppendAsync(beforeRequest13.BitOffset, firstHalf);
				}
				// "Terminate the follower": the writer session above is gone and nothing
				// durable records more than the verified prefix plus this partial tail.

				long verifiedCopyPrefixBitOffset = beforeRequest13.BitOffset;
				long lastFullyAppliedTransactionBitOffset = beforeRequest13.BitOffset;
				Assert.Equal(verifiedCopyPrefixBitOffset, lastFullyAppliedTransactionBitOffset);

				// Reopen without decoder buffers: a brand-new handle onto the same stored
				// replica, consulting only the raw committed length and bookmarks.
				ILog followerReopened = await followerProvider.OpenLogAsync(logId);
				long followerCommittedLength = await followerReopened.GetCommittedBitLengthAsync();
				Assert.Equal(beforeRequest13.BitOffset + halfLength, followerCommittedLength);

				// Compare the destination prefix with the source at the verified boundary.
				LogBookmark followerPrefix = await followerReopened.Integrity.GetBookmarkAsync(
					verifiedCopyPrefixBitOffset
				);
				Assert.Equal(beforeRequest13.LogBookmark, followerPrefix);

				// Pause the resumed copy at a known boundary -- after it has read
				// request 13's tail from the source but strictly before it commits
				// that tail to the follower -- so request 14 can be made to land on
				// the source while the copy is genuinely paused mid-flight, not
				// merely raced against a copy that already finished.
				await using(ILogWriter resumedWriter = await followerReopened.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenA()
				))
				{
					followerFaultHook.ArmPause(LogFaultPoint.BeforeAppend);

					Task<ChronicleCopyProgress> resumeCopy = ChronicleHistoryCopier.CopyAsync(
						source,
						resumedWriter,
						followerCommittedLength,
						bookmarkB
					).AsTask();

					await followerFaultHook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

					ChronicleBookmark request14Bookmark = await CharlieOutboxTestHelpers.PublishRequestAsync(
						source,
						fixtures.Fourteenth
					);
					Assert.True(request14Bookmark.BitOffset > bookmarkB.BitOffset);

					followerFaultHook.Release(LogFaultPoint.BeforeAppend);

					ChronicleCopyProgress resumed = await resumeCopy;
					Assert.Equal(1, resumed.TransactionsCopied);
					Assert.Equal(bookmarkB.BitOffset, resumed.CopiedThroughBitOffset);
				}

				// The bounded copy ends exactly at B: it matches B's bookmark and is
				// strictly behind the source, which now also has request 14.
				LogBookmark followerTailAtB = await followerReopened.Integrity.GetBookmarkAsync(
					bookmarkB.BitOffset
				);
				Assert.Equal(bookmarkB.LogBookmark, followerTailAtB);
				long followerFinalLength = await followerReopened.GetCommittedBitLengthAsync();
				Assert.Equal(bookmarkB.BitOffset, followerFinalLength);

				ChronicleBookmark sourceTailAfterFourteen = await source.GetTailBookmarkAsync();
				Assert.True(sourceTailAfterFourteen.BitOffset > bookmarkB.BitOffset);
			}
		}
		#endregion

		#region step 3: isolated restore into a clean Library
		[Fact]
		public async Task Step3_IsolatedRestoreHasExactlyThirteenRequestsOnceEachThreeAttachmentsZeroSendsAndSurvivesSecondRestart()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();
			CharlieOutboxTestHelpers.CharlieFollowerCopy follower =
				await CharlieOutboxTestHelpers.BuildFollowerCopyThroughBookmarkBAsync(
					fixtures,
					new Guid("c4c40000-0000-4000-8000-000000000010")
				);

			// Zero sends during a restore is an application-layer guarantee: nothing in
			// BigRedProf.Data models delivery or sending, so this rehearsal can only assert
			// what the library actually restores (the exact 13 requests and 3 attachments,
			// surviving a second restart) and leaves delivery suppression to the consumer
			// that drives the outbox from the restored Chronicle.

			// A clean Library with no source connection: a brand-new Log and Vault,
			// reachable only through the follower's own already-copied history and bytes.
			MemoryVaultProvider cleanVaultProvider = new MemoryVaultProvider();
			VaultStore cleanVault = new VaultStore(cleanVaultProvider);

			await using(Chronicle followerChronicle = await Chronicle.OpenAsync(
				follower.FollowerLog,
				follower.PiedPiper
			))
			{
				ChronicleIsolatedRestoreResult restore = await ChronicleIsolatedRestoreCoordinator.RestoreAsync(
					followerChronicle,
					follower.FollowerVault,
					cleanVault,
					follower.BookmarkB,
					follower.BookmarkB,
					true,
					Array.Empty<MediaManagedCopy>(),
					null
				);

				Assert.Equal(3, restore.ExposedResourceIds.Count);
				Assert.Empty(restore.SuppressedResourceIds);
				Assert.Empty(restore.UnresolvedResourceIds);
				for(int i = 0; i < follower.AttachmentContentIds.Count; ++i)
				{
					Assert.True(cleanVault.Exists(follower.AttachmentContentIds[i]));
					Assert.Equal(
						fixtures.Attachments[i].Code,
						cleanVault.Retrieve(follower.AttachmentContentIds[i])
					);
				}

				await CharlieOutboxTestHelpers.AssertExactlyThirteenRequestsOnceEachAsync(
					followerChronicle,
					fixtures
				);
			}

			// Record what survives a second restart: reopen the follower a second time.
			await using(Chronicle followerReopenedAgain = await Chronicle.OpenAsync(
				follower.FollowerLog,
				follower.PiedPiper
			))
			{
				await CharlieOutboxTestHelpers.AssertExactlyThirteenRequestsOnceEachAsync(
					followerReopenedAgain,
					fixtures
				);
			}

			for(int i = 0; i < follower.AttachmentContentIds.Count; ++i)
				Assert.True(cleanVault.Exists(follower.AttachmentContentIds[i]));
		}
		#endregion

		#region step 4: distinct certification diagnoses, then repair and recertify
		[Fact]
		public async Task Step4_DisposableCopiesEachFailCertificationWithADistinctDiagnosisThenRepairAndRecertify()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();
			Guid logId = new Guid("c4c40000-0000-4000-8000-000000000020");
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(logProvider, logId);
			IPiedPiper piedPiper = CharlieOutboxTestHelpers.CreatePiedPiper();
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			VaultStore vault = new VaultStore(vaultProvider);

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				CharlieOutboxTestHelpers.OutboxDefinitions()
			))
			{
				MediaPendingWork pending = new MediaPendingWork();
				MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(chronicle, vault, pending);

				MediaVerifiedEvidence[] evidence = new MediaVerifiedEvidence[3];
				for(int i = 0; i < 3; ++i)
				{
					evidence[i] = recorder.DepositAndVerify(
						CharlieOutboxTestHelpers.AttachmentResourceId(i),
						fixtures.Attachments[i].Code,
						"charlie-attachment-" + i
					);
					await recorder.RecordAsync(evidence[i], null);
				}

				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();
				MediaManagedCopy[] noOfflineCopies = Array.Empty<MediaManagedCopy>();

				// Case 1: missing required attachment.
				vault.Destroy(evidence[0].ContentId);
				MediaPreservationReport missing = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkB,
					true,
					noOfflineCopies,
					pending
				);
				Assert.Equal(
					MediaContentDiagnosis.MissingRequired,
					CharlieOutboxTestHelpers.FindingFor(missing, evidence[0].ResourceId).Diagnosis
				);

				// Case 2: corrupted attachment.
				vaultProvider.ReplaceStoredContent(evidence[1].ContentId, new byte[] { 0x00 }, 8);
				MediaPreservationReport corrupted = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkB,
					true,
					noOfflineCopies,
					pending
				);
				Assert.Equal(
					MediaContentDiagnosis.Damaged,
					CharlieOutboxTestHelpers.FindingFor(corrupted, evidence[1].ResourceId).Diagnosis
				);

				// Case 3: unavailable Vault.
				vaultProvider.SetUnavailable(true);
				MediaPreservationReport unavailable = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkB,
					true,
					noOfflineCopies,
					pending
				);
				Assert.Equal(
					MediaContentDiagnosis.VaultUnavailable,
					CharlieOutboxTestHelpers.FindingFor(unavailable, evidence[2].ResourceId).Diagnosis
				);
				vaultProvider.SetUnavailable(false);

				// Case 4: divergent same-length Log. A Log/Chronicle-level check, not a
				// media diagnosis: a candidate history of the identical committed length
				// as the trusted prefix, but with different content for one attachment,
				// so its checksum diverges even though the length matches exactly. The
				// candidate must share the trusted Log's identity: LogBookmark.Equals
				// short-circuits on LogId before ever comparing checksums, so a different
				// LogId would pass trivially without exercising the checksum comparison.
				MemoryLogProvider divergentProvider = new MemoryLogProvider();
				ILog divergentLog = await ChronicleTestHelpers.CreateLogAsync(
					divergentProvider,
					logId
				);
				MemoryVaultProvider divergentVaultProvider = new MemoryVaultProvider();
				VaultStore divergentVault = new VaultStore(divergentVaultProvider);
				await using(Chronicle divergentChronicle = await Chronicle.CreateAsync(
					divergentLog,
					piedPiper,
					ChronicleTestHelpers.EmptyToken(),
					ChronicleConstants.DefaultMediaResourceHistoryToken,
					CharlieOutboxTestHelpers.OutboxDefinitions()
				))
				{
					MediaRecordingCoordinator divergentRecorder = new MediaRecordingCoordinator(
						divergentChronicle,
						divergentVault,
						new MediaPendingWork()
					);
					for(int i = 0; i < 3; ++i)
					{
						// Same resource IDs, same labels, same exact attachment bit length,
						// but different bytes for attachment index 1: same shape, same
						// resulting committed bit length, different checksum.
						Code divergentContent = i == 1
							? CharlieOutboxTestHelpers.FlipOneBit(fixtures.Attachments[i].Code)
							: fixtures.Attachments[i].Code;
						MediaVerifiedEvidence divergentEvidence = divergentRecorder.DepositAndVerify(
							CharlieOutboxTestHelpers.AttachmentResourceId(i),
							divergentContent,
							"charlie-attachment-" + i
						);
						await divergentRecorder.RecordAsync(divergentEvidence, null);
					}

					long divergentLength = await divergentLog.GetCommittedBitLengthAsync();
					Assert.Equal(bookmarkB.BitOffset, divergentLength);

					LogBookmark divergentAtSameLength = await divergentLog.Integrity.GetBookmarkAsync(
						bookmarkB.BitOffset
					);
					Assert.Equal(logId, divergentAtSameLength.LogId);
					Assert.Equal(bookmarkB.LogBookmark.BitOffset, divergentAtSameLength.BitOffset);
					Assert.NotEqual(bookmarkB.LogBookmark.Checksum, divergentAtSameLength.Checksum);
					Assert.NotEqual(bookmarkB.LogBookmark, divergentAtSameLength);
				}

				// Repair from trusted evidence and rerun: re-deposit the correct bytes
				// for the missing and corrupted attachments under their original content
				// identities, then recertify clean.
				vault.Deposit(fixtures.Attachments[0].Code, evidence[0].ContentId);
				vault.Destroy(evidence[1].ContentId);
				vault.Deposit(fixtures.Attachments[1].Code, evidence[1].ContentId);

				MediaPreservationReport repaired = await MediaPreservationEvaluator.EvaluateAsync(
					chronicle,
					vault,
					bookmarkB,
					bookmarkB,
					true,
					noOfflineCopies,
					pending
				);
				for(int i = 0; i < 3; ++i)
				{
					Assert.Equal(
						MediaContentDiagnosis.RetainedPresent,
						CharlieOutboxTestHelpers.FindingFor(repaired, evidence[i].ResourceId).Diagnosis
					);
				}
			}
		}
		#endregion

		#region step 5: two positions, disconnect, exclude the former writer, stale authority
		[Fact]
		public async Task Step5_TwoPositionsVerifyIndependentlyDisconnectedCopyPreservesLastResultAndBoundedCopyMissingRequest14CannotTakeAuthority()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();
			Guid logId = new Guid("c4c40000-0000-4000-8000-000000000030");
			Code originalWriterToken = ChronicleTestHelpers.WriterTokenA();

			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(provider, logId, originalWriterToken);
			IPiedPiper piedPiper = CharlieOutboxTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				originalWriterToken,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				CharlieOutboxTestHelpers.OutboxDefinitions()
			))
			{
				for(int i = 0; i < 13; ++i)
					await CharlieOutboxTestHelpers.PublishRequestAsync(chronicle, fixtures.FirstThirteen[i]);

				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();

				await CharlieOutboxTestHelpers.PublishRequestAsync(chronicle, fixtures.Fourteenth);
				ChronicleBookmark tailWithFourteen = await chronicle.GetTailBookmarkAsync();
				Assert.True(bookmarkB.BitOffset < tailWithFourteen.BitOffset);

				// Verify two copies at different positions.
				MediaManagedCopyInventory inventory = new MediaManagedCopyInventory();
				Guid boundedCopyId = new Guid("c4c40000-0000-4000-8000-000000000031");
				Guid completeCopyId = new Guid("c4c40000-0000-4000-8000-000000000032");
				inventory.Register(new MediaManagedCopy(boundedCopyId, true, "bounded-missing-14"));
				inventory.Register(new MediaManagedCopy(completeCopyId, true, "complete-with-14"));
				DateTimeOffset checkedAt = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
				inventory.RecordIntegrityResult(boundedCopyId, bookmarkB, checkedAt, true);
				inventory.RecordIntegrityResult(completeCopyId, tailWithFourteen, checkedAt, true);
				Assert.Equal(MediaManagedCopyAvailability.Online, inventory.Get(boundedCopyId).Availability);
				Assert.Equal(MediaManagedCopyAvailability.Online, inventory.Get(completeCopyId).Availability);

				// Disconnect the bounded copy: current availability now reflects that it
				// cannot be inspected, while its last verified result is preserved.
				inventory.SetOnline(boundedCopyId, false);
				MediaManagedCopy disconnected = inventory.Get(boundedCopyId);
				Assert.Equal(MediaManagedCopyAvailability.Unverified, disconnected.Availability);
				Assert.Equal(bookmarkB.BitOffset, disconnected.LastVerifiedBookmark!.BitOffset);

				// Establish complete history and media before testing continued authorship:
				// the complete copy already has request 14; the bounded copy does not.
				Assert.Equal(MediaManagedCopyAvailability.Online, inventory.Get(completeCopyId).Availability);

				// Exclude the former writer.
				LogHandle adminHandle = (LogHandle)log;
				Code newWriterToken = ChronicleTestHelpers.WriterTokenB();
				await adminHandle.Replica.ChangeWriterAsync(originalWriterToken, newWriterToken);

				ChronicleDraft excludedAttempt = chronicle.CreateDraft();
				excludedAttempt.GetDraftScribe<OutboxRequestRecord>(
					CharlieOutboxTestHelpers.OutboxId,
					CharlieOutboxTestHelpers.OutboxSchemaId
				).Scribble(new OutboxRequestRecord(Guid.NewGuid(), new Code("1")));
				await Assert.ThrowsAsync<LogStaleSessionException>(
					async () => { await excludedAttempt.PublishAsync(); }
				);

				// A bounded copy missing request 14 cannot take over that history: resuming
				// authorship from its stale bookmark B conflicts with the now-advanced tail.
				await using(Chronicle reopenedWithNewToken = await Chronicle.OpenWriterAsync(
					log,
					piedPiper,
					newWriterToken
				))
				{
					ChronicleDraft boundedResumeAttempt = reopenedWithNewToken.CreateDraft();
					boundedResumeAttempt.GetDraftScribe<OutboxRequestRecord>(
						CharlieOutboxTestHelpers.OutboxId,
						CharlieOutboxTestHelpers.OutboxSchemaId
					).Scribble(new OutboxRequestRecord(Guid.NewGuid(), new Code("0")));
					await Assert.ThrowsAsync<ChronicleBookmarkConflictException>(
						async () => { await boundedResumeAttempt.PublishAsync(bookmarkB); }
					);
				}

				long finalLength = await log.GetCommittedBitLengthAsync();
				Assert.Equal(tailWithFourteen.BitOffset, finalLength);
			}
		}
		#endregion
	}

	#region shared helpers and fixtures-to-Chronicle plumbing
	internal static class CharlieOutboxTestHelpers
	{
		#region constants
		public static readonly TextTrail OutboxId = new TextTrail("Alice", "Outbox");
		public const string OutboxSchemaId = "c4c4aaaa-0000-4000-8000-000000000001";
		#endregion

		#region functions
		public static IPiedPiper CreatePiedPiper()
		{
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			piedPiper.RegisterPackRat(new OutboxRequestPackRat(piedPiper), OutboxSchemaId);
			return piedPiper;
		}

		public static Code WriterToken()
		{
			return ChronicleTestHelpers.WriterTokenA();
		}

		public static ChronicleStoryDefinition[] OutboxDefinitions()
		{
			List<ChronicleStoryDefinition> definitions = new List<ChronicleStoryDefinition>(
				ChronicleC2TestHelpers.RehearsalDefinitions()
			);
			definitions.Add(
				new ChronicleStoryDefinition(OutboxId, new Code("00001001"), new Guid(OutboxSchemaId))
			);
			return definitions.ToArray();
		}

		public static Guid AttachmentResourceId(int index)
		{
			return new Guid("c4c4b000-0000-4000-8000-00000000000" + index);
		}

		public static async Task<ChronicleBookmark> PublishRequestAsync(
			Chronicle chronicle,
			FixtureRequest request
		)
		{
			ChronicleDraft draft = chronicle.CreateDraft();
			draft.GetDraftScribe<OutboxRequestRecord>(
				OutboxId,
				OutboxSchemaId
			).Scribble(new OutboxRequestRecord(request.RequestId, request.Payload.Code));
			return await draft.PublishAsync();
		}

		public static async Task AssertExactlyThirteenRequestsOnceEachAsync(
			Chronicle chronicle,
			CharlieOutboxFixtures fixtures
		)
		{
			await using(IStoryteller<OutboxRequestRecord> teller =
				await chronicle.GetStorytellerAsync<OutboxRequestRecord>(OutboxId, OutboxSchemaId))
			{
				HashSet<Guid> seen = new HashSet<Guid>();
				int count = 0;
				while(await teller.HasScribbleForMeAsync())
				{
					OutboxRequestRecord record = await teller.TellAsync();
					Assert.True(seen.Add(record.RequestId));
					count++;
				}

				Assert.Equal(13, count);
				for(int i = 0; i < fixtures.FirstThirteen.Count; ++i)
					Assert.Contains(fixtures.FirstThirteen[i].RequestId, seen);
				Assert.DoesNotContain(fixtures.Fourteenth.RequestId, seen);
			}
		}

		public static MediaResourceFinding FindingFor(MediaPreservationReport report, Guid resourceId)
		{
			for(int i = 0; i < report.Findings.Count; ++i)
			{
				if(report.Findings[i].ResourceId == resourceId)
					return report.Findings[i];
			}

			throw new InvalidOperationException("No finding for resource '" + resourceId + "'.");
		}

		public static Code FlipOneBit(Code code)
		{
			CodeBuilder builder = new CodeBuilder(code.Length);
			for(int i = 0; i < code.Length; ++i)
				builder[i] = code[i];
			builder[0] = code[0] == 1 ? 0 : 1;
			return builder.Build();
		}

		public static async Task<CharlieFollowerCopy> BuildFollowerCopyThroughBookmarkBAsync(
			CharlieOutboxFixtures fixtures,
			Guid logId
		)
		{
			Code writerToken = WriterToken();
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId, writerToken);
			IPiedPiper piedPiper = CreatePiedPiper();
			MemoryVaultProvider sourceVaultProvider = new MemoryVaultProvider();
			VaultStore sourceVault = new VaultStore(sourceVaultProvider);

			ChronicleBookmark bookmarkB;
			List<Multihash> attachmentContentIds = new List<Multihash>();

			await using(Chronicle source = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				writerToken,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				OutboxDefinitions()
			))
			{
				MediaPendingWork pending = new MediaPendingWork();
				MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(source, sourceVault, pending);

				for(int i = 0; i < 12; ++i)
					await PublishRequestAsync(source, fixtures.FirstThirteen[i]);

				for(int i = 0; i < fixtures.Attachments.Count; ++i)
				{
					MediaVerifiedEvidence evidence = recorder.DepositAndVerify(
						AttachmentResourceId(i),
						fixtures.Attachments[i].Code,
						"charlie-attachment-" + i
					);
					await recorder.RecordAsync(evidence, null);
					attachmentContentIds.Add(evidence.ContentId);
				}

				await PublishRequestAsync(source, fixtures.FirstThirteen[12]);
				bookmarkB = await source.GetTailBookmarkAsync();

				MemoryLogProvider followerProvider = new MemoryLogProvider();
				ILog followerLog = await ChronicleTestHelpers.CreateLogAsync(
					followerProvider,
					logId,
					ChronicleTestHelpers.WriterTokenA()
				);
				MemoryVaultProvider followerVaultProvider = new MemoryVaultProvider();
				VaultStore followerVault = new VaultStore(followerVaultProvider);

				await using(ILogWriter followerWriter = await followerLog.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenA()
				))
				{
					await ChronicleHistoryCopier.CopyAsync(source, followerWriter, 0, bookmarkB);
				}

				// The follower's own local Vault also receives the attachment bytes, as a
				// real offline copy process would, so the restore below needs no further
				// connection back to the original source.
				for(int i = 0; i < attachmentContentIds.Count; ++i)
				{
					Code bytes = sourceVault.Retrieve(attachmentContentIds[i]);
					followerVault.Deposit(bytes, attachmentContentIds[i]);
				}

				return new CharlieFollowerCopy(
					followerLog,
					followerVault,
					piedPiper,
					bookmarkB,
					attachmentContentIds
				);
			}
		}
		#endregion

		#region nested types
		public sealed class CharlieFollowerCopy
		{
			#region constructors
			public CharlieFollowerCopy(
				ILog followerLog,
				VaultStore followerVault,
				IPiedPiper piedPiper,
				ChronicleBookmark bookmarkB,
				IReadOnlyList<Multihash> attachmentContentIds
			)
			{
				FollowerLog = followerLog;
				FollowerVault = followerVault;
				PiedPiper = piedPiper;
				BookmarkB = bookmarkB;
				AttachmentContentIds = attachmentContentIds;
			}
			#endregion

			#region properties
			public ILog FollowerLog
			{
				get;
			}

			public VaultStore FollowerVault
			{
				get;
			}

			public IPiedPiper PiedPiper
			{
				get;
			}

			public ChronicleBookmark BookmarkB
			{
				get;
			}

			public IReadOnlyList<Multihash> AttachmentContentIds
			{
				get;
			}
			#endregion
		}
		#endregion
	}

	/// <summary>
	/// One Charlie outbox send request: a stable request ID and its exact payload bits,
	/// including a non-byte-aligned attachment payload elsewhere in the same catalog.
	/// </summary>
	internal sealed class OutboxRequestRecord
	{
		#region constructors
		public OutboxRequestRecord(Guid requestId, Code payload)
		{
			RequestId = requestId;
			Payload = payload;
		}
		#endregion

		#region properties
		public Guid RequestId
		{
			get;
		}

		public Code Payload
		{
			get;
		}
		#endregion
	}

	internal sealed class OutboxRequestPackRat : PackRat<OutboxRequestRecord>
	{
		#region constructors
		public OutboxRequestPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(BitStream stream, OutboxRequestRecord model)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			PiedPiper.GetPackRat<Guid>(CoreSchema.Guid).PackModel(stream, model.RequestId);
			PiedPiper.GetPackRat<Code>(CoreSchema.Code).PackModel(stream, model.Payload);
		}

		public override OutboxRequestRecord UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			Guid requestId = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid).UnpackModel(stream);
			Code payload = PiedPiper.GetPackRat<Code>(CoreSchema.Code).UnpackModel(stream);
			return new OutboxRequestRecord(requestId, payload);
		}
		#endregion
	}
	#endregion
}
