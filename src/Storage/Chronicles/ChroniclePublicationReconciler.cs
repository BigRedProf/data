using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Publishes Drafts with stable request IDs and reconciles unknown outcomes.
	/// </summary>
	internal sealed class ChroniclePublicationReconciler
	{
		#region fields
		private readonly ILog _log;
		private readonly IPiedPiper _piedPiper;
		private readonly TextTrail _requestStoryId;
		private readonly Dictionary<Guid, ChronicleBookmark> _committedRequests;
		private readonly SemaphoreSlim _publishGate;
		private Chronicle? _writer;
		private Guid? _pendingRequestId;
		private bool _paused;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a reconciler bound to one Chronicle log.
		/// </summary>
		/// <param name="log">The Chronicle log. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <param name="requestStoryId">The Story that carries request envelopes. Must not be null.</param>
		public ChroniclePublicationReconciler(
			ILog log,
			IPiedPiper piedPiper,
			TextTrail requestStoryId
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));
			if(requestStoryId == null)
				throw new ArgumentNullException(nameof(requestStoryId));

			_log = log;
			_piedPiper = piedPiper;
			_requestStoryId = requestStoryId;
			_committedRequests = new Dictionary<Guid, ChronicleBookmark>();
			_publishGate = new SemaphoreSlim(1, 1);
			_writer = null;
			_pendingRequestId = null;
			_paused = false;
			ChronicleHistory.EnsurePackRats(piedPiper);
		}
		#endregion

		#region properties
		/// <summary>
		/// True when dependent publication is paused after an unknown outcome.
		/// </summary>
		public bool IsPaused
		{
			get
			{
				return _paused;
			}
		}

		/// <summary>
		/// The request identity whose outcome is unknown, or null.
		/// </summary>
		public Guid? PendingRequestId
		{
			get
			{
				return _pendingRequestId;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Attaches the writer Chronicle used for publication.
		/// </summary>
		/// <param name="writer">The writer Chronicle. Must not be null.</param>
		public void AttachWriter(Chronicle writer)
		{
			if(writer == null)
				throw new ArgumentNullException(nameof(writer));

			_writer = writer;
		}

		/// <summary>
		/// Scribbles the request envelope onto <paramref name="draft"/>.
		/// </summary>
		/// <param name="draft">The Draft. Must not be null.</param>
		/// <param name="requestId">The stable request identity.</param>
		public void ScribbleRequest(
			ChronicleDraft draft,
			Guid requestId
		)
		{
			if(draft == null)
				throw new ArgumentNullException(nameof(draft));

			draft.GetDraftScribe<ChronicleRequestEnvelope>(
				_requestStoryId,
				ChronicleConstants.RequestEnvelopeSchemaId
			).Scribble(new ChronicleRequestEnvelope(requestId));
		}

		/// <summary>
		/// Publishes <paramref name="draft"/> unless publication is paused.
		/// </summary>
		/// <param name="draft">The Draft. Must not be null.</param>
		/// <param name="requestId">The stable request identity.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark.</returns>
		public async ValueTask<ChronicleBookmark> PublishAsync(
			ChronicleDraft draft,
			Guid requestId,
			CancellationToken cancellationToken = default
		)
		{
			if(draft == null)
				throw new ArgumentNullException(nameof(draft));

			await _publishGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if(_paused)
					throw new ChroniclePublicationPausedException();
				if(_writer == null)
					throw new ChronicleWriterRequiredException();

				ChronicleBookmark? existing;
				if(TryGetCommitted(requestId, out existing) && existing != null)
					return existing;

				_pendingRequestId = requestId;
				try
				{
					ChronicleBookmark bookmark = await draft.PublishAsync(
						cancellationToken
					).ConfigureAwait(false);
					_committedRequests[requestId] = bookmark;
					_pendingRequestId = null;
					return bookmark;
				}
				catch(ChronicleUnknownOutcomeException)
				{
					_paused = true;
					throw;
				}
				catch(LogUnknownOutcomeException)
				{
					_paused = true;
					throw;
				}
			}
			finally
			{
				_publishGate.Release();
			}
		}

		/// <summary>
		/// Records the request identity whose publication outcome is unknown.
		/// </summary>
		/// <param name="requestId">The pending request identity.</param>
		public void MarkPending(Guid requestId)
		{
			if(requestId == Guid.Empty)
			{
				throw new ArgumentException(
					"A request identity cannot be empty.",
					nameof(requestId)
				);
			}

			_publishGate.Wait();
			try
			{
				_pendingRequestId = requestId;
				_paused = true;
			}
			finally
			{
				_publishGate.Release();
			}
		}

		/// <summary>
		/// Recovers the committed prefix and reconciles the pending request ID.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The reconciliation result.</returns>
		public async ValueTask<ChronicleReconciliationResult> RecoverAndReconcileAsync(
			CancellationToken cancellationToken = default
		)
		{
			await _publishGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				return await RecoverAndReconcileUnlockedAsync(
					cancellationToken
				).ConfigureAwait(false);
			}
			finally
			{
				_publishGate.Release();
			}
		}

		private async ValueTask<ChronicleReconciliationResult> RecoverAndReconcileUnlockedAsync(
			CancellationToken cancellationToken
		)
		{
			ChronicleHistory.ChronicleReplayResult replay =
				await ChronicleHistory.ReplayCommittedAsync(
					_log,
					_piedPiper,
					cancellationToken
				).ConfigureAwait(false);

			_committedRequests.Clear();
			PackRat<ChronicleRequestEnvelope> packRat =
				_piedPiper.GetPackRat<ChronicleRequestEnvelope>(
					ChronicleConstants.RequestEnvelopeSchemaId
				);
			ChronicleBookmark? pendingBookmark = null;
			bool pendingCommitted = false;
			for(int i = 0; i < replay.Transactions.Count; ++i)
			{
				ChronicleTransaction transaction = replay.Transactions[i];
				long endOffset = replay.EndOffsets[i];
				LogBookmark logBookmark = await _log.Integrity.GetBookmarkAsync(
					endOffset,
					cancellationToken
				).ConfigureAwait(false);
				ChronicleBookmark bookmark = new ChronicleBookmark(
					_log.Definition.LogId,
					logBookmark
				);
				for(int entryIndex = 0; entryIndex < transaction.Entries.Count; ++entryIndex)
				{
					ChronicleEntry entry = transaction.Entries[entryIndex];
					if(entry.StoryId == null || !entry.StoryId.Equals(_requestStoryId))
						continue;

					ChronicleRequestEnvelope envelope = ChronicleBitCodec.UnpackModel(
						packRat,
						entry.Scribble
					);
					_committedRequests[envelope.RequestId] = bookmark;
					if(
						_pendingRequestId.HasValue
						&& envelope.RequestId == _pendingRequestId.Value
					)
					{
						pendingCommitted = true;
						pendingBookmark = bookmark;
					}
				}
			}

			Guid? pending = _pendingRequestId;
			if(pendingCommitted)
				_pendingRequestId = null;

			_paused = false;
			return new ChronicleReconciliationResult(
				pending,
				pendingCommitted,
				pendingBookmark,
				replay.SawPartialTail
			);
		}

		/// <summary>
		/// Returns true when <paramref name="requestId"/> is already committed.
		/// </summary>
		/// <param name="requestId">The request identity.</param>
		/// <param name="bookmark">The committed bookmark when found.</param>
		/// <returns>True when the request is committed.</returns>
		public bool TryGetCommitted(
			Guid requestId,
			out ChronicleBookmark? bookmark
		)
		{
			ChronicleBookmark found;
			if(_committedRequests.TryGetValue(requestId, out found))
			{
				bookmark = found;
				return true;
			}

			bookmark = null;
			return false;
		}

		/// <summary>
		/// Counts committed transactions that carry <paramref name="requestId"/>.
		/// </summary>
		/// <param name="requestId">The request identity.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The occurrence count.</returns>
		public async ValueTask<int> CountCommittedOccurrencesAsync(
			Guid requestId,
			CancellationToken cancellationToken = default
		)
		{
			ChronicleHistory.ChronicleReplayResult replay =
				await ChronicleHistory.ReplayCommittedAsync(
					_log,
					_piedPiper,
					cancellationToken
				).ConfigureAwait(false);
			PackRat<ChronicleRequestEnvelope> packRat =
				_piedPiper.GetPackRat<ChronicleRequestEnvelope>(
					ChronicleConstants.RequestEnvelopeSchemaId
				);
			int count = 0;
			for(int i = 0; i < replay.Transactions.Count; ++i)
			{
				ChronicleTransaction transaction = replay.Transactions[i];
				for(int entryIndex = 0; entryIndex < transaction.Entries.Count; ++entryIndex)
				{
					ChronicleEntry entry = transaction.Entries[entryIndex];
					if(entry.StoryId == null || !entry.StoryId.Equals(_requestStoryId))
						continue;

					ChronicleRequestEnvelope envelope = ChronicleBitCodec.UnpackModel(
						packRat,
						entry.Scribble
					);
					if(envelope.RequestId == requestId)
						count++;
				}
			}

			return count;
		}
		#endregion
	}

	/// <summary>
	/// Result of reconciling a pending request against the committed prefix.
	/// </summary>
	internal sealed class ChronicleReconciliationResult
	{
		#region constructors
		/// <summary>
		/// Creates a reconciliation result.
		/// </summary>
		/// <param name="requestId">The pending request identity, or null.</param>
		/// <param name="committed">True when the request survived in committed history.</param>
		/// <param name="bookmark">The committed bookmark when the request survived.</param>
		/// <param name="sawPartialTail">True when a partial tail was ignored.</param>
		public ChronicleReconciliationResult(
			Guid? requestId,
			bool committed,
			ChronicleBookmark? bookmark,
			bool sawPartialTail
		)
		{
			RequestId = requestId;
			Committed = committed;
			Bookmark = bookmark;
			SawPartialTail = sawPartialTail;
		}
		#endregion

		#region properties
		/// <summary>
		/// The pending request identity, or null.
		/// </summary>
		public Guid? RequestId
		{
			get;
		}

		/// <summary>
		/// True when the request survived in committed history.
		/// </summary>
		public bool Committed
		{
			get;
		}

		/// <summary>
		/// The committed bookmark when the request survived.
		/// </summary>
		public ChronicleBookmark? Bookmark
		{
			get;
		}

		/// <summary>
		/// True when a partial tail was ignored.
		/// </summary>
		public bool SawPartialTail
		{
			get;
		}
		#endregion
	}
}
