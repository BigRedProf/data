using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A consumer handle over one replica.
	/// </summary>
	internal sealed class LogHandle : ILog
	{
		#region fields
		private readonly ILogReplica _replica;
		private readonly LogIntegrity _integrity;
		#endregion

		#region constructors
		/// <summary>
		/// Binds a consumer handle to a replica.
		/// </summary>
		/// <param name="replica">The replica handle. Must not be null.</param>
		public LogHandle(ILogReplica replica)
		{
			if(replica == null)
				throw new ArgumentNullException(nameof(replica));
			_replica = replica;
			_integrity = new LogIntegrity(replica);
		}
		#endregion

		#region properties
		/// <inheritdoc/>
		public LogDefinition Definition
		{
			get
			{
				return _replica.Definition;
			}
		}

		/// <inheritdoc/>
		public ILogIntegrity Integrity
		{
			get
			{
				return _integrity;
			}
		}

		/// <summary>
		/// The replica handle behind this consumer.
		/// </summary>
		internal ILogReplica Replica
		{
			get
			{
				return _replica;
			}
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public ValueTask<long> GetCommittedBitLengthAsync(
			CancellationToken cancellationToken = default
		)
		{
			return _replica.GetCommittedBitLengthAsync(cancellationToken);
		}

		/// <inheritdoc/>
		public async ValueTask<ILogReader> OpenReaderAsync(
			long bitOffset,
			CancellationToken cancellationToken = default
		)
		{
			if(bitOffset < 0)
			{
				throw new LogInvalidRangeException(
					"Bit offset cannot be negative."
				);
			}

			long committedBitLength = await _replica.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(bitOffset > committedBitLength)
			{
				throw new LogInvalidRangeException(
					"A reader cannot open past the committed length."
				);
			}

			ILogReader reader = new LogReader(_replica, bitOffset);
			return reader;
		}

		/// <inheritdoc/>
		public async ValueTask<ILogWriter> OpenWriterAsync(
			Code writerToken,
			CancellationToken cancellationToken = default
		)
		{
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			IProviderWriter providerWriter = await _replica.AcquireWriterAsync(
				writerToken,
				cancellationToken
			).ConfigureAwait(false);
			ILogWriter writer = new LogWriter(this, providerWriter, writerToken);
			return writer;
		}
		#endregion
	}
}
