using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs one Chronicle transaction: entry count, then ordered (token, scribble) Codes.
	/// </summary>
	internal sealed class ChronicleTransactionPackRat : PackRat<ChronicleTransaction>
	{
		#region constructors
		/// <summary>
		/// Creates the transaction PackRat.
		/// </summary>
		/// <param name="piedPiper">The PiedPiper that supplies Core PackRats. Must not be null.</param>
		public ChronicleTransactionPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		/// <inheritdoc/>
		public override void PackModel(
			BitStream stream,
			ChronicleTransaction model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));
			if(model.Entries.Count < 1)
				throw new ChronicleEmptyTransactionException();

			PackRat<int> countPackRat = PiedPiper.GetPackRat<int>(
				CoreSchema.EfficientWholeNumber31
			);
			PackRat<Code> codePackRat = PiedPiper.GetPackRat<Code>(CoreSchema.Code);
			countPackRat.PackModel(stream, model.Entries.Count);
			for(int i = 0; i < model.Entries.Count; ++i)
			{
				ChronicleEntry entry = model.Entries[i];
				if(entry.StoryToken.Length == 0)
				{
					throw new ChronicleHistoryException(
						"A Story token must occupy at least one bit."
					);
				}

				if(entry.Scribble.Length == 0)
					throw new ChronicleZeroBitScribbleException();

				codePackRat.PackModel(stream, entry.StoryToken);
				codePackRat.PackModel(stream, entry.Scribble);
			}
		}

		/// <inheritdoc/>
		public override ChronicleTransaction UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			PackRat<int> countPackRat = PiedPiper.GetPackRat<int>(
				CoreSchema.EfficientWholeNumber31
			);
			PackRat<Code> codePackRat = PiedPiper.GetPackRat<Code>(CoreSchema.Code);
			int entryCount = countPackRat.UnpackModel(stream);
			if(entryCount < 1)
				throw new ChronicleEmptyTransactionException();

			List<ChronicleEntry> entries = new List<ChronicleEntry>(entryCount);
			for(int i = 0; i < entryCount; ++i)
			{
				Code storyToken = codePackRat.UnpackModel(stream);
				Code scribble = codePackRat.UnpackModel(stream);
				if(storyToken.Length == 0)
				{
					throw new ChronicleHistoryException(
						"A Story token must occupy at least one bit."
					);
				}

				if(scribble.Length == 0)
					throw new ChronicleZeroBitScribbleException();

				ChronicleEntry entry = new ChronicleEntry(storyToken, null, scribble);
				entries.Add(entry);
			}

			return new ChronicleTransaction(entries);
		}
		#endregion
	}
}
