using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Chronicles;
using BigRedProf.Data.Storage.Log;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Chronicles
{
	public class ChronicleTokenTests
	{
		#region token tests
		[Fact]
		public async Task LaterStoryDefinitionsTransactionInstallsANewBinding()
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
				await chronicle.DefineTokenAsync(
					ChronicleTestHelpers.ScoringId,
					ChronicleTestHelpers.ScoringToken,
					new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
				);
				Code scoringToken;
				Assert.True(
					chronicle.TryResolveToken(
						ChronicleTestHelpers.ScoringId,
						out scoringToken
					)
				);
				Assert.Equal(ChronicleTestHelpers.ScoringToken, scoringToken);
			}
		}

		[Fact]
		public async Task ConflictInEitherDirectionIsRejected()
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
				long tail = await log.GetCommittedBitLengthAsync();
				await Assert.ThrowsAsync<ChronicleTokenConflictException>(
					async () =>
					{
						await chronicle.DefineTokenAsync(
							new TextTrail("Football", "Game"),
							new Code("00000111"),
							new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
						);
					}
				);
				await Assert.ThrowsAsync<ChronicleTokenConflictException>(
					async () =>
					{
						await chronicle.DefineTokenAsync(
							new TextTrail("Football", "Commentary"),
							ChronicleTestHelpers.GameToken,
							new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
						);
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task ReassignmentOfAnExistingBindingIsRejected()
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
				await Assert.ThrowsAsync<ChronicleTokenConflictException>(
					async () =>
					{
						await chronicle.DefineTokenAsync(
							ChronicleTestHelpers.GameId,
							ChronicleTestHelpers.CrowdToken,
							new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
						);
					}
				);
			}
		}

		[Fact]
		public async Task UnknownTextTrailLeavesTheTailUnchanged()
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
				long tail = await log.GetCommittedBitLengthAsync();
				ChronicleDraft draft = chronicle.CreateDraft();
				Assert.Throws<ChronicleUnknownStoryException>(
					() =>
					{
						draft.GetDraftScribe<bool>(
							ChronicleTestHelpers.GameId,
							CoreSchema.Boolean
						);
					}
				);
				Assert.Equal(tail, await log.GetCommittedBitLengthAsync());
			}
		}

		[Fact]
		public async Task FreshTextTrailInstancesWithIdenticalSegmentsResolveIdentically()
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
				Code first;
				Code second;
				Assert.True(
					chronicle.TryResolveToken(
						new TextTrail("Football", "Game"),
						out first
					)
				);
				Assert.True(
					chronicle.TryResolveToken(
						new TextTrail("Football", "Game"),
						out second
					)
				);
				Assert.Equal(first, second);
			}
		}

		[Fact]
		public async Task TwoChroniclesReusingTheSameTokenStayIsolated()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			ILog firstLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.PrimaryLogId
			);
			ILog secondLog = await ChronicleTestHelpers.CreateLogAsync(
				provider,
				ChronicleTestHelpers.SecondaryLogId
			);
			IPiedPiper piedPiper = ChronicleTestHelpers.CreatePiedPiper();

			await using(Chronicle first = await Chronicle.CreateAsync(
				firstLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				new ChronicleStoryDefinition[]
				{
					new ChronicleStoryDefinition(
						ChronicleTestHelpers.GameId,
						ChronicleTestHelpers.GameToken,
						new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
					)
				}
			))
			await using(Chronicle second = await Chronicle.CreateAsync(
				secondLog,
				piedPiper,
				ChronicleTestHelpers.EmptyToken(),
				ChronicleConstants.DefaultMediaResourceHistoryToken,
				new ChronicleStoryDefinition[]
				{
					new ChronicleStoryDefinition(
						ChronicleTestHelpers.CrowdId,
						ChronicleTestHelpers.GameToken,
						new Guid(ChronicleTestHelpers.MutablePayloadSchemaId)
					)
				}
			))
			{
				Code firstToken;
				Code secondToken;
				Assert.True(first.TryResolveToken(ChronicleTestHelpers.GameId, out firstToken));
				Assert.True(second.TryResolveToken(ChronicleTestHelpers.CrowdId, out secondToken));
				Assert.Equal(ChronicleTestHelpers.GameToken, firstToken);
				Assert.Equal(ChronicleTestHelpers.GameToken, secondToken);

				Code unused;
				Assert.False(first.TryResolveToken(ChronicleTestHelpers.CrowdId, out unused));
				Assert.False(second.TryResolveToken(ChronicleTestHelpers.GameId, out unused));
			}
		}
		#endregion
	}
}
