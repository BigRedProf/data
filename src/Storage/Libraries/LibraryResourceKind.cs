namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// The physical resource kinds a Library can house.
	/// </summary>
	internal enum LibraryResourceKind
	{
		/// <summary>
		/// An append-only Log.
		/// </summary>
		Log = 1,

		/// <summary>
		/// A content-addressed Vault.
		/// </summary>
		Vault = 2
	}
}
