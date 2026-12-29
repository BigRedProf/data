using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// The Vault cannot answer because storage is unavailable or faulted. Callers
	/// must not treat this as absence or as an empty enumeration.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class VaultUnavailableException : VaultException
	{
		#region constructors
		public VaultUnavailableException(string message)
			: base(message)
		{
		}

		public VaultUnavailableException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
