using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// A collection of Stories under a single authoritative chronology.
	/// C1 covers Genesis, tokens, Drafts, publication and virtual readers.
	/// </summary>
	internal sealed class Chronicle : IAsyncDisposable
	{
		#region fields
		private readonly object _gate;
		private readonly ILog _log;
		private readonly IPiedPiper _piedPiper;
		private readonly Story _story;
		private readonly SemaphoreSlim _publishGate;
		private readonly List<long> _transactionEndOffsets;
		private ChronicleTokenTable _tokens;
		private MediaClaimLedger _mediaLedger;
		private VaultStore? _mediaVault;
		private MediaPendingWork? _pendingWork;
		private ILogWriter? _writer;
		private IScribe<ChronicleTransaction>? _scribe;
		private long _committedBitOffset;
		private bool _ownsWriter;
		private volatile bool _faulted;
		private volatile bool _disposed;
		#endregion

		#region constructors
		private Chronicle(
			ILog log,
			IPiedPiper piedPiper,
			ChronicleTokenTable tokens,
			IReadOnlyList<long> transactionEndOffsets,
			long committedBitOffset
		)
		{
			_gate = new object();
			_log = log;
			_piedPiper = piedPiper;
			_story = new Story(log, piedPiper);
			_publishGate = new SemaphoreSlim(1, 1);
			_transactionEndOffsets = new List<long>();
			for(int i = 0; i < transactionEndOffsets.Count; ++i)
				_transactionEndOffsets.Add(transactionEndOffsets[i]);
			_tokens = tokens;
			_mediaLedger = new MediaClaimLedger();
			_mediaVault = null;
			_pendingWork = null;
			_committedBitOffset = committedBitOffset;
			_ownsWriter = false;
			_faulted = false;
			_disposed = false;
		}
		#endregion

		#region properties
		/// <summary>
		/// The underlying Chronicle Log identity.
		/// </summary>
		public Guid ChronicleLogId
		{
			get
			{
				return _log.Definition.LogId;
			}
		}

		/// <summary>
		/// The borrowed log handle.
		/// </summary>
		internal ILog Log
		{
			get
			{
				return _log;
			}
		}

		/// <summary>
		/// The Chronicle Story over the underlying log.
		/// </summary>
		internal Story Story
		{
			get
			{
				return _story;
			}
		}

		/// <summary>
		/// The borrowed PiedPiper.
		/// </summary>
		internal IPiedPiper PiedPiper
		{
			get
			{
				return _piedPiper;
			}
		}
		#endregion

		#region functions
		/// <summary>
		/// Creates a Chronicle by committing the Genesis Transaction durably.
		/// </summary>
		/// <param name="log">The empty Chronicle log. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <param name="writerToken">The writer token. Must not be null.</param>
		/// <param name="mediaResourceHistoryToken">The token for MediaResourceHistory. Must not be null.</param>
		/// <param name="initialDefinitions">Optional application definitions after MediaResourceHistory.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A Chronicle whose Genesis has committed.</returns>
		public static ValueTask<Chronicle> CreateAsync(
			ILog log,
			IPiedPiper piedPiper,
			Code writerToken,
			CancellationToken cancellationToken = default
		)
		{
			return CreateAsync(
				log,
				piedPiper,
				writerToken,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				null,
				cancellationToken
			);
		}

		/// <summary>
		/// Creates a Chronicle by committing the Genesis Transaction durably.
		/// </summary>
		/// <param name="log">The empty Chronicle log. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <param name="writerToken">The writer token. Must not be null.</param>
		/// <param name="mediaResourceHistoryToken">The token for MediaResourceHistory. Must not be null.</param>
		/// <param name="initialDefinitions">Optional application definitions after MediaResourceHistory.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A Chronicle whose Genesis has committed.</returns>
		public static async ValueTask<Chronicle> CreateAsync(
			ILog log,
			IPiedPiper piedPiper,
			Code writerToken,
			Code mediaResourceHistoryToken,
			IReadOnlyList<ChronicleStoryDefinition>? initialDefinitions,
			CancellationToken cancellationToken = default
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));
			if(mediaResourceHistoryToken == null)
				throw new ArgumentNullException(nameof(mediaResourceHistoryToken));

			ChronicleHistory.EnsurePackRats(piedPiper);

			long committedBitLength = await log.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(committedBitLength != 0)
			{
				throw new InvalidOperationException(
					"A Chronicle can be created only on an empty log."
				);
			}

			ChronicleTokenTable genesisTokens = new ChronicleTokenTable();
			List<ChronicleEntry> genesisEntries = new List<ChronicleEntry>();
			PackRat<ChronicleStoryDefinition> definitionPackRat =
				piedPiper.GetPackRat<ChronicleStoryDefinition>(
					ChronicleConstants.StoryDefinitionSchemaId
				);

			ChronicleStoryDefinition mediaDefinition = new ChronicleStoryDefinition(
				ChronicleConstants.MediaResourceHistoryId,
				mediaResourceHistoryToken,
				new AttributeFriendlyGuid(ChronicleConstants.MediaResourceRecordSchemaId)
			);
			genesisTokens.DefineToken(
				mediaResourceHistoryToken,
				ChronicleConstants.MediaResourceHistoryId,
				mediaDefinition.SchemaId
			);
			genesisEntries.Add(
				CreateDefinitionEntry(definitionPackRat, mediaDefinition)
			);

			if(initialDefinitions != null)
			{
				for(int i = 0; i < initialDefinitions.Count; ++i)
				{
					ChronicleStoryDefinition definition = initialDefinitions[i];
					if(definition == null)
					{
						throw new ArgumentNullException(
							nameof(initialDefinitions),
							"Initial definitions cannot contain null entries."
						);
					}

					genesisTokens.DefineToken(definition.Token, definition.StoryId, definition.SchemaId);
					genesisEntries.Add(
						CreateDefinitionEntry(definitionPackRat, definition)
					);
				}
			}

			ChronicleTransaction genesis = new ChronicleTransaction(genesisEntries);
			ILogWriter writer = await log.OpenWriterAsync(
				writerToken,
				cancellationToken
			).ConfigureAwait(false);
			try
			{
				Story story = new Story(log, piedPiper);
				IScribe<ChronicleTransaction> scribe = story.GetScribe<ChronicleTransaction>(
					writer,
					ChronicleConstants.TransactionSchemaId
				);
				long endOffset = await scribe.ScribbleAsync(
					0,
					genesis,
					cancellationToken
				).ConfigureAwait(false);

				Chronicle chronicle = new Chronicle(
					log,
					piedPiper,
					genesisTokens,
					new long[] { endOffset },
					endOffset
				);
				chronicle.AttachWriter(writer, scribe);
				chronicle.ReplaceMediaLedger(new MediaClaimLedger());
				return chronicle;
			}
			catch
			{
				await writer.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Opens a reader Chronicle. Waits until Genesis is complete, then replays
		/// committed transactions starting from only the universal StoryDefinitions binding.
		/// </summary>
		/// <param name="log">The Chronicle log. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A reader Chronicle.</returns>
		public static async ValueTask<Chronicle> OpenAsync(
			ILog log,
			IPiedPiper piedPiper,
			CancellationToken cancellationToken = default
		)
		{
			if(log == null)
				throw new ArgumentNullException(nameof(log));
			if(piedPiper == null)
				throw new ArgumentNullException(nameof(piedPiper));

			ChronicleHistory.EnsurePackRats(piedPiper);
			ChronicleHistory.ChronicleReplayResult replay = await WaitForGenesisAsync(
				log,
				piedPiper,
				cancellationToken
			).ConfigureAwait(false);

			long committedOffset = 0;
			if(replay.EndOffsets.Count > 0)
				committedOffset = replay.EndOffsets[replay.EndOffsets.Count - 1];

			Chronicle chronicle = new Chronicle(
				log,
				piedPiper,
				replay.Tokens,
				replay.EndOffsets,
				committedOffset
			);
			chronicle.ReplaceMediaLedger(
				MediaClaimLedger.Replay(replay.Transactions, piedPiper)
			);
			return chronicle;
		}

		/// <summary>
		/// Opens a Chronicle and acquires writer authority.
		/// </summary>
		/// <param name="log">The Chronicle log. Must not be null.</param>
		/// <param name="piedPiper">The PiedPiper. Must not be null.</param>
		/// <param name="writerToken">The writer token. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A writer Chronicle.</returns>
		public static async ValueTask<Chronicle> OpenWriterAsync(
			ILog log,
			IPiedPiper piedPiper,
			Code writerToken,
			CancellationToken cancellationToken = default
		)
		{
			if(writerToken == null)
				throw new ArgumentNullException(nameof(writerToken));

			Chronicle chronicle = await OpenAsync(
				log,
				piedPiper,
				cancellationToken
			).ConfigureAwait(false);
			ILogWriter writer = await log.OpenWriterAsync(
				writerToken,
				cancellationToken
			).ConfigureAwait(false);
			try
			{
				// The previous writer may have committed after the replay above. Only once this
				// session holds the grant is the tail settled, so catch up again before writing.
				long committedBitLength = await log.GetCommittedBitLengthAsync(
					cancellationToken
				).ConfigureAwait(false);
				if(committedBitLength != chronicle._committedBitOffset)
				{
					await chronicle.CatchUpCommittedAsync(cancellationToken).ConfigureAwait(false);
					if(committedBitLength != chronicle._committedBitOffset)
					{
						throw new ChronicleHistoryException(
							"This copy ends inside a transaction. Finish copying it before writing."
						);
					}
				}

				IScribe<ChronicleTransaction> scribe =
					chronicle._story.GetScribe<ChronicleTransaction>(
						writer,
						ChronicleConstants.TransactionSchemaId
					);
				chronicle.AttachWriter(writer, scribe);
				return chronicle;
			}
			catch
			{
				await writer.DisposeAsync().ConfigureAwait(false);
				await chronicle.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		private static ChronicleEntry CreateDefinitionEntry(
			PackRat<ChronicleStoryDefinition> definitionPackRat,
			ChronicleStoryDefinition definition
		)
		{
			Code scribble = ChronicleBitCodec.PackModel(definitionPackRat, definition);
			if(scribble.Length == 0)
				throw new ChronicleZeroBitScribbleException();

			return new ChronicleEntry(
				ChronicleConstants.StoryDefinitionsToken,
				ChronicleConstants.StoryDefinitionsId,
				scribble
			);
		}

		private static async ValueTask<ChronicleHistory.ChronicleReplayResult> WaitForGenesisAsync(
			ILog log,
			IPiedPiper piedPiper,
			CancellationToken cancellationToken
		)
		{
			while(true)
			{
				cancellationToken.ThrowIfCancellationRequested();
				ChronicleHistory.ChronicleReplayResult replay =
					await ChronicleHistory.ReplayCommittedAsync(
						log,
						piedPiper,
						cancellationToken
					).ConfigureAwait(false);
				if(replay.Transactions.Count > 0)
					return replay;

				ILogReader reader = await log.OpenReaderAsync(
					replay.CommittedBitLength,
					cancellationToken
				).ConfigureAwait(false);
				try
				{
					await reader.WaitForContentAsync(cancellationToken).ConfigureAwait(false);
				}
				finally
				{
					await reader.DisposeAsync().ConfigureAwait(false);
				}
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Creates a Draft. Takes no lock and reserves no position.
		/// </summary>
		/// <returns>A new Draft.</returns>
		public ChronicleDraft CreateDraft()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(Chronicle));

			return new ChronicleDraft(this);
		}

		/// <summary>
		/// Returns true when <paramref name="storyId"/> currently has a token.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <returns>True when the trail is bound.</returns>
		public bool TryResolveToken(
			TextTrail storyId,
			out Code token
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));

			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				return _tokens.TryGetToken(storyId, out token);
			}
		}

		/// <summary>
		/// Returns the number of installed Story bindings, including StoryDefinitions.
		/// </summary>
		/// <returns>The binding count.</returns>
		public int GetBindingCount()
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				return _tokens.Count;
			}
		}

		/// <summary>
		/// Returns the bookmark at the current complete transaction tail.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The tail bookmark.</returns>
		public async ValueTask<ChronicleBookmark> GetTailBookmarkAsync(
			CancellationToken cancellationToken = default
		)
		{
			await CatchUpCommittedAsync(cancellationToken).ConfigureAwait(false);

			long offset;
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				offset = _committedBitOffset;
			}

			LogBookmark logBookmark = await _log.Integrity.GetBookmarkAsync(
				offset,
				cancellationToken
			).ConfigureAwait(false);
			return new ChronicleBookmark(_log.Definition.LogId, logBookmark);
		}

		/// <summary>
		/// Publishes a one-entry StoryDefinitions transaction that binds a new Story.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="token">The token. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bookmark of the definition transaction.</returns>
		public async ValueTask<ChronicleBookmark> DefineTokenAsync(
			TextTrail storyId,
			Code token,
			CancellationToken cancellationToken = default
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(token == null)
				throw new ArgumentNullException(nameof(token));

			ChronicleDraft draft = CreateDraft();
			draft.DefineToken(storyId, token);
			return await draft.PublishAsync(cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Opens a forward-only reader of whole committed transactions.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A transaction reader.</returns>
		public ValueTask<ChronicleTransactionReader> OpenTransactionReaderAsync(
			CancellationToken cancellationToken = default
		)
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(Chronicle));

			return ChronicleTransactionReader.OpenAsync(this, cancellationToken);
		}

		/// <summary>
		/// Opens a virtual constituent Storyteller.
		/// </summary>
		/// <typeparam name="T">The model type.</typeparam>
		/// <param name="storyId">The constituent Story identifier. Must not be null.</param>
		/// <param name="schemaId">The agreed schema identifier.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A virtual Storyteller.</returns>
		public async ValueTask<IStoryteller<T>> GetStorytellerAsync<T>(
			TextTrail storyId,
			AttributeFriendlyGuid schemaId,
			CancellationToken cancellationToken = default
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			RequireSchema(storyId, schemaId);

			PackRat<T> packRat = _piedPiper.GetPackRat<T>(schemaId);
			if(packRat == null)
			{
				throw new InvalidOperationException(
					"The PiedPiper returned no PackRat for the requested schema."
				);
			}

			ChronicleTransactionReader transactionReader =
				await ChronicleTransactionReader.OpenAsync(
					this,
					cancellationToken
				).ConfigureAwait(false);
			IStoryteller<T> storyteller = new ChronicleVirtualStoryteller<T>(
				this,
				storyId,
				packRat,
				schemaId,
				transactionReader
			);
			return storyteller;
		}

		/// <summary>
		/// Throws when <paramref name="schemaId"/> disagrees with the Story's recorded schema.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="schemaId">The caller's schema identifier.</param>
		internal void RequireSchema(
			TextTrail storyId,
			Guid schemaId
		)
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				_tokens.RequireSchema(storyId, schemaId);
			}
		}

		internal ChronicleTokenTable CloneTokens()
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				return _tokens.Clone();
			}
		}

		/// <summary>
		/// Attaches the Vault and pending-work ledger used to validate Record.
		/// </summary>
		/// <param name="vault">The Vault. Must not be null.</param>
		/// <param name="pendingWork">The pending-work ledger. Must not be null.</param>
		internal void AttachMedia(
			VaultStore vault,
			MediaPendingWork pendingWork
		)
		{
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(pendingWork == null)
				throw new ArgumentNullException(nameof(pendingWork));

			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				_mediaVault = vault;
				_pendingWork = pendingWork;
			}
		}

		/// <summary>
		/// Returns a copy of the current media claim ledger.
		/// </summary>
		/// <returns>The ledger copy.</returns>
		internal MediaClaimLedger GetMediaLedger()
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				return _mediaLedger.Clone();
			}
		}

		internal void ReplaceMediaLedger(MediaClaimLedger ledger)
		{
			if(ledger == null)
				throw new ArgumentNullException(nameof(ledger));

			lock(_gate)
			{
				_mediaLedger = ledger;
			}
		}

		internal bool DraftKnowsStory(
			TextTrail storyId,
			ChronicleDraft draft
		)
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				Code token;
				if(_tokens.TryGetToken(storyId, out token))
					return true;
			}

			return draft.HasPendingDefinition(storyId);
		}

		internal async ValueTask<ChronicleBookmark> PublishDraftAsync(
			ChronicleDraft draft,
			ChronicleBookmark? expectedBookmark,
			CancellationToken cancellationToken
		)
		{
			if(draft == null)
				throw new ArgumentNullException(nameof(draft));

			// Reading a whole video back takes time. Do it before taking a turn, so that one
			// recording never holds up unrelated publications.
			VaultStore? verifiedVault;
			HashSet<Multihash> verifiedContent = VerifyRecordedContent(draft, out verifiedVault);

			await _publishGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				ILogWriter writer;
				IScribe<ChronicleTransaction> scribe;
				long expectedOffset;
				ChronicleTokenTable workingTokens;
				MediaClaimLedger workingMedia;
				VaultStore? mediaVault;
				MediaPendingWork? pendingWork;
				lock(_gate)
				{
					ThrowIfDisposedUnlocked();
					ThrowIfWriterUnavailableUnlocked();
					writer = _writer!;
					scribe = _scribe!;
					expectedOffset = _committedBitOffset;
					workingTokens = _tokens.Clone();
					workingMedia = _mediaLedger.Clone();
					mediaVault = _mediaVault;
					pendingWork = _pendingWork;
				}

				if(expectedBookmark != null)
				{
					await VerifyExpectedBookmarkAsync(
						expectedBookmark,
						expectedOffset,
						cancellationToken
					).ConfigureAwait(false);
				}

				ChronicleTransaction transaction = BuildTransaction(
					draft,
					workingTokens,
					workingMedia,
					mediaVault,
					pendingWork,
					object.ReferenceEquals(mediaVault, verifiedVault)
						? verifiedContent
						: new HashSet<Multihash>()
				);

				long endOffset;
				try
				{
					endOffset = await scribe.ScribbleAsync(
						expectedOffset,
						transaction,
						cancellationToken
					).ConfigureAwait(false);
				}
				catch(LogUnknownOutcomeException exception)
				{
					lock(_gate)
					{
						_faulted = true;
					}

					throw new ChronicleUnknownOutcomeException(
						"The Chronicle append outcome is unknown. Reopen and reconcile before retrying.",
						exception
					);
				}

				lock(_gate)
				{
					_tokens = workingTokens;
					_mediaLedger = workingMedia;
					_committedBitOffset = endOffset;
					_transactionEndOffsets.Add(endOffset);
				}

				LogBookmark logBookmark;
				try
				{
					logBookmark = await _log.Integrity.GetBookmarkAsync(
						endOffset,
						cancellationToken
					).ConfigureAwait(false);
				}
				catch(Exception exception)
				{
					throw new ChronicleUnknownOutcomeException(
						"The Chronicle append committed, but computing its bookmark failed. Reopen and reconcile before retrying.",
						exception
					);
				}

				ChronicleBookmark bookmark = new ChronicleBookmark(
					_log.Definition.LogId,
					logBookmark
				);
				return bookmark;
			}
			finally
			{
				_publishGate.Release();
			}
		}

		internal async ValueTask CatchUpCommittedAsync(CancellationToken cancellationToken)
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				if(_writer != null)
					return;
			}

			ChronicleHistory.ChronicleReplayResult replay =
				await ChronicleHistory.ReplayCommittedAsync(
					_log,
					_piedPiper,
					cancellationToken
				).ConfigureAwait(false);
			if(replay.Transactions.Count == 0)
				return;

			long committedOffset = replay.EndOffsets[replay.EndOffsets.Count - 1];
			MediaClaimLedger mediaLedger = MediaClaimLedger.Replay(
				replay.Transactions,
				_piedPiper
			);
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				_tokens = replay.Tokens;
				_mediaLedger = mediaLedger;
				_committedBitOffset = committedOffset;
				_transactionEndOffsets.Clear();
				for(int i = 0; i < replay.EndOffsets.Count; ++i)
					_transactionEndOffsets.Add(replay.EndOffsets[i]);
			}
		}

		internal bool IsTransactionBoundary(long bitOffset)
		{
			lock(_gate)
			{
				for(int i = 0; i < _transactionEndOffsets.Count; ++i)
				{
					if(_transactionEndOffsets[i] == bitOffset)
						return true;
				}

				return false;
			}
		}
		#endregion

		#region IAsyncDisposable methods
		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			ILogWriter? writer = null;
			lock(_gate)
			{
				if(_disposed)
					return;

				_disposed = true;
				if(_ownsWriter)
					writer = _writer;
				_writer = null;
				_scribe = null;
			}

			if(writer != null)
				await writer.DisposeAsync().ConfigureAwait(false);

			_publishGate.Dispose();
		}
		#endregion

		#region private methods
		private void AttachWriter(
			ILogWriter writer,
			IScribe<ChronicleTransaction> scribe
		)
		{
			_writer = writer;
			_scribe = scribe;
			_ownsWriter = true;
		}

		private ChronicleTransaction BuildTransaction(
			ChronicleDraft draft,
			ChronicleTokenTable workingTokens,
			MediaClaimLedger workingMedia,
			VaultStore? mediaVault,
			MediaPendingWork? pendingWork,
			HashSet<Multihash> verifiedContent
		)
		{
			IReadOnlyList<ChronicleDraftEntry> draftEntries = draft.FreezeAndGetEntries();
			if(draftEntries.Count < 1)
				throw new ChronicleEmptyTransactionException();

			PackRat<ChronicleStoryDefinition> definitionPackRat =
				_piedPiper.GetPackRat<ChronicleStoryDefinition>(
					ChronicleConstants.StoryDefinitionSchemaId
				);
			PackRat<MediaResourceRecord> mediaPackRat =
				_piedPiper.GetPackRat<MediaResourceRecord>(
					ChronicleConstants.MediaResourceRecordSchemaId
				);
			List<ChronicleEntry> entries = new List<ChronicleEntry>(draftEntries.Count);
			for(int i = 0; i < draftEntries.Count; ++i)
			{
				ChronicleDraftEntry draftEntry = draftEntries[i];
				Code token = workingTokens.GetRequiredToken(draftEntry.StoryId);
				if(draftEntry.Scribble.Length == 0)
					throw new ChronicleZeroBitScribbleException();

				if(draftEntry.StoryId.Equals(ChronicleConstants.StoryDefinitionsId))
				{
					ChronicleStoryDefinition definition = ChronicleHistory.UnpackDefinition(
						definitionPackRat,
						draftEntry.Scribble
					);
					workingTokens.DefineToken(
						definition.Token,
						definition.StoryId,
						definition.SchemaId
					);
				}

				if(draftEntry.StoryId.Equals(ChronicleConstants.MediaResourceHistoryId))
				{
					MediaResourceRecord record = ChronicleBitCodec.UnpackModel(
						mediaPackRat,
						draftEntry.Scribble
					);
					ValidateRecordPublication(record, mediaVault, pendingWork, verifiedContent);
					workingMedia.Apply(record);
				}

				ChronicleEntry entry = new ChronicleEntry(
					token,
					draftEntry.StoryId,
					draftEntry.Scribble
				);
				entries.Add(entry);
			}

			return new ChronicleTransaction(entries);
		}

		private HashSet<Multihash> VerifyRecordedContent(
			ChronicleDraft draft,
			out VaultStore? vault
		)
		{
			HashSet<Multihash> verified = new HashSet<Multihash>();
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
				vault = _mediaVault;
			}

			if(vault == null)
				return verified;

			IReadOnlyList<ChronicleDraftEntry> entries = draft.FreezeAndGetEntries();
			PackRat<MediaResourceRecord> mediaPackRat = _piedPiper.GetPackRat<MediaResourceRecord>(
				ChronicleConstants.MediaResourceRecordSchemaId
			);
			for(int i = 0; i < entries.Count; ++i)
			{
				if(!entries[i].StoryId.Equals(ChronicleConstants.MediaResourceHistoryId))
					continue;

				MediaResourceRecord record = ChronicleBitCodec.UnpackModel(
					mediaPackRat,
					entries[i].Scribble
				);
				if(
					record.Kind == MediaLifecycleKind.Record
					&& record.ContentId != null
					&& vault.Exists(record.ContentId)
					&& vault.Verify(record.ContentId)
				)
				{
					verified.Add(record.ContentId);
				}
			}

			return verified;
		}

		private static void ValidateRecordPublication(
			MediaResourceRecord record,
			VaultStore? mediaVault,
			MediaPendingWork? pendingWork,
			HashSet<Multihash> verifiedContent
		)
		{
			if(record.Kind != MediaLifecycleKind.Record)
				return;

			if(pendingWork == null || mediaVault == null)
			{
				throw new ChronicleMediaException(
					"Record requires verified Vault evidence and pending-work coordination."
				);
			}

			MediaPendingDeposit deposit;
			if(!pendingWork.TryGetVerified(record.ResourceId, out deposit))
			{
				throw new ChronicleMediaException(
					"Record begins a preservation claim only after Vault deposit and verification."
				);
			}

			if(
				record.ContentId == null
				|| !deposit.ContentId.Equals(record.ContentId)
				|| deposit.BitLength != record.BitLength
			)
			{
				throw new ChronicleMediaException(
					"Record content identity does not match verified pending work."
				);
			}

			if(!mediaVault.Exists(record.ContentId) || !verifiedContent.Contains(record.ContentId))
			{
				throw new ChronicleMediaException(
					"Record requires the verified Code to be present in the Vault."
				);
			}
		}

		private async ValueTask VerifyExpectedBookmarkAsync(
			ChronicleBookmark expectedBookmark,
			long currentTailOffset,
			CancellationToken cancellationToken
		)
		{
			if(expectedBookmark.ChronicleLogId != _log.Definition.LogId)
			{
				throw new ChronicleInvalidBookmarkException(
					"The bookmark belongs to a different Chronicle history."
				);
			}

			if(expectedBookmark.LogBookmark.LogId != _log.Definition.LogId)
			{
				throw new ChronicleInvalidBookmarkException(
					"The bookmark belongs to a different Chronicle history."
				);
			}

			long committedBitLength = await _log.GetCommittedBitLengthAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(expectedBookmark.BitOffset > committedBitLength)
			{
				throw new ChronicleInvalidBookmarkException(
					"The bookmark is past the committed length."
				);
			}

			await CatchUpCommittedAsync(cancellationToken).ConfigureAwait(false);
			if(!IsTransactionBoundary(expectedBookmark.BitOffset))
			{
				throw new ChronicleInvalidBookmarkException(
					"The bookmark does not identify a complete transaction boundary."
				);
			}

			LogBookmark actual = await _log.Integrity.GetBookmarkAsync(
				expectedBookmark.BitOffset,
				cancellationToken
			).ConfigureAwait(false);
			if(!actual.Equals(expectedBookmark.LogBookmark))
			{
				throw new ChronicleInvalidBookmarkException(
					"The bookmark checksum does not match this Chronicle prefix."
				);
			}

			if(expectedBookmark.BitOffset != currentTailOffset)
			{
				throw new ChronicleBookmarkConflictException(
					"The expected bookmark is not the current Chronicle tail."
				);
			}

			ChronicleBookmark tail = await GetTailBookmarkAsync(
				cancellationToken
			).ConfigureAwait(false);
			if(!tail.Equals(expectedBookmark))
			{
				throw new ChronicleBookmarkConflictException(
					"The expected bookmark is not the current Chronicle tail."
				);
			}
		}

		private void ThrowIfDisposed()
		{
			lock(_gate)
			{
				ThrowIfDisposedUnlocked();
			}
		}

		private void ThrowIfDisposedUnlocked()
		{
			if(_disposed)
				throw new ObjectDisposedException(nameof(Chronicle));
		}

		private void ThrowIfWriterUnavailableUnlocked()
		{
			if(_writer == null || _scribe == null)
				throw new ChronicleWriterRequiredException();
			if(_faulted)
				throw new ChronicleWriterFaultedException();
		}
		#endregion
	}
}
