using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// A Library-qualified local resource reference of the form <c>libraryId:resourceRef</c>.
	/// </summary>
	internal sealed class QualifiedResourceRef : IEquatable<QualifiedResourceRef>
	{
		#region constructors
		/// <summary>
		/// Creates a qualified reference.
		/// </summary>
		/// <param name="libraryId">The Library identifier. Must be a non-empty local identifier.</param>
		/// <param name="resourceRef">The local resource reference. Must be a non-empty local identifier.</param>
		public QualifiedResourceRef(
			string libraryId,
			string resourceRef
		)
		{
			LibraryIdentifier.Validate(libraryId, nameof(libraryId));
			LibraryIdentifier.Validate(resourceRef, nameof(resourceRef));
			LibraryId = libraryId;
			ResourceRef = resourceRef;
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
		/// The stable local reference within that Library.
		/// </summary>
		public string ResourceRef
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Formats the qualified reference as <c>libraryId:resourceRef</c>.
		/// </summary>
		/// <returns>The canonical qualified reference.</returns>
		public string ToQualifiedString()
		{
			return LibraryId + ":" + ResourceRef;
		}

		/// <summary>
		/// Parses a qualified reference. Both sides must be non-empty local identifiers.
		/// </summary>
		/// <param name="qualifiedRef">The qualified reference. Must not be null.</param>
		/// <returns>The parsed reference.</returns>
		public static QualifiedResourceRef Parse(string qualifiedRef)
		{
			if(qualifiedRef == null)
				throw new ArgumentNullException(nameof(qualifiedRef));
			if(string.IsNullOrWhiteSpace(qualifiedRef))
			{
				throw new ArgumentException(
					"Qualified resource reference cannot be null or whitespace.",
					nameof(qualifiedRef)
				);
			}

			int separatorIndex = qualifiedRef.IndexOf(':');
			if(separatorIndex <= 0 || separatorIndex == qualifiedRef.Length - 1)
			{
				throw new ArgumentException(
					"Qualified resource reference must be libraryId:resourceRef.",
					nameof(qualifiedRef)
				);
			}

			if(qualifiedRef.IndexOf(':', separatorIndex + 1) >= 0)
			{
				throw new ArgumentException(
					"Qualified resource reference must contain exactly one ':' separator.",
					nameof(qualifiedRef)
				);
			}

			string libraryId = qualifiedRef.Substring(0, separatorIndex);
			string resourceRef = qualifiedRef.Substring(separatorIndex + 1);
			return new QualifiedResourceRef(libraryId, resourceRef);
		}

		/// <summary>
		/// Returns true when both references name the same Library and local resource.
		/// </summary>
		/// <param name="other">The other reference, or null.</param>
		/// <returns>True when the references are equal.</returns>
		public bool Equals(QualifiedResourceRef? other)
		{
			if(other == null)
				return false;

			if(!string.Equals(LibraryId, other.LibraryId, StringComparison.Ordinal))
				return false;

			return string.Equals(ResourceRef, other.ResourceRef, StringComparison.Ordinal);
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			return Equals(obj as QualifiedResourceRef);
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			return HashCode.Combine(LibraryId, ResourceRef);
		}

		/// <inheritdoc/>
		public override string ToString()
		{
			return ToQualifiedString();
		}
		#endregion
	}
}
