using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// The requested Code is not committed in this Vault.
	/// </summary>
	internal sealed class VaultNotFoundException : VaultException
	{
		#region constructors
		public VaultNotFoundException(string message)
			: base(message)
		{
		}

		public VaultNotFoundException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
