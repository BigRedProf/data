using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One StoryDefinitions record: the new Story's TextTrail packed directly, its token, and
	/// the agreed schema identifier that gives its scribbles meaning.
	/// </summary>
	internal sealed class ChronicleStoryDefinition
	{
		#region constructors
		/// <summary>
		/// Creates a definition.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="token">The token. Must not be null or empty.</param>
		/// <param name="schemaId">The agreed schema of the Story's scribbles. Must not be empty.</param>
		public ChronicleStoryDefinition(
			TextTrail storyId,
			Code token,
			Guid schemaId
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(token == null)
				throw new ArgumentNullException(nameof(token));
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

			StoryId = storyId;
			Token = token;
			SchemaId = schemaId;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Story identifier packed directly so a reader can decode it before knowing the token.
		/// </summary>
		public TextTrail StoryId
		{
			get;
		}

		/// <summary>
		/// The token assigned to <see cref="StoryId"/> in this Chronicle.
		/// </summary>
		public Code Token
		{
			get;
		}

		/// <summary>
		/// The agreement that gives <see cref="StoryId"/>'s scribbles meaning.
		/// </summary>
		public Guid SchemaId
		{
			get;
		}
		#endregion
	}
}
