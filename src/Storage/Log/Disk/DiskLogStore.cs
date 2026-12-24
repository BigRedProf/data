using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Shared disk replica state. Handles bind to one incarnation of this store.
	/// </summary>
	internal sealed class DiskLogStore
	{
		#region fields
		private readonly object _gate;
		private readonly string _logDirectory;
		private readonly LogDefinition _definition;
		private readonly Guid _incarnationId;
		private readonly ILogFaultHook _faultHook;
		private readonly List<Waiter> _waiters;
		private Code _writerToken;

		/// <summary>
		/// Test seam invoked after an exact read snapshots the committed length
		/// and before segment files are read.
		/// </summary>
		internal Action? AfterReadLengthSnapshot;
		private long _committedBitLength;
		private Guid _activeSessionId;
		private int _nextSessionNumber;
		private bool _destroyed;
		private bool _closed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a store bound to recovered replica state.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="definition">The immutable definition. Must not be null.</param>
		/// <param name="incarnationId">The replica incarnation.</param>
		/// <param name="writerToken">The recovered writer token. Must not be null.</param>
		/// <param name="committedBitLength">The recovered committed length.</param>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		public DiskLogStore(
			string logDirectory,
			LogDefinition definition,
			Guid incarnationId,
			Code writerToken,
			long committedBitLength,
			ILogFaultHook faultHook
		)
		{
			if(logDirectory == null)
				throw new ArgumentNullException(nameof(logDirectory));
			if(definition == null)
				throw new ArgumentNullException(nameof(definition));
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));
			_gate = new object();
			_logDirectory = logDirectory;
			_definition = definition;
			_incarnationId = incarnationId;
			_faultHook = faultHook;
			_waiters = new List<Waiter>();
			_writerToken = writerToken;
			_committedBitLength = committedBitLength;
			_activeSessionId = Guid.Empty;
			_nextSessionNumber = 1;
			_destroyed = DiskLogLayout.FileExists(DiskLogLayout.GetDestroyedPath(logDirectory));
			_closed = false;
		}
		#endregion

		#region properties
		/// <summary>
		/// The immutable definition.
		/// </summary>
		public LogDefinition Definition
		{
			get
			{
				return _definition;
			}
		}

		/// <summary>
		/// The replica incarnation.
		/// </summary>
		public Guid IncarnationId
		{
			get
			{
				return _incarnationId;
			}
		}

		/// <summary>
		/// The replica directory.
		/// </summary>
		public string LogDirectory
		{
			get
			{
				return _logDirectory;
			}
		}

		/// <summary>
		/// The fault hook used at append and read boundaries.
		/// </summary>
		public ILogFaultHook FaultHook
		{
			get
			{
				return _faultHook;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns the committed length.
		/// </summary>
		/// <returns>The committed length, in bits.</returns>
		public long GetCommittedBitLength()
		{
			lock(_gate)
			{
				ThrowIfUnavailable();
				return _committedBitLength;
			}
		}

		/// <summary>
		/// Reads an exact committed range.
		/// </summary>
		/// <param name="bitOffset">The starting offset.</param>
		/// <param name="bitCount">The exact bit count.</param>
		/// <returns>The requested bits.</returns>
		public Code ReadExactly(
			long bitOffset,
			int bitCount
		)
		{
			long committedBitLength;
			lock(_gate)
			{
				ThrowIfUnavailable();
				committedBitLength = _committedBitLength;
			}

			Action? pause = AfterReadLengthSnapshot;
			if(pause != null)
				pause();

			try
			{
				Code bits = DiskLogBitStorage.ReadExactly(
					_logDirectory,
					_definition.SegmentCapacityBits,
					committedBitLength,
					bitOffset,
					bitCount
				);
				ThrowIfUnavailableAfterUnlockedRead();
				return bits;
			}
			catch(Exception)
			{
				ThrowIfUnavailableAfterUnlockedRead();
				throw;
			}
		}

		/// <summary>
		/// Acquires the exclusive writer session.
		/// </summary>
		/// <param name="writerToken">The current writer token. Must not be null.</param>
		/// <returns>The new session identifier and starting offset.</returns>
		public WriterAcquisition AcquireWriter(Code writerToken)
		{
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			lock(_gate)
			{
				if(_closed)
					throw new LogStaleSessionException();

				ThrowIfUnavailable();

				if(_writerToken != writerToken)
					throw new LogTokenMismatchException();

				if(_activeSessionId != Guid.Empty)
					throw new LogWriterBusyException();

				_activeSessionId = CreateSessionId(_nextSessionNumber);
				_nextSessionNumber++;
				return new WriterAcquisition(_activeSessionId, _committedBitLength);
			}
		}

		/// <summary>
		/// Releases the writer session if it is still the active session.
		/// </summary>
		/// <param name="sessionId">The session to release.</param>
		public void ReleaseWriter(Guid sessionId)
		{
			lock(_gate)
			{
				if(_destroyed || _closed)
					return;

				if(_activeSessionId == sessionId)
					_activeSessionId = Guid.Empty;
			}
		}

		/// <summary>
		/// Appends content after checking session, token and exact start offset.
		/// Staging writes happen outside the store lock. Publication rechecks fencing.
		/// </summary>
		/// <param name="sessionId">The writer session.</param>
		/// <param name="expectedWriterToken">The token that must still be granted.</param>
		/// <param name="expectedBitOffset">The exact start offset.</param>
		/// <param name="content">The bits to append.</param>
		/// <returns>The exclusive end offset.</returns>
		public long Append(
			Guid sessionId,
			Code expectedWriterToken,
			long? expectedBitOffset,
			Code content
		)
		{
			if(expectedWriterToken == null)
				throw new ArgumentNullException(nameof(expectedWriterToken));
			if(content == null)
				throw new ArgumentNullException(nameof(content));
			if(content.Length == 0)
			{
				throw new ArgumentException(
					"Empty appends are rejected.",
					nameof(content)
				);
			}

			if(expectedBitOffset.HasValue && expectedBitOffset.Value < 0)
			{
				throw new LogInvalidRangeException(
					"Expected bit offset cannot be negative."
				);
			}

			long admittedOffset;
			long previousLength;
			lock(_gate)
			{
				ThrowIfSessionInvalid(sessionId);
				ThrowIfUnavailable();

				if(_writerToken != expectedWriterToken)
					throw new LogTokenMismatchException();

				admittedOffset = expectedBitOffset ?? _committedBitLength;
				if(admittedOffset != _committedBitLength)
				{
					throw new LogOffsetMismatchException(
						admittedOffset,
						_committedBitLength
					);
				}

				previousLength = _committedBitLength;
			}

			long endOffset = LogSegmentMath.AddBitCount(previousLength, content.Length);
			string stagingDirectory = DiskLogLayout.GetStagingDirectory(_logDirectory);
			string stagingToken = CreateStagingToken();
			List<StagedSegment> stagedSegments = new List<StagedSegment>();

			try
			{
				try
				{
					StageAppend(
						stagingDirectory,
						stagingToken,
						previousLength,
						endOffset,
						content,
						stagedSegments
					);
				}
				catch(Exception)
				{
					ThrowIfUnavailableAfterUnlockedRead();
					throw;
				}

				lock(_gate)
				{
					ThrowIfSessionInvalid(sessionId);
					ThrowIfUnavailable();

					if(_writerToken != expectedWriterToken)
						throw new LogTokenMismatchException();

					if(_committedBitLength != previousLength)
					{
						throw new LogOffsetMismatchException(
							admittedOffset,
							_committedBitLength
						);
					}

					PublishStagedSegments(stagedSegments);
					PublishManifest(endOffset, _writerToken);
					_committedBitLength = endOffset;
					WakeWaiters();
					return endOffset;
				}
			}
			finally
			{
				CleanupStaging(stagedSegments);
			}
		}

		/// <summary>
		/// Returns a consistent writer-state snapshot.
		/// </summary>
		/// <returns>The current token and committed length.</returns>
		public WriterState GetWriterState()
		{
			lock(_gate)
			{
				ThrowIfUnavailable();
				return new WriterState(_writerToken, _committedBitLength);
			}
		}

		/// <summary>
		/// Replaces the writer token when the expected token matches.
		/// </summary>
		/// <param name="expectedWriterToken">The token that must currently be granted.</param>
		/// <param name="newWriterToken">The replacement token.</param>
		public void ChangeWriter(
			Code expectedWriterToken,
			Code newWriterToken
		)
		{
			if(expectedWriterToken == null)
				throw new ArgumentNullException(nameof(expectedWriterToken));
			if(newWriterToken == null)
				throw new ArgumentNullException(nameof(newWriterToken));
			if(expectedWriterToken == newWriterToken)
			{
				throw new ArgumentException(
					"The replacement writer token must differ from the expected token.",
					nameof(newWriterToken)
				);
			}

			lock(_gate)
			{
				ThrowIfUnavailable();

				if(_writerToken != expectedWriterToken)
					throw new LogTokenMismatchException();

				PublishManifest(_committedBitLength, newWriterToken);
				_writerToken = newWriterToken;
				_activeSessionId = Guid.Empty;
			}
		}

		/// <summary>
		/// Finds stored digests for a segment.
		/// </summary>
		/// <param name="segmentNumber">The zero-based segment number.</param>
		/// <returns>The stored digests, or null when none are stored.</returns>
		public SegmentDigests? FindDigests(long segmentNumber)
		{
			if(segmentNumber < 0)
			{
				throw new LogInvalidRangeException(
					"Segment number cannot be negative."
				);
			}

			lock(_gate)
			{
				ThrowIfUnavailable();
				return ReadStoredDigests(segmentNumber);
			}
		}

		/// <summary>
		/// Stores digest evidence for a sealed segment.
		/// </summary>
		/// <param name="digests">The digests to store. Must not be null.</param>
		public void StoreDigests(SegmentDigests digests)
		{
			if(digests == null)
				throw new ArgumentNullException(nameof(digests));

			string stagingPath = Path.Combine(
				DiskLogLayout.GetStagingDirectory(_logDirectory),
				"digest-" + DiskLogLayout.FormatSegmentName(digests.SegmentNumber) + "-" + CreateStagingToken()
			);

			try
			{
				DiskLogLayout.WriteAllBytesFlushed(
					stagingPath,
					DiskLogCodec.EncodeDigests(digests)
				);

				lock(_gate)
				{
					ThrowIfUnavailable();

					if(!LogSegmentMath.IsSegmentSealed(
						digests.SegmentNumber,
						_committedBitLength,
						_definition.SegmentCapacityBits
					))
					{
						throw new LogInvalidRangeException(
							"Digest evidence can be stored only for a sealed segment."
						);
					}

					SegmentDigests? existing = ReadStoredDigests(digests.SegmentNumber);
					if(existing != null)
					{
						if(existing.Equals(digests))
							return;

						throw new LogReplicaDivergedException(
							"Stored segment digests conflict with the supplied evidence."
						);
					}

					string digestPath = DiskLogLayout.GetDigestPath(
						_logDirectory,
						digests.SegmentNumber
					);
					DiskLogLayout.PublishFile(stagingPath, digestPath);
				}
			}
			catch(LogException)
			{
				throw;
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not store segment digest evidence.",
					exception
				);
			}
			finally
			{
				TryDeleteFile(stagingPath);
			}
		}

		/// <summary>
		/// Destroys the replica and wakes waiters with a terminal error.
		/// </summary>
		public void Destroy()
		{
			List<Waiter> waiters;
			lock(_gate)
			{
				if(_closed)
					throw new ObjectDisposedException(nameof(DiskLogStore));

				if(_destroyed)
					return;

				string destroyedPath = DiskLogLayout.GetDestroyedPath(_logDirectory);
				string stagingPath = Path.Combine(
					DiskLogLayout.GetStagingDirectory(_logDirectory),
					"destroyed-" + CreateStagingToken()
				);
				DiskLogLayout.WriteAllBytesFlushed(
					stagingPath,
					_incarnationId.ToByteArray()
				);
				DiskLogLayout.PublishFile(stagingPath, destroyedPath);

				_destroyed = true;
				_activeSessionId = Guid.Empty;
				waiters = new List<Waiter>(_waiters);
				_waiters.Clear();
			}

			for(int i = 0; i < waiters.Count; ++i)
				waiters[i].Completion.TrySetException(new LogDestroyedException());
		}

		/// <summary>
		/// Waits until the committed length exceeds <paramref name="bitOffset"/>.
		/// </summary>
		/// <param name="bitOffset">The reader's current offset.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when more bits are committed.</returns>
		public async Task WaitForContentAsync(
			long bitOffset,
			CancellationToken cancellationToken
		)
		{
			Waiter waiter;
			lock(_gate)
			{
				ThrowIfUnavailable();

				if(bitOffset < 0)
				{
					throw new LogInvalidRangeException(
						"Bit offset cannot be negative."
					);
				}

				if(_committedBitLength > bitOffset)
					return;

				waiter = new Waiter(bitOffset);
				_waiters.Add(waiter);
				if(_committedBitLength > bitOffset)
				{
					_waiters.Remove(waiter);
					return;
				}
			}

			using(cancellationToken.Register(() => CancelWaiter(waiter, cancellationToken)))
			{
				await waiter.Completion.Task.ConfigureAwait(false);
			}
		}

		/// <summary>
		/// Throws if the replica has been destroyed.
		/// </summary>
		public void ThrowIfDestroyed()
		{
			if(_destroyed)
				throw new LogDestroyedException();
		}

		/// <summary>
		/// Throws if the store has been closed or the replica has been destroyed.
		/// </summary>
		public void ThrowIfClosedOrDestroyed()
		{
			lock(_gate)
			{
				ThrowIfUnavailable();
			}
		}

		/// <summary>
		/// Marks the store closed after the last provider handle for this root is released.
		/// </summary>
		public void Close()
		{
			List<Waiter> waiters = FenceClosed();
			WakeClosedWaiters(waiters);
		}

		/// <summary>
		/// Fences the store closed under <c>_gate</c> and returns waiters to wake later.
		/// </summary>
		/// <returns>The waiters that must be completed after the store is fenced.</returns>
		internal List<Waiter> FenceClosed()
		{
			lock(_gate)
			{
				if(_closed)
					return new List<Waiter>();

				_closed = true;
				_activeSessionId = Guid.Empty;
				List<Waiter> waiters = new List<Waiter>(_waiters);
				_waiters.Clear();
				return waiters;
			}
		}

		/// <summary>
		/// Completes waiters after the store has been fenced closed.
		/// </summary>
		/// <param name="waiters">The waiters to complete. Must not be null.</param>
		internal static void WakeClosedWaiters(List<Waiter> waiters)
		{
			if(waiters == null)
				throw new ArgumentNullException(nameof(waiters));

			for(int i = 0; i < waiters.Count; ++i)
				waiters[i].Completion.TrySetException(new ObjectDisposedException(nameof(DiskLogStore)));
		}

		/// <summary>
		/// Recovers a replica directory: ignore staging, fence reads at the manifest length.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		/// <returns>The recovered store.</returns>
		public static DiskLogStore Recover(
			string logDirectory,
			ILogFaultHook faultHook
		)
		{
			if(logDirectory == null)
				throw new ArgumentNullException(nameof(logDirectory));
			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));

			DiskLogLayout.RequireAccessibleDirectory(
				logDirectory,
				"The disk log replica directory is unavailable."
			);

			string definitionPath = DiskLogLayout.GetDefinitionPath(logDirectory);
			string manifestPath = DiskLogLayout.GetManifestPath(logDirectory);
			if(!DiskLogLayout.FileExists(definitionPath) || !DiskLogLayout.FileExists(manifestPath))
			{
				throw new LogCorruptStorageException(
					"The disk log replica is missing definition or manifest metadata."
				);
			}

			Guid definitionIncarnation;
			LogDefinition definition;
			try
			{
				definition = DiskLogCodec.DecodeDefinition(
					DiskLogLayout.ReadAllBytes(definitionPath),
					out definitionIncarnation
				);
			}
			catch(LogException)
			{
				throw;
			}
			catch(IOException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read the stored definition.",
					exception
				);
			}
			catch(UnauthorizedAccessException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read the stored definition.",
					exception
				);
			}
			catch(Exception exception)
			{
				throw new LogCorruptStorageException(
					"The stored log definition is damaged or unreadable.",
					exception
				);
			}

			Guid manifestIncarnation;
			long committedBitLength;
			Code writerToken;
			try
			{
				writerToken = DiskLogCodec.DecodeManifest(
					DiskLogLayout.ReadAllBytes(manifestPath),
					out manifestIncarnation,
					out committedBitLength
				);
			}
			catch(LogException)
			{
				throw;
			}
			catch(IOException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read the stored manifest.",
					exception
				);
			}
			catch(UnauthorizedAccessException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read the stored manifest.",
					exception
				);
			}
			catch(Exception exception)
			{
				throw new LogCorruptStorageException(
					"The stored log manifest is damaged or unreadable.",
					exception
				);
			}

			if(definitionIncarnation != manifestIncarnation)
			{
				throw new LogCorruptStorageException(
					"The stored definition and manifest name different incarnations."
				);
			}

			EnsureLayoutDirectories(logDirectory);
			CleanupStagingDirectory(logDirectory);
			DiskLogBitStorage.RequireCommittedCoverage(
				logDirectory,
				committedBitLength,
				definition.SegmentCapacityBits
			);

			return new DiskLogStore(
				logDirectory,
				definition,
				definitionIncarnation,
				writerToken,
				committedBitLength,
				faultHook
			);
		}

		/// <summary>
		/// Creates a new replica directory.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="definition">The immutable definition. Must not be null.</param>
		/// <param name="initialToken">The initial writer token. Must not be null.</param>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		/// <returns>The new store.</returns>
		public static DiskLogStore Create(
			string logDirectory,
			LogDefinition definition,
			Code initialToken,
			ILogFaultHook faultHook
		)
		{
			if(logDirectory == null)
				throw new ArgumentNullException(nameof(logDirectory));
			if(definition == null)
				throw new ArgumentNullException(nameof(definition));
			if(initialToken == null)
				throw new ArgumentNullException(nameof(initialToken));
			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));

			if(DiskLogLayout.DirectoryExists(logDirectory))
			{
				throw new ArgumentException(
					"A replica with this log ID already exists at this location.",
					nameof(definition)
				);
			}

			Guid incarnationId = CreateIncarnationId(definition.LogId);
			Directory.CreateDirectory(logDirectory);
			EnsureLayoutDirectories(logDirectory);

			DiskLogLayout.WriteAllBytesFlushed(
				DiskLogLayout.GetDefinitionPath(logDirectory),
				DiskLogCodec.EncodeDefinition(definition, incarnationId)
			);
			DiskLogLayout.WriteAllBytesFlushed(
				DiskLogLayout.GetManifestPath(logDirectory),
				DiskLogCodec.EncodeManifest(incarnationId, 0, initialToken)
			);

			return new DiskLogStore(
				logDirectory,
				definition,
				incarnationId,
				initialToken,
				0,
				faultHook
			);
		}
		#endregion

		#region private methods
		private SegmentDigests? ReadStoredDigests(long segmentNumber)
		{
			string path = DiskLogLayout.GetDigestPath(_logDirectory, segmentNumber);
			if(!DiskLogLayout.FileExists(path))
				return null;

			try
			{
				byte[] bytes = DiskLogLayout.ReadAllBytes(path);
				return DiskLogCodec.DecodeDigests(bytes, segmentNumber);
			}
			catch(LogCorruptStorageException)
			{
				throw;
			}
			catch(LogUnavailableException)
			{
				throw;
			}
			catch(IOException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read a segment digest record.",
					exception
				);
			}
			catch(UnauthorizedAccessException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read a segment digest record.",
					exception
				);
			}
			catch(Exception exception)
			{
				throw new LogCorruptStorageException(
					"The stored segment digest record is damaged or unreadable.",
					exception
				);
			}
		}

		private void ThrowIfUnavailableAfterUnlockedRead()
		{
			lock(_gate)
			{
				ThrowIfUnavailable();
			}
		}

		private void ThrowIfUnavailable()
		{
			if(_closed)
				throw new ObjectDisposedException(nameof(DiskLogStore));

			ThrowIfDestroyed();
		}

		private void ThrowIfSessionInvalid(Guid sessionId)
		{
			if(_closed || sessionId == Guid.Empty || _activeSessionId != sessionId)
				throw new LogStaleSessionException();
		}

		private void StageAppend(
			string stagingDirectory,
			string stagingToken,
			long previousLength,
			long endOffset,
			Code content,
			List<StagedSegment> stagedSegments
		)
		{
			long firstSegment = previousLength == 0
				? 0
				: LogSegmentMath.GetSegmentNumber(
					previousLength - 1,
					_definition.SegmentCapacityBits
				);
			if(previousLength > 0
				&& previousLength % _definition.SegmentCapacityBits == 0)
			{
				firstSegment = LogSegmentMath.GetSegmentNumber(
					previousLength,
					_definition.SegmentCapacityBits
				);
			}

			long lastSegment = LogSegmentMath.GetSegmentNumber(
				endOffset - 1,
				_definition.SegmentCapacityBits
			);

			for(long segmentNumber = firstSegment; segmentNumber <= lastSegment; ++segmentNumber)
			{
				string stagingPath = Path.Combine(
					stagingDirectory,
					"segment-" + DiskLogLayout.FormatSegmentName(segmentNumber) + "-" + stagingToken
				);
				DiskLogBitStorage.WriteStagingSegment(
					_logDirectory,
					stagingPath,
					segmentNumber,
					_definition.SegmentCapacityBits,
					previousLength,
					endOffset,
					previousLength,
					content
				);
				stagedSegments.Add(
					new StagedSegment(
						segmentNumber,
						stagingPath,
						DiskLogLayout.GetSegmentPath(_logDirectory, segmentNumber)
					)
				);
			}
		}

		private void PublishStagedSegments(List<StagedSegment> stagedSegments)
		{
			for(int i = 0; i < stagedSegments.Count; ++i)
			{
				StagedSegment staged = stagedSegments[i];
				DiskLogLayout.PublishFile(staged.StagingPath, staged.DestinationPath);
			}
		}

		private void PublishManifest(
			long committedBitLength,
			Code writerToken
		)
		{
			string stagingPath = Path.Combine(
				DiskLogLayout.GetStagingDirectory(_logDirectory),
				"manifest-" + CreateStagingToken()
			);
			try
			{
				DiskLogLayout.WriteAllBytesFlushed(
					stagingPath,
					DiskLogCodec.EncodeManifest(
						_incarnationId,
						committedBitLength,
						writerToken
					)
				);
				DiskLogLayout.PublishFile(
					stagingPath,
					DiskLogLayout.GetManifestPath(_logDirectory)
				);
			}
			finally
			{
				TryDeleteFile(stagingPath);
			}
		}

		private static void CleanupStaging(List<StagedSegment> stagedSegments)
		{
			for(int i = 0; i < stagedSegments.Count; ++i)
				TryDeleteFile(stagedSegments[i].StagingPath);
		}

		private static void CleanupStagingDirectory(string logDirectory)
		{
			string stagingDirectory = DiskLogLayout.GetStagingDirectory(logDirectory);
			if(!DiskLogLayout.DirectoryExists(stagingDirectory))
				return;

			string[] entries;
			try
			{
				entries = Directory.GetFileSystemEntries(stagingDirectory);
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not inspect staging files.",
					exception
				);
			}

			for(int i = 0; i < entries.Length; ++i)
				TryDeleteFile(entries[i]);
		}

		private static void EnsureLayoutDirectories(string logDirectory)
		{
			Directory.CreateDirectory(DiskLogLayout.GetSegmentsDirectory(logDirectory));
			Directory.CreateDirectory(DiskLogLayout.GetDigestsDirectory(logDirectory));
			Directory.CreateDirectory(DiskLogLayout.GetStagingDirectory(logDirectory));
		}

		private static void TryDeleteFile(string path)
		{
			try
			{
				if(DiskLogLayout.FileExists(path))
					File.Delete(path);
			}
			catch(LogUnavailableException)
			{
			}
			catch(IOException)
			{
			}
			catch(UnauthorizedAccessException)
			{
			}
		}

		private void WakeWaiters()
		{
			for(int i = _waiters.Count - 1; i >= 0; --i)
			{
				Waiter waiter = _waiters[i];
				if(_committedBitLength > waiter.BitOffset)
				{
					_waiters.RemoveAt(i);
					waiter.Completion.TrySetResult(true);
				}
			}
		}

		private void CancelWaiter(
			Waiter waiter,
			CancellationToken cancellationToken
		)
		{
			lock(_gate)
			{
				_waiters.Remove(waiter);
			}

			waiter.Completion.TrySetCanceled(cancellationToken);
		}

		private static Guid CreateSessionId(int sessionNumber)
		{
			byte[] bytes = new byte[16];
			bytes[0] = (byte)sessionNumber;
			bytes[1] = (byte)(sessionNumber >> 8);
			bytes[2] = (byte)(sessionNumber >> 16);
			bytes[3] = (byte)(sessionNumber >> 24);
			return new Guid(bytes);
		}

		private static Guid CreateIncarnationId(Guid logId)
		{
			byte[] bytes = logId.ToByteArray();
			bytes[15] = (byte)(bytes[15] ^ 0x5A);
			return new Guid(bytes);
		}

		private static string CreateStagingToken()
		{
			return Guid.NewGuid().ToString("N");
		}
		#endregion

		#region nested types
		/// <summary>
		/// The session identifier and starting offset returned by writer acquisition.
		/// </summary>
		internal readonly struct WriterAcquisition
		{
			#region constructors
			public WriterAcquisition(
				Guid sessionId,
				long initialBitOffset
			)
			{
				SessionId = sessionId;
				InitialBitOffset = initialBitOffset;
			}
			#endregion

			#region fields
			public readonly Guid SessionId;
			public readonly long InitialBitOffset;
			#endregion
		}

		private sealed class StagedSegment
		{
			#region constructors
			public StagedSegment(
				long segmentNumber,
				string stagingPath,
				string destinationPath
			)
			{
				SegmentNumber = segmentNumber;
				StagingPath = stagingPath;
				DestinationPath = destinationPath;
			}
			#endregion

			#region fields
			public readonly long SegmentNumber;
			public readonly string StagingPath;
			public readonly string DestinationPath;
			#endregion
		}

		internal sealed class Waiter
		{
			#region constructors
			public Waiter(long bitOffset)
			{
				BitOffset = bitOffset;
				Completion = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
			}
			#endregion

			#region fields
			public readonly long BitOffset;
			public readonly TaskCompletionSource<bool> Completion;
			#endregion
		}
		#endregion
	}
}
