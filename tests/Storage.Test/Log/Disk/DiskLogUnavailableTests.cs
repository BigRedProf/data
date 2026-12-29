using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogUnavailableTests
	{
		#region unavailable storage tests
		[Fact]
		public async Task FileOccupyingTheLogsDirectoryIsUnavailableRatherThanMissing()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				harness.Reopen();
				string logsRoot = DiskLogLayout.GetLogsRoot(harness.RootDirectory);
				Directory.Delete(logsRoot, true);
				File.WriteAllBytes(logsRoot, new byte[] { 1, 2, 3 });

				await Assert.ThrowsAsync<LogUnavailableException>(
					async () =>
					{
						await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
					}
				);
			}
		}

		[Fact]
		public async Task CorruptManifestIsReportedAsCorruptStorage()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				string manifestPath = DiskLogLayout.GetManifestPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId)
				);
				File.WriteAllBytes(manifestPath, new byte[] { 9, 9, 9, 9 });

				harness.Reopen();
				await Assert.ThrowsAsync<LogCorruptStorageException>(
					async () =>
					{
						await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
					}
				);
			}
		}

		[Fact]
		public async Task UnreadableDigestRecordIsDistinctFromAMissingDigest()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("10111001"));
				}

				ILogReplica replica = ((LogHandle)log).Replica;
				Assert.Null(await replica.FindDigestsAsync(0));

				string digestPath = DiskLogLayout.GetDigestPath(
					harness.GetLogDirectory(LogTestHelpers.PrimaryLogId),
					0
				);
				Directory.CreateDirectory(digestPath);

				await Assert.ThrowsAsync<LogUnavailableException>(
					async () =>
					{
						await replica.FindDigestsAsync(0);
					}
				);
			}
		}

		[Fact]
		public async Task RevokedTraversalPermissionIsUnavailableWhenTheProcessIsNotRoot()
		{
			if(!RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
				&& !RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			{
				return;
			}

			if(!CanRevokeDirectoryTraversal())
				return;

			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter writer = await log.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("101"));
				}

				string logsRoot = DiskLogLayout.GetLogsRoot(harness.RootDirectory);
				UnixFileMode original = File.GetUnixFileMode(logsRoot);
				try
				{
					File.SetUnixFileMode(logsRoot, UnixFileMode.None);
					harness.Provider.Dispose();
					Assert.Throws<LogUnavailableException>(
						() =>
						{
							DiskLogProvider blocked = new DiskLogProvider(harness.RootDirectory);
							blocked.Dispose();
						}
					);
				}
				finally
				{
					File.SetUnixFileMode(logsRoot, original);
					harness.Reopen();
				}

				ILog reopened = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
				Assert.Equal(3, await reopened.GetCommittedBitLengthAsync());
			}
		}
		#endregion

		#region private methods
		private static bool CanRevokeDirectoryTraversal()
		{
			if(!RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
				&& !RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			{
				return false;
			}

			try
			{
				return GetEffectiveUserId() != 0;
			}
			catch(Exception)
			{
				return false;
			}
		}

		[DllImport("libc", EntryPoint = "geteuid")]
		private static extern uint GetEffectiveUserId();
		#endregion
	}
}
