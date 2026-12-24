using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One packed Draft entry captured at Scribble time.
	/// </summary>
	internal sealed class ChronicleDraftEntry
	{
		#region constructors
		/// <summary>
		/// Creates a Draft entry.
		/// </summary>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="scribble">The packed bits. Must not be null.</param>
		public ChronicleDraftEntry(
			TextTrail storyId,
			Code scribble
		)
		{
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(scribble == null)
				throw new ArgumentNullException(nameof(scribble));
			StoryId = storyId;
			Scribble = scribble;
		}
		#endregion

		#region properties
		/// <summary>
		/// The constituent Story identifier.
		/// </summary>
		public TextTrail StoryId
		{
			get;
		}

		/// <summary>
		/// The packed scribble bits captured immediately.
		/// </summary>
		public Code Scribble
		{
			get;
		}
		#endregion
	}
}
