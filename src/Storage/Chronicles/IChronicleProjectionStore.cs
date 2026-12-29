using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Atomic projection checkpoint store. SQL and disk consumers can implement this later.
	/// </summary>
	/// <typeparam name="TState">The projection state type.</typeparam>
	internal interface IChronicleProjectionStore<TState>
	{
		#region methods
		/// <summary>
		/// Returns the committed projection bookmark, or null before the first commit.
		/// </summary>
		/// <returns>The committed bookmark.</returns>
		ChronicleBookmark? GetCommittedBookmark();

		/// <summary>
		/// Returns a copy of the committed projection state.
		/// </summary>
		/// <returns>The committed state.</returns>
		TState GetCommittedState();

		/// <summary>
		/// Applies <paramref name="nextState"/> and <paramref name="nextBookmark"/> only when
		/// the committed bookmark still equals <paramref name="expectedPrior"/>.
		/// A mismatch or thrown error leaves the previous state and bookmark unchanged.
		/// </summary>
		/// <param name="expectedPrior">The checkpoint the worker observed.</param>
		/// <param name="nextBookmark">The bookmark after the applied transactions. Must not be null.</param>
		/// <param name="nextState">The state after the applied transactions.</param>
		/// <returns>True when the compare-and-swap succeeded.</returns>
		bool TryCommit(
			ChronicleBookmark? expectedPrior,
			ChronicleBookmark nextBookmark,
			TState nextState
		);
		#endregion
	}
}
