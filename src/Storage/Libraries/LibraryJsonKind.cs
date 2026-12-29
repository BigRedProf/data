namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Kinds supported by the strict Library JSON subset.
	/// </summary>
	internal enum LibraryJsonKind
	{
		/// <summary>
		/// JSON null.
		/// </summary>
		Null = 1,

		/// <summary>
		/// JSON true or false.
		/// </summary>
		Boolean = 2,

		/// <summary>
		/// JSON string.
		/// </summary>
		String = 3,

		/// <summary>
		/// JSON array.
		/// </summary>
		Array = 4,

		/// <summary>
		/// JSON object.
		/// </summary>
		Object = 5
	}
}
