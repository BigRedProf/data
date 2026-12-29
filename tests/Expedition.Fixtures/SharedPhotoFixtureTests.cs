using System;
using Xunit;

namespace BigRedProf.Data.Expedition.Fixtures.Test
{
	public class SharedPhotoFixtureTests
	{
		#region tests
		[Fact]
		public void Catalog_GivesRussellAndJoeyDistinctIdsForIdenticalPhotoX()
		{
			SharedPhotoFixtures fixtures = SharedPhotoFixtures.Create();

			Assert.NotEqual(Guid.Empty, fixtures.RussellResourceId);
			Assert.NotEqual(Guid.Empty, fixtures.JoeyResourceId);
			Assert.NotEqual(fixtures.RussellResourceId, fixtures.JoeyResourceId);
			Assert.Equal(29, fixtures.PhotoX.BitLength);
			Assert.NotEqual(fixtures.BookmarkB, fixtures.BookmarkD);
		}

		[Fact]
		public void Catalog_CoversAllSixTableRows()
		{
			SharedPhotoFixtures fixtures = SharedPhotoFixtures.Create();

			Assert.Equal(6, fixtures.Rows.Count);
			Assert.Equal(SharedPhotoSteps.StopAfterDepositBeforeRecord, fixtures.Rows[0].Step);
			Assert.Equal(SharedPhotoSteps.RecordBeforeCreate, fixtures.Rows[1].Step);
			Assert.Equal(SharedPhotoSteps.DeleteThenDestroy, fixtures.Rows[2].Step);
			Assert.Equal(SharedPhotoSteps.UnexpectedDisappearance, fixtures.Rows[3].Step);
			Assert.Equal(SharedPhotoSteps.FinalClaimDestroyDuringTransfer, fixtures.Rows[4].Step);
			Assert.Equal(SharedPhotoSteps.RestoreBAfterLaterRemovalD, fixtures.Rows[5].Step);

			Assert.True(fixtures.Rows[0].PendingDepositMustSurviveScan);
			Assert.True(fixtures.Rows[1].CharlieMustPreserveX);
			Assert.True(fixtures.Rows[2].JoeyClaimEnded);
			Assert.True(fixtures.Rows[2].RussellClaimRemains);
			Assert.True(fixtures.Rows[3].RussellClaimRemains);
			Assert.False(fixtures.Rows[4].RussellClaimRemains);
			Assert.Contains("missing source", fixtures.Rows[4].ExpectedResult);
			Assert.Contains("late destination write", fixtures.Rows[4].ExpectedResult);
			Assert.Contains("offline", fixtures.Rows[5].ExpectedResult);
			Assert.Equal("missing-source", SharedPhotoTransferCases.MissingSource);
			Assert.Equal("late-destination-write", SharedPhotoTransferCases.LateDestinationWrite);
		}
		#endregion
	}
}
