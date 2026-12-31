using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A durable disk log provider. One process should own a given root.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	/// <remarks>
	/// Failure model: this provider survives process crash and reopen of the same
	/// directory. An append is published only after segment files and the length
	/// fence have been flushed and the manifest has been renamed into place.
	/// Recovery ignores staging files and any packed bytes past the committed
	/// length. It never invents zeros for missing committed bits.
	///
	/// Scope: one process should own a given root. In-process callers share
	/// replica stores through a process-wide registry keyed by the canonical
	/// root path. Default Windows volumes fold those keys with
	/// <see cref="StringComparer.OrdinalIgnoreCase"/>; other platforms keep
	/// ordinal case. The first provider for a root holds
	/// <c>.brp-disk-log.lock</c> with <see cref="FileShare.None"/> so
	/// uncoordinated path aliases such as symbolic links, bind mounts,
	/// junctions, and un-folded case aliases are rejected. The lock file may
	/// remain on disk after dispose. Multi-process sharing of one root is
	/// still unsupported. Registry, root, and store locks are acquired only
	/// in that order. Retired stores are fenced closed before the root
	/// registry entry is removed, so a concurrent reopen cannot recover an
	/// independent store while retained writers remain live.
	///
	/// Durability depends on the filesystem honoring
	/// <c>FileStream.Flush(true)</c> and same-volume rename. Directory fsync is
	/// not portable on netstandard2.1 and is not attempted.
	/// </remarks>
	[Experimental("BRPSTORAGE001")]
	public sealed class DiskLogProvider : IDisposable
	{
		#region static fields
		private static readonly object RegistryGate = new object();
		private static readonly Dictionary<string, RootRegistryEntry> Registry =
			new Dictionary<string, RootRegistryEntry>(GetRootPathComparer());

		/// <summary>
		/// Test seam invoked immediately before a provider waits for the registry lock.
		/// </summary>
		internal static Action? TestBeforeRegisterRoot;
		#endregion

		#region fields
		private readonly string _rootDirectory;
		private readonly ILogFaultHook _faultHook;
		private bool _disposed;

		/// <summary>
		/// Test seam invoked while the registry lock is held and before retired
		/// stores are fenced closed.
		/// </summary>
		internal Action? BeforeFenceRetiredStores;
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
		internal DiskLogProvider(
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

			_rootDirectory = CanonicalizeRootDirectory(rootDirectory);
			_faultHook = faultHook;
			_disposed = false;

			EnsureRoot();
			RegisterRoot();
		}
		#endregion

		#region properties
		/// <summary>
		/// Absolute canonical root directory of this provider.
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
		/// <summary>
		/// Creates a new replica. Fails if the log identifier already exists at this location.
		/// </summary>
		/// <param name="definition">The immutable definition. Must not be null.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity for this Log, fixed
		/// now and persisted immutably in the disk manifest. Disk-provider configuration, not
		/// part of <paramref name="definition"/>.</param>
		/// <param name="initialToken">The initial writer token. Must not be null. Empty tokens are allowed.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A handle to the new replica.</returns>
		internal ValueTask<ILogReplica> CreateAsync(
			LogDefinition definition,
			long segmentCapacityBits,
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

			RootRegistryEntry entry = GetRegisteredRoot();
			lock(entry.Gate)
			{
				ThrowIfDisposed();

				DiskLogStore? existing;
				if(entry.Stores.TryGetValue(definition.LogId, out existing) && existing != null)
				{
					throw new ArgumentException(
						"A replica with this log ID already exists at this location.",
						nameof(definition)
					);
				}

				string logDirectory = DiskLogLayout.GetLogDirectory(_rootDirectory, definition.LogId);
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
					segmentCapacityBits,
					initialToken,
					_faultHook
				);
				entry.Stores[definition.LogId] = store;
				ILogReplica replica = new DiskLogReplica(store, this);
				return new ValueTask<ILogReplica>(replica);
			}
		}

		/// <summary>
		/// Opens an existing replica by log identifier.
		/// </summary>
		/// <param name="logId">The log identifier. Must not be empty.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A handle to the stored replica.</returns>
		internal ValueTask<ILogReplica> OpenAsync(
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
		/// <param name="segmentCapacityBits">The positive segment capacity for this Log, fixed
		/// now and persisted immutably in the disk manifest. Disk-provider configuration, not
		/// part of <paramref name="definition"/>.</param>
		/// <param name="initialToken">The initial writer token. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A consumer handle bound to the new replica.</returns>
		public async ValueTask<ILog> CreateLogAsync(
			LogDefinition definition,
			long segmentCapacityBits,
			Code initialToken,
			CancellationToken cancellationToken = default
		)
		{
			ILogReplica replica = await CreateAsync(
				definition,
				segmentCapacityBits,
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

			RootRegistryEntry? entry = TryGetRegisteredRoot();
			if(entry == null)
				return;

			lock(entry.Gate)
			{
				DiskLogStore? current;
				if(entry.Stores.TryGetValue(logId, out current) && object.ReferenceEquals(current, store))
					entry.Stores.Remove(logId);
			}
		}

		/// <summary>
		/// Returns the comparer used for process-wide root registry keys.
		/// Default Windows volumes are case-insensitive; other platforms keep
		/// ordinal case. This does not probe per-directory NTFS or APFS flags.
		/// </summary>
		/// <param name="isWindows">True to fold case as default Windows volumes do.</param>
		/// <returns>The root path comparer.</returns>
		internal static StringComparer GetRootPathComparer(bool isWindows)
		{
			if(isWindows)
				return StringComparer.OrdinalIgnoreCase;

			return StringComparer.Ordinal;
		}

		/// <summary>
		/// Returns the comparer for the current operating system.
		/// </summary>
		/// <returns>The root path comparer.</returns>
		internal static StringComparer GetRootPathComparer()
		{
			return GetRootPathComparer(
				RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
			);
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
			RootRegistryEntry entry = GetRegisteredRoot();
			lock(entry.Gate)
			{
				ThrowIfDisposed();

				DiskLogStore? existing;
				if(entry.Stores.TryGetValue(logId, out existing) && existing != null)
					return existing;

				string logDirectory = DiskLogLayout.GetLogDirectory(_rootDirectory, logId);
				if(!DiskLogLayout.DirectoryExists(logDirectory)
					|| DiskLogLayout.FileExists(DiskLogLayout.GetDestroyedPath(logDirectory)))
				{
					throw new LogInvalidRangeException(
						"No replica with this log ID exists at this location."
					);
				}

				DiskLogStore recovered = DiskLogStore.Recover(logDirectory, _faultHook);
				entry.Stores[logId] = recovered;
				return recovered;
			}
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
			Action? waiting = TestBeforeRegisterRoot;
			if(waiting != null)
				waiting();

			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(Registry.TryGetValue(_rootDirectory, out entry) && entry != null)
				{
					entry.RefCount++;
					return;
				}

				FileStream lockStream = AcquireRootLock(_rootDirectory);
				bool registered = false;
				try
				{
					entry = new RootRegistryEntry(lockStream);
					Registry[_rootDirectory] = entry;
					registered = true;
					entry.RefCount++;
				}
				catch
				{
					if(!registered)
						lockStream.Dispose();
					throw;
				}
			}
		}

		private static FileStream AcquireRootLock(string rootDirectory)
		{
			string lockPath = DiskLogLayout.GetRootLockPath(rootDirectory);
			try
			{
				return new FileStream(
					lockPath,
					FileMode.OpenOrCreate,
					FileAccess.ReadWrite,
					FileShare.None
				);
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log provider root is already open or unavailable.",
					exception
				);
			}
		}

		private void UnregisterRoot()
		{
			List<DiskLogStore>? toClose = null;
			List<List<DiskLogStore.Waiter>>? closedWaiters = null;
			try
			{
				lock(RegistryGate)
				{
					RootRegistryEntry? entry;
					if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
						return;

					entry.RefCount--;
					if(entry.RefCount > 0)
						return;

					Action? pause = BeforeFenceRetiredStores;
					if(pause != null)
						pause();

					lock(entry.Gate)
					{
						toClose = new List<DiskLogStore>(entry.Stores.Values);
						closedWaiters = new List<List<DiskLogStore.Waiter>>();
						for(int i = 0; i < toClose.Count; ++i)
							closedWaiters.Add(toClose[i].FenceClosed());

						entry.Stores.Clear();
					}

					Registry.Remove(_rootDirectory);
					entry.ReleaseRootLock();
				}
			}
			finally
			{
				if(closedWaiters != null)
				{
					for(int i = 0; i < closedWaiters.Count; ++i)
						DiskLogStore.WakeClosedWaiters(closedWaiters[i]);
				}
			}
		}

		private RootRegistryEntry GetRegisteredRoot()
		{
			RootRegistryEntry? entry = TryGetRegisteredRoot();
			if(entry == null)
			{
				throw new ObjectDisposedException(nameof(DiskLogProvider));
			}

			return entry;
		}

		private RootRegistryEntry? TryGetRegisteredRoot()
		{
			lock(RegistryGate)
			{
				RootRegistryEntry? entry;
				if(!Registry.TryGetValue(_rootDirectory, out entry) || entry == null)
					return null;

				return entry;
			}
		}

		private static string CanonicalizeRootDirectory(string rootDirectory)
		{
			string fullPath = Path.GetFullPath(rootDirectory);
			return TrimEndingDirectorySeparator(fullPath);
		}

		/// <summary>
		/// Trims trailing directory separators while preserving roots such as
		/// <c>/</c> and <c>C:\</c>. <c>Path.TrimEndingDirectorySeparator</c> is
		/// not available on netstandard2.1.
		/// </summary>
		private static string TrimEndingDirectorySeparator(string path)
		{
			if(string.IsNullOrEmpty(path))
				return path;

			string root = Path.GetPathRoot(path) ?? string.Empty;
			if(path.Length <= root.Length)
				return path;

			int end = path.Length;
			while(end > root.Length && IsDirectorySeparator(path[end - 1]))
				end--;

			if(end == path.Length)
				return path;

			return path.Substring(0, end);
		}

		private static bool IsDirectorySeparator(char value)
		{
			return value == Path.DirectorySeparatorChar
				|| value == Path.AltDirectorySeparatorChar;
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
			public RootRegistryEntry(FileStream lockStream)
			{
				if(lockStream == null)
					throw new ArgumentNullException(nameof(lockStream));

				Gate = new object();
				Stores = new Dictionary<Guid, DiskLogStore>();
				RefCount = 0;
				_lockStream = lockStream;
			}
			#endregion

			#region fields
			public readonly object Gate;
			public readonly Dictionary<Guid, DiskLogStore> Stores;
			public int RefCount;
			private FileStream? _lockStream;
			#endregion

			#region methods
			public void ReleaseRootLock()
			{
				FileStream? lockStream = _lockStream;
				_lockStream = null;
				if(lockStream != null)
					lockStream.Dispose();
			}
			#endregion
		}
		#endregion
	}
}
