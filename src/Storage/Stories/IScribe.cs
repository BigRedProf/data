using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// Packs one model at a time onto a borrowed log writer.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	/// <typeparam name="T">The model type.</typeparam>
	[Experimental("BRPSTORAGE001")]
	public interface IScribe<T>
	{
		#region methods
		/// <summary>
		/// Packs <paramref name="model"/> and appends it at the writer's admitted tail.
		/// </summary>
		/// <param name="model">The model to scribble.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive end bit offset of this append.</returns>
		ValueTask<long> ScribbleAsync(
			T model,
			CancellationToken cancellationToken = default
		);

		/// <summary>
		/// Packs <paramref name="model"/> and appends it only when the reserved tail equals
		/// <paramref name="expectedBitOffset"/>.
		/// </summary>
		/// <param name="expectedBitOffset">The offset the caller evaluated. Must be nonnegative.</param>
		/// <param name="model">The model to scribble.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The exclusive end bit offset of this append.</returns>
		ValueTask<long> ScribbleAsync(
			long expectedBitOffset,
			T model,
			CancellationToken cancellationToken = default
		);
		#endregion
	}
}
