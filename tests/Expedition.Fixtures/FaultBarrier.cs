using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// Named fault-injection modes for a rehearsal boundary.
	/// </summary>
	public enum FaultBarrierMode
	{
		Continue = 0,
		Pause = 1,
		Fail = 2,
		Kill = 3
	}

	/// <summary>
	/// One scripted visit of a named boundary.
	/// </summary>
	public sealed class FaultScriptStep
	{
		#region constructors
		public FaultScriptStep(string boundaryName, FaultBarrierMode mode)
		{
			if(string.IsNullOrWhiteSpace(boundaryName))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(boundaryName));

			BoundaryName = boundaryName;
			Mode = mode;
		}
		#endregion

		#region properties
		public string BoundaryName
		{
			get;
		}

		public FaultBarrierMode Mode
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// Ordered fault script applied to a <see cref="FaultBarrier"/>.
	/// </summary>
	public sealed class FaultScript
	{
		#region fields
		private readonly List<FaultScriptStep> _steps;
		#endregion

		#region constructors
		public FaultScript()
		{
			_steps = new List<FaultScriptStep>();
		}
		#endregion

		#region properties
		public IReadOnlyList<FaultScriptStep> Steps
		{
			get
			{
				return _steps;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Appends one named visit to the script.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		/// <param name="mode">Mode to apply on that visit.</param>
		public void AddStep(string boundaryName, FaultBarrierMode mode)
		{
			FaultScriptStep step = new FaultScriptStep(boundaryName, mode);
			_steps.Add(step);
		}
		#endregion
	}

	/// <summary>
	/// Deterministic pause, release, fail and kill coordinator for named boundaries.
	/// </summary>
	public sealed class FaultBarrier : IDisposable
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<string, BoundaryState> _boundaries;
		private readonly TimeSpan _waitTimeout;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a barrier whose waits time out after five seconds.
		/// </summary>
		public FaultBarrier()
			: this(TimeSpan.FromSeconds(5))
		{
		}

		/// <summary>
		/// Creates a barrier whose waits time out after <paramref name="waitTimeout"/>.
		/// </summary>
		/// <param name="waitTimeout">Positive timeout applied to pause and arrival waits.</param>
		public FaultBarrier(TimeSpan waitTimeout)
		{
			if(waitTimeout <= TimeSpan.Zero)
				throw new ArgumentOutOfRangeException(nameof(waitTimeout));

			_gate = new object();
			_boundaries = new Dictionary<string, BoundaryState>(StringComparer.Ordinal);
			_waitTimeout = waitTimeout;
			_disposed = false;
		}
		#endregion

		#region methods
		/// <summary>
		/// Enqueues a mode for the next visit of <paramref name="boundaryName"/>.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		/// <param name="mode">Mode to apply on the next visit.</param>
		public void Script(string boundaryName, FaultBarrierMode mode)
		{
			ValidateBoundaryName(boundaryName);
			ThrowIfDisposed();

			lock(_gate)
			{
				BoundaryState state = GetOrCreateState(boundaryName);
				state.Modes.Enqueue(mode);
			}
		}

		/// <summary>
		/// Applies every step of <paramref name="script"/> in order.
		/// </summary>
		/// <param name="script">Script to apply. Must not be null.</param>
		public void Apply(FaultScript script)
		{
			ArgumentNullException.ThrowIfNull(script);
			ThrowIfDisposed();

			for(int i = 0; i < script.Steps.Count; ++i)
			{
				FaultScriptStep step = script.Steps[i];
				Script(step.BoundaryName, step.Mode);
			}
		}

		/// <summary>
		/// Arrives at a named boundary and applies the next scripted mode.
		/// Unscripted visits continue immediately.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		/// <param name="cancellationToken">Cancels a paused wait.</param>
		public async Task ReachAsync(
			string boundaryName,
			CancellationToken cancellationToken = default
		)
		{
			ValidateBoundaryName(boundaryName);
			ThrowIfDisposed();

			FaultBarrierMode mode;
			PauseVisit? pauseVisit = null;

			lock(_gate)
			{
				ThrowIfDisposed();
				BoundaryState state = GetOrCreateState(boundaryName);
				mode = FaultBarrierMode.Continue;
				if(state.Modes.Count > 0)
					mode = state.Modes.Dequeue();

				if(mode == FaultBarrierMode.Pause)
				{
					if(state.PendingEarlyReleases > 0)
					{
						state.PendingEarlyReleases--;
						mode = FaultBarrierMode.Continue;
					}
					else
					{
						pauseVisit = new PauseVisit();
						state.PausedVisits.Add(pauseVisit);
						CompleteOldestArrivalWaiter(state);
					}
				}
			}

			if(mode == FaultBarrierMode.Continue)
				return;

			if(mode == FaultBarrierMode.Fail)
				throw new FaultBarrierFailedException(boundaryName);

			if(mode == FaultBarrierMode.Kill)
				throw new FaultBarrierKilledException(boundaryName);

			if(pauseVisit == null)
				throw new InvalidOperationException("Paused boundary is missing its wait source.");

			try
			{
				await pauseVisit.Source.Task.WaitAsync(_waitTimeout, cancellationToken).ConfigureAwait(false);
			}
			catch(TimeoutException)
			{
				pauseVisit.Source.TrySetCanceled();
				throw;
			}
			catch(OperationCanceledException)
			{
				pauseVisit.Source.TrySetCanceled();
				throw;
			}
			finally
			{
				lock(_gate)
				{
					if(_disposed == false)
					{
						BoundaryState state = GetOrCreateState(boundaryName);
						state.PausedVisits.Remove(pauseVisit);
					}
				}
			}
		}

		/// <summary>
		/// Waits until a caller has paused at <paramref name="boundaryName"/>.
		/// Each successful wait consumes one arrival, so overlapping visits can be
		/// observed independently.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		/// <param name="cancellationToken">Cancels the wait.</param>
		public async Task WaitForArrivalAsync(
			string boundaryName,
			CancellationToken cancellationToken = default
		)
		{
			ValidateBoundaryName(boundaryName);
			ThrowIfDisposed();

			ArrivalWaiter arrivalWaiter;
			lock(_gate)
			{
				ThrowIfDisposed();
				BoundaryState state = GetOrCreateState(boundaryName);
				if(state.UnobservedArrivals > 0)
				{
					state.UnobservedArrivals--;
					return;
				}

				arrivalWaiter = new ArrivalWaiter();
				state.ArrivalWaiters.Add(arrivalWaiter);
			}

			try
			{
				await arrivalWaiter.Source.Task.WaitAsync(_waitTimeout, cancellationToken).ConfigureAwait(false);
			}
			catch(TimeoutException)
			{
				RemoveArrivalWaiter(boundaryName, arrivalWaiter);
				arrivalWaiter.Source.TrySetCanceled();
				throw;
			}
			catch(OperationCanceledException)
			{
				RemoveArrivalWaiter(boundaryName, arrivalWaiter);
				arrivalWaiter.Source.TrySetCanceled();
				throw;
			}
		}

		/// <summary>
		/// Releases the oldest paused visit of <paramref name="boundaryName"/>.
		/// If no visit is paused, records one early release for a later pause.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		public void Release(string boundaryName)
		{
			ValidateBoundaryName(boundaryName);
			ThrowIfDisposed();

			lock(_gate)
			{
				BoundaryState state = GetOrCreateState(boundaryName);
				if(state.PausedVisits.Count > 0)
				{
					PauseVisit oldest = state.PausedVisits[0];
					state.PausedVisits.RemoveAt(0);
					oldest.Source.TrySetResult(null);
				}
				else
				{
					state.PendingEarlyReleases++;
				}
			}
		}

		/// <summary>
		/// Injects a failure into the oldest paused visit, or scripts the next visit to fail.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		public void Fail(string boundaryName)
		{
			ValidateBoundaryName(boundaryName);
			ThrowIfDisposed();

			lock(_gate)
			{
				BoundaryState state = GetOrCreateState(boundaryName);
				if(state.PausedVisits.Count > 0)
				{
					PauseVisit oldest = state.PausedVisits[0];
					state.PausedVisits.RemoveAt(0);
					oldest.Source.TrySetException(new FaultBarrierFailedException(boundaryName));
				}
				else
				{
					state.Modes.Enqueue(FaultBarrierMode.Fail);
				}
			}
		}

		/// <summary>
		/// Aborts the oldest paused visit, or scripts the next visit to kill.
		/// </summary>
		/// <param name="boundaryName">Boundary name. Must not be null or whitespace.</param>
		public void Kill(string boundaryName)
		{
			ValidateBoundaryName(boundaryName);
			ThrowIfDisposed();

			lock(_gate)
			{
				BoundaryState state = GetOrCreateState(boundaryName);
				if(state.PausedVisits.Count > 0)
				{
					PauseVisit oldest = state.PausedVisits[0];
					state.PausedVisits.RemoveAt(0);
					oldest.Source.TrySetException(new FaultBarrierKilledException(boundaryName));
				}
				else
				{
					state.Modes.Enqueue(FaultBarrierMode.Kill);
				}
			}
		}
		#endregion

		#region IDisposable methods
		/// <inheritdoc/>
		public void Dispose()
		{
			lock(_gate)
			{
				if(_disposed)
					return;

				_disposed = true;
				foreach(KeyValuePair<string, BoundaryState> pair in _boundaries)
				{
					BoundaryState state = pair.Value;
					for(int i = 0; i < state.PausedVisits.Count; ++i)
						state.PausedVisits[i].Source.TrySetCanceled();

					state.PausedVisits.Clear();
					for(int i = 0; i < state.ArrivalWaiters.Count; ++i)
						state.ArrivalWaiters[i].Source.TrySetCanceled();

					state.ArrivalWaiters.Clear();
				}
			}
		}
		#endregion

		#region private methods
		private BoundaryState GetOrCreateState(string boundaryName)
		{
			BoundaryState? state;
			if(_boundaries.TryGetValue(boundaryName, out state) == false)
			{
				state = new BoundaryState();
				_boundaries.Add(boundaryName, state);
			}

			return state;
		}

		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(FaultBarrier));
		}

		private void RemoveArrivalWaiter(string boundaryName, ArrivalWaiter arrivalWaiter)
		{
			lock(_gate)
			{
				if(_disposed)
					return;

				BoundaryState state = GetOrCreateState(boundaryName);
				state.ArrivalWaiters.Remove(arrivalWaiter);
			}
		}

		private static void CompleteOldestArrivalWaiter(BoundaryState state)
		{
			if(state.ArrivalWaiters.Count > 0)
			{
				ArrivalWaiter oldest = state.ArrivalWaiters[0];
				state.ArrivalWaiters.RemoveAt(0);
				oldest.Source.TrySetResult(null);
			}
			else
			{
				state.UnobservedArrivals++;
			}
		}

		private static void ValidateBoundaryName(string boundaryName)
		{
			if(string.IsNullOrWhiteSpace(boundaryName))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(boundaryName));
		}

		private static TaskCompletionSource<object?> CreateSource()
		{
			return new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
		}
		#endregion

		#region private types
		private sealed class PauseVisit
		{
			#region constructors
			public PauseVisit()
			{
				_source = CreateSource();
			}
			#endregion

			#region fields
			private readonly TaskCompletionSource<object?> _source;
			#endregion

			#region properties
			public TaskCompletionSource<object?> Source
			{
				get
				{
					return _source;
				}
			}
			#endregion
		}

		private sealed class ArrivalWaiter
		{
			#region constructors
			public ArrivalWaiter()
			{
				_source = CreateSource();
			}
			#endregion

			#region fields
			private readonly TaskCompletionSource<object?> _source;
			#endregion

			#region properties
			public TaskCompletionSource<object?> Source
			{
				get
				{
					return _source;
				}
			}
			#endregion
		}

		private sealed class BoundaryState
		{
			#region constructors
			public BoundaryState()
			{
				_modes = new Queue<FaultBarrierMode>();
				_pausedVisits = new List<PauseVisit>();
				_arrivalWaiters = new List<ArrivalWaiter>();
				_pendingEarlyReleases = 0;
				_unobservedArrivals = 0;
			}
			#endregion

			#region fields
			private readonly Queue<FaultBarrierMode> _modes;
			private readonly List<PauseVisit> _pausedVisits;
			private readonly List<ArrivalWaiter> _arrivalWaiters;
			private int _pendingEarlyReleases;
			private int _unobservedArrivals;
			#endregion

			#region properties
			public Queue<FaultBarrierMode> Modes
			{
				get
				{
					return _modes;
				}
			}

			public List<PauseVisit> PausedVisits
			{
				get
				{
					return _pausedVisits;
				}
			}

			public List<ArrivalWaiter> ArrivalWaiters
			{
				get
				{
					return _arrivalWaiters;
				}
			}

			public int PendingEarlyReleases
			{
				get
				{
					return _pendingEarlyReleases;
				}
				set
				{
					_pendingEarlyReleases = value;
				}
			}

			public int UnobservedArrivals
			{
				get
				{
					return _unobservedArrivals;
				}
				set
				{
					_unobservedArrivals = value;
				}
			}
			#endregion
		}
		#endregion
	}

	/// <summary>
	/// Injected failure at a named rehearsal boundary.
	/// </summary>
	public sealed class FaultBarrierFailedException : InvalidOperationException
	{
		#region constructors
		public FaultBarrierFailedException(string boundaryName)
			: base("Fault barrier failed at '" + boundaryName + "'.")
		{
			BoundaryName = boundaryName;
		}
		#endregion

		#region properties
		public string BoundaryName
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// Injected kill or abort at a named rehearsal boundary.
	/// </summary>
	public sealed class FaultBarrierKilledException : OperationCanceledException
	{
		#region constructors
		public FaultBarrierKilledException(string boundaryName)
			: base("Fault barrier killed at '" + boundaryName + "'.")
		{
			BoundaryName = boundaryName;
		}
		#endregion

		#region properties
		public string BoundaryName
		{
			get;
		}
		#endregion
	}
}
