using System;
using System.Collections.Generic;
using Xunit;

namespace BigRedProf.Data.Expedition.Fixtures.Test
{
	public class CharlieOutboxFixtureTests
	{
		#region tests
		[Fact]
		public void Catalog_ContainsThirteenRequestsThreeAttachmentsAndFourteenth()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();

			Assert.Equal(13, fixtures.FirstThirteen.Count);
			Assert.Equal(13, fixtures.ExpectedRestoredRequestCount);
			Assert.Equal(0, fixtures.ExpectedSendCount);
			Assert.Equal(3, fixtures.Attachments.Count);

			HashSet<Guid> requestIds = new HashSet<Guid>();
			for(int i = 0; i < fixtures.FirstThirteen.Count; ++i)
			{
				Assert.True(requestIds.Add(fixtures.FirstThirteen[i].RequestId));
				Assert.True(fixtures.FirstThirteen[i].Payload.BitLength > 0);
			}

			Assert.True(requestIds.Add(fixtures.Fourteenth.RequestId));
			Assert.Equal(14, requestIds.Count);
		}

		[Fact]
		public void Attachments_IncludeNonByteAlignedPayloadsWithDistinctHashes()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();
			FixtureCode first = fixtures.Attachments[0];
			FixtureCode second = fixtures.Attachments[1];
			FixtureCode third = fixtures.Attachments[2];

			Assert.Equal(29, first.BitLength);
			Assert.Equal(0, second.BitLength % 8);
			Assert.Equal(1003, third.BitLength);
			Assert.NotEqual(first.Sha256Hex, second.Sha256Hex);
			Assert.NotEqual(second.Sha256Hex, third.Sha256Hex);
			Assert.NotEqual(first.Sha256Hex, third.Sha256Hex);
		}

		[Fact]
		public void CopyInterrupt_FallsStrictlyInsideRequestThirteenAndExcludesFourteenth()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();

			Assert.True(fixtures.CopyInterruptBitOffset > 0);
			Assert.True(fixtures.CopyInterruptBitOffset < fixtures.PayloadBitsThroughRequest13);
			Assert.NotEqual(fixtures.Fourteenth.RequestId, fixtures.FirstThirteen[12].RequestId);
		}

		[Fact]
		public void Diagnoses_AreDistinctForEachCertificationFailure()
		{
			CharlieOutboxFixtures fixtures = CharlieOutboxFixtures.Create();

			Assert.Equal(4, fixtures.CertificationDiagnoses.Count);
			Assert.Equal(CharlieDiagnoses.MissingAttachment, fixtures.CertificationDiagnoses[0]);
			Assert.Equal(CharlieDiagnoses.CorruptedAttachment, fixtures.CertificationDiagnoses[1]);
			Assert.Equal(CharlieDiagnoses.UnavailableVault, fixtures.CertificationDiagnoses[2]);
			Assert.Equal(CharlieDiagnoses.DivergentSameLengthLog, fixtures.CertificationDiagnoses[3]);

			HashSet<string> distinct = new HashSet<string>(StringComparer.Ordinal);
			for(int i = 0; i < fixtures.CertificationDiagnoses.Count; ++i)
				Assert.True(distinct.Add(fixtures.CertificationDiagnoses[i]));
		}
		#endregion
	}
}
