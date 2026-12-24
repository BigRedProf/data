using System;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// Base type for Story outcomes that callers must handle explicitly.
	/// </summary>
	internal class StoryException : Exception
	{
		#region constructors
		/// <summary>
		/// Creates a Story exception.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public StoryException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a Story exception with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public StoryException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// A packed scribble occupied zero bits and cannot be appended.
	/// </summary>
	internal sealed class StoryZeroBitScribbleException : StoryException
	{
		#region constructors
		/// <summary>
		/// Creates a zero-bit scribble outcome.
		/// </summary>
		public StoryZeroBitScribbleException()
			: base("A scribble must occupy at least one bit.")
		{
		}
		#endregion
	}

	/// <summary>
	/// A decoder reported success without consuming any bits.
	/// </summary>
	internal sealed class StoryZeroProgressException : StoryException
	{
		#region constructors
		/// <summary>
		/// Creates a zero-progress decode outcome.
		/// </summary>
		public StoryZeroProgressException()
			: base("A successful decode must consume at least one bit.")
		{
		}
		#endregion
	}

	/// <summary>
	/// The supplied writer is not bound to this Story's log handle.
	/// </summary>
	internal sealed class StoryWriterMismatchException : StoryException
	{
		#region constructors
		/// <summary>
		/// Creates a writer-mismatch outcome.
		/// </summary>
		public StoryWriterMismatchException()
			: base("The writer is not bound to this Story's log handle.")
		{
		}
		#endregion
	}
}
