using BigRedProf.Data.Core;
using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Preservation and destruction findings recorded independently.
	/// </summary>
	internal sealed class MediaPreservationReport
	{
		#region constructors
		/// <summary>
		/// Creates a preservation report.
		/// </summary>
		/// <param name="historyBookmark">Boundary B. Must not be null.</param>
		/// <param name="destructionBookmark">Boundary D, or null when destruction was not evaluated.</param>
		/// <param name="destructionEvidence">Supporting destruction evidence.</param>
		/// <param name="findings">Per-resource findings. Must not be null.</param>
		/// <param name="unresolvedCopies">Offline or unknown copies. Must not be null.</param>
		/// <param name="completeRemovalClaimed">True only when every managed copy was inspected and unclaimed content is gone.</param>
		public MediaPreservationReport(
			ChronicleBookmark historyBookmark,
			ChronicleBookmark? destructionBookmark,
			string? destructionEvidence,
			IReadOnlyList<MediaResourceFinding> findings,
			IReadOnlyList<MediaManagedCopy> unresolvedCopies,
			bool completeRemovalClaimed
		)
		{
			if(historyBookmark == null)
				throw new ArgumentNullException(nameof(historyBookmark));
			if(findings == null)
				throw new ArgumentNullException(nameof(findings));
			if(unresolvedCopies == null)
				throw new ArgumentNullException(nameof(unresolvedCopies));

			HistoryBookmark = historyBookmark;
			DestructionBookmark = destructionBookmark;
			DestructionEvidence = destructionEvidence;
			Findings = findings;
			UnresolvedCopies = unresolvedCopies;
			CompleteRemovalClaimed = completeRemovalClaimed;
		}
		#endregion

		#region properties
		/// <summary>
		/// Historical boundary B.
		/// </summary>
		public ChronicleBookmark HistoryBookmark
		{
			get;
		}

		/// <summary>
		/// Later destruction boundary D, or null.
		/// </summary>
		public ChronicleBookmark? DestructionBookmark
		{
			get;
		}

		/// <summary>
		/// Supporting destruction evidence, recorded independently of B.
		/// </summary>
		public string? DestructionEvidence
		{
			get;
		}

		/// <summary>
		/// Per-resource findings.
		/// </summary>
		public IReadOnlyList<MediaResourceFinding> Findings
		{
			get;
		}

		/// <summary>
		/// Offline or unknown copies, recorded independently of B and D.
		/// </summary>
		public IReadOnlyList<MediaManagedCopy> UnresolvedCopies
		{
			get;
		}

		/// <summary>
		/// True only when every unshared removal obligation is verified complete.
		/// A Code still claimed by a live resource is intentionally retained and
		/// does not by itself keep this flag false.
		/// </summary>
		public bool CompleteRemovalClaimed
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// One resource finding in a preservation report.
	/// </summary>
	internal sealed class MediaResourceFinding
	{
		#region constructors
		/// <summary>
		/// Creates a finding.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="contentId">The content identity, or null.</param>
		/// <param name="diagnosis">The diagnosis.</param>
		/// <param name="honorRemoval">True when later Destroy through D must hide the resource.</param>
		/// <param name="detail">Diagnostic detail. Must not be null.</param>
		public MediaResourceFinding(
			Guid resourceId,
			Multihash? contentId,
			MediaContentDiagnosis diagnosis,
			bool honorRemoval,
			string detail
		)
		{
			if(detail == null)
				throw new ArgumentNullException(nameof(detail));
			ResourceId = resourceId;
			ContentId = contentId;
			Diagnosis = diagnosis;
			HonorRemoval = honorRemoval;
			Detail = detail;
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
		/// The content identity, or null.
		/// </summary>
		public Multihash? ContentId
		{
			get;
		}

		/// <summary>
		/// The diagnosis.
		/// </summary>
		public MediaContentDiagnosis Diagnosis
		{
			get;
		}

		/// <summary>
		/// True when restoration must honor a later removal before exposure.
		/// </summary>
		public bool HonorRemoval
		{
			get;
		}

		/// <summary>
		/// Diagnostic detail.
		/// </summary>
		public string Detail
		{
			get;
		}
		#endregion
	}
}
