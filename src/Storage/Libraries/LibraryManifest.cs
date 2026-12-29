using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Minimal persistent manifest for Library identifiers, physical entries, and
	/// application bindings. The format is a provisional JSON subset with no
	/// writer tokens or provider secrets.
	/// </summary>
	internal static class LibraryManifest
	{
		#region constants
		private const string LibrariesKey = "libraries";
		private const string BindingsKey = "bindings";
		private const string LibraryIdKey = "libraryId";
		private const string ResourcesKey = "resources";
		private const string ResourceRefKey = "resourceRef";
		private const string KindKey = "kind";
		private const string ProviderKindKey = "providerKind";
		private const string BindingIdKey = "bindingId";
		private const string ChronicleIdKey = "chronicleId";
		private const string CopyIdKey = "copyId";
		private const string IsDefaultKey = "isDefault";
		private const string LogKey = "log";
		private const string VaultKey = "vault";
		private const string RoleKey = "role";
		private const string LabelKey = "label";
		private const string OfflineKey = "offline";
		private const string VerificationNotesKey = "verificationNotes";
		private const string LogKindName = "Log";
		private const string VaultKindName = "Vault";
		#endregion

		#region functions
		/// <summary>
		/// Parses a manifest document.
		/// </summary>
		/// <param name="json">The JSON text. Must not be null.</param>
		/// <returns>The parsed document.</returns>
		public static LibraryManifestDocument Parse(string json)
		{
			if(json == null)
				throw new ArgumentNullException(nameof(json));

			LibraryJsonValue root = LibraryJson.Parse(json);
			IReadOnlyDictionary<string, LibraryJsonValue> rootObject = RequireObject(root, "manifest");
			RejectUnknownKeys(
				rootObject,
				new string[] { LibrariesKey, BindingsKey },
				"manifest"
			);

			IReadOnlyList<LibraryManifestLibrary> libraries = ParseLibraries(
				RequireProperty(rootObject, LibrariesKey, "manifest")
			);
			IReadOnlyList<CopyBinding> bindings = ParseBindings(
				RequireProperty(rootObject, BindingsKey, "manifest")
			);
			return new LibraryManifestDocument(libraries, bindings);
		}

		/// <summary>
		/// Writes a manifest document as canonical JSON.
		/// </summary>
		/// <param name="document">The document. Must not be null.</param>
		/// <returns>The JSON text.</returns>
		public static string Write(LibraryManifestDocument document)
		{
			if(document == null)
				throw new ArgumentNullException(nameof(document));

			Dictionary<string, LibraryJsonValue> root = new Dictionary<string, LibraryJsonValue>(
				StringComparer.Ordinal
			);
			root.Add(LibrariesKey, WriteLibraries(document.Libraries));
			root.Add(BindingsKey, WriteBindings(document.Bindings));
			return LibraryJson.Write(LibraryJsonValue.Object(root));
		}

		/// <summary>
		/// Exports a live catalog and resolver as a manifest document.
		/// </summary>
		/// <param name="catalog">The catalog. Must not be null.</param>
		/// <param name="resolver">The resolver. Must not be null.</param>
		/// <returns>The document.</returns>
		public static LibraryManifestDocument Export(
			LibraryCatalog catalog,
			CopyBindingResolver resolver
		)
		{
			if(catalog == null)
				throw new ArgumentNullException(nameof(catalog));
			if(resolver == null)
				throw new ArgumentNullException(nameof(resolver));

			return new LibraryManifestDocument(
				catalog.ExportManifestLibraries(),
				resolver.ExportBindings()
			);
		}

		/// <summary>
		/// Rebuilds an unbound catalog and resolver from a document.
		/// Live providers must be attached separately. Missing bindings fail on open.
		/// </summary>
		/// <param name="document">The document. Must not be null.</param>
		/// <param name="catalog">The rebuilt catalog.</param>
		/// <param name="resolver">The rebuilt resolver.</param>
		public static void Load(
			LibraryManifestDocument document,
			out LibraryCatalog catalog,
			out CopyBindingResolver resolver
		)
		{
			if(document == null)
				throw new ArgumentNullException(nameof(document));

			catalog = LibraryCatalog.FromManifestLibraries(document.Libraries);
			resolver = CopyBindingResolver.FromBindings(catalog, document.Bindings);
		}
		#endregion

		#region private static methods
		private static IReadOnlyList<LibraryManifestLibrary> ParseLibraries(LibraryJsonValue value)
		{
			IReadOnlyList<LibraryJsonValue> items = RequireArray(value, LibrariesKey);
			List<LibraryManifestLibrary> libraries = new List<LibraryManifestLibrary>();
			HashSet<string> libraryIds = new HashSet<string>(StringComparer.Ordinal);

			for(int i = 0; i < items.Count; ++i)
			{
				IReadOnlyDictionary<string, LibraryJsonValue> libraryObject = RequireObject(
					items[i],
					"library"
				);
				RejectUnknownKeys(
					libraryObject,
					new string[] { LibraryIdKey, ResourcesKey },
					"library"
				);

				string libraryId = RequireString(libraryObject, LibraryIdKey, "library");
				try
				{
					LibraryIdentifier.Validate(libraryId, LibraryIdKey);
				}
				catch(ArgumentException exception)
				{
					throw new LibraryManifestException(
						"Manifest libraryId is invalid.",
						exception
					);
				}

				if(!libraryIds.Add(libraryId))
				{
					throw new LibraryManifestException(
						"Manifest contains duplicate libraryId '" + libraryId + "'."
					);
				}

				IReadOnlyList<LibraryManifestResource> resources = ParseResources(
					RequireProperty(libraryObject, ResourcesKey, "library"),
					libraryId
				);
				libraries.Add(new LibraryManifestLibrary(libraryId, resources));
			}

			return libraries.ToArray();
		}

		private static IReadOnlyList<LibraryManifestResource> ParseResources(
			LibraryJsonValue value,
			string libraryId
		)
		{
			IReadOnlyList<LibraryJsonValue> items = RequireArray(value, ResourcesKey);
			List<LibraryManifestResource> resources = new List<LibraryManifestResource>();
			HashSet<string> resourceRefs = new HashSet<string>(StringComparer.Ordinal);

			for(int i = 0; i < items.Count; ++i)
			{
				IReadOnlyDictionary<string, LibraryJsonValue> resourceObject = RequireObject(
					items[i],
					"resource"
				);
				RejectUnknownKeys(
					resourceObject,
					new string[] { ResourceRefKey, KindKey, ProviderKindKey, BindingIdKey },
					"resource"
				);

				string resourceRef = RequireString(resourceObject, ResourceRefKey, "resource");
				string kindName = RequireString(resourceObject, KindKey, "resource");
				string providerKind = RequireString(resourceObject, ProviderKindKey, "resource");
				string bindingId = RequireString(resourceObject, BindingIdKey, "resource");

				try
				{
					LibraryIdentifier.Validate(resourceRef, ResourceRefKey);
					LibraryIdentifier.Validate(providerKind, ProviderKindKey);
					LibraryIdentifier.Validate(bindingId, BindingIdKey);
				}
				catch(ArgumentException exception)
				{
					throw new LibraryManifestException(
						"Manifest resource identifiers are invalid in Library '" + libraryId + "'.",
						exception
					);
				}

				if(!resourceRefs.Add(resourceRef))
				{
					throw new LibraryManifestException(
						"Manifest contains duplicate resourceRef '" + resourceRef
						+ "' in Library '" + libraryId + "'."
					);
				}

				LibraryResourceKind kind = ParseKind(kindName);
				resources.Add(
					new LibraryManifestResource(resourceRef, kind, providerKind, bindingId)
				);
			}

			return resources.ToArray();
		}

		private static IReadOnlyList<CopyBinding> ParseBindings(LibraryJsonValue value)
		{
			IReadOnlyList<LibraryJsonValue> items = RequireArray(value, BindingsKey);
			List<CopyBinding> bindings = new List<CopyBinding>();
			Dictionary<string, HashSet<string>> copyIdsByChronicle =
				new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
			HashSet<string> defaultChronicles = new HashSet<string>(StringComparer.Ordinal);

			for(int i = 0; i < items.Count; ++i)
			{
				IReadOnlyDictionary<string, LibraryJsonValue> bindingObject = RequireObject(
					items[i],
					"binding"
				);
				RejectUnknownKeys(
					bindingObject,
					new string[]
					{
						ChronicleIdKey,
						CopyIdKey,
						IsDefaultKey,
						LogKey,
						VaultKey,
						RoleKey,
						LabelKey,
						OfflineKey,
						VerificationNotesKey
					},
					"binding"
				);

				string chronicleId = RequireString(bindingObject, ChronicleIdKey, "binding");
				string copyId = RequireString(bindingObject, CopyIdKey, "binding");
				bool isDefault = RequireBoolean(bindingObject, IsDefaultKey, "binding");
				string log = RequireString(bindingObject, LogKey, "binding");
				string vault = RequireString(bindingObject, VaultKey, "binding");
				string? role = OptionalString(bindingObject, RoleKey, "binding");
				string? label = OptionalString(bindingObject, LabelKey, "binding");
				bool offline = OptionalBoolean(bindingObject, OfflineKey, "binding", false);
				string? verificationNotes = OptionalString(
					bindingObject,
					VerificationNotesKey,
					"binding"
				);

				try
				{
					LibraryIdentifier.ValidateChronicleId(chronicleId, ChronicleIdKey);
					LibraryIdentifier.Validate(copyId, CopyIdKey);
				}
				catch(ArgumentException exception)
				{
					throw new LibraryManifestException(
						"Manifest copy identifiers are invalid.",
						exception
					);
				}

				HashSet<string>? copyIds;
				if(!copyIdsByChronicle.TryGetValue(chronicleId, out copyIds) || copyIds == null)
				{
					copyIds = new HashSet<string>(StringComparer.Ordinal);
					copyIdsByChronicle.Add(chronicleId, copyIds);
				}

				if(!copyIds.Add(copyId))
				{
					throw new LibraryManifestException(
						"Manifest contains duplicate copyId '" + copyId
						+ "' for Chronicle '" + chronicleId + "'."
					);
				}

				if(isDefault && !defaultChronicles.Add(chronicleId))
				{
					throw new LibraryManifestException(
						"Manifest contains duplicate defaults for Chronicle '" + chronicleId + "'."
					);
				}

				QualifiedResourceRef logRef;
				QualifiedResourceRef vaultRef;
				try
				{
					logRef = QualifiedResourceRef.Parse(log);
					vaultRef = QualifiedResourceRef.Parse(vault);
				}
				catch(ArgumentException exception)
				{
					throw new LibraryManifestException(
						"Manifest copy '" + copyId + "' has an invalid qualified reference.",
						exception
					);
				}

				CopyMetadata metadata = new CopyMetadata(role, label, offline, verificationNotes);
				bindings.Add(
					new CopyBinding(
						chronicleId,
						copyId,
						logRef,
						vaultRef,
						isDefault,
						metadata
					)
				);
			}

			return bindings.ToArray();
		}

		private static LibraryJsonValue WriteLibraries(
			IReadOnlyList<LibraryManifestLibrary> libraries
		)
		{
			LibraryJsonValue[] items = new LibraryJsonValue[libraries.Count];
			for(int i = 0; i < libraries.Count; ++i)
			{
				LibraryManifestLibrary library = libraries[i];
				Dictionary<string, LibraryJsonValue> libraryObject =
					new Dictionary<string, LibraryJsonValue>(StringComparer.Ordinal);
				libraryObject.Add(LibraryIdKey, LibraryJsonValue.String(library.LibraryId));
				libraryObject.Add(ResourcesKey, WriteResources(library.Resources));
				items[i] = LibraryJsonValue.Object(libraryObject);
			}

			return LibraryJsonValue.Array(items);
		}

		private static LibraryJsonValue WriteResources(
			IReadOnlyList<LibraryManifestResource> resources
		)
		{
			LibraryJsonValue[] items = new LibraryJsonValue[resources.Count];
			for(int i = 0; i < resources.Count; ++i)
			{
				LibraryManifestResource resource = resources[i];
				Dictionary<string, LibraryJsonValue> resourceObject =
					new Dictionary<string, LibraryJsonValue>(StringComparer.Ordinal);
				resourceObject.Add(ResourceRefKey, LibraryJsonValue.String(resource.ResourceRef));
				resourceObject.Add(KindKey, LibraryJsonValue.String(KindName(resource.Kind)));
				resourceObject.Add(ProviderKindKey, LibraryJsonValue.String(resource.ProviderKind));
				resourceObject.Add(BindingIdKey, LibraryJsonValue.String(resource.BindingId));
				items[i] = LibraryJsonValue.Object(resourceObject);
			}

			return LibraryJsonValue.Array(items);
		}

		private static LibraryJsonValue WriteBindings(IReadOnlyList<CopyBinding> bindings)
		{
			LibraryJsonValue[] items = new LibraryJsonValue[bindings.Count];
			for(int i = 0; i < bindings.Count; ++i)
			{
				CopyBinding binding = bindings[i];
				Dictionary<string, LibraryJsonValue> bindingObject =
					new Dictionary<string, LibraryJsonValue>(StringComparer.Ordinal);
				bindingObject.Add(ChronicleIdKey, LibraryJsonValue.String(binding.ChronicleId));
				bindingObject.Add(CopyIdKey, LibraryJsonValue.String(binding.CopyId));
				bindingObject.Add(IsDefaultKey, LibraryJsonValue.Boolean(binding.IsDefault));
				bindingObject.Add(LogKey, LibraryJsonValue.String(binding.LogRef.ToQualifiedString()));
				bindingObject.Add(VaultKey, LibraryJsonValue.String(binding.VaultRef.ToQualifiedString()));
				bindingObject.Add(RoleKey, OptionalJsonString(binding.Metadata.Role));
				bindingObject.Add(LabelKey, OptionalJsonString(binding.Metadata.Label));
				bindingObject.Add(OfflineKey, LibraryJsonValue.Boolean(binding.Metadata.Offline));
				bindingObject.Add(
					VerificationNotesKey,
					OptionalJsonString(binding.Metadata.VerificationNotes)
				);
				items[i] = LibraryJsonValue.Object(bindingObject);
			}

			return LibraryJsonValue.Array(items);
		}

		private static LibraryResourceKind ParseKind(string kindName)
		{
			if(string.Equals(kindName, LogKindName, StringComparison.Ordinal))
				return LibraryResourceKind.Log;
			if(string.Equals(kindName, VaultKindName, StringComparison.Ordinal))
				return LibraryResourceKind.Vault;

			throw new LibraryManifestException(
				"Manifest resource kind '" + kindName + "' is invalid."
			);
		}

		private static string KindName(LibraryResourceKind kind)
		{
			if(kind == LibraryResourceKind.Log)
				return LogKindName;
			if(kind == LibraryResourceKind.Vault)
				return VaultKindName;

			throw new LibraryManifestException(
				"Cannot write an invalid resource kind."
			);
		}

		private static IReadOnlyDictionary<string, LibraryJsonValue> RequireObject(
			LibraryJsonValue value,
			string context
		)
		{
			try
			{
				return value.GetObject();
			}
			catch(LibraryManifestException exception)
			{
				throw new LibraryManifestException(
					"Expected a JSON object for " + context + ".",
					exception
				);
			}
		}

		private static IReadOnlyList<LibraryJsonValue> RequireArray(
			LibraryJsonValue value,
			string context
		)
		{
			try
			{
				return value.GetArray();
			}
			catch(LibraryManifestException exception)
			{
				throw new LibraryManifestException(
					"Expected a JSON array for " + context + ".",
					exception
				);
			}
		}

		private static LibraryJsonValue RequireProperty(
			IReadOnlyDictionary<string, LibraryJsonValue> obj,
			string key,
			string context
		)
		{
			LibraryJsonValue? value;
			if(!obj.TryGetValue(key, out value) || value == null)
			{
				throw new LibraryManifestException(
					"Manifest " + context + " is missing required field '" + key + "'."
				);
			}

			return value;
		}

		private static string RequireString(
			IReadOnlyDictionary<string, LibraryJsonValue> obj,
			string key,
			string context
		)
		{
			LibraryJsonValue value = RequireProperty(obj, key, context);
			try
			{
				return value.GetString();
			}
			catch(LibraryManifestException exception)
			{
				throw new LibraryManifestException(
					"Manifest field '" + key + "' in " + context + " must be a string.",
					exception
				);
			}
		}

		private static bool RequireBoolean(
			IReadOnlyDictionary<string, LibraryJsonValue> obj,
			string key,
			string context
		)
		{
			LibraryJsonValue value = RequireProperty(obj, key, context);
			try
			{
				return value.GetBoolean();
			}
			catch(LibraryManifestException exception)
			{
				throw new LibraryManifestException(
					"Manifest field '" + key + "' in " + context + " must be a boolean.",
					exception
				);
			}
		}

		private static string? OptionalString(
			IReadOnlyDictionary<string, LibraryJsonValue> obj,
			string key,
			string context
		)
		{
			LibraryJsonValue? value;
			if(!obj.TryGetValue(key, out value) || value == null || value.IsNull())
				return null;

			try
			{
				return value.GetString();
			}
			catch(LibraryManifestException exception)
			{
				throw new LibraryManifestException(
					"Manifest field '" + key + "' in " + context + " must be a string or null.",
					exception
				);
			}
		}

		private static bool OptionalBoolean(
			IReadOnlyDictionary<string, LibraryJsonValue> obj,
			string key,
			string context,
			bool defaultValue
		)
		{
			LibraryJsonValue? value;
			if(!obj.TryGetValue(key, out value) || value == null)
				return defaultValue;

			try
			{
				return value.GetBoolean();
			}
			catch(LibraryManifestException exception)
			{
				throw new LibraryManifestException(
					"Manifest field '" + key + "' in " + context + " must be a boolean.",
					exception
				);
			}
		}

		private static LibraryJsonValue OptionalJsonString(string? value)
		{
			if(value == null)
				return LibraryJsonValue.Null();

			return LibraryJsonValue.String(value);
		}

		private static void RejectUnknownKeys(
			IReadOnlyDictionary<string, LibraryJsonValue> obj,
			string[] allowedKeys,
			string context
		)
		{
			foreach(KeyValuePair<string, LibraryJsonValue> pair in obj)
			{
				bool allowed = false;
				for(int i = 0; i < allowedKeys.Length; ++i)
				{
					if(string.Equals(pair.Key, allowedKeys[i], StringComparison.Ordinal))
					{
						allowed = true;
						break;
					}
				}

				if(!allowed)
				{
					throw new LibraryManifestException(
						"Manifest " + context + " contains unknown field '" + pair.Key + "'."
					);
				}
			}
		}
		#endregion
	}
}
