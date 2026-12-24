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
	public class ChronicleC3Tests
	{
		#region managed-copy inventory
		[Fact]
		public async Task InventoryDistinguishesUnverifiedFromDamagedAndOnlineAndTracksRehearsals()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			ChronicleBookmark bookmark;
			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				bookmark = await chronicle.GetTailBookmarkAsync();
			}

			MediaManagedCopyInventory inventory = new MediaManagedCopyInventory();
			Guid offlineArchive = new Guid("c3c30000-0000-4000-8000-000000000001");
			Guid damagedFollower = new Guid("c3c30000-0000-4000-8000-000000000002");
			Guid healthyFollower = new Guid("c3c30000-0000-4000-8000-000000000003");

			inventory.Register(
				new MediaManagedCopy(offlineArchive, false, "external-drive")
					.WithRole(MediaManagedCopyRole.Archive)
			);
			inventory.Register(
				new MediaManagedCopy(damagedFollower, true, "omaha")
					.WithRole(MediaManagedCopyRole.Follower)
			);
			inventory.Register(
				new MediaManagedCopy(healthyFollower, true, "love")
					.WithRole(MediaManagedCopyRole.Follower)
			);

			// Offline, never verified: distinct from a verified failure.
			Assert.Equal(
				MediaManagedCopyAvailability.Unverified,
				inventory.Get(offlineArchive).Availability
			);

			DateTimeOffset checkedAt = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
			inventory.RecordIntegrityResult(damagedFollower, bookmark, checkedAt, false);
			inventory.RecordIntegrityResult(healthyFollower, bookmark, checkedAt, true);

			Assert.Equal(MediaManagedCopyAvailability.Damaged, inventory.Get(damagedFollower).Availability);
			Assert.Equal(MediaManagedCopyAvailability.Online, inventory.Get(healthyFollower).Availability);

			inventory.RecordRestoreRehearsal(healthyFollower, checkedAt, true);
			Assert.True(inventory.Get(healthyFollower).LastRestoreRehearsalSucceeded);
			Assert.Equal(MediaManagedCopyRole.Follower, inventory.Get(healthyFollower).Role);
			Assert.Equal(3, inventory.List().Count);

			Assert.Throws<ArgumentException>(
				() => inventory.Register(new MediaManagedCopy(healthyFollower, true, "duplicate"))
			);
		}
		#endregion

		#region catalog-less copy, resume and two positions
		[Fact]
		public async Task ResumeAfterInterruptedCopyMatchesFullCopyAndTwoPositionsVerifyIndependently()
		{
			Guid logId = new Guid("c3c30000-0000-4000-8000-000000000010");
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle source = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				await PublishGameAsync(source, 1);
				ChronicleBookmark afterFirst = await source.GetTailBookmarkAsync();
				await PublishGameAsync(source, 2);
				await PublishGameAsync(source, 3);
				ChronicleBookmark sourceTail = await source.GetTailBookmarkAsync();

				// Copy 1: a follower that stops partway (catalog-less; no Library involved).
				MemoryLogProvider copy1Provider = new MemoryLogProvider();
				ILog copy1Log = await ChronicleTestHelpers.CreateLogAsync(
					copy1Provider,
					logId,
					ChronicleTestHelpers.WriterTokenA()
				);

				await using(ILogWriter copy1Writer = await copy1Log.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenA()
				))
				{
					ChronicleCopyProgress interrupted = await ChronicleHistoryCopier.CopyAsync(
						source,
						copy1Writer,
						0,
						afterFirst
					);
					// Genesis plus the first Game transaction.
					Assert.Equal(2, interrupted.TransactionsCopied);
					Assert.Equal(afterFirst.BitOffset, interrupted.CopiedThroughBitOffset);

					ChronicleCopyProgress resumed = await ChronicleHistoryCopier.CopyAsync(
						source,
						copy1Writer,
						interrupted.CopiedThroughBitOffset,
						null
					);
					Assert.Equal(2, resumed.TransactionsCopied);
					Assert.Equal(sourceTail.BitOffset, resumed.CopiedThroughBitOffset);

					LogBookmark copy1Bookmark = await copy1Log.Integrity.GetBookmarkAsync(
						resumed.CopiedThroughBitOffset
					);
					Assert.Equal(sourceTail.LogBookmark, copy1Bookmark);

					// Resuming again once caught up copies nothing and causes no duplication.
					ChronicleCopyProgress repeated = await ChronicleHistoryCopier.CopyAsync(
						source,
						copy1Writer,
						resumed.CopiedThroughBitOffset,
						null
					);
					Assert.Equal(0, repeated.TransactionsCopied);
				}

				// Copy 2: an independent copy stopped at the earlier position only.
				MemoryLogProvider copy2Provider = new MemoryLogProvider();
				ILog copy2Log = await ChronicleTestHelpers.CreateLogAsync(
					copy2Provider,
					logId,
					ChronicleTestHelpers.WriterTokenB()
				);

				await using(ILogWriter copy2Writer = await copy2Log.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenB()
				))
				{
					ChronicleCopyProgress copy2Progress = await ChronicleHistoryCopier.CopyAsync(
						source,
						copy2Writer,
						0,
						afterFirst
					);
					Assert.Equal(afterFirst.BitOffset, copy2Progress.CopiedThroughBitOffset);
				}

				// Two copies of the same Chronicle, at different positions, each verifies
				// independently against its own recorded boundary.
				LogBookmark copy1Tail = await copy1Log.Integrity.GetBookmarkAsync(sourceTail.BitOffset);
				LogBookmark copy2Tail = await copy2Log.Integrity.GetBookmarkAsync(afterFirst.BitOffset);
				Assert.NotEqual(copy1Tail.BitOffset, copy2Tail.BitOffset);
				Assert.Equal(sourceTail.LogBookmark, copy1Tail);
				Assert.Equal(afterFirst.LogBookmark, copy2Tail);

				MediaManagedCopyInventory inventory = new MediaManagedCopyInventory();
				Guid copy1Id = new Guid("c3c30000-0000-4000-8000-000000000011");
				Guid copy2Id = new Guid("c3c30000-0000-4000-8000-000000000012");
				inventory.Register(new MediaManagedCopy(copy1Id, true, "copy-1-love"));
				inventory.Register(new MediaManagedCopy(copy2Id, true, "copy-2-omaha"));
				DateTimeOffset checkedAt = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
				inventory.RecordIntegrityResult(copy1Id, sourceTail, checkedAt, true);
				inventory.RecordIntegrityResult(copy2Id, afterFirst, checkedAt, true);

				Assert.Equal(sourceTail.BitOffset, inventory.Get(copy1Id).LastVerifiedBookmark!.BitOffset);
				Assert.Equal(afterFirst.BitOffset, inventory.Get(copy2Id).LastVerifiedBookmark!.BitOffset);
				Assert.Equal(MediaManagedCopyAvailability.Online, inventory.Get(copy1Id).Availability);
				Assert.Equal(MediaManagedCopyAvailability.Online, inventory.Get(copy2Id).Availability);
			}
		}
		#endregion

		#region catalog-less follow
		[Fact]
		public async Task FollowCopiesNewTransactionsAsTheyArriveUntilCancelled()
		{
			Guid logId = new Guid("c3c30000-0000-4000-8000-000000000020");
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle source = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				ChronicleBookmark genesisTail = await source.GetTailBookmarkAsync();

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
					// Catch up to Genesis first; FollowAsync only ever copies new transactions
					// past the destination's own current committed length.
					await ChronicleHistoryCopier.CopyAsync(
						source,
						destinationWriter,
						0,
						genesisTail
					);

					TaskCompletionSource<ChronicleCopyProgress> firstProgress =
						new TaskCompletionSource<ChronicleCopyProgress>(
							TaskCreationOptions.RunContinuationsAsynchronously
						);
					using(CancellationTokenSource cts = new CancellationTokenSource())
					{
						Task followTask = ChronicleHistoryCopier.FollowAsync(
							source,
							destinationWriter,
							genesisTail.BitOffset,
							progress => firstProgress.TrySetResult(progress),
							cts.Token
						).AsTask();

						Task publishTask = PublishGameAsync(source, 42);
						await publishTask;

						// Bound the wait so a regression fails this test quickly instead of
						// hanging the whole run. Race followTask itself in so a fault surfaces
						// immediately instead of waiting out the full timeout.
						Task firstProgressOrTimeout = await Task.WhenAny(
							firstProgress.Task,
							followTask,
							Task.Delay(TimeSpan.FromSeconds(15))
						);
						if(firstProgressOrTimeout == followTask && followTask.IsFaulted)
							await followTask;
						Assert.Same(firstProgress.Task, firstProgressOrTimeout);

						ChronicleCopyProgress observed = await firstProgress.Task;
						Assert.Equal(1, observed.TransactionsCopied);

						cts.Cancel();
						Task followOrTimeout = await Task.WhenAny(
							followTask,
							Task.Delay(TimeSpan.FromSeconds(15))
						);
						Assert.Same(followTask, followOrTimeout);
						await Assert.ThrowsAnyAsync<OperationCanceledException>(() => followTask);
					}
				}
			}
		}
		#endregion

		#region catalog-less follow does not busy-spin on a partial tail
		[Fact]
		public async Task FollowDoesNotBusySpinOnPartialTransactionTailAndCatchesUpOnceComplete()
		{
			Guid logId = new Guid("c3c30000-0000-4000-8000-000000000040");
			Code writerToken = ChronicleTestHelpers.WriterTokenA();
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId, writerToken);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			ChronicleBookmark genesisTail;
			await using(Chronicle writer = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				writerToken,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				genesisTail = await writer.GetTailBookmarkAsync();
			}

			// Build one complete transaction's bits in isolation (same Story
			// definitions, so the encoding is identical) so they can be dripped
			// onto the source a few bits at a time without a real Draft publish,
			// which always commits a whole transaction atomically.
			Guid scratchLogId = new Guid("c3c30000-0000-4000-8000-000000000041");
			MemoryLogProvider scratchProvider = new MemoryLogProvider();
			ILog scratchLog = await ChronicleTestHelpers.CreateLogAsync(
				scratchProvider,
				scratchLogId,
				writerToken
			);
			Code transactionBits;
			await using(Chronicle scratch = await Chronicle.CreateAsync(
				scratchLog,
				piedPiper,
				writerToken,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				ChronicleBookmark before = await scratch.GetTailBookmarkAsync();
				await PublishGameAsync(scratch, 99);
				ChronicleBookmark after = await scratch.GetTailBookmarkAsync();
				LogHandle scratchHandle = (LogHandle)scratchLog;
				int length = (int)(after.BitOffset - before.BitOffset);
				transactionBits = await scratchHandle.Replica.ReadExactlyAsync(before.BitOffset, length);
			}

			int halfLength = transactionBits.Length / 2;
			Assert.InRange(halfLength, 1, transactionBits.Length - 1);
			Code firstHalf = transactionBits[0, halfLength];
			Code secondHalf = transactionBits[halfLength, transactionBits.Length - halfLength];

			await using(ILogWriter rawWriter = await sourceLog.OpenWriterAsync(writerToken))
			{
				await rawWriter.AppendAsync(firstHalf);
			}

			ChronicleCountingLog countingLog = new ChronicleCountingLog(sourceLog);
			await using(Chronicle followSource = await Chronicle.OpenAsync(countingLog, piedPiper))
			{
				MemoryLogProvider destinationProvider = new MemoryLogProvider();
				ILog destinationLog = await ChronicleTestHelpers.CreateLogAsync(
					destinationProvider,
					logId,
					ChronicleTestHelpers.WriterTokenB()
				);

				await using(ILogWriter destinationWriter = await destinationLog.OpenWriterAsync(
					ChronicleTestHelpers.WriterTokenB()
				))
				{
					// Catch up to Genesis first; FollowAsync only ever copies new
					// transactions past the destination's own current committed length.
					await ChronicleHistoryCopier.CopyAsync(
						followSource,
						destinationWriter,
						0,
						genesisTail
					);

					TaskCompletionSource<ChronicleCopyProgress> firstProgress =
						new TaskCompletionSource<ChronicleCopyProgress>(
							TaskCreationOptions.RunContinuationsAsynchronously
						);
					using(CancellationTokenSource cts = new CancellationTokenSource())
					{
						Task followTask = ChronicleHistoryCopier.FollowAsync(
							followSource,
							destinationWriter,
							genesisTail.BitOffset,
							progress => firstProgress.TrySetResult(progress),
							cts.Token
						).AsTask();

						// Give the follower a real window to spin in, if it's going to.
						await Task.Delay(TimeSpan.FromMilliseconds(200));
						Assert.False(firstProgress.Task.IsCompleted);
						Assert.True(
							countingLog.WaitForContentCount <= 5,
							"FollowAsync busy-spun on the committed partial transaction tail "
								+ "instead of waiting (" + countingLog.WaitForContentCount
								+ " waits observed in 200ms)."
						);

						await using(ILogWriter completer = await sourceLog.OpenWriterAsync(writerToken))
						{
							await completer.AppendAsync(secondHalf);
						}

						Task firstProgressOrTimeout = await Task.WhenAny(
							firstProgress.Task,
							followTask,
							Task.Delay(TimeSpan.FromSeconds(15))
						);
						if(firstProgressOrTimeout == followTask && followTask.IsFaulted)
							await followTask;
						Assert.Same(firstProgress.Task, firstProgressOrTimeout);

						ChronicleCopyProgress observed = await firstProgress.Task;
						Assert.Equal(1, observed.TransactionsCopied);
						Assert.Equal(
							genesisTail.BitOffset + transactionBits.Length,
							observed.CopiedThroughBitOffset
						);

						cts.Cancel();
						Task followOrTimeout = await Task.WhenAny(
							followTask,
							Task.Delay(TimeSpan.FromSeconds(15))
						);
						Assert.Same(followTask, followOrTimeout);
						await Assert.ThrowsAnyAsync<OperationCanceledException>(() => followTask);
					}
				}
			}
		}
		#endregion

		#region catalog-less follow does not lose a transaction committed during a progress callback
		[Fact]
		public async Task FollowDoesNotLoseTransactionCommittedDuringOnProgressBeforeWaiting()
		{
			Guid logId = new Guid("c3c30000-0000-4000-8000-000000000045");
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle source = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				ChronicleBookmark genesisTail = await source.GetTailBookmarkAsync();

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
					// Catch up to Genesis first; FollowAsync only ever copies new
					// transactions past the destination's own current committed length.
					await ChronicleHistoryCopier.CopyAsync(
						source,
						destinationWriter,
						0,
						genesisTail
					);

					TaskCompletionSource<ChronicleCopyProgress> secondProgress =
						new TaskCompletionSource<ChronicleCopyProgress>(
							TaskCreationOptions.RunContinuationsAsynchronously
						);
					int progressCount = 0;

					using(CancellationTokenSource cts = new CancellationTokenSource())
					{
						Task followTask = ChronicleHistoryCopier.FollowAsync(
							source,
							destinationWriter,
							genesisTail.BitOffset,
							progress =>
							{
								progressCount++;
								if(progressCount == 1)
								{
									// Commits a second transaction synchronously inside
									// the first progress callback, before FollowAsync
									// re-captures the raw tail it waits at next. A
									// buggy implementation that captures that raw tail
									// after this callback runs folds this already-
									// committed, never-copied transaction into the wait
									// position and then blocks forever, since the
									// source never commits anything further.
									PublishGameAsync(source, 7).GetAwaiter().GetResult();
								}
								else if(progressCount == 2)
								{
									secondProgress.TrySetResult(progress);
								}
							},
							cts.Token
						).AsTask();

						Task firstPublish = PublishGameAsync(source, 42);
						await firstPublish;

						Task secondProgressOrTimeout = await Task.WhenAny(
							secondProgress.Task,
							followTask,
							Task.Delay(TimeSpan.FromSeconds(15))
						);
						if(secondProgressOrTimeout == followTask && followTask.IsFaulted)
							await followTask;
						Assert.Same(secondProgress.Task, secondProgressOrTimeout);

						ChronicleCopyProgress observed = await secondProgress.Task;
						Assert.Equal(1, observed.TransactionsCopied);

						cts.Cancel();
						Task followOrTimeout = await Task.WhenAny(
							followTask,
							Task.Delay(TimeSpan.FromSeconds(15))
						);
						Assert.Same(followTask, followOrTimeout);
						await Assert.ThrowsAnyAsync<OperationCanceledException>(() => followTask);
					}
				}
			}
		}
		#endregion

		#region upToBookmark validation
		[Fact]
		public async Task CopyAsyncRejectsOutOfContractUpToBookmarks()
		{
			Guid logId = new Guid("c3c30000-0000-4000-8000-000000000050");
			MemoryLogProvider sourceProvider = new MemoryLogProvider();
			ILog sourceLog = await ChronicleTestHelpers.CreateLogAsync(sourceProvider, logId);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle source = await Chronicle.CreateAsync(
				sourceLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				ChronicleBookmark genesisTail = await source.GetTailBookmarkAsync();
				await PublishGameAsync(source, 1);
				ChronicleBookmark afterFirst = await source.GetTailBookmarkAsync();
				await PublishGameAsync(source, 2);
				ChronicleBookmark afterSecond = await source.GetTailBookmarkAsync();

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
					// Wrong Chronicle: a bookmark that is perfectly valid, just not this history's.
					Guid otherLogId = new Guid("c3c30000-0000-4000-8000-000000000051");
					MemoryLogProvider otherProvider = new MemoryLogProvider();
					ILog otherLog = await ChronicleTestHelpers.CreateLogAsync(otherProvider, otherLogId);
					ChronicleBookmark otherTail;
					await using(Chronicle other = await Chronicle.CreateAsync(
						otherLog,
						piedPiper,
						ChronicleTestHelpers.EmptyToken()
					))
					{
						otherTail = await other.GetTailBookmarkAsync();
					}

					ChronicleInvalidBookmarkException wrongChronicle =
						await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
							() => ChronicleHistoryCopier.CopyAsync(
								source,
								destinationWriter,
								0,
								otherTail
							).AsTask()
						);
					Assert.Contains("different Chronicle", wrongChronicle.Message);

					// Divergent prefix: right identity and offset, wrong checksum.
					ChronicleBookmark divergentPrefix = new ChronicleBookmark(
						source.ChronicleLogId,
						new LogBookmark(
							source.ChronicleLogId,
							afterFirst.BitOffset,
							genesisTail.LogBookmark.Checksum
						)
					);
					ChronicleInvalidBookmarkException divergent =
						await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
							() => ChronicleHistoryCopier.CopyAsync(
								source,
								destinationWriter,
								0,
								divergentPrefix
							).AsTask()
						);
					Assert.Contains("checksum", divergent.Message);

					// Mid-transaction offset: a genuinely valid prefix checksum that still
					// does not land on a committed transaction boundary.
					long midOffset = afterFirst.BitOffset + 1;
					Assert.InRange(midOffset, afterFirst.BitOffset + 1, afterSecond.BitOffset - 1);
					LogBookmark midLogBookmark = await sourceLog.Integrity.GetBookmarkAsync(midOffset);
					ChronicleBookmark midTransaction = new ChronicleBookmark(
						source.ChronicleLogId,
						midLogBookmark
					);
					ChronicleInvalidBookmarkException midBoundary =
						await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
							() => ChronicleHistoryCopier.CopyAsync(
								source,
								destinationWriter,
								0,
								midTransaction
							).AsTask()
						);
					Assert.Contains("transaction boundary", midBoundary.Message);

					// Beyond available history: past the current source tail entirely.
					ChronicleBookmark beyondHistory = new ChronicleBookmark(
						source.ChronicleLogId,
						new LogBookmark(
							source.ChronicleLogId,
							afterSecond.BitOffset + 64,
							afterSecond.LogBookmark.Checksum
						)
					);
					ChronicleInvalidBookmarkException beyond =
						await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
							() => ChronicleHistoryCopier.CopyAsync(
								source,
								destinationWriter,
								0,
								beyondHistory
							).AsTask()
						);
					Assert.Contains("committed history", beyond.Message);

					// Behind the destination's own progress: already resumed past this point.
					ChronicleInvalidBookmarkException behind =
						await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
							() => ChronicleHistoryCopier.CopyAsync(
								source,
								destinationWriter,
								afterSecond.BitOffset,
								afterFirst
							).AsTask()
						);
					Assert.Contains("destination's current position", behind.Message);

					// None of the rejected attempts may have appended anything.
					Assert.Equal(0, await destinationLog.GetCommittedBitLengthAsync());

					// A genuine, valid bookmark still copies correctly after all the rejections above.
					ChronicleCopyProgress accepted = await ChronicleHistoryCopier.CopyAsync(
						source,
						destinationWriter,
						0,
						afterFirst
					);
					Assert.Equal(afterFirst.BitOffset, accepted.CopiedThroughBitOffset);
				}
			}
		}
		#endregion

		#region isolated restore
		[Fact]
		public async Task IsolatedRestoreExposesRetainedSuppressesDestroyedAndFlagsMissingWithoutMutatingSource()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				logProvider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleC2TestHelpers.CreatePiedPiper();
			VaultStore sourceVault = ChronicleC2TestHelpers.CreateMemoryVault();
			VaultStore destinationVault = ChronicleC2TestHelpers.CreateMemoryVault();
			Code retainedPhoto = ChronicleC2TestHelpers.PhotoX();
			Code destroyedPhoto = new Code("1100110");
			Code missingPhoto = new Code("0010011");
			Guid missingResourceId = new Guid("c3c30000-0000-4000-8000-000000000030");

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
					sourceVault,
					pending
				);

				MediaVerifiedEvidence retainedEvidence = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.RussellResourceId,
					retainedPhoto,
					"retained"
				);
				await recorder.RecordAsync(retainedEvidence, null);

				MediaVerifiedEvidence destroyedEvidence = recorder.DepositAndVerify(
					ChronicleC2TestHelpers.JoeyResourceId,
					destroyedPhoto,
					"to-be-destroyed"
				);
				await recorder.RecordAsync(destroyedEvidence, null);

				MediaVerifiedEvidence missingEvidence = recorder.DepositAndVerify(
					missingResourceId,
					missingPhoto,
					"to-go-missing"
				);
				await recorder.RecordAsync(missingEvidence, null);

				ChronicleBookmark bookmarkB = await chronicle.GetTailBookmarkAsync();

				await recorder.DestroyAsync(
					ChronicleC2TestHelpers.JoeyResourceId,
					null,
					"destroy-joey",
					"remove the final claim"
				);
				ChronicleBookmark bookmarkD = await chronicle.GetTailBookmarkAsync();

				// Simulate accidental loss, never decided by the Chronicle.
				sourceVault.Destroy(missingEvidence.ContentId);

				ChronicleIsolatedRestoreResult result = await ChronicleIsolatedRestoreCoordinator.RestoreAsync(
					chronicle,
					sourceVault,
					destinationVault,
					bookmarkB,
					bookmarkD,
					true,
					Array.Empty<MediaManagedCopy>(),
					pending
				);

				Assert.Contains(ChronicleC2TestHelpers.RussellResourceId, result.ExposedResourceIds);
				Assert.Contains(ChronicleC2TestHelpers.JoeyResourceId, result.SuppressedResourceIds);
				Assert.Contains(missingResourceId, result.UnresolvedResourceIds);
				Assert.DoesNotContain(missingResourceId, result.SuppressedResourceIds);

				Assert.True(destinationVault.Exists(retainedEvidence.ContentId));
				Assert.Equal(retainedPhoto, destinationVault.Retrieve(retainedEvidence.ContentId));
				Assert.False(destinationVault.Exists(destroyedEvidence.ContentId));
				Assert.False(destinationVault.Exists(missingEvidence.ContentId));

				// The destroyed resource's bytes are an outstanding removal obligation, not a
				// restore responsibility. RestoreAsync must not have touched the source Vault.
				Assert.True(sourceVault.Exists(destroyedEvidence.ContentId));
				Assert.True(sourceVault.Exists(retainedEvidence.ContentId));
			}
		}
		#endregion

		#region private functions
		private static async Task PublishGameAsync(Chronicle chronicle, int value)
		{
			ChronicleDraft draft = chronicle.CreateDraft();
			draft.GetDraftScribe<MutablePayload>(
				ChronicleTestHelpers.GameId,
				ChronicleTestHelpers.MutablePayloadSchemaId
			).Scribble(new MutablePayload(value));
			await draft.PublishAsync();
		}
		#endregion
	}
}
