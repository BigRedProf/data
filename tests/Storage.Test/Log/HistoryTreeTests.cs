using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Test.Log
{
	public class HistoryTreeTests
	{
		#region unit tests
		// Computed by a separate Python implementation of docs/expedition-claude.md.
		[Theory]
		[InlineData(0, "3a1116a98780058b2e807d336908aa9d6828b05a4c4054709043754d9da1b42c")]
		[InlineData(1, "fc902f0be14812eda53e062c416c7f41c579c85298ec05caab5c83185d8906d1")]
		[InlineData(10, "e526729dae6734a3043ad3060c6e472e3d9ccb9c417c6754d00b5fabc59a9784")]
		[InlineData(65535, "6df26dc9bdfa0d4b16b5f7ce9026214cedce438ea19fb6a1300e07e796cf7e61")]
		[InlineData(65536, "3eda3c3ad7c51fc3c41b0b02a85dd411604ba224e0edf1d34fc5799019b4fb8c")]
		[InlineData(65537, "d343bc0926cde65feec39b854ee58298f251ffb6f2da86910aeb7133e0e21545")]
		[InlineData(196608, "e192938ff6f1293efbf45b6dc68cecfa4a29cde7c5ecad1c1c5be761a91c431f")]
		[InlineData(200003, "4aa60d61353af24d15cf7964a1f8c35750c3d887b9a4f4913ff0158ba3d13920")]
		[InlineData(458752, "08953e869a2e2ebb021d3d235ad45ffe220c1a4129686b62cadf3fafe3d716ca")]
		public void ChecksumMatchesTheIndependentVector(int bitLength, string expected)
		{
			HistoryTree tree = new HistoryTree();
			tree.Append(CreateContent(8)[0, bitLength]);
			Assert.Equal(expected, LogTestHelpers.ToHex(tree.GetChecksum().Digest));
		}

		[Fact]
		public void ChecksumDependsOnlyOnThePrefix()
		{
			Code content = CreateContent(5);
			HistoryTree whole = new HistoryTree();
			whole.Append(content);
			Random random = new Random(7);
			HistoryTree pieces = new HistoryTree();
			int position = 0;
			while(position < content.Length)
			{
				int take = Math.Min(random.Next(1, 40000), content.Length - position);
				pieces.Append(content[position, take]);
				position += take;

				// A checksum taken as the history grew equals one taken later by looking back.
				int leftoverBits = position % HistoryTree.LeafBits;
				Code leftover = content[position - leftoverBits, leftoverBits];
				Assert.Equal(pieces.GetChecksum(), whole.GetChecksum(position, leftover));
			}

			Assert.Equal(whole.GetChecksum(), pieces.GetChecksum());
		}

		[Fact]
		public void GrowthProofsAcceptEveryTruePrefixAndNothingElse()
		{
			HistoryTree tree = new HistoryTree();
			tree.Append(CreateContent(20));
			HistoryTree forged = new HistoryTree();
			forged.Append(Flip(CreateContent(20), 3));
			for(long newer = 1; newer <= 20; ++newer)
			{
				for(long older = 1; older <= newer; ++older)
				{
					IReadOnlyList<byte[]> proof = tree.ProveGrowth(older, newer);
					Assert.True(proof.Count <= 6);
					Assert.True(HistoryTree.VerifyGrowth(older, tree.GetRoot(older), newer, tree.GetRoot(newer), proof));
					Assert.False(HistoryTree.VerifyGrowth(older, forged.GetRoot(older), newer, tree.GetRoot(newer), proof));
					if(older < newer)
						Assert.False(HistoryTree.VerifyGrowth(older, tree.GetRoot(older), newer, tree.GetRoot(newer), new List<byte[]>()));
				}
			}
		}

		[Fact]
		public void DivergenceIsLocatedAtTheFirstDifferentLeaf()
		{
			Code content = CreateContent(21);
			HistoryTree original = new HistoryTree();
			original.Append(content);
			for(int leaf = 0; leaf < 21; ++leaf)
			{
				HistoryTree damaged = new HistoryTree();
				damaged.Append(Flip(content, (leaf * HistoryTree.LeafBits) + 12345));
				Assert.Equal(leaf, original.FindFirstDifferentLeaf(damaged));
			}

			HistoryTree shorter = new HistoryTree();
			shorter.Append(content[0, (13 * HistoryTree.LeafBits) + 5]);
			Assert.Null(original.FindFirstDifferentLeaf(shorter));
			Assert.Null(shorter.FindFirstDifferentLeaf(original));
		}
		#endregion

		#region private functions
		private static Code CreateContent(int leaves)
		{
			byte[] bytes = new byte[leaves * HistoryTree.LeafBits / 8];
			for(int i = 0; i < bytes.Length; ++i)
				bytes[i] = (byte)((i * 31) + ((i >> 8) * 7) + 7);
			return new Code(bytes);
		}

		private static Code Flip(Code content, int bit)
		{
			byte[] bytes = content.ToByteArray();
			bytes[bit / 8] ^= (byte)(1 << (bit % 8));
			return new Code(bytes, content.Length);
		}
		#endregion
	}
}
