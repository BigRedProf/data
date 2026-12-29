using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An exclusive provider writer session.
	/// </summary>
	internal interface IProviderWriter : IAsyncDisposable
	{
		#region properties
		/// <summary>
		/// The committed length observed when the session was acquired.
		/// </summary>
		long InitialBitOffset
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Appends content at the reserved tail after checking token and session.
		/// </summary>
		/// <param name="expectedWriterToken">The token that must still be granted. Must not be null.</param>
		/// <param name="content">The bits to append. Must not be null or empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive end offset of this append.</returns>
		ValueTask<long> AppendAsync(
			Code expectedWriterToken,
			Code content,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Appends content after independently checking token, session and exact start offset.
		/// </summary>
		/// <param name="expectedWriterToken">The token that must still be granted. Must not be null.</param>
		/// <param name="expectedBitOffset">The exact start offset. Must equal the current tail.</param>
		/// <param name="content">The bits to append. Must not be null or empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive end offset of this append.</returns>
		ValueTask<long> AppendAsync(
			Code expectedWriterToken,
			long expectedBitOffset,
			Code content,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
