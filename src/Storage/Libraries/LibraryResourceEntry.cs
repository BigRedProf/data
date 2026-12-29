using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// A discovery listing of one registered resource. Provider instances, settings,
	/// and secrets are omitted.
	/// </summary>
	internal sealed class LibraryResourceEntry
	{
		#region constructors
		/// <summary>
		/// Creates a discovery entry.
		/// </summary>
		/// <param name="libraryId">The Library identifier. Must be non-empty.</param>
		/// <param name="resourceRef">The local resource reference. Must be non-empty.</param>
		/// <param name="kind">The registered resource kind.</param>
		/// <param name="availability">The current availability.</param>
		public LibraryResourceEntry(
			string libraryId,
			string resourceRef,
			LibraryResourceKind kind,
			LibraryAvailability availability
		)
		{
			LibraryIdentifier.Validate(libraryId, nameof(libraryId));
			LibraryIdentifier.Validate(resourceRef, nameof(resourceRef));
			LibraryId = libraryId;
			ResourceRef = resourceRef;
			Kind = kind;
			Availability = availability;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Library that houses the resource.
		/// </summary>
		public string LibraryId
		{
			get;
		}

		/// <summary>
		/// The stable local reference.
		/// </summary>
		public string ResourceRef
		{
			get;
		}

		/// <summary>
		/// The registered resource kind.
		/// </summary>
		public LibraryResourceKind Kind
		{
			get;
		}

		/// <summary>
		/// Whether the resource is currently reachable.
		/// </summary>
		public LibraryAvailability Availability
		{
			get;
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override string ToString()
		{
			return LibraryId + ":" + ResourceRef + " (" + Kind + ", " + Availability + ")";
		}
		#endregion
	}
}
