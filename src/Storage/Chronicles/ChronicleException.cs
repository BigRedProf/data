using BigRedProf.Data.Core;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Base type for Chronicle outcomes that callers must handle explicitly.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public class ChronicleException : Exception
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleGenesisException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleTokenConflictException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleUnknownStoryException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleZeroBitScribbleException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleEmptyTransactionException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleDraftSubmittedException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleBookmarkConflictException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleInvalidBookmarkException : ChronicleException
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

		/// <summary>
		/// Creates an invalid-bookmark outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public ChronicleInvalidBookmarkException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// Publication may have committed, but the caller cannot treat the result as definite.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleUnknownOutcomeException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleWriterFaultedException : ChronicleException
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
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleWriterRequiredException : ChronicleException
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
	/// A media lifecycle decision violated Chronicle retention rules.
	/// </summary>
	internal sealed class ChronicleMediaException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a media-lifecycle outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleMediaException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a media-lifecycle outcome with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public ChronicleMediaException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// Dependent publication is paused until an unknown outcome is reconciled.
	/// </summary>
	internal sealed class ChroniclePublicationPausedException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a paused-publication outcome.
		/// </summary>
		public ChroniclePublicationPausedException()
			: base(
				"Dependent publication is paused until the unknown outcome is reconciled."
			)
		{
		}
		#endregion
	}

	/// <summary>
	/// A projection checkpoint did not match the expected prior bookmark.
	/// </summary>
	internal sealed class ChronicleProjectionConflictException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a projection-conflict outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public ChronicleProjectionConflictException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// A caller's schema disagrees with the one recorded in the Story's definition.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleSchemaMismatchException : ChronicleException
	{
		#region constructors
		/// <summary>
		/// Creates a schema-mismatch outcome.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="agreedSchemaId">The schema the history recorded.</param>
		/// <param name="suppliedSchemaId">The schema the caller supplied.</param>
		public ChronicleSchemaMismatchException(
			TextTrail storyId,
			Guid agreedSchemaId,
			Guid suppliedSchemaId
		)
			: base(
				"The Story '" + storyId + "' is written in schema " + agreedSchemaId
				+ ", not " + suppliedSchemaId + "."
			)
		{
		}
		#endregion
	}

	/// <summary>
	/// Committed Chronicle bits could not be interpreted as legal history.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleHistoryException : ChronicleException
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
