using BigRedProf.Data.Storage.Log;
using StorageVault = BigRedProf.Data.Storage.Vault.Vault;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Chronicle-aware resolver above physical Libraries. Maps
	/// <c>(chronicleId, copyId)</c> to qualified Log and Vault handles without
	/// introducing a Chronicle runtime type.
	/// </summary>
	internal sealed class CopyBindingResolver
	{
		#region fields
		private readonly object _gate;
		private readonly LibraryCatalog _catalog;
		private readonly Dictionary<string, Dictionary<string, CopyBinding>> _bindings;
		private readonly Dictionary<string, string> _defaults;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a resolver over a physical catalog.
		/// </summary>
		/// <param name="catalog">The physical catalog. Must not be null.</param>
		public CopyBindingResolver(LibraryCatalog catalog)
		{
			if(catalog == null)
				throw new ArgumentNullException(nameof(catalog));

			_gate = new object();
			_catalog = catalog;
			_bindings = new Dictionary<string, Dictionary<string, CopyBinding>>(StringComparer.Ordinal);
			_defaults = new Dictionary<string, string>(StringComparer.Ordinal);
		}
		#endregion

		#region methods
		/// <summary>
		/// Registers a copy binding. Duplicate copy identifiers for the same Chronicle
		/// are rejected. At most one default is allowed per Chronicle.
		/// </summary>
		/// <param name="binding">The binding. Must not be null.</param>
		public void RegisterCopy(CopyBinding binding)
		{
			if(binding == null)
				throw new ArgumentNullException(nameof(binding));

			lock(_gate)
			{
				Dictionary<string, CopyBinding>? copies;
				if(!_bindings.TryGetValue(binding.ChronicleId, out copies) || copies == null)
				{
					copies = new Dictionary<string, CopyBinding>(StringComparer.Ordinal);
					_bindings.Add(binding.ChronicleId, copies);
				}

				if(copies.ContainsKey(binding.CopyId))
				{
					throw new LibraryDuplicateRegistrationException(
						"Copy '" + binding.CopyId + "' is already registered for Chronicle '"
						+ binding.ChronicleId + "'."
					);
				}

				if(binding.IsDefault)
				{
					string? existingDefault;
					if(_defaults.TryGetValue(binding.ChronicleId, out existingDefault))
					{
						throw new LibraryDuplicateRegistrationException(
							"Chronicle '" + binding.ChronicleId + "' already has default copy '"
							+ existingDefault + "'."
						);
					}

					_defaults.Add(binding.ChronicleId, binding.CopyId);
				}

				copies.Add(binding.CopyId, binding);
			}
		}

		/// <summary>
		/// Returns a registered copy binding, including historical metadata.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The copy identifier. Must be non-empty.</param>
		/// <returns>The binding.</returns>
		public CopyBinding GetCopy(
			string chronicleId,
			string copyId
		)
		{
			lock(_gate)
			{
				return GetCopyUnlocked(chronicleId, copyId);
			}
		}

		/// <summary>
		/// Lists registered copies for a Chronicle, ordered by copy identifier.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <returns>The copy bindings.</returns>
		public IReadOnlyList<CopyBinding> ListCopies(string chronicleId)
		{
			LibraryIdentifier.ValidateChronicleId(chronicleId, nameof(chronicleId));

			lock(_gate)
			{
				Dictionary<string, CopyBinding>? copies;
				if(!_bindings.TryGetValue(chronicleId, out copies) || copies == null)
					return Array.Empty<CopyBinding>();

				List<CopyBinding> listed = new List<CopyBinding>(copies.Values);
				listed.Sort(CompareCopiesByCopyId);
				return listed.ToArray();
			}
		}

		/// <summary>
		/// Configures the default copy for a Chronicle.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The copy identifier. Must be non-empty.</param>
		public void SetDefaultCopy(
			string chronicleId,
			string copyId
		)
		{
			lock(_gate)
			{
				CopyBinding binding = GetCopyUnlocked(chronicleId, copyId);
				ClearDefaultUnlocked(chronicleId);
				_defaults[chronicleId] = copyId;
				_bindings[chronicleId][copyId] = binding.WithDefault(true);
			}
		}

		/// <summary>
		/// Removes the configured default for a Chronicle. Subsequent default opens
		/// fail as ambiguous when more than one copy remains.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		public void RemoveDefault(string chronicleId)
		{
			LibraryIdentifier.ValidateChronicleId(chronicleId, nameof(chronicleId));

			lock(_gate)
			{
				ClearDefaultUnlocked(chronicleId);
			}
		}

		/// <summary>
		/// Marks a copy offline or online. Historical metadata is preserved.
		/// Offline status grants no writer authority.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The copy identifier. Must be non-empty.</param>
		/// <param name="offline">True to mark the copy disconnected.</param>
		public void SetCopyOffline(
			string chronicleId,
			string copyId,
			bool offline
		)
		{
			lock(_gate)
			{
				CopyBinding binding = GetCopyUnlocked(chronicleId, copyId);
				CopyBinding updated = binding.WithMetadata(binding.Metadata.WithOffline(offline));
				_bindings[chronicleId][copyId] = updated;
			}
		}

		/// <summary>
		/// Remaps a copy onto new qualified Log and Vault references without changing
		/// Chronicle identity or copy identity.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The copy identifier. Must be non-empty.</param>
		/// <param name="logRef">The replacement Log reference. Must not be null.</param>
		/// <param name="vaultRef">The replacement Vault reference. Must not be null.</param>
		public void RemapCopy(
			string chronicleId,
			string copyId,
			QualifiedResourceRef logRef,
			QualifiedResourceRef vaultRef
		)
		{
			if(logRef == null)
				throw new ArgumentNullException(nameof(logRef));
			if(vaultRef == null)
				throw new ArgumentNullException(nameof(vaultRef));

			lock(_gate)
			{
				CopyBinding binding = GetCopyUnlocked(chronicleId, copyId);
				_bindings[chronicleId][copyId] = binding.WithRefs(logRef, vaultRef);
			}
		}

		/// <summary>
		/// Opens the configured default copy for reading. Never acquires authorship.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The opened copy.</returns>
		public ValueTask<OpenedCopy> OpenCopyAsync(
			string chronicleId,
			CancellationToken cancellationToken = default
		)
		{
			string copyId = ResolveDefaultCopyId(chronicleId);
			return OpenCopyAsync(chronicleId, copyId, cancellationToken);
		}

		/// <summary>
		/// Opens a specific copy for reading. Log and Vault are resolved independently.
		/// Never acquires authorship or exposes a writer token.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The copy identifier. Must be non-empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The opened copy.</returns>
		public async ValueTask<OpenedCopy> OpenCopyAsync(
			string chronicleId,
			string copyId,
			CancellationToken cancellationToken = default
		)
		{
			CopyBinding binding;
			lock(_gate)
			{
				binding = GetCopyUnlocked(chronicleId, copyId);
			}

			if(binding.Metadata.Offline)
			{
				throw new LibraryUnavailableException(
					"Copy '" + copyId + "' of Chronicle '" + chronicleId + "' is offline."
				);
			}

			ILog log = await _catalog.OpenLogAsync(
				binding.LogRef,
				cancellationToken
			).ConfigureAwait(false);
			StorageVault vault = _catalog.OpenVault(binding.VaultRef);
			return new OpenedCopy(
				binding.ChronicleId,
				binding.CopyId,
				log,
				vault,
				binding.Metadata
			);
		}

		/// <summary>
		/// Exports application bindings for a persistent manifest.
		/// </summary>
		/// <returns>The copy bindings, ordered by Chronicle then copy identifier.</returns>
		internal IReadOnlyList<CopyBinding> ExportBindings()
		{
			lock(_gate)
			{
				List<CopyBinding> copies = new List<CopyBinding>();
				foreach(KeyValuePair<string, Dictionary<string, CopyBinding>> chroniclePair in _bindings)
				{
					foreach(KeyValuePair<string, CopyBinding> copyPair in chroniclePair.Value)
						copies.Add(copyPair.Value);
				}

				copies.Sort(CompareCopiesByChronicleThenCopy);
				return copies.ToArray();
			}
		}

		/// <summary>
		/// Rebuilds a resolver from manifest bindings.
		/// </summary>
		/// <param name="catalog">The physical catalog. Must not be null.</param>
		/// <param name="bindings">The copy bindings. Must not be null.</param>
		/// <returns>The resolver.</returns>
		internal static CopyBindingResolver FromBindings(
			LibraryCatalog catalog,
			IReadOnlyList<CopyBinding> bindings
		)
		{
			if(catalog == null)
				throw new ArgumentNullException(nameof(catalog));
			if(bindings == null)
				throw new ArgumentNullException(nameof(bindings));

			CopyBindingResolver resolver = new CopyBindingResolver(catalog);
			for(int i = 0; i < bindings.Count; ++i)
			{
				CopyBinding binding = bindings[i];
				if(binding == null)
				{
					throw new LibraryManifestException(
						"Manifest copy bindings cannot be null."
					);
				}

				resolver.RegisterCopy(binding);
			}

			return resolver;
		}
		#endregion

		#region private methods
		private string ResolveDefaultCopyId(string chronicleId)
		{
			LibraryIdentifier.ValidateChronicleId(chronicleId, nameof(chronicleId));

			lock(_gate)
			{
				string? defaultCopyId;
				if(_defaults.TryGetValue(chronicleId, out defaultCopyId) && defaultCopyId != null)
					return defaultCopyId;

				Dictionary<string, CopyBinding>? copies;
				if(!_bindings.TryGetValue(chronicleId, out copies) || copies == null || copies.Count == 0)
				{
					throw new LibraryNotFoundException(
						"No copies are registered for Chronicle '" + chronicleId + "'."
					);
				}

				if(copies.Count == 1)
				{
					foreach(KeyValuePair<string, CopyBinding> pair in copies)
						return pair.Value.CopyId;
				}

				throw new LibraryAmbiguousBindingException(
					"Chronicle '" + chronicleId + "' has multiple copies and no configured default."
				);
			}
		}

		private CopyBinding GetCopyUnlocked(
			string chronicleId,
			string copyId
		)
		{
			LibraryIdentifier.ValidateChronicleId(chronicleId, nameof(chronicleId));
			LibraryIdentifier.Validate(copyId, nameof(copyId));

			Dictionary<string, CopyBinding>? copies;
			CopyBinding? binding;
			if(
				!_bindings.TryGetValue(chronicleId, out copies)
				|| copies == null
				|| !copies.TryGetValue(copyId, out binding)
				|| binding == null
			)
			{
				throw new LibraryNotFoundException(
					"Copy '" + copyId + "' is not registered for Chronicle '" + chronicleId + "'."
				);
			}

			return binding;
		}

		private void ClearDefaultUnlocked(string chronicleId)
		{
			string? existingDefault;
			if(!_defaults.TryGetValue(chronicleId, out existingDefault) || existingDefault == null)
				return;

			_defaults.Remove(chronicleId);

			Dictionary<string, CopyBinding>? copies;
			CopyBinding? binding;
			if(
				_bindings.TryGetValue(chronicleId, out copies)
				&& copies != null
				&& copies.TryGetValue(existingDefault, out binding)
				&& binding != null
			)
			{
				copies[existingDefault] = binding.WithDefault(false);
			}
		}

		private static int CompareCopiesByCopyId(
			CopyBinding left,
			CopyBinding right
		)
		{
			return string.CompareOrdinal(left.CopyId, right.CopyId);
		}

		private static int CompareCopiesByChronicleThenCopy(
			CopyBinding left,
			CopyBinding right
		)
		{
			int chronicleComparison = string.CompareOrdinal(left.ChronicleId, right.ChronicleId);
			if(chronicleComparison != 0)
				return chronicleComparison;

			return string.CompareOrdinal(left.CopyId, right.CopyId);
		}
		#endregion
	}
}
