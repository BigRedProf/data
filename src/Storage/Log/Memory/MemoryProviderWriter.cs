using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An exclusive in-memory provider writer session.
	/// </summary>
	internal sealed class MemoryProviderWriter : IProviderWriter
	{
		#region fields
		private readonly MemoryLogReplica _replica;
		private readonly Guid _sessionId;
		private readonly Code _writerToken;
		private readonly SemaphoreSlim _sessionGate;
		private bool _disposed;
		private bool _faulted;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a provider writer for an acquired session.
		/// </summary>
		/// <param name="replica">The replica handle. Must not be null.</param>
		/// <param name="sessionId">The acquired session identifier.</param>
		/// <param name="initialBitOffset">The committed length at acquisition.</param>
		/// <param name="writerToken">The token used to acquire the session. Must not be null.</param>
		public MemoryProviderWriter(
			MemoryLogReplica replica,
			Guid sessionId,
			long initialBitOffset,
			Code writerToken
		)
		{
			if(replica == null)
				throw new ArgumentNullException(nameof(replica));
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			_replica = replica;
			_sessionId = sessionId;
			InitialBitOffset = initialBitOffset;
			_writerToken = writerToken;
			_sessionGate = new SemaphoreSlim(1, 1);
			_disposed = false;
			_faulted = false;
		}
		#endregion

		#region properties
		/// <inheritdoc/>
		public long InitialBitOffset
		{
			get;
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public ValueTask<long> AppendAsync(
			Code expectedWriterToken,
			Code content,
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfUnusable(expectedWriterToken, content);
			return AppendSerializedAsync(
				expectedWriterToken,
				null,
				content,
				cancellationToken
			);
		}

		/// <inheritdoc/>
		public ValueTask<long> AppendAsync(
			Code expectedWriterToken,
			long expectedBitOffset,
			Code content,
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfUnusable(expectedWriterToken, content);
			return AppendSerializedAsync(
				expectedWriterToken,
				expectedBitOffset,
				content,
				cancellationToken
			);
		}

		private async ValueTask<long> AppendSerializedAsync(
			Code expectedWriterToken,
			long? expectedBitOffset,
			Code content,
			CancellationToken cancellationToken
		)
		{
			await _sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				ThrowIfUnusable(expectedWriterToken, content);
				return await _replica.AppendAsync(
					_sessionId,
					expectedWriterToken,
					expectedBitOffset,
					content,
					cancellationToken
				).ConfigureAwait(false);
			}
			finally
			{
				_sessionGate.Release();
			}
		}

		/// <summary>
		/// Marks this session faulted after an unknown append outcome.
		/// </summary>
		internal void Fault()
		{
			_faulted = true;
			_replica.ReleaseWriter(_sessionId);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public ValueTask DisposeAsync()
		{
			if(!_disposed)
			{
				_disposed = true;
				_replica.ReleaseWriter(_sessionId);
			}

			return default;
		}
		#endregion

		#region private methods
		private void ThrowIfUnusable(
			Code expectedWriterToken,
			Code content
		)
		{
			if(expectedWriterToken == null)
				throw new ArgumentNullException(nameof(expectedWriterToken));
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			if(_disposed || _faulted)
				throw new LogStaleSessionException();

			if(expectedWriterToken != _writerToken)
				throw new LogTokenMismatchException();
		}
		#endregion
	}
}
