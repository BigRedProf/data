using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// Independent shared-photograph fixtures for Russell and Joey referencing photo X.
	/// </summary>
	public sealed class SharedPhotoFixtures
	{
		#region constructors
		private SharedPhotoFixtures(
			Guid russellResourceId,
			Guid joeyResourceId,
			FixtureCode photoX,
			Guid bookmarkB,
			Guid bookmarkD,
			IReadOnlyList<SharedPhotoRow> rows
		)
		{
			RussellResourceId = russellResourceId;
			JoeyResourceId = joeyResourceId;
			PhotoX = photoX;
			BookmarkB = bookmarkB;
			BookmarkD = bookmarkD;
			Rows = rows;
		}
		#endregion

		#region properties
		public Guid RussellResourceId
		{
			get;
		}

		public Guid JoeyResourceId
		{
			get;
		}

		public FixtureCode PhotoX
		{
			get;
		}

		public Guid BookmarkB
		{
			get;
		}

		public Guid BookmarkD
		{
			get;
		}

		public IReadOnlyList<SharedPhotoRow> Rows
		{
			get;
		}
		#endregion

		#region functions
		/// <summary>
		/// Rebuilds the six shared-photograph rehearsal rows from fixed identifiers.
		/// </summary>
		public static SharedPhotoFixtures Create()
		{
			Guid russellResourceId = FixtureIds.Create(0xF070, 1);
			Guid joeyResourceId = FixtureIds.Create(0xF070, 2);
			FixtureCode photoX = FixtureCode.FromSeed("shared-photo-x", 29, 0x5A);
			Guid bookmarkB = FixtureIds.Create(0xF070, 3);
			Guid bookmarkD = FixtureIds.Create(0xF070, 4);

			SharedPhotoRow[] rows = new SharedPhotoRow[]
			{
				new SharedPhotoRow(
					SharedPhotoSteps.StopAfterDepositBeforeRecord,
					"A catalog scan cannot safely remove pending content. Reconcile pending work first.",
					true,
					false,
					false,
					false
				),
				new SharedPhotoRow(
					SharedPhotoSteps.RecordBeforeCreate,
					"Charlie must preserve X. After restore Dana can finish creation without uploading again.",
					true,
					true,
					false,
					false
				),
				new SharedPhotoRow(
					SharedPhotoSteps.DeleteThenDestroy,
					"Delete retains Joey's claim. Destroy ends it. Joey stays unavailable on restore while Russell can still retrieve X.",
					false,
					true,
					true,
					true
				),
				new SharedPhotoRow(
					SharedPhotoSteps.UnexpectedDisappearance,
					"Refresh destruction evidence. Report missing required content even though Joey's destruction exists.",
					true,
					true,
					true,
					true
				),
				new SharedPhotoRow(
					SharedPhotoSteps.FinalClaimDestroyDuringTransfer,
					"Test both a missing source and a late destination write. Reconcile in-flight transfers and remove unclaimed copies. Never classify an unexplained miss as intentional.",
					false,
					false,
					true,
					false
				),
				new SharedPhotoRow(
					SharedPhotoSteps.RestoreBAfterLaterRemovalD,
					"Honor the removal before exposure. Record B, D, supporting evidence and any unresolved copies independently. No claim of complete removal while a managed copy is offline.",
					false,
					false,
					true,
					false
				)
			};

			return new SharedPhotoFixtures(
				russellResourceId,
				joeyResourceId,
				photoX,
				bookmarkB,
				bookmarkD,
				rows
			);
		}
		#endregion
	}

	/// <summary>
	/// Stable names for the six shared-photograph table rows.
	/// </summary>
	public static class SharedPhotoSteps
	{
		#region constants
		public const string StopAfterDepositBeforeRecord = "stop-after-deposit-before-record";
		public const string RecordBeforeCreate = "record-before-create";
		public const string DeleteThenDestroy = "delete-then-destroy";
		public const string UnexpectedDisappearance = "unexpected-disappearance";
		public const string FinalClaimDestroyDuringTransfer = "final-claim-destroy-during-transfer";
		public const string RestoreBAfterLaterRemovalD = "restore-b-after-later-removal-d";
		#endregion
	}

	/// <summary>
	/// One shared-photograph rehearsal row and its expected claims.
	/// </summary>
	public sealed class SharedPhotoRow
	{
		#region constructors
		public SharedPhotoRow(
			string step,
			string expectedResult,
			bool pendingDepositMustSurviveScan,
			bool charlieMustPreserveX,
			bool joeyClaimEnded,
			bool russellClaimRemains
		)
		{
			if(string.IsNullOrWhiteSpace(step))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(step));

			if(string.IsNullOrWhiteSpace(expectedResult))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(expectedResult));

			Step = step;
			ExpectedResult = expectedResult;
			PendingDepositMustSurviveScan = pendingDepositMustSurviveScan;
			CharlieMustPreserveX = charlieMustPreserveX;
			JoeyClaimEnded = joeyClaimEnded;
			RussellClaimRemains = russellClaimRemains;
		}
		#endregion

		#region properties
		public string Step
		{
			get;
		}

		public string ExpectedResult
		{
			get;
		}

		public bool PendingDepositMustSurviveScan
		{
			get;
		}

		public bool CharlieMustPreserveX
		{
			get;
		}

		public bool JoeyClaimEnded
		{
			get;
		}

		public bool RussellClaimRemains
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// Transfer sub-cases for destroying the final claim during copy.
	/// </summary>
	public static class SharedPhotoTransferCases
	{
		#region constants
		public const string MissingSource = "missing-source";
		public const string LateDestinationWrite = "late-destination-write";
		#endregion
	}
}
