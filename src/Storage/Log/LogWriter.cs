using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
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
		private readonly object _gate;
		private readonly LogHandle _log;
		private readonly IProviderWriter _providerWriter;
		private readonly Code _writerToken;
		private readonly List<Task> _outstanding;
		private bool _disposed;
		private bool _faulted;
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
			_gate = new object();
			_log = log;
			_providerWriter = providerWriter;
			_writerToken = writerToken;
			_outstanding = new List<Task>();
			_disposed = false;
			_faulted = false;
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
		public ValueTask<long> AppendAsync(
			Code content,
			CancellationToken cancellationToken = default
		)
		{
			if(content == null)
				throw new ArgumentNullException(nameof(content));

			if(content.Length == 0)
			{
				throw new ArgumentException(
					"Empty appends are rejected.",
					nameof(content)
				);
			}

			return StartTrackedAppend(
				delegate
				{
					return _providerWriter.AppendAsync(
						_writerToken,
						content,
						cancellationToken
					);
				}
			);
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

			return StartTrackedAppend(
				delegate
				{
					return _providerWriter.AppendAsync(
						_writerToken,
						expectedBitOffset,
						content,
						cancellationToken
					);
				}
			);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			Task[] outstanding;
			lock(_gate)
			{
				if(_disposed)
					return;

				_disposed = true;
				outstanding = _outstanding.ToArray();
			}

			Exception? settlementFailure = null;
			try
			{
				await Task.WhenAll(outstanding).ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				settlementFailure = exception;
			}

			await _providerWriter.DisposeAsync().ConfigureAwait(false);

			if(settlementFailure != null)
			{
				throw new LogUnknownOutcomeException(
					"Writer disposal observed an unsettled append outcome.",
					settlementFailure
				);
			}
		}
		#endregion

		#region private methods
		private ValueTask<long> StartTrackedAppend(Func<ValueTask<long>> startAppend)
		{
			TaskCompletionSource<long> registration = new TaskCompletionSource<long>(
				TaskCreationOptions.RunContinuationsAsynchronously
			);
			lock(_gate)
			{
				ThrowIfUnusable();
				_outstanding.Add(registration.Task);
			}

			return RunTrackedAppendAsync(startAppend, registration);
		}

		private async ValueTask<long> RunTrackedAppendAsync(
			Func<ValueTask<long>> startAppend,
			TaskCompletionSource<long> registration
		)
		{
			try
			{
				long endOffset = await startAppend().ConfigureAwait(false);
				registration.TrySetResult(endOffset);
				return endOffset;
			}
			catch(Exception exception)
			{
				if(exception is LogUnknownOutcomeException)
				{
					lock(_gate)
					{
						_faulted = true;
					}

					MemoryProviderWriter? memoryWriter = _providerWriter as MemoryProviderWriter;
					if(memoryWriter != null)
						memoryWriter.Fault();
				}

				registration.TrySetException(exception);
				throw;
			}
			finally
			{
				lock(_gate)
				{
					_outstanding.Remove(registration.Task);
				}
			}
		}

		private void ThrowIfUnusable()
		{
			if(_disposed || _faulted)
				throw new LogStaleSessionException();
		}
		#endregion
	}
}
