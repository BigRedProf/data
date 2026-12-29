using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.ChildProcessFixture;
using BigRedProf.Data.Storage.Log;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	/// <summary>
	/// Disk-provider repeat of the Charlie outbox interruption, but with the follower
	/// killed as a real, separate OS process (<see cref="Process.Kill(bool)"/>) rather
	/// than an in-process <c>FaultBarrierKilledException</c>. This closes the explicit
	/// gap noted in <c>docs/expedition-rehearsals.md</c>: no earlier rehearsal started
	/// and killed a genuine child process.
	/// </summary>
	public class DiskLogChildProcessKillTests
	{
		#region child process tests
		[Fact]
		public async Task KilledChildProcessLeavesOnlyFullyCommittedTransactionsAndTheLogResumesAfterReopen()
		{
			string rootDirectory = Path.Combine(
				Path.GetTempPath(),
				"brp-disk-log-child-" + Guid.NewGuid().ToString("N")
			);
			Directory.CreateDirectory(rootDirectory);
			Guid logId = Guid.NewGuid();
			long segmentCapacityBits = 64;

			try
			{
				Process child = StartChild(rootDirectory, logId, segmentCapacityBits);
				try
				{
					string firstLine = await ReadLineWithTimeoutAsync(child);
					Assert.Equal(ChildProcessFixtureProtocol.FirstTransactionCommittedLine, firstLine);

					string secondLine = await ReadLineWithTimeoutAsync(child);
					Assert.Equal(ChildProcessFixtureProtocol.SecondTransactionCommittedLine, secondLine);

					string pausedLine = await ReadLineWithTimeoutAsync(child);
					Assert.Equal(ChildProcessFixtureProtocol.PausedLine, pausedLine);
				}
				finally
				{
					// However the try block above comes out, this real OS process must not
					// be left running: it would otherwise hang forever on its
					// Task.Delay(Infinite) and hold the Disk Log's root lock file open. This
					// is the real kill under test -- not a thrown exception inside this
					// process -- so the child never gets to run its `using`/`await using`
					// cleanup, release its pause, or complete the doomed append. The
					// recovery assertions below are what actually prove the kill landed and
					// was survived; this finally block only guarantees the process is gone
					// even when an assertion above already failed.
					if(child.HasExited == false)
						child.Kill(entireProcessTree: true);

					child.WaitForExit(TimeSpan.FromSeconds(30));
					child.Dispose();
				}

				int expectedCommittedLength =
					ChildProcessFixtureProtocol.FirstTransaction.Length
					+ ChildProcessFixtureProtocol.SecondTransaction.Length;
				Code expectedCommittedBits = new Code(
					ChildProcessFixtureProtocol.FirstTransactionBits
					+ ChildProcessFixtureProtocol.SecondTransactionBits
				);

				using(DiskLogProvider reopenedProvider = new DiskLogProvider(rootDirectory))
				{
					ILog reopenedLog = await reopenedProvider.OpenLogAsync(logId);
					Assert.Equal(
						expectedCommittedLength,
						await reopenedLog.GetCommittedBitLengthAsync()
					);

					ILogReplica replica = ((LogHandle)reopenedLog).Replica;
					Assert.Equal(
						expectedCommittedBits,
						await replica.ReadExactlyAsync(0, expectedCommittedLength)
					);

					// The log is still fully usable: a fresh writer can resume appending
					// from exactly the last fully committed transaction, with the same
					// writer token the killed process used (there is no live writer
					// session left to conflict with -- the process that held it is dead).
					Code thirdTransaction = new Code("1");
					await using(ILogWriter successor = await reopenedLog.OpenWriterAsync(new Code(0)))
					{
						long endOffset = await successor.AppendAsync(thirdTransaction);
						Assert.Equal(expectedCommittedLength + thirdTransaction.Length, endOffset);
					}

					Code expectedFinalBits = new Code(
						ChildProcessFixtureProtocol.FirstTransactionBits
						+ ChildProcessFixtureProtocol.SecondTransactionBits
						+ "1"
					);
					Assert.Equal(
						expectedFinalBits,
						await replica.ReadExactlyAsync(0, expectedCommittedLength + thirdTransaction.Length)
					);
				}
			}
			finally
			{
				TryDeleteDirectory(rootDirectory);
			}
		}
		#endregion

		#region private methods
		private static Process StartChild(string rootDirectory, Guid logId, long segmentCapacityBits)
		{
			string childDllPath = Path.Combine(
				AppContext.BaseDirectory,
				ChildProcessFixtureProtocol.ExecutableFileName
			);
			Assert.True(
				File.Exists(childDllPath),
				"Child process fixture was not found at " + childDllPath
				+ ". Expected the ProjectReference to copy its build output alongside this test assembly."
			);

			ProcessStartInfo startInfo = new ProcessStartInfo
			{
				FileName = "dotnet",
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			startInfo.ArgumentList.Add(childDllPath);
			startInfo.ArgumentList.Add(rootDirectory);
			startInfo.ArgumentList.Add(logId.ToString());
			startInfo.ArgumentList.Add(segmentCapacityBits.ToString());

			Process? process = Process.Start(startInfo);
			Assert.NotNull(process);
			return process!;
		}

		private static async Task<string> ReadLineWithTimeoutAsync(Process child)
		{
			Task<string?> readTask = child.StandardOutput.ReadLineAsync();
			Task completed = await Task.WhenAny(readTask, Task.Delay(TimeSpan.FromSeconds(30)));
			Assert.True(
				ReferenceEquals(completed, readTask),
				"Timed out waiting for the child process to report progress on stdout."
			);

			string? line = await readTask;
			Assert.NotNull(line);
			return line!;
		}

		private static void TryDeleteDirectory(string path)
		{
			try
			{
				if(Directory.Exists(path))
					Directory.Delete(path, true);
			}
			catch(IOException)
			{
			}
			catch(UnauthorizedAccessException)
			{
			}
		}
		#endregion
	}
}
