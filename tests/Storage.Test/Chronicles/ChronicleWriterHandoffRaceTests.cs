using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleWriterHandoffRaceTests
	{
		#region tests
		/// <summary>
		/// Regression for a writer-handoff race: a prior writer can commit a final
		/// transaction and release its session after OpenWriterAsync's reader replay
		/// has already taken its history snapshot but before OpenWriterAsync acquires
		/// the exclusive writer session. OpenWriterAsync must catch up on that
		/// transaction before attaching the writer, or the returned Chronicle keeps a
		/// stale transaction offset, token table, and media ledger.
		/// </summary>
		[Fact]
		public async Task OpenWriterAsync_CatchesUpHistoryCommittedBetweenReplayAndWriterAcquisition()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle genesis = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				null
			))
			{
			}

			TextTrail lateStoryId = new TextTrail("Football", "LateBinding");
			Code lateToken = new Code("00001000");

			RaceInjectingLog racingLog = new RaceInjectingLog(
				log,
				async () =>
				{
					await using(Chronicle priorWriter = await Chronicle.OpenWriterAsync(
						log,
						piedPiper,
						ChronicleTestHelpers.EmptyToken()
					).ConfigureAwait(false))
					{
						await priorWriter.DefineTokenAsync(
							lateStoryId,
							lateToken,
							new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
						).ConfigureAwait(false);
					}
				}
			);

			await using(Chronicle chronicle = await Chronicle.OpenWriterAsync(
				racingLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				// One snapshot for OpenAsync's reader replay, one more for the
				// writer-side catch-up replay this regression test exists to prove.
				Assert.Equal(2, racingLog.ReplaySnapshotCount);

				Code boundToken;
				Assert.True(chronicle.TryResolveToken(lateStoryId, out boundToken));
				Assert.Equal(lateToken, boundToken);

				TextTrail afterId = new TextTrail("Football", "AfterHandoff");
				Code afterToken = new Code("00001001");
				ChronicleBookmark bookmark = await chronicle.DefineTokenAsync(
					afterId,
					afterToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				);
				Assert.NotNull(bookmark);

				Code resolvedAfterToken;
				Assert.True(chronicle.TryResolveToken(afterId, out resolvedAfterToken));
				Assert.Equal(afterToken, resolvedAfterToken);
			}

			await using(Chronicle reopened = await Chronicle.OpenAsync(log, piedPiper))
			{
				Code reopenedLate;
				Assert.True(reopened.TryResolveToken(lateStoryId, out reopenedLate));
				Assert.Equal(lateToken, reopenedLate);

				Code reopenedAfter;
				Assert.True(
					reopened.TryResolveToken(
						new TextTrail("Football", "AfterHandoff"),
						out reopenedAfter
					)
				);
			}
		}
		#endregion
	}

	/// <summary>
	/// Wraps a log and runs a supplied action the first time the committed length is
	/// snapshotted, after capturing that snapshot but before returning it — simulating
	/// another writer committing and releasing between a reader replay and a later
	/// writer acquiring exclusive authority.
	/// </summary>
	internal sealed class RaceInjectingLog : ILog
	{
		#region fields
		private readonly ILog _inner;
		private readonly Func<Task> _raceAction;
		private int _replaySnapshotCount;
		#endregion

		#region constructors
		public RaceInjectingLog(
			ILog inner,
			Func<Task> raceAction
		)
		{
			_inner = inner;
			_raceAction = raceAction;
			_replaySnapshotCount = 0;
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
				return _inner.Integrity;
			}
		}

		public int ReplaySnapshotCount
		{
			get
			{
				return _replaySnapshotCount;
			}
		}
		#endregion

		#region methods
		public async ValueTask<long> GetCommittedBitLengthAsync(
			CancellationToken cancellationToken = default
		)
		{
			long baseline = await _inner.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(Interlocked.Increment(ref _replaySnapshotCount) == 1)
				await _raceAction().ConfigureAwait(false);

			return baseline;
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
			return new RaceInjectingLogWriter(this, innerWriter);
		}
		#endregion

		#region nested types
		/// <summary>
		/// Reports its owning <see cref="RaceInjectingLog"/> as <see cref="Log"/> so a
		/// Story built on the wrapper still recognizes this writer as its own, even
		/// though the writer session itself is the real inner log's.
		/// </summary>
		private sealed class RaceInjectingLogWriter : ILogWriter
		{
			private readonly RaceInjectingLog _log;
			private readonly ILogWriter _inner;

			public RaceInjectingLogWriter(
				RaceInjectingLog log,
				ILogWriter inner
			)
			{
				_log = log;
				_inner = inner;
			}

			public ILog Log
			{
				get
				{
					return _log;
				}
			}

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
				return _inner.AppendAsync(expectedBitOffset, content, cancellationToken);
			}

			public ValueTask DisposeAsync()
			{
				return _inner.DisposeAsync();
			}
		}
		#endregion
	}
}
