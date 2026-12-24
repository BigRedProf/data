using BigRedProf.Data.Core;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Provisional Chronicle v1 constants. Exact values are recorded for #130.
	/// </summary>
	internal static class ChronicleConstants
	{
		#region constants
		/// <summary>
		/// Schema identifier for one Chronicle transaction scribble.
		/// </summary>
		public const string TransactionSchemaId = "c1c10001-c1c1-4000-8000-000000000001";

		/// <summary>
		/// Schema identifier for one StoryDefinitions record.
		/// </summary>
		public const string StoryDefinitionSchemaId = "c1c10001-c1c1-4000-8000-000000000002";

		/// <summary>
		/// Schema identifier for one MediaResourceHistory lifecycle record.
		/// </summary>
		public const string MediaResourceRecordSchemaId = "c1c10001-c1c1-4000-8000-000000000003";

		/// <summary>
		/// Schema identifier for one application request-ID envelope.
		/// </summary>
		public const string RequestEnvelopeSchemaId = "c1c10001-c1c1-4000-8000-000000000004";

		/// <summary>
		/// Domain separator mixed into a constituent logical Log ID.
		/// </summary>
		public const string ConstituentLogIdDomain = "BigRedProf.Data.Chronicle.Constituent.v1";
		#endregion

		#region static fields
		/// <summary>
		/// The reserved universal 8-bit token for <see cref="StoryDefinitionsId"/>.
		/// </summary>
		public static readonly Code StoryDefinitionsToken = new Code("00000001");

		/// <summary>
		/// The default 8-bit token assigned to MediaResourceHistory at Genesis when the
		/// caller does not choose one.
		/// </summary>
		public static readonly Code DefaultMediaResourceHistoryToken = new Code("00000010");

		/// <summary>
		/// Reserved TextTrail for the StoryDefinitions constituent Story.
		/// </summary>
		public static readonly TextTrail StoryDefinitionsId = new TextTrail(
			"BigRedProf",
			"Data",
			"Chronicle",
			"StoryDefinitions"
		);

		/// <summary>
		/// Reserved TextTrail for the MediaResourceHistory constituent Story.
		/// </summary>
		public static readonly TextTrail MediaResourceHistoryId = new TextTrail(
			"BigRedProf",
			"Data",
			"Chronicle",
			"MediaResourceHistory"
		);
		#endregion
	}
}
