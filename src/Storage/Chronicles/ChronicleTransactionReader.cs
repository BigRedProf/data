using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Forward-only cursor that yields whole committed Chronicle transactions.
	/// Partial transactions are never exposed.
	/// </summary>
	internal sealed class ChronicleTransactionReader : IAsyncDisposable
	{
		#region fields
		private readonly Chronicle _chronicle;
		private readonly IStoryteller<ChronicleTransaction> _storyteller;
		private readonly ChronicleTokenTable _tokens;
		private readonly PackRat<ChronicleStoryDefinition> _definitionPackRat;
		private int _transactionIndex;
		private bool _disposed;
		#endregion

		#region constructors
		private ChronicleTransactionReader(
			Chronicle chronicle,
			IStoryteller<ChronicleTransaction> storyteller
		)
		{
			_chronicle = chronicle;
			_storyteller = storyteller;
			_tokens = new ChronicleTokenTable();
			_definitionPackRat = chronicle.PiedPiper.GetPackRat<ChronicleStoryDefinition>(
				ChronicleConstants.StoryDefinitionSchemaId
			);
			_transactionIndex = 0;
			_disposed = false;
		}
		#endregion

		#region functions
		/// <summary>
		/// Opens a reader at the start of the Chronicle history.
		/// </summary>
		/// <param name="chronicle">The Chronicle. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A transaction reader.</returns>
		public static async ValueTask<ChronicleTransactionReader> OpenAsync(
			Chronicle chronicle,
			CancellationToken cancellationToken = default
		)
		{
			if(chronicle == null)
				throw new ArgumentNullException(nameof(chronicle));

			IStoryteller<ChronicleTransaction> storyteller =
				await chronicle.Story.GetStorytellerAsync<ChronicleTransaction>(
					ChronicleConstants.TransactionSchemaId,
					0,
					cancellationToken
				).ConfigureAwait(false);
			return new ChronicleTransactionReader(chronicle, storyteller);
		}
		#endregion

		#region properties
		/// <summary>
		/// The exclusive Chronicle bit offset after the last delivered transaction.
		/// </summary>
		public long BitOffset
		{
			get
			{
				return _storyteller.BitOffset;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns true when a complete transaction is already committed.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>True when <see cref="ReadAsync"/> can deliver immediately.</returns>
		public ValueTask<bool> HasTransactionAsync(
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();
			return _storyteller.HasScribbleForMeAsync(cancellationToken);
		}

		/// <summary>
		/// Returns the next complete transaction, waiting when the tail is partial.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed transaction and its bookmark.</returns>
		public async ValueTask<ChronicleCommittedTransaction> ReadAsync(
			CancellationToken cancellationToken = default
		)
		{
			ThrowIfDisposed();
			long startOffset = _storyteller.BitOffset;
			ChronicleTransaction raw = await _storyteller.TellAsync(
				cancellationToken
			).ConfigureAwait(false);
			ChronicleTransaction resolved = ChronicleHistory.ApplyTransaction(
				raw,
				_tokens,
				_definitionPackRat,
				_transactionIndex == 0
			);
			_transactionIndex++;

			long endOffset = _storyteller.BitOffset;
			LogBookmark logBookmark = await _chronicle.Log.Integrity.GetBookmarkAsync(
				endOffset,
				cancellationToken
			).ConfigureAwait(false);
			ChronicleBookmark bookmark = new ChronicleBookmark(
				_chronicle.ChronicleLogId,
				logBookmark
			);
			return new ChronicleCommittedTransaction(
				resolved,
				bookmark,
				startOffset,
				endOffset
			);
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			if(_disposed)
				return;

			_disposed = true;
			await _storyteller.DisposeAsync().ConfigureAwait(false);
		}
		#endregion

		#region private methods
		private void ThrowIfDisposed()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(ChronicleTransactionReader));
		}
		#endregion
	}
}
