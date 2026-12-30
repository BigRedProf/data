using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using Xunit;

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

			// Fixed, explicit chunk sizes (bits) replacing a seeded Random sweep, per
			// CODING_GUIDELINES.md ("never use randomness or generators in unit tests").
			// Each group of three crosses one of the four interior leaf boundaries one
			// bit before it, exactly on it, and a few bits past it; every size is a
			// partial byte (not a multiple of 8). The final size lands exactly on the
			// content's fifth (last) leaf boundary.
			int leaf = HistoryTree.LeafBits;
			int[] chunkLengthsInBits = new int[]
			{
				leaf - 1, 1, 4,
				leaf - 5, 1, 5,
				leaf - 6, 1, 5,
				leaf - 6, 1, 5,
				leaf - 5
			};

			HistoryTree pieces = new HistoryTree();
			int position = 0;
			foreach(int take in chunkLengthsInBits)
			{
				pieces.Append(content[position, take]);
				position += take;

				// A checksum taken as the history grew equals one taken later by looking back.
				int leftoverBits = position % HistoryTree.LeafBits;
				Code leftover = content[position - leftoverBits, leftoverBits];
				Assert.Equal(pieces.GetChecksum(), whole.GetChecksum(position, leftover));
			}

			Assert.Equal(content.Length, position);
			Assert.Equal(whole.GetChecksum(), pieces.GetChecksum());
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
		#endregion
	}
}
