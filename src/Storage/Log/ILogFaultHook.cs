using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A controllable seam at append and read boundaries.
	/// </summary>
	/// <remarks>
	/// Implementations may complete immediately, wait until a rehearsal releases them, or throw
	/// to inject a failure. They must not require wall-clock sleeps.
	/// </remarks>
	internal interface ILogFaultHook
	{
		#region methods
		/// <summary>
		/// Observes a named boundary.
		/// </summary>
		/// <param name="point">The boundary being crossed.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A task that completes when the boundary may proceed.</returns>
		ValueTask OnBoundaryAsync(
			LogFaultPoint point,
			CancellationToken cancellationToken
		);
		#endregion
	}
}
