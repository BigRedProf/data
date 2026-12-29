using BigRedProf.Data.Storage.Log;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log
{
	public class LogSegmentMathTests
	{
		#region segment arithmetic tests
		[Fact]
		public void ExactFillDoesNotCreateAnEmptySegment()
		{
			Assert.Equal(1, LogSegmentMath.GetSealedSegmentCount(8, 8));
			Assert.Equal(0, LogSegmentMath.GetSealedSegmentCount(7, 8));
			Assert.Equal(2, LogSegmentMath.GetSealedSegmentCount(16, 8));
		}

		[Theory]
		[InlineData(1)]
		[InlineData(7)]
		[InlineData(8)]
		[InlineData(9)]
		[InlineData(31)]
		public void SegmentNumberUsesIntegerDivision(long capacity)
		{
			Assert.Equal(0, LogSegmentMath.GetSegmentNumber(0, capacity));
			Assert.Equal(0, LogSegmentMath.GetSegmentNumber(capacity - 1, capacity));
			Assert.Equal(1, LogSegmentMath.GetSegmentNumber(capacity, capacity));
		}

		[Fact]
		public void OffsetsBeyondThirtyTwoBitsRemainExact()
		{
			long offset = 1L << 33;
			Assert.Equal(offset / 8, LogSegmentMath.GetSegmentNumber(offset, 8));
			Assert.Equal(offset + 5, LogSegmentMath.AddBitCount(offset, 5));
		}

		[Fact]
		public void OverflowingOffsetsAreRejected()
		{
			Assert.Throws<LogInvalidRangeException>(
				() =>
				{
					LogSegmentMath.AddBitCount(long.MaxValue, 1);
				}
			);
		}
		#endregion
	}
}
