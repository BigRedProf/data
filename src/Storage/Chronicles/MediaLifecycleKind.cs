namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Lifecycle decisions recorded on MediaResourceHistory.
	/// </summary>
	internal enum MediaLifecycleKind
	{
		/// <summary>
		/// Identify an intended recording. Creates no retention claim.
		/// </summary>
		Plan = 1,

		/// <summary>
		/// Associate a resource with a verified Code. Begins the preservation claim.
		/// </summary>
		Record = 2,

		/// <summary>
		/// Commit the resource for ordinary application use.
		/// </summary>
		Create = 3,

		/// <summary>
		/// Remove the resource from ordinary use while retaining its claim.
		/// </summary>
		Delete = 4,

		/// <summary>
		/// End this resource ID's retention claim and record the removal obligation.
		/// </summary>
		Destroy = 5
	}
}
