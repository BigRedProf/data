using System;
using System.Collections.Generic;

namespace BigRedProf.Data.Expedition.Fixtures
{
	/// <summary>
	/// Independent Charlie outbox fixtures: 13 requests, 3 attachments, a 14th request, and diagnoses.
	/// </summary>
	public sealed class CharlieOutboxFixtures
	{
		#region constructors
		private CharlieOutboxFixtures(
			IReadOnlyList<FixtureRequest> firstThirteen,
			FixtureRequest fourteenth,
			IReadOnlyList<FixtureCode> attachments,
			int payloadBitsThroughRequest13,
			int copyInterruptBitOffset,
			IReadOnlyList<string> certificationDiagnoses
		)
		{
			FirstThirteen = firstThirteen;
			Fourteenth = fourteenth;
			Attachments = attachments;
			PayloadBitsThroughRequest13 = payloadBitsThroughRequest13;
			CopyInterruptBitOffset = copyInterruptBitOffset;
			CertificationDiagnoses = certificationDiagnoses;
		}
		#endregion

		#region properties
		public IReadOnlyList<FixtureRequest> FirstThirteen
		{
			get;
		}

		public FixtureRequest Fourteenth
		{
			get;
		}

		public IReadOnlyList<FixtureCode> Attachments
		{
			get;
		}

		public int PayloadBitsThroughRequest13
		{
			get;
		}

		public int CopyInterruptBitOffset
		{
			get;
		}

		public IReadOnlyList<string> CertificationDiagnoses
		{
			get;
		}

		public int ExpectedRestoredRequestCount
		{
			get
			{
				return 13;
			}
		}

		public int ExpectedSendCount
		{
			get
			{
				return 0;
			}
		}
		#endregion

		#region functions
		/// <summary>
		/// Rebuilds the Charlie outbox catalog from fixed identifiers and payload bits.
		/// </summary>
		public static CharlieOutboxFixtures Create()
		{
			FixtureRequest[] firstThirteen = new FixtureRequest[13];
			int payloadBits = 0;
			for(int i = 0; i < 13; ++i)
			{
				int ordinal = i + 1;
				string name = "charlie-send-" + ordinal.ToString("00");
				string body = "offline-send-" + ordinal.ToString("00");
				FixtureCode payload = FixtureCode.FromUtf8(name, body);
				firstThirteen[i] = new FixtureRequest(
					FixtureIds.Create(0xC113, (ushort)ordinal),
					"Alice",
					"Outbox",
					payload,
					FixtureIds.Timestamp(100 + ordinal),
					null
				);
				payloadBits += payload.BitLength;
			}

			FixtureRequest fourteenth = new FixtureRequest(
				FixtureIds.Create(0xC113, 14),
				"Alice",
				"Outbox",
				FixtureCode.FromUtf8("charlie-send-14", "offline-send-14"),
				FixtureIds.Timestamp(114),
				null
			);

			FixtureCode attachment29 = FixtureCode.FromSeed("charlie-attachment-29", 29, 0xA5);
			FixtureCode attachmentAligned = FixtureCode.FromUtf8("charlie-attachment-aligned", "photo-bytes");
			FixtureCode attachment1003 = FixtureCode.FromSeed("charlie-attachment-1003", 1003, 0x3C);
			FixtureCode[] attachments = new FixtureCode[]
			{
				attachment29,
				attachmentAligned,
				attachment1003
			};

			int bitsBeforeRequest13 = payloadBits - firstThirteen[12].Payload.BitLength;
			int interrupt = bitsBeforeRequest13 + 5;
			if(interrupt >= payloadBits)
				throw new InvalidOperationException("Copy interrupt must fall strictly inside request 13.");

			string[] diagnoses = new string[]
			{
				CharlieDiagnoses.MissingAttachment,
				CharlieDiagnoses.CorruptedAttachment,
				CharlieDiagnoses.UnavailableVault,
				CharlieDiagnoses.DivergentSameLengthLog
			};

			return new CharlieOutboxFixtures(
				firstThirteen,
				fourteenth,
				attachments,
				payloadBits,
				interrupt,
				diagnoses
			);
		}
		#endregion
	}

	/// <summary>
	/// Distinct certification diagnoses for Charlie failure rehearsals.
	/// </summary>
	public static class CharlieDiagnoses
	{
		#region constants
		public const string MissingAttachment = "missing-attachment";
		public const string CorruptedAttachment = "corrupted-attachment";
		public const string UnavailableVault = "unavailable-vault";
		public const string DivergentSameLengthLog = "divergent-same-length-log";
		#endregion
	}
}
