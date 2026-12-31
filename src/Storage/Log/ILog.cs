using BigRedProf.Data.Core;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A consumer handle bound to one replica of a log.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public interface ILog
	{
		#region properties
		/// <summary>
		/// The immutable definition of this log.
		/// </summary>
		LogDefinition Definition
		{
			get;
		}

		/// <summary>
		/// Integrity operations bound to this handle's replica.
		/// </summary>
		ILogIntegrity Integrity
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns the committed length, in bits.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed length.</returns>
		ValueTask<long> GetCommittedBitLengthAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Opens an independent reader at a committed offset, including the current end.
		/// </summary>
		/// <param name="bitOffset">The starting offset. Must be in <c>[0, committed length]</c>.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A reader that owns its own cursor.</returns>
		ValueTask<ILogReader> OpenReaderAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Acquires the exclusive local writer session for the supplied token.
		/// </summary>
		/// <param name="writerToken">The current writer token. Must not be null. Empty tokens are allowed.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive writer session.</returns>
		ValueTask<ILogWriter> OpenWriterAsync(
			Code writerToken,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
