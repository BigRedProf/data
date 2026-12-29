using System;

namespace System.Diagnostics.CodeAnalysis
{
	/// <summary>
	/// Marks an API as experimental. Polyfill for target frameworks that do not
	/// ship <see cref="ExperimentalAttribute"/>.
	/// </summary>
	/// <remarks>
	/// netstandard2.1 does not include this attribute. The compiler still honors
	/// it when the type is present, so consumers targeting a TFM that supports
	/// experimental diagnostics receive the warning.
	/// </remarks>
	[AttributeUsage(
		AttributeTargets.Assembly
		| AttributeTargets.Module
		| AttributeTargets.Class
		| AttributeTargets.Struct
		| AttributeTargets.Enum
		| AttributeTargets.Constructor
		| AttributeTargets.Method
		| AttributeTargets.Property
		| AttributeTargets.Field
		| AttributeTargets.Event
		| AttributeTargets.Interface
		| AttributeTargets.Delegate,
		Inherited = false
	)]
	internal sealed class ExperimentalAttribute : Attribute
	{
		#region constructors
		/// <summary>
		/// Creates an experimental-API marker.
		/// </summary>
		/// <param name="diagnosticId">The diagnostic ID reported when the API is used.</param>
		public ExperimentalAttribute(string diagnosticId)
		{
			if(diagnosticId == null)
				throw new ArgumentNullException(nameof(diagnosticId));

			DiagnosticId = diagnosticId;
		}
		#endregion

		#region properties
		/// <summary>
		/// The diagnostic ID reported when the marked API is used.
		/// </summary>
		public string DiagnosticId
		{
			get;
		}

		/// <summary>
		/// Optional URL format that describes the experimental API.
		/// </summary>
		public string? UrlFormat
		{
			get;
			set;
		}

		/// <summary>
		/// Optional message reported with the diagnostic.
		/// </summary>
		public string? Message
		{
			get;
			set;
		}
		#endregion
	}
}
