using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Stories;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleGenesisTests
	{
		#region genesis tests
		[Fact]
		public async Task CreateWithoutInitialDefinitionsInstallsMediaResourceHistory()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
				Code mediaToken;
				Assert.True(
					chronicle.TryResolveToken(
						ChronicleConstants.MediaResourceHistoryId,
						out mediaToken
					)
				);
				Assert.Equal(ChronicleConstants.DefaultMediaResourceHistoryToken, mediaToken);
				Assert.Equal(2, chronicle.GetBindingCount());
				Assert.True(await log.GetCommittedBitLengthAsync() > 0);
			}
		}

		[Fact]
		public async Task CreateWithInitialDefinitionsInstallsApplicationBindings()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle chronicle = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
				Code gameToken;
				Assert.True(chronicle.TryResolveToken(ChronicleTestHelpers.GameId, out gameToken));
				Assert.Equal(ChronicleTestHelpers.GameToken, gameToken);
				Assert.Equal(4, chronicle.GetBindingCount());
			}
		}

		[Fact]
		public async Task PartialGenesisWaitsWithoutInstallingBindings()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog source = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			await using(Chronicle created = await Chronicle.CreateAsync(
				source,
				piedPiper,
				ChronicleTestHelpers.EmptyToken()
			))
			{
			}

			long genesisLength = await source.GetCommittedBitLengthAsync();
			Assert.True(genesisLength > 1);

			ILog follower = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.SecondaryLogId
			);
			int partialCount = (int)(genesisLength / 2);
			if(partialCount < 1)
				partialCount = 1;
			await ChronicleTestHelpers.CopyPrefixAsync(source, follower, partialCount);

			using(CancellationTokenSource cancellation = new CancellationTokenSource())
			{
				Task<Chronicle> openTask = Chronicle.OpenAsync(
					follower,
					piedPiper,
					cancellation.Token
				).AsTask();
				Assert.False(openTask.IsCompleted);

				LogHandle sourceHandle = (LogHandle)source;
				Code remainder = await sourceHandle.Replica.ReadExactlyAsync(
					partialCount,
					(int)(genesisLength - partialCount)
				);
				await using(ILogWriter writer = await follower.OpenWriterAsync(
					ChronicleTestHelpers.EmptyToken()
				))
				{
					await writer.AppendAsync(remainder);
				}

				Chronicle opened = await openTask;
				await using(opened)
				{
					Code mediaToken;
					Assert.True(
						opened.TryResolveToken(
							ChronicleConstants.MediaResourceHistoryId,
							out mediaToken
						)
					);
				}
			}
		}

		[Fact]
		public async Task CompleteFirstTransactionMissingMediaResourceHistoryIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			ChronicleHistory.EnsurePackRats(piedPiper);

			ChronicleStoryDefinition gameDefinition = new ChronicleStoryDefinition(
				ChronicleTestHelpers.GameId,
				ChronicleTestHelpers.GameToken,
				new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
			);
			Code scribble = ChronicleTestHelpers.PackModel(
				piedPiper,
				gameDefinition,
				ChronicleConstants.StoryDefinitionSchemaId
			);
			ChronicleTransaction transaction = new ChronicleTransaction(
				new ChronicleEntry[]
				{
					new ChronicleEntry(
						ChronicleConstants.StoryDefinitionsToken,
						ChronicleConstants.StoryDefinitionsId,
						scribble
					)
				}
			);

			Story story = new Story(log, piedPiper);
			await using(ILogWriter writer = await log.OpenWriterAsync(
				ChronicleTestHelpers.EmptyToken()
			))
			{
				IScribe<ChronicleTransaction> scribe = story.GetScribe<ChronicleTransaction>(
					writer,
					ChronicleConstants.TransactionSchemaId
				);
				await scribe.ScribbleAsync(transaction);
			}

			await Assert.ThrowsAsync<ChronicleGenesisException>(
				async () =>
				{
					await Chronicle.OpenAsync(log, piedPiper);
				}
			);
		}

		[Fact]
		public async Task ConflictingGenesisBindingsAreRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();
			ChronicleHistory.EnsurePackRats(piedPiper);

			ChronicleStoryDefinition media = new ChronicleStoryDefinition(
				ChronicleConstants.MediaResourceHistoryId,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				new Guid(ChronicleConstants.MediaResourceRecordSchemaId)
			);
			ChronicleStoryDefinition conflict = new ChronicleStoryDefinition(
				ChronicleTestHelpers.GameId,
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
			);
			Code mediaScribble = ChronicleTestHelpers.PackModel(
				piedPiper,
				media,
				ChronicleConstants.StoryDefinitionSchemaId
			);
			Code conflictScribble = ChronicleTestHelpers.PackModel(
				piedPiper,
				conflict,
				ChronicleConstants.StoryDefinitionSchemaId
			);
			ChronicleTransaction transaction = new ChronicleTransaction(
				new ChronicleEntry[]
				{
					new ChronicleEntry(
						ChronicleConstants.StoryDefinitionsToken,
						null,
						mediaScribble
					),
					new ChronicleEntry(
						ChronicleConstants.StoryDefinitionsToken,
						null,
						conflictScribble
					)
				}
			);

			Story story = new Story(log, piedPiper);
			await using(ILogWriter writer = await log.OpenWriterAsync(
				ChronicleTestHelpers.EmptyToken()
			))
			{
				IScribe<ChronicleTransaction> scribe = story.GetScribe<ChronicleTransaction>(
					writer,
					ChronicleConstants.TransactionSchemaId
				);
				await scribe.ScribbleAsync(transaction);
			}

			await Assert.ThrowsAsync<ChronicleGenesisException>(
				async () =>
				{
					await Chronicle.OpenAsync(log, piedPiper);
				}
			);
		}

		[Fact]
		public async Task ReopenStartsWithOnlyTheUniversalStoryDefinitionsBinding()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog log = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle created = await Chronicle.CreateAsync(
				log,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				ChronicleTestHelpers.GameAndCrowdDefinitions()
			))
			{
			}

			await using(Chronicle reopened = await Chronicle.OpenAsync(log, piedPiper))
			{
				Code definitionsToken;
				Assert.True(
					reopened.TryResolveToken(
						ChronicleConstants.StoryDefinitionsId,
						out definitionsToken
					)
				);
				Assert.Equal(ChronicleConstants.StoryDefinitionsToken, definitionsToken);

				Code gameToken;
				Assert.True(
					reopened.TryResolveToken(
						new TextTrail("Football", "Game"),
						out gameToken
					)
				);
				Assert.Equal(ChronicleTestHelpers.GameToken, gameToken);
				Assert.Equal(4, reopened.GetBindingCount());
			}
		}
		#endregion
	}
}
