namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Distinct media diagnoses. A missing Code is never classified from absence alone.
	/// </summary>
	internal enum MediaContentDiagnosis
	{
		/// <summary>
		/// Required content is present and verified.
		/// </summary>
		RetainedPresent = 1,

		/// <summary>
		/// Required content is missing even if another resource of the same Code was destroyed.
		/// </summary>
		MissingRequired = 2,

		/// <summary>
		/// Present content failed identity or length verification.
		/// </summary>
		Damaged = 3,

		/// <summary>
		/// The Vault could not answer.
		/// </summary>
		VaultUnavailable = 4,

		/// <summary>
		/// A Destroy decision ended the last claim and the Code is verified absent.
		/// </summary>
		IntentionallyDestroyed = 5,

		/// <summary>
		/// Destroy evidence is stale or unknown, so removal cannot be certified.
		/// </summary>
		StaleOrUnknownDestructionEvidence = 6,

		/// <summary>
		/// Deposit-before-Record pending work still protects the Code.
		/// </summary>
		PendingDeposit = 7,

		/// <summary>
		/// A managed copy is offline or unknown, so complete removal cannot be claimed.
		/// </summary>
		UnresolvedCopy = 8,

		/// <summary>
		/// The last claim ended, but the unclaimed Code is still present in the Vault.
		/// </summary>
		OutstandingRemovalObligation = 9
	}
}
