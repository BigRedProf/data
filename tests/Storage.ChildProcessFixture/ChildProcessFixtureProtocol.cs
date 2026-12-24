using BigRedProf.Data.Core;

namespace BigRedProf.Data.Storage.ChildProcessFixture
{
	/// <summary>
	/// The fixed bit patterns and stdout lines shared between the child process
	/// (<see cref="Program"/>) and the parent test that launches and kills it, so
	/// the two sides cannot silently drift apart.
	/// </summary>
	public static class ChildProcessFixtureProtocol
	{
		#region constants
		public const string FirstTransactionBits = "10110011";
		public const string SecondTransactionBits = "0101";
		public const string DoomedTransactionBits = "111100";

		public static readonly Code FirstTransaction = new Code(FirstTransactionBits);
		public static readonly Code SecondTransaction = new Code(SecondTransactionBits);
		public static readonly Code DoomedTransaction = new Code(DoomedTransactionBits);

		public const string FirstTransactionCommittedLine = "FIRST-COMMITTED";
		public const string SecondTransactionCommittedLine = "SECOND-COMMITTED";
		public const string PausedLine = "PAUSED";

		public const string ExecutableFileName = "BigRedProf.Data.Storage.ChildProcessFixture.dll";
		#endregion
	}
}
