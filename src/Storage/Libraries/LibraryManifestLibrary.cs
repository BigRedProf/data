using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// One Library and its physical resources in a persistent manifest.
	/// </summary>
	internal sealed class LibraryManifestLibrary
	{
		#region constructors
		/// <summary>
		/// Creates a manifest Library record.
		/// </summary>
		/// <param name="libraryId">The Library identifier. Must be non-empty.</param>
		/// <param name="resources">The physical resources. Must not be null.</param>
		public LibraryManifestLibrary(
			string libraryId,
			IReadOnlyList<LibraryManifestResource> resources
		)
		{
			LibraryIdentifier.Validate(libraryId, nameof(libraryId));
			if(resources == null)
				throw new ArgumentNullException(nameof(resources));

			LibraryId = libraryId;
			Resources = resources;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Library identifier.
		/// </summary>
		public string LibraryId
		{
			get;
		}

		/// <summary>
		/// The physical resources registered in this Library.
		/// </summary>
		public IReadOnlyList<LibraryManifestResource> Resources
		{
			get;
		}
		#endregion
	}
}
