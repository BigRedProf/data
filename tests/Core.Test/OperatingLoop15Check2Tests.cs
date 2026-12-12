using Xunit;

namespace BigRedProf.Data.Test
{
	public class OperatingLoop15Check2Tests
	{
		#region methods
		[Fact]
		[Trait("Region", "methods")]
		public void IntentionalFailure_ShouldFailUntilReverted()
		{
			// operating-loop #15 check 2, intentional failure, will be reverted
			Assert.False(true);
		}
		#endregion
	}
}
