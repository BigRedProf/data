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
		// Lifecycle invariants: a replica starts Open. Exactly one of Destroy() or
		// FenceClosed() may run a transition at a time, serialized by _lifecycleGate,
		// which is held for the whole transition so the other operation cannot
		// observe a half-finished one. A transition first moves the state to its
		// Closing* member under _gate (this already blocks new work the same way the
		// terminal state would), then drains _writeGate so no append admitted before
		// the transition can still be writing segment bytes, and only then performs
		// any durable side effect. Destroy() reaches the terminal Destroyed state only
		// after the destroyed marker is durably published; if publishing fails, the
		// state reverts to Open so the replica stays usable and the failure is not
		// hidden behind a silently stuck destroy. FenceClosed() has no durable side
		// effect, so it always reaches Closed once drained.
		private readonly object _gate;
		private readonly object _writeGate;
		private readonly object _lifecycleGate;
		private readonly object _verificationGate;
		private readonly string _logDirectory;
		private readonly LogDefinition _definition;
		private readonly Guid _incarnationId;
		private readonly ILogFaultHook _faultHook;
		private readonly List<Waiter> _waiters;

		/// <summary>
		/// Sealed segment numbers already re-verified against their stored checksum in
		/// this incarnation, so a later read of the same segment is not re-hashed. Only
		/// the most recently sealed segment at recovery is checked eagerly; every other
		/// sealed segment is verified lazily, once, the first time a read touches it.
		/// </summary>
		private readonly HashSet<long> _verifiedSealedSegments;
		private Code _writerToken;

		/// <summary>
		/// Test seam invoked after an exact read snapshots the committed length
		/// and before segment files are read.
		/// </summary>
		internal Action? AfterReadLengthSnapshot;

		/// <summary>
		/// Test seam invoked after an append passes its closed check and before it
		/// writes segment bytes.
		/// </summary>
		internal Action? AfterAppendAcceptedBeforeWrite;

		/// <summary>
		/// Test seam invoked after destroy marks the replica destroyed and before it
		/// drains in-flight segment writes.
		/// </summary>
		internal Action? AfterDestroyMarkedBeforeDrain;

		/// <summary>
		/// Test seam invoked after destroy drains in-flight segment writes and before it
		/// durably publishes the destroyed marker, while <see cref="_lifecycleGate"/> is
		/// still held.
		/// </summary>
		internal Action? BeforePublishDestroyedMarker;
		private long _committedBitLength;
		private Code _tail;
		private Multihash _openSegmentChecksum;
		private Multihash _lastSealedSegmentChecksum;
		private Guid _activeSessionId;
		private int _nextSessionNumber;
		private LifecycleState _state;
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
		/// <param name="tail">The recovered bits of the unfinished block. Must not be null.</param>
		/// <param name="openSegmentChecksum">The verified checksum of the committed bytes
		/// in the currently open segment. Must not be null.</param>
		/// <param name="lastSealedSegmentChecksum">The verified content checksum of the most
		/// recently sealed segment, or a baseline placeholder when none has sealed yet. Must
		/// not be null.</param>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		public DiskLogStore(
			string logDirectory,
			LogDefinition definition,
			Guid incarnationId,
			Code writerToken,
			long committedBitLength,
			Code tail,
			Multihash openSegmentChecksum,
			Multihash lastSealedSegmentChecksum,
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
			if(tail == null)
				throw new ArgumentNullException(nameof(tail));
			if(openSegmentChecksum == null)
				throw new ArgumentNullException(nameof(openSegmentChecksum));
			if(lastSealedSegmentChecksum == null)
				throw new ArgumentNullException(nameof(lastSealedSegmentChecksum));
			_gate = new object();
			_writeGate = new object();
			_lifecycleGate = new object();
			_verificationGate = new object();
			_logDirectory = logDirectory;
			_definition = definition;
			_incarnationId = incarnationId;
			_faultHook = faultHook;
			_waiters = new List<Waiter>();
			_verifiedSealedSegments = new HashSet<long>();
			_writerToken = writerToken;
			_committedBitLength = committedBitLength;
			_tail = tail;
			_openSegmentChecksum = openSegmentChecksum;
			_lastSealedSegmentChecksum = lastSealedSegmentChecksum;
			_activeSessionId = Guid.Empty;
			_nextSessionNumber = 1;
			_state = DiskLogLayout.FileExists(DiskLogLayout.GetDestroyedPath(logDirectory))
				? LifecycleState.Destroyed
				: LifecycleState.Open;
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
			Code tail;
			lock(_gate)
			{
				ThrowIfUnavailable();
				committedBitLength = _committedBitLength;
				tail = _tail;
			}

			Action? pause = AfterReadLengthSnapshot;
			if(pause != null)
				pause();

			try
			{
				VerifySealedSegmentsTouchedByRead(committedBitLength, tail, bitOffset, bitCount);
				Code bits = ReadCommitted(committedBitLength, tail, bitOffset, bitCount);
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
				if(IsClosed())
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
				if(IsDestroyed() || IsClosed())
					return;

				if(_activeSessionId == sessionId)
					_activeSessionId = Guid.Empty;
			}
		}

		/// <summary>
		/// Appends content after checking session, token and exact start offset.
		/// Finished blocks are written past the committed end, then the manifest commits them.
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

			// One append at a time. Blocks are written without the state gate, so only the small
			// manifest commit can hold up readers. A revoked writer keeps this gate until its last
			// write lands, which stops it from writing over its successor.
			lock(_writeGate)
			{
				long previousLength;
				Code previousTail;
				Multihash previousOpenSegmentChecksum;
				Multihash previousLastSealedSegmentChecksum;
				lock(_gate)
				{
					ThrowIfAppendRejected(sessionId, expectedWriterToken, expectedBitOffset);
					previousLength = _committedBitLength;
					previousTail = _tail;
					previousOpenSegmentChecksum = _openSegmentChecksum;
					previousLastSealedSegmentChecksum = _lastSealedSegmentChecksum;
				}

				Action? pause = AfterAppendAcceptedBeforeWrite;
				if(pause != null)
					pause();

				long endOffset = LogSegmentMath.AddBitCount(previousLength, content.Length);
				Code newTail;
				Multihash newOpenSegmentChecksum;
				Multihash newLastSealedSegmentChecksum;
				List<PendingSealedSegmentChecksum>? pendingSealedSegmentChecksums = null;
				try
				{
					// The bytes already committed to the open segment are not rewritten by this
					// append (it only writes past them), so a bit flipped there while the store
					// stayed open would otherwise go unnoticed: the recompute below just hashes
					// whatever is on disk now and happily publishes a new checksum over the
					// damaged prefix. Re-verify that prefix against the checksum already on
					// record before trusting it as part of the new one.
					long previousFinishedLength = GetFinishedLength(previousLength, _definition.SegmentCapacityBits);
					Multihash actualPreviousChecksum = ComputeOpenSegmentChecksum(previousFinishedLength);
					if(actualPreviousChecksum != previousOpenSegmentChecksum)
					{
						throw DescribeCorruptStorage(
							_logDirectory,
							DiskLogLayout.GetSegmentPath(
								_logDirectory,
								LogSegmentMath.GetSealedSegmentCount(previousFinishedLength, _definition.SegmentCapacityBits)
							),
							new LogCorruptStorageException(
								"The committed bytes in the open segment do not match the stored checksum."
							)
						);
					}

					newTail = WriteFinishedBlocks(previousLength, previousTail, endOffset, content);
					long finishedLength = GetFinishedLength(endOffset, _definition.SegmentCapacityBits);
					newOpenSegmentChecksum = ComputeOpenSegmentChecksum(finishedLength);

					// A segment seals the instant committed length reaches its end (see
					// GetFinishedLength), so the newly finished bytes just written above are
					// already the complete, durable content of every segment named from
					// previousSealedCount up to (but not including) newSealedCount - a single
					// append can span and seal more than one segment when its content is large
					// relative to segment capacity. Capture each one's checksum now, while it
					// is known-good: the last one keeps covering the existing eager reopen
					// check, and every one (including the last) is also recorded so a later
					// read of an older sealed segment can still catch a bit flip there even
					// after a newer segment has sealed (#168).
					long previousSealedCount = LogSegmentMath.GetSealedSegmentCount(
						previousLength,
						_definition.SegmentCapacityBits
					);
					long newSealedCount = LogSegmentMath.GetSealedSegmentCount(
						endOffset,
						_definition.SegmentCapacityBits
					);
					if(newSealedCount > previousSealedCount)
					{
						pendingSealedSegmentChecksums = new List<PendingSealedSegmentChecksum>();
						for(long segmentNumber = previousSealedCount; segmentNumber < newSealedCount; ++segmentNumber)
						{
							Multihash segmentChecksum = ComputeSealedSegmentContent(
								_logDirectory,
								_definition.SegmentCapacityBits,
								endOffset,
								segmentNumber
							);
							pendingSealedSegmentChecksums.Add(
								new PendingSealedSegmentChecksum(segmentNumber, segmentChecksum)
							);
						}

						newLastSealedSegmentChecksum =
							pendingSealedSegmentChecksums[pendingSealedSegmentChecksums.Count - 1].Checksum;
					}
					else
					{
						newLastSealedSegmentChecksum = previousLastSealedSegmentChecksum;
					}
				}
				catch(Exception exception)
				{
					ThrowIfUnavailableAfterUnlockedRead();
					if(exception is LogException)
						throw;

					throw DiskLogLayout.WrapStorageAccess(
						"The disk log could not write a finished block.",
						exception
					);
				}

				lock(_gate)
				{
					ThrowIfAppendRejected(sessionId, expectedWriterToken, previousLength);

					// Publish each newly sealed segment's checksum before the manifest commits
					// the length that names it sealed, so a failure here leaves nothing
					// committed yet and the append simply fails rather than advancing the
					// manifest ahead of evidence a later read would need.
					if(pendingSealedSegmentChecksums != null)
					{
						for(int i = 0; i < pendingSealedSegmentChecksums.Count; ++i)
						{
							PublishSealedSegmentChecksum(
								pendingSealedSegmentChecksums[i].SegmentNumber,
								pendingSealedSegmentChecksums[i].Checksum
							);
						}
					}

					PublishManifest(endOffset, _writerToken, newTail, newOpenSegmentChecksum, newLastSealedSegmentChecksum);
					_committedBitLength = endOffset;
					_tail = newTail;
					_openSegmentChecksum = newOpenSegmentChecksum;
					_lastSealedSegmentChecksum = newLastSealedSegmentChecksum;

					if(pendingSealedSegmentChecksums != null)
					{
						for(int i = 0; i < pendingSealedSegmentChecksums.Count; ++i)
							MarkSealedSegmentVerified(pendingSealedSegmentChecksums[i].SegmentNumber);
					}

					WakeWaiters();
					return endOffset;
				}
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

				PublishManifest(_committedBitLength, newWriterToken, _tail, _openSegmentChecksum, _lastSealedSegmentChecksum);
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
		/// Destroys the replica and wakes waiters with a terminal error. Blocks until an
		/// append that already passed the destroyed check finishes writing its segment
		/// bytes, so a caller that deletes and recreates this directory under the same
		/// log ID never races a straggling write. Also serialized against
		/// <see cref="FenceClosed"/> by <see cref="_lifecycleGate"/>, so root ownership
		/// cannot be released mid-destroy and hand a successor a directory this call is
		/// still about to stamp with the destroyed marker.
		/// </summary>
		public void Destroy()
		{
			lock(_lifecycleGate)
			{
				lock(_gate)
				{
					if(IsClosed())
						throw new ObjectDisposedException(nameof(DiskLogStore));

					if(IsDestroyed())
						return;

					_state = LifecycleState.ClosingToDestroy;
					_activeSessionId = Guid.Empty;
				}

				Action? marked = AfterDestroyMarkedBeforeDrain;
				if(marked != null)
					marked();

				// Append acquires _writeGate before _gate, so this must not be nested inside
				// a _gate lock: doing so would deadlock against an append holding _writeGate
				// while waiting for _gate. Draining before the marker is published ensures no
				// straggling append can still be writing segment bytes once the log is
				// durably destroyed.
				lock(_writeGate)
				{
				}

				Action? beforePublish = BeforePublishDestroyedMarker;
				if(beforePublish != null)
					beforePublish();

				try
				{
					PublishDestroyedMarker();
				}
				catch
				{
					// The marker never landed, so nothing was actually destroyed. Revert to
					// Open so the replica stays usable (a retry, or ordinary use, can still
					// proceed) instead of leaving every later operation throwing
					// LogDestroyedException with waiters that would never be woken.
					lock(_gate)
					{
						_state = LifecycleState.Open;
					}
					throw;
				}

				List<Waiter> waiters;
				lock(_gate)
				{
					_state = LifecycleState.Destroyed;
					waiters = new List<Waiter>(_waiters);
					_waiters.Clear();
				}

				for(int i = 0; i < waiters.Count; ++i)
					waiters[i].Completion.TrySetException(new LogDestroyedException());
			}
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
			if(IsDestroyed())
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
		/// Fences the store closed and returns waiters to wake later. Blocks until an append
		/// that already passed the closed check finishes writing its segment bytes, so a
		/// caller that releases this storage to a successor never races a straggling write.
		/// Also serialized against <see cref="Destroy"/> by <see cref="_lifecycleGate"/>, so
		/// root ownership is never released while a concurrent destroy is still between
		/// marking the replica and durably publishing its marker.
		/// </summary>
		/// <returns>The waiters that must be completed after the store is fenced.</returns>
		internal List<Waiter> FenceClosed()
		{
			lock(_lifecycleGate)
			{
				lock(_gate)
				{
					if(IsClosed() || IsDestroyed())
						return new List<Waiter>();

					_state = LifecycleState.ClosingToClose;
					_activeSessionId = Guid.Empty;
				}

				// Append acquires _writeGate before _gate, so this must not be nested inside
				// a _gate lock: doing so would deadlock against an append holding _writeGate
				// while waiting for _gate.
				lock(_writeGate)
				{
				}

				lock(_gate)
				{
					_state = LifecycleState.Closed;
					List<Waiter> waiters = new List<Waiter>(_waiters);
					_waiters.Clear();
					return waiters;
				}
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
			catch(LogCorruptStorageException exception)
			{
				throw DescribeCorruptStorage(logDirectory, definitionPath, exception);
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
				throw DescribeCorruptStorage(
					logDirectory,
					definitionPath,
					new LogCorruptStorageException(
						"The stored log definition is damaged or unreadable.",
						exception
					)
				);
			}

			Guid manifestIncarnation;
			long committedBitLength;
			Code writerToken;
			Code tail;
			Multihash openSegmentChecksum;
			Multihash lastSealedSegmentChecksum;
			try
			{
				writerToken = DiskLogCodec.DecodeManifest(
					DiskLogLayout.ReadAllBytes(manifestPath),
					out manifestIncarnation,
					out committedBitLength,
					out tail,
					out openSegmentChecksum,
					out lastSealedSegmentChecksum
				);
			}
			catch(LogCorruptStorageException exception)
			{
				throw DescribeCorruptStorage(logDirectory, manifestPath, exception);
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
				throw DescribeCorruptStorage(
					logDirectory,
					manifestPath,
					new LogCorruptStorageException(
						"The stored log manifest is damaged or unreadable.",
						exception
					)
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
			long finishedLength = GetFinishedLength(
				committedBitLength,
				definition.SegmentCapacityBits
			);
			if(tail.Length != committedBitLength - finishedLength)
			{
				throw new LogCorruptStorageException(
					"The stored unfinished block does not reach the committed length."
				);
			}

			DiskLogBitStorage.RequireCommittedCoverage(
				logDirectory,
				finishedLength,
				definition.SegmentCapacityBits
			);

			string openSegmentPath = DiskLogLayout.GetSegmentPath(
				logDirectory,
				LogSegmentMath.GetSealedSegmentCount(finishedLength, definition.SegmentCapacityBits)
			);

			Multihash actualOpenSegmentChecksum;
			try
			{
				actualOpenSegmentChecksum = ComputeOpenSegmentChecksum(
					logDirectory,
					definition.SegmentCapacityBits,
					finishedLength
				);
			}
			catch(LogCorruptStorageException exception)
			{
				throw DescribeCorruptStorage(logDirectory, openSegmentPath, exception);
			}

			if(actualOpenSegmentChecksum != openSegmentChecksum)
			{
				throw DescribeCorruptStorage(
					logDirectory,
					openSegmentPath,
					new LogCorruptStorageException(
						"The committed bytes in the open segment do not match the stored checksum."
					)
				);
			}

			// The open-segment check above re-hashes only the currently open segment, so a
			// flipped byte in an already-sealed segment would otherwise pass recovery
			// unnoticed (#168). Re-verify the most recently sealed segment against the
			// checksum captured when it sealed. This bounds the added cost at open to one
			// segment's worth of reading and hashing, the same order as the open-segment
			// check above, regardless of how many segments the log has sealed in total.
			// Older sealed segments are not re-checked here; each is instead verified
			// lazily against its own recorded checksum the first time a read touches it
			// (see VerifySealedSegmentsTouchedByRead), so open time stays O(1) while every
			// sealed segment still gets checked once.
			long sealedSegmentCount = LogSegmentMath.GetSealedSegmentCount(
				finishedLength,
				definition.SegmentCapacityBits
			);
			if(sealedSegmentCount > 0)
			{
				long lastSealedSegmentNumber = sealedSegmentCount - 1;
				string lastSealedSegmentPath = DiskLogLayout.GetSegmentPath(
					logDirectory,
					lastSealedSegmentNumber
				);

				Multihash actualLastSealedSegmentChecksum;
				try
				{
					actualLastSealedSegmentChecksum = ComputeSealedSegmentContent(
						logDirectory,
						definition.SegmentCapacityBits,
						finishedLength,
						lastSealedSegmentNumber
					);
				}
				catch(LogCorruptStorageException exception)
				{
					throw DescribeCorruptStorage(logDirectory, lastSealedSegmentPath, exception);
				}

				if(actualLastSealedSegmentChecksum != lastSealedSegmentChecksum)
				{
					throw DescribeCorruptStorage(
						logDirectory,
						lastSealedSegmentPath,
						new LogCorruptStorageException(
							"The committed bytes in the most recently sealed segment do not match its stored checksum."
						)
					);
				}
			}

			DiskLogStore store = new DiskLogStore(
				logDirectory,
				definition,
				definitionIncarnation,
				writerToken,
				committedBitLength,
				tail,
				openSegmentChecksum,
				lastSealedSegmentChecksum,
				faultHook
			);

			// Already proven good above; this just avoids re-hashing it the first time a
			// read touches it in this incarnation.
			if(sealedSegmentCount > 0)
				store.MarkSealedSegmentVerified(sealedSegmentCount - 1);

			return store;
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

			Multihash openSegmentChecksum = ComputeOpenSegmentChecksum(
				logDirectory,
				definition.SegmentCapacityBits,
				0
			);

			// No segment has sealed yet, so this value is never compared; Recover only
			// checks it once GetSealedSegmentCount is positive.
			Multihash lastSealedSegmentChecksum = LogIntegrityProfile.ComputeBaseline(
				definition.SegmentCapacityBits
			);

			DiskLogLayout.WriteAllBytesFlushed(
				DiskLogLayout.GetDefinitionPath(logDirectory),
				DiskLogCodec.EncodeDefinition(definition, incarnationId)
			);
			DiskLogLayout.WriteAllBytesFlushed(
				DiskLogLayout.GetManifestPath(logDirectory),
				DiskLogCodec.EncodeManifest(
					incarnationId,
					0,
					initialToken,
					new Code(0),
					openSegmentChecksum,
					lastSealedSegmentChecksum
				)
			);

			return new DiskLogStore(
				logDirectory,
				definition,
				incarnationId,
				initialToken,
				0,
				new Code(0),
				openSegmentChecksum,
				lastSealedSegmentChecksum,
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
			catch(LogCorruptStorageException exception)
			{
				throw DescribeCorruptStorage(_logDirectory, path, exception);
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
				throw DescribeCorruptStorage(
					_logDirectory,
					path,
					new LogCorruptStorageException(
						"The stored segment digest record is damaged or unreadable.",
						exception
					)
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
			if(IsClosed())
				throw new ObjectDisposedException(nameof(DiskLogStore));

			ThrowIfDestroyed();
		}

		private void ThrowIfSessionInvalid(Guid sessionId)
		{
			if(IsClosed() || sessionId == Guid.Empty || _activeSessionId != sessionId)
				throw new LogStaleSessionException();
		}

		/// <summary>
		/// True while the replica is closed or in the process of closing. Treating the
		/// transitional state as already closed stops new work from starting during the
		/// drain instead of only once it finishes.
		/// </summary>
		private bool IsClosed()
		{
			return _state == LifecycleState.ClosingToClose || _state == LifecycleState.Closed;
		}

		/// <summary>
		/// True while the replica is destroyed or in the process of being destroyed. See
		/// <see cref="IsClosed"/> for why the transitional state counts.
		/// </summary>
		private bool IsDestroyed()
		{
			return _state == LifecycleState.ClosingToDestroy || _state == LifecycleState.Destroyed;
		}

		/// <summary>
		/// Durably publishes the destroyed marker. Left to the caller: only transition to
		/// the terminal destroyed state once this returns without throwing.
		/// </summary>
		private void PublishDestroyedMarker()
		{
			string destroyedPath = DiskLogLayout.GetDestroyedPath(_logDirectory);
			string stagingPath = Path.Combine(
				DiskLogLayout.GetStagingDirectory(_logDirectory),
				"destroyed-" + CreateStagingToken()
			);
			try
			{
				DiskLogLayout.WriteAllBytesFlushed(
					stagingPath,
					_incarnationId.ToByteArray()
				);
				DiskLogLayout.PublishFile(stagingPath, destroyedPath);
			}
			catch(LogException)
			{
				throw;
			}
			catch(Exception exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not publish the destroyed marker.",
					exception
				);
			}
			finally
			{
				TryDeleteFile(stagingPath);
			}
		}

		private void ThrowIfAppendRejected(
			Guid sessionId,
			Code expectedWriterToken,
			long? expectedBitOffset
		)
		{
			ThrowIfSessionInvalid(sessionId);
			ThrowIfUnavailable();

			if(_writerToken != expectedWriterToken)
				throw new LogTokenMismatchException();

			if(expectedBitOffset.HasValue && expectedBitOffset.Value != _committedBitLength)
			{
				throw new LogOffsetMismatchException(
					expectedBitOffset.Value,
					_committedBitLength
				);
			}
		}

		private Code ReadCommitted(
			long committedBitLength,
			Code tail,
			long bitOffset,
			int bitCount
		)
		{
			long finishedLength = committedBitLength - tail.Length;
			long endOffset = bitOffset + bitCount;
			if(bitCount <= 0 || bitOffset < 0 || endOffset > committedBitLength)
			{
				return DiskLogBitStorage.ReadExactly(
					_logDirectory,
					_definition.SegmentCapacityBits,
					committedBitLength,
					bitOffset,
					bitCount
				);
			}

			// The manifest-only tail is not on disk. A read that never touches it must be
			// fenced at the finished length, not the committed length, or a valid read can
			// find segment files shorter than a committed length that includes the tail.
			if(endOffset <= finishedLength)
			{
				return DiskLogBitStorage.ReadExactly(
					_logDirectory,
					_definition.SegmentCapacityBits,
					finishedLength,
					bitOffset,
					bitCount
				);
			}

			byte[] result = new byte[(int)DiskLogLayout.GetPackedByteCount(bitCount)];
			int finishedBits = (int)Math.Max(0, finishedLength - bitOffset);
			if(finishedBits > 0)
			{
				Code finished = DiskLogBitStorage.ReadExactly(
					_logDirectory,
					_definition.SegmentCapacityBits,
					finishedLength,
					bitOffset,
					finishedBits
				);
				BitCopy.Copy(finished.AsSpan(), 0, result, 0, finishedBits);
			}

			long tailStart = bitOffset + finishedBits - finishedLength;
			BitCopy.Copy(tail.AsSpan(), tailStart, result, finishedBits, bitCount - finishedBits);
			return new Code(result, bitCount);
		}

		private Code WriteFinishedBlocks(
			long previousLength,
			Code previousTail,
			long endOffset,
			Code content
		)
		{
			long start = previousLength - previousTail.Length;
			long pendingBits = (long)previousTail.Length + content.Length;
			byte[] pending = new byte[(int)DiskLogLayout.GetPackedByteCount(pendingBits)];
			BitCopy.Copy(previousTail.AsSpan(), 0, pending, 0, previousTail.Length);
			BitCopy.Copy(content.AsSpan(), 0, pending, previousTail.Length, content.Length);

			long capacity = _definition.SegmentCapacityBits;
			long finishedLength = GetFinishedLength(endOffset, capacity);
			long current = start;
			while(current < finishedLength)
			{
				long segmentNumber = LogSegmentMath.GetSegmentNumber(current, capacity);
				long positionInSegment = current % capacity;
				long bitCount = Math.Min(finishedLength - current, capacity - positionInSegment);
				DiskLogBitStorage.WriteBlocks(
					_logDirectory,
					segmentNumber,
					positionInSegment,
					pending,
					current - start,
					bitCount
				);
				current += bitCount;
			}

			int tailBits = (int)(endOffset - current);
			byte[] tail = new byte[(int)DiskLogLayout.GetPackedByteCount(tailBits)];
			BitCopy.Copy(pending, current - start, tail, 0, tailBits);
			return new Code(tail, tailBits);
		}

		/// <summary>
		/// The committed bits that lie in finished blocks. A block finishes when it is full or
		/// when its segment is.
		/// </summary>
		private static long GetFinishedLength(long bitLength, long segmentCapacityBits)
		{
			return bitLength - ((bitLength % segmentCapacityBits) % DiskLogLayout.BlockBits);
		}

		/// <summary>
		/// Computes the checksum of the committed bytes in the currently open (unsealed)
		/// segment, reading the finished bytes back from disk so the checksum reflects what
		/// is actually durable.
		/// </summary>
		/// <param name="finishedLength">The finished length across the whole replica.</param>
		/// <returns>The open-segment checksum.</returns>
		private Multihash ComputeOpenSegmentChecksum(long finishedLength)
		{
			return ComputeOpenSegmentChecksum(_logDirectory, _definition.SegmentCapacityBits, finishedLength);
		}

		/// <summary>
		/// Computes the checksum of the committed bytes in the currently open (unsealed)
		/// segment named by <paramref name="finishedLength"/>.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="finishedLength">The finished length across the whole replica.</param>
		/// <returns>The open-segment checksum.</returns>
		private static Multihash ComputeOpenSegmentChecksum(
			string logDirectory,
			long segmentCapacityBits,
			long finishedLength
		)
		{
			long finishedBitsInSegment = finishedLength % segmentCapacityBits;
			long segmentStart = finishedLength - finishedBitsInSegment;
			return LogIntegrityProfile.ComputeOpenSegmentChecksum(
				segmentCapacityBits,
				finishedBitsInSegment,
				delegate(long relativeOffset, int bitCount)
				{
					long absoluteOffset = LogSegmentMath.AddBitCount(segmentStart, relativeOffset);
					return DiskLogBitStorage.ReadExactly(
						logDirectory,
						segmentCapacityBits,
						finishedLength,
						absoluteOffset,
						bitCount
					);
				}
			);
		}

		/// <summary>
		/// Computes the content checksum of one sealed segment by reading it back from
		/// disk, bounded to that one segment's capacity regardless of how many segments
		/// the log has sealed in total.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="segmentCapacityBits">The positive segment capacity.</param>
		/// <param name="committedBitLength">A committed-length fence covering the whole
		/// requested segment.</param>
		/// <param name="segmentNumber">The zero-based sealed segment number.</param>
		/// <returns>The segment's content checksum.</returns>
		private static Multihash ComputeSealedSegmentContent(
			string logDirectory,
			long segmentCapacityBits,
			long committedBitLength,
			long segmentNumber
		)
		{
			long segmentStart = LogSegmentMath.GetSegmentStartOffset(segmentNumber, segmentCapacityBits);
			return LogIntegrityProfile.ComputeSegmentContent(
				segmentCapacityBits,
				delegate(long relativeOffset, int bitCount)
				{
					long absoluteOffset = LogSegmentMath.AddBitCount(segmentStart, relativeOffset);
					return DiskLogBitStorage.ReadExactly(
						logDirectory,
						segmentCapacityBits,
						committedBitLength,
						absoluteOffset,
						bitCount
					);
				}
			);
		}

		/// <summary>
		/// Re-verifies every fully sealed segment a read range overlaps that has not
		/// already been checked in this incarnation. The currently open segment is not a
		/// target: its committed bytes are re-verified on every append instead (see
		/// <see cref="Append"/>). Each sealed segment pays this cost at most once per
		/// incarnation; a mismatch throws naming the log ID and segment path, same as the
		/// eager open-time and append-time checks.
		/// </summary>
		/// <param name="committedBitLength">The committed length snapshot the read was taken against.</param>
		/// <param name="tail">The manifest-only tail snapshot the read was taken against. Must not be null.</param>
		/// <param name="bitOffset">The read's starting offset.</param>
		/// <param name="bitCount">The read's requested bit count.</param>
		private void VerifySealedSegmentsTouchedByRead(
			long committedBitLength,
			Code tail,
			long bitOffset,
			int bitCount
		)
		{
			if(bitCount <= 0 || bitOffset < 0)
				return;

			long endOffset = bitOffset + bitCount;
			if(endOffset > committedBitLength)
				return;

			long finishedLength = committedBitLength - tail.Length;
			long sealedBitEnd = Math.Min(endOffset, finishedLength);
			if(sealedBitEnd <= bitOffset)
				return;

			long segmentCapacityBits = _definition.SegmentCapacityBits;
			long sealedSegmentCount = LogSegmentMath.GetSealedSegmentCount(finishedLength, segmentCapacityBits);
			if(sealedSegmentCount == 0)
				return;

			long firstSegmentNumber = LogSegmentMath.GetSegmentNumber(bitOffset, segmentCapacityBits);
			long lastSegmentNumber = LogSegmentMath.GetSegmentNumber(sealedBitEnd - 1, segmentCapacityBits);
			if(lastSegmentNumber > sealedSegmentCount - 1)
				lastSegmentNumber = sealedSegmentCount - 1;

			for(long segmentNumber = firstSegmentNumber; segmentNumber <= lastSegmentNumber; ++segmentNumber)
				VerifySealedSegmentOnce(segmentNumber, committedBitLength);
		}

		/// <summary>
		/// Re-verifies one sealed segment against its recorded checksum, unless this
		/// incarnation already has.
		/// </summary>
		/// <param name="segmentNumber">The zero-based sealed segment number.</param>
		/// <param name="committedBitLengthFence">A committed-length fence covering the segment.</param>
		private void VerifySealedSegmentOnce(
			long segmentNumber,
			long committedBitLengthFence
		)
		{
			// The check, hash and cache update stay inside one lock so concurrent
			// first readers of the same older segment serialize on it instead of
			// each re-reading and re-hashing the whole segment.
			lock(_verificationGate)
			{
				if(_verifiedSealedSegments.Contains(segmentNumber))
					return;

				Multihash storedChecksum = ReadStoredSealedSegmentChecksum(segmentNumber);
				Multihash actualChecksum = ComputeSealedSegmentContent(
					_logDirectory,
					_definition.SegmentCapacityBits,
					committedBitLengthFence,
					segmentNumber
				);

				if(actualChecksum != storedChecksum)
				{
					throw DescribeCorruptStorage(
						_logDirectory,
						DiskLogLayout.GetSegmentPath(_logDirectory, segmentNumber),
						new LogCorruptStorageException(
							"The content of a sealed segment does not match its stored checksum."
						)
					);
				}

				_verifiedSealedSegments.Add(segmentNumber);
			}
		}

		/// <summary>
		/// Records that a sealed segment is known good for the rest of this incarnation.
		/// </summary>
		/// <param name="segmentNumber">The zero-based sealed segment number.</param>
		private void MarkSealedSegmentVerified(long segmentNumber)
		{
			lock(_verificationGate)
			{
				_verifiedSealedSegments.Add(segmentNumber);
			}
		}

		/// <summary>
		/// Reads the automatic checksum recorded for a sealed segment when it sealed.
		/// </summary>
		/// <param name="segmentNumber">The zero-based sealed segment number.</param>
		/// <returns>The stored checksum.</returns>
		private Multihash ReadStoredSealedSegmentChecksum(long segmentNumber)
		{
			string path = DiskLogLayout.GetSegmentChecksumPath(_logDirectory, segmentNumber);
			if(!DiskLogLayout.FileExists(path))
			{
				throw DescribeCorruptStorage(
					_logDirectory,
					path,
					new LogCorruptStorageException(
						"The sealed segment is missing its recorded checksum."
					)
				);
			}

			try
			{
				byte[] bytes = DiskLogLayout.ReadAllBytes(path);
				return DiskLogCodec.DecodeSegmentChecksum(bytes, segmentNumber);
			}
			catch(LogCorruptStorageException exception)
			{
				throw DescribeCorruptStorage(_logDirectory, path, exception);
			}
			catch(LogUnavailableException)
			{
				throw;
			}
			catch(IOException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read a sealed segment checksum record.",
					exception
				);
			}
			catch(UnauthorizedAccessException exception)
			{
				throw DiskLogLayout.WrapStorageAccess(
					"The disk log could not read a sealed segment checksum record.",
					exception
				);
			}
			catch(Exception exception)
			{
				throw DescribeCorruptStorage(
					_logDirectory,
					path,
					new LogCorruptStorageException(
						"The stored sealed segment checksum record is damaged or unreadable.",
						exception
					)
				);
			}
		}

		/// <summary>
		/// Durably publishes the automatic checksum for a newly sealed segment. Called
		/// before the manifest commits the length that names the segment sealed, so a
		/// failure here leaves nothing committed rather than advancing the manifest ahead
		/// of the evidence a later read would need.
		/// </summary>
		/// <param name="segmentNumber">The zero-based sealed segment number.</param>
		/// <param name="checksum">The segment's content checksum. Must not be null.</param>
		private void PublishSealedSegmentChecksum(
			long segmentNumber,
			Multihash checksum
		)
		{
			string stagingPath = Path.Combine(
				DiskLogLayout.GetStagingDirectory(_logDirectory),
				"segment-checksum-" + DiskLogLayout.FormatSegmentName(segmentNumber) + "-" + CreateStagingToken()
			);
			try
			{
				DiskLogLayout.WriteAllBytesFlushed(
					stagingPath,
					DiskLogCodec.EncodeSegmentChecksum(segmentNumber, checksum)
				);
				DiskLogLayout.PublishFile(
					stagingPath,
					DiskLogLayout.GetSegmentChecksumPath(_logDirectory, segmentNumber)
				);
			}
			finally
			{
				TryDeleteFile(stagingPath);
			}
		}

		/// <summary>
		/// Enriches a corrupt-storage outcome with the log ID and file path, which the
		/// codec cannot name on its own.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <param name="filePath">The file the corrupt record was read from. Must not be null.</param>
		/// <param name="original">The outcome to enrich. Must not be null.</param>
		/// <returns>The enriched outcome.</returns>
		private static LogCorruptStorageException DescribeCorruptStorage(
			string logDirectory,
			string filePath,
			LogCorruptStorageException original
		)
		{
			return new LogCorruptStorageException(
				"Log " + DescribeLogId(logDirectory) + " at '" + filePath + "': " + original.Message,
				original
			);
		}

		/// <summary>
		/// Best-effort log ID derived from the replica directory name, which
		/// <see cref="DiskLogLayout.GetLogDirectory"/> always formats as the log ID.
		/// </summary>
		/// <param name="logDirectory">The replica directory. Must not be null.</param>
		/// <returns>The log ID as hex, or the raw directory name if it cannot be parsed.</returns>
		private static string DescribeLogId(string logDirectory)
		{
			string name = Path.GetFileName(
				logDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
			);

			Guid logId;
			if(Guid.TryParseExact(name, "N", out logId))
				return logId.ToString("N");

			return name;
		}

		private void PublishManifest(
			long committedBitLength,
			Code writerToken,
			Code tail,
			Multihash openSegmentChecksum,
			Multihash lastSealedSegmentChecksum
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
						writerToken,
						tail,
						openSegmentChecksum,
						lastSealedSegmentChecksum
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
			Directory.CreateDirectory(DiskLogLayout.GetSegmentChecksumsDirectory(logDirectory));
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
		/// The replica's lifecycle. A replica starts <see cref="Open"/>. Exactly one of
		/// <see cref="ClosingToDestroy"/> or <see cref="ClosingToClose"/> is a transitional
		/// state entered under <c>_gate</c> while the matching operation drains in-flight
		/// writes (and, for destroy, publishes the durable marker) before reaching its
		/// terminal state, <see cref="Destroyed"/> or <see cref="Closed"/> respectively. A
		/// failed marker publish reverts <see cref="ClosingToDestroy"/> back to
		/// <see cref="Open"/> rather than reaching <see cref="Destroyed"/>.
		/// </summary>
		private enum LifecycleState
		{
			Open,
			ClosingToDestroy,
			ClosingToClose,
			Destroyed,
			Closed
		}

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

		/// <summary>
		/// A sealed segment's checksum staged during <see cref="Append"/>, published
		/// once the append is confirmed accepted.
		/// </summary>
		private readonly struct PendingSealedSegmentChecksum
		{
			#region constructors
			public PendingSealedSegmentChecksum(
				long segmentNumber,
				Multihash checksum
			)
			{
				SegmentNumber = segmentNumber;
				Checksum = checksum;
			}
			#endregion

			#region fields
			public readonly long SegmentNumber;
			public readonly Multihash Checksum;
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
