using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// In-memory projection store with atomic compare-and-swap of state and bookmark.
	/// </summary>
	/// <typeparam name="TState">The projection state type.</typeparam>
	internal sealed class InMemoryChronicleProjectionStore<TState> : IChronicleProjectionStore<TState>
	{
		#region fields
		private readonly object _gate;
		private readonly Func<TState, TState> _clone;
		private TState _state;
		private ChronicleBookmark? _bookmark;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a store with the supplied initial state.
		/// </summary>
		/// <param name="initialState">The initial state.</param>
		/// <param name="clone">Copies state so failed commits cannot leak mutations. Must not be null.</param>
		public InMemoryChronicleProjectionStore(
			TState initialState,
			Func<TState, TState> clone
		)
		{
			if(clone == null)
				throw new ArgumentNullException(nameof(clone));

			_gate = new object();
			_clone = clone;
			_state = clone(initialState);
			_bookmark = null;
		}
		#endregion

		#region IChronicleProjectionStore methods
		/// <inheritdoc/>
		public ChronicleBookmark? GetCommittedBookmark()
		{
			lock(_gate)
			{
				return _bookmark;
			}
		}

		/// <inheritdoc/>
		public TState GetCommittedState()
		{
			lock(_gate)
			{
				return _clone(_state);
			}
		}

		/// <inheritdoc/>
		public bool TryCommit(
			ChronicleBookmark? expectedPrior,
			ChronicleBookmark nextBookmark,
			TState nextState
		)
		{
			if(nextBookmark == null)
				throw new ArgumentNullException(nameof(nextBookmark));

			lock(_gate)
			{
				if(!BookmarksEqual(_bookmark, expectedPrior))
					return false;

				TState committedState = _clone(nextState);
				_state = committedState;
				_bookmark = nextBookmark;
				return true;
			}
		}
		#endregion

		#region private methods
		private static bool BookmarksEqual(
			ChronicleBookmark? left,
			ChronicleBookmark? right
		)
		{
			if(left == null && right == null)
				return true;
			if(left == null || right == null)
				return false;

			return left.Equals(right);
		}
		#endregion
	}
}
