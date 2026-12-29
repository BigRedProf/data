namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Current phase of one media resource identity.
	/// </summary>
	internal enum MediaResourcePhase
	{
		/// <summary>
		/// Planned, with no retention claim.
		/// </summary>
		Planned = 1,

		/// <summary>
		/// Recorded and claimed, not yet created for ordinary use.
		/// </summary>
		Recorded = 2,

		/// <summary>
		/// Created for ordinary application use.
		/// </summary>
		Created = 3,

		/// <summary>
		/// Removed from ordinary use. The retention claim remains.
		/// </summary>
		Deleted = 4,

		/// <summary>
		/// This resource ID's claim has ended.
		/// </summary>
		Destroyed = 5
	}
}
