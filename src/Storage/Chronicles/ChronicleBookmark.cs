using BigRedProf.Data.Storage.Log;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Identifies a complete transaction boundary in one specific Chronicle history.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleBookmark : IEquatable<ChronicleBookmark>
	{
		#region constructors
		/// <summary>
		/// Creates a Chronicle bookmark.
		/// </summary>
		/// <param name="chronicleLogId">The Chronicle / Log identity. Must not be empty.</param>
		/// <param name="logBookmark">The underlying prefix bookmark. Must not be null.</param>
		public ChronicleBookmark(
			Guid chronicleLogId,
			LogBookmark logBookmark
		)
		{
			if(chronicleLogId == Guid.Empty)
			{
				throw new ArgumentException(
					"Chronicle identity cannot be empty.",
					nameof(chronicleLogId)
				);
			}

			if(logBookmark == null)
				throw new ArgumentNullException(nameof(logBookmark));
			if(logBookmark.LogId != chronicleLogId)
			{
				throw new ArgumentException(
					"The log bookmark identity must match the Chronicle identity.",
					nameof(logBookmark)
				);
			}

			ChronicleLogId = chronicleLogId;
			LogBookmark = logBookmark;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Chronicle identity, equal to the underlying Log ID.
		/// </summary>
		public Guid ChronicleLogId
		{
			get;
		}

		/// <summary>
		/// The underlying Log bookmark at the exact transaction-end bit offset.
		/// </summary>
		public LogBookmark LogBookmark
		{
			get;
		}

		/// <summary>
		/// The exclusive end bit offset of the bookmarked transaction.
		/// </summary>
		public long BitOffset
		{
			get
			{
				return LogBookmark.BitOffset;
			}
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public bool Equals(ChronicleBookmark? other)
		{
			if(other == null)
				return false;

			if(ChronicleLogId != other.ChronicleLogId)
				return false;

			return LogBookmark.Equals(other.LogBookmark);
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			return Equals(obj as ChronicleBookmark);
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			return HashCode.Combine(ChronicleLogId, LogBookmark);
		}
		#endregion
	}
}
