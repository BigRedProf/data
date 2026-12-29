using BigRedProf.Data.Core;
using System;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Evidence that a Code was deposited and verified before Record.
	/// </summary>
	internal sealed class MediaVerifiedEvidence
	{
		#region constructors
		/// <summary>
		/// Creates verified evidence.
		/// </summary>
		/// <param name="resourceId">The resource identity. Must not be empty.</param>
		/// <param name="contentId">The verified content identity. Must not be null.</param>
		/// <param name="bitLength">The exact bit length.</param>
		/// <param name="evidence">Optional evidence text.</param>
		public MediaVerifiedEvidence(
			Guid resourceId,
			Multihash contentId,
			long bitLength,
			string? evidence
		)
		{
			if(resourceId == Guid.Empty)
			{
				throw new ArgumentException(
					"A media resource identity cannot be empty.",
					nameof(resourceId)
				);
			}

			if(contentId == null)
				throw new ArgumentNullException(nameof(contentId));
			if(bitLength < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(bitLength),
					"Bit length cannot be negative."
				);
			}

			ResourceId = resourceId;
			ContentId = contentId;
			BitLength = bitLength;
			Evidence = evidence;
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
		/// The verified content identity.
		/// </summary>
		public Multihash ContentId
		{
			get;
		}

		/// <summary>
		/// The exact bit length.
		/// </summary>
		public long BitLength
		{
			get;
		}

		/// <summary>
		/// Optional evidence text.
		/// </summary>
		public string? Evidence
		{
			get;
		}
		#endregion
	}
}
