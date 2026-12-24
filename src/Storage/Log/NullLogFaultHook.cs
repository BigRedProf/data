using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// A fault hook that never pauses or fails.
	/// </summary>
	internal sealed class NullLogFaultHook : ILogFaultHook
	{
		#region static fields
		/// <summary>
		/// The shared no-op hook.
		/// </summary>
		public static readonly NullLogFaultHook Instance = new NullLogFaultHook();
		#endregion

		#region constructors
		private NullLogFaultHook()
		{
		}
		#endregion

		#region ILogFaultHook methods
		/// <inheritdoc/>
		public ValueTask OnBoundaryAsync(
			LogFaultPoint point,
			CancellationToken cancellationToken
		)
		{
			cancellationToken.ThrowIfCancellationRequested();
			return default;
		}
		#endregion
	}
}
