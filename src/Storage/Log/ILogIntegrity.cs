using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Replica-bound integrity operations for bookmarks and sealed segments.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public interface ILogIntegrity
	{
		#region methods
		/// <summary>
		/// Computes a bookmark for the exact prefix ending at <paramref name="bitOffset"/>.
		/// </summary>
		/// <param name="bitOffset">The exclusive end offset. Must be in <c>[0, committed length]</c>.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bookmark for this replica's identity and prefix.</returns>
		ValueTask<LogBookmark> GetBookmarkAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Verifies that this replica matches the bookmark's identity, offset and checksum.
		/// </summary>
		/// <param name="bookmark">The bookmark to verify. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes only when verification succeeds.</returns>
		ValueTask VerifyAsync(
			LogBookmark bookmark,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Returns verified digest evidence for a sealed segment.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The sealed segment digests.</returns>
		ValueTask<SegmentDigests> GetSegmentDigestsAsync(
			long segmentNumber,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
