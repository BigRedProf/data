using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Stored or supplied bits do not match the claimed identity, length, or an
	/// existing committed copy.
	/// </summary>
	internal sealed class VaultIntegrityException : VaultException
	{
		#region constructors
		public VaultIntegrityException(string message)
			: base(message)
		{
		}

		public VaultIntegrityException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
