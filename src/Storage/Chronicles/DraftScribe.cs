using BigRedProf.Data.Core;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs one model synchronously and adds the resulting Code to a Draft.
	/// Experimental. No API stability promise before v1 freeze.
	/// </summary>
	/// <typeparam name="T">The model type.</typeparam>
	[Experimental("BRPSTORAGE001")]
	public sealed class DraftScribe<T>
	{
		#region fields
		private readonly ChronicleDraft _draft;
		private readonly TextTrail _storyId;
		private readonly PackRat<T> _packRat;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a Draft scribe.
		/// </summary>
		/// <param name="draft">The owning Draft. Must not be null.</param>
		/// <param name="storyId">The Story identifier. Must not be null.</param>
		/// <param name="packRat">The resolved PackRat. Must not be null.</param>
		internal DraftScribe(
			ChronicleDraft draft,
			TextTrail storyId,
			PackRat<T> packRat
		)
		{
			if(draft == null)
				throw new ArgumentNullException(nameof(draft));
			if(storyId == null)
				throw new ArgumentNullException(nameof(storyId));
			if(packRat == null)
				throw new ArgumentNullException(nameof(packRat));
			_draft = draft;
			_storyId = storyId;
			_packRat = packRat;
		}
		#endregion

		#region methods
		/// <summary>
		/// Packs <paramref name="model"/> immediately and adds the entry. A packing
		/// failure adds nothing. Later mutations to <paramref name="model"/> cannot
		/// change the captured bits.
		/// </summary>
		/// <param name="model">The model to scribble.</param>
		public void Scribble(T model)
		{
			Code packed = ChronicleBitCodec.PackModel(_packRat, model);
			if(packed.Length == 0)
				throw new ChronicleZeroBitScribbleException();

			_draft.AddPackedEntry(_storyId, packed);
		}
		#endregion
	}
}
