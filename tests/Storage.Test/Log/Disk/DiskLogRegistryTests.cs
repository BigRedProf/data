using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Log;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Log.Disk
{
	public class DiskLogRegistryTests
	{
		#region registry tests
		[Fact]
		public async Task TrailingSeparatorSharesExclusiveWriterOwnership()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog firstLog = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				string trailingRoot = harness.RootDirectory + Path.DirectorySeparatorChar;
				using(DiskLogProvider secondProvider = new DiskLogProvider(trailingRoot))
				{
					Assert.Equal(
						harness.Provider.RootDirectory,
						secondProvider.RootDirectory
					);

					ILog secondLog = await secondProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					await using(ILogWriter firstWriter = await firstLog.OpenWriterAsync(LogTestHelpers.EmptyToken()))
					{
						Assert.Equal(3, await firstWriter.AppendAsync(new Code("111")));

						await Assert.ThrowsAsync<LogWriterBusyException>(
							async () =>
							{
								await secondLog.OpenWriterAsync(LogTestHelpers.EmptyToken());
							}
						);
					}

					ILogReplica replica = ((LogHandle)secondLog).Replica;
					Assert.Equal(3, await secondLog.GetCommittedBitLengthAsync());
					Assert.Equal(new Code("111"), await replica.ReadExactlyAsync(0, 3));
				}
			}
		}

		[Fact]
		public async Task EquivalentRelativeAndRepeatedSeparatorRootsShareTheRegistry()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				string dottedRoot = Path.Combine(harness.RootDirectory, ".", "nested", "..");
				string repeatedRoot = harness.RootDirectory
					+ Path.DirectorySeparatorChar
					+ Path.DirectorySeparatorChar;

				using(DiskLogProvider dottedProvider = new DiskLogProvider(dottedRoot))
				using(DiskLogProvider repeatedProvider = new DiskLogProvider(repeatedRoot))
				{
					Assert.Equal(harness.Provider.RootDirectory, dottedProvider.RootDirectory);
					Assert.Equal(harness.Provider.RootDirectory, repeatedProvider.RootDirectory);

					ILog first = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					ILog second = await dottedProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					await using(ILogWriter writer = await first.OpenWriterAsync(LogTestHelpers.EmptyToken()))
					{
						await Assert.ThrowsAsync<LogWriterBusyException>(
							async () =>
							{
								await second.OpenWriterAsync(LogTestHelpers.EmptyToken());
							}
						);
					}
				}
			}
		}

		[Fact]
		public void WindowsRootPathComparerFoldsCaseAliases()
		{
			StringComparer comparer = DiskLogProvider.GetRootPathComparer(true);
			Assert.Same(StringComparer.OrdinalIgnoreCase, comparer);

			Dictionary<string, string> registry = new Dictionary<string, string>(comparer);
			registry[@"C:\Data"] = "windows-root";
			registry["/tmp/brp-disk-log-case/Data"] = "unix-root";

			Assert.True(registry.ContainsKey(@"C:\data"));
			Assert.Equal("windows-root", registry[@"c:\DATA"]);
			Assert.True(registry.ContainsKey("/tmp/brp-disk-log-case/data"));
			Assert.Equal("unix-root", registry["/tmp/brp-disk-log-case/DATA"]);
			Assert.Equal(2, registry.Count);
		}

		[Fact]
		public void NonWindowsRootPathComparerKeepsCaseDistinct()
		{
			StringComparer comparer = DiskLogProvider.GetRootPathComparer(false);
			Assert.Same(StringComparer.Ordinal, comparer);

			Dictionary<string, string> registry = new Dictionary<string, string>(comparer);
			registry[@"C:\Data"] = "windows-root";
			registry["/tmp/brp-disk-log-case/Data"] = "unix-root";

			Assert.False(registry.ContainsKey(@"C:\data"));
			Assert.False(registry.ContainsKey("/tmp/brp-disk-log-case/data"));
			Assert.Equal(2, registry.Count);

			if(!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				Assert.Same(StringComparer.Ordinal, DiskLogProvider.GetRootPathComparer());
		}

		[Fact]
		public async Task CaseDifferingLinuxRootsRemainIndependentStores()
		{
			if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				return;

			string parent = Path.Combine(
				Path.GetTempPath(),
				"brp-disk-log-case-roots"
			);
			string upperRoot = Path.Combine(parent, "Data");
			string lowerRoot = Path.Combine(parent, "data");

			if(Directory.Exists(parent))
				Directory.Delete(parent, true);

			Directory.CreateDirectory(upperRoot);
			Directory.CreateDirectory(lowerRoot);

			try
			{
				Assert.True(Directory.Exists(upperRoot));
				Assert.True(Directory.Exists(lowerRoot));
				Assert.NotEqual(
					Path.GetFullPath(upperRoot),
					Path.GetFullPath(lowerRoot)
				);

				using(DiskLogProvider upperProvider = new DiskLogProvider(upperRoot))
				using(DiskLogProvider lowerProvider = new DiskLogProvider(lowerRoot))
				{
					Assert.NotEqual(
						upperProvider.RootDirectory,
						lowerProvider.RootDirectory
					);

					LogDefinition definition = LogTestHelpers.CreateDefinition(
						LogTestHelpers.PrimaryLogId,
						8
					);
					ILog upperLog = await upperProvider.CreateLogAsync(
						definition,
						8,
						LogTestHelpers.EmptyToken()
					);
					ILog lowerLog = await lowerProvider.CreateLogAsync(
						definition,
						8,
						LogTestHelpers.EmptyToken()
					);

					await using(ILogWriter upperWriter = await upperLog.OpenWriterAsync(LogTestHelpers.EmptyToken()))
					{
						await using(ILogWriter lowerWriter = await lowerLog.OpenWriterAsync(LogTestHelpers.EmptyToken()))
						{
							Assert.Equal(3, await upperWriter.AppendAsync(new Code("111")));
							Assert.Equal(3, await lowerWriter.AppendAsync(new Code("000")));
						}
					}

					ILogReplica upperReplica = ((LogHandle)upperLog).Replica;
					ILogReplica lowerReplica = ((LogHandle)lowerLog).Replica;
					Assert.Equal(new Code("111"), await upperReplica.ReadExactlyAsync(0, 3));
					Assert.Equal(new Code("000"), await lowerReplica.ReadExactlyAsync(0, 3));
				}
			}
			finally
			{
				if(Directory.Exists(parent))
					Directory.Delete(parent, true);
			}
		}

		[Fact]
		public async Task SymbolicLinkRootAliasIsRejectedUntilTheOwnerDisposes()
		{
			if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				return;

			string parent = Path.Combine(
				Path.GetTempPath(),
				"brp-disk-log-symlink-root"
			);
			string realRoot = Path.Combine(parent, "real");
			string linkRoot = Path.Combine(parent, "alias");

			if(Directory.Exists(parent))
				Directory.Delete(parent, true);

			Directory.CreateDirectory(realRoot);
			Directory.CreateSymbolicLink(linkRoot, realRoot);

			DiskLogProvider? owner = null;
			try
			{
				owner = new DiskLogProvider(realRoot);
				LogDefinition definition = LogTestHelpers.CreateDefinition(
					LogTestHelpers.PrimaryLogId,
					8
				);
				ILog ownedLog = await owner.CreateLogAsync(
					definition,
					8,
					LogTestHelpers.EmptyToken()
				);
				await using(ILogWriter writer = await ownedLog.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(3, await writer.AppendAsync(new Code("111")));
				}

				LogUnavailableException aliasFailure = Assert.Throws<LogUnavailableException>(
					() =>
					{
						DiskLogProvider alias = new DiskLogProvider(linkRoot);
						alias.Dispose();
					}
				);
				Assert.NotNull(aliasFailure.InnerException);

				ILogReplica ownedReplica = ((LogHandle)ownedLog).Replica;
				Assert.Equal(3, await ownedLog.GetCommittedBitLengthAsync());
				Assert.Equal(new Code("111"), await ownedReplica.ReadExactlyAsync(0, 3));

				owner.Dispose();
				owner = null;

				using(DiskLogProvider aliasProvider = new DiskLogProvider(linkRoot))
				{
					ILog aliasLog = await aliasProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					ILogReplica aliasReplica = ((LogHandle)aliasLog).Replica;
					Assert.Equal(3, await aliasLog.GetCommittedBitLengthAsync());
					Assert.Equal(new Code("111"), await aliasReplica.ReadExactlyAsync(0, 3));
				}
			}
			finally
			{
				if(owner != null)
					owner.Dispose();
				if(Directory.Exists(parent))
					Directory.Delete(parent, true);
			}
		}

		[Fact]
		public async Task ConcurrentOpensRecoverOneSharedStoreAndExclusiveWriter()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				await using(ILogWriter seed = await (await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId)).OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					Assert.Equal(3, await seed.AppendAsync(new Code("111")));
				}

				harness.Reopen();
				harness.Provider.Dispose();

				using(DiskLogProvider firstProvider = new DiskLogProvider(harness.RootDirectory))
				using(DiskLogProvider secondProvider = new DiskLogProvider(harness.RootDirectory))
				{
					Task<ILogReplica> firstOpen = Task.Run(
						() => firstProvider.OpenAsync(LogTestHelpers.PrimaryLogId).AsTask()
					);
					Task<ILogReplica> secondOpen = Task.Run(
						() => secondProvider.OpenAsync(LogTestHelpers.PrimaryLogId).AsTask()
					);

					ILogReplica firstReplica = await firstOpen;
					ILogReplica secondReplica = await secondOpen;

					Assert.Same(
						((DiskLogReplica)firstReplica).Store,
						((DiskLogReplica)secondReplica).Store
					);

					IProviderWriter firstWriter = await firstReplica.AcquireWriterAsync(
						LogTestHelpers.EmptyToken()
					);
					await Assert.ThrowsAsync<LogWriterBusyException>(
						async () =>
						{
							await secondReplica.AcquireWriterAsync(LogTestHelpers.EmptyToken());
						}
					);

					Assert.Equal(
						6,
						await firstWriter.AppendAsync(
							LogTestHelpers.EmptyToken(),
							3,
							new Code("000")
						)
					);
					await firstWriter.DisposeAsync();

					Assert.Equal(new Code("111000"), await firstReplica.ReadExactlyAsync(0, 6));
					Assert.Equal(new Code("111000"), await secondReplica.ReadExactlyAsync(0, 6));
				}

				harness.Reopen();
			}
		}

		[Fact]
		public async Task ConcurrentCreatesAdmitOnlyOneReplica()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				using(DiskLogProvider firstProvider = new DiskLogProvider(harness.RootDirectory))
				using(DiskLogProvider secondProvider = new DiskLogProvider(harness.RootDirectory))
				{
					LogDefinition definition = LogTestHelpers.CreateDefinition(
						LogTestHelpers.PrimaryLogId,
						8
					);

					Task<ILogReplica> firstCreate = Task.Run(
						() => firstProvider.CreateAsync(
							definition,
							8,
							LogTestHelpers.EmptyToken()
						).AsTask()
					);
					Task<ILogReplica> secondCreate = Task.Run(
						() => secondProvider.CreateAsync(
							definition,
							8,
							LogTestHelpers.EmptyToken()
						).AsTask()
					);

					int successCount = 0;
					int collisionCount = 0;
					ILogReplica? created = null;

					try
					{
						created = await firstCreate;
						successCount++;
					}
					catch(ArgumentException)
					{
						collisionCount++;
					}

					try
					{
						ILogReplica second = await secondCreate;
						successCount++;
						created = second;
					}
					catch(ArgumentException)
					{
						collisionCount++;
					}

					Assert.Equal(1, successCount);
					Assert.Equal(1, collisionCount);
					Assert.NotNull(created);
					Assert.Equal(0, await created.GetCommittedBitLengthAsync());
				}
			}
		}

		[Fact]
		public async Task DestroyAndRecreateAreVisibleToASecondProvider()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog created = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);
				await using(ILogWriter writer = await created.OpenWriterAsync(LogTestHelpers.EmptyToken()))
				{
					await writer.AppendAsync(new Code("101"));
				}

				using(DiskLogProvider secondProvider = new DiskLogProvider(harness.RootDirectory))
				{
					ILogReplica firstHandle = ((LogHandle)created).Replica;
					ILog secondOpened = await secondProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					ILogReplica secondHandleBeforeDestroy = ((LogHandle)secondOpened).Replica;
					Assert.Equal(3, await secondHandleBeforeDestroy.GetCommittedBitLengthAsync());

					await firstHandle.DestroyAsync();

					await Assert.ThrowsAsync<LogDestroyedException>(
						async () =>
						{
							await secondHandleBeforeDestroy.GetCommittedBitLengthAsync();
						}
					);

					LogDefinition definition = LogTestHelpers.CreateDefinition(
						LogTestHelpers.PrimaryLogId,
						8
					);
					ILog replacementFromSecond = await secondProvider.CreateLogAsync(
						definition,
						8,
						LogTestHelpers.EmptyToken()
					);
					Assert.Equal(0, await replacementFromSecond.GetCommittedBitLengthAsync());

					ILog freshFromSecond = await secondProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					Assert.Equal(0, await freshFromSecond.GetCommittedBitLengthAsync());

					ILog freshFromFirst = await harness.Provider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					Assert.Equal(0, await freshFromFirst.GetCommittedBitLengthAsync());

					await Assert.ThrowsAsync<LogDestroyedException>(
						async () =>
						{
							await firstHandle.GetCommittedBitLengthAsync();
						}
					);
					await Assert.ThrowsAsync<LogDestroyedException>(
						async () =>
						{
							await secondHandleBeforeDestroy.GetCommittedBitLengthAsync();
						}
					);
				}
			}
		}

		[Fact]
		public async Task ConcurrentDisposeAndReopenFencesRetiredWritersBeforeRecovery()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog log = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);
				ILogWriter retainedWriter = await log.OpenWriterAsync(LogTestHelpers.EmptyToken());

				TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				TaskCompletionSource<bool> release = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				harness.Provider.BeforeFenceRetiredStores = delegate
				{
					reached.TrySetResult(true);
					release.Task.GetAwaiter().GetResult();
				};

				Task disposeTask = Task.Run(() => harness.Provider.Dispose());
				await reached.Task;

				TaskCompletionSource<bool> registerWaiting = new TaskCompletionSource<bool>(
					TaskCreationOptions.RunContinuationsAsynchronously
				);
				DiskLogProvider.TestBeforeRegisterRoot = delegate
				{
					registerWaiting.TrySetResult(true);
				};

				DiskLogProvider? reopenedProvider = null;
				Task<ILog> reopenTask = Task.Run(
					async () =>
					{
						reopenedProvider = new DiskLogProvider(harness.RootDirectory);
						return await reopenedProvider.OpenLogAsync(LogTestHelpers.PrimaryLogId);
					}
				);

				await registerWaiting.Task;
				Assert.False(reopenTask.IsCompleted);

				release.TrySetResult(true);
				await disposeTask;
				ILog reopened = await reopenTask;
				DiskLogProvider.TestBeforeRegisterRoot = null;

				try
				{
					await using(ILogWriter successor = await reopened.OpenWriterAsync(LogTestHelpers.EmptyToken()))
					{
						Assert.Equal(3, await successor.AppendAsync(new Code("111")));
					}

					await Assert.ThrowsAsync<System.ObjectDisposedException>(
						async () =>
						{
							await retainedWriter.AppendAsync(new Code("000"));
						}
					);
					await retainedWriter.DisposeAsync();

					ILogReplica replica = ((LogHandle)reopened).Replica;
					Assert.Equal(3, await reopened.GetCommittedBitLengthAsync());
					Assert.Equal(new Code("111"), await replica.ReadExactlyAsync(0, 3));
				}
				finally
				{
					DiskLogProvider.TestBeforeRegisterRoot = null;
					harness.Provider.BeforeFenceRetiredStores = null;
					if(reopenedProvider != null)
						reopenedProvider.Dispose();
				}
			}
		}

		[Fact]
		public async Task ConcurrentDestroyLeavesTheReplicaUnavailableToBothProviders()
		{
			using(DiskLogTestHarness harness = new DiskLogTestHarness())
			{
				ILog created = await harness.CreateLogAsync(
					LogTestHelpers.PrimaryLogId,
					8,
					LogTestHelpers.EmptyToken()
				);

				using(DiskLogProvider secondProvider = new DiskLogProvider(harness.RootDirectory))
				{
					ILogReplica firstHandle = ((LogHandle)created).Replica;
					ILogReplica secondHandle = await secondProvider.OpenAsync(LogTestHelpers.PrimaryLogId);

					Task firstDestroy = DestroyIgnoringAlreadyDestroyedAsync(firstHandle);
					Task secondDestroy = DestroyIgnoringAlreadyDestroyedAsync(secondHandle);
					await Task.WhenAll(firstDestroy, secondDestroy);

					await Assert.ThrowsAsync<LogDestroyedException>(
						async () =>
						{
							await firstHandle.GetCommittedBitLengthAsync();
						}
					);
					await Assert.ThrowsAsync<LogDestroyedException>(
						async () =>
						{
							await secondHandle.GetCommittedBitLengthAsync();
						}
					);

					await Assert.ThrowsAsync<LogInvalidRangeException>(
						async () =>
						{
							await harness.Provider.OpenAsync(LogTestHelpers.PrimaryLogId);
						}
					);
					await Assert.ThrowsAsync<LogInvalidRangeException>(
						async () =>
						{
							await secondProvider.OpenAsync(LogTestHelpers.PrimaryLogId);
						}
					);
				}
			}
		}
		#endregion

		#region private methods
		private static async Task DestroyIgnoringAlreadyDestroyedAsync(ILogReplica replica)
		{
			try
			{
				await replica.DestroyAsync();
			}
			catch(LogDestroyedException)
			{
			}
		}
		#endregion
	}
}
