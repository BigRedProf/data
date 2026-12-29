using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// One MediaResourceHistory decision. Content bytes never enter this payload.
	/// </summary>
	internal sealed class MediaResourceRecord
	{
		#region constructors
		/// <summary>
		/// Creates a lifecycle record.
		/// </summary>
		/// <param name="kind">The lifecycle decision.</param>
		/// <param name="resourceId">The stable resource identity. Must not be empty.</param>
		/// <param name="contentId">The content identity, or null when unknown.</param>
		/// <param name="bitLength">The exact bit length, or -1 when unknown.</param>
		/// <param name="requestId">Optional application request identity.</param>
		/// <param name="evidence">Optional request or verification evidence.</param>
		/// <param name="removalObligation">Optional removal obligation recorded by Destroy.</param>
		public MediaResourceRecord(
			MediaLifecycleKind kind,
			Guid resourceId,
			Multihash? contentId,
			long bitLength,
			Guid? requestId,
			string? evidence,
			string? removalObligation
		)
		{
			if(resourceId == Guid.Empty)
			{
				throw new ArgumentException(
					"A media resource identity cannot be empty.",
					nameof(resourceId)
				);
			}

			if(kind < MediaLifecycleKind.Plan || kind > MediaLifecycleKind.Destroy)
			{
				throw new ArgumentOutOfRangeException(
					nameof(kind),
					"The media lifecycle kind is not recognized."
				);
			}

			if(bitLength < -1)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitLength),
					"Bit length cannot be less than -1."
				);
			}

			if(contentId != null && bitLength < 0)
			{
				throw new ArgumentException(
					"A content identity requires an exact nonnegative bit length.",
					nameof(bitLength)
				);
			}

			Kind = kind;
			ResourceId = resourceId;
			ContentId = contentId;
			BitLength = bitLength;
			RequestId = requestId;
			Evidence = evidence;
			RemovalObligation = removalObligation;
		}
		#endregion

		#region properties
		/// <summary>
		/// The lifecycle decision.
		/// </summary>
		public MediaLifecycleKind Kind
		{
			get;
		}

		/// <summary>
		/// The stable resource identity, distinct from the content multihash.
		/// </summary>
		public Guid ResourceId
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
		/// Optional application request identity.
		/// </summary>
		public Guid? RequestId
		{
			get;
		}

		/// <summary>
		/// Optional request or verification evidence.
		/// </summary>
		public string? Evidence
		{
			get;
		}

		/// <summary>
		/// Optional removal obligation recorded by Destroy.
		/// </summary>
		public string? RemovalObligation
		{
			get;
		}
		#endregion

		#region functions
		/// <summary>
		/// Creates a Plan record. Plan creates no retention claim.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="contentId">Optional known content identity.</param>
		/// <param name="bitLength">Exact bit length, or -1 when unknown.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <returns>The Plan record.</returns>
		public static MediaResourceRecord Plan(
			Guid resourceId,
			Multihash? contentId,
			long bitLength,
			Guid? requestId,
			string? evidence
		)
		{
			return new MediaResourceRecord(
				MediaLifecycleKind.Plan,
				resourceId,
				contentId,
				bitLength,
				requestId,
				evidence,
				null
			);
		}

		/// <summary>
		/// Creates a Record record. The caller must already hold verified evidence.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="contentId">The verified content identity. Must not be null.</param>
		/// <param name="bitLength">The exact bit length.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <returns>The Record record.</returns>
		public static MediaResourceRecord Record(
			Guid resourceId,
			Multihash contentId,
			long bitLength,
			Guid? requestId,
			string? evidence
		)
		{
			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));

			return new MediaResourceRecord(
				MediaLifecycleKind.Record,
				resourceId,
				contentId,
				bitLength,
				requestId,
				evidence,
				null
			);
		}

		/// <summary>
		/// Creates a Create record for ordinary application use.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <returns>The Create record.</returns>
		public static MediaResourceRecord Create(
			Guid resourceId,
			Guid? requestId,
			string? evidence
		)
		{
			return new MediaResourceRecord(
				MediaLifecycleKind.Create,
				resourceId,
				null,
				-1,
				requestId,
				evidence,
				null
			);
		}

		/// <summary>
		/// Creates a Delete record that retains the preservation claim.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <returns>The Delete record.</returns>
		public static MediaResourceRecord Delete(
			Guid resourceId,
			Guid? requestId,
			string? evidence
		)
		{
			return new MediaResourceRecord(
				MediaLifecycleKind.Delete,
				resourceId,
				null,
				-1,
				requestId,
				evidence,
				null
			);
		}

		/// <summary>
		/// Creates a Destroy record that ends this resource ID's claim.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <param name="removalObligation">The removal obligation. Must not be null.</param>
		/// <returns>The Destroy record.</returns>
		public static MediaResourceRecord Destroy(
			Guid resourceId,
			Guid? requestId,
			string? evidence,
			string removalObligation
		)
		{
			if(removalObligation == null)
				throw new ArgumentNullException(nameof(removalObligation));

			return new MediaResourceRecord(
				MediaLifecycleKind.Destroy,
				resourceId,
				null,
				-1,
				requestId,
				evidence,
				removalObligation
			);
		}
		#endregion
	}
}
