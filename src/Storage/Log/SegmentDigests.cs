using BigRedProf.Data.Core;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Content, parent and cumulative head digests for one sealed segment.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class SegmentDigests : IEquatable<SegmentDigests>
	{
		#region constructors
		/// <summary>
		/// Creates a digest record for a sealed segment.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number. Must be nonnegative.</param>
		/// <param name="content">The content digest. Must not be null.</param>
		/// <param name="parent">The parent digest. Must not be null.</param>
		/// <param name="head">The cumulative head digest. Must not be null.</param>
		public SegmentDigests(
			long segmentNumber,
			Multihash content,
			Multihash parent,
			Multihash head
		)
		{
			if(segmentNumber < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(segmentNumber),
					"Segment number cannot be negative."
				);
			}

			if(content == null)
				throw new ArgumentNullException(nameof(content));
			if(parent == null)
				throw new ArgumentNullException(nameof(parent));
			if(head == null)
				throw new ArgumentNullException(nameof(head));
			SegmentNumber = segmentNumber;
			Content = content;
			Parent = parent;
			Head = head;
		}
		#endregion

		#region properties
		/// <summary>
		/// The zero-based segment number.
		/// </summary>
		public long SegmentNumber
		{
			get;
		}

		/// <summary>
		/// The digest of the segment's exact bits.
		/// </summary>
		public Multihash Content
		{
			get;
		}

		/// <summary>
		/// The parent digest: the baseline for segment 0, otherwise the preceding head.
		/// </summary>
		public Multihash Parent
		{
			get;
		}

		/// <summary>
		/// The cumulative head digest after this segment.
		/// </summary>
		public Multihash Head
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns true when both records describe the same segment evidence.
		/// </summary>
		/// <param name="other">The other record, or null.</param>
		/// <returns>True when the records are equal.</returns>
		public bool Equals(SegmentDigests? other)
		{
			if(other == null)
				return false;

			if(SegmentNumber != other.SegmentNumber)
				return false;

			if(Content != other.Content)
				return false;

			if(Parent != other.Parent)
				return false;

			return Head == other.Head;
		}
		#endregion

		#region object methods
		/// <inheritdoc/>
		public override bool Equals(object? obj)
		{
			return Equals(obj as SegmentDigests);
		}

		/// <inheritdoc/>
		public override int GetHashCode()
		{
			return HashCode.Combine(SegmentNumber, Content, Parent, Head);
		}
		#endregion
	}
}
