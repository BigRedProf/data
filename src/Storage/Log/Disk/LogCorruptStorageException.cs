using System;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Stored disk-log metadata or content cannot be interpreted as a valid replica.
	/// </summary>
	internal sealed class LogCorruptStorageException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a corrupt-storage outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogCorruptStorageException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a corrupt-storage outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LogCorruptStorageException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
