namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Explicit reachability of a Library, resource, or copy.
	/// </summary>
	internal enum LibraryAvailability
	{
		/// <summary>
		/// The entry is registered and currently reachable.
		/// </summary>
		Online = 1,

		/// <summary>
		/// The entry is registered but currently unreachable or disconnected.
		/// </summary>
		Offline = 2
	}
}
