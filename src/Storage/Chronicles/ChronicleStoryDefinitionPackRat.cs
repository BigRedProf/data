using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs a StoryDefinitions record: TextTrail directly, the Code token, then the agreed
	/// schema identifier unconditionally. The schema is mandatory, so no presence bit is spent.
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
			PackRat<Guid> guidPackRat = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid);
			trailPackRat.PackModel(stream, model.StoryId);
			codePackRat.PackModel(stream, model.Token);
			guidPackRat.PackModel(stream, model.SchemaId);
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
			PackRat<Guid> guidPackRat = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid);
			TextTrail storyId = trailPackRat.UnpackModel(stream);
			Code token = codePackRat.UnpackModel(stream);
			Guid schemaId = guidPackRat.UnpackModel(stream);
			return new ChronicleStoryDefinition(storyId, token, schemaId);
		}
		#endregion
	}
}
