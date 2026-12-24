using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Base type for Chronicle outcomes that callers must handle explicitly.
	/// </summary>
	internal class ChronicleException : Exception
	{
		#region constructors
		/// <summary>
		/// Creates a Chronicle exception.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a Chronicle exception with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public ChronicleException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// Genesis or later history violated Chronicle binding rules.
	/// </summary>
	internal sealed class ChronicleGenesisException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a Genesis rejection.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleGenesisException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a Genesis rejection with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public ChronicleGenesisException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// A Story token definition conflicted with an existing binding.
	/// </summary>
	internal sealed class ChronicleTokenConflictException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a token-conflict outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleTokenConflictException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// A Draft named a Story that has no token in this Chronicle.
	/// </summary>
	internal sealed class ChronicleUnknownStoryException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates an unknown-Story outcome.
		/// </summary>
		/// <param name="storyId">The unknown trail. Must not be null.</param>
		public ChronicleUnknownStoryException(TextTrail storyId)
			: base("The Story '" + storyId + "' has no token in this Chronicle.")
		{
			StoryId = storyId;
		}
		#endregion

		#region properties
		/// <summary>
		/// The unknown Story identifier.
		/// </summary>
		public TextTrail StoryId
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// A packed constituent scribble occupied zero bits.
	/// </summary>
	internal sealed class ChronicleZeroBitScribbleException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a zero-bit scribble outcome.
		/// </summary>
		public ChronicleZeroBitScribbleException()
			: base("A constituent scribble must occupy at least one bit.")
		{
		}
		#endregion
	}

	/// <summary>
	/// A Draft contained no entries and cannot be published.
	/// </summary>
	internal sealed class ChronicleEmptyTransactionException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates an empty-transaction outcome.
		/// </summary>
		public ChronicleEmptyTransactionException()
			: base("A Chronicle transaction must contain at least one entry.")
		{
		}
		#endregion
	}

	/// <summary>
	/// A Draft was submitted or published more than once.
	/// </summary>
	internal sealed class ChronicleDraftSubmittedException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a double-submit outcome.
		/// </summary>
		public ChronicleDraftSubmittedException()
			: base("A Draft accepts a single caller and cannot be published twice.")
		{
		}
		#endregion
	}

	/// <summary>
	/// The expected Chronicle bookmark did not match the authoritative tail.
	/// </summary>
	internal sealed class ChronicleBookmarkConflictException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a bookmark-conflict outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleBookmarkConflictException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// A bookmark did not identify a complete transaction in this Chronicle history.
	/// </summary>
	internal sealed class ChronicleInvalidBookmarkException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates an invalid-bookmark outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleInvalidBookmarkException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// Publication may have committed, but the caller cannot treat the result as definite.
	/// </summary>
	internal sealed class ChronicleUnknownOutcomeException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates an unknown-outcome result.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public ChronicleUnknownOutcomeException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// Writer authority was paused after an unknown append outcome.
	/// </summary>
	internal sealed class ChronicleWriterFaultedException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a faulted-writer outcome.
		/// </summary>
		public ChronicleWriterFaultedException()
			: base(
				"Writer authority is paused after an unknown append outcome. Reopen and reconcile before publishing again."
			)
		{
		}
		#endregion
	}

	/// <summary>
	/// Publication requires an authoritative writer session.
	/// </summary>
	internal sealed class ChronicleWriterRequiredException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a writer-required outcome.
		/// </summary>
		public ChronicleWriterRequiredException()
			: base("This Chronicle handle has no writer authority.")
		{
		}
		#endregion
	}

	/// <summary>
	/// Committed Chronicle bits could not be interpreted as legal history.
	/// </summary>
	internal sealed class ChronicleHistoryException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a history-corruption outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleHistoryException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a history-corruption outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public ChronicleHistoryException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}
}
