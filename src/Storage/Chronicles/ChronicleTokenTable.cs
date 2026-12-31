using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Isolated bidirectional mapping between TextTrail and Code token for one Chronicle.
	/// Bindings are one-to-one and permanent.
	/// </summary>
	internal sealed class ChronicleTokenTable
	{
		#region fields
		private readonly Dictionary<TextTrail, Code> _trailToToken;
		private readonly Dictionary<ChronicleTokenKey, TextTrail> _tokenToTrail;
		private readonly Dictionary<TextTrail, Guid> _trailToSchema;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a table that begins with only the universal StoryDefinitions binding.
		/// </summary>
		public ChronicleTokenTable()
		{
			_trailToToken = new Dictionary<TextTrail, Code>();
			_tokenToTrail = new Dictionary<ChronicleTokenKey, TextTrail>();
			_trailToSchema = new Dictionary<TextTrail, Guid>();
			DefineToken(
				ChronicleConstants.StoryDefinitionsToken,
				ChronicleConstants.StoryDefinitionsId,
				new Guid(ChronicleConstants.StoryDefinitionSchemaId)
			);
		}

		private ChronicleTokenTable(
			Dictionary<TextTrail, Code> trailToToken,
			Dictionary<ChronicleTokenKey, TextTrail> tokenToTrail,
			Dictionary<TextTrail, Guid> trailToSchema
		)
		{
			_trailToToken = trailToToken;
			_tokenToTrail = tokenToTrail;
			_trailToSchema = trailToSchema;
		}
		#endregion

		#region properties
		/// <summary>
		/// The number of installed bindings, including StoryDefinitions.
		/// </summary>
		public int Count
		{
			get
			{
				return _trailToToken.Count;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Installs a permanent one-to-one binding. Rejects conflicts in either direction
		/// and rejects reassignment of an existing trail or token.
		/// </summary>
		/// <param name="token">The token. Must not be null.</param>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="schemaId">The agreed schema of the Story's scribbles. Must not be empty.</param>
		public void DefineToken(
			Code token,
			TextTrail storyId,
			Guid schemaId
		)
		{
			if(token == null)
				throw new ArgumentNullException(nameof(token));
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(token.Length == 0)
			{
				throw new ArgumentException(
					"A Story token must occupy at least one bit.",
					nameof(token)
				);
			}
			if(schemaId == Guid.Empty)
			{
				throw new ArgumentException(
					"A Story's schema identifier cannot be empty.",
					nameof(schemaId)
				);
			}

			Code? existingToken;
			if(_trailToToken.TryGetValue(storyId, out existingToken) && existingToken != null)
			{
				throw new ChronicleTokenConflictException(
					"The Story '" + storyId + "' already has a token in this Chronicle."
				);
			}

			ChronicleTokenKey key = new ChronicleTokenKey(token);
			TextTrail? existingTrail;
			if(_tokenToTrail.TryGetValue(key, out existingTrail) && existingTrail != null)
			{
				throw new ChronicleTokenConflictException(
					"The token is already bound to Story '" + existingTrail + "' in this Chronicle."
				);
			}

			_trailToToken.Add(storyId, token);
			_tokenToTrail.Add(key, storyId);
			_trailToSchema.Add(storyId, schemaId);
		}

		/// <summary>
		/// Returns true when <paramref name="storyId"/> has a binding.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="token">The bound token when found.</param>
		/// <returns>True when the trail is bound.</returns>
		public bool TryGetToken(
			TextTrail storyId,
			out Code token
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));

			Code? found;
			if(_trailToToken.TryGetValue(storyId, out found) && found != null)
			{
				token = found;
				return true;
			}

			token = null!;
			return false;
		}

		/// <summary>
		/// Returns true when <paramref name="token"/> has a binding.
		/// </summary>
		/// <param name="token">The token. Must not be null.</param>
		/// <param name="storyId">The bound trail when found.</param>
		/// <returns>True when the token is bound.</returns>
		public bool TryGetStoryId(
			Code token,
			out TextTrail storyId
		)
		{
			if(token == null)
				throw new ArgumentNullException(nameof(token));

			ChronicleTokenKey key = new ChronicleTokenKey(token);
			TextTrail? found;
			if(_tokenToTrail.TryGetValue(key, out found) && found != null)
			{
				storyId = found;
				return true;
			}

			storyId = null!;
			return false;
		}

		/// <summary>
		/// Resolves a Story identifier or throws when it is unknown.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <returns>The bound token.</returns>
		public Code GetRequiredToken(TextTrail storyId)
		{
			Code token;
			if(!TryGetToken(storyId, out token))
				throw new ChronicleUnknownStoryException(storyId);

			return token;
		}

		/// <summary>
		/// Resolves a token or throws when it is unknown.
		/// </summary>
		/// <param name="token">The token. Must not be null.</param>
		/// <returns>The bound Story identifier.</returns>
		public TextTrail GetRequiredStoryId(Code token)
		{
			TextTrail storyId;
			if(!TryGetStoryId(token, out storyId))
			{
				throw new ChronicleHistoryException(
					"A committed transaction named an unknown Story token."
				);
			}

			return storyId;
		}

		/// <summary>
		/// Copies this table so publication can validate against a working set.
		/// </summary>
		/// <returns>An independent copy.</returns>
		public ChronicleTokenTable Clone()
		{
			Dictionary<TextTrail, Code> trailToToken = new Dictionary<TextTrail, Code>();
			foreach(KeyValuePair<TextTrail, Code> pair in _trailToToken)
				trailToToken.Add(pair.Key, pair.Value);

			Dictionary<ChronicleTokenKey, TextTrail> tokenToTrail =
				new Dictionary<ChronicleTokenKey, TextTrail>();
			foreach(KeyValuePair<ChronicleTokenKey, TextTrail> pair in _tokenToTrail)
				tokenToTrail.Add(pair.Key, pair.Value);

			Dictionary<TextTrail, Guid> trailToSchema = new Dictionary<TextTrail, Guid>();
			foreach(KeyValuePair<TextTrail, Guid> pair in _trailToSchema)
				trailToSchema.Add(pair.Key, pair.Value);

			return new ChronicleTokenTable(trailToToken, tokenToTrail, trailToSchema);
		}

		/// <summary>
		/// Returns true when MediaResourceHistory has been defined.
		/// </summary>
		/// <returns>True when the reserved media Story is bound.</returns>
		public bool HasMediaResourceHistory()
		{
			Code token;
			return TryGetToken(ChronicleConstants.MediaResourceHistoryId, out token);
		}

		/// <summary>
		/// Returns the agreed schema of a Story, or null when this view has not bound it yet.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <returns>The schema identifier, or null.</returns>
		public Guid? FindSchemaId(TextTrail storyId)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));

			Guid schemaId;
			return _trailToSchema.TryGetValue(storyId, out schemaId) ? schemaId : (Guid?)null;
		}

		/// <summary>
		/// Throws when a caller brings a different schema from the one the Story recorded.
		/// Does nothing when this view has not bound the Story yet.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="schemaId">The caller's schema identifier.</param>
		public void RequireSchema(
			TextTrail storyId,
			Guid schemaId
		)
		{
			Guid? agreed = FindSchemaId(storyId);
			if(agreed.HasValue && agreed.Value != schemaId)
				throw new ChronicleSchemaMismatchException(storyId, agreed.Value, schemaId);
		}
		#endregion
	}
}
