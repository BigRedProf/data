using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Stories
{
	internal static class StoryTestHelpers
	{
		#region constants
		public static readonly Guid PrimaryLogId = new Guid("11111111-1111-1111-1111-111111111111");
		public static readonly Guid SecondaryLogId = new Guid("22222222-2222-2222-2222-222222222222");
		public const long SegmentCapacityBits = 4096;
		#endregion

		#region functions
		public static IPiedPiper CreatePiedPiper()
		{
			PiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterCorePackRats();
			return piedPiper;
		}

		public static Code EmptyToken()
		{
			return new Code(0);
		}

		public static async Task<ILog> CreateLogAsync(
			MemoryLogProvider provider,
			Guid logId
		)
		{
			LogDefinition definition = new LogDefinition(
				logId,
				SegmentCapacityBits,
				LogIntegrityProfile.CurrentVersion
			);
			return await provider.CreateLogAsync(definition, EmptyToken());
		}

		public static Code PackModel<T>(
			IPiedPiper piedPiper,
			T model,
			AttributeFriendlyGuid schemaId
		)
		{
			return piedPiper.PackModel(model, schemaId);
		}

		public static Code Concatenate(params Code[] parts)
		{
			if(parts == null)
				throw new ArgumentNullException(nameof(parts));

			int totalLength = 0;
			for(int i = 0; i < parts.Length; ++i)
			{
				if(parts[i] == null)
					throw new ArgumentNullException(nameof(parts));
				totalLength = checked(totalLength + parts[i].Length);
			}

			if(totalLength == 0)
				return new Code(0);

			CodeBuilder builder = new CodeBuilder(totalLength);
			int offset = 0;
			for(int i = 0; i < parts.Length; ++i)
			{
				if(parts[i].Length == 0)
					continue;

				builder.SetRange(offset, parts[i]);
				offset += parts[i].Length;
			}

			return builder.Build();
		}

		public static Code Prefix(
			Code bits,
			int bitCount
		)
		{
			if(bits == null)
				throw new ArgumentNullException(nameof(bits));
			if(bitCount < 0 || bitCount > bits.Length)
				throw new ArgumentOutOfRangeException(nameof(bitCount));
			if(bitCount == 0)
				return new Code(0);

			return bits[0, bitCount];
		}

		public static async Task<Code> ReadLogBitsAsync(
			ILog log,
			long bitOffset,
			int bitCount
		)
		{
			LogHandle handle = (LogHandle)log;
			return await handle.Replica.ReadExactlyAsync(bitOffset, bitCount);
		}

		public static Code PackIndependently<T>(
			PackRat<T> packRat,
			T model
		)
		{
			MemoryStream memoryStream = new MemoryStream();
			StreamBitWriter bitWriter = new StreamBitWriter(memoryStream, leaveOpen: true);
			packRat.PackModel(bitWriter, model);
			bitWriter.Flush();
			int bitLength = (int)bitWriter.Position;
			bitWriter.Dispose();
			if(bitLength == 0)
			{
				memoryStream.Dispose();
				return new Code(0);
			}

			Code packed = new Code(memoryStream.ToArray(), bitLength);
			memoryStream.Dispose();
			return packed;
		}
		#endregion
	}
}
