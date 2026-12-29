using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A provider handle bound to one stored replica incarnation.
	/// </summary>
	internal interface ILogReplica : IAsyncDisposable
	{
		#region properties
		/// <summary>
		/// The immutable definition of this replica.
		/// </summary>
		LogDefinition Definition
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns the committed length, in bits.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed length.</returns>
		ValueTask<long> GetCommittedBitLengthAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Reads an exact committed range. Fails rather than padding missing bits.
		/// </summary>
		/// <param name="bitOffset">The starting offset. Must be nonnegative.</param>
		/// <param name="bitCount">The exact number of bits to read. Must be positive and fit in one <see cref="Code"/>.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exact bits in the requested range.</returns>
		ValueTask<Code> ReadExactlyAsync(
			long bitOffset,
			int bitCount,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Acquires the exclusive local writer session for the supplied token.
		/// </summary>
		/// <param name="writerToken">The current writer token. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive provider writer.</returns>
		ValueTask<IProviderWriter> AcquireWriterAsync(
			Code writerToken,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Returns a consistent snapshot of the current token and committed length.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The writer state.</returns>
		ValueTask<WriterState> GetWriterStateAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Replaces the writer token when it matches <paramref name="expectedWriterToken"/>.
		/// </summary>
		/// <param name="expectedWriterToken">The token that must currently be granted. Must not be null.</param>
		/// <param name="newWriterToken">The replacement token. Must not be null and must differ from the expected token.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when the grant has changed.</returns>
		ValueTask ChangeWriterAsync(
			Code expectedWriterToken,
			Code newWriterToken,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Finds stored digest evidence for a segment, or null when none is stored.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The stored digests, or null.</returns>
		ValueTask<SegmentDigests?> FindDigestsAsync(
			long segmentNumber,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Stores digest evidence for a complete committed segment.
		/// </summary>
		/// <param name="digests">The digests to store. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when the evidence is stored.</returns>
		ValueTask StoreDigestsAsync(
			SegmentDigests digests,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Destroys this replica incarnation and invalidates open handles.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when the replica is destroyed.</returns>
		ValueTask DestroyAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Waits until the committed length exceeds <paramref name="bitOffset"/>.
		/// </summary>
		/// <param name="bitOffset">The reader's current offset. Must be nonnegative.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when more committed bits are available.</returns>
		ValueTask WaitForContentAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
