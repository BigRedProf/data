using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Base type for distinct log outcomes that callers must handle explicitly.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public class LogException : Exception
	{
		#region constructors
		/// <summary>
		/// Creates a log exception.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates a log exception with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LogException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// The supplied expected bit offset did not match the provider's current tail.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogOffsetMismatchException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates an offset-mismatch outcome.
		/// </summary>
		/// <param name="expectedBitOffset">The offset the caller supplied.</param>
		/// <param name="actualBitOffset">The tail the provider required.</param>
		public LogOffsetMismatchException(
			long expectedBitOffset,
			long actualBitOffset
		)
			: base(
				"The expected bit offset "
				+ expectedBitOffset
				+ " does not match the current tail "
				+ actualBitOffset
				+ "."
			)
		{
			ExpectedBitOffset = expectedBitOffset;
			ActualBitOffset = actualBitOffset;
		}
		#endregion

		#region properties
		/// <summary>
		/// The offset the caller supplied.
		/// </summary>
		public long ExpectedBitOffset
		{
			get;
		}

		/// <summary>
		/// The tail the provider required.
		/// </summary>
		public long ActualBitOffset
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// Another writer session already holds exclusive local authority.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogWriterBusyException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a busy-writer outcome.
		/// </summary>
		public LogWriterBusyException()
			: base("A writer session is already active on this replica.")
		{
		}
		#endregion
	}

	/// <summary>
	/// The supplied writer token does not match the replica's current grant.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogTokenMismatchException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a token-mismatch outcome.
		/// </summary>
		public LogTokenMismatchException()
			: base("The writer token does not match the replica's current grant.")
		{
		}
		#endregion
	}

	/// <summary>
	/// The writer session has been released, replaced, or otherwise invalidated.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogStaleSessionException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a stale-session outcome.
		/// </summary>
		public LogStaleSessionException()
			: base("The writer session is no longer valid.")
		{
		}
		#endregion
	}

	/// <summary>
	/// The append may have committed, but the caller cannot treat the result as a definite rejection.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogUnknownOutcomeException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates an unknown-outcome result.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogUnknownOutcomeException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Creates an unknown-outcome result with an inner cause.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		/// <param name="innerException">The inner cause. Must not be null.</param>
		public LogUnknownOutcomeException(
			string message,
			Exception innerException
		)
			: base(message, innerException)
		{
		}
		#endregion
	}

	/// <summary>
	/// The replica is shorter than the requested verified offset.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogReplicaBehindException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a replica-behind outcome.
		/// </summary>
		/// <param name="requestedBitOffset">The offset that was requested.</param>
		/// <param name="committedBitLength">The replica's committed length.</param>
		public LogReplicaBehindException(
			long requestedBitOffset,
			long committedBitLength
		)
			: base(
				"The replica committed length "
				+ committedBitLength
				+ " is behind the requested offset "
				+ requestedBitOffset
				+ "."
			)
		{
			RequestedBitOffset = requestedBitOffset;
			CommittedBitLength = committedBitLength;
		}
		#endregion

		#region properties
		/// <summary>
		/// The offset that was requested.
		/// </summary>
		public long RequestedBitOffset
		{
			get;
		}

		/// <summary>
		/// The replica's committed length.
		/// </summary>
		public long CommittedBitLength
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// Integrity evidence did not match the requested identity or prefix.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogIntegrityMismatchException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates an integrity-mismatch outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogIntegrityMismatchException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// Sealed-segment evidence is not yet available.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogIntegrityPendingException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a pending-integrity outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogIntegrityPendingException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// Stored content or metadata disagrees with trusted evidence.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogReplicaDivergedException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a divergence outcome.
		/// </summary>
		/// <param name="message">The outcome message. Must not be null.</param>
		public LogReplicaDivergedException(string message)
			: base(message)
		{
		}
		#endregion
	}

	/// <summary>
	/// The replica or handle has been destroyed and cannot be used.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogDestroyedException : LogException
	{
		#region constructors
		/// <summary>
		/// Creates a destroyed-replica outcome.
		/// </summary>
		public LogDestroyedException()
			: base("The replica has been destroyed.")
		{
		}
		#endregion
	}
}
