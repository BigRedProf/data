using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleRound5ReviewFixTests
	{
		#region post-commit bookmark failures
		[Fact]
		public async Task BookmarkFailureAfterCommitPausesReconcilerAndRetryAppearsOnce()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ChronicleBookmarkFaultLog log = new ChronicleBookmarkFaultLog(innerLog);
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

				ChronicleDraft draft = chronicle.CreateDraft();
				reconciler.ScribbleRequest(draft, ChronicleC2TestHelpers.RequestLostReply);
				draft.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));

				log.FailNextBookmark();
				ChronicleUnknownOutcomeException unknown =
					await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
						async () =>
						{
							await reconciler.PublishAsync(
								draft,
								ChronicleC2TestHelpers.RequestLostReply
							);
						}
					);
				Assert.IsType<InvalidOperationException>(unknown.InnerException);
				Assert.True(reconciler.IsPaused);
				Assert.Equal(
					ChronicleC2TestHelpers.RequestLostReply,
					reconciler.PendingRequestId
				);
				Assert.Equal(
					1,
					await reconciler.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);

				ChronicleDraft retry = chronicle.CreateDraft();
				reconciler.ScribbleRequest(retry, ChronicleC2TestHelpers.RequestLostReply);
				retry.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				await Assert.ThrowsAsync<ChroniclePublicationPausedException>(
					async () =>
					{
						await reconciler.PublishAsync(
							retry,
							ChronicleC2TestHelpers.RequestLostReply
						);
					}
				);

				ChronicleReconciliationResult result =
					await reconciler.RecoverAndReconcileAsync();
				Assert.True(result.Committed);
				Assert.False(reconciler.IsPaused);
				Assert.Equal(
					1,
					await reconciler.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);

				ChronicleBookmark? committed;
				Assert.True(
					reconciler.TryGetCommitted(
						ChronicleC2TestHelpers.RequestLostReply,
						out committed
					)
				);
				Assert.NotNull(committed);
				await reconciler.PublishAsync(
					retry,
					ChronicleC2TestHelpers.RequestLostReply
				);
				Assert.Equal(
					1,
					await reconciler.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);
			}
		}

		[Fact]
		public async Task BookmarkCancellationAfterCommitPausesReconcilerAndRetryAppearsOnce()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog innerLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ChronicleBookmarkFaultLog log = new ChronicleBookmarkFaultLog(innerLog);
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

				ChronicleDraft draft = chronicle.CreateDraft();
				reconciler.ScribbleRequest(draft, ChronicleC2TestHelpers.RequestLostReply);
				draft.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));

				log.ArmBookmarkPause();
				using(CancellationTokenSource cancellation = new CancellationTokenSource())
				{
					Task<ChronicleBookmark> publishTask = reconciler.PublishAsync(
						draft,
						ChronicleC2TestHelpers.RequestLostReply,
						cancellation.Token
					).AsTask();
					await log.WaitUntilBookmarkPausedAsync();
					cancellation.Cancel();
					ChronicleUnknownOutcomeException unknown =
						await Assert.ThrowsAsync<ChronicleUnknownOutcomeException>(
							async () =>
							{
								await publishTask;
							}
						);
					Assert.IsAssignableFrom<OperationCanceledException>(
						unknown.InnerException
					);
				}

				log.ReleaseBookmarkPause();
				Assert.True(reconciler.IsPaused);
				Assert.Equal(
					ChronicleC2TestHelpers.RequestLostReply,
					reconciler.PendingRequestId
				);
				Assert.Equal(
					1,
					await reconciler.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);

				ChronicleDraft retry = chronicle.CreateDraft();
				reconciler.ScribbleRequest(retry, ChronicleC2TestHelpers.RequestLostReply);
				retry.GetDraftScribe<UserName>(
					ChronicleC2TestHelpers.UsersId,
					ChronicleC2TestHelpers.UserSchemaId
				).Scribble(new UserName("Russell"));
				await Assert.ThrowsAsync<ChroniclePublicationPausedException>(
					async () =>
					{
						await reconciler.PublishAsync(
							retry,
							ChronicleC2TestHelpers.RequestLostReply
						);
					}
				);

				ChronicleReconciliationResult result =
					await reconciler.RecoverAndReconcileAsync();
				Assert.True(result.Committed);
				Assert.False(reconciler.IsPaused);
				Assert.Equal(
					1,
					await reconciler.CountCommittedOccurrencesAsync(
						ChronicleC2TestHelpers.RequestLostReply
					)
				);
			}
		}
		#endregion
	}
}
