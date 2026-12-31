using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// The request named an invalid range, definition, or overflowed a checked length.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogInvalidRangeException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates an invalid-range outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogInvalidRangeException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates an invalid-range outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LogInvalidRangeException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
