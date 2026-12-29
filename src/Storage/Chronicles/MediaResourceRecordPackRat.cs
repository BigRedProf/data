using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs one MediaResourceHistory record. Content bytes are never included.
	/// </summary>
	internal sealed class MediaResourceRecordPackRat : PackRat<MediaResourceRecord>
	{
		#region constructors
		/// <summary>
		/// Creates the media-record PackRat.
		/// </summary>
		/// <param name="piedPiper">The PiedPiper that supplies Core PackRats. Must not be null.</param>
		public MediaResourceRecordPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		/// <inheritdoc/>
		public override void PackModel(
			BitStream stream,
			MediaResourceRecord model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			PackRat<int> kindPackRat = PiedPiper.GetPackRat<int>(
				CoreSchema.EfficientWholeNumber31
			);
			PackRat<Guid> guidPackRat = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid);
			PackRat<bool> booleanPackRat = PiedPiper.GetPackRat<bool>(CoreSchema.Boolean);
			PackRat<Multihash> multihashPackRat = PiedPiper.GetPackRat<Multihash>(
				CoreSchema.MultihashSchema
			);
			PackRat<long> lengthPackRat = PiedPiper.GetPackRat<long>(CoreSchema.Int64);
			PackRat<string> textPackRat = PiedPiper.GetPackRat<string>(CoreSchema.TextUtf8);

			kindPackRat.PackModel(stream, (int)model.Kind);
			guidPackRat.PackModel(stream, model.ResourceId);
			booleanPackRat.PackModel(stream, model.ContentId != null);
			if(model.ContentId != null)
				multihashPackRat.PackModel(stream, model.ContentId);

			booleanPackRat.PackModel(stream, model.BitLength >= 0);
			if(model.BitLength >= 0)
				lengthPackRat.PackModel(stream, model.BitLength);

			booleanPackRat.PackModel(stream, model.RequestId.HasValue);
			if(model.RequestId.HasValue)
				guidPackRat.PackModel(stream, model.RequestId.Value);

			booleanPackRat.PackModel(stream, model.Evidence != null);
			if(model.Evidence != null)
				textPackRat.PackModel(stream, model.Evidence);

			booleanPackRat.PackModel(stream, model.RemovalObligation != null);
			if(model.RemovalObligation != null)
				textPackRat.PackModel(stream, model.RemovalObligation);
		}

		/// <inheritdoc/>
		public override MediaResourceRecord UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			PackRat<int> kindPackRat = PiedPiper.GetPackRat<int>(
				CoreSchema.EfficientWholeNumber31
			);
			PackRat<Guid> guidPackRat = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid);
			PackRat<bool> booleanPackRat = PiedPiper.GetPackRat<bool>(CoreSchema.Boolean);
			PackRat<Multihash> multihashPackRat = PiedPiper.GetPackRat<Multihash>(
				CoreSchema.MultihashSchema
			);
			PackRat<long> lengthPackRat = PiedPiper.GetPackRat<long>(CoreSchema.Int64);
			PackRat<string> textPackRat = PiedPiper.GetPackRat<string>(CoreSchema.TextUtf8);

			int kindValue = kindPackRat.UnpackModel(stream);
			Guid resourceId = guidPackRat.UnpackModel(stream);
			Multihash? contentId = null;
			if(booleanPackRat.UnpackModel(stream))
				contentId = multihashPackRat.UnpackModel(stream);

			long bitLength = -1;
			if(booleanPackRat.UnpackModel(stream))
				bitLength = lengthPackRat.UnpackModel(stream);

			Guid? requestId = null;
			if(booleanPackRat.UnpackModel(stream))
				requestId = guidPackRat.UnpackModel(stream);

			string? evidence = null;
			if(booleanPackRat.UnpackModel(stream))
				evidence = textPackRat.UnpackModel(stream);

			string? removalObligation = null;
			if(booleanPackRat.UnpackModel(stream))
				removalObligation = textPackRat.UnpackModel(stream);

			return new MediaResourceRecord(
				(MediaLifecycleKind)kindValue,
				resourceId,
				contentId,
				bitLength,
				requestId,
				evidence,
				removalObligation
			);
		}
		#endregion
	}
}
