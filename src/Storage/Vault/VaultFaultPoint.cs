namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Named boundaries where a rehearsal or test can pause or fail a Vault operation
	/// without sleeping.
	/// </summary>
	internal enum VaultFaultPoint
	{
		DepositAfterTransfer = 1,
		DepositAfterValidation = 2,
		DepositBeforePublication = 3,
		DepositAfterPublication = 4,
		RetrieveAfterAdmission = 5,
		RetrieveDuringTransfer = 6,
		Verify = 7,
		RemoveBefore = 8,
		RemoveAfter = 9,
		Exists = 10,
		Enumerate = 11,
		RemoveAfterMark = 12
	}
}
