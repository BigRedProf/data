using BigRedProf.Data.Core;
using System;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Deposits and verifies media Codes, recording pending work before Record.
	/// </summary>
	internal static class MediaDepositHelper
	{
		#region functions
		/// <summary>
		/// Deposits <paramref name="code"/>, verifies it, and records pending work.
		/// </summary>
		/// <param name="vault">The Vault. Must not be null.</param>
		/// <param name="pendingWork">The pending-work ledger. Must not be null.</param>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="code">The Code to deposit. Must not be null.</param>
		/// <param name="evidence">Optional evidence text.</param>
		/// <returns>Verified evidence required before Record.</returns>
		public static MediaVerifiedEvidence DepositAndVerify(
			VaultStore vault,
			MediaPendingWork pendingWork,
			Guid resourceId,
			Code code,
			string? evidence
		)
		{
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(pendingWork == null)
				throw new ArgumentNullException(nameof(pendingWork));
			if(code == null)
				throw new ArgumentNullException(nameof(code));

			Multihash expected = Multihash.FromCode(code, MultihashAlgorithm.Sha256);
			pendingWork.Begin(resourceId, expected, code.Length);
			Multihash deposited = vault.Deposit(code, expected);
			if(!deposited.Equals(expected))
			{
				throw new ChronicleMediaException(
					"The Vault deposit identity did not match the Code identity."
				);
			}

			bool verified = vault.Verify(deposited);
			if(!verified)
			{
				throw new ChronicleMediaException(
					"The deposited Code failed Vault verification."
				);
			}

			pendingWork.MarkVerified(resourceId, deposited, code.Length);
			return new MediaVerifiedEvidence(
				resourceId,
				deposited,
				code.Length,
				evidence
			);
		}

		/// <summary>
		/// Accepts previously verified evidence after rechecking the Vault.
		/// </summary>
		/// <param name="vault">The Vault. Must not be null.</param>
		/// <param name="pendingWork">The pending-work ledger. Must not be null.</param>
		/// <param name="evidence">The verified evidence. Must not be null.</param>
		/// <returns>The same evidence after a fresh Vault check.</returns>
		public static MediaVerifiedEvidence AcceptVerifiedEvidence(
			VaultStore vault,
			MediaPendingWork pendingWork,
			MediaVerifiedEvidence evidence
		)
		{
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(pendingWork == null)
				throw new ArgumentNullException(nameof(pendingWork));
			if(evidence == null)
				throw new ArgumentNullException(nameof(evidence));

			pendingWork.Begin(
				evidence.ResourceId,
				evidence.ContentId,
				evidence.BitLength
			);
			if(!vault.Exists(evidence.ContentId))
			{
				throw new ChronicleMediaException(
					"Verified evidence named a Code that is not present in the Vault."
				);
			}

			bool verified = vault.Verify(evidence.ContentId);
			if(!verified)
			{
				throw new ChronicleMediaException(
					"Verified evidence failed a fresh Vault verification."
				);
			}

			Code retrieved = vault.Retrieve(evidence.ContentId);
			if(retrieved.Length != evidence.BitLength)
			{
				throw new ChronicleMediaException(
					"Verified evidence bit length does not match the Vault Code."
				);
			}

			pendingWork.MarkVerified(
				evidence.ResourceId,
				evidence.ContentId,
				evidence.BitLength
			);
			return evidence;
		}
		#endregion
	}
}
