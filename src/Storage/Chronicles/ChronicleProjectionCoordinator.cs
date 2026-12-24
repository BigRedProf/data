using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Applies complete Chronicle transactions and commits projection state with the bookmark.
	/// </summary>
	/// <typeparam name="TState">The projection state type.</typeparam>
	internal sealed class ChronicleProjectionCoordinator<TState>
	{
		#region fields
		private readonly Chronicle _chronicle;
		private readonly IChronicleProjectionStore<TState> _store;
		private readonly Func<TState, TState> _clone;
		private readonly Action<TState, ChronicleCommittedTransaction> _apply;
		private readonly IChronicleProjectionHook? _hook;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a projection coordinator.
		/// </summary>
		/// <param name="chronicle">The Chronicle. Must not be null.</param>
		/// <param name="store">The projection store. Must not be null.</param>
		/// <param name="clone">Copies working state. Must not be null.</param>
		/// <param name="apply">Applies one complete transaction. Must not be null.</param>
		/// <param name="hook">Optional interrupt hook.</param>
		public ChronicleProjectionCoordinator(
			Chronicle chronicle,
			IChronicleProjectionStore<TState> store,
			Func<TState, TState> clone,
			Action<TState, ChronicleCommittedTransaction> apply,
			IChronicleProjectionHook? hook
		)
		{
			if(chronicle == null)
				throw new ArgumentNullException(nameof(chronicle));
			if(store == null)
				throw new ArgumentNullException(nameof(store));
			if(clone == null)
				throw new ArgumentNullException(nameof(clone));
			if(apply == null)
				throw new ArgumentNullException(nameof(apply));

			_chronicle = chronicle;
			_store = store;
			_clone = clone;
			_apply = apply;
			_hook = hook;
		}
		#endregion

		#region methods
		/// <summary>
		/// Applies every complete transaction after the committed projection bookmark
		/// through <paramref name="targetBookmark"/>, then commits state and progress together.
		/// </summary>
		/// <param name="targetBookmark">The target bookmark, or null to use the current tail.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark after this run.</returns>
		public async ValueTask<ChronicleBookmark?> CatchUpAsync(
			ChronicleBookmark? targetBookmark,
			CancellationToken cancellationToken = default
		)
		{
			ChronicleBookmark? expectedPrior = _store.GetCommittedBookmark();
			TState working = _clone(_store.GetCommittedState());
			ChronicleBookmark? lastApplied = expectedPrior;

			ChronicleHistory.ChronicleReplayResult replay =
				await ChronicleHistory.ReplayCommittedAsync(
					_chronicle.Log,
					_chronicle.PiedPiper,
					cancellationToken
				).ConfigureAwait(false);
			await ValidateCheckpointAsync(
				expectedPrior,
				replay,
				"projection checkpoint",
				cancellationToken
			).ConfigureAwait(false);
			await ValidateCheckpointAsync(
				targetBookmark,
				replay,
				"projection target",
				cancellationToken
			).ConfigureAwait(false);

			for(int i = 0; i < replay.Transactions.Count; ++i)
			{
				long startOffset = 0;
				if(i > 0)
					startOffset = replay.EndOffsets[i - 1];

				long endOffset = replay.EndOffsets[i];
				if(expectedPrior != null && endOffset <= expectedPrior.BitOffset)
					continue;

				if(targetBookmark != null && endOffset > targetBookmark.BitOffset)
					break;

				LogBookmark logBookmark = await _chronicle.Log.Integrity.GetBookmarkAsync(
					endOffset,
					cancellationToken
				).ConfigureAwait(false);
				ChronicleBookmark bookmark = new ChronicleBookmark(
					_chronicle.ChronicleLogId,
					logBookmark
				);
				ChronicleCommittedTransaction committed = new ChronicleCommittedTransaction(
					replay.Transactions[i],
					bookmark,
					startOffset,
					endOffset
				);
				_apply(working, committed);
				lastApplied = bookmark;
			}

			if(lastApplied == null)
				return expectedPrior;

			if(
				expectedPrior != null
				&& lastApplied.Equals(expectedPrior)
			)
			{
				return expectedPrior;
			}

			if(_hook != null)
				_hook.BeforeCommit();

			bool committedSwap = _store.TryCommit(
				expectedPrior,
				lastApplied,
				working
			);
			if(!committedSwap)
			{
				throw new ChronicleProjectionConflictException(
					"The projection checkpoint changed before this worker could commit."
				);
			}

			if(_hook != null)
				_hook.AfterCommit();

			return lastApplied;
		}
		#endregion

		#region private methods
		private async ValueTask ValidateCheckpointAsync(
			ChronicleBookmark? bookmark,
			ChronicleHistory.ChronicleReplayResult replay,
			string role,
			CancellationToken cancellationToken
		)
		{
			if(bookmark == null)
				return;

			if(bookmark.ChronicleLogId != _chronicle.ChronicleLogId)
			{
				throw new ChronicleInvalidBookmarkException(
					"The " + role + " belongs to a different Chronicle history."
				);
			}

			if(bookmark.BitOffset != 0 && !IsTransactionBoundary(replay, bookmark.BitOffset))
			{
				throw new ChronicleInvalidBookmarkException(
					"The " + role + " does not identify a complete transaction boundary."
				);
			}

			LogBookmark actual = await _chronicle.Log.Integrity.GetBookmarkAsync(
				bookmark.BitOffset,
				cancellationToken
			).ConfigureAwait(false);
			if(!actual.Equals(bookmark.LogBookmark))
			{
				throw new ChronicleInvalidBookmarkException(
					"The " + role + " checksum does not match this Chronicle prefix."
				);
			}
		}

		private static bool IsTransactionBoundary(
			ChronicleHistory.ChronicleReplayResult replay,
			long bitOffset
		)
		{
			for(int i = 0; i < replay.EndOffsets.Count; ++i)
			{
				if(replay.EndOffsets[i] == bitOffset)
					return true;
			}

			return false;
		}
		#endregion
	}

	/// <summary>
	/// Optional interrupt points around the atomic projection commit.
	/// </summary>
	internal interface IChronicleProjectionHook
	{
		#region methods
		/// <summary>
		/// Called after effects are applied and before the atomic commit.
		/// </summary>
		void BeforeCommit();

		/// <summary>
		/// Called after the atomic commit succeeds.
		/// </summary>
		void AfterCommit();
		#endregion
	}
}
