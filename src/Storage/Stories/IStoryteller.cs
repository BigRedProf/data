using BigRedProf.Data.Storage.Log;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// A forward-only cursor that tells one complete scribble at a time.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	/// <typeparam name="T">The model type.</typeparam>
	[Experimental("BRPSTORAGE001")]
	public interface IStoryteller<T> : IAsyncDisposable
	{
		#region properties
		/// <summary>
		/// The exclusive end offset of the last delivered scribble. Advances only on successful
		/// <see cref="TellAsync"/>.
		/// </summary>
		long BitOffset
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns true when a complete scribble is already committed. Never waits for future
		/// appends and never advances <see cref="BitOffset"/>.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>True when <see cref="TellAsync"/> can deliver immediately.</returns>
		ValueTask<bool> HasScribbleForMeAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Returns the next complete scribble, waiting for more bits when the tail is partial.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The next model, including legitimate default values.</returns>
		ValueTask<T> TellAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Returns a bookmark covering exactly the delivered prefix.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bookmark at <see cref="BitOffset"/>.</returns>
		ValueTask<LogBookmark> GetBookmarkAsync(CancellationToken cancellationToken = default);
		#endregion
	}
}
