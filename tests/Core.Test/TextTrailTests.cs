using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace BigRedProf.Data.Test
{
	public class TextTrailTests
	{
		#region constructor tests
		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldThrowIfTrailIsNull()
		{
			Assert.Throws<ArgumentNullException>(() =>
			{
				new TextTrail(null);
			});
		}

		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldThrowIfTrailHasZeroSegments()
		{
			Assert.Throws<ArgumentException>(() =>
			{
				new TextTrail();
			});
		}

		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldNotAllowNullSegments()
		{
			Assert.Throws<ArgumentException>(() =>
			{
				new TextTrail("seg1", null, "seg3");
			});
		}

		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldNotAllowEmptySegments()
		{
			Assert.Throws<ArgumentException>(() =>
			{
				new TextTrail("seg1", "", "seg3");
			});
		}

		[Fact]
		[Trait("Region", "constructors")]
		public void Constructor_ShouldSucceedForOneSegment()
		{
			TextTrail trail = new TextTrail("segment1");
			Assert.Single(trail.Segments);
			Assert.Equal("segment1", trail.Segments[0]);
		}
		[Fact]
		[Trait("Region", "constructors")]

		public void Constructor_ShouldSucceedForMultipleSegments()
		{
			TextTrail trail = new TextTrail("segment1", "segment2", "segment3");
			Assert.Equal(3, trail.Segments.Count);
			Assert.Equal("segment1", trail.Segments[0]);
			Assert.Equal("segment2", trail.Segments[1]);
			Assert.Equal("segment3", trail.Segments[2]);
		}
		#endregion

		#region property tests
		[Fact]
		[Trait("Region", "properties")]
		public void Indexer_ShouldThrowIfIndexIsOutOfRange()
		{
			TextTrail trail = new TextTrail("seg1", "seg2");
			Assert.Throws<ArgumentOutOfRangeException>(() =>
			{
				var s = trail.Segments[-1];
			});
			Assert.Throws<ArgumentOutOfRangeException>(() =>
			{
				var s = trail.Segments[2];
			});
		}

		[Fact]
		[Trait("Region", "properties")]
		public void Indexer_ShouldReturnSegments()
		{
			TextTrail trail = new TextTrail("seg1", "seg2", "seg3");
			Assert.Equal("seg1", trail.Segments[0]);
			Assert.Equal("seg2", trail.Segments[1]);
			Assert.Equal("seg3", trail.Segments[2]);
		}
		#endregion

		#region methods
		[Fact]
		[Trait("Region", "methods")]
		public void GetMultihash_ShouldReturnConsistentHash()
		{
			TextTrail trail = new TextTrail("seg1", "seg2", "seg3");
			Multihash hash1 = trail.GetMultihash(MultihashAlgorithm.Sha256);
			Multihash hash2 = trail.GetMultihash(MultihashAlgorithm.Sha256);
			Assert.Equal(hash1, hash2);
		}

		[Fact]
		[Trait("Region", "methods")]
		public void GetMultihash_ShouldReturnCorrectHash()
		{
			TextTrail trail = new TextTrail("one", "two", "three");
			string expectedHash = "bciqljmh4xwslot4f53thzef6haaqw2ytweiny4dlcofj66zejnqlm6y";

			Multihash hash = trail.GetMultihash(MultihashAlgorithm.Sha256);

			Assert.Equal(expectedHash, hash.ToMultibaseString());
		}

		[Fact]
		[Trait("Region", "methods")]
		public void ToString_ShouldReturnConcatenatedSegments()
		{
			TextTrail trail = new TextTrail("seg1", "seg2", "seg3");
			string expectedString = "seg1/seg2/seg3";
			Assert.Equal(expectedString, trail.ToString());
		}

		[Fact]
		[Trait("Region", "methods")]
		public void ToString_ShouldHandleSpecialCharacters()
		{
			TextTrail trail = new TextTrail("seg/1", "seg\\2", "seg3");
			string expectedString = "seg//1/seg\\2/seg3";
			Assert.Equal(expectedString, trail.ToString());
		}
		#endregion

		#region function tests
		[Fact]
		[Trait("Region", "functions")]
		public void ToStringRepresentation_ShouldReturnConcatenatedSegments()
		{
			TextTrail trail = new TextTrail("seg1", "seg2", "seg3");
			string expectedString = "seg1+seg2+seg3";
			string actualString = TextTrail.ToStringRepresentation(trail, '+');
			Assert.Equal(expectedString, actualString);
		}

		[Fact]
		[Trait("Region", "functions")]
		public void ToStringRepresentation_ShouldHandleSpecialCharacters()
		{
			TextTrail trail = new TextTrail("seg+1", "seg\\2", "seg3");
			string expectedString = "seg++1+seg\\2+seg3";
			string actualString = TextTrail.ToStringRepresentation(trail, '+');
			Assert.Equal(expectedString, actualString);
		}

		[Fact]
		[Trait("Region", "functions")]
		public void ToStringRepresentation_ShouldThrowIfTextTrailIsNull()
		{
			Assert.Throws<ArgumentNullException>(() =>
			{
				TextTrail.ToStringRepresentation(null, '/');
			});
		}

		[Fact]
		[Trait("Region", "functions")]
		public void FromStringRepresentation_ShouldReturnTextTrail()
		{
			string str = "seg1+seg2+seg3";
			TextTrail expectedTrail = new TextTrail("seg1", "seg2", "seg3");
			TextTrail actualTrail = TextTrail.FromStringRepresentation(str, '+');
			Assert.Equal(expectedTrail.Segments, actualTrail.Segments);
		}

		[Fact]
		[Trait("Region", "functions")]
		public void FromStringRepresentation_ShouldHandleSpecialCharacters()
		{
			string str = "seg++1+seg\\2+seg3";
			TextTrail expectedTrail = new TextTrail("seg+1", "seg\\2", "seg3");
			TextTrail actualTrail = TextTrail.FromStringRepresentation(str, '+');
			Assert.Equal(expectedTrail.Segments, actualTrail.Segments);
		}
		#endregion

		#region equality tests
		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldReturnTrueForIndependentlyConstructedTrailsWithTheSameSegments()
		{
			TextTrail original = new TextTrail("game", "scoring");
			TextTrail reconstructed = new TextTrail("game").Append("scoring");

			Assert.True(original.Equals(reconstructed));
			Assert.True(reconstructed.Equals(original));
			Assert.True(original.Equals((object)reconstructed));
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldReturnTrueForIndependentlyConstructedSingleSegmentTrails()
		{
			TextTrail left = new TextTrail("game");
			TextTrail right = new TextTrail("game");

			Assert.True(left.Equals(right));
			Assert.True(right.Equals(left));
			Assert.Equal(left.GetHashCode(), right.GetHashCode());
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldReturnTrueAfterPackUnpackRoundTrip()
		{
			IPiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterCorePackRats();

			TextTrail original = new TextTrail("game", "scoring");
			TextTrail reconstructed = new TextTrail("game").Append("scoring");
			Code packedOriginal = piedPiper.PackModel(original, CoreSchema.TextTrail);
			Code packedReconstructed = piedPiper.PackModel(reconstructed, CoreSchema.TextTrail);
			TextTrail unpacked = piedPiper.UnpackModel<TextTrail>(packedOriginal, CoreSchema.TextTrail);

			Assert.Equal(packedOriginal, packedReconstructed);
			Assert.Equal(packedOriginal.ToByteArray(), packedReconstructed.ToByteArray());
			Assert.True(original.Equals(unpacked));
			Assert.Equal(
				original.GetMultihash(MultihashAlgorithm.Sha256),
				unpacked.GetMultihash(MultihashAlgorithm.Sha256)
			);
			Assert.Equal(
				"bciqljmh4xwslot4f53thzef6haaqw2ytweiny4dlcofj66zejnqlm6y",
				new TextTrail("one", "two", "three").GetMultihash(MultihashAlgorithm.Sha256).ToMultibaseString()
			);
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void GetHashCode_ShouldReturnEqualHashCodesForEqualTrails()
		{
			TextTrail original = new TextTrail("game", "scoring");
			TextTrail reconstructed = new TextTrail("game").Append("scoring");

			Assert.Equal(original.GetHashCode(), reconstructed.GetHashCode());
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void HashSet_ShouldFindIndependentlyConstructedEqualTrail()
		{
			TextTrail original = new TextTrail("game", "scoring");
			TextTrail reconstructed = new TextTrail("game").Append("scoring");
			HashSet<TextTrail> keys = new HashSet<TextTrail> { original };

			Assert.Contains(reconstructed, keys);
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Dictionary_ShouldFindIndependentlyConstructedEqualTrail()
		{
			TextTrail original = new TextTrail("game", "scoring");
			TextTrail reconstructed = new TextTrail("game").Append("scoring");
			Dictionary<TextTrail, string> tokens = new Dictionary<TextTrail, string>();
			tokens[original] = "game-scoring";

			string token;
			Assert.True(tokens.TryGetValue(reconstructed, out token));
			Assert.Equal("game-scoring", token);
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Tokenizer_ShouldFindIndependentlyConstructedEqualTrail()
		{
			TextTrail original = new TextTrail("game", "scoring");
			TextTrail reconstructed = new TextTrail("game").Append("scoring");
			Tokenizer<TextTrail> tokenizer = new Tokenizer<TextTrail>();
			Code token = tokenizer.AllocateNextToken(original);

			Assert.True(tokenizer.IsModelTokenized(reconstructed));
			Assert.Equal(token, tokenizer.GetToken(reconstructed));
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldReturnFalseForNull()
		{
			TextTrail trail = new TextTrail("game", "scoring");

			Assert.False(trail.Equals((TextTrail)null));
			Assert.False(trail.Equals((object)null));
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldReturnFalseForDifferentType()
		{
			TextTrail trail = new TextTrail("game", "scoring");

			Assert.False(trail.Equals("game/scoring"));
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldBeCaseSensitive()
		{
			TextTrail upper = new TextTrail("Game");
			TextTrail lower = new TextTrail("game");

			Assert.False(upper.Equals(lower));
			Assert.False(lower.Equals(upper));
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldRespectSegmentOrder()
		{
			TextTrail forward = new TextTrail("a", "b");
			TextTrail reversed = new TextTrail("b", "a");

			Assert.False(forward.Equals(reversed));
			Assert.False(reversed.Equals(forward));
		}

		[Fact]
		[Trait("Region", "object methods")]
		public void Equals_ShouldRespectSegmentBoundariesEvenWhenRenderedStringsMatch()
		{
			TextTrail left = new TextTrail("a/", "b");
			TextTrail right = new TextTrail("a", "/b");

			Assert.Equal("a///b", left.ToString());
			Assert.Equal("a///b", right.ToString());
			Assert.False(left.Equals(right));
			Assert.False(right.Equals(left));
		}
		#endregion
	}
}
