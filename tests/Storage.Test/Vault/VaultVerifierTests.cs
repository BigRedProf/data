using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Vault;
using System;
using Xunit;

namespace BigRedProf.Data.StorageTest
{
	public class VaultVerifierTests
	{
		#region functions
		[Fact]
		public void ComputeIdentity_MatchesFromCode_ForFixedLengthsIncludingPartialBytes()
		{
			int[] lengths = new int[] { 0, 1, 7, 8, 9, 15, 16, 17 };
			for (int i = 0; i < lengths.Length; ++i)
			{
				Code code = CreateDeterministicCode(lengths[i]);
				byte[] packedBytes = VaultBitTransfer.PackCode(code);
				Multihash expected = Multihash.FromCode(code, MultihashAlgorithm.Sha256);
				Multihash actual = VaultVerifier.ComputeIdentity(packedBytes, code.Length);

				Assert.Equal(expected, actual);
				Assert.True(VaultVerifier.Matches(expected, packedBytes, code.Length));
			}
		}

		[Fact]
		public void ComputeIdentity_DistinguishesTrailingZeroBitsByExactLength()
		{
			Code shorter = new Code("100");
			Code longer = new Code("1000");
			byte[] shorterBytes = VaultBitTransfer.PackCode(shorter);
			byte[] longerBytes = VaultBitTransfer.PackCode(longer);

			Multihash shorterId = VaultVerifier.ComputeIdentity(shorterBytes, shorter.Length);
			Multihash longerId = VaultVerifier.ComputeIdentity(longerBytes, longer.Length);

			Assert.Equal(Multihash.FromCode(shorter, MultihashAlgorithm.Sha256), shorterId);
			Assert.Equal(Multihash.FromCode(longer, MultihashAlgorithm.Sha256), longerId);
			Assert.NotEqual(shorterId, longerId);
		}

		[Fact]
		public void IncrementalHasher_MatchesFromCode_WhenFedOneByteAtATime()
		{
			Code code = new Code("1011001110001");
			byte[] packedBytes = VaultBitTransfer.PackCode(code);
			Multihash expected = Multihash.FromCode(code, MultihashAlgorithm.Sha256);

			using (VaultVerifier.VaultIdentityHasher hasher = new VaultVerifier.VaultIdentityHasher(MultihashAlgorithm.Sha256))
			{
				for (int i = 0; i < packedBytes.Length; ++i)
					hasher.AppendPackedBytes(packedBytes, i, 1);

				byte[] digest = hasher.FinalizeDigest(code.Length);
				Multihash actual = VaultVerifier.MultihashFromDigest(digest, MultihashAlgorithm.Sha256);
				Assert.Equal(expected, actual);
			}
		}

		[Fact]
		public void Matches_ReturnsFalse_WhenBitsAreDamaged()
		{
			Code code = new Code("10110011");
			byte[] packedBytes = VaultBitTransfer.PackCode(code);
			Multihash id = Multihash.FromCode(code, MultihashAlgorithm.Sha256);
			packedBytes[0] ^= 0x01;

			Assert.False(VaultVerifier.Matches(id, packedBytes, code.Length));
		}

		[Fact]
		public void RequireMatch_ThrowsIntegrity_WhenLengthDiffers()
		{
			Code code = new Code("10110011");
			byte[] packedBytes = VaultBitTransfer.PackCode(code);
			Multihash id = Multihash.FromCode(code, MultihashAlgorithm.Sha256);

			Assert.Throws<VaultIntegrityException>(
				delegate()
				{
					VaultVerifier.RequireMatch(id, packedBytes, 7);
				}
			);
		}

		[Fact]
		public void EnsureSupportedAlgorithm_RejectsUnknownProfiles()
		{
			Assert.Throws<ArgumentException>(
				delegate()
				{
					VaultVerifier.EnsureSupportedAlgorithm((MultihashAlgorithm)0x13);
				}
			);
		}

		[Fact]
		public void PackedByteCount64_SupportsLengthsBeyondIntMaxValueBytes()
		{
			long bitLength = ((long)int.MaxValue + 1L) * 8L;
			Assert.Equal((long)int.MaxValue + 1L, VaultBitTransfer.GetPackedByteCount64(bitLength));
			Assert.Throws<ArgumentOutOfRangeException>(
				delegate()
				{
					VaultBitTransfer.GetPackedByteCount(bitLength);
				}
			);
		}

		[Fact]
		public void FinalizeDigest_DoesNotRejectHugeBitLengthWith32BitPackedCount()
		{
			long bitLength = ((long)int.MaxValue + 1L) * 8L;
			using (VaultVerifier.VaultIdentityHasher hasher = new VaultVerifier.VaultIdentityHasher(MultihashAlgorithm.Sha256))
			{
				Assert.Throws<VaultIntegrityException>(
					delegate()
					{
						hasher.FinalizeDigest(bitLength);
					}
				);
			}
		}

		private static Code CreateDeterministicCode(int length)
		{
			if (length == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(length);
			for (int i = 0; i < length; ++i)
			{
				if ((i % 3) == 0 || i == length - 1)
					builder[i] = 1;
			}

			return builder.Build();
		}
		#endregion
	}
}
