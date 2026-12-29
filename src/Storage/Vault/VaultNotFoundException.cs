using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// The requested Code is not committed in this Vault.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class VaultNotFoundException : VaultException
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
