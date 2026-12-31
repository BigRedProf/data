using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Virtual constituent Storyteller that scans complete Chronicle transactions.
	/// </summary>
	/// <typeparam name="T">The model type.</typeparam>
	internal sealed class ChronicleVirtualStoryteller<T> : IStoryteller<T>
	{
		#region fields
		private readonly Chronicle _chronicle;
		private readonly TextTrail _storyId;
		private readonly PackRat<T> _packRat;
		private readonly Guid _schemaId;
		private readonly ChronicleTransactionReader _transactionReader;
		private readonly Queue<Code> _pendingScribbles;
		private readonly List<Code> _deliveredScribbles;
		private readonly Guid _logicalLogId;
		private long _bitOffset;
		private bool _hasCachedModel;
		private T _cachedModel;
		private int _cachedBitCount;
		private ChronicleSchemaMismatchException? _fault;
		private bool _disposed;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a virtual Storyteller at the start of the constituent Story.
		/// </summary>
		/// <param name="chronicle">The Chronicle. Must not be null.</param>
		/// <param name="storyId">The constituent Story identifier. Must not be null.</param>
		/// <param name="packRat">The resolved PackRat. Must not be null.</param>
		/// <param name="schemaId">The schema the caller brought.</param>
		public ChronicleVirtualStoryteller(
			Chronicle chronicle,
			TextTrail storyId,
			PackRat<T> packRat,
			Guid schemaId,
			ChronicleTransactionReader transactionReader
		)
		{
			if(chronicle == null)
				throw new ArgumentNullException(nameof(chronicle));
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));
			if(transactionReader == null)
				throw new ArgumentNullException(nameof(transactionReader));
			_chronicle = chronicle;
			_storyId = storyId;
			_packRat = packRat;
			_schemaId = schemaId;
			_transactionReader = transactionReader;
			_pendingScribbles = new Queue<Code>();
			_deliveredScribbles = new List<Code>();
			_logicalLogId = ChronicleIdentity.DeriveConstituentLogId(
				chronicle.ChronicleLogId,
				storyId,
				chronicle.PiedPiper
			);
			_bitOffset = 0;
			_hasCachedModel = false;
			_cachedModel = default!;
			_cachedBitCount = 0;
			_fault = null;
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

			bool found = await TryCacheNextAsync(
				false,
				cancellationToken
			).ConfigureAwait(false);
			return found;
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

				bool found = await TryCacheNextAsync(
					true,
					cancellationToken
				).ConfigureAwait(false);
				if(found)
					return DeliverCached();
			}
		}

		/// <inheritdoc/>
		public ValueTask<LogBookmark> GetBookmarkAsync(
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();
			cancellationToken.ThrowIfCancellationRequested();

			Code prefix = ConcatenateDeliveredPrefix();
			Multihash checksum = ComputeChecksum(prefix);
			LogBookmark bookmark = new LogBookmark(_logicalLogId, _bitOffset, checksum);
			return new ValueTask<LogBookmark>(bookmark);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			if(_disposed)
				return;

			_disposed = true;
			await _transactionReader.DisposeAsync().ConfigureAwait(false);
		}
		#endregion

		#region private methods
		private async ValueTask<bool> TryCacheNextAsync(
			bool waitForTransaction,
			CancellationToken cancellationToken
		)
		{
			if(_fault != null)
				throw _fault;

			while(_pendingScribbles.Count == 0)
			{
				bool available = await _transactionReader.HasTransactionAsync(
					cancellationToken
				).ConfigureAwait(false);
				if(!available)
				{
					if(!waitForTransaction)
						return false;

					ChronicleCommittedTransaction waited = await _transactionReader.ReadAsync(
						cancellationToken
					).ConfigureAwait(false);
					EnqueueMatching(waited.Transaction);
					continue;
				}

				ChronicleCommittedTransaction committed = await _transactionReader.ReadAsync(
					cancellationToken
				).ConfigureAwait(false);
				EnqueueMatching(committed.Transaction);
			}

			Code scribble = _pendingScribbles.Peek();
			T model = ChronicleBitCodec.UnpackModel(_packRat, scribble);
			_cachedModel = model;
			_cachedBitCount = scribble.Length;
			_hasCachedModel = true;
			return true;
		}

		private void EnqueueMatching(ChronicleTransaction transaction)
		{
			// The Story may have been defined after this Storyteller opened; the reader's own
			// token table has caught up to exactly this transaction by now. Check unconditionally,
			// not only when this transaction also carried a matching scribble, so a definition
			// replaying alone (no scribble yet) still raises the mismatch immediately. Check
			// before enqueueing anything from this transaction: a mismatched definition sharing
			// a transaction with a scribble must not let that scribble reach the queue, where a
			// caller that retries after catching the exception would decode it with the wrong
			// PackRat instead of seeing the mismatch again. Latch the fault so the retry rethrows
			// it directly rather than consuming the already-exhausted transaction stream.
			try
			{
				_transactionReader.Tokens.RequireSchema(_storyId, _schemaId);
			}
			catch(ChronicleSchemaMismatchException fault)
			{
				_fault = fault;
				throw;
			}

			for(int i = 0; i < transaction.Entries.Count; ++i)
			{
				ChronicleEntry entry = transaction.Entries[i];
				if(entry.StoryId != null && entry.StoryId.Equals(_storyId))
					_pendingScribbles.Enqueue(entry.Scribble);
			}
		}

		private T DeliverCached()
		{
			T model = _cachedModel;
			int bitCount = _cachedBitCount;
			Code scribble = _pendingScribbles.Dequeue();
			_deliveredScribbles.Add(scribble);
			_bitOffset = checked(_bitOffset + bitCount);
			_hasCachedModel = false;
			_cachedModel = default!;
			_cachedBitCount = 0;
			return model;
		}

		private Code ConcatenateDeliveredPrefix()
		{
			if(_deliveredScribbles.Count == 0)
				return new Code(0);

			Code[] parts = _deliveredScribbles.ToArray();
			return ChronicleBitCodec.Concatenate(parts);
		}

		// Constituent Story bookmarks follow the Chronicle's integrity version, so a
		// Story's bookmark means the same thing as the Chronicle Log it is virtual over.
		private Multihash ComputeChecksum(Code prefix)
		{
			if(_chronicle.Log.Definition.IntegrityVersion == LogIntegrityProfile.HistoryTreeVersion)
			{
				HistoryTree tree = new HistoryTree();
				tree.Append(prefix);
				return tree.GetChecksum();
			}

			return LogIntegrityProfile.ComputeBookmarkChecksum(prefix);
		}

		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(ChronicleVirtualStoryteller<T>));
		}
		#endregion
	}
}
