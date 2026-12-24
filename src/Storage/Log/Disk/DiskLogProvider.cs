using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A durable disk log provider. One process should own a given root.
	/// </summary>
	/// <remarks>
	/// Failure model: this provider survives process crash and reopen of the same
	/// directory. An append is published only after segment files and the length
	/// fence have been flushed and the manifest has been renamed into place.
	/// Recovery ignores staging files and any packed bytes past the committed
	/// length. It never invents zeros for missing committed bits.
	///
	/// Scope: one process should own a given root. In-process callers share
	/// replica stores through this provider instance. Multi-process sharing of
	/// one root is unsupported; there is no lock file or distributed fencing.
	///
	/// Durability depends on the filesystem honoring
	/// <c>FileStream.Flush(true)</c> and same-volume rename. Directory fsync is
	/// not portable on netstandard2.1 and is not attempted.
	/// </remarks>
	internal sealed class DiskLogProvider : ILogProvider, IDisposable
	{
		#region static fields
		private static readonly object RegistryGate = new object();
		private static readonly Dictionary<string, RootRegistryEntry> Registry =
			new Dictionary<string, RootRegistryEntry>(StringComparer.Ordinal);
		#endregion

		#region fields
		private readonly object _gate;
		private readonly string _rootDirectory;
		private readonly ILogFaultHook _faultHook;
		private readonly Dictionary<Guid, DiskLogStore> _stores;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a provider rooted at <paramref name="rootDirectory"/>.
		/// </summary>
		/// <param name="rootDirectory">The storage root. Must not be null or whitespace.</param>
		public DiskLogProvider(string rootDirectory)
			: this(rootDirectory, NullLogFaultHook.Instance)
		{
		}

		/// <summary>
		/// Creates a provider that observes the supplied fault hook.
		/// </summary>
		/// <param name="rootDirectory">The storage root. Must not be null or whitespace.</param>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		public DiskLogProvider(
			string rootDirectory,
			ILogFaultHook faultHook
		)
		{
			if(rootDirectory == null)
				throw new ArgumentNullException(nameof(rootDirectory));
			if(string.IsNullOrWhiteSpace(rootDirectory))
			{
				throw new ArgumentException(
					"Value cannot be null or whitespace.",
					nameof(rootDirectory)
				);
			}

			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));

			_gate = new object();
			_rootDirectory = Path.GetFullPath(rootDirectory);
			_faultHook = faultHook;
			_stores = new Dictionary<Guid, DiskLogStore>();
			_disposed = false;

			EnsureRoot();
			RegisterRoot();
		}
		#endregion

		#region properties
		/// <summary>
		/// Absolute root directory of this provider.
		/// </summary>
		public string RootDirectory
		{
			get
			{
				return _rootDirectory;
			}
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
			ThrowIfDisposed();
			EnsureRoot();

			string logDirectory = DiskLogLayout.GetLogDirectory(_rootDirectory, definition.LogId);
			lock(_gate)
			{
				if(_stores.ContainsKey(definition.LogId))
				{
					throw new ArgumentException(
						"A replica with this log ID already exists at this location.",
						nameof(definition)
					);
				}

				if(DiskLogLayout.DirectoryExists(logDirectory)
					&& !DiskLogLayout.FileExists(DiskLogLayout.GetDestroyedPath(logDirectory)))
				{
					throw new ArgumentException(
						"A replica with this log ID already exists at this location.",
						nameof(definition)
					);
				}

				if(DiskLogLayout.DirectoryExists(logDirectory)
					&& DiskLogLayout.FileExists(DiskLogLayout.GetDestroyedPath(logDirectory)))
				{
					DeleteLogDirectory(logDirectory);
				}

				DiskLogStore store = DiskLogStore.Create(
					logDirectory,
					definition,
					initialToken,
					_faultHook
				);
				_stores[definition.LogId] = store;
				RememberStore(definition.LogId, store);
				ILogReplica replica = new DiskLogReplica(store, this);
				return new ValueTask<ILogReplica>(replica);
			}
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
			ThrowIfDisposed();
			EnsureRoot();

			DiskLogStore store = GetOrRecoverStore(logId);
			ILogReplica replica = new DiskLogReplica(store, this);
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
			DiskLogStore store
		)
		{
			store.Destroy();
			lock(_gate)
			{
				DiskLogStore? current;
				if(_stores.TryGetValue(logId, out current) && object.ReferenceEquals(current, store))
					_stores.Remove(logId);
			}

			ForgetStore(logId, store);
		}
		#endregion

		#region IDisposable methods
		/// <inheritdoc/>
		public void Dispose()
		{
			if(_disposed)
				return;

			_disposed = true;
			UnregisterRoot();
		}
		#endregion

		#region private methods
		private DiskLogStore GetOrRecoverStore(Guid logId)
		{
			lock(_gate)
			{
				DiskLogStore? existing;
				if(_stores.TryGetValue(logId, out existing) && existing != null)
					return existing;
			}

			DiskLogStore? shared = FindSharedStore(logId);
			if(shared != null)
			{
				lock(_gate)
				{
					_stores[logId] = shared;
				}

				return shared;
			}

			string logDirectory = DiskLogLayout.GetLogDirectory(_rootDirectory, logId);
			if(!DiskLogLayout.DirectoryExists(logDirectory)
				|| DiskLogLayout.FileExists(DiskLogLayout.GetDestroyedPath(logDirectory)))
			{
				throw new LogInvalidRangeException(
					"No replica with this log ID exists at this location."
				);
			}

			DiskLogStore recovered = DiskLogStore.Recover(logDirectory, _faultHook);
			lock(_gate)
			{
				DiskLogStore? raced;
				if(_stores.TryGetValue(logId, out raced) && raced != null)
					return raced;

				_stores[logId] = recovered;
			}

			RememberStore(logId, recovered);
			return recovered;
		}

		private void EnsureRoot()
		{
			try
			{
				if(!DiskLogLayout.DirectoryExists(_rootDirectory))
					Directory.CreateDirectory(_rootDirectory);

				DiskLogLayout.RequireAccessibleDirectory(
					_rootDirectory,
					"The disk log provider root is unavailable."
				);

				string logsRoot = DiskLogLayout.GetLogsRoot(_rootDirectory);
				if(!DiskLogLayout.DirectoryExists(logsRoot))
					Directory.CreateDirectory(logsRoot);

				DiskLogLayout.RequireAccessibleDirectory(
					logsRoot,
					"The disk log provider logs directory is unavailable."
				);
			}
			catch(LogException)
			{
				throw;
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log provider root is unavailable.",
					exception
				);
			}
		}

		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(DiskLogProvider));
		}

		private void RegisterRoot()
		{
			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
				{
					entry = new RootRegistryEntry();
					Registry[_rootDirectory] = entry;
				}

				entry.RefCount++;
			}
		}

		private void UnregisterRoot()
		{
			List<DiskLogStore>? toClose = null;
			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
					return;

				entry.RefCount--;
				if(entry.RefCount > 0)
					return;

				toClose = new List<DiskLogStore>(entry.Stores.Values);
				Registry.Remove(_rootDirectory);
			}

			if(toClose == null)
				return;

			for(int i = 0; i < toClose.Count; ++i)
				toClose[i].Close();
		}

		private void RememberStore(
			Guid logId,
			DiskLogStore store
		)
		{
			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
					return;

				entry.Stores[logId] = store;
			}
		}

		private void ForgetStore(
			Guid logId,
			DiskLogStore store
		)
		{
			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
					return;

				DiskLogStore? current;
				if(entry.Stores.TryGetValue(logId, out current) && object.ReferenceEquals(current, store))
					entry.Stores.Remove(logId);
			}
		}

		private DiskLogStore? FindSharedStore(Guid logId)
		{
			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
					return null;

				DiskLogStore? store;
				if(entry.Stores.TryGetValue(logId, out store))
					return store;

				return null;
			}
		}

		private static void DeleteLogDirectory(string logDirectory)
		{
			try
			{
				Directory.Delete(logDirectory, true);
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not replace a destroyed replica directory.",
					exception
				);
			}
		}
		#endregion

		#region nested types
		private sealed class RootRegistryEntry
		{
			#region constructors
			public RootRegistryEntry()
			{
				Stores = new Dictionary<Guid, DiskLogStore>();
				RefCount = 0;
			}
			#endregion

			#region fields
			public readonly Dictionary<Guid, DiskLogStore> Stores;
			public int RefCount;
			#endregion
		}
		#endregion
	}
}
