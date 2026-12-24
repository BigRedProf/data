using System;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One managed copy whose availability is recorded independently of history.
	/// </summary>
	internal sealed class MediaManagedCopy
	{
		#region constructors
		/// <summary>
		/// Creates a managed-copy record with no inspectable Vault.
		/// </summary>
		/// <param name="copyId">The copy identity. Must not be empty.</param>
		/// <param name="isOnline">True when the copy can currently be inspected.</param>
		/// <param name="location">A location label. Must not be null.</param>
		public MediaManagedCopy(
			Guid copyId,
			bool isOnline,
			string location
		)
			: this(copyId, isOnline, location, null)
		{
		}

		/// <summary>
		/// Creates a managed-copy record.
		/// </summary>
		/// <param name="copyId">The copy identity. Must not be empty.</param>
		/// <param name="isOnline">True when the copy can currently be inspected.</param>
		/// <param name="location">A location label. Must not be null.</param>
		/// <param name="vault">Optional Vault that can be inspected for verified removal.</param>
		public MediaManagedCopy(
			Guid copyId,
			bool isOnline,
			string location,
			VaultStore? vault
		)
		{
			if(copyId == Guid.Empty)
			{
				throw new ArgumentException(
					"A managed copy identity cannot be empty.",
					nameof(copyId)
				);
			}

			if(location == null)
				throw new ArgumentNullException(nameof(location));

			CopyId = copyId;
			IsOnline = isOnline;
			Location = location;
			Vault = vault;
		}
		#endregion

		#region properties
		/// <summary>
		/// The copy identity.
		/// </summary>
		public Guid CopyId
		{
			get;
		}

		/// <summary>
		/// True when the copy can currently be inspected.
		/// </summary>
		public bool IsOnline
		{
			get;
		}

		/// <summary>
		/// A location label.
		/// </summary>
		public string Location
		{
			get;
		}

		/// <summary>
		/// The inspectable Vault, or null when this copy cannot be verified.
		/// </summary>
		public VaultStore? Vault
		{
			get;
		}
		#endregion
	}
}
