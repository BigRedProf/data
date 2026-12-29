using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Log
{
	/// <summary>
	/// An independent reader cursor.
	/// </summary>
	internal sealed class LogReader : ILogReader
	{
		#region fields
		private readonly ILogReplica _replica;
		private long _bitOffset;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a reader at the supplied committed offset.
		/// </summary>
		/// <param name="replica">The replica handle. Must not be null.</param>
		/// <param name="bitOffset">The starting offset.</param>
		public LogReader(
			ILogReplica replica,
			long bitOffset
		)
		{
			if(replica == null)
				throw new ArgumentNullException(nameof(replica));
			_replica = replica;
			_bitOffset = bitOffset;
			_disposed = false;
		}
		#endregion

		#region properties
		/// <inheritdoc/>
		public long BitOffset
		{
			get
			{
				return _bitOffset;
			}
		}
		#endregion

		#region methods
		/// <inheritdoc/>
		public async ValueTask<Code> ReadAvailableAsync(
			int maxBitCount,
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();

			if(maxBitCount <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(maxBitCount),
					"The read maximum must be positive."
				);
			}

			long committedBitLength = await _replica.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(_bitOffset > committedBitLength)
			{
				throw new LogReplicaDivergedException(
					"The reader offset is past the committed length."
				);
			}

			long available = committedBitLength - _bitOffset;
			if(available == 0)
				return new Code(0);

			int bitCount = available > maxBitCount ? maxBitCount : (int)available;
			Code bits = await _replica.ReadExactlyAsync(
				_bitOffset,
				bitCount,
				cancellationToken
			).ConfigureAwait(false);
			_bitOffset = LogSegmentMath.AddBitCount(_bitOffset, bits.Length);
			return bits;
		}

		/// <inheritdoc/>
		public async ValueTask WaitForContentAsync(
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();

			await _replica.WaitForContentAsync(_bitOffset, cancellationToken).ConfigureAwait(false);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return default;
		}
		#endregion

		#region private methods
		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(LogReader));
		}
		#endregion
	}
}
