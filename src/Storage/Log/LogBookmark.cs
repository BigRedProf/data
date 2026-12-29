using BigRedProf.Data.Core;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A replica-bound assertion of an exact log prefix.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class LogBookmark : IEquatable<LogBookmark>
	{
		#region constructors
		/// <summary>
		/// Creates a bookmark.
		/// </summary>
		/// <param name="logId">The log identifier. Must not be empty.</param>
		/// <param name="bitOffset">The exclusive end offset of the prefix. Must be nonnegative.</param>
		/// <param name="checksum">The canonical checksum of bits <c>[0, bitOffset)</c>. Must not be null.</param>
		public LogBookmark(
			Guid logId,
			long bitOffset,
			Multihash checksum
		)
		{
			if(logId == Guid.Empty)
				throw new ArgumentException("Log ID cannot be empty.", nameof(logId));

			if(bitOffset < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitOffset),
					"Bookmark offset cannot be negative."
				);
			}

			if(checksum == null)
				throw new ArgumentNullException(nameof(checksum));
			LogId = logId;
			BitOffset = bitOffset;
			Checksum = checksum;
		}
		#endregion

		#region properties
		/// <summary>
		/// The log identifier this bookmark is bound to.
		/// </summary>
		public Guid LogId
		{
			get;
		}

		/// <summary>
		/// The exclusive end offset of the bookmarked prefix.
		/// </summary>
		public long BitOffset
		{
			get;
		}

		/// <summary>
		/// The canonical checksum of the exact prefix.
		/// </summary>
		public Multihash Checksum
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns true when both bookmarks name the same identity, offset and checksum.
		/// </summary>
		/// <param name="other">The other bookmark, or null.</param>
		/// <returns>True when the bookmarks are equal.</returns>
		public bool Equals(LogBookmark? other)
		{
			if(other == null)
				return false;

			if(LogId != other.LogId)
				return false;

			if(BitOffset != other.BitOffset)
				return false;

			return Checksum == other.Checksum;
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			return Equals(obj as LogBookmark);
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			return HashCode.Combine(LogId, BitOffset, Checksum);
		}
		#endregion
	}
}
