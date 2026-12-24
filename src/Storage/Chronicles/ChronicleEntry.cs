using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One ordered constituent entry inside a Chronicle transaction.
	/// </summary>
	internal sealed class ChronicleEntry
	{
		#region constructors
		/// <summary>
		/// Creates an entry.
		/// </summary>
		/// <param name="storyToken">The Story token as stored on the wire. Must not be null.</param>
		/// <param name="storyId">The resolved Story identifier, or null when unresolved.</param>
		/// <param name="scribble">The constituent payload bits. Must not be null.</param>
		public ChronicleEntry(
			Code storyToken,
			TextTrail? storyId,
			Code scribble
		)
		{
			if(storyToken == null)
				throw new ArgumentNullException(nameof(storyToken));
			if(scribble == null)
				throw new ArgumentNullException(nameof(scribble));
			StoryToken = storyToken;
			StoryId = storyId;
			Scribble = scribble;
		}
		#endregion

		#region properties
		/// <summary>
		/// The Story token carried by the transaction encoding.
		/// </summary>
		public Code StoryToken
		{
			get;
		}

		/// <summary>
		/// The resolved Story identifier after token replay, or null if unresolved.
		/// </summary>
		public TextTrail? StoryId
		{
			get;
		}

		/// <summary>
		/// The exact constituent scribble bits, excluding the Code length prefix.
		/// </summary>
		public Code Scribble
		{
			get;
		}
		#endregion
	}
}
