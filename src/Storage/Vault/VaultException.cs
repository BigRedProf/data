using System;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Base type for Vault failures that are distinct from ordinary argument errors.
	/// </summary>
	internal class VaultException : Exception
	{
		#region constructors
		public VaultException(string message)
			: base(message)
		{
		}

		public VaultException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
