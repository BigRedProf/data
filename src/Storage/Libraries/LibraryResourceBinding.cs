using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Internal provider binding for one registered resource. Discovery never exposes this type.
	/// </summary>
	internal sealed class LibraryResourceBinding
	{
		#region constructors
		/// <summary>
		/// Creates a resource binding.
		/// </summary>
		/// <param name="resourceRef">The local resource reference. Must be non-empty.</param>
		/// <param name="kind">The resource kind.</param>
		/// <param name="providerKind">The opaque provider kind recorded in the manifest. Must be non-empty.</param>
		/// <param name="bindingId">The opaque binding identifier recorded in the manifest. Must be non-empty.</param>
		/// <param name="logProvider">The Log provider, or null when unbound.</param>
		/// <param name="logId">The Log identifier when <paramref name="kind"/> is Log.</param>
		/// <param name="vaultProvider">The Vault provider, or null when unbound.</param>
		public LibraryResourceBinding(
			string resourceRef,
			LibraryResourceKind kind,
			string providerKind,
			string bindingId,
			ILogProvider? logProvider,
			Guid logId,
			IVaultProvider? vaultProvider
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
			LogProvider = logProvider;
			LogId = logId;
			VaultProvider = vaultProvider;
			Availability = LibraryAvailability.Online;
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
		/// The opaque provider kind stored in the manifest.
		/// </summary>
		public string ProviderKind
		{
			get;
		}

		/// <summary>
		/// The opaque binding identifier stored in the manifest.
		/// </summary>
		public string BindingId
		{
			get;
		}

		/// <summary>
		/// The live Log provider, or null when the binding is stale.
		/// </summary>
		public ILogProvider? LogProvider
		{
			get;
			set;
		}

		/// <summary>
		/// The Log identifier used to open the bound replica.
		/// </summary>
		public Guid LogId
		{
			get;
			set;
		}

		/// <summary>
		/// The live Vault provider, or null when the binding is stale.
		/// </summary>
		public IVaultProvider? VaultProvider
		{
			get;
			set;
		}

		/// <summary>
		/// Whether this resource is currently reachable.
		/// </summary>
		public LibraryAvailability Availability
		{
			get;
			set;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns true when a live provider is attached for this binding's kind.
		/// </summary>
		/// <returns>True when the live binding is present.</returns>
		public bool HasLiveProvider()
		{
			if(Kind == LibraryResourceKind.Log)
				return LogProvider != null && LogId != Guid.Empty;

			return VaultProvider != null;
		}

		/// <summary>
		/// Builds a discovery entry that hides provider settings.
		/// </summary>
		/// <param name="libraryId">The owning Library identifier.</param>
		/// <returns>The discovery entry.</returns>
		public LibraryResourceEntry ToDiscoveryEntry(string libraryId)
		{
			return new LibraryResourceEntry(
				libraryId,
				ResourceRef,
				Kind,
				Availability
			);
		}
		#endregion
	}
}
