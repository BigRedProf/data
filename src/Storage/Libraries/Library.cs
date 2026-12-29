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
	/// Physical inventory for one Library. A stable local reference resolves to
	/// exactly one Log or Vault binding. Named <c>Library</c> rather than
	/// <c>Libraries</c> so it does not collide with this namespace.
	/// </summary>
	internal sealed class Library
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<string, LibraryResourceBinding> _resources;
		private LibraryAvailability _availability;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty Library.
		/// </summary>
		/// <param name="libraryId">The stable Library identifier. Must be a non-empty local identifier.</param>
		public Library(string libraryId)
		{
			LibraryIdentifier.Validate(libraryId, nameof(libraryId));
			LibraryId = libraryId;
			_gate = new object();
			_resources = new Dictionary<string, LibraryResourceBinding>(StringComparer.Ordinal);
			_availability = LibraryAvailability.Online;
		}
		#endregion

		#region properties
		/// <summary>
		/// The stable Library identifier.
		/// </summary>
		public string LibraryId
		{
			get;
		}

		/// <summary>
		/// Whether this Library is currently reachable.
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
		/// Marks the Library online or offline. Offline is distinct from an empty inventory.
		/// </summary>
		/// <param name="availability">The new availability.</param>
		public void SetAvailability(LibraryAvailability availability)
		{
			ValidateAvailability(availability);
			lock(_gate)
			{
				_availability = availability;
			}
		}

		/// <summary>
		/// Registers a Log binding. Does not create backing storage.
		/// </summary>
		/// <param name="resourceRef">The stable local reference. Must be non-empty.</param>
		/// <param name="provider">The live Log provider. Must not be null.</param>
		/// <param name="logId">The existing replica identifier. Must not be empty.</param>
		/// <param name="providerKind">The opaque provider kind. Must be non-empty.</param>
		/// <param name="bindingId">The opaque binding identifier. Must be non-empty.</param>
		public void RegisterLog(
			string resourceRef,
			ILogProvider provider,
			Guid logId,
			string providerKind,
			string bindingId
		)
		{
			if(provider == null)
				throw new ArgumentNullException(nameof(provider));
			if(logId == Guid.Empty)
				throw new ArgumentException("Log ID cannot be empty.", nameof(logId));

			RegisterBinding(
				new LibraryResourceBinding(
					resourceRef,
					LibraryResourceKind.Log,
					providerKind,
					bindingId,
					provider,
					logId,
					null
				)
			);
		}

		/// <summary>
		/// Registers a Vault binding. Does not create backing storage.
		/// </summary>
		/// <param name="resourceRef">The stable local reference. Must be non-empty.</param>
		/// <param name="provider">The live Vault provider. Must not be null.</param>
		/// <param name="providerKind">The opaque provider kind. Must be non-empty.</param>
		/// <param name="bindingId">The opaque binding identifier. Must be non-empty.</param>
		public void RegisterVault(
			string resourceRef,
			IVaultProvider provider,
			string providerKind,
			string bindingId
		)
		{
			if(provider == null)
				throw new ArgumentNullException(nameof(provider));

			RegisterBinding(
				new LibraryResourceBinding(
					resourceRef,
					LibraryResourceKind.Vault,
					providerKind,
					bindingId,
					null,
					Guid.Empty,
					provider
				)
			);
		}

		/// <summary>
		/// Registers a Log entry from a manifest without attaching a live provider.
		/// </summary>
		/// <param name="resourceRef">The stable local reference. Must be non-empty.</param>
		/// <param name="providerKind">The opaque provider kind. Must be non-empty.</param>
		/// <param name="bindingId">The opaque binding identifier. Must be non-empty.</param>
		public void RegisterUnboundLog(
			string resourceRef,
			string providerKind,
			string bindingId
		)
		{
			RegisterBinding(
				new LibraryResourceBinding(
					resourceRef,
					LibraryResourceKind.Log,
					providerKind,
					bindingId,
					null,
					Guid.Empty,
					null
				)
			);
		}

		/// <summary>
		/// Registers a Vault entry from a manifest without attaching a live provider.
		/// </summary>
		/// <param name="resourceRef">The stable local reference. Must be non-empty.</param>
		/// <param name="providerKind">The opaque provider kind. Must be non-empty.</param>
		/// <param name="bindingId">The opaque binding identifier. Must be non-empty.</param>
		public void RegisterUnboundVault(
			string resourceRef,
			string providerKind,
			string bindingId
		)
		{
			RegisterBinding(
				new LibraryResourceBinding(
					resourceRef,
					LibraryResourceKind.Vault,
					providerKind,
					bindingId,
					null,
					Guid.Empty,
					null
				)
			);
		}

		/// <summary>
		/// Attaches a live Log provider to an existing registration.
		/// </summary>
		/// <param name="resourceRef">The registered local reference. Must be non-empty.</param>
		/// <param name="provider">The live Log provider. Must not be null.</param>
		/// <param name="logId">The existing replica identifier. Must not be empty.</param>
		public void AttachLog(
			string resourceRef,
			ILogProvider provider,
			Guid logId
		)
		{
			if(provider == null)
				throw new ArgumentNullException(nameof(provider));
			if(logId == Guid.Empty)
				throw new ArgumentException("Log ID cannot be empty.", nameof(logId));

			lock(_gate)
			{
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				if(binding.Kind != LibraryResourceKind.Log)
				{
					throw new LibraryKindMismatchException(
						"Resource '" + resourceRef + "' is registered as " + binding.Kind + ", not Log."
					);
				}

				binding.LogProvider = provider;
				binding.LogId = logId;
			}
		}

		/// <summary>
		/// Attaches a live Vault provider to an existing registration.
		/// </summary>
		/// <param name="resourceRef">The registered local reference. Must be non-empty.</param>
		/// <param name="provider">The live Vault provider. Must not be null.</param>
		public void AttachVault(
			string resourceRef,
			IVaultProvider provider
		)
		{
			if(provider == null)
				throw new ArgumentNullException(nameof(provider));

			lock(_gate)
			{
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				if(binding.Kind != LibraryResourceKind.Vault)
				{
					throw new LibraryKindMismatchException(
						"Resource '" + resourceRef + "' is registered as " + binding.Kind + ", not Vault."
					);
				}

				binding.VaultProvider = provider;
			}
		}

		/// <summary>
		/// Lists registered entries. Provider settings and instances are omitted.
		/// An unreachable Library throws rather than returning an empty list.
		/// </summary>
		/// <returns>The registered discovery entries, ordered by local reference.</returns>
		public IReadOnlyList<LibraryResourceEntry> ListResources()
		{
			lock(_gate)
			{
				ThrowIfLibraryUnavailableUnlocked();

				List<LibraryResourceBinding> bindings = new List<LibraryResourceBinding>(_resources.Values);
				bindings.Sort(CompareBindingsByResourceRef);

				LibraryResourceEntry[] entries = new LibraryResourceEntry[bindings.Count];
				for(int i = 0; i < bindings.Count; ++i)
					entries[i] = bindings[i].ToDiscoveryEntry(LibraryId);

				return entries;
			}
		}

		/// <summary>
		/// Resolves a local reference to its discovery entry.
		/// </summary>
		/// <param name="resourceRef">The local reference. Must be non-empty.</param>
		/// <returns>The discovery entry.</returns>
		public LibraryResourceEntry Resolve(string resourceRef)
		{
			lock(_gate)
			{
				ThrowIfLibraryUnavailableUnlocked();
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				return binding.ToDiscoveryEntry(LibraryId);
			}
		}

		/// <summary>
		/// Opens a registered Log. The caller releases the returned handle.
		/// Opening never creates a missing replica.
		/// </summary>
		/// <param name="resourceRef">The local reference. Must be non-empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A consumer handle bound to the stored replica.</returns>
		public async ValueTask<ILog> OpenLogAsync(
			string resourceRef,
			CancellationToken cancellationToken = default
		)
		{
			ILogProvider provider;
			Guid logId;
			lock(_gate)
			{
				ThrowIfLibraryUnavailableUnlocked();
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				ThrowIfResourceUnavailableUnlocked(binding);
				if(binding.Kind != LibraryResourceKind.Log)
				{
					throw new LibraryKindMismatchException(
						"Resource '" + resourceRef + "' is registered as " + binding.Kind + ", not Log."
					);
				}

				if(!binding.HasLiveProvider() || binding.LogProvider == null)
				{
					throw new LibraryStaleBindingException(
						"Log resource '" + resourceRef + "' has no live provider binding."
					);
				}

				provider = binding.LogProvider;
				logId = binding.LogId;
			}

			try
			{
				ILogReplica replica = await provider.OpenAsync(
					logId,
					cancellationToken
				).ConfigureAwait(false);
				return new LogHandle(replica);
			}
			catch(LibraryException)
			{
				throw;
			}
			catch(OperationCanceledException)
			{
				throw;
			}
			catch(Exception exception)
			{
				throw new LibraryStaleBindingException(
					"Log resource '" + resourceRef + "' could not be opened from its binding.",
					exception
				);
			}
		}

		/// <summary>
		/// Opens a registered Vault. The caller releases the returned handle.
		/// Opening never creates missing content.
		/// </summary>
		/// <param name="resourceRef">The local reference. Must be non-empty.</param>
		/// <returns>A Vault handle over the bound provider.</returns>
		public StorageVault OpenVault(string resourceRef)
		{
			lock(_gate)
			{
				ThrowIfLibraryUnavailableUnlocked();
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				ThrowIfResourceUnavailableUnlocked(binding);
				if(binding.Kind != LibraryResourceKind.Vault)
				{
					throw new LibraryKindMismatchException(
						"Resource '" + resourceRef + "' is registered as " + binding.Kind + ", not Vault."
					);
				}

				if(!binding.HasLiveProvider() || binding.VaultProvider == null)
				{
					throw new LibraryStaleBindingException(
						"Vault resource '" + resourceRef + "' has no live provider binding."
					);
				}

				return new StorageVault(binding.VaultProvider);
			}
		}

		/// <summary>
		/// Removes a registration. Backing Log or Vault content is not destroyed.
		/// </summary>
		/// <param name="resourceRef">The local reference. Must be non-empty.</param>
		public void Unregister(string resourceRef)
		{
			lock(_gate)
			{
				LibraryIdentifier.Validate(resourceRef, nameof(resourceRef));
				if(!_resources.Remove(resourceRef))
				{
					throw new LibraryNotFoundException(
						"Resource '" + resourceRef + "' is not registered in Library '" + LibraryId + "'."
					);
				}
			}
		}

		/// <summary>
		/// Marks one registered resource online or offline.
		/// </summary>
		/// <param name="resourceRef">The local reference. Must be non-empty.</param>
		/// <param name="availability">The new availability.</param>
		public void SetResourceAvailability(
			string resourceRef,
			LibraryAvailability availability
		)
		{
			ValidateAvailability(availability);
			lock(_gate)
			{
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				binding.Availability = availability;
			}
		}

		/// <summary>
		/// Returns the opaque manifest fields for a registered resource.
		/// </summary>
		/// <param name="resourceRef">The local reference. Must be non-empty.</param>
		/// <returns>The manifest resource record.</returns>
		internal LibraryManifestResource ExportManifestResource(string resourceRef)
		{
			lock(_gate)
			{
				LibraryResourceBinding binding = GetBindingUnlocked(resourceRef);
				return new LibraryManifestResource(
					binding.ResourceRef,
					binding.Kind,
					binding.ProviderKind,
					binding.BindingId
				);
			}
		}

		/// <summary>
		/// Returns every registered resource as a manifest record, ordered by local reference.
		/// </summary>
		/// <returns>The manifest resources.</returns>
		internal IReadOnlyList<LibraryManifestResource> ExportManifestResources()
		{
			lock(_gate)
			{
				List<LibraryResourceBinding> bindings = new List<LibraryResourceBinding>(_resources.Values);
				bindings.Sort(CompareBindingsByResourceRef);

				LibraryManifestResource[] resources = new LibraryManifestResource[bindings.Count];
				for(int i = 0; i < bindings.Count; ++i)
				{
					LibraryResourceBinding binding = bindings[i];
					resources[i] = new LibraryManifestResource(
						binding.ResourceRef,
						binding.Kind,
						binding.ProviderKind,
						binding.BindingId
					);
				}

				return resources;
			}
		}
		#endregion

		#region private methods
		private void RegisterBinding(LibraryResourceBinding binding)
		{
			lock(_gate)
			{
				if(_resources.ContainsKey(binding.ResourceRef))
				{
					throw new LibraryDuplicateRegistrationException(
						"Resource '" + binding.ResourceRef + "' is already registered in Library '" + LibraryId + "'."
					);
				}

				_resources.Add(binding.ResourceRef, binding);
			}
		}

		private LibraryResourceBinding GetBindingUnlocked(string resourceRef)
		{
			LibraryIdentifier.Validate(resourceRef, nameof(resourceRef));

			LibraryResourceBinding? binding;
			if(!_resources.TryGetValue(resourceRef, out binding) || binding == null)
			{
				throw new LibraryNotFoundException(
					"Resource '" + resourceRef + "' is not registered in Library '" + LibraryId + "'."
				);
			}

			return binding;
		}

		private void ThrowIfLibraryUnavailableUnlocked()
		{
			if(_availability != LibraryAvailability.Online)
			{
				throw new LibraryUnavailableException(
					"Library '" + LibraryId + "' is unreachable."
				);
			}
		}

		private static void ThrowIfResourceUnavailableUnlocked(LibraryResourceBinding binding)
		{
			if(binding.Availability != LibraryAvailability.Online)
			{
				throw new LibraryUnavailableException(
					"Resource '" + binding.ResourceRef + "' is unreachable."
				);
			}
		}

		private static void ValidateAvailability(LibraryAvailability availability)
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
		}

		private static int CompareBindingsByResourceRef(
			LibraryResourceBinding left,
			LibraryResourceBinding right
		)
		{
			return string.CompareOrdinal(left.ResourceRef, right.ResourceRef);
		}
		#endregion
	}
}
