using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// One physical inventory record in a Library manifest. Writer tokens and
	/// provider secrets are not part of this record.
	/// </summary>
	internal sealed class LibraryManifestResource
	{
		#region constructors
		/// <summary>
		/// Creates a manifest resource record.
		/// </summary>
		/// <param name="resourceRef">The local resource reference. Must be non-empty.</param>
		/// <param name="kind">The resource kind.</param>
		/// <param name="providerKind">The opaque provider kind. Must be non-empty.</param>
		/// <param name="bindingId">The opaque binding identifier. Must be non-empty.</param>
		public LibraryManifestResource(
			string resourceRef,
			LibraryResourceKind kind,
			string providerKind,
			string bindingId
		)
		{
			LibraryIdentifier.Validate(resourceRef, nameof(resourceRef));
			LibraryIdentifier.Validate(providerKind, nameof(providerKind));
			LibraryIdentifier.Validate(bindingId, nameof(bindingId));

			if(kind != LibraryResourceKind.Log && kind != LibraryResourceKind.Vault)
			{
				throw new ArgumentOutOfRangeException(
					nameof(kind),
					"Resource kind must be Log or Vault."
				);
			}

			ResourceRef = resourceRef;
			Kind = kind;
			ProviderKind = providerKind;
			BindingId = bindingId;
		}
		#endregion

		#region properties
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
		/// The opaque provider kind.
		/// </summary>
		public string ProviderKind
		{
			get;
		}

		/// <summary>
		/// The opaque binding identifier.
		/// </summary>
		public string BindingId
		{
			get;
		}
		#endregion
	}
}
