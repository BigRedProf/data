using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Log
{
	internal static class LogTestHelpers
	{
		#region constants
		public static readonly Guid PrimaryLogId = new Guid("11111111-1111-1111-1111-111111111111");
		public static readonly Guid SecondaryLogId = new Guid("22222222-2222-2222-2222-222222222222");
		#endregion

		#region functions
		public static LogDefinition CreateDefinition(
			Guid logId,
			long segmentCapacityBits,
			int integrityVersion = LogIntegrityProfile.CurrentVersion
		)
		{
			// segmentCapacityBits is accepted (and ignored) here so Memory and Disk
			// callers share one signature; Disk callers also pass it on to the
			// provider's create call, which is where it actually takes effect now.
			return new LogDefinition(logId, integrityVersion);
		}

		public static Code EmptyToken()
		{
			return new Code(0);
		}

		public static async Task<ILog> CreateLogAsync(
			MemoryLogProvider provider,
			Guid logId,
			long segmentCapacityBits,
			Code writerToken,
			int integrityVersion = LogIntegrityProfile.CurrentVersion
		)
		{
			LogDefinition definition = CreateDefinition(logId, segmentCapacityBits, integrityVersion);
			return await provider.CreateLogAsync(definition, writerToken);
		}

		public static string ToHex(byte[] bytes)
		{
			char[] chars = new char[bytes.Length * 2];
			for(int i = 0; i < bytes.Length; ++i)
			{
				int value = bytes[i];
				chars[i * 2] = GetHexChar(value >> 4);
				chars[(i * 2) + 1] = GetHexChar(value & 0x0F);
			}

			return new string(chars);
		}

		private static char GetHexChar(int value)
		{
			if(value < 10)
				return (char)('0' + value);

			return (char)('a' + (value - 10));
		}
		#endregion
	}
}
