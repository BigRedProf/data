using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Base type for Vault failures that are distinct from ordinary argument errors.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public class VaultException : Exception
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
