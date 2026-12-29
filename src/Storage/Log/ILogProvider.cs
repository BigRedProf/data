using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Creates and opens replica handles at one storage location.
	/// </summary>
	internal interface ILogProvider
	{
		#region methods
		/// <summary>
		/// Creates a new replica. Fails if the log identifier already exists at this location.
		/// </summary>
		/// <param name="definition">The immutable definition. Must not be null.</param>
		/// <param name="initialToken">The initial writer token. Must not be null. Empty tokens are allowed.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A handle to the new replica.</returns>
		ValueTask<ILogReplica> CreateAsync(
			LogDefinition definition,
			Code initialToken,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Opens an existing replica by log identifier.
		/// </summary>
		/// <param name="logId">The log identifier. Must not be empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A handle to the stored replica.</returns>
		ValueTask<ILogReplica> OpenAsync(
			Guid logId,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
