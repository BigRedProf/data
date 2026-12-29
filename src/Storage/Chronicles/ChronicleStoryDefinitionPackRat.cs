using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs a StoryDefinitions record: TextTrail directly, then the Code token.
	/// </summary>
	internal sealed class ChronicleStoryDefinitionPackRat : PackRat<ChronicleStoryDefinition>
	{
		#region constructors
		/// <summary>
		/// Creates the definition PackRat.
		/// </summary>
		/// <param name="piedPiper">The PiedPiper that supplies Core PackRats. Must not be null.</param>
		public ChronicleStoryDefinitionPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		/// <inheritdoc/>
		public override void PackModel(
			BitStream stream,
			ChronicleStoryDefinition model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			PackRat<TextTrail> trailPackRat = PiedPiper.GetPackRat<TextTrail>(
				CoreSchema.TextTrail
			);
			PackRat<Code> codePackRat = PiedPiper.GetPackRat<Code>(CoreSchema.Code);
			trailPackRat.PackModel(stream, model.StoryId);
			codePackRat.PackModel(stream, model.Token);
		}

		/// <inheritdoc/>
		public override ChronicleStoryDefinition UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			PackRat<TextTrail> trailPackRat = PiedPiper.GetPackRat<TextTrail>(
				CoreSchema.TextTrail
			);
			PackRat<Code> codePackRat = PiedPiper.GetPackRat<Code>(CoreSchema.Code);
			TextTrail storyId = trailPackRat.UnpackModel(stream);
			Code token = codePackRat.UnpackModel(stream);
			return new ChronicleStoryDefinition(storyId, token);
		}
		#endregion
	}
}
