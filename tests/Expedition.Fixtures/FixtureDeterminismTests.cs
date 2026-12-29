using BigRedProf.Data.Core;
using System;
using Xunit;

namespace BigRedProf.Data.Expedition.Fixtures.Test
{
	public class FixtureDeterminismTests
	{
		#region tests
		[Fact]
		public void RebuildingFixtures_ProducesIdenticalIdsLengthsAndHashes()
		{
			DanaAliceFixtures danaAliceFirst = DanaAliceFixtures.Create();
			DanaAliceFixtures danaAliceSecond = DanaAliceFixtures.Create();
			AssertDanaAliceEqual(danaAliceFirst, danaAliceSecond);

			CharlieOutboxFixtures charlieFirst = CharlieOutboxFixtures.Create();
			CharlieOutboxFixtures charlieSecond = CharlieOutboxFixtures.Create();
			AssertCharlieEqual(charlieFirst, charlieSecond);

			SharedPhotoFixtures photosFirst = SharedPhotoFixtures.Create();
			SharedPhotoFixtures photosSecond = SharedPhotoFixtures.Create();
			AssertPhotosEqual(photosFirst, photosSecond);
		}

		[Fact]
		public void NonByteAlignedPayloads_KeepExactBitLengthAndHashWhenTrailingBitsDiffer()
		{
			CharlieOutboxFixtures charlie = CharlieOutboxFixtures.Create();
			FixtureCode attachment29 = charlie.Attachments[0];
			FixtureCode attachment1003 = charlie.Attachments[2];

			Assert.Equal(29, attachment29.BitLength);
			Assert.Equal(1003, attachment1003.BitLength);
			Assert.NotEqual(0, attachment29.BitLength % 8);
			Assert.NotEqual(0, attachment1003.BitLength % 8);

			AssertTrailingBitsDoNotChangeIdentity(attachment29);
			AssertTrailingBitsDoNotChangeIdentity(attachment1003);

			SharedPhotoFixtures photos = SharedPhotoFixtures.Create();
			Assert.Equal(29, photos.PhotoX.BitLength);
			AssertTrailingBitsDoNotChangeIdentity(photos.PhotoX);
		}
		#endregion

		#region private methods
		private static void AssertDanaAliceEqual(DanaAliceFixtures left, DanaAliceFixtures right)
		{
			Assert.Equal(left.A1.Game1.RequestId, right.A1.Game1.RequestId);
			Assert.Equal(left.A1.Game1.Payload.BitLength, right.A1.Game1.Payload.BitLength);
			Assert.Equal(left.A1.Game1.Payload.Sha256Hex, right.A1.Game1.Payload.Sha256Hex);
			Assert.Equal(left.A2.BookmarkB, right.A2.BookmarkB);
			Assert.Equal(left.A3.RussellFirst.RequestId, right.A3.RussellFirst.RequestId);
			Assert.Equal(left.A4.FirstPublication.RequestId, right.A4.FirstPublication.RequestId);
			Assert.Equal(left.A5.OriginalWriterToken.Sha256Hex, right.A5.OriginalWriterToken.Sha256Hex);
			Assert.Equal(left.A6.OldCheckpoint, right.A6.OldCheckpoint);
		}

		private static void AssertCharlieEqual(CharlieOutboxFixtures left, CharlieOutboxFixtures right)
		{
			Assert.Equal(13, left.FirstThirteen.Count);
			Assert.Equal(left.FirstThirteen.Count, right.FirstThirteen.Count);
			for(int i = 0; i < left.FirstThirteen.Count; ++i)
			{
				Assert.Equal(left.FirstThirteen[i].RequestId, right.FirstThirteen[i].RequestId);
				Assert.Equal(left.FirstThirteen[i].Payload.BitLength, right.FirstThirteen[i].Payload.BitLength);
				Assert.Equal(left.FirstThirteen[i].Payload.Sha256Hex, right.FirstThirteen[i].Payload.Sha256Hex);
			}

			Assert.Equal(left.Fourteenth.RequestId, right.Fourteenth.RequestId);
			Assert.Equal(3, left.Attachments.Count);
			for(int i = 0; i < left.Attachments.Count; ++i)
			{
				Assert.Equal(left.Attachments[i].BitLength, right.Attachments[i].BitLength);
				Assert.Equal(left.Attachments[i].Sha256Hex, right.Attachments[i].Sha256Hex);
			}

			Assert.Equal(left.PayloadBitsThroughRequest13, right.PayloadBitsThroughRequest13);
			Assert.Equal(left.CopyInterruptBitOffset, right.CopyInterruptBitOffset);
		}

		private static void AssertPhotosEqual(SharedPhotoFixtures left, SharedPhotoFixtures right)
		{
			Assert.Equal(left.RussellResourceId, right.RussellResourceId);
			Assert.Equal(left.JoeyResourceId, right.JoeyResourceId);
			Assert.Equal(left.PhotoX.BitLength, right.PhotoX.BitLength);
			Assert.Equal(left.PhotoX.Sha256Hex, right.PhotoX.Sha256Hex);
			Assert.Equal(left.BookmarkB, right.BookmarkB);
			Assert.Equal(left.BookmarkD, right.BookmarkD);
			Assert.Equal(left.Rows.Count, right.Rows.Count);
		}

		private static void AssertTrailingBitsDoNotChangeIdentity(FixtureCode fixture)
		{
			byte[] canonical = fixture.Code.ToByteArray();
			byte[] dirty = new byte[canonical.Length];
			Array.Copy(canonical, 0, dirty, 0, canonical.Length);

			int usedBitsInLastByte = fixture.BitLength % 8;
			Assert.NotEqual(0, usedBitsInLastByte);
			byte unusedMask = (byte)(~((1 << usedBitsInLastByte) - 1));
			dirty[dirty.Length - 1] = (byte)(dirty[dirty.Length - 1] | unusedMask);

			Code dirtyCode = new Code(dirty, fixture.BitLength);
			Assert.Equal(fixture.BitLength, dirtyCode.Length);
			Assert.Equal(fixture.Sha256Hex, IndependentContentHash.ComputeSha256Hex(dirtyCode));
			Assert.Equal(fixture.Multihash, Multihash.FromCode(dirtyCode, MultihashAlgorithm.Sha256));
			Assert.Equal(canonical, dirtyCode.ToByteArray());
		}
		#endregion
	}
}
