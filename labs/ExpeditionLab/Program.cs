using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.ExpeditionLab
{
	/// <summary>
	/// Measures how Expedition costs grow with the length of the history.
	/// Usage: lab publish|disk|read|quiet|tail|booleans|large|handoff|hostage|rollback
	/// </summary>
	internal static class Program
	{
		#region constants
		private const int PayloadBytes = 200;
		private const int BooleanCount = 200;
		#endregion

		#region static fields
		private static readonly TextTrail RoomId = new TextTrail("Digihouse", "Room");
		private static readonly TextTrail QuietId = new TextTrail("Digihouse", "Quiet");
		private static readonly Code RoomToken = new Code("00000011");
		private static readonly Code QuietToken = new Code("00000100");
		private static readonly Random Random = new Random(42);
		private static int _readMaximum = 12800;
		#endregion

		#region functions
		private static async Task Main(string[] args)
		{
			if(args.Length > 1)
				_readMaximum = int.Parse(args[1]);
			switch(args[0])
			{
				case "publish":
					await PublishAsync(false, 12);
					break;
				case "disk":
					await PublishAsync(true, 12);
					break;
				case "read":
					await ReadAsync();
					break;
				case "booleans":
					await BooleansAsync();
					break;
				case "large":
					await LargeAsync();
					break;
				case "rollback":
					await RollbackAsync();
					break;
				case "quiet":
					await QuietAsync();
					break;
				case "tail":
					await TailAsync();
					break;
				case "hostage":
					await HostageAsync();
					break;
				case "handoff":
					await HandoffAsync();
					break;
				default:
					throw new ArgumentException("Unknown experiment.");
			}
		}

		private static async Task PublishAsync(bool disk, int budgetSeconds)
		{
			await using ILogReplica replica = await CreateReplicaAsync(disk);
			ILog log = new LogHandle(replica);
			await using Chronicle chronicle = await CreateChronicleAsync(log);
			Stopwatch total = Stopwatch.StartNew();
			int next = 100;
			for(int n = 1; total.Elapsed.TotalSeconds < budgetSeconds && n <= 25600; ++n)
			{
				Stopwatch one = Stopwatch.StartNew();
				await PublishOneAsync(chronicle, RoomId, PayloadBytes);
				if(n == next)
				{
					long bits = await log.GetCommittedBitLengthAsync();
					Console.WriteLine($"{(disk ? "disk" : "memory")} n={n,6} log={bits / 8192.0,8:F0} KB this-publish={one.Elapsed.TotalMilliseconds,8:F2} ms total={total.Elapsed.TotalSeconds,7:F1} s");
					next *= 2;
				}
			}
		}

		private static async Task ReadAsync()
		{
			// Build the history with raw appends so that writing does not dominate the run.
			for(int n = 100; n <= _readMaximum; n *= 2)
			{
				await using ILogReplica replica = await CreateReplicaAsync(false);
				ILog log = new LogHandle(replica);
				IPiedPiper piedPiper = CreatePiedPiper();
				await using(Chronicle seed = await CreateChronicleAsync(log))
				{
				}
				ChronicleHistory.EnsurePackRats(piedPiper);
				await AppendRawAsync(log, piedPiper, n);

				Stopwatch open = Stopwatch.StartNew();
				await using Chronicle chronicle = await Chronicle.OpenAsync(log, piedPiper);
				open.Stop();

				Stopwatch read = Stopwatch.StartNew();
				await using IStoryteller<Code> teller = await chronicle.GetStorytellerAsync<Code>(RoomId, CoreSchema.Code);
				int count = 0;
				while(await teller.HasScribbleForMeAsync())
				{
					await teller.TellAsync();
					++count;
				}
				read.Stop();
				Console.WriteLine($"read n={count,5} log={await log.GetCommittedBitLengthAsync() / 8192.0,6:F0} KB open={open.Elapsed.TotalMilliseconds,8:F1} ms tell-one-story={read.Elapsed.TotalMilliseconds,9:F1} ms");
			}
		}

		private static async Task QuietAsync()
		{
			// What does it cost to read a Story with one scribble inside a busy Chronicle?
			foreach(int n in new int[] { 1600, 3200, 6400 })
			{
				await using ILogReplica replica = await CreateReplicaAsync(false);
				ILog log = new LogHandle(replica);
				IPiedPiper piedPiper = CreatePiedPiper();
				await using(Chronicle seed = await CreateChronicleAsync(log))
					await PublishOneAsync(seed, QuietId, 10);
				ChronicleHistory.EnsurePackRats(piedPiper);
				await AppendRawAsync(log, piedPiper, n);
				await using Chronicle chronicle = await Chronicle.OpenAsync(log, piedPiper);
				Stopwatch stopwatch = Stopwatch.StartNew();
				await using IStoryteller<Code> teller = await chronicle.GetStorytellerAsync<Code>(QuietId, CoreSchema.Code);
				int count = 0;
				while(await teller.HasScribbleForMeAsync())
				{
					await teller.TellAsync();
					++count;
				}
				Console.WriteLine($"quiet: {count} scribble among {n,5} busy transactions = {stopwatch.Elapsed.TotalMilliseconds,7:F1} ms");
			}
		}

		private static async Task BooleansAsync()
		{
			await using ILogReplica replica = await CreateReplicaAsync(true);
			ILog log = new LogHandle(replica);
			Story story = new Story(log, CreatePiedPiper());
			await using ILogWriter writer = await log.OpenWriterAsync(new Code(0));
			IScribe<bool> scribe = story.GetScribe<bool>(writer, CoreSchema.Boolean);
			Stopwatch stopwatch = Stopwatch.StartNew();
			for(int i = 0; i < BooleanCount; ++i)
				await scribe.ScribbleAsync((i & 1) == 0);
			Console.WriteLine($"booleans: {BooleanCount} scribbles = {await log.GetCommittedBitLengthAsync()} bits in {stopwatch.Elapsed.TotalSeconds:F1} s on disk");
		}

		private static async Task LargeAsync()
		{
			for(int kilobytes = 16; kilobytes <= 256; kilobytes *= 2)
			{
				await using ILogReplica replica = await CreateReplicaAsync(false);
				ILog log = new LogHandle(replica);
				await using(Chronicle chronicle = await CreateChronicleAsync(log))
				{
					await PublishOneAsync(chronicle, RoomId, kilobytes * 1024);
				}
				Stopwatch stopwatch = Stopwatch.StartNew();
				await using Chronicle reopened = await Chronicle.OpenAsync(log, CreatePiedPiper());
				Console.WriteLine($"large: one {kilobytes,4} KB scribble, reopen={stopwatch.Elapsed.TotalMilliseconds,8:F0} ms");
			}
		}

		private static async Task RollbackAsync()
		{
			// One flipped bit in the manifest. Does reopening notice?
			string root = Path.Combine(Path.GetTempPath(), "expedition-lab", Guid.NewGuid().ToString("N"));
			LogDefinition definition = new LogDefinition(Guid.NewGuid(), 4096, LogIntegrityProfile.CurrentVersion);
			long acknowledged;
			using(DiskLogProvider provider = new DiskLogProvider(root))
			await using(ILogReplica replica = await provider.CreateAsync(definition, new Code(0)))
			await using(ILogWriter writer = await new LogHandle(replica).OpenWriterAsync(new Code(0)))
			{
				await writer.AppendAsync(RandomCode(32));
				acknowledged = await writer.AppendAsync(RandomCode(32));
			}
			string manifest = Directory.GetFiles(root, "manifest", SearchOption.AllDirectories)[0];
			byte[] original = File.ReadAllBytes(manifest);
			int silent = 0;
			int detected = 0;
			int lost = 0;
			for(int bit = 0; bit < original.Length * 8; ++bit)
			{
				byte[] damaged = (byte[])original.Clone();
				damaged[bit / 8] ^= (byte)(1 << (bit % 8));
				File.WriteAllBytes(manifest, damaged);
				try
				{
					using DiskLogProvider provider = new DiskLogProvider(root);
					await using ILogReplica replica = await provider.OpenAsync(definition.LogId);
					long length = await replica.GetCommittedBitLengthAsync();
					++silent;
					if(length < acknowledged)
						++lost;
				}
				catch(LogException)
				{
					++detected;
				}
			}
			Console.WriteLine($"rollback: {original.Length * 8} single-bit manifest flips. detected={detected} opened-anyway={silent} of-which-lost-acknowledged-bits={lost}");
		}

		private static async Task TailAsync()
		{
			// Appends 200 bytes to a disk Log whose open segment already holds some content.
			foreach(int megabytes in new int[] { 0, 1, 2, 4 })
			{
				await using ILogReplica replica = await CreateReplicaAsync(true);
				ILog log = new LogHandle(replica);
				await using ILogWriter writer = await log.OpenWriterAsync(new Code(0));
				if(megabytes > 0)
					await writer.AppendAsync(RandomCode(megabytes * 1024 * 1024));
				Stopwatch stopwatch = Stopwatch.StartNew();
				for(int i = 0; i < 5; ++i)
					await writer.AppendAsync(RandomCode(PayloadBytes));
				Console.WriteLine($"tail: 200-byte append onto a {megabytes} MB open segment = {stopwatch.Elapsed.TotalMilliseconds / 5,8:F1} ms");
			}
		}

		private static async Task HostageAsync()
		{
			// Does recording one video delay an unrelated room event?
			foreach(int megabytes in new int[] { 1, 4, 8 })
			{
				await using ILogReplica replica = await CreateReplicaAsync(false);
				await using Chronicle chronicle = await CreateChronicleAsync(new LogHandle(replica));
				VaultStore vault = new VaultStore(new MemoryVaultProvider());
				MediaPendingWork pendingWork = new MediaPendingWork();
				chronicle.AttachMedia(vault, pendingWork);
				MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(chronicle, vault, pendingWork);
				Guid resourceId = Guid.NewGuid();
				MediaVerifiedEvidence evidence = recorder.DepositAndVerify(resourceId, RandomCode(megabytes * 1024 * 1024), null);
				Task record = Task.Run(async delegate { await recorder.RecordAsync(evidence, null); });
				double worst = 0;
				int published = 0;
				while(!record.IsCompleted)
				{
					Stopwatch stopwatch = Stopwatch.StartNew();
					await PublishOneAsync(chronicle, RoomId, 10);
					worst = Math.Max(worst, stopwatch.Elapsed.TotalMilliseconds);
					++published;
					await Task.Delay(20);
				}
				Console.WriteLine($"hostage: worst room event while a {megabytes} MB video is recorded = {worst,8:F1} ms ({published} published)");
				await record;
			}
		}

		private static async Task HandoffAsync()
		{
			// Alice 2 replays, Alice 1 commits once more and releases, Alice 2 acquires.
			await using ILogReplica replica = await CreateReplicaAsync(false);
			ILog log = new LogHandle(replica);
			Chronicle first = await CreateChronicleAsync(log);
			LateCommitLog racing = new LateCommitLog(log, async delegate
			{
				await PublishOneAsync(first, RoomId, 10);
				await first.DisposeAsync();
			});
			await using Chronicle second = await Chronicle.OpenWriterAsync(racing, CreatePiedPiper(), new Code(0));
			for(int attempt = 1; attempt <= 3; ++attempt)
			{
				try
				{
					await PublishOneAsync(second, RoomId, 10);
					Console.WriteLine($"handoff: attempt {attempt} published");
				}
				catch(Exception exception)
				{
					Console.WriteLine($"handoff: attempt {attempt} {exception.GetType().Name}: {exception.Message}");
				}
			}
		}

		private static async Task AppendRawAsync(ILog log, IPiedPiper piedPiper, int count)
		{
			await using ILogWriter writer = await log.OpenWriterAsync(new Code(0));
			Story story = new Story(log, piedPiper);
			IScribe<ChronicleTransaction> scribe = story.GetScribe<ChronicleTransaction>(writer, ChronicleConstants.TransactionSchemaId);
			for(int i = 0; i < count; ++i)
			{
				Code scribble = ChronicleBitCodec.PackModel(piedPiper.GetPackRat<Code>(CoreSchema.Code), RandomCode(PayloadBytes));
				ChronicleEntry entry = new ChronicleEntry(RoomToken, RoomId, scribble);
				await scribe.ScribbleAsync(new ChronicleTransaction(new ChronicleEntry[] { entry }));
			}
		}

		private static async Task PublishOneAsync(Chronicle chronicle, TextTrail storyId, int bytes)
		{
			ChronicleDraft draft = chronicle.CreateDraft();
			draft.GetDraftScribe<Code>(storyId, CoreSchema.Code).Scribble(RandomCode(bytes));
			await draft.PublishAsync();
		}

		private static Code RandomCode(int bytes)
		{
			byte[] buffer = new byte[bytes];
			Random.NextBytes(buffer);
			return new Code(buffer);
		}

		private static IPiedPiper CreatePiedPiper()
		{
			PiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterCorePackRats();
			return piedPiper;
		}

		private static async Task<Chronicle> CreateChronicleAsync(ILog log)
		{
			return await Chronicle.CreateAsync(
				log,
				CreatePiedPiper(),
				new Code(0),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				new ChronicleStoryDefinition[]
				{
					new ChronicleStoryDefinition(RoomId, RoomToken, new AttributeFriendlyGuid(CoreSchema.Code)),
					new ChronicleStoryDefinition(QuietId, QuietToken)
				}
			);
		}

		private static async Task<ILogReplica> CreateReplicaAsync(bool disk)
		{
			// 64 MiB of content per segment. The proposal discusses segments of 1 GiB.
			LogDefinition definition = new LogDefinition(Guid.NewGuid(), 64L * 1024 * 1024 * 8, LogIntegrityProfile.CurrentVersion);
			ILogProvider provider = disk
				? new DiskLogProvider(Path.Combine(Path.GetTempPath(), "expedition-lab", Guid.NewGuid().ToString("N")))
				: new MemoryLogProvider();
			return await provider.CreateAsync(definition, new Code(0));
		}
		#endregion
	}
}
