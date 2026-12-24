using BigRedProf.Data.Core;
using System;
using System.Threading;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Chronicles
{
	/// <summary>
	/// Coordinates Vault deposit, pending work, and MediaResourceHistory publication.
	/// </summary>
	internal sealed class MediaRecordingCoordinator
	{
		#region fields
		private readonly Chronicle _chronicle;
		private readonly VaultStore _vault;
		private readonly MediaPendingWork _pendingWork;
		#endregion

		#region constructors
		/// <summary>
		/// Creates a recording coordinator.
		/// </summary>
		/// <param name="chronicle">The Chronicle. Must not be null.</param>
		/// <param name="vault">The Vault. Must not be null.</param>
		/// <param name="pendingWork">The pending-work ledger. Must not be null.</param>
		public MediaRecordingCoordinator(
			Chronicle chronicle,
			VaultStore vault,
			MediaPendingWork pendingWork
		)
		{
			if(chronicle == null)
				throw new ArgumentNullException(nameof(chronicle));
			if(vault == null)
				throw new ArgumentNullException(nameof(vault));
			if(pendingWork == null)
				throw new ArgumentNullException(nameof(pendingWork));

			_chronicle = chronicle;
			_vault = vault;
			_pendingWork = pendingWork;
			ChronicleHistory.EnsurePackRats(chronicle.PiedPiper);
			chronicle.AttachMedia(vault, pendingWork);
		}
		#endregion

		#region properties
		/// <summary>
		/// The pending-work ledger.
		/// </summary>
		public MediaPendingWork PendingWork
		{
			get
			{
				return _pendingWork;
			}
		}

		/// <summary>
		/// The Vault.
		/// </summary>
		public VaultStore Vault
		{
			get
			{
				return _vault;
			}
		}
		#endregion

		#region methods
		/// <summary>
		/// Deposits and verifies a Code without publishing Record.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="code">The Code. Must not be null.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <returns>Verified evidence.</returns>
		public MediaVerifiedEvidence DepositAndVerify(
			Guid resourceId,
			Code code,
			string? evidence
		)
		{
			return MediaDepositHelper.DepositAndVerify(
				_vault,
				_pendingWork,
				resourceId,
				code,
				evidence
			);
		}

		/// <summary>
		/// Publishes a Plan record. Plan creates no retention claim.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="contentId">Optional known content identity.</param>
		/// <param name="bitLength">Exact bit length, or -1.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark.</returns>
		public ValueTask<ChronicleBookmark> PlanAsync(
			Guid resourceId,
			Multihash? contentId,
			long bitLength,
			Guid? requestId,
			string? evidence,
			CancellationToken cancellationToken = default
		)
		{
			MediaResourceRecord record = MediaResourceRecord.Plan(
				resourceId,
				contentId,
				bitLength,
				requestId,
				evidence
			);
			return PublishRecordAsync(record, cancellationToken);
		}

		/// <summary>
		/// Publishes Record after verified deposit evidence. Begins the retention claim.
		/// </summary>
		/// <param name="evidence">Verified evidence. Must not be null.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark.</returns>
		public async ValueTask<ChronicleBookmark> RecordAsync(
			MediaVerifiedEvidence evidence,
			Guid? requestId,
			CancellationToken cancellationToken = default
		)
		{
			if(evidence == null)
				throw new ArgumentNullException(nameof(evidence));

			MediaDepositHelper.AcceptVerifiedEvidence(
				_vault,
				_pendingWork,
				evidence
			);
			MediaResourceRecord record = MediaResourceRecord.Record(
				evidence.ResourceId,
				evidence.ContentId,
				evidence.BitLength,
				requestId,
				evidence.Evidence
			);
			ChronicleBookmark bookmark = await PublishRecordAsync(
				record,
				cancellationToken
			).ConfigureAwait(false);
			_pendingWork.Complete(evidence.ResourceId);
			return bookmark;
		}

		/// <summary>
		/// Publishes Create for a recorded resource.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark.</returns>
		public ValueTask<ChronicleBookmark> CreateAsync(
			Guid resourceId,
			Guid? requestId,
			string? evidence,
			CancellationToken cancellationToken = default
		)
		{
			return PublishRecordAsync(
				MediaResourceRecord.Create(resourceId, requestId, evidence),
				cancellationToken
			);
		}

		/// <summary>
		/// Adds a Create scribble to an existing Draft so it can ride with business entries.
		/// </summary>
		/// <param name="draft">The Draft. Must not be null.</param>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		public void ScribbleCreate(
			ChronicleDraft draft,
			Guid resourceId,
			Guid? requestId,
			string? evidence
		)
		{
			if(draft == null)
				throw new ArgumentNullException(nameof(draft));

			Scribble(draft, MediaResourceRecord.Create(resourceId, requestId, evidence));
		}

		/// <summary>
		/// Publishes Delete. The retention claim remains.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark.</returns>
		public ValueTask<ChronicleBookmark> DeleteAsync(
			Guid resourceId,
			Guid? requestId,
			string? evidence,
			CancellationToken cancellationToken = default
		)
		{
			return PublishRecordAsync(
				MediaResourceRecord.Delete(resourceId, requestId, evidence),
				cancellationToken
			);
		}

		/// <summary>
		/// Publishes Destroy, ending this resource ID's claim.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <param name="requestId">Optional request identity.</param>
		/// <param name="evidence">Optional evidence.</param>
		/// <param name="removalObligation">The removal obligation. Must not be null.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The committed bookmark.</returns>
		public ValueTask<ChronicleBookmark> DestroyAsync(
			Guid resourceId,
			Guid? requestId,
			string? evidence,
			string removalObligation,
			CancellationToken cancellationToken = default
		)
		{
			return PublishRecordAsync(
				MediaResourceRecord.Destroy(
					resourceId,
					requestId,
					evidence,
					removalObligation
				),
				cancellationToken
			);
		}

		/// <summary>
		/// Retrieves a Code only when the resource still holds a claim.
		/// </summary>
		/// <param name="resourceId">The resource identity.</param>
		/// <returns>The retrieved Code.</returns>
		public Code RetrieveClaimed(Guid resourceId)
		{
			MediaClaimLedger ledger = _chronicle.GetMediaLedger();
			MediaResourceState state = ledger.GetRequiredResource(resourceId);
			if(!state.HasRetentionClaim || state.ContentId == null)
			{
				throw new ChronicleMediaException(
					"The resource no longer holds a retention claim."
				);
			}

			return _vault.Retrieve(state.ContentId);
		}

		/// <summary>
		/// Replays the current claim ledger.
		/// </summary>
		/// <returns>The ledger.</returns>
		public MediaClaimLedger GetLedger()
		{
			return _chronicle.GetMediaLedger();
		}
		#endregion

		#region private methods
		private async ValueTask<ChronicleBookmark> PublishRecordAsync(
			MediaResourceRecord record,
			CancellationToken cancellationToken
		)
		{
			ChronicleDraft draft = _chronicle.CreateDraft();
			Scribble(draft, record);
			return await draft.PublishAsync(cancellationToken).ConfigureAwait(false);
		}

		private void Scribble(
			ChronicleDraft draft,
			MediaResourceRecord record
		)
		{
			draft.GetDraftScribe<MediaResourceRecord>(
				ChronicleConstants.MediaResourceHistoryId,
				ChronicleConstants.MediaResourceRecordSchemaId
			).Scribble(record);
		}
		#endregion
	}
}
