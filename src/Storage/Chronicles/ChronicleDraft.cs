using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// A mutable ordered collection of Story entries. Publication records one transaction.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	[Experimental("BRPSTORAGE001")]
	public sealed class ChronicleDraft
	{
		#region fields
		private readonly object _gate;
		private readonly Chronicle _chronicle;
		private readonly List<ChronicleDraftEntry> _entries;
		private readonly Dictionary<TextTrail, Code> _pendingDefinitions;
		private readonly Dictionary<TextTrail, Guid> _pendingSchemas;
		private readonly PackRat<ChronicleStoryDefinition> _definitionPackRat;
		private bool _submitted;
		private IReadOnlyList<ChronicleDraftEntry>? _frozenEntries;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a Draft bound to <paramref name="chronicle"/>.
		/// </summary>
		/// <param name="chronicle">The Chronicle. Must not be null.</param>
		internal ChronicleDraft(Chronicle chronicle)
		{
			if(chronicle == null)
				throw new ArgumentNullException(nameof(chronicle));
			_gate = new object();
			_chronicle = chronicle;
			_entries = new List<ChronicleDraftEntry>();
			_pendingDefinitions = new Dictionary<TextTrail, Code>();
			_pendingSchemas = new Dictionary<TextTrail, Guid>();
			_definitionPackRat = chronicle.PiedPiper.GetPackRat<ChronicleStoryDefinition>(
				ChronicleConstants.StoryDefinitionSchemaId
			);
			_submitted = false;
			_frozenEntries = null;
		}
		#endregion

		#region methods
		/// <summary>
		/// Returns a typed scribe for one Story and schema.
		/// </summary>
		/// <typeparam name="T">The model type.</typeparam>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="schemaId">The agreed schema identifier.</param>
		/// <returns>A Draft scribe.</returns>
		public DraftScribe<T> GetDraftScribe<T>(
			TextTrail storyId,
			AttributeFriendlyGuid schemaId
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));

			ThrowIfSubmitted();
			if(!_chronicle.DraftKnowsStory(storyId, this))
				throw new ChronicleUnknownStoryException(storyId);

			RequireSchema(storyId, schemaId);
			PackRat<T> packRat = _chronicle.PiedPiper.GetPackRat<T>(schemaId);
			if(packRat == null)
			{
				throw new InvalidOperationException(
					"The PiedPiper returned no PackRat for the requested schema."
				);
			}

			return new DraftScribe<T>(this, storyId, packRat);
		}

		/// <summary>
		/// Stages a StoryDefinitions entry. The binding is installed only after commit.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="token">The token. Must not be null.</param>
		/// <param name="schemaId">The agreed schema of the Story's scribbles. Must not be empty.</param>
		public void DefineToken(
			TextTrail storyId,
			Code token,
			Guid schemaId
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(token == null)
				throw new ArgumentNullException(nameof(token));

			ThrowIfSubmitted();
			ChronicleStoryDefinition definition = new ChronicleStoryDefinition(
				storyId,
				token,
				schemaId
			);
			Code packed = ChronicleBitCodec.PackModel(_definitionPackRat, definition);
			if(packed.Length == 0)
				throw new ChronicleZeroBitScribbleException();

			lock(_gate)
			{
				ThrowIfSubmittedUnlocked();
				_pendingDefinitions[storyId] = token;
				_pendingSchemas[storyId] = schemaId;
				_entries.Add(
					new ChronicleDraftEntry(
						ChronicleConstants.StoryDefinitionsId,
						packed
					)
				);
			}
		}

		/// <summary>
		/// Publishes this Draft as the next transaction.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bookmark of this transaction.</returns>
		public ValueTask<ChronicleBookmark> PublishAsync(
			CancellationToken cancellationToken = default
		)
		{
			BeginSubmit();
			return _chronicle.PublishDraftAsync(this, null, cancellationToken);
		}

		/// <summary>
		/// Publishes this Draft only when <paramref name="expectedBookmark"/> is still the tail.
		/// </summary>
		/// <param name="expectedBookmark">The bookmark Dana evaluated. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The bookmark of this transaction.</returns>
		public ValueTask<ChronicleBookmark> PublishAsync(
			ChronicleBookmark expectedBookmark,
			CancellationToken cancellationToken = default
		)
		{
			if(expectedBookmark == null)
				throw new ArgumentNullException(nameof(expectedBookmark));

			BeginSubmit();
			return _chronicle.PublishDraftAsync(
				this,
				expectedBookmark,
				cancellationToken
			);
		}

		internal void AddPackedEntry(
			TextTrail storyId,
			Code scribble
		)
		{
			lock(_gate)
			{
				ThrowIfSubmittedUnlocked();
				if(!_chronicle.DraftKnowsStory(storyId, this))
					throw new ChronicleUnknownStoryException(storyId);

				_entries.Add(new ChronicleDraftEntry(storyId, scribble));
			}
		}

		internal bool HasPendingDefinition(TextTrail storyId)
		{
			lock(_gate)
			{
				Code token;
				return _pendingDefinitions.TryGetValue(storyId, out token);
			}
		}

		internal IReadOnlyList<ChronicleDraftEntry> FreezeAndGetEntries()
		{
			lock(_gate)
			{
				if(_frozenEntries != null)
					return _frozenEntries;

				ChronicleDraftEntry[] frozen = _entries.ToArray();
				_frozenEntries = frozen;
				return frozen;
			}
		}
		#endregion

		#region private methods
		private void RequireSchema(
			TextTrail storyId,
			Guid schemaId
		)
		{
			Guid pendingSchemaId;
			bool isPending;
			lock(_gate)
			{
				isPending = _pendingSchemas.TryGetValue(storyId, out pendingSchemaId);
			}

			if(!isPending)
			{
				_chronicle.RequireSchema(storyId, schemaId);
				return;
			}

			if(pendingSchemaId != schemaId)
				throw new ChronicleSchemaMismatchException(storyId, pendingSchemaId, schemaId);
		}

		private void BeginSubmit()
		{
			lock(_gate)
			{
				if(_submitted)
					throw new ChronicleDraftSubmittedException();

				_submitted = true;
				if(_frozenEntries == null)
					_frozenEntries = _entries.ToArray();
			}
		}

		private void ThrowIfSubmitted()
		{
			lock(_gate)
			{
				ThrowIfSubmittedUnlocked();
			}
		}

		private void ThrowIfSubmittedUnlocked()
		{
			if(_submitted)
				throw new ChronicleDraftSubmittedException();
		}
		#endregion
	}
}
