using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An in-memory log provider. It models the contract but cannot claim power-loss durability.
	/// </summary>
	internal sealed class MemoryLogProvider : ILogProvider
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<Guid, MemoryLogStore> _stores;
		private readonly ILogFaultHook _faultHook;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a provider with a no-op fault hook.
		/// </summary>
		public MemoryLogProvider()
			: this(NullLogFaultHook.Instance)
		{
		}

		/// <summary>
		/// Creates a provider that observes the supplied fault hook.
		/// </summary>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		public MemoryLogProvider(ILogFaultHook faultHook)
		{
			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));
			_gate = new object();
			_stores = new Dictionary<Guid, MemoryLogStore>();
			_faultHook = faultHook;
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public ValueTask<ILogReplica> CreateAsync(
			LogDefinition definition,
			Code initialToken,
			CancellationToken cancellationToken = default
		)
		{
			if(definition == null)
				throw new ArgumentNullException(nameof(definition));
			if(initialToken == null)
				throw new ArgumentNullException(nameof(initialToken));
			cancellationToken.ThrowIfCancellationRequested();

			MemoryLogStore store = new MemoryLogStore(definition, initialToken, _faultHook);
			lock(_gate)
			{
				if(_stores.ContainsKey(definition.LogId))
				{
					throw new ArgumentException(
						"A replica with this log ID already exists at this location.",
						nameof(definition)
					);
				}

				_stores[definition.LogId] = store;
			}

			ILogReplica replica = new MemoryLogReplica(store, this);
			return new ValueTask<ILogReplica>(replica);
		}

		/// <inheritdoc/>
		public ValueTask<ILogReplica> OpenAsync(
			Guid logId,
			CancellationToken cancellationToken = default
		)
		{
			if(logId == Guid.Empty)
				throw new ArgumentException("Log ID cannot be empty.", nameof(logId));

			cancellationToken.ThrowIfCancellationRequested();

			MemoryLogStore? store;
			lock(_gate)
			{
				if(!_stores.TryGetValue(logId, out store) || store == null)
				{
					throw new LogInvalidRangeException(
						"No replica with this log ID exists at this location."
					);
				}
			}

			ILogReplica replica = new MemoryLogReplica(store, this);
			return new ValueTask<ILogReplica>(replica);
		}

		/// <summary>
		/// Creates a replica and returns a consumer handle.
		/// </summary>
		/// <param name="definition">The immutable definition. Must not be null.</param>
		/// <param name="initialToken">The initial writer token. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A consumer handle bound to the new replica.</returns>
		public async ValueTask<ILog> CreateLogAsync(
			LogDefinition definition,
			Code initialToken,
			CancellationToken cancellationToken = default
		)
		{
			ILogReplica replica = await CreateAsync(
				definition,
				initialToken,
				cancellationToken
			).ConfigureAwait(false);
			return new LogHandle(replica);
		}

		/// <summary>
		/// Opens a replica and returns a consumer handle.
		/// </summary>
		/// <param name="logId">The log identifier. Must not be empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A consumer handle bound to the stored replica.</returns>
		public async ValueTask<ILog> OpenLogAsync(
			Guid logId,
			CancellationToken cancellationToken = default
		)
		{
			ILogReplica replica = await OpenAsync(logId, cancellationToken).ConfigureAwait(false);
			return new LogHandle(replica);
		}

		/// <summary>
		/// Destroys the named replica incarnation.
		/// </summary>
		internal void Destroy(
			Guid logId,
			MemoryLogStore store
		)
		{
			lock(_gate)
			{
				MemoryLogStore? current;
				if(_stores.TryGetValue(logId, out current) && object.ReferenceEquals(current, store))
					_stores.Remove(logId);
			}

			store.Destroy();
		}
		#endregion
	}
}
