using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// The disk log cannot answer because storage is unavailable, inaccessible, or faulted.
	/// Callers must not treat this as a missing log or as missing digest evidence.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogUnavailableException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates an unavailable-storage outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogUnavailableException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates an unavailable-storage outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LogUnavailableException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
