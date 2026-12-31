using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// A deposit or retrieval transfer was truncated, interrupted, or otherwise
	/// incomplete. No unpublished Code is made visible.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class VaultTransferException : VaultException
	{
		#region constructors
		public VaultTransferException(string message)
			: base(message)
		{
		}

		public VaultTransferException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
