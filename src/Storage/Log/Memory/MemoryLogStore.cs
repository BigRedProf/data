using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// Shared in-memory replica state. Handles bind to one incarnation of this store.
	/// </summary>
	internal sealed class MemoryLogStore
	{
		#region fields
		private readonly object _gate;
		private readonly LogDefinition _definition;
		private readonly ILogFaultHook _faultHook;
		private readonly LogBitBuffer _bits;
		private readonly List<Waiter> _waiters;
		private Code _writerToken;
		private Guid _activeSessionId;
		private int _nextSessionNumber;
		private bool _destroyed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an empty replica store.
		/// </summary>
		/// <param name="definition">The immutable definition. Must not be null.</param>
		/// <param name="initialToken">The initial writer token. Must not be null.</param>
		/// <param name="faultHook">The fault hook. Must not be null.</param>
		public MemoryLogStore(
			LogDefinition definition,
			Code initialToken,
			ILogFaultHook faultHook
		)
		{
			if(definition == null)
				throw new ArgumentNullException(nameof(definition));
			if(initialToken == null)
				throw new ArgumentNullException(nameof(initialToken));
			if(faultHook == null)
				throw new ArgumentNullException(nameof(faultHook));
			_gate = new object();
			_definition = definition;
			_faultHook = faultHook;
			_bits = new LogBitBuffer();
			_waiters = new List<Waiter>();
			_writerToken = initialToken;
			_activeSessionId = Guid.Empty;
			_nextSessionNumber = 1;
			_destroyed = false;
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
				ThrowIfDestroyed();
				return _bits.Length;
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
			if(bitCount <= 0)
			{
				throw new LogInvalidRangeException(
					"An exact read requires a positive bit count."
				);
			}

			lock(_gate)
			{
				ThrowIfDestroyed();

				if(bitOffset < 0)
				{
					throw new LogInvalidRangeException(
						"Bit offset cannot be negative."
					);
				}

				long endOffset = LogSegmentMath.AddBitCount(bitOffset, bitCount);
				if(endOffset > _bits.Length)
				{
					throw new LogReplicaBehindException(endOffset, _bits.Length);
				}

				return _bits.Read(bitOffset, bitCount);
			}
		}

		/// <summary>
		/// Reads a committed prefix for integrity calculations, streaming in code-sized chunks.
		/// </summary>
		/// <param name="bitOffset">The starting offset.</param>
		/// <param name="bitCount">The number of bits to read.</param>
		/// <returns>The requested bits.</returns>
		public Code ReadBitsForIntegrity(
			long bitOffset,
			int bitCount
		)
		{
			return ReadExactly(bitOffset, bitCount);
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
				ThrowIfDestroyed();

				if(_writerToken != writerToken)
					throw new LogTokenMismatchException();

				if(_activeSessionId != Guid.Empty)
					throw new LogWriterBusyException();

				_activeSessionId = CreateSessionId(_nextSessionNumber);
				_nextSessionNumber++;
				return new WriterAcquisition(_activeSessionId, _bits.Length);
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
				if(_destroyed)
					return;

				if(_activeSessionId == sessionId)
					_activeSessionId = Guid.Empty;
			}
		}

		/// <summary>
		/// Appends content after checking session, token and exact start offset.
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

			lock(_gate)
			{
				ThrowIfDestroyed();
				ThrowIfSessionInvalid(sessionId);

				if(_writerToken != expectedWriterToken)
					throw new LogTokenMismatchException();

				long admittedOffset = expectedBitOffset ?? _bits.Length;
				if(admittedOffset != _bits.Length)
				{
					throw new LogOffsetMismatchException(
						admittedOffset,
						_bits.Length
					);
				}

				long endOffset = LogSegmentMath.AddBitCount(_bits.Length, content.Length);
				_bits.Append(content);
				WakeWaiters();
				return endOffset;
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
				ThrowIfDestroyed();
				return new WriterState(_writerToken, _bits.Length);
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
				ThrowIfDestroyed();

				if(_writerToken != expectedWriterToken)
					throw new LogTokenMismatchException();

				_writerToken = newWriterToken;
				_activeSessionId = Guid.Empty;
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
				if(_destroyed)
					return;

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
				ThrowIfDestroyed();

				if(bitOffset < 0)
				{
					throw new LogInvalidRangeException(
						"Bit offset cannot be negative."
					);
				}

				if(_bits.Length > bitOffset)
					return;

				waiter = new Waiter(bitOffset);
				_waiters.Add(waiter);
				if(_bits.Length > bitOffset)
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

		#endregion

		#region private methods
		private void ThrowIfSessionInvalid(Guid sessionId)
		{
			if(sessionId == Guid.Empty || _activeSessionId != sessionId)
				throw new LogStaleSessionException();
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

		private void WakeWaiters()
		{
			for(int i = _waiters.Count - 1; i >= 0; --i)
			{
				Waiter waiter = _waiters[i];
				if(_bits.Length > waiter.BitOffset)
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

		private sealed class Waiter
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
