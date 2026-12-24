using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// A deposit or retrieval transfer was truncated, interrupted, or otherwise
	/// incomplete. No unpublished Code is made visible.
	/// </summary>
	internal sealed class VaultTransferException : VaultException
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
