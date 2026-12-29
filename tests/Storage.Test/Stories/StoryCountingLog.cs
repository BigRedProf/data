using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Stories
{
	internal sealed class StoryCountingLog : ILog
	{
		#region fields
		private readonly ILog _inner;
		#endregion

		#region constructors
		public StoryCountingLog(ILog inner)
		{
			_inner = inner;
			ReadAvailableCount = 0;
			BitsRead = 0;
		}
		#endregion

		#region properties
		public int ReadAvailableCount
		{
			get;
			private set;
		}

		public long BitsRead
		{
			get;
			private set;
		}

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
				return _inner.Integrity;
			}
		}
		#endregion

		#region methods
		public ValueTask<long> GetCommittedBitLengthAsync(
			CancellationToken cancellationToken = default
		)
		{
			return _inner.GetCommittedBitLengthAsync(cancellationToken);
		}

		public async ValueTask<ILogReader> OpenReaderAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		)
		{
			ILogReader innerReader = await _inner.OpenReaderAsync(
				bitOffset,
				cancellationToken
			).ConfigureAwait(false);
			ILogReader countingReader = new StoryCountingLogReader(this, innerReader);
			return countingReader;
		}

		public ValueTask<ILogWriter> OpenWriterAsync(
			Code writerToken,
			CancellationToken cancellationToken = default
		)
		{
			return _inner.OpenWriterAsync(writerToken, cancellationToken);
		}

		internal void RecordRead(int bitCount)
		{
			ReadAvailableCount++;
			BitsRead += bitCount;
		}
		#endregion

		#region nested types
		private sealed class StoryCountingLogReader : ILogReader
		{
			#region fields
			private readonly StoryCountingLog _log;
			private readonly ILogReader _inner;
			#endregion

			#region constructors
			public StoryCountingLogReader(
				StoryCountingLog log,
				ILogReader inner
			)
			{
				_log = log;
				_inner = inner;
			}
			#endregion

			#region properties
			public long BitOffset
			{
				get
				{
					return _inner.BitOffset;
				}
			}
			#endregion

			#region methods
			public async ValueTask<Code> ReadAvailableAsync(
				int maxBitCount,
				CancellationToken cancellationToken = default
			)
			{
				Code bits = await _inner.ReadAvailableAsync(
					maxBitCount,
					cancellationToken
				).ConfigureAwait(false);
				_log.RecordRead(bits.Length);
				return bits;
			}

			public ValueTask WaitForContentAsync(
				CancellationToken cancellationToken = default
			)
			{
				return _inner.WaitForContentAsync(cancellationToken);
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
