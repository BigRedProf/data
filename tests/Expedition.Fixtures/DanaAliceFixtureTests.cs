using System;
using Xunit;

namespace BigRedProf.Data.Expedition.Fixtures.Test
{
	public class DanaAliceFixtureTests
	{
		#region tests
		[Fact]
		public void A1_CapturesGameCrowdGameAndAbandonedDraft()
		{
			DanaAliceFixtures fixtures = DanaAliceFixtures.Create();
			DanaAliceA1 a1 = fixtures.A1;

			Assert.Equal("Game", a1.Game1.StoryName);
			Assert.Equal("Crowd", a1.Crowd.StoryName);
			Assert.Equal("Game", a1.Game2.StoryName);
			Assert.Equal(3, a1.ExpectedSubmissionOrder.Count);
			Assert.Equal(a1.Game1.RequestId, a1.ExpectedSubmissionOrder[0]);
			Assert.Equal(a1.Crowd.RequestId, a1.ExpectedSubmissionOrder[1]);
			Assert.Equal(a1.Game2.RequestId, a1.ExpectedSubmissionOrder[2]);
			Assert.Equal(2, a1.ExpectedGameView.Count);
			Assert.Equal(a1.Game1.RequestId, a1.ExpectedGameView[0]);
			Assert.Equal(a1.Game2.RequestId, a1.ExpectedGameView[1]);
			Assert.Equal(0, a1.ExpectedAbandonedContributionCount);
			Assert.NotEqual(a1.Game1.Payload.Sha256Hex, a1.MutatedGame1Payload.Sha256Hex);
			Assert.NotEqual(a1.AbandonedDraft.RequestId, a1.Game1.RequestId);
		}

		[Fact]
		public void A2_CapturesConcurrentUsernameConditionalPublish()
		{
			DanaAliceFixtures fixtures = DanaAliceFixtures.Create();
			DanaAliceA2 a2 = fixtures.A2;

			Assert.Equal(a2.BookmarkB, a2.FirstDana.ExpectedBookmark);
			Assert.Equal(a2.BookmarkB, a2.SecondDana.ExpectedBookmark);
			Assert.Equal("Dana", a2.ContestedUsername);
			Assert.Equal(1, a2.HealthyStorageWinnerCount);
			Assert.Equal(2, a2.UnrelatedFirstFailureCount);
			Assert.Null(a2.UnrelatedPublication.ExpectedBookmark);
			Assert.NotEqual(a2.FirstDana.RequestId, a2.SecondDana.RequestId);
			Assert.Equal("Alice", System.Text.Encoding.UTF8.GetString(a2.RefreshRetry.Payload.Code.ToByteArray()));
		}

		[Fact]
		public void A3_CapturesSequentialUserDanaAndIndependentRoomDana()
		{
			DanaAliceFixtures fixtures = DanaAliceFixtures.Create();
			DanaAliceA3 a3 = fixtures.A3;

			Assert.Equal(2, a3.AcceptedNames.Count);
			Assert.Equal("Russell", a3.AcceptedNames[0]);
			Assert.Equal("Joey", a3.AcceptedNames[1]);
			Assert.Equal("Russell", a3.RejectedDuplicateName);
			Assert.Equal(1, a3.ApplicationRejectionCount);
			Assert.Equal("UserDana", a3.RussellFirst.Actor);
			Assert.Equal("RoomDana", a3.RoomDana.Actor);
			Assert.NotEqual(a3.RussellFirst.RequestId, a3.RussellSecond.RequestId);
		}

		[Fact]
		public void A4_CapturesPreAndPostDurabilityCrashPoints()
		{
			DanaAliceFixtures fixtures = DanaAliceFixtures.Create();
			DanaAliceA4 a4 = fixtures.A4;

			Assert.Equal("persist-before-durability", a4.BeforeDurabilityBoundary);
			Assert.Equal("persist-after-durability-before-reply", a4.AfterDurabilityBeforeReplyBoundary);
			Assert.Equal(1, a4.LostReplyDurableOccurrenceCount);
			Assert.NotEqual(a4.FirstPublication.RequestId, a4.WaitingDraft.RequestId);
		}

		[Fact]
		public void A5_CapturesWriterTokenSwapAndStaleOffset()
		{
			DanaAliceFixtures fixtures = DanaAliceFixtures.Create();
			DanaAliceA5 a5 = fixtures.A5;

			Assert.NotEqual(a5.OriginalWriterToken.Sha256Hex, a5.SwappedWriterToken.Sha256Hex);
			Assert.Equal(0, a5.StaleOffset);
			Assert.False(a5.PartialFollowerMaySelfPromote);
			Assert.NotEqual(a5.AuthorizedAppend.RequestId, a5.StaleTokenAppend.RequestId);
			Assert.NotEqual(a5.StaleTokenAppend.RequestId, a5.StaleOffsetAppend.RequestId);
		}

		[Fact]
		public void A6_CapturesProjectionRollbackAndCompetingWorker()
		{
			DanaAliceFixtures fixtures = DanaAliceFixtures.Create();
			DanaAliceA6 a6 = fixtures.A6;

			Assert.Equal("projection-before-commit", a6.BeforeCommitBoundary);
			Assert.Equal("projection-after-commit", a6.AfterCommitBoundary);
			Assert.Equal(1, a6.ExpectedEffectSetCount);
			Assert.NotEqual(Guid.Empty, a6.OldCheckpoint);
			Assert.NotEqual(a6.ProjectedTransaction.RequestId, a6.CompetingWorker.RequestId);
		}
		#endregion
	}
}
