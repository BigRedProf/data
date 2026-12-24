using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Libraries;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Libraries
{
	internal static class LibraryTestHelpers
	{
		#region constants
		public const string PosterityChronicleId = "digihouse/posterity/live";
		public const string LoveLibraryId = "love";
		public const string OmahaLibraryId = "omaha";
		public const string ExternalLibraryId = "external";
		public const string RestoreLibraryId = "restore";
		public const string MemoryLogProviderKind = "memory-log";
		public const string MemoryVaultProviderKind = "memory-vault";
		public const long SegmentCapacityBits = 64;

		public static readonly Guid CopyALogId = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
		public static readonly Guid CopyBLogId = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
		public static readonly Guid CopyCLogId = new Guid("cccccccc-cccc-cccc-cccc-cccccccccccc");
		public static readonly Guid CopyDLogId = new Guid("dddddddd-dddd-dddd-dddd-dddddddddddd");
		public static readonly Guid WeatherLogId = new Guid("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
		public static readonly Guid RestoreLogId = new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff");
		#endregion

		#region functions
		public static Code EmptyToken()
		{
			return new Code(0);
		}

		public static Code WriterToken()
		{
			return new Code("1010");
		}

		public static LogDefinition CreateDefinition(Guid logId)
		{
			return new LogDefinition(logId, SegmentCapacityBits, LogIntegrityProfile.CurrentVersion);
		}

		public static async Task<ILog> CreateLogAsync(
			MemoryLogProvider provider,
			Guid logId,
			string bits
		)
		{
			ILog log = await provider.CreateLogAsync(
				CreateDefinition(logId),
				WriterToken()
			);
			if(bits.Length > 0)
			{
				await using(ILogWriter writer = await log.OpenWriterAsync(WriterToken()))
				{
					await writer.AppendAsync(new Code(bits));
				}
			}

			return log;
		}

		public static async Task<string> ReadAllBitsAsync(ILog log)
		{
			long length = await log.GetCommittedBitLengthAsync();
			if(length == 0)
				return string.Empty;

			await using(ILogReader reader = await log.OpenReaderAsync(0))
			{
				Code bits = await reader.ReadAvailableAsync((int)length);
				return bits.ToString();
			}
		}

		public static CopyMetadata CreateMetadata(
			string role,
			string label,
			bool offline,
			string verificationNotes
		)
		{
			return new CopyMetadata(role, label, offline, verificationNotes);
		}

		public static CopyBinding CreateBinding(
			string copyId,
			string logLibraryId,
			string logRef,
			string vaultLibraryId,
			string vaultRef,
			bool isDefault,
			CopyMetadata metadata
		)
		{
			return new CopyBinding(
				PosterityChronicleId,
				copyId,
				new QualifiedResourceRef(logLibraryId, logRef),
				new QualifiedResourceRef(vaultLibraryId, vaultRef),
				isDefault,
				metadata
			);
		}

		public static async Task CloseLogAsync(ILog log)
		{
			LogHandle handle = (LogHandle)log;
			await handle.Replica.DisposeAsync();
		}
		#endregion
	}
}
