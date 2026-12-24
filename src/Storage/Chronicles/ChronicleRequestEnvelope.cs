using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Stable application request identity used to reconcile lost publication replies.
	/// </summary>
	internal sealed class ChronicleRequestEnvelope
	{
		#region constructors
		/// <summary>
		/// Creates a request envelope.
		/// </summary>
		/// <param name="requestId">The stable request identity. Must not be empty.</param>
		public ChronicleRequestEnvelope(Guid requestId)
		{
			if(requestId == Guid.Empty)
			{
				throw new ArgumentException(
					"A request identity cannot be empty.",
					nameof(requestId)
				);
			}

			RequestId = requestId;
		}
		#endregion

		#region properties
		/// <summary>
		/// The stable request identity.
		/// </summary>
		public Guid RequestId
		{
			get;
		}
		#endregion
	}
}
