using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An independent reader cursor over committed bits.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public interface ILogReader : IAsyncDisposable
	{
		#region properties
		/// <summary>
		/// The reader's current absolute bit offset.
		/// </summary>
		long BitOffset
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Reads up to <paramref name="maxBitCount"/> currently committed bits and advances by the bits returned.
		/// </summary>
		/// <param name="maxBitCount">The positive maximum number of bits to return.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bits read, or an empty code when the reader is at the committed tail.</returns>
		ValueTask<Code> ReadAvailableAsync(
			int maxBitCount,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Waits until the committed length exceeds the reader's current offset.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when more committed bits are available.</returns>
		ValueTask WaitForContentAsync(CancellationToken cancellationToken = default);
		#endregion
	}
}
