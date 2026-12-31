using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An exclusive writer session on one log handle.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public interface ILogWriter : IAsyncDisposable
	{
		#region properties
		/// <summary>
		/// The exact log handle that opened this writer.
		/// </summary>
		ILog Log
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Appends content at the current reserved tail.
		/// </summary>
		/// <param name="content">The bits to append. Must not be null or empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive end offset of this append.</returns>
		ValueTask<long> AppendAsync(
			Code content,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Appends content only when the reserved tail equals <paramref name="expectedBitOffset"/>.
		/// </summary>
		/// <param name="expectedBitOffset">The offset the caller evaluated. Must be nonnegative.</param>
		/// <param name="content">The bits to append. Must not be null or empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive end offset of this append.</returns>
		ValueTask<long> AppendAsync(
			long expectedBitOffset,
			Code content,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
