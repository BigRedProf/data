using BigRedProf.Data.Core;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Vault
{
	/// <summary>
	/// Durable disk Vault provider. A Code is either absent or present in full.
	/// Staging files are private. Publication is an atomic directory rename after
	/// data and bit-length metadata have been flushed to disk.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	/// <remarks>
	/// Failure model: this provider survives process crash and reopen of the same
	/// directory. A deposit that has not been published is invisible. A deposit
	/// whose committed directory rename completed is recovered in full, even if
	/// the caller never received the reply. Interrupted destruction is recorded
	/// in pending-removal/ and completed on retry or reopen. The provider keeps
	/// a single primary copy; it does not maintain a mirror root.
	///
	/// Scope: one process should own a given root. In-process callers may deposit,
	/// retrieve, destroy, and enumerate concurrently. Per-multihash locks serialize
	/// publication, membership, and removal of the same identity. Unrelated
	/// identities proceed independently. Multi-process sharing of one root is
	/// unsupported.
	///
	/// Durability depends on the filesystem honoring <c>FileStream.Flush(true)</c>
	/// and same-volume directory rename. Directory fsync is not portable on
	/// netstandard2.1 and is not attempted.
	/// </remarks>
	[Experimental("BRPSTORAGE001")]
	public sealed class DiskVaultProvider : IVaultProvider
	{
		#region fields
		private readonly string _rootDirectory;
		private readonly IVaultFaultHook? _faultHook;
		private readonly ConcurrentDictionary<string, object> _identityLocks;
		private readonly HashSet<string> _activeStagingNames;
		private readonly object _stagingSync;
		private readonly object _unavailableSync;
		private long _nextStagingId;
		private bool _unavailable;
		#endregion

		#region constructors
		public DiskVaultProvider(string rootDirectory)
			: this(rootDirectory, null)
		{
		}

		internal DiskVaultProvider(string rootDirectory, IVaultFaultHook? faultHook)
		{
			if (rootDirectory == null)
				throw new ArgumentNullException(nameof(rootDirectory));
			if (string.IsNullOrWhiteSpace(rootDirectory))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(rootDirectory));

			_rootDirectory = Path.GetFullPath(rootDirectory);
			_faultHook = faultHook;
			_identityLocks = new ConcurrentDictionary<string, object>(StringComparer.Ordinal);
			_activeStagingNames = new HashSet<string>(StringComparer.Ordinal);
			_stagingSync = new object();
			_unavailableSync = new object();
			_nextStagingId = 0;
			_unavailable = false;

			EnsureLayout();
			CompletePendingRemovals();
			CleanupAbandonedStaging();
		}
		#endregion

		#region properties
		/// <summary>
		/// Absolute root directory of this Vault.
		/// </summary>
		public string RootDirectory
		{
			get
			{
				return _rootDirectory;
			}
		}
		#endregion

		#region IVaultProvider methods
		public Multihash Deposit(BitStream source, long bitLength, Multihash? expected)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));
			ThrowIfUnavailable();
			EnsureStorageAccessible();

			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			if (expected != null)
				VaultVerifier.EnsureSupportedIdentity(expected);

			string stagingName = AllocateStagingName();
			string stagingDirectory = DiskVaultLayout.GetStagingDirectory(_rootDirectory, stagingName);

			try
			{
				CreateDirectory(stagingDirectory);
				string stagingDataPath = DiskVaultLayout.GetDataPath(stagingDirectory);
				string stagingLengthPath = DiskVaultLayout.GetLengthPath(stagingDirectory);

				Multihash identity;
				using (VaultVerifier.VaultIdentityHasher hasher = new VaultVerifier.VaultIdentityHasher(VaultVerifier.DefaultAlgorithm))
				{
					using (FileStream dataStream = new FileStream(stagingDataPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
					{
						VaultBitTransfer.CopySourceToPackedStream(
							source,
							bitLength,
							dataStream,
							delegate(byte[] buffer, int offset, int count)
							{
								hasher.AppendPackedBytes(buffer, offset, count);
							}
						);
						dataStream.Flush(true);
					}

					Hit(VaultFaultPoint.DepositAfterTransfer, expected);

					byte[] digest = hasher.FinalizeDigest(bitLength);
					identity = VaultVerifier.MultihashFromDigest(digest, VaultVerifier.DefaultAlgorithm);
				}

				if (expected != null && expected != identity)
				{
					throw new VaultIntegrityException(
						"The computed multihash does not match the expected identity."
					);
				}

				DiskVaultLayout.WriteBitLength(stagingLengthPath, bitLength);
				Hit(VaultFaultPoint.DepositAfterValidation, identity);
				Hit(VaultFaultPoint.DepositBeforePublication, identity);

				string digestHex = DiskVaultLayout.ToDigestHex(identity);
				object identityLock = GetIdentityLock(digestHex);
				lock (identityLock)
				{
					ThrowIfUnavailable();
					CompletePendingRemovalUnlocked(digestHex);

					string committedDirectory = DiskVaultLayout.GetCommittedDirectory(_rootDirectory, digestHex);
					if (DiskVaultLayout.DirectoryExists(committedDirectory))
					{
						RequireIntactCommittedEntry(identity, committedDirectory, bitLength);
					}
					else
					{
						try
						{
							Directory.Move(stagingDirectory, committedDirectory);
						}
						catch (IOException)
						{
							if (!DiskVaultLayout.DirectoryExists(committedDirectory))
							{
								throw new VaultUnavailableException(
									"The Vault could not publish the deposited Code."
								);
							}

							RequireIntactCommittedEntry(identity, committedDirectory, bitLength);
						}
					}
				}

				Hit(VaultFaultPoint.DepositAfterPublication, identity);
				return identity;
			}
			catch (VaultException)
			{
				throw;
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not complete the deposit.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not complete the deposit.",
					exception
				);
			}
			finally
			{
				ReleaseStagingName(stagingName);
				TryDeleteDirectory(stagingDirectory);
			}
		}

		public void Retrieve(Multihash id, BitStream destination)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			if (destination == null)
				throw new ArgumentNullException(nameof(destination));
			ThrowIfUnavailable();
			EnsureStorageAccessible();

			string digestHex = DiskVaultLayout.ToDigestHex(id);
			string committedDirectory;
			long bitLength;
			object identityLock = GetIdentityLock(digestHex);
			lock (identityLock)
			{
				ThrowIfUnavailable();
				CompletePendingRemovalUnlocked(digestHex);

				committedDirectory = DiskVaultLayout.GetCommittedDirectory(_rootDirectory, digestHex);
				if (!DiskVaultLayout.DirectoryExists(committedDirectory) || PendingRemovalExists(digestHex))
				{
					throw new VaultNotFoundException(
						"The requested Code is not present in this Vault."
					);
				}

				try
				{
					bitLength = DiskVaultLayout.ReadBitLength(DiskVaultLayout.GetLengthPath(committedDirectory));
				}
				catch (VaultException)
				{
					throw;
				}
				catch (FileNotFoundException exception)
				{
					throw new VaultIntegrityException(
						"The committed Code is missing bit-length metadata.",
						exception
					);
				}
				catch (DirectoryNotFoundException exception)
				{
					throw new VaultNotFoundException(
						"The requested Code is not present in this Vault.",
						exception
					);
				}
				catch (IOException exception)
				{
					throw new VaultUnavailableException(
						"The Vault could not read the committed Code.",
						exception
					);
				}
				catch (UnauthorizedAccessException exception)
				{
					throw new VaultUnavailableException(
						"The Vault could not read the committed Code.",
						exception
					);
				}

				RequireIntactCommittedEntry(id, committedDirectory, bitLength);
			}

			Hit(VaultFaultPoint.RetrieveAfterAdmission, id);

			string dataPath = DiskVaultLayout.GetDataPath(committedDirectory);
			try
			{
				using (FileStream dataStream = new FileStream(dataPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
				{
					VaultBitTransfer.CopyPackedStreamToDestination(
						dataStream,
						bitLength,
						destination,
						delegate()
						{
							Hit(VaultFaultPoint.RetrieveDuringTransfer, id);
						}
					);
				}
			}
			catch (VaultException)
			{
				throw;
			}
			catch (FileNotFoundException exception)
			{
				throw new VaultTransferException(
					"The committed Code disappeared during retrieval.",
					exception
				);
			}
			catch (DirectoryNotFoundException exception)
			{
				throw new VaultTransferException(
					"The committed Code disappeared during retrieval.",
					exception
				);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read the committed Code.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read the committed Code.",
					exception
				);
			}
		}

		public bool Exists(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			ThrowIfUnavailable();
			EnsureStorageAccessible();
			Hit(VaultFaultPoint.Exists, id);

			string digestHex = DiskVaultLayout.ToDigestHex(id);
			object identityLock = GetIdentityLock(digestHex);
			lock (identityLock)
			{
				ThrowIfUnavailable();
				CompletePendingRemovalUnlocked(digestHex);
				return IsCommittedPresentUnlocked(digestHex);
			}
		}

		public bool Destroy(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			ThrowIfUnavailable();
			EnsureStorageAccessible();
			Hit(VaultFaultPoint.RemoveBefore, id);

			string digestHex = DiskVaultLayout.ToDigestHex(id);
			object identityLock = GetIdentityLock(digestHex);
			bool removed;
			lock (identityLock)
			{
				ThrowIfUnavailable();

				bool pending = PendingRemovalExists(digestHex);
				bool committed = DiskVaultLayout.DirectoryExists(
					DiskVaultLayout.GetCommittedDirectory(_rootDirectory, digestHex)
				);
				if (!pending && !committed)
				{
					removed = false;
				}
				else
				{
					if (!pending)
						WritePendingRemoval(digestHex);

					Hit(VaultFaultPoint.RemoveAfterMark, id);
					CompletePendingRemovalUnlocked(digestHex);
					removed = committed;
				}
			}

			Hit(VaultFaultPoint.RemoveAfter, id);
			return removed;
		}

		public IEnumerable<Multihash> Enumerate()
		{
			ThrowIfUnavailable();
			EnsureStorageAccessible();
			Hit(VaultFaultPoint.Enumerate, null);

			string committedRoot = DiskVaultLayout.GetCommittedRoot(_rootDirectory);
			IEnumerable<string> directories;
			try
			{
				directories = Directory.EnumerateDirectories(committedRoot);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not enumerate committed Codes.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not enumerate committed Codes.",
					exception
				);
			}

			IEnumerator<string> enumerator;
			try
			{
				enumerator = directories.GetEnumerator();
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not enumerate committed Codes.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not enumerate committed Codes.",
					exception
				);
			}

			try
			{
				while (true)
				{
					ThrowIfUnavailable();

					bool moved;
					try
					{
						moved = enumerator.MoveNext();
					}
					catch (IOException exception)
					{
						throw new VaultUnavailableException(
							"The Vault could not enumerate committed Codes.",
							exception
						);
					}
					catch (UnauthorizedAccessException exception)
					{
						throw new VaultUnavailableException(
							"The Vault could not enumerate committed Codes.",
							exception
						);
					}

					if (!moved)
						yield break;

					string directory = enumerator.Current;
					string name = Path.GetFileName(directory);
					byte[] digest;
					if (!DiskVaultLayout.TryParseDigestHex(name, out digest))
						continue;

					if (PendingRemovalExists(name))
						continue;

					yield return VaultVerifier.MultihashFromDigest(digest, VaultVerifier.DefaultAlgorithm);
				}
			}
			finally
			{
				enumerator.Dispose();
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Mark the provider unavailable so tests can distinguish outage from emptiness.
		/// </summary>
		/// <param name="unavailable">True to fault every subsequent operation.</param>
		internal void SetUnavailable(bool unavailable)
		{
			lock (_unavailableSync)
			{
				_unavailable = unavailable;
			}
		}

		/// <summary>
		/// Replace stored bytes while keeping the directory entry, for integrity tests.
		/// </summary>
		/// <param name="id">The existing identity.</param>
		/// <param name="packedBytes">Replacement packed bytes.</param>
		/// <param name="bitLength">Replacement bit length.</param>
		internal void ReplaceStoredContent(Multihash id, byte[] packedBytes, long bitLength)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			if (packedBytes == null)
				throw new ArgumentNullException(nameof(packedBytes));
			if (bitLength < 0)
				throw new ArgumentOutOfRangeException(nameof(bitLength), "Bit length cannot be negative.");

			string digestHex = DiskVaultLayout.ToDigestHex(id);
			object identityLock = GetIdentityLock(digestHex);
			lock (identityLock)
			{
				string committedDirectory = DiskVaultLayout.GetCommittedDirectory(_rootDirectory, digestHex);
				if (!DiskVaultLayout.DirectoryExists(committedDirectory) || PendingRemovalExists(digestHex))
				{
					throw new VaultNotFoundException(
						"The requested Code is not present in this Vault."
					);
				}

				string dataPath = DiskVaultLayout.GetDataPath(committedDirectory);
				using (FileStream stream = new FileStream(dataPath, FileMode.Create, FileAccess.Write, FileShare.None))
				{
					stream.Write(packedBytes, 0, packedBytes.Length);
					stream.Flush(true);
				}

				DiskVaultLayout.WriteBitLength(DiskVaultLayout.GetLengthPath(committedDirectory), bitLength);
			}
		}

		/// <summary>
		/// Reclaim abandoned staging directories and finish pending removals.
		/// Active deposits keep their staging names and are left untouched.
		/// </summary>
		internal void CleanupAbandoned()
		{
			ThrowIfUnavailable();
			EnsureStorageAccessible();
			CompletePendingRemovals();
			CleanupAbandonedStaging();
		}

		/// <summary>
		/// True when a pending-removal journal exists for <paramref name="id"/>.
		/// </summary>
		/// <param name="id">The identity.</param>
		/// <returns>True when removal is pending.</returns>
		internal bool HasPendingRemoval(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			return PendingRemovalExists(DiskVaultLayout.ToDigestHex(id));
		}

		/// <summary>
		/// True when a committed directory still exists, ignoring pending-removal.
		/// </summary>
		/// <param name="id">The identity.</param>
		/// <returns>True when committed files remain on disk.</returns>
		internal bool HasCommittedDirectory(Multihash id)
		{
			VaultVerifier.EnsureSupportedIdentity(id);
			return DiskVaultLayout.DirectoryExists(
				DiskVaultLayout.GetCommittedDirectory(_rootDirectory, DiskVaultLayout.ToDigestHex(id))
			);
		}
		#endregion

		#region private methods
		private void Hit(VaultFaultPoint point, Multihash? id)
		{
			if (_faultHook != null)
				_faultHook.OnPoint(point, id);
		}

		private void ThrowIfUnavailable()
		{
			lock (_unavailableSync)
			{
				if (_unavailable)
				{
					throw new VaultUnavailableException(
						"The Vault is unavailable."
					);
				}
			}
		}

		private void EnsureStorageAccessible()
		{
			DiskVaultLayout.RequireAccessibleDirectory(
				_rootDirectory,
				"The Vault storage root is unavailable."
			);
			DiskVaultLayout.RequireAccessibleDirectory(
				DiskVaultLayout.GetCommittedRoot(_rootDirectory),
				"The Vault committed directory is unavailable."
			);
			DiskVaultLayout.RequireAccessibleDirectory(
				DiskVaultLayout.GetPendingRemovalRoot(_rootDirectory),
				"The Vault pending-removal directory is unavailable."
			);
			DiskVaultLayout.RequireAccessibleDirectory(
				DiskVaultLayout.GetStagingRoot(_rootDirectory),
				"The Vault staging directory is unavailable."
			);
		}

		private void EnsureLayout()
		{
			try
			{
				CreateDirectory(_rootDirectory);
				CreateDirectory(DiskVaultLayout.GetCommittedRoot(_rootDirectory));
				CreateDirectory(DiskVaultLayout.GetStagingRoot(_rootDirectory));
				CreateDirectory(DiskVaultLayout.GetPendingRemovalRoot(_rootDirectory));
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not open its storage directory.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not open its storage directory.",
					exception
				);
			}
		}

		private void CompletePendingRemovals()
		{
			string pendingRoot = DiskVaultLayout.GetPendingRemovalRoot(_rootDirectory);
			string[] pendingFiles;
			try
			{
				pendingFiles = Directory.GetFiles(pendingRoot);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read pending-removal records.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read pending-removal records.",
					exception
				);
			}

			for (int i = 0; i < pendingFiles.Length; ++i)
			{
				string name = Path.GetFileName(pendingFiles[i]);
				byte[] digest;
				if (!DiskVaultLayout.TryParseDigestHex(name, out digest))
					continue;

				object identityLock = GetIdentityLock(name);
				lock (identityLock)
				{
					CompletePendingRemovalUnlocked(name);
				}
			}
		}

		private void CleanupAbandonedStaging()
		{
			string stagingRoot = DiskVaultLayout.GetStagingRoot(_rootDirectory);
			string[] stagingDirectories;
			try
			{
				stagingDirectories = Directory.GetDirectories(stagingRoot);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read staging directories.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read staging directories.",
					exception
				);
			}

			for (int i = 0; i < stagingDirectories.Length; ++i)
			{
				string name = Path.GetFileName(stagingDirectories[i]);
				bool active;
				lock (_stagingSync)
				{
					active = _activeStagingNames.Contains(name);
				}

				if (!active)
					DeleteDirectory(stagingDirectories[i]);
			}
		}

		private string AllocateStagingName()
		{
			long id = System.Threading.Interlocked.Increment(ref _nextStagingId);
			string name = "s" + id.ToString("D16");
			lock (_stagingSync)
			{
				_activeStagingNames.Add(name);
			}

			return name;
		}

		private void ReleaseStagingName(string stagingName)
		{
			lock (_stagingSync)
			{
				_activeStagingNames.Remove(stagingName);
			}
		}

		private object GetIdentityLock(string digestHex)
		{
			return _identityLocks.GetOrAdd(digestHex, delegate(string unused)
			{
				return new object();
			});
		}

		private bool IsCommittedPresentUnlocked(string digestHex)
		{
			if (PendingRemovalExists(digestHex))
				return false;

			return DiskVaultLayout.DirectoryExists(
				DiskVaultLayout.GetCommittedDirectory(_rootDirectory, digestHex)
			);
		}

		private bool PendingRemovalExists(string digestHex)
		{
			return DiskVaultLayout.FileExists(
				DiskVaultLayout.GetPendingRemovalPath(_rootDirectory, digestHex)
			);
		}

		private void WritePendingRemoval(string digestHex)
		{
			string path = DiskVaultLayout.GetPendingRemovalPath(_rootDirectory, digestHex);
			try
			{
				using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
				{
					stream.Flush(true);
				}
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not record pending removal.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not record pending removal.",
					exception
				);
			}
		}

		private void CompletePendingRemovalUnlocked(string digestHex)
		{
			if (!PendingRemovalExists(digestHex))
				return;

			string committedDirectory = DiskVaultLayout.GetCommittedDirectory(_rootDirectory, digestHex);
			DeleteDirectory(committedDirectory);

			string pendingPath = DiskVaultLayout.GetPendingRemovalPath(_rootDirectory, digestHex);
			try
			{
				if (DiskVaultLayout.FileExists(pendingPath))
					File.Delete(pendingPath);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not finish pending removal.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not finish pending removal.",
					exception
				);
			}

			if (DiskVaultLayout.DirectoryExists(committedDirectory) || DiskVaultLayout.FileExists(pendingPath))
			{
				throw new VaultUnavailableException(
					"The Vault could not finish pending removal."
				);
			}
		}

		private void RequireIntactCommittedEntry(Multihash identity, string committedDirectory, long depositedBitLength)
		{
			long storedBitLength;
			try
			{
				storedBitLength = DiskVaultLayout.ReadBitLength(DiskVaultLayout.GetLengthPath(committedDirectory));
			}
			catch (VaultIntegrityException)
			{
				throw;
			}
			catch (FileNotFoundException exception)
			{
				throw new VaultIntegrityException(
					"The existing Code is missing bit-length metadata.",
					exception
				);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read the existing Code.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read the existing Code.",
					exception
				);
			}

			if (storedBitLength != depositedBitLength)
			{
				throw new VaultIntegrityException(
					"The existing Code and the new deposit have different bit lengths."
				);
			}

			string dataPath = DiskVaultLayout.GetDataPath(committedDirectory);
			try
			{
				using (FileStream dataStream = new FileStream(dataPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
				{
					using (VaultVerifier.VaultIdentityHasher hasher = new VaultVerifier.VaultIdentityHasher(identity.Algorithm))
					{
						byte[] buffer = new byte[VaultBitTransfer.ChunkBitCount / 8];
						long remainingBytes = VaultBitTransfer.GetPackedByteCount64(storedBitLength);
						while (remainingBytes > 0)
						{
							int chunk = remainingBytes > buffer.Length ? buffer.Length : (int)remainingBytes;
							int read = dataStream.Read(buffer, 0, chunk);
							if (read == 0)
							{
								throw new VaultIntegrityException(
									"The existing Code is truncated."
								);
							}

							hasher.AppendPackedBytes(buffer, 0, read);
							remainingBytes -= read;
						}

						if (dataStream.ReadByte() != -1)
						{
							throw new VaultIntegrityException(
								"The existing Code has unexpected trailing bytes."
							);
						}

						byte[] digest = hasher.FinalizeDigest(storedBitLength);
						if (!VaultVerifier.DigestsEqual(identity.Digest, digest))
						{
							throw new VaultIntegrityException(
								"The bits and bit length do not match the claimed multihash."
							);
						}
					}
				}
			}
			catch (VaultException)
			{
				throw;
			}
			catch (FileNotFoundException exception)
			{
				throw new VaultIntegrityException(
					"The existing Code is missing packed data.",
					exception
				);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read the existing Code.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not read the existing Code.",
					exception
				);
			}
		}

		private static void CreateDirectory(string path)
		{
			Directory.CreateDirectory(path);
		}

		private static void DeleteDirectory(string path)
		{
			try
			{
				if (DiskVaultLayout.DirectoryExists(path))
					Directory.Delete(path, true);
			}
			catch (IOException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not delete a storage directory.",
					exception
				);
			}
			catch (UnauthorizedAccessException exception)
			{
				throw new VaultUnavailableException(
					"The Vault could not delete a storage directory.",
					exception
				);
			}
		}

		private static void TryDeleteDirectory(string path)
		{
			try
			{
				if (DiskVaultLayout.DirectoryExists(path))
					Directory.Delete(path, true);
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
			catch (VaultUnavailableException)
			{
			}
		}
		#endregion
	}
}
