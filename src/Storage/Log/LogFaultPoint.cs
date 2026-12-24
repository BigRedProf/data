namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Named append and read boundaries that rehearsals can pause or fail without sleeping.
	/// </summary>
	internal enum LogFaultPoint
	{
		/// <summary>
		/// After argument checks and before the append mutates committed state.
		/// </summary>
		BeforeAppend = 1,

		/// <summary>
		/// After the append has published committed bits and before the success result is returned.
		/// </summary>
		AfterAppend = 2,

		/// <summary>
		/// Before a committed read copies bits.
		/// </summary>
		BeforeRead = 3,

		/// <summary>
		/// After a committed read has copied bits and before the result is returned.
		/// </summary>
		AfterRead = 4
	}
}
