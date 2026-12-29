using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;

namespace BigRedProf.Data.Storage.ChildProcessFixture
{
	/// <summary>
	/// A real, separate OS process that writes to a Disk Log and then deliberately
	/// blocks mid-append so a parent test can kill it (<c>Process.Kill</c>, not an
	/// in-process exception) and reopen the same root to prove recovery across an
	/// actual process boundary.
	/// </summary>
	public static class Program
	{
		#region static private methods
		static private async Task<int> Main(string[] args)
		{
			if(args.Length != 3)
			{
				Console.Error.WriteLine("Usage: <rootDirectory> <logId> <segmentCapacityBits>");
				return 2;
			}

			string rootDirectory = args[0];
			Guid logId = Guid.Parse(args[1]);
			long segmentCapacityBits = long.Parse(args[2]);

			LogDefinition definition = new LogDefinition(
				logId,
				segmentCapacityBits,
				LogIntegrityProfile.CurrentVersion
			);
			Code writerToken = new Code(0);
			ControllableLogFaultHook hook = new ControllableLogFaultHook();

			using(DiskLogProvider provider = new DiskLogProvider(rootDirectory, hook))
			{
				ILog log = await provider.CreateLogAsync(definition, writerToken);
				await using(ILogWriter writer = await log.OpenWriterAsync(writerToken))
				{
					await writer.AppendAsync(ChildProcessFixtureProtocol.FirstTransaction);
					Announce(ChildProcessFixtureProtocol.FirstTransactionCommittedLine);

					await writer.AppendAsync(ChildProcessFixtureProtocol.SecondTransaction);
					Announce(ChildProcessFixtureProtocol.SecondTransactionCommittedLine);

					hook.ArmPause(LogFaultPoint.BeforeAppend);
					_ = writer.AppendAsync(ChildProcessFixtureProtocol.DoomedTransaction).AsTask();
					await hook.WaitUntilReachedAsync(LogFaultPoint.BeforeAppend);

					// The doomed append is paused strictly before it mutates committed state:
					// it has been admitted but has not written a single byte. Announcing here
					// and then blocking forever hands the parent a genuinely in-flight append
					// to kill -- this process never reaches the code that would commit,
					// release the pause, or run any `using`/`await using` cleanup.
					Announce(ChildProcessFixtureProtocol.PausedLine);
					await Task.Delay(Timeout.Infinite);
				}
			}

			return 0;
		}

		static private void Announce(string line)
		{
			Console.Out.WriteLine(line);
			Console.Out.Flush();
		}
		#endregion
	}
}
