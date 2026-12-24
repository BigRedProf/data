using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	/// <summary>
	/// A Log whose previous writer commits once more just before the next writer is granted.
	/// </summary>
	internal sealed class LateCommitLog : ILog
	{
		#region fields
		private readonly ILog _inner;
		private readonly Func<Task> _beforeAcquire;
		#endregion

		#region constructors
		public LateCommitLog(ILog inner, Func<Task> beforeAcquire)
		{
			_inner = inner;
			_beforeAcquire = beforeAcquire;
		}
		#endregion

		#region ILog members
		public LogDefinition Definition => _inner.Definition;

		public ILogIntegrity Integrity => _inner.Integrity;

		public ValueTask<long> GetCommittedBitLengthAsync(CancellationToken cancellationToken = default)
		{
			return _inner.GetCommittedBitLengthAsync(cancellationToken);
		}

		public ValueTask<ILogReader> OpenReaderAsync(long bitOffset, CancellationToken cancellationToken = default)
		{
			return _inner.OpenReaderAsync(bitOffset, cancellationToken);
		}

		public async ValueTask<ILogWriter> OpenWriterAsync(Code writerToken, CancellationToken cancellationToken = default)
		{
			await _beforeAcquire();
			ILogWriter writer = await _inner.OpenWriterAsync(writerToken, cancellationToken);
			return new Writer(this, writer);
		}
		#endregion

		#region nested types
		private sealed class Writer : ILogWriter
		{
			private readonly ILog _log;
			private readonly ILogWriter _writer;

			public Writer(ILog log, ILogWriter writer)
			{
				_log = log;
				_writer = writer;
			}

			public ILog Log => _log;

			public ValueTask<long> AppendAsync(Code content, CancellationToken cancellationToken = default)
			{
				return _writer.AppendAsync(content, cancellationToken);
			}

			public ValueTask<long> AppendAsync(long expectedBitOffset, Code content, CancellationToken cancellationToken = default)
			{
				return _writer.AppendAsync(expectedBitOffset, content, cancellationToken);
			}

			public ValueTask DisposeAsync()
			{
				return _writer.DisposeAsync();
			}
		}
		#endregion
	}
}
