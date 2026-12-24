using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using BigRedProf.Data.Storage.Vault;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VaultStore = BigRedProf.Data.Storage.Vault.Vault;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleExpeditionClaudeTests
	{
		#region unit tests
		[Fact]
		public async Task SuccessorThatReplayedBeforeTheLastCommitCanStillPublish()
		{
			ILog log = await ChronicleTestHelpers.CreateLogAsync(new MemoryLogProvider(), ChronicleTestHelpers.PrimaryLogId);
			Chronicle first = await CreateAsync(log);
			LateCommitLog racing = new LateCommitLog(
				log,
				async delegate
				{
					await PublishAsync(first, 1);
					await first.DisposeAsync();
				}
			);

			await using(Chronicle second = await Chronicle.OpenWriterAsync(racing, ChronicleTestHelpers.CreatePiedPiper(), new Code(0)))
			{
				await PublishAsync(second, 2);
				await using(IStoryteller<MutablePayload> teller = await second.GetStorytellerAsync<MutablePayload>(
					ChronicleTestHelpers.GameId,
					ChronicleTestHelpers.MutablePayloadSchemaId
				))
				{
					Assert.Equal(1, (await teller.TellAsync()).Value);
					Assert.Equal(2, (await teller.TellAsync()).Value);
				}
			}
		}

		[Fact]
		public async Task CopyThatEndsInsideATransactionRefusesAWriterByName()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog source = await ChronicleTestHelpers.CreateLogAsync(provider, ChronicleTestHelpers.PrimaryLogId);
			await using(Chronicle chronicle = await CreateAsync(source))
				await PublishAsync(chronicle, 1);

			ILog copy = await ChronicleTestHelpers.CreateLogAsync(provider, ChronicleTestHelpers.SecondaryLogId);
			int length = (int)await source.GetCommittedBitLengthAsync();
			await ChronicleTestHelpers.CopyPrefixAsync(source, copy, length - 3);
			await Assert.ThrowsAsync<ChronicleHistoryException>(
				async () => await Chronicle.OpenWriterAsync(copy, ChronicleTestHelpers.CreatePiedPiper(), new Code(0))
			);

			// The refusal released the grant, so the copy can still be finished.
			await using(ILogWriter writer = await copy.OpenWriterAsync(new Code(0)))
			{
			}
		}

		[Fact]
		public async Task HistoryRemembersEachStorysAgreement()
		{
			ILog log = await ChronicleTestHelpers.CreateLogAsync(new MemoryLogProvider(), ChronicleTestHelpers.PrimaryLogId);
			await using(Chronicle author = await CreateAsync(log))
				await PublishAsync(author, 1);

			// A stranger with the bits and Core alone.
			PiedPiper piedPiper = new PiedPiper();
			piedPiper.RegisterCorePackRats();
			await using(Chronicle stranger = await Chronicle.OpenAsync(log, piedPiper))
			{
				Guid expected = new AttributeFriendlyGuid(ChronicleTestHelpers.MutablePayloadSchemaId);
				Assert.Equal(expected, stranger.CloneTokens().FindSchemaId(ChronicleTestHelpers.GameId));
				await Assert.ThrowsAsync<ChronicleSchemaMismatchException>(
					async () => await stranger.GetStorytellerAsync<int>(ChronicleTestHelpers.GameId, CoreSchema.Int32)
				);
				Assert.Throws<ChronicleSchemaMismatchException>(
					() => stranger.CreateDraft().GetDraftScribe<int>(ChronicleTestHelpers.GameId, CoreSchema.Int32)
				);
			}
		}

		[Fact]
		public async Task PublicationsProceedWhileARecordedVideoIsReadBack()
		{
			ILog log = await ChronicleTestHelpers.CreateLogAsync(new MemoryLogProvider(), ChronicleTestHelpers.PrimaryLogId);
			await using(Chronicle chronicle = await CreateAsync(log))
			{
				SlowVaultProvider provider = new SlowVaultProvider();
				VaultStore vault = new VaultStore(provider);
				MediaPendingWork pendingWork = new MediaPendingWork();
				chronicle.AttachMedia(vault, pendingWork);
				MediaRecordingCoordinator recorder = new MediaRecordingCoordinator(chronicle, vault, pendingWork);
				MediaVerifiedEvidence evidence = recorder.DepositAndVerify(Guid.NewGuid(), new Code("10110"), null);
				ChronicleDraft draft = chronicle.CreateDraft();
				draft.GetDraftScribe<MediaResourceRecord>(
					ChronicleConstants.MediaResourceHistoryId,
					ChronicleConstants.MediaResourceRecordSchemaId
				).Scribble(MediaResourceRecord.Record(evidence.ResourceId, evidence.ContentId, evidence.BitLength, null, null));

				provider.Hold();
				Task<ChronicleBookmark> record = Task.Run(async () => await draft.PublishAsync());
				await provider.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
				await PublishAsync(chronicle, 1).WaitAsync(TimeSpan.FromSeconds(10));
				Assert.False(record.IsCompleted);

				provider.Release();
				await record.WaitAsync(TimeSpan.FromSeconds(10));
			}
		}
		#endregion

		#region private functions
		private static async Task<Chronicle> CreateAsync(ILog log)
		{
			return await Chronicle.CreateAsync(
				log,
				ChronicleTestHelpers.CreatePiedPiper(),
				new Code(0),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				new ChronicleStoryDefinition[]
				{
					new ChronicleStoryDefinition(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.GameToken,
						new AttributeFriendlyGuid(ChronicleTestHelpers.MutablePayloadSchemaId)
					)
				}
			);
		}

		private static async Task PublishAsync(Chronicle chronicle, int value)
		{
			ChronicleDraft draft = chronicle.CreateDraft();
			draft.GetDraftScribe<MutablePayload>(
				ChronicleTestHelpers.GameId,
				ChronicleTestHelpers.MutablePayloadSchemaId
			).Scribble(new MutablePayload(value));
			await draft.PublishAsync();
		}
		#endregion

		#region nested types
		private sealed class SlowVaultProvider : IVaultProvider
		{
			private readonly MemoryVaultProvider _inner = new MemoryVaultProvider();
			private readonly ManualResetEventSlim _open = new ManualResetEventSlim(true);

			public TaskCompletionSource<bool> Reached { get; } =
				new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			public void Hold() => _open.Reset();

			public void Release() => _open.Set();

			public void Retrieve(Multihash id, BitStream destination)
			{
				if(!_open.IsSet)
					Reached.TrySetResult(true);
				_open.Wait();
				_inner.Retrieve(id, destination);
			}

			public Multihash Deposit(BitStream source, long bitLength, Multihash? expected) =>
				_inner.Deposit(source, bitLength, expected);

			public bool Exists(Multihash id) => _inner.Exists(id);

			public bool Destroy(Multihash id) => _inner.Destroy(id);

			public IEnumerable<Multihash> Enumerate() => _inner.Enumerate();
		}
		#endregion
	}
}
