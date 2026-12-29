using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Replayed state of one media resource identity.
	/// </summary>
	internal sealed class MediaResourceState
	{
		#region constructors
		/// <summary>
		/// Creates resource state.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="phase">The current phase.</param>
		/// <param name="contentId">The content identity, or null when unknown.</param>
		/// <param name="bitLength">The exact bit length, or -1 when unknown.</param>
		/// <param name="inOrdinaryUse">True when Create has committed and Delete has not.</param>
		/// <param name="hasRetentionClaim">True from Record until Destroy.</param>
		/// <param name="removalObligation">The Destroy obligation, or null.</param>
		/// <param name="lastEvidence">The latest evidence string, or null.</param>
		public MediaResourceState(
			Guid resourceId,
			MediaResourcePhase phase,
			Multihash? contentId,
			long bitLength,
			bool inOrdinaryUse,
			bool hasRetentionClaim,
			string? removalObligation,
			string? lastEvidence
		)
		{
			ResourceId = resourceId;
			Phase = phase;
			ContentId = contentId;
			BitLength = bitLength;
			InOrdinaryUse = inOrdinaryUse;
			HasRetentionClaim = hasRetentionClaim;
			RemovalObligation = removalObligation;
			LastEvidence = lastEvidence;
		}
		#endregion

		#region properties
		/// <summary>
		/// The resource identity.
		/// </summary>
		public Guid ResourceId
		{
			get;
		}

		/// <summary>
		/// The current phase.
		/// </summary>
		public MediaResourcePhase Phase
		{
			get;
		}

		/// <summary>
		/// The content identity, or null when unknown.
		/// </summary>
		public Multihash? ContentId
		{
			get;
		}

		/// <summary>
		/// The exact bit length, or -1 when unknown.
		/// </summary>
		public long BitLength
		{
			get;
		}

		/// <summary>
		/// True when the resource is available for ordinary application use.
		/// </summary>
		public bool InOrdinaryUse
		{
			get;
		}

		/// <summary>
		/// True from Record until Destroy for this resource ID.
		/// </summary>
		public bool HasRetentionClaim
		{
			get;
		}

		/// <summary>
		/// The Destroy removal obligation, or null.
		/// </summary>
		public string? RemovalObligation
		{
			get;
		}

		/// <summary>
		/// The latest evidence string, or null.
		/// </summary>
		public string? LastEvidence
		{
			get;
		}
		#endregion

		#region methods
		/// <summary>
		/// Copies this state.
		/// </summary>
		/// <returns>An independent copy.</returns>
		public MediaResourceState Clone()
		{
			return new MediaResourceState(
				ResourceId,
				Phase,
				ContentId,
				BitLength,
				InOrdinaryUse,
				HasRetentionClaim,
				RemovalObligation,
				LastEvidence
			);
		}
		#endregion
	}
}
