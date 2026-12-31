using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Stored or supplied bits do not match the claimed identity, length, or an
	/// existing committed copy.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class VaultIntegrityException : VaultException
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
