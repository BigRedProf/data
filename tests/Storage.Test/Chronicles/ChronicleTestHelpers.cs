using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Threading.Tasks;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	internal static class ChronicleTestHelpers
	{
		#region constants
		public static readonly Guid PrimaryLogId = new Guid("c1c10000-0000-4000-8000-000000000001");
		public static readonly Guid SecondaryLogId = new Guid("c1c10000-0000-4000-8000-000000000002");
		public static readonly Guid ConstituentCopyLogId = new Guid("c1c10000-0000-4000-8000-000000000003");
		public const long SegmentCapacityBits = 4096;
		public const string MutablePayloadSchemaId = "c1c1aaaa-0000-4000-8000-000000000001";
		public const string ThrowingSchemaId = "c1c1aaaa-0000-4000-8000-000000000002";
		public const string ZeroBitSchemaId = "c1c1aaaa-0000-4000-8000-000000000003";
		public const string UnknownPayloadSchemaId = "c1c1aaaa-0000-4000-8000-000000000004";

		public static readonly TextTrail GameId = new TextTrail("Football", "Game");
		public static readonly TextTrail CrowdId = new TextTrail("Football", "Crowd");
		public static readonly TextTrail ScoringId = new TextTrail("Football", "Scoring");
		public static readonly Code GameToken = new Code("00000011");
		public static readonly Code CrowdToken = new Code("00000100");
		public static readonly Code ScoringToken = new Code("00000101");
		#endregion

		#region functions
		public static IPiedPiper CreatePiedPiper()
		{
			PiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterCorePackRats();
			piedPiper.RegisterPackRat(
				new MutablePayloadPackRat(piedPiper),
				MutablePayloadSchemaId
			);
			piedPiper.RegisterPackRat(
				new ThrowingPackRat(piedPiper),
				ThrowingSchemaId
			);
			piedPiper.RegisterPackRat(
				new ZeroBitPackRat(piedPiper),
				ZeroBitSchemaId
			);
			piedPiper.RegisterPackRat(
				new UnknownPayloadPackRat(piedPiper),
				UnknownPayloadSchemaId
			);
			return piedPiper;
		}

		public static Code EmptyToken()
		{
			return new Code(0);
		}

		public static Code WriterTokenA()
		{
			return new Code("11110000");
		}

		public static Code WriterTokenB()
		{
			return new Code("00001111");
		}

		public static async Task<ILog> CreateLogAsync(
			MemoryLogProvider provider,
			Guid logId
		)
		{
			return await CreateLogAsync(provider, logId, EmptyToken());
		}

		public static async Task<ILog> CreateLogAsync(
			MemoryLogProvider provider,
			Guid logId,
			Code writerToken
		)
		{
			LogDefinition definition = new LogDefinition(
				logId,
				SegmentCapacityBits,
				LogIntegrityProfile.CurrentVersion
			);
			return await provider.CreateLogAsync(definition, writerToken);
		}

		public static ChronicleStoryDefinition[] GameAndCrowdDefinitions()
		{
			return new ChronicleStoryDefinition[]
			{
				new ChronicleStoryDefinition(GameId, GameToken, new Guid(MutablePayloadSchemaId)),
				new ChronicleStoryDefinition(CrowdId, CrowdToken, new Guid(MutablePayloadSchemaId))
			};
		}

		public static async Task CopyPrefixAsync(
			ILog source,
			ILog destination,
			int bitCount
		)
		{
			if(bitCount == 0)
				return;

			LogHandle sourceHandle = (LogHandle)source;
			Code bits = await sourceHandle.Replica.ReadExactlyAsync(0, bitCount);
			await using(ILogWriter writer = await destination.OpenWriterAsync(EmptyToken()))
			{
				await writer.AppendAsync(bits);
			}
		}

		public static async Task CopyAllCommittedAsync(
			ILog source,
			ILog destination
		)
		{
			long length = await source.GetCommittedBitLengthAsync();
			if(length == 0)
				return;

			await CopyPrefixAsync(source, destination, (int)length);
		}

		public static Code PackModel<T>(
			IPiedPiper piedPiper,
			T model,
			AttributeFriendlyGuid schemaId
		)
		{
			PackRat<T> packRat = piedPiper.GetPackRat<T>(schemaId);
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

	internal sealed class MutablePayload
	{
		#region constructors
		public MutablePayload(int value)
		{
			Value = value;
		}
		#endregion

		#region fields
		public int Value;
		#endregion
	}

	internal sealed class MutablePayloadPackRat : PackRat<MutablePayload>
	{
		#region constructors
		public MutablePayloadPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			MutablePayload model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			Code bits = EncodeByte(model.Value);
			stream.WriteBits(bits);
		}

		public override MutablePayload UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			Code bits = stream.ReadBits(8);
			int value = 0;
			for(int i = 0; i < 8; ++i)
			{
				if(bits[i] == 1)
					value |= 1 << i;
			}

			return new MutablePayload(value);
		}

		private static Code EncodeByte(int value)
		{
			CodeBuilder builder = new CodeBuilder(8);
			for(int i = 0; i < 8; ++i)
			{
				if(((value >> i) & 1) == 1)
					builder[i] = 1;
				else
					builder[i] = 0;
			}

			return builder.Build();
		}
		#endregion
	}

	internal sealed class ThrowingPackRat : PackRat<int>
	{
		#region constructors
		public ThrowingPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			int model
		)
		{
			throw new InvalidOperationException("packing failed");
		}

		public override int UnpackModel(BitStream stream)
		{
			throw new InvalidOperationException("unpacking failed");
		}
		#endregion
	}

	internal sealed class ZeroBitPackRat : PackRat<int>
	{
		#region constructors
		public ZeroBitPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			int model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
		}

		public override int UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			return 0;
		}
		#endregion
	}

	internal sealed class UnknownPayloadPackRat : PackRat<Code>
	{
		#region constructors
		public UnknownPayloadPackRat(IPiedPiper piedPiper)
			: base(piedPiper)
		{
		}
		#endregion

		#region PackRat methods
		public override void PackModel(
			BitStream stream,
			Code model
		)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));
			if(model == null)
				throw new ArgumentNullException(nameof(model));

			stream.WriteBits(model);
		}

		public override Code UnpackModel(BitStream stream)
		{
			if(stream == null)
				throw new ArgumentNullException(nameof(stream));

			return stream.ReadBits(7);
		}
		#endregion
	}

	internal sealed class ChronicleCountingLog : ILog
	{
		#region fields
		private readonly ILog _inner;
		#endregion

		#region constructors
		public ChronicleCountingLog(ILog inner)
		{
			_inner = inner;
			ReadAvailableCount = 0;
			BitsRead = 0;
			WaitForContentCount = 0;
		}
		#endregion

		#region properties
		public int ReadAvailableCount
		{
			get;
			private set;
		}

		public long BitsRead
		{
			get;
			private set;
		}

		public int WaitForContentCount
		{
			get;
			private set;
		}

		public LogDefinition Definition
		{
			get
			{
				return _inner.Definition;
			}
		}

		public ILogIntegrity Integrity
		{
			get
			{
				return _inner.Integrity;
			}
		}
		#endregion

		#region methods
		public ValueTask<long> GetCommittedBitLengthAsync(
			System.Threading.CancellationToken cancellationToken = default
		)
		{
			return _inner.GetCommittedBitLengthAsync(cancellationToken);
		}

		public async ValueTask<ILogReader> OpenReaderAsync(
			long bitOffset,
			System.Threading.CancellationToken cancellationToken = default
		)
		{
			ILogReader innerReader = await _inner.OpenReaderAsync(
				bitOffset,
				cancellationToken
			).ConfigureAwait(false);
			return new ChronicleCountingLogReader(this, innerReader);
		}

		public ValueTask<ILogWriter> OpenWriterAsync(
			Code writerToken,
			System.Threading.CancellationToken cancellationToken = default
		)
		{
			return _inner.OpenWriterAsync(writerToken, cancellationToken);
		}

		internal void RecordRead(int bitCount)
		{
			ReadAvailableCount++;
			BitsRead += bitCount;
		}

		internal void RecordWaitForContent()
		{
			WaitForContentCount++;
		}
		#endregion

		#region nested types
		private sealed class ChronicleCountingLogReader : ILogReader
		{
			#region fields
			private readonly ChronicleCountingLog _log;
			private readonly ILogReader _inner;
			#endregion

			#region constructors
			public ChronicleCountingLogReader(
				ChronicleCountingLog log,
				ILogReader inner
			)
			{
				_log = log;
				_inner = inner;
			}
			#endregion

			#region properties
			public long BitOffset
			{
				get
				{
					return _inner.BitOffset;
				}
			}
			#endregion

			#region methods
			public async ValueTask<Code> ReadAvailableAsync(
				int maxBitCount,
				System.Threading.CancellationToken cancellationToken = default
			)
			{
				Code bits = await _inner.ReadAvailableAsync(
					maxBitCount,
					cancellationToken
				).ConfigureAwait(false);
				_log.RecordRead(bits.Length);
				return bits;
			}

			public ValueTask WaitForContentAsync(
				System.Threading.CancellationToken cancellationToken = default
			)
			{
				_log.RecordWaitForContent();
				return _inner.WaitForContentAsync(cancellationToken);
			}
			#endregion

			#region IAsyncDisposable methods
			public ValueTask DisposeAsync()
			{
				return _inner.DisposeAsync();
			}
			#endregion
		}
		#endregion
	}
}
