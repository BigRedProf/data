using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// Independent expected-effects catalog for Dana and Alice cases A1 through A6.
	/// </summary>
	public sealed class DanaAliceFixtures
	{
		#region constructors
		private DanaAliceFixtures(
			DanaAliceA1 a1,
			DanaAliceA2 a2,
			DanaAliceA3 a3,
			DanaAliceA4 a4,
			DanaAliceA5 a5,
			DanaAliceA6 a6
		)
		{
			A1 = a1;
			A2 = a2;
			A3 = a3;
			A4 = a4;
			A5 = a5;
			A6 = a6;
		}
		#endregion

		#region properties
		public DanaAliceA1 A1
		{
			get;
		}

		public DanaAliceA2 A2
		{
			get;
		}

		public DanaAliceA3 A3
		{
			get;
		}

		public DanaAliceA4 A4
		{
			get;
		}

		public DanaAliceA5 A5
		{
			get;
		}

		public DanaAliceA6 A6
		{
			get;
		}
		#endregion

		#region functions
		/// <summary>
		/// Rebuilds the A1–A6 catalog from fixed identifiers, timestamps and payload bits.
		/// </summary>
		public static DanaAliceFixtures Create()
		{
			DanaAliceA1 a1 = CreateA1();
			DanaAliceA2 a2 = CreateA2();
			DanaAliceA3 a3 = CreateA3();
			DanaAliceA4 a4 = CreateA4();
			DanaAliceA5 a5 = CreateA5();
			DanaAliceA6 a6 = CreateA6();
			return new DanaAliceFixtures(a1, a2, a3, a4, a5, a6);
		}

		private static DanaAliceA1 CreateA1()
		{
			FixtureRequest game1 = new FixtureRequest(
				FixtureIds.Create(0xA101, 1),
				"Dana",
				"Game",
				FixtureCode.FromUtf8("a1-game-1", "touchdown-pass"),
				FixtureIds.Timestamp(1),
				null
			);
			FixtureRequest crowd = new FixtureRequest(
				FixtureIds.Create(0xA101, 2),
				"Dana",
				"Crowd",
				FixtureCode.FromUtf8("a1-crowd", "cheering"),
				FixtureIds.Timestamp(2),
				null
			);
			FixtureRequest game2 = new FixtureRequest(
				FixtureIds.Create(0xA101, 3),
				"Dana",
				"Game",
				FixtureCode.FromUtf8("a1-game-2", "extra-point"),
				FixtureIds.Timestamp(3),
				null
			);
			FixtureRequest abandoned = new FixtureRequest(
				FixtureIds.Create(0xA101, 4),
				"Dana",
				"Game",
				FixtureCode.FromUtf8("a1-abandoned", "abandoned-draft"),
				FixtureIds.Timestamp(4),
				null
			);
			FixtureCode mutatedGame1 = FixtureCode.FromUtf8("a1-game-1-mutated", "MUTATED-AFTER-PACK");

			Guid[] submissionOrder = new Guid[]
			{
				game1.RequestId,
				crowd.RequestId,
				game2.RequestId
			};
			Guid[] gameView = new Guid[]
			{
				game1.RequestId,
				game2.RequestId
			};

			return new DanaAliceA1(
				game1,
				crowd,
				game2,
				abandoned,
				mutatedGame1,
				submissionOrder,
				gameView
			);
		}

		private static DanaAliceA2 CreateA2()
		{
			Guid bookmarkB = FixtureIds.Create(0xA102, 1);
			FixtureRequest firstDana = new FixtureRequest(
				FixtureIds.Create(0xA102, 2),
				"Dana-1",
				"Users",
				FixtureCode.FromUtf8("a2-username-dana", "Dana"),
				FixtureIds.Timestamp(10),
				bookmarkB
			);
			FixtureRequest secondDana = new FixtureRequest(
				FixtureIds.Create(0xA102, 3),
				"Dana-2",
				"Users",
				FixtureCode.FromUtf8("a2-username-dana-again", "Dana"),
				FixtureIds.Timestamp(11),
				bookmarkB
			);
			FixtureRequest unrelated = new FixtureRequest(
				FixtureIds.Create(0xA102, 4),
				"RoomDana",
				"Rooms",
				FixtureCode.FromUtf8("a2-unrelated-room", "room-open"),
				FixtureIds.Timestamp(12),
				null
			);
			FixtureRequest refreshRetry = new FixtureRequest(
				FixtureIds.Create(0xA102, 5),
				"Dana-2",
				"Users",
				FixtureCode.FromUtf8("a2-username-alice", "Alice"),
				FixtureIds.Timestamp(13),
				null
			);

			return new DanaAliceA2(
				bookmarkB,
				firstDana,
				secondDana,
				unrelated,
				refreshRetry,
				"Dana"
			);
		}

		private static DanaAliceA3 CreateA3()
		{
			FixtureRequest russellFirst = new FixtureRequest(
				FixtureIds.Create(0xA103, 1),
				"UserDana",
				"Users",
				FixtureCode.FromUtf8("a3-russell-1", "Russell"),
				FixtureIds.Timestamp(20),
				null
			);
			FixtureRequest joey = new FixtureRequest(
				FixtureIds.Create(0xA103, 2),
				"UserDana",
				"Users",
				FixtureCode.FromUtf8("a3-joey", "Joey"),
				FixtureIds.Timestamp(21),
				null
			);
			FixtureRequest russellSecond = new FixtureRequest(
				FixtureIds.Create(0xA103, 3),
				"UserDana",
				"Users",
				FixtureCode.FromUtf8("a3-russell-2", "Russell"),
				FixtureIds.Timestamp(22),
				null
			);
			FixtureRequest roomDana = new FixtureRequest(
				FixtureIds.Create(0xA103, 4),
				"RoomDana",
				"Rooms",
				FixtureCode.FromUtf8("a3-room", "living-room"),
				FixtureIds.Timestamp(23),
				null
			);

			string[] acceptedNames = new string[]
			{
				"Russell",
				"Joey"
			};

			return new DanaAliceA3(
				russellFirst,
				joey,
				russellSecond,
				roomDana,
				acceptedNames,
				"Russell"
			);
		}

		private static DanaAliceA4 CreateA4()
		{
			FixtureRequest first = new FixtureRequest(
				FixtureIds.Create(0xA104, 1),
				"Dana",
				"Game",
				FixtureCode.FromUtf8("a4-first", "first-persist"),
				FixtureIds.Timestamp(30),
				null
			);
			FixtureRequest waiting = new FixtureRequest(
				FixtureIds.Create(0xA104, 2),
				"Dana",
				"Crowd",
				FixtureCode.FromUtf8("a4-waiting", "waiting-draft"),
				FixtureIds.Timestamp(31),
				null
			);

			return new DanaAliceA4(
				first,
				waiting,
				"persist-before-durability",
				"persist-after-durability-before-reply"
			);
		}

		private static DanaAliceA5 CreateA5()
		{
			FixtureCode originalToken = FixtureCode.FromBits("a5-writer-token-1", "11110000");
			FixtureCode swappedToken = FixtureCode.FromBits("a5-writer-token-2", "00001111");
			FixtureRequest authorized = new FixtureRequest(
				FixtureIds.Create(0xA105, 1),
				"Alice",
				"Game",
				FixtureCode.FromUtf8("a5-authorized", "authorized-append"),
				FixtureIds.Timestamp(40),
				null
			);
			FixtureRequest staleToken = new FixtureRequest(
				FixtureIds.Create(0xA105, 2),
				"Alice-stale",
				"Game",
				FixtureCode.FromUtf8("a5-stale-token", "stale-token-append"),
				FixtureIds.Timestamp(41),
				null
			);
			FixtureRequest staleOffset = new FixtureRequest(
				FixtureIds.Create(0xA105, 3),
				"Alice",
				"Game",
				FixtureCode.FromUtf8("a5-stale-offset", "stale-offset-append"),
				FixtureIds.Timestamp(42),
				null
			);

			return new DanaAliceA5(
				originalToken,
				swappedToken,
				authorized,
				staleToken,
				staleOffset,
				0
			);
		}

		private static DanaAliceA6 CreateA6()
		{
			Guid checkpoint = FixtureIds.Create(0xA106, 1);
			FixtureRequest projected = new FixtureRequest(
				FixtureIds.Create(0xA106, 2),
				"Bob",
				"Scoring",
				FixtureCode.FromUtf8("a6-score", "six-points"),
				FixtureIds.Timestamp(50),
				null
			);
			FixtureRequest competing = new FixtureRequest(
				FixtureIds.Create(0xA106, 3),
				"Bob-competitor",
				"Scoring",
				FixtureCode.FromUtf8("a6-score-competitor", "six-points"),
				FixtureIds.Timestamp(51),
				null
			);

			return new DanaAliceA6(
				checkpoint,
				projected,
				competing,
				"projection-before-commit",
				"projection-after-commit"
			);
		}
		#endregion
	}

	/// <summary>
	/// One synthetic publication request with a stable request ID.
	/// </summary>
	public sealed class FixtureRequest
	{
		#region constructors
		public FixtureRequest(
			Guid requestId,
			string actor,
			string storyName,
			FixtureCode payload,
			DateTime submittedAtUtc,
			Guid? expectedBookmark
		)
		{
			if(requestId == Guid.Empty)
				throw new ArgumentException("Request ID cannot be empty.", nameof(requestId));

			if(string.IsNullOrWhiteSpace(actor))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(actor));

			if(string.IsNullOrWhiteSpace(storyName))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(storyName));

			ArgumentNullException.ThrowIfNull(payload);

			if(submittedAtUtc.Kind != DateTimeKind.Utc)
				throw new ArgumentException("Timestamp must be UTC.", nameof(submittedAtUtc));

			RequestId = requestId;
			Actor = actor;
			StoryName = storyName;
			Payload = payload;
			SubmittedAtUtc = submittedAtUtc;
			ExpectedBookmark = expectedBookmark;
		}
		#endregion

		#region properties
		public Guid RequestId
		{
			get;
		}

		public string Actor
		{
			get;
		}

		public string StoryName
		{
			get;
		}

		public FixtureCode Payload
		{
			get;
		}

		public DateTime SubmittedAtUtc
		{
			get;
		}

		public Guid? ExpectedBookmark
		{
			get;
		}
		#endregion
	}

	/// <summary>
	/// A1: Game, Crowd, Game, plus an abandoned Draft.
	/// </summary>
	public sealed class DanaAliceA1
	{
		#region constructors
		public DanaAliceA1(
			FixtureRequest game1,
			FixtureRequest crowd,
			FixtureRequest game2,
			FixtureRequest abandonedDraft,
			FixtureCode mutatedGame1Payload,
			IReadOnlyList<Guid> expectedSubmissionOrder,
			IReadOnlyList<Guid> expectedGameView
		)
		{
			ArgumentNullException.ThrowIfNull(game1);
			ArgumentNullException.ThrowIfNull(crowd);
			ArgumentNullException.ThrowIfNull(game2);
			ArgumentNullException.ThrowIfNull(abandonedDraft);
			ArgumentNullException.ThrowIfNull(mutatedGame1Payload);
			ArgumentNullException.ThrowIfNull(expectedSubmissionOrder);
			ArgumentNullException.ThrowIfNull(expectedGameView);

			Game1 = game1;
			Crowd = crowd;
			Game2 = game2;
			AbandonedDraft = abandonedDraft;
			MutatedGame1Payload = mutatedGame1Payload;
			ExpectedSubmissionOrder = expectedSubmissionOrder;
			ExpectedGameView = expectedGameView;
		}
		#endregion

		#region properties
		public FixtureRequest Game1
		{
			get;
		}

		public FixtureRequest Crowd
		{
			get;
		}

		public FixtureRequest Game2
		{
			get;
		}

		public FixtureRequest AbandonedDraft
		{
			get;
		}

		public FixtureCode MutatedGame1Payload
		{
			get;
		}

		public IReadOnlyList<Guid> ExpectedSubmissionOrder
		{
			get;
		}

		public IReadOnlyList<Guid> ExpectedGameView
		{
			get;
		}

		public int ExpectedAbandonedContributionCount
		{
			get
			{
				return 0;
			}
		}
		#endregion
	}

	/// <summary>
	/// A2: concurrent username conditional publish at bookmark B.
	/// </summary>
	public sealed class DanaAliceA2
	{
		#region constructors
		public DanaAliceA2(
			Guid bookmarkB,
			FixtureRequest firstDana,
			FixtureRequest secondDana,
			FixtureRequest unrelatedPublication,
			FixtureRequest refreshRetry,
			string contestedUsername
		)
		{
			if(bookmarkB == Guid.Empty)
				throw new ArgumentException("Bookmark cannot be empty.", nameof(bookmarkB));

			ArgumentNullException.ThrowIfNull(firstDana);
			ArgumentNullException.ThrowIfNull(secondDana);
			ArgumentNullException.ThrowIfNull(unrelatedPublication);
			ArgumentNullException.ThrowIfNull(refreshRetry);

			if(string.IsNullOrWhiteSpace(contestedUsername))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(contestedUsername));

			BookmarkB = bookmarkB;
			FirstDana = firstDana;
			SecondDana = secondDana;
			UnrelatedPublication = unrelatedPublication;
			RefreshRetry = refreshRetry;
			ContestedUsername = contestedUsername;
		}
		#endregion

		#region properties
		public Guid BookmarkB
		{
			get;
		}

		public FixtureRequest FirstDana
		{
			get;
		}

		public FixtureRequest SecondDana
		{
			get;
		}

		public FixtureRequest UnrelatedPublication
		{
			get;
		}

		public FixtureRequest RefreshRetry
		{
			get;
		}

		public string ContestedUsername
		{
			get;
		}

		public int HealthyStorageWinnerCount
		{
			get
			{
				return 1;
			}
		}

		public int UnrelatedFirstFailureCount
		{
			get
			{
				return 2;
			}
		}
		#endregion
	}

	/// <summary>
	/// A3: sequential User Dana plus independent Room Dana.
	/// </summary>
	public sealed class DanaAliceA3
	{
		#region constructors
		public DanaAliceA3(
			FixtureRequest russellFirst,
			FixtureRequest joey,
			FixtureRequest russellSecond,
			FixtureRequest roomDana,
			IReadOnlyList<string> acceptedNames,
			string rejectedDuplicateName
		)
		{
			ArgumentNullException.ThrowIfNull(russellFirst);
			ArgumentNullException.ThrowIfNull(joey);
			ArgumentNullException.ThrowIfNull(russellSecond);
			ArgumentNullException.ThrowIfNull(roomDana);
			ArgumentNullException.ThrowIfNull(acceptedNames);

			if(string.IsNullOrWhiteSpace(rejectedDuplicateName))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(rejectedDuplicateName));

			RussellFirst = russellFirst;
			Joey = joey;
			RussellSecond = russellSecond;
			RoomDana = roomDana;
			AcceptedNames = acceptedNames;
			RejectedDuplicateName = rejectedDuplicateName;
		}
		#endregion

		#region properties
		public FixtureRequest RussellFirst
		{
			get;
		}

		public FixtureRequest Joey
		{
			get;
		}

		public FixtureRequest RussellSecond
		{
			get;
		}

		public FixtureRequest RoomDana
		{
			get;
		}

		public IReadOnlyList<string> AcceptedNames
		{
			get;
		}

		public string RejectedDuplicateName
		{
			get;
		}

		public int ApplicationRejectionCount
		{
			get
			{
				return 1;
			}
		}
		#endregion
	}

	/// <summary>
	/// A4: pre-durability and post-durability lost-reply crash points.
	/// </summary>
	public sealed class DanaAliceA4
	{
		#region constructors
		public DanaAliceA4(
			FixtureRequest firstPublication,
			FixtureRequest waitingDraft,
			string beforeDurabilityBoundary,
			string afterDurabilityBeforeReplyBoundary
		)
		{
			ArgumentNullException.ThrowIfNull(firstPublication);
			ArgumentNullException.ThrowIfNull(waitingDraft);

			if(string.IsNullOrWhiteSpace(beforeDurabilityBoundary))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(beforeDurabilityBoundary));

			if(string.IsNullOrWhiteSpace(afterDurabilityBeforeReplyBoundary))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(afterDurabilityBeforeReplyBoundary));

			FirstPublication = firstPublication;
			WaitingDraft = waitingDraft;
			BeforeDurabilityBoundary = beforeDurabilityBoundary;
			AfterDurabilityBeforeReplyBoundary = afterDurabilityBeforeReplyBoundary;
		}
		#endregion

		#region properties
		public FixtureRequest FirstPublication
		{
			get;
		}

		public FixtureRequest WaitingDraft
		{
			get;
		}

		public string BeforeDurabilityBoundary
		{
			get;
		}

		public string AfterDurabilityBeforeReplyBoundary
		{
			get;
		}

		public int LostReplyDurableOccurrenceCount
		{
			get
			{
				return 1;
			}
		}
		#endregion
	}

	/// <summary>
	/// A5: writer token swap and stale offset.
	/// </summary>
	public sealed class DanaAliceA5
	{
		#region constructors
		public DanaAliceA5(
			FixtureCode originalWriterToken,
			FixtureCode swappedWriterToken,
			FixtureRequest authorizedAppend,
			FixtureRequest staleTokenAppend,
			FixtureRequest staleOffsetAppend,
			int staleOffset
		)
		{
			ArgumentNullException.ThrowIfNull(originalWriterToken);
			ArgumentNullException.ThrowIfNull(swappedWriterToken);
			ArgumentNullException.ThrowIfNull(authorizedAppend);
			ArgumentNullException.ThrowIfNull(staleTokenAppend);
			ArgumentNullException.ThrowIfNull(staleOffsetAppend);

			if(staleOffset < 0)
				throw new ArgumentOutOfRangeException(nameof(staleOffset));

			OriginalWriterToken = originalWriterToken;
			SwappedWriterToken = swappedWriterToken;
			AuthorizedAppend = authorizedAppend;
			StaleTokenAppend = staleTokenAppend;
			StaleOffsetAppend = staleOffsetAppend;
			StaleOffset = staleOffset;
		}
		#endregion

		#region properties
		public FixtureCode OriginalWriterToken
		{
			get;
		}

		public FixtureCode SwappedWriterToken
		{
			get;
		}

		public FixtureRequest AuthorizedAppend
		{
			get;
		}

		public FixtureRequest StaleTokenAppend
		{
			get;
		}

		public FixtureRequest StaleOffsetAppend
		{
			get;
		}

		public int StaleOffset
		{
			get;
		}

		public bool PartialFollowerMaySelfPromote
		{
			get
			{
				return false;
			}
		}
		#endregion
	}

	/// <summary>
	/// A6: projection rollback and competing worker.
	/// </summary>
	public sealed class DanaAliceA6
	{
		#region constructors
		public DanaAliceA6(
			Guid oldCheckpoint,
			FixtureRequest projectedTransaction,
			FixtureRequest competingWorker,
			string beforeCommitBoundary,
			string afterCommitBoundary
		)
		{
			if(oldCheckpoint == Guid.Empty)
				throw new ArgumentException("Checkpoint cannot be empty.", nameof(oldCheckpoint));

			ArgumentNullException.ThrowIfNull(projectedTransaction);
			ArgumentNullException.ThrowIfNull(competingWorker);

			if(string.IsNullOrWhiteSpace(beforeCommitBoundary))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(beforeCommitBoundary));

			if(string.IsNullOrWhiteSpace(afterCommitBoundary))
				throw new ArgumentException("Value cannot be null or whitespace.", nameof(afterCommitBoundary));

			OldCheckpoint = oldCheckpoint;
			ProjectedTransaction = projectedTransaction;
			CompetingWorker = competingWorker;
			BeforeCommitBoundary = beforeCommitBoundary;
			AfterCommitBoundary = afterCommitBoundary;
		}
		#endregion

		#region properties
		public Guid OldCheckpoint
		{
			get;
		}

		public FixtureRequest ProjectedTransaction
		{
			get;
		}

		public FixtureRequest CompetingWorker
		{
			get;
		}

		public string BeforeCommitBoundary
		{
			get;
		}

		public string AfterCommitBoundary
		{
			get;
		}

		public int ExpectedEffectSetCount
		{
			get
			{
				return 1;
			}
		}
		#endregion
	}
}
