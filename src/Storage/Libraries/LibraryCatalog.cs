using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using StorageVault = BigRedProf.Data.Storage.Vault.Vault;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Catalog of physical Libraries. Qualified references resolve across Libraries.
	/// An unreachable catalog throws rather than appearing empty.
	/// </summary>
	internal sealed class LibraryCatalog
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<string, Library> _libraries;
		private LibraryAvailability _availability;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty catalog.
		/// </summary>
		public LibraryCatalog()
		{
			_gate = new object();
			_libraries = new Dictionary<string, Library>(StringComparer.Ordinal);
			_availability = LibraryAvailability.Online;
		}
		#endregion

		#region properties
		/// <summary>
		/// Whether this catalog is currently reachable.
		/// </summary>
		public LibraryAvailability Availability
		{
			get
			{
				lock(_gate)
				{
					return _availability;
				}
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Marks the catalog online or offline. Offline is distinct from an empty catalog.
		/// </summary>
		/// <param name="availability">The new availability.</param>
		public void SetAvailability(LibraryAvailability availability)
		{
			if(
				availability != LibraryAvailability.Online
				&& availability != LibraryAvailability.Offline
			)
			{
				throw new ArgumentOutOfRangeException(
					nameof(availability),
					"Availability must be Online or Offline."
				);
			}

			lock(_gate)
			{
				_availability = availability;
			}
		}

		/// <summary>
		/// Registers a Library. Duplicate Library identifiers are rejected.
		/// </summary>
		/// <param name="library">The Library. Must not be null.</param>
		public void RegisterLibrary(Library library)
		{
			if(library == null)
				throw new ArgumentNullException(nameof(library));

			lock(_gate)
			{
				if(_libraries.ContainsKey(library.LibraryId))
				{
					throw new LibraryDuplicateRegistrationException(
						"Library '" + library.LibraryId + "' is already registered."
					);
				}

				_libraries.Add(library.LibraryId, library);
			}
		}

		/// <summary>
		/// Returns a registered Library.
		/// </summary>
		/// <param name="libraryId">The Library identifier. Must be non-empty.</param>
		/// <returns>The Library.</returns>
		public Library GetLibrary(string libraryId)
		{
			lock(_gate)
			{
				ThrowIfCatalogUnavailableUnlocked();
				return GetLibraryUnlocked(libraryId);
			}
		}

		/// <summary>
		/// Lists registered Library identifiers. An unreachable catalog throws.
		/// </summary>
		/// <returns>The Library identifiers, ordered ordinally.</returns>
		public IReadOnlyList<string> ListLibraryIds()
		{
			lock(_gate)
			{
				ThrowIfCatalogUnavailableUnlocked();

				List<string> libraryIds = new List<string>(_libraries.Keys);
				libraryIds.Sort(StringComparer.Ordinal);
				return libraryIds.ToArray();
			}
		}

		/// <summary>
		/// Lists registered resources across every Library. Provider settings are omitted.
		/// An unreachable catalog throws rather than returning an empty list.
		/// </summary>
		/// <returns>The discovery entries.</returns>
		public IReadOnlyList<LibraryResourceEntry> ListResources()
		{
			lock(_gate)
			{
				ThrowIfCatalogUnavailableUnlocked();

				List<string> libraryIds = new List<string>(_libraries.Keys);
				libraryIds.Sort(StringComparer.Ordinal);

				List<LibraryResourceEntry> entries = new List<LibraryResourceEntry>();
				for(int i = 0; i < libraryIds.Count; ++i)
				{
					Library library = _libraries[libraryIds[i]];
					IReadOnlyList<LibraryResourceEntry> libraryEntries = library.ListResources();
					for(int j = 0; j < libraryEntries.Count; ++j)
						entries.Add(libraryEntries[j]);
				}

				return entries.ToArray();
			}
		}

		/// <summary>
		/// Resolves a qualified reference to its discovery entry.
		/// </summary>
		/// <param name="qualifiedRef">The qualified reference. Must not be null.</param>
		/// <returns>The discovery entry.</returns>
		public LibraryResourceEntry Resolve(QualifiedResourceRef qualifiedRef)
		{
			if(qualifiedRef == null)
				throw new ArgumentNullException(nameof(qualifiedRef));

			Library library = GetLibrary(qualifiedRef.LibraryId);
			return library.Resolve(qualifiedRef.ResourceRef);
		}

		/// <summary>
		/// Opens a Log by qualified reference.
		/// </summary>
		/// <param name="qualifiedRef">The qualified reference. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A consumer handle bound to the stored replica.</returns>
		public ValueTask<ILog> OpenLogAsync(
			QualifiedResourceRef qualifiedRef,
			CancellationToken cancellationToken = default
		)
		{
			if(qualifiedRef == null)
				throw new ArgumentNullException(nameof(qualifiedRef));

			Library library = GetLibrary(qualifiedRef.LibraryId);
			return library.OpenLogAsync(qualifiedRef.ResourceRef, cancellationToken);
		}

		/// <summary>
		/// Opens a Vault by qualified reference.
		/// </summary>
		/// <param name="qualifiedRef">The qualified reference. Must not be null.</param>
		/// <returns>A Vault handle over the bound provider.</returns>
		public StorageVault OpenVault(QualifiedResourceRef qualifiedRef)
		{
			if(qualifiedRef == null)
				throw new ArgumentNullException(nameof(qualifiedRef));

			Library library = GetLibrary(qualifiedRef.LibraryId);
			return library.OpenVault(qualifiedRef.ResourceRef);
		}

		/// <summary>
		/// Exports the physical inventory for a persistent manifest.
		/// </summary>
		/// <returns>The manifest Library records, ordered by Library identifier.</returns>
		internal IReadOnlyList<LibraryManifestLibrary> ExportManifestLibraries()
		{
			lock(_gate)
			{
				List<string> libraryIds = new List<string>(_libraries.Keys);
				libraryIds.Sort(StringComparer.Ordinal);

				LibraryManifestLibrary[] libraries = new LibraryManifestLibrary[libraryIds.Count];
				for(int i = 0; i < libraryIds.Count; ++i)
				{
					Library library = _libraries[libraryIds[i]];
					libraries[i] = new LibraryManifestLibrary(
						library.LibraryId,
						library.ExportManifestResources()
					);
				}

				return libraries;
			}
		}

		/// <summary>
		/// Rebuilds a catalog from a manifest. Live providers are not attached.
		/// </summary>
		/// <param name="libraries">The manifest Libraries. Must not be null.</param>
		/// <returns>The catalog with unbound registrations.</returns>
		internal static LibraryCatalog FromManifestLibraries(
			IReadOnlyList<LibraryManifestLibrary> libraries
		)
		{
			if(libraries == null)
				throw new ArgumentNullException(nameof(libraries));

			LibraryCatalog catalog = new LibraryCatalog();
			for(int i = 0; i < libraries.Count; ++i)
			{
				LibraryManifestLibrary manifestLibrary = libraries[i];
				if(manifestLibrary == null)
				{
					throw new LibraryManifestException(
						"Manifest Library entries cannot be null."
					);
				}

				Library library = new Library(manifestLibrary.LibraryId);
				IReadOnlyList<LibraryManifestResource> resources = manifestLibrary.Resources;
				for(int j = 0; j < resources.Count; ++j)
				{
					LibraryManifestResource resource = resources[j];
					if(resource == null)
					{
						throw new LibraryManifestException(
							"Manifest resource entries cannot be null."
						);
					}

					if(resource.Kind == LibraryResourceKind.Log)
					{
						library.RegisterUnboundLog(
							resource.ResourceRef,
							resource.ProviderKind,
							resource.BindingId
						);
					}
					else if(resource.Kind == LibraryResourceKind.Vault)
					{
						library.RegisterUnboundVault(
							resource.ResourceRef,
							resource.ProviderKind,
							resource.BindingId
						);
					}
					else
					{
						throw new LibraryManifestException(
							"Manifest resource kind is invalid."
						);
					}
				}

				catalog.RegisterLibrary(library);
			}

			return catalog;
		}
		#endregion

		#region private methods
		private Library GetLibraryUnlocked(string libraryId)
		{
			LibraryIdentifier.Validate(libraryId, nameof(libraryId));

			Library? library;
			if(!_libraries.TryGetValue(libraryId, out library) || library == null)
			{
				throw new LibraryNotFoundException(
					"Library '" + libraryId + "' is not registered."
				);
			}

			return library;
		}

		private void ThrowIfCatalogUnavailableUnlocked()
		{
			if(_availability != LibraryAvailability.Online)
			{
				throw new LibraryUnavailableException(
					"The Library catalog is unreachable."
				);
			}
		}
		#endregion
	}
}
