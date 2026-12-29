using BigRedProf.Data.Storage.Log;
using StorageVault = BigRedProf.Data.Storage.Vault.Vault;
using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// A read handle for one Chronicle copy. Opening this handle never acquires
	/// authorship and never exposes a writer token.
	/// </summary>
	internal sealed class OpenedCopy
	{
		#region constructors
		/// <summary>
		/// Creates a read handle.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The copy identifier. Must be non-empty.</param>
		/// <param name="log">The opened Log. Must not be null.</param>
		/// <param name="vault">The opened Vault. Must not be null.</param>
		/// <param name="metadata">The copy metadata. Must not be null.</param>
		public OpenedCopy(
			string chronicleId,
			string copyId,
			ILog log,
			StorageVault vault,
			CopyMetadata metadata
		)
		{
			LibraryIdentifier.ValidateChronicleId(chronicleId, nameof(chronicleId));
			LibraryIdentifier.Validate(copyId, nameof(copyId));
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(metadata == null)
				throw new ArgumentNullException(nameof(metadata));

			ChronicleId = chronicleId;
			CopyId = copyId;
			Log = log;
			Vault = vault;
			Metadata = metadata;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Chronicle identity.
		/// </summary>
		public string ChronicleId
		{
			get;
		}

		/// <summary>
		/// The copy identifier.
		/// </summary>
		public string CopyId
		{
			get;
		}

		/// <summary>
		/// The opened Log. The caller releases this handle.
		/// </summary>
		public ILog Log
		{
			get;
		}

		/// <summary>
		/// The opened Vault. The caller releases this handle.
		/// </summary>
		public StorageVault Vault
		{
			get;
		}

		/// <summary>
		/// Operator metadata. Grants no authority.
		/// </summary>
		public CopyMetadata Metadata
		{
			get;
		}
		#endregion
	}
}
