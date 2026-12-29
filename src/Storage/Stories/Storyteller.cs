using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Stories
{
	/// <summary>
	/// A forward-only Story cursor that owns an independent log reader.
	/// </summary>
	/// <typeparam name="T">The model type.</typeparam>
	internal sealed class Storyteller<T> : IStoryteller<T>
	{
		#region constants
		private const int ReadChunkBits = 4096;
		#endregion

		#region fields
		private readonly ILog _log;
		private readonly ILogReader _reader;
		private readonly PackRat<T> _packRat;
		private readonly StoryBitBuffer _buffer;
		private long _bitOffset;
		private bool _hasCachedModel;
		private T _cachedModel;
		private int _cachedBitCount;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a Storyteller at a delivered offset.
		/// </summary>
		/// <param name="log">The Story's log handle. Must not be null.</param>
		/// <param name="reader">The owned reader. Must not be null.</param>
		/// <param name="packRat">The resolved PackRat. Must not be null.</param>
		/// <param name="bitOffset">The starting delivered offset.</param>
		public Storyteller(
			ILog log,
			ILogReader reader,
			PackRat<T> packRat,
			long bitOffset
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(reader == null)
				throw new ArgumentNullException(nameof(reader));
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));
			_log = log;
			_reader = reader;
			_packRat = packRat;
			_buffer = new StoryBitBuffer();
			_bitOffset = bitOffset;
			_hasCachedModel = false;
			_cachedModel = default!;
			_cachedBitCount = 0;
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

		#region IStoryteller methods
		/// <inheritdoc/>
		public async ValueTask<bool> HasScribbleForMeAsync(
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();
			cancellationToken.ThrowIfCancellationRequested();

			if(_hasCachedModel)
				return true;

			DecodeAttempt attempt = await DecodeAvailableAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(attempt.IsComplete)
			{
				Cache(attempt);
				return true;
			}

			return false;
		}

		/// <inheritdoc/>
		public async ValueTask<T> TellAsync(CancellationToken cancellationToken = default)
		{
			ThrowIfDisposed();

			while(true)
			{
				cancellationToken.ThrowIfCancellationRequested();

				if(_hasCachedModel)
					return DeliverCached();

				DecodeAttempt attempt = await DecodeAvailableAsync(
					cancellationToken
				).ConfigureAwait(false);
				if(attempt.IsComplete)
				{
					Cache(attempt);
					return DeliverCached();
				}

				await _reader.WaitForContentAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		/// <inheritdoc/>
		public ValueTask<LogBookmark> GetBookmarkAsync(
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();
			return _log.Integrity.GetBookmarkAsync(_bitOffset, cancellationToken);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			if(_disposed)
				return;

			_disposed = true;
			await _reader.DisposeAsync().ConfigureAwait(false);
		}
		#endregion

		#region private methods
		private async ValueTask<DecodeAttempt> DecodeAvailableAsync(
			CancellationToken cancellationToken
		)
		{
			int chunkSize = ReadChunkBits;
			while(true)
			{
				if(_buffer.Length > 0)
				{
					DecodeAttempt attempt = TryDecode();
					if(attempt.IsComplete)
						return attempt;
				}

				int remainingCapacity = Code.MaxLength - _buffer.Length;
				if(remainingCapacity <= 0)
					return DecodeAttempt.Incomplete();

				int requestBits = chunkSize;
				if(requestBits > remainingCapacity)
					requestBits = remainingCapacity;

				Code bits = await _reader.ReadAvailableAsync(
					requestBits,
					cancellationToken
				).ConfigureAwait(false);
				if(bits.Length == 0)
					return DecodeAttempt.Incomplete();

				_buffer.Append(bits);

				if(bits.Length < requestBits)
				{
					DecodeAttempt tailAttempt = TryDecode();
					if(tailAttempt.IsComplete)
						return tailAttempt;

					return DecodeAttempt.Incomplete();
				}

				chunkSize = DoubleChunkSize(chunkSize);
			}
		}

		private DecodeAttempt TryDecode()
		{
			StoryBoundedBitReader bitReader = new StoryBoundedBitReader(_buffer);
			try
			{
				T model = _packRat.UnpackModel(bitReader);
				long consumed = bitReader.Position;
				if(consumed <= 0)
					throw new StoryZeroProgressException();
				if(consumed > int.MaxValue)
				{
					throw new InvalidOperationException(
						"A decoded scribble exceeded the in-memory Code length."
					);
				}

				return DecodeAttempt.Complete(model, (int)consumed);
			}
			catch(EndOfStreamException)
			{
				return DecodeAttempt.Incomplete();
			}
			catch(InvalidOperationException exception)
			{
				if(IsTruncatedInput(exception))
					return DecodeAttempt.Incomplete();

				throw;
			}
			finally
			{
				bitReader.Dispose();
			}
		}

		private void Cache(DecodeAttempt attempt)
		{
			_cachedModel = attempt.Model;
			_cachedBitCount = attempt.BitCount;
			_hasCachedModel = true;
		}

		private T DeliverCached()
		{
			T model = _cachedModel;
			int bitCount = _cachedBitCount;
			_buffer.DropPrefix(bitCount);
			_bitOffset = checked(_bitOffset + bitCount);
			_hasCachedModel = false;
			_cachedModel = default!;
			_cachedBitCount = 0;
			return model;
		}

		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(Storyteller<T>));
		}

		private static int DoubleChunkSize(int chunkSize)
		{
			long doubled = (long)chunkSize * 2L;
			if(doubled > Code.MaxLength)
				return Code.MaxLength;

			return (int)doubled;
		}

		private static bool IsTruncatedInput(Exception exception)
		{
			Exception? current = exception;
			while(current != null)
			{
				if(current is EndOfStreamException)
					return true;

				current = current.InnerException;
			}

			return false;
		}
		#endregion

		#region nested types
		private readonly struct DecodeAttempt
		{
			#region constructors
			private DecodeAttempt(
				bool isComplete,
				T model,
				int bitCount
			)
			{
				IsComplete = isComplete;
				Model = model;
				BitCount = bitCount;
			}
			#endregion

			#region properties
			public bool IsComplete
			{
				get;
			}

			public T Model
			{
				get;
			}

			public int BitCount
			{
				get;
			}
			#endregion

			#region functions
			public static DecodeAttempt Complete(
				T model,
				int bitCount
			)
			{
				return new DecodeAttempt(true, model, bitCount);
			}

			public static DecodeAttempt Incomplete()
			{
				return new DecodeAttempt(false, default!, 0);
			}
			#endregion
		}
		#endregion
	}
}
