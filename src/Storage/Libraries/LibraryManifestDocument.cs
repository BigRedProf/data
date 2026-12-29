using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Parsed physical inventory and application bindings from a Library manifest.
	/// </summary>
	internal sealed class LibraryManifestDocument
	{
		#region constructors
		/// <summary>
		/// Creates a manifest document.
		/// </summary>
		/// <param name="libraries">The physical Libraries. Must not be null.</param>
		/// <param name="bindings">The application bindings. Must not be null.</param>
		public LibraryManifestDocument(
			IReadOnlyList<LibraryManifestLibrary> libraries,
			IReadOnlyList<CopyBinding> bindings
		)
		{
			if(libraries == null)
				throw new ArgumentNullException(nameof(libraries));
			if(bindings == null)
				throw new ArgumentNullException(nameof(bindings));

			Libraries = libraries;
			Bindings = bindings;
		}
		#endregion

		#region properties
		/// <summary>
		/// The physical Libraries.
		/// </summary>
		public IReadOnlyList<LibraryManifestLibrary> Libraries
		{
			get;
		}

		/// <summary>
		/// The application copy bindings.
		/// </summary>
		public IReadOnlyList<CopyBinding> Bindings
		{
			get;
		}
		#endregion
	}
}
