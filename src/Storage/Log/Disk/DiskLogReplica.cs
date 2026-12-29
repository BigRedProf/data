using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A handle bound to one disk replica incarnation.
	/// </summary>
	internal sealed class DiskLogReplica : ILogReplica
	{
		#region fields
		private readonly DiskLogStore _store;
		private readonly DiskLogProvider _provider;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a replica handle.
		/// </summary>
		/// <param name="store">The shared store. Must not be null.</param>
		/// <param name="provider">The owning provider. Must not be null.</param>
		public DiskLogReplica(
			DiskLogStore store,
			DiskLogProvider provider
		)
		{
			if(store == null)
				throw new ArgumentNullException(nameof(store));
			if(provider == null)
				throw new ArgumentNullException(nameof(provider));
			_store = store;
			_provider = provider;
			_disposed = false;
		}
		#endregion

		#region properties
		/// <inheritdoc/>
		public LogDefinition Definition
		{
			get
			{
				ThrowIfUnavailable();
				return _store.Definition;
			}
		}

		/// <summary>
		/// The shared store behind this handle.
		/// </summary>
		internal DiskLogStore Store
		{
			get
			{
				return _store;
			}
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public ValueTask<long> GetCommittedBitLengthAsync(
			CancellationToken cancellationToken = default
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			long length = _store.GetCommittedBitLength();
			return new ValueTask<long>(length);
		}

		/// <inheritdoc/>
		public async ValueTask<Code> ReadExactlyAsync(
			long bitOffset,
			int bitCount,
			CancellationToken cancellationToken = default
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			await _store.FaultHook.OnBoundaryAsync(
				LogFaultPoint.BeforeRead,
				cancellationToken
			).ConfigureAwait(false);
			ThrowIfUnavailable();
			Code bits = _store.ReadExactly(bitOffset, bitCount);
			await _store.FaultHook.OnBoundaryAsync(
				LogFaultPoint.AfterRead,
				cancellationToken
			).ConfigureAwait(false);
			ThrowIfUnavailable();
			return bits;
		}

		/// <inheritdoc/>
		public ValueTask<IProviderWriter> AcquireWriterAsync(
			Code writerToken,
			CancellationToken cancellationToken = default
		)
		{
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();

			DiskLogStore.WriterAcquisition acquisition = _store.AcquireWriter(writerToken);
			IProviderWriter writer = new DiskProviderWriter(
				this,
				acquisition.SessionId,
				acquisition.InitialBitOffset,
				writerToken
			);
			return new ValueTask<IProviderWriter>(writer);
		}

		/// <inheritdoc/>
		public ValueTask<WriterState> GetWriterStateAsync(
			CancellationToken cancellationToken = default
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			return new ValueTask<WriterState>(_store.GetWriterState());
		}

		/// <inheritdoc/>
		public ValueTask ChangeWriterAsync(
			Code expectedWriterToken,
			Code newWriterToken,
			CancellationToken cancellationToken = default
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			_store.ChangeWriter(expectedWriterToken, newWriterToken);
			return default;
		}

		/// <inheritdoc/>
		public ValueTask<SegmentDigests?> FindDigestsAsync(
			long segmentNumber,
			CancellationToken cancellationToken = default
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			return new ValueTask<SegmentDigests?>(_store.FindDigests(segmentNumber));
		}

		/// <inheritdoc/>
		public ValueTask StoreDigestsAsync(
			SegmentDigests digests,
			CancellationToken cancellationToken = default
		)
		{
			if(digests == null)
				throw new ArgumentNullException(nameof(digests));
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			_store.StoreDigests(digests);
			return default;
		}

		/// <inheritdoc/>
		public ValueTask DestroyAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			_provider.Destroy(_store.Definition.LogId, _store);
			return default;
		}

		/// <summary>
		/// Appends through this handle after invoking the append fault seam.
		/// </summary>
		internal async ValueTask<long> AppendAsync(
			Guid sessionId,
			Code expectedWriterToken,
			long? expectedBitOffset,
			Code content,
			CancellationToken cancellationToken
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfUnavailable();
			await _store.FaultHook.OnBoundaryAsync(
				LogFaultPoint.BeforeAppend,
				cancellationToken
			).ConfigureAwait(false);
			ThrowIfUnavailable();

			long endOffset = _store.Append(
				sessionId,
				expectedWriterToken,
				expectedBitOffset,
				content
			);

			try
			{
				await _store.FaultHook.OnBoundaryAsync(
					LogFaultPoint.AfterAppend,
					cancellationToken
				).ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				_store.ReleaseWriter(sessionId);
				throw new LogUnknownOutcomeException(
					"The append committed, but the result could not be confirmed.",
					exception
				);
			}

			return endOffset;
		}

		/// <summary>
		/// Releases a writer session owned by this handle.
		/// </summary>
		internal void ReleaseWriter(Guid sessionId)
		{
			_store.ReleaseWriter(sessionId);
		}

		/// <inheritdoc/>
		public async ValueTask WaitForContentAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfUnavailable();
			await _store.WaitForContentAsync(bitOffset, cancellationToken).ConfigureAwait(false);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return default;
		}
		#endregion

		#region private methods
		private void ThrowIfUnavailable()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(DiskLogReplica));

			_store.ThrowIfClosedOrDestroyed();
		}
		#endregion
	}
}
