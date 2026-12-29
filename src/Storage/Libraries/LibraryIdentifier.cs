using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Shared validation for Library, resource, Chronicle, and copy identifiers.
	/// </summary>
	internal static class LibraryIdentifier
	{
		#region functions
		/// <summary>
		/// Rejects null, empty, whitespace, or colon-bearing identifiers.
		/// </summary>
		/// <param name="value">The identifier to validate.</param>
		/// <param name="parameterName">The parameter name for exceptions.</param>
		public static void Validate(
			string value,
			string parameterName
		)
		{
			if(value == null)
				throw new ArgumentNullException(parameterName);
			if(string.IsNullOrWhiteSpace(value))
			{
				throw new ArgumentException(
					"Value cannot be null or whitespace.",
					parameterName
				);
			}

			if(value.IndexOf(':') >= 0)
			{
				throw new ArgumentException(
					"Value cannot contain ':'.",
					parameterName
				);
			}
		}

		/// <summary>
		/// Rejects a missing Chronicle identifier. Chronicle identifiers may contain '/'.
		/// </summary>
		/// <param name="chronicleId">The Chronicle identifier.</param>
		/// <param name="parameterName">The parameter name for exceptions.</param>
		public static void ValidateChronicleId(
			string chronicleId,
			string parameterName
		)
		{
			if(chronicleId == null)
				throw new ArgumentNullException(parameterName);
			if(string.IsNullOrWhiteSpace(chronicleId))
			{
				throw new ArgumentException(
					"Value cannot be null or whitespace.",
					parameterName
				);
			}
		}
		#endregion
	}
}
