using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	/// <summary>
	/// Wraps a log so tests can fail or pause the next bookmark computation.
	/// </summary>
	internal sealed class ChronicleBookmarkFaultLog : ILog
	{
		#region fields
		private readonly ILog _inner;
		private readonly ChronicleBookmarkFaultIntegrity _integrity;
		#endregion

		#region constructors
		public ChronicleBookmarkFaultLog(ILog inner)
		{
			if(inner == null)
				throw new ArgumentNullException(nameof(inner));
			_inner = inner;
			_integrity = new ChronicleBookmarkFaultIntegrity(inner.Integrity);
		}
		#endregion

		#region properties
		public LogDefinition Definition
		{
			get
			{
				return _inner.Definition;
			}
		}

		public ILogIntegrity Integrity
		{
			get
			{
				return _integrity;
			}
		}
		#endregion

		#region methods
		public void FailNextBookmark()
		{
			_integrity.FailNextBookmark();
		}

		public void ArmBookmarkPause()
		{
			_integrity.ArmPause();
		}

		public Task WaitUntilBookmarkPausedAsync()
		{
			return _integrity.WaitUntilReachedAsync();
		}

		public void ReleaseBookmarkPause()
		{
			_integrity.ReleasePause();
		}

		public ValueTask<long> GetCommittedBitLengthAsync(
			CancellationToken cancellationToken = default
		)
		{
			return _inner.GetCommittedBitLengthAsync(cancellationToken);
		}

		public ValueTask<ILogReader> OpenReaderAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		)
		{
			return _inner.OpenReaderAsync(bitOffset, cancellationToken);
		}

		public async ValueTask<ILogWriter> OpenWriterAsync(
			Code writerToken,
			CancellationToken cancellationToken = default
		)
		{
			ILogWriter innerWriter = await _inner.OpenWriterAsync(
				writerToken,
				cancellationToken
			).ConfigureAwait(false);
			return new ChronicleBookmarkFaultWriter(this, innerWriter);
		}
		#endregion

		#region nested types
		private sealed class ChronicleBookmarkFaultIntegrity : ILogIntegrity
		{
			#region fields
			private readonly object _gate;
			private readonly ILogIntegrity _inner;
			private TaskCompletionSource<bool>? _reached;
			private TaskCompletionSource<bool>? _release;
			private bool _failNext;
			private bool _pauseNext;
			#endregion

			#region constructors
			public ChronicleBookmarkFaultIntegrity(ILogIntegrity inner)
			{
				_gate = new object();
				_inner = inner;
				_failNext = false;
				_pauseNext = false;
			}
			#endregion

			#region methods
			public void FailNextBookmark()
			{
				lock(_gate)
				{
					_failNext = true;
				}
			}

			public void ArmPause()
			{
				lock(_gate)
				{
					_pauseNext = true;
					_reached = new TaskCompletionSource<bool>(
						TaskCreationOptions.RunContinuationsAsynchronously
					);
					_release = new TaskCompletionSource<bool>(
						TaskCreationOptions.RunContinuationsAsynchronously
					);
				}
			}

			public Task WaitUntilReachedAsync()
			{
				TaskCompletionSource<bool>? reached;
				lock(_gate)
				{
					reached = _reached;
				}

				if(reached == null)
				{
					throw new InvalidOperationException(
						"No bookmark pause is armed."
					);
				}

				return reached.Task;
			}

			public void ReleasePause()
			{
				TaskCompletionSource<bool>? release;
				lock(_gate)
				{
					release = _release;
					_pauseNext = false;
				}

				if(release != null)
					release.TrySetResult(true);
			}

			public async ValueTask<LogBookmark> GetBookmarkAsync(
				long bitOffset,
				CancellationToken cancellationToken = default
			)
			{
				bool failNext = false;
				bool pauseNext = false;
				TaskCompletionSource<bool>? reached = null;
				TaskCompletionSource<bool>? release = null;
				lock(_gate)
				{
					if(_failNext)
					{
						_failNext = false;
						failNext = true;
					}

					if(_pauseNext)
					{
						_pauseNext = false;
						pauseNext = true;
						reached = _reached;
						release = _release;
					}
				}

				if(pauseNext && reached != null && release != null)
				{
					reached.TrySetResult(true);
					using(cancellationToken.Register(() => release.TrySetCanceled(cancellationToken)))
					{
						await release.Task.ConfigureAwait(false);
					}
				}

				cancellationToken.ThrowIfCancellationRequested();
				if(failNext)
				{
					throw new InvalidOperationException(
						"injected bookmark integrity failure"
					);
				}

				return await _inner.GetBookmarkAsync(
					bitOffset,
					cancellationToken
				).ConfigureAwait(false);
			}

			public ValueTask VerifyAsync(
				LogBookmark bookmark,
				CancellationToken cancellationToken = default
			)
			{
				return _inner.VerifyAsync(bookmark, cancellationToken);
			}

			public ValueTask<SegmentDigests> GetSegmentDigestsAsync(
				long segmentNumber,
				CancellationToken cancellationToken = default
			)
			{
				return _inner.GetSegmentDigestsAsync(segmentNumber, cancellationToken);
			}
			#endregion
		}

		private sealed class ChronicleBookmarkFaultWriter : ILogWriter
		{
			#region fields
			private readonly ChronicleBookmarkFaultLog _log;
			private readonly ILogWriter _inner;
			#endregion

			#region constructors
			public ChronicleBookmarkFaultWriter(
				ChronicleBookmarkFaultLog log,
				ILogWriter inner
			)
			{
				_log = log;
				_inner = inner;
			}
			#endregion

			#region properties
			public ILog Log
			{
				get
				{
					return _log;
				}
			}
			#endregion

			#region methods
			public ValueTask<long> AppendAsync(
				Code content,
				CancellationToken cancellationToken = default
			)
			{
				return _inner.AppendAsync(content, cancellationToken);
			}

			public ValueTask<long> AppendAsync(
				long expectedBitOffset,
				Code content,
				CancellationToken cancellationToken = default
			)
			{
				return _inner.AppendAsync(
					expectedBitOffset,
					content,
					cancellationToken
				);
			}
			#endregion

			#region IAsyncDisposable methods
			public ValueTask DisposeAsync()
			{
				return _inner.DisposeAsync();
			}
			#endregion
		}
		#endregion
	}
}
