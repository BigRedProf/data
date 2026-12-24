using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log
{
	public class LogIntegrityProfileTests
	{
		#region golden vector tests
		[Fact]
		public void BookmarkChecksumsMatchAppendixVectors()
		{
			Assert.Equal(
				"dc4c8669df128318c5790c414c870cc76c585268552851e78d3ee8604dbec0e3",
				LogTestHelpers.ToHex(LogIntegrityProfile.ComputeBookmarkChecksum(new Code(0)).Digest)
			);
			Assert.Equal(
				"d7ddaa1417b01c662fcfdab2ce7a86a88170fb00aaa0a0b7c6126c4cc1ae418b",
				LogTestHelpers.ToHex(LogIntegrityProfile.ComputeBookmarkChecksum(new Code("101")).Digest)
			);
			Assert.Equal(
				"e97a396cbde054e6248924392c18433a290d78e6f2523b4b35eb17f9f5a42d20",
				LogTestHelpers.ToHex(LogIntegrityProfile.ComputeBookmarkChecksum(new Code("1011100101")).Digest)
			);
			Assert.Equal(
				"46b866f65807282e129d3649fbd500a51827dc63618dea927b3d02e8bff7888b",
				LogTestHelpers.ToHex(LogIntegrityProfile.ComputeBookmarkChecksum(new Code("101110010100")).Digest)
			);
		}

		[Fact]
		public void SegmentDigestsMatchAppendixVectors()
		{
			Multihash baseline = LogIntegrityProfile.ComputeBaseline(8);
			Multihash content0 = LogIntegrityProfile.ComputeSegmentContent(8, new Code("10111001"));
			Multihash head0 = LogIntegrityProfile.ComputeHead(baseline, content0);
			Multihash content1 = LogIntegrityProfile.ComputeSegmentContent(8, new Code("01001111"));
			Multihash head1 = LogIntegrityProfile.ComputeHead(head0, content1);

			Assert.Equal(
				"4b7735f6f1a0cef18db371351b21e5fb694b89d3bd90731797ce797746c97dfc",
				LogTestHelpers.ToHex(baseline.Digest)
			);
			Assert.Equal(
				"93b3726875bfd1de6779c1b57a1dac4f455ca9d66506578a8898240bf39858da",
				LogTestHelpers.ToHex(content0.Digest)
			);
			Assert.Equal(
				"6555de02aadedde973462f3fe56c5325c6dcb7ce8ce93bd21718ecc986f73ed2",
				LogTestHelpers.ToHex(head0.Digest)
			);
			Assert.Equal(
				"9c353213eed432bcde0ae30c24da7c5bf10a63debde94a5b66b6c50aca38f90c",
				LogTestHelpers.ToHex(content1.Digest)
			);
			Assert.Equal(
				"a96f87c71ed06229b6678754acdfc6beaba216da12ad6c437121948b14036500",
				LogTestHelpers.ToHex(head1.Digest)
			);
		}

		[Fact]
		public void PrefixesOfTenAndTwelveBitsPackIdenticallyButChecksumDifferently()
		{
			Code prefix10 = new Code("1011100101");
			Code prefix12 = new Code("101110010100");

			Assert.Equal(prefix10.ToByteArray(), prefix12.ToByteArray());
			Assert.NotEqual(
				LogIntegrityProfile.ComputeBookmarkChecksum(prefix10),
				LogIntegrityProfile.ComputeBookmarkChecksum(prefix12)
			);
		}
		#endregion
	}
}
