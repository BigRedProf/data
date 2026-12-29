using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleBookmarkTests
	{
		#region bookmark tests
		[Fact]
		public async Task BookmarkInsideATransactionIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				long genesisLength = await log.GetCommittedBitLengthAsync();
				Assert.True(genesisLength > 1);
				LogBookmark inside = await log.Integrity.GetBookmarkAsync(1);
				ChronicleBookmark bookmark = new ChronicleBookmark(
					log.Definition.LogId,
					inside
				);

				long tail = genesisLength;
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await draft.PublishAsync(bookmark);
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task BookmarkPastCommittedLengthIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				ChronicleBookmark tailBookmark = await chronicle.GetTailBookmarkAsync();
				LogBookmark past = new LogBookmark(
					log.Definition.LogId,
					tailBookmark.BitOffset + 8,
					tailBookmark.LogBookmark.Checksum
				);
				ChronicleBookmark bookmark = new ChronicleBookmark(
					log.Definition.LogId,
					past
				);

				long tail = await log.GetCommittedBitLengthAsync();
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				).Scribble(new MutablePayload(1));
				await Assert.ThrowsAsync<ChronicleInvalidBookmarkException>(
					async () =>
					{
						await draft.PublishAsync(bookmark);
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}
		#endregion
	}
}
