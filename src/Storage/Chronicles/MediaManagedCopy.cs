using System;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// The operational role a managed copy plays, independent of Chronicle authority.
	/// </summary>
	internal enum MediaManagedCopyRole
	{
		/// <summary>
		/// The production copy ordinarily read and written through.
		/// </summary>
		Primary = 1,

		/// <summary>
		/// A continuously updated follower of the primary copy.
		/// </summary>
		Follower = 2,

		/// <summary>
		/// A point-in-time archive, not ordinarily kept current.
		/// </summary>
		Archive = 3
	}

	/// <summary>
	/// Overall managed-copy health. Distinguishes a copy that has not been proven
	/// good (offline, or online but never verified) from one proven bad.
	/// </summary>
	internal enum MediaManagedCopyAvailability
	{
		/// <summary>
		/// Online and the most recent integrity check succeeded.
		/// </summary>
		Online = 1,

		/// <summary>
		/// Offline, or online but with no successful integrity check on record.
		/// </summary>
		Unverified = 2,

		/// <summary>
		/// Online and the most recent integrity check failed.
		/// </summary>
		Damaged = 3
	}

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
			: this(
				copyId,
				isOnline,
				location,
				vault,
				MediaManagedCopyRole.Primary,
				null,
				null,
				null,
				null,
				null
			)
		{
		}

		private MediaManagedCopy(
			Guid copyId,
			bool isOnline,
			string location,
			VaultStore? vault,
			MediaManagedCopyRole role,
			ChronicleBookmark? lastVerifiedBookmark,
			DateTimeOffset? lastIntegrityCheckedAt,
			bool? lastIntegritySucceeded,
			DateTimeOffset? lastRestoreRehearsalAt,
			bool? lastRestoreRehearsalSucceeded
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
			Role = role;
			LastVerifiedBookmark = lastVerifiedBookmark;
			LastIntegrityCheckedAt = lastIntegrityCheckedAt;
			LastIntegritySucceeded = lastIntegritySucceeded;
			LastRestoreRehearsalAt = lastRestoreRehearsalAt;
			LastRestoreRehearsalSucceeded = lastRestoreRehearsalSucceeded;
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

		/// <summary>
		/// The operational role this copy plays.
		/// </summary>
		public MediaManagedCopyRole Role
		{
			get;
		}

		/// <summary>
		/// The boundary this copy was last verified through, or null.
		/// </summary>
		public ChronicleBookmark? LastVerifiedBookmark
		{
			get;
		}

		/// <summary>
		/// When the last integrity check ran, or null.
		/// </summary>
		public DateTimeOffset? LastIntegrityCheckedAt
		{
			get;
		}

		/// <summary>
		/// Whether the last integrity check succeeded, or null when none has run.
		/// </summary>
		public bool? LastIntegritySucceeded
		{
			get;
		}

		/// <summary>
		/// When the last isolated restore rehearsal ran, or null.
		/// </summary>
		public DateTimeOffset? LastRestoreRehearsalAt
		{
			get;
		}

		/// <summary>
		/// Whether the last isolated restore rehearsal succeeded, or null when none has run.
		/// </summary>
		public bool? LastRestoreRehearsalSucceeded
		{
			get;
		}

		/// <summary>
		/// Overall health, distinguishing a copy never proven good from one proven damaged.
		/// </summary>
		public MediaManagedCopyAvailability Availability
		{
			get
			{
				if(!IsOnline)
					return MediaManagedCopyAvailability.Unverified;

				if(LastIntegritySucceeded == false)
					return MediaManagedCopyAvailability.Damaged;

				if(LastIntegritySucceeded == true)
					return MediaManagedCopyAvailability.Online;

				return MediaManagedCopyAvailability.Unverified;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns a copy with a different operational role.
		/// </summary>
		/// <param name="role">The new role.</param>
		/// <returns>The updated record.</returns>
		public MediaManagedCopy WithRole(MediaManagedCopyRole role)
		{
			return new MediaManagedCopy(
				CopyId,
				IsOnline,
				Location,
				Vault,
				role,
				LastVerifiedBookmark,
				LastIntegrityCheckedAt,
				LastIntegritySucceeded,
				LastRestoreRehearsalAt,
				LastRestoreRehearsalSucceeded
			);
		}

		/// <summary>
		/// Returns a copy with a different online state.
		/// </summary>
		/// <param name="isOnline">The new online state.</param>
		/// <returns>The updated record.</returns>
		public MediaManagedCopy WithOnline(bool isOnline)
		{
			return new MediaManagedCopy(
				CopyId,
				isOnline,
				Location,
				Vault,
				Role,
				LastVerifiedBookmark,
				LastIntegrityCheckedAt,
				LastIntegritySucceeded,
				LastRestoreRehearsalAt,
				LastRestoreRehearsalSucceeded
			);
		}

		/// <summary>
		/// Returns a copy with a different inspectable Vault.
		/// </summary>
		/// <param name="vault">The new Vault, or null.</param>
		/// <returns>The updated record.</returns>
		public MediaManagedCopy WithVault(VaultStore? vault)
		{
			return new MediaManagedCopy(
				CopyId,
				IsOnline,
				Location,
				vault,
				Role,
				LastVerifiedBookmark,
				LastIntegrityCheckedAt,
				LastIntegritySucceeded,
				LastRestoreRehearsalAt,
				LastRestoreRehearsalSucceeded
			);
		}

		/// <summary>
		/// Returns a copy recording the result of an integrity check.
		/// </summary>
		/// <param name="verifiedBookmark">The boundary verified. Must not be null.</param>
		/// <param name="checkedAt">When the check ran.</param>
		/// <param name="succeeded">Whether the check succeeded.</param>
		/// <returns>The updated record.</returns>
		public MediaManagedCopy WithIntegrityResult(
			ChronicleBookmark verifiedBookmark,
			DateTimeOffset checkedAt,
			bool succeeded
		)
		{
			if(verifiedBookmark == null)
				throw new ArgumentNullException(nameof(verifiedBookmark));

			return new MediaManagedCopy(
				CopyId,
				IsOnline,
				Location,
				Vault,
				Role,
				verifiedBookmark,
				checkedAt,
				succeeded,
				LastRestoreRehearsalAt,
				LastRestoreRehearsalSucceeded
			);
		}

		/// <summary>
		/// Returns a copy recording the result of an isolated restore rehearsal.
		/// </summary>
		/// <param name="rehearsedAt">When the rehearsal ran.</param>
		/// <param name="succeeded">Whether the rehearsal succeeded.</param>
		/// <returns>The updated record.</returns>
		public MediaManagedCopy WithRestoreRehearsal(
			DateTimeOffset rehearsedAt,
			bool succeeded
		)
		{
			return new MediaManagedCopy(
				CopyId,
				IsOnline,
				Location,
				Vault,
				Role,
				LastVerifiedBookmark,
				LastIntegrityCheckedAt,
				LastIntegritySucceeded,
				rehearsedAt,
				succeeded
			);
		}
		#endregion
	}
}
