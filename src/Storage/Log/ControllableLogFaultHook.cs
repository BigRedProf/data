using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A deterministic fault hook that can pause or fail named append and read boundaries.
	/// </summary>
	internal sealed class ControllableLogFaultHook : ILogFaultHook
	{
		#region fields
		private readonly object _gate;
		private readonly Dictionary<LogFaultPoint, Exception> _failures;
		private readonly Dictionary<LogFaultPoint, PauseState> _pauses;
		#endregion

		#region constructors
		/// <summary>
		/// Creates an idle hook with no armed pauses or failures.
		/// </summary>
		public ControllableLogFaultHook()
		{
			_gate = new object();
			_failures = new Dictionary<LogFaultPoint, Exception>();
			_pauses = new Dictionary<LogFaultPoint, PauseState>();
		}
		#endregion

		#region methods
		/// <summary>
		/// Causes the next visit to <paramref name="point"/> to throw <paramref name="exception"/>.
		/// </summary>
		/// <param name="point">The boundary to fail.</param>
		/// <param name="exception">The exception to throw. Must not be null.</param>
		public void ArmFailure(
			LogFaultPoint point,
			Exception exception
		)
		{
			if(exception == null)
				throw new ArgumentNullException(nameof(exception));
			lock(_gate)
			{
				_failures[point] = exception;
			}
		}

		/// <summary>
		/// Causes the next visit to <paramref name="point"/> to wait until <see cref="Release"/>.
		/// </summary>
		/// <param name="point">The boundary to pause.</param>
		public void ArmPause(LogFaultPoint point)
		{
			lock(_gate)
			{
				PauseState state = new PauseState();
				_pauses[point] = state;
			}
		}

		/// <summary>
		/// Completes when a paused visit to <paramref name="point"/> has been reached.
		/// </summary>
		/// <param name="point">The paused boundary.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when the boundary is reached.</returns>
		public Task WaitUntilReachedAsync(
			LogFaultPoint point,
			CancellationToken cancellationToken = default
		)
		{
			PauseState? state;
			lock(_gate)
			{
				if(!_pauses.TryGetValue(point, out state) || state == null)
				{
					throw new InvalidOperationException(
						"No pause is armed for the requested fault point."
					);
				}
			}

			if(cancellationToken.CanBeCanceled)
			{
				cancellationToken.Register(
					() =>
					{
						state.Reached.TrySetCanceled(cancellationToken);
					}
				);
			}

			return state.Reached.Task;
		}

		/// <summary>
		/// Releases a paused visit to <paramref name="point"/>.
		/// </summary>
		/// <param name="point">The paused boundary.</param>
		public void Release(LogFaultPoint point)
		{
			PauseState? state;
			lock(_gate)
			{
				if(!_pauses.TryGetValue(point, out state) || state == null)
				{
					throw new InvalidOperationException(
						"No pause is armed for the requested fault point."
					);
				}

				_pauses.Remove(point);
			}

			state.Release.TrySetResult(true);
		}
		#endregion

		#region ILogFaultHook methods
		/// <inheritdoc/>
		public async ValueTask OnBoundaryAsync(
			LogFaultPoint point,
			CancellationToken cancellationToken
		)
		{
			cancellationToken.ThrowIfCancellationRequested();

			Exception? failure = null;
			PauseState? pause = null;
			lock(_gate)
			{
				if(_failures.TryGetValue(point, out failure))
					_failures.Remove(point);

				_pauses.TryGetValue(point, out pause);
			}

			if(failure != null)
				throw failure;

			if(pause != null && pause.TryTake())
			{
				pause.Reached.TrySetResult(true);
				using(cancellationToken.Register(() => pause.Release.TrySetCanceled(cancellationToken)))
				{
					await pause.Release.Task.ConfigureAwait(false);
				}
			}
		}
		#endregion

		#region nested types
		private sealed class PauseState
		{
			#region constructors
			public PauseState()
			{
				Reached = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				Release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				_taken = 0;
			}
			#endregion

			#region fields
			public readonly TaskCompletionSource<bool> Reached;
			public readonly TaskCompletionSource<bool> Release;
			private int _taken;
			#endregion

			#region methods
			public bool TryTake()
			{
				return Interlocked.CompareExchange(ref _taken, 1, 0) == 0;
			}
			#endregion
		}
		#endregion
	}
}
