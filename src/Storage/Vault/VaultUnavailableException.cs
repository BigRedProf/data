using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// The Vault cannot answer because storage is unavailable or faulted. Callers
	/// must not treat this as absence or as an empty enumeration.
	/// </summary>
	internal sealed class VaultUnavailableException : VaultException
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
