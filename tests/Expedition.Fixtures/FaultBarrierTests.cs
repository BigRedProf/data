using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Expedition.Fixtures.Test
{
	public class FaultBarrierTests
	{
		#region tests
		[Fact]
		public async Task Pause_DoesNotCompleteUntilRelease()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);

				Task reach = barrier.ReachAsync("persist");
				await barrier.WaitForArrivalAsync("persist");

				Assert.False(reach.IsCompleted);

				barrier.Release("persist");
				await reach;
				Assert.True(reach.IsCompletedSuccessfully);
			}
		}

		[Fact]
		public async Task Fail_InjectsFailureAtNamedBoundary()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Fail);

				FaultBarrierFailedException exception = await Assert.ThrowsAsync<FaultBarrierFailedException>(
					() => barrier.ReachAsync("persist")
				);
				Assert.Equal("persist", exception.BoundaryName);
			}
		}

		[Fact]
		public async Task Fail_WhilePaused_AbortsTheWaiter()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				Task reach = barrier.ReachAsync("persist");
				await barrier.WaitForArrivalAsync("persist");

				barrier.Fail("persist");
				FaultBarrierFailedException exception = await Assert.ThrowsAsync<FaultBarrierFailedException>(
					() => reach
				);
				Assert.Equal("persist", exception.BoundaryName);
			}
		}

		[Fact]
		public async Task Kill_AbortsTheNamedBoundary()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("copy", FaultBarrierMode.Kill);

				FaultBarrierKilledException exception = await Assert.ThrowsAsync<FaultBarrierKilledException>(
					() => barrier.ReachAsync("copy")
				);
				Assert.Equal("copy", exception.BoundaryName);
			}
		}

		[Fact]
		public async Task Kill_WhilePaused_AbortsTheWaiter()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("copy", FaultBarrierMode.Pause);
				Task reach = barrier.ReachAsync("copy");
				await barrier.WaitForArrivalAsync("copy");

				barrier.Kill("copy");
				FaultBarrierKilledException exception = await Assert.ThrowsAsync<FaultBarrierKilledException>(
					() => reach
				);
				Assert.Equal("copy", exception.BoundaryName);
			}
		}

		[Fact]
		public async Task Timeout_ProtectsAForgottenPause()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromMilliseconds(200)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				await Assert.ThrowsAsync<TimeoutException>(
					() => barrier.ReachAsync("persist")
				);
			}
		}

		[Fact]
		public async Task Cancel_ReleasesAPausedWaiter()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				using(CancellationTokenSource cancellation = new CancellationTokenSource())
				{
					Task reach = barrier.ReachAsync("persist", cancellation.Token);
					await barrier.WaitForArrivalAsync("persist");
					cancellation.Cancel();
					await Assert.ThrowsAnyAsync<OperationCanceledException>(
						() => reach
					);
				}
			}
		}

		[Fact]
		public async Task Dispose_CancelsAPausedWaiter()
		{
			FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5));
			barrier.Script("persist", FaultBarrierMode.Pause);
			Task reach = barrier.ReachAsync("persist");
			await barrier.WaitForArrivalAsync("persist");

			barrier.Dispose();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(
				() => reach
			);
		}

		[Fact]
		public async Task OverlappingPauses_OneReleaseCompletesOnlyTheOldestVisit()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				barrier.Script("persist", FaultBarrierMode.Pause);

				Task firstVisit = barrier.ReachAsync("persist");
				await barrier.WaitForArrivalAsync("persist");
				Task secondVisit = barrier.ReachAsync("persist");
				await barrier.WaitForArrivalAsync("persist");

				Assert.False(firstVisit.IsCompleted);
				Assert.False(secondVisit.IsCompleted);

				barrier.Release("persist");
				await firstVisit;
				Assert.True(firstVisit.IsCompletedSuccessfully);
				Assert.False(secondVisit.IsCompleted);

				barrier.Release("persist");
				await secondVisit;
				Assert.True(secondVisit.IsCompletedSuccessfully);
			}
		}

		[Fact]
		public async Task OverlappingPauses_CancelingOneVisitLeavesTheOtherPaused()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				barrier.Script("persist", FaultBarrierMode.Pause);

				Task firstVisit = barrier.ReachAsync("persist");
				await barrier.WaitForArrivalAsync("persist");

				using(CancellationTokenSource cancellation = new CancellationTokenSource())
				{
					Task secondVisit = barrier.ReachAsync("persist", cancellation.Token);
					await barrier.WaitForArrivalAsync("persist");

					cancellation.Cancel();
					await Assert.ThrowsAnyAsync<OperationCanceledException>(
						() => secondVisit
					);

					Assert.False(firstVisit.IsCompleted);

					barrier.Release("persist");
					await firstVisit;
					Assert.True(firstVisit.IsCompletedSuccessfully);
				}
			}
		}

		[Fact]
		public async Task ArrivalWaiters_EachConsumeADistinctVisit()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				barrier.Script("persist", FaultBarrierMode.Pause);

				Task firstWaiter = barrier.WaitForArrivalAsync("persist");
				Task secondWaiter = barrier.WaitForArrivalAsync("persist");
				Assert.False(firstWaiter.IsCompleted);
				Assert.False(secondWaiter.IsCompleted);

				Task firstVisit = barrier.ReachAsync("persist");
				await firstWaiter;
				Assert.True(firstWaiter.IsCompletedSuccessfully);
				Assert.False(secondWaiter.IsCompleted);

				Task secondVisit = barrier.ReachAsync("persist");
				await secondWaiter;
				Assert.True(secondWaiter.IsCompletedSuccessfully);

				barrier.Release("persist");
				barrier.Release("persist");
				await firstVisit;
				await secondVisit;
			}
		}

		[Fact]
		public async Task ArrivalWaiters_CancelingOneLeavesTheOtherWaiting()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);

				using(CancellationTokenSource cancellation = new CancellationTokenSource())
				{
					Task canceledWaiter = barrier.WaitForArrivalAsync("persist", cancellation.Token);
					Task remainingWaiter = barrier.WaitForArrivalAsync("persist");
					Assert.False(canceledWaiter.IsCompleted);
					Assert.False(remainingWaiter.IsCompleted);

					cancellation.Cancel();
					await Assert.ThrowsAnyAsync<OperationCanceledException>(
						() => canceledWaiter
					);
					Assert.False(remainingWaiter.IsCompleted);

					Task visit = barrier.ReachAsync("persist");
					await remainingWaiter;
					Assert.True(remainingWaiter.IsCompletedSuccessfully);

					barrier.Release("persist");
					await visit;
				}
			}
		}

		[Fact]
		public async Task EarlyRelease_DoesNotSatisfyALaterPauseAtTheSameBoundary()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				barrier.Script("persist", FaultBarrierMode.Pause);
				barrier.Script("persist", FaultBarrierMode.Pause);
				barrier.Release("persist");

				await barrier.ReachAsync("persist");

				Task secondVisit = barrier.ReachAsync("persist");
				await barrier.WaitForArrivalAsync("persist");
				Assert.False(secondVisit.IsCompleted);

				barrier.Release("persist");
				await secondVisit;
				Assert.True(secondVisit.IsCompletedSuccessfully);
			}
		}

		[Fact]
		public async Task Script_AppliesNamedStepsInOrder()
		{
			using(FaultBarrier barrier = new FaultBarrier(TimeSpan.FromSeconds(5)))
			{
				FaultScript script = new FaultScript();
				script.AddStep("persist", FaultBarrierMode.Continue);
				script.AddStep("persist", FaultBarrierMode.Fail);
				barrier.Apply(script);

				await barrier.ReachAsync("persist");
				await Assert.ThrowsAsync<FaultBarrierFailedException>(
					() => barrier.ReachAsync("persist")
				);
			}
		}
		#endregion
	}
}
