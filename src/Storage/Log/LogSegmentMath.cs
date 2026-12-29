using System;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Checked segment arithmetic for log offsets and lengths.
	/// </summary>
	internal static class LogSegmentMath
	{
		#region functions
		/// <summary>
		/// Returns the zero-based segment number that contains <paramref name="bitOffset"/>.
		/// </summary>
		/// <param name="bitOffset">The bit offset. Must be nonnegative.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <returns>The segment number.</returns>
		public static long GetSegmentNumber(
			long bitOffset,
			long segmentCapacityBits
		)
		{
			ValidateCapacity(segmentCapacityBits);

			if(bitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Bit offset cannot be negative."
				);
			}

			return bitOffset / segmentCapacityBits;
		}

		/// <summary>
		/// Returns the number of sealed segments at the given committed length.
		/// An exact multiple does not create an extra empty segment.
		/// </summary>
		/// <param name="committedBitLength">The committed length. Must be nonnegative.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <returns>The sealed segment count.</returns>
		public static long GetSealedSegmentCount(
			long committedBitLength,
			long segmentCapacityBits
		)
		{
			ValidateCapacity(segmentCapacityBits);

			if(committedBitLength < 0)
			{
				throw new LogInvalidRangeException(
					"Committed length cannot be negative."
				);
			}

			return committedBitLength / segmentCapacityBits;
		}

		/// <summary>
		/// Returns true when the segment is fully committed.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <param name="committedBitLength">The committed length.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <returns>True when the segment is sealed.</returns>
		public static bool IsSegmentSealed(
			long segmentNumber,
			long committedBitLength,
			long segmentCapacityBits
		)
		{
			if(segmentNumber < 0)
			{
				throw new LogInvalidRangeException(
					"Segment number cannot be negative."
				);
			}

			long sealedCount = GetSealedSegmentCount(committedBitLength, segmentCapacityBits);
			return segmentNumber < sealedCount;
		}

		/// <summary>
		/// Returns the inclusive start offset of a segment.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <returns>The start offset.</returns>
		public static long GetSegmentStartOffset(
			long segmentNumber,
			long segmentCapacityBits
		)
		{
			ValidateCapacity(segmentCapacityBits);

			if(segmentNumber < 0)
			{
				throw new LogInvalidRangeException(
					"Segment number cannot be negative."
				);
			}

			try
			{
				return checked(segmentNumber * segmentCapacityBits);
			}
			catch(OverflowException exception)
			{
				throw new LogInvalidRangeException(
					"The segment start offset overflowed.",
					exception
				);
			}
		}

		/// <summary>
		/// Adds a bit count to an offset using checked arithmetic.
		/// </summary>
		/// <param name="bitOffset">The starting offset.</param>
		/// <param name="bitCount">The nonnegative bit count to add.</param>
		/// <returns>The exclusive end offset.</returns>
		public static long AddBitCount(
			long bitOffset,
			long bitCount
		)
		{
			if(bitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Bit offset cannot be negative."
				);
			}

			if(bitCount < 0)
			{
				throw new LogInvalidRangeException(
					"Bit count cannot be negative."
				);
			}

			try
			{
				return checked(bitOffset + bitCount);
			}
			catch(OverflowException exception)
			{
				throw new LogInvalidRangeException(
					"The resulting bit offset overflowed.",
					exception
				);
			}
		}
		#endregion

		#region private methods
		private static void ValidateCapacity(long segmentCapacityBits)
		{
			if(segmentCapacityBits <= 0)
			{
				throw new LogInvalidRangeException(
					"Segment capacity must be a positive bit count."
				);
			}
		}
		#endregion
	}
}
