using System;

namespace BigRedProf.Data.Storage.Libraries
{
	/// <summary>
	/// Base type for distinct Library outcomes that callers must handle explicitly.
	/// </summary>
	internal class LibraryException : Exception
	{
		#region constructors
		/// <summary>
		/// Creates a Library exception.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a Library exception with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LibraryException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// A resource reference, Library identifier, or copy binding is already registered.
	/// </summary>
	internal sealed class LibraryDuplicateRegistrationException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates a duplicate-registration outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryDuplicateRegistrationException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// The requested Library, resource, Chronicle, or copy is not registered.
	/// </summary>
	internal sealed class LibraryNotFoundException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates a not-found outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryNotFoundException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// The registered resource kind does not match the requested open.
	/// </summary>
	internal sealed class LibraryKindMismatchException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates a kind-mismatch outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryKindMismatchException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// The catalog, Library, resource, or copy is registered but currently unreachable.
	/// Callers must not treat this as absence or as an empty catalog.
	/// </summary>
	internal sealed class LibraryUnavailableException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates an unavailable outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryUnavailableException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates an unavailable outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LibraryUnavailableException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// A default copy cannot be chosen because the Chronicle has several copies and no default.
	/// </summary>
	internal sealed class LibraryAmbiguousBindingException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates an ambiguous-binding outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryAmbiguousBindingException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// A registration exists, but its live provider binding or backing content is missing.
	/// Opening must fail rather than invent empty storage.
	/// </summary>
	internal sealed class LibraryStaleBindingException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates a stale-binding outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryStaleBindingException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a stale-binding outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LibraryStaleBindingException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// A persistent Library manifest is malformed, duplicated, or contains forbidden fields.
	/// </summary>
	internal sealed class LibraryManifestException : LibraryException
	{
		#region constructors
		/// <summary>
		/// Creates a manifest outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LibraryManifestException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a manifest outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LibraryManifestException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
