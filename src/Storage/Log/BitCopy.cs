using System;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Copies ranges of packed bits a byte at a time, whatever their alignment.
	/// </summary>
	internal static class BitCopy
	{
		#region functions
		/// <summary>
		/// Copies <paramref name="bitCount"/> bits. Destination bits outside the range are preserved.
		/// </summary>
		/// <param name="source">The packed source bytes.</param>
		/// <param name="sourceBit">The first source bit.</param>
		/// <param name="destination">The packed destination bytes.</param>
		/// <param name="destinationBit">The first destination bit.</param>
		/// <param name="bitCount">The number of bits to copy.</param>
		public static void Copy(
			ReadOnlySpan<byte> source,
			long sourceBit,
			Span<byte> destination,
			long destinationBit,
			long bitCount
		)
		{
			while(bitCount > 0 && destinationBit % 8 != 0)
			{
				CopyBit(source, sourceBit, destination, destinationBit);
				++sourceBit;
				++destinationBit;
				--bitCount;
			}

			int byteCount = (int)(bitCount / 8);
			int sourceByte = (int)(sourceBit / 8);
			int destinationByte = (int)(destinationBit / 8);
			int shift = (int)(sourceBit % 8);
			if(shift == 0)
			{
				source.Slice(sourceByte, byteCount).CopyTo(destination.Slice(destinationByte));
			}
			else
			{
				for(int i = 0; i < byteCount; ++i)
				{
					destination[destinationByte + i] = (byte)(
						(source[sourceByte + i] >> shift)
						| (source[sourceByte + i + 1] << (8 - shift))
					);
				}
			}

			sourceBit += byteCount * 8L;
			destinationBit += byteCount * 8L;
			bitCount -= byteCount * 8L;
			while(bitCount > 0)
			{
				CopyBit(source, sourceBit, destination, destinationBit);
				++sourceBit;
				++destinationBit;
				--bitCount;
			}
		}
		#endregion

		#region private functions
		private static void CopyBit(
			ReadOnlySpan<byte> source,
			long sourceBit,
			Span<byte> destination,
			long destinationBit
		)
		{
			int bit = (source[(int)(sourceBit / 8)] >> (int)(sourceBit % 8)) & 1;
			int index = (int)(destinationBit / 8);
			int position = (int)(destinationBit % 8);
			destination[index] = (byte)((destination[index] & ~(1 << position)) | (bit << position));
		}
		#endregion
	}
}
