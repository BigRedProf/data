using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A consumer writer session.
	/// </summary>
	internal sealed class LogWriter : ILogWriter
	{
		#region fields
		private readonly LogHandle _log;
		private readonly IProviderWriter _providerWriter;
		private readonly Code _writerToken;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a consumer writer.
		/// </summary>
		/// <param name="log">The opening log handle. Must not be null.</param>
		/// <param name="providerWriter">The provider session. Must not be null.</param>
		/// <param name="writerToken">The acquired writer token. Must not be null.</param>
		public LogWriter(
			LogHandle log,
			IProviderWriter providerWriter,
			Code writerToken
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(providerWriter == null)
				throw new ArgumentNullException(nameof(providerWriter));
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			_log = log;
			_providerWriter = providerWriter;
			_writerToken = writerToken;
			_disposed = false;
		}
		#endregion

		#region properties
		/// <inheritdoc/>
		public ILog Log
		{
			get
			{
				return _log;
			}
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public async ValueTask<long> AppendAsync(
			Code content,
			CancellationToken cancellationToken = default
		)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			ThrowIfDisposed();

			WriterState writerState = await _log.Replica.GetWriterStateAsync(
				cancellationToken
			).ConfigureAwait(false);
			long expectedBitOffset = writerState.CommittedBitLength;
			return await AppendAsync(
				expectedBitOffset,
				content,
				cancellationToken
			).ConfigureAwait(false);
		}

		/// <inheritdoc/>
		public ValueTask<long> AppendAsync(
			long expectedBitOffset,
			Code content,
			CancellationToken cancellationToken = default
		)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			ThrowIfDisposed();

			if(expectedBitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Expected bit offset cannot be negative."
				);
			}

			if(content.Length == 0)
			{
				throw new ArgumentException(
					"Empty appends are rejected.",
					nameof(content)
				);
			}

			return _providerWriter.AppendAsync(
				_writerToken,
				expectedBitOffset,
				content,
				cancellationToken
			);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			if(_disposed)
				return;

			_disposed = true;
			await _providerWriter.DisposeAsync().ConfigureAwait(false);
		}
		#endregion

		#region private methods
		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new LogStaleSessionException();
		}
		#endregion
	}
}
