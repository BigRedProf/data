using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One StoryDefinitions record: the new Story's TextTrail packed directly, plus its token.
	/// </summary>
	internal sealed class ChronicleStoryDefinition
	{
		#region constructors
		/// <summary>
		/// Creates a definition.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="token">The token. Must not be null or empty.</param>
		public ChronicleStoryDefinition(
			TextTrail storyId,
			Code token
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

			StoryId = storyId;
			Token = token;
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
		#endregion
	}
}
