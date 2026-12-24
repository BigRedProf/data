using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Packs a request envelope as a single Guid.
	/// </summary>
	internal sealed class ChronicleRequestEnvelopePackRat : PackRat<ChronicleRequestEnvelope>
	{
		#region constructors
		/// <summary>
		/// Creates the request-envelope PackRat.
		/// </summary>
		/// <param name="piedPiper">The PiedPiper that supplies Core PackRats. Must not be null.</param>
		public ChronicleRequestEnvelopePackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		/// <inheritdoc/>
		public override void PackModel(
			BitStream stream,
			ChronicleRequestEnvelope model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			PackRat<Guid> guidPackRat = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid);
			guidPackRat.PackModel(stream, model.RequestId);
		}

		/// <inheritdoc/>
		public override ChronicleRequestEnvelope UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			PackRat<Guid> guidPackRat = PiedPiper.GetPackRat<Guid>(CoreSchema.Guid);
			Guid requestId = guidPackRat.UnpackModel(stream);
			return new ChronicleRequestEnvelope(requestId);
		}
		#endregion
	}
}
