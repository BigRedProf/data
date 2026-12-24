using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Maps one Chronicle copy to qualified Log and Vault references.
	/// This is a plain identifier binding, not a Chronicle runtime type.
	/// </summary>
	internal sealed class CopyBinding
	{
		#region constructors
		/// <summary>
		/// Creates a copy binding.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identity. Must be non-empty.</param>
		/// <param name="copyId">The stable copy identifier. Must be non-empty.</param>
		/// <param name="logRef">The qualified Log reference. Must not be null.</param>
		/// <param name="vaultRef">The qualified Vault reference. Must not be null.</param>
		/// <param name="isDefault">True when this copy is the configured default.</param>
		/// <param name="metadata">Optional metadata. Must not be null.</param>
		public CopyBinding(
			string chronicleId,
			string copyId,
			QualifiedResourceRef logRef,
			QualifiedResourceRef vaultRef,
			bool isDefault,
			CopyMetadata metadata
		)
		{
			LibraryIdentifier.ValidateChronicleId(chronicleId, nameof(chronicleId));
			LibraryIdentifier.Validate(copyId, nameof(copyId));
			if(logRef == null)
				throw new ArgumentNullException(nameof(logRef));
			if(vaultRef == null)
				throw new ArgumentNullException(nameof(vaultRef));
			if(metadata == null)
				throw new ArgumentNullException(nameof(metadata));

			ChronicleId = chronicleId;
			CopyId = copyId;
			LogRef = logRef;
			VaultRef = vaultRef;
			IsDefault = isDefault;
			Metadata = metadata;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Chronicle identity shared by independently managed copies.
		/// </summary>
		public string ChronicleId
		{
			get;
		}

		/// <summary>
		/// The stable copy identifier.
		/// </summary>
		public string CopyId
		{
			get;
		}

		/// <summary>
		/// The qualified Chronicle Log reference.
		/// </summary>
		public QualifiedResourceRef LogRef
		{
			get;
		}

		/// <summary>
		/// The qualified media Vault reference.
		/// </summary>
		public QualifiedResourceRef VaultRef
		{
			get;
		}

		/// <summary>
		/// True when this copy is the configured default for its Chronicle.
		/// </summary>
		public bool IsDefault
		{
			get;
		}

		/// <summary>
		/// Optional operator metadata. Grants no authority.
		/// </summary>
		public CopyMetadata Metadata
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns a binding with replacement qualified references.
		/// Chronicle identity and copy identity are unchanged.
		/// </summary>
		/// <param name="logRef">The replacement Log reference. Must not be null.</param>
		/// <param name="vaultRef">The replacement Vault reference. Must not be null.</param>
		/// <returns>The remapped binding.</returns>
		public CopyBinding WithRefs(
			QualifiedResourceRef logRef,
			QualifiedResourceRef vaultRef
		)
		{
			return new CopyBinding(
				ChronicleId,
				CopyId,
				logRef,
				vaultRef,
				IsDefault,
				Metadata
			);
		}

		/// <summary>
		/// Returns a binding with a replacement default flag.
		/// </summary>
		/// <param name="isDefault">The replacement default flag.</param>
		/// <returns>The updated binding.</returns>
		public CopyBinding WithDefault(bool isDefault)
		{
			return new CopyBinding(
				ChronicleId,
				CopyId,
				LogRef,
				VaultRef,
				isDefault,
				Metadata
			);
		}

		/// <summary>
		/// Returns a binding with replacement metadata.
		/// </summary>
		/// <param name="metadata">The replacement metadata. Must not be null.</param>
		/// <returns>The updated binding.</returns>
		public CopyBinding WithMetadata(CopyMetadata metadata)
		{
			return new CopyBinding(
				ChronicleId,
				CopyId,
				LogRef,
				VaultRef,
				IsDefault,
				metadata
			);
		}
		#endregion
	}
}
