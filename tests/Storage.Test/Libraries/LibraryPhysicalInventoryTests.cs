using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Libraries;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using StorageVault = BigRedProf.Data.Storage.Vault.Vault;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Libraries
{
	public class LibraryPhysicalInventoryTests
	{
		#region registration tests
		[Fact]
		public void DuplicateRegistrationIsRejected()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			Library library = new Library("love");
			library.RegisterUnboundLog("history-a", "memory-log", "love-history-a");

			LibraryDuplicateRegistrationException duplicate =
				Assert.Throws<LibraryDuplicateRegistrationException>(
					() =>
					{
						library.RegisterLog(
							"history-a",
							provider,
							LibraryTestHelpers.CopyALogId,
							"memory-log",
							"love-history-a-again"
						);
					}
				);
			Assert.Contains("already registered", duplicate.Message);
		}

		[Fact]
		public async Task WrongKindOpenIsRejected()
		{
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			Library library = new Library("love");
			library.RegisterVault(
				"media-a",
				vaultProvider,
				"memory-vault",
				"love-media-a"
			);

			LibraryKindMismatchException mismatch =
				await Assert.ThrowsAsync<LibraryKindMismatchException>(
					async () =>
					{
						await library.OpenLogAsync("media-a");
					}
				);
			Assert.Contains("not Log", mismatch.Message);

			MemoryLogProvider logProvider = new MemoryLogProvider();
			await LibraryTestHelpers.CreateLogAsync(
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"1"
			);
			library.RegisterLog(
				"history-a",
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"memory-log",
				"love-history-a"
			);
			LibraryKindMismatchException vaultMismatch = Assert.Throws<LibraryKindMismatchException>(
				() =>
				{
					library.OpenVault("history-a");
				}
			);
			Assert.Contains("not Vault", vaultMismatch.Message);
		}

		[Fact]
		public void MissingResourceIsNotFound()
		{
			Library library = new Library("love");
			LibraryNotFoundException missing = Assert.Throws<LibraryNotFoundException>(
				() =>
				{
					library.Resolve("history-a");
				}
			);
			Assert.Contains("not registered", missing.Message);
		}

		[Fact]
		public async Task StaleAndMissingBindingsFailWithoutCreatingStorage()
		{
			Library library = new Library("love");
			library.RegisterUnboundLog("history-a", "memory-log", "love-history-a");
			library.RegisterUnboundVault("media-a", "memory-vault", "love-media-a");

			LibraryStaleBindingException staleLog =
				await Assert.ThrowsAsync<LibraryStaleBindingException>(
					async () =>
					{
						await library.OpenLogAsync("history-a");
					}
				);
			Assert.Contains("no live provider binding", staleLog.Message);

			LibraryStaleBindingException staleVault = Assert.Throws<LibraryStaleBindingException>(
				() =>
				{
					library.OpenVault("media-a");
				}
			);
			Assert.Contains("no live provider binding", staleVault.Message);

			MemoryLogProvider emptyProvider = new MemoryLogProvider();
			library.AttachLog("history-a", emptyProvider, LibraryTestHelpers.CopyALogId);
			LibraryStaleBindingException missingReplica =
				await Assert.ThrowsAsync<LibraryStaleBindingException>(
					async () =>
					{
						await library.OpenLogAsync("history-a");
					}
				);
			Assert.Contains("could not be opened", missingReplica.Message);

			await Assert.ThrowsAsync<LogInvalidRangeException>(
				async () =>
				{
					await emptyProvider.OpenLogAsync(LibraryTestHelpers.CopyALogId);
				}
			);
		}

		[Fact]
		public void UnreachableCatalogIsDistinctFromAnEmptyCatalog()
		{
			LibraryCatalog empty = new LibraryCatalog();
			IReadOnlyList<LibraryResourceEntry> emptyListing = empty.ListResources();
			Assert.Empty(emptyListing);

			LibraryCatalog unreachable = new LibraryCatalog();
			unreachable.SetAvailability(LibraryAvailability.Offline);
			LibraryUnavailableException unavailable = Assert.Throws<LibraryUnavailableException>(
				() =>
				{
					unreachable.ListResources();
				}
			);
			Assert.Contains("unreachable", unavailable.Message);

			Library library = new Library("love");
			library.RegisterUnboundLog("history-a", "memory-log", "love-history-a");
			library.SetAvailability(LibraryAvailability.Offline);
			LibraryUnavailableException libraryUnavailable = Assert.Throws<LibraryUnavailableException>(
				() =>
				{
					library.ListResources();
				}
			);
			Assert.Contains("unreachable", libraryUnavailable.Message);
		}

		[Fact]
		public async Task OfflineResourceIsUnavailableRatherThanMissing()
		{
			MemoryLogProvider provider = new MemoryLogProvider();
			await LibraryTestHelpers.CreateLogAsync(
				provider,
				LibraryTestHelpers.CopyALogId,
				"1"
			);
			Library library = new Library("love");
			library.RegisterLog(
				"history-a",
				provider,
				LibraryTestHelpers.CopyALogId,
				"memory-log",
				"love-history-a"
			);
			library.SetResourceAvailability("history-a", LibraryAvailability.Offline);

			LibraryResourceEntry entry = library.Resolve("history-a");
			Assert.Equal(LibraryAvailability.Offline, entry.Availability);

			LibraryUnavailableException unavailable =
				await Assert.ThrowsAsync<LibraryUnavailableException>(
					async () =>
					{
						await library.OpenLogAsync("history-a");
					}
				);
			Assert.Contains("unreachable", unavailable.Message);
		}
		#endregion

		#region lifetime tests
		[Fact]
		public async Task ClosingHandleOrUnregisteringLeavesBackingContentIntact()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			await LibraryTestHelpers.CreateLogAsync(
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"1011"
			);
			Code photo = new Code("11101");
			Multihash photoId = new StorageVault(vaultProvider).Deposit(photo);

			Library library = new Library("love");
			library.RegisterLog(
				"history-a",
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"memory-log",
				"love-history-a"
			);
			library.RegisterVault(
				"media-a",
				vaultProvider,
				"memory-vault",
				"love-media-a"
			);

			ILog opened = await library.OpenLogAsync("history-a");
			Assert.Equal("1011", await LibraryTestHelpers.ReadAllBitsAsync(opened));
			await LibraryTestHelpers.CloseLogAsync(opened);

			ILog reopened = await library.OpenLogAsync("history-a");
			Assert.Equal("1011", await LibraryTestHelpers.ReadAllBitsAsync(reopened));
			await LibraryTestHelpers.CloseLogAsync(reopened);

			library.Unregister("history-a");
			library.Unregister("media-a");

			ILog afterUnregister = await logProvider.OpenLogAsync(LibraryTestHelpers.CopyALogId);
			Assert.Equal("1011", await LibraryTestHelpers.ReadAllBitsAsync(afterUnregister));
			await LibraryTestHelpers.CloseLogAsync(afterUnregister);

			StorageVault remainingVault = new StorageVault(vaultProvider);
			Assert.True(remainingVault.Exists(photoId));
			Assert.Equal(photo, remainingVault.Retrieve(photoId));
		}

		[Fact]
		public void DiscoveryListingsHideProviderSettingsAndInstances()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			Library library = new Library("love");
			library.RegisterLog(
				"history-a",
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"memory-log",
				"love-history-a"
			);
			library.RegisterVault(
				"media-a",
				vaultProvider,
				"memory-vault",
				"love-media-a"
			);

			IReadOnlyList<LibraryResourceEntry> entries = library.ListResources();
			Assert.Equal(2, entries.Count);
			Assert.Equal("history-a", entries[0].ResourceRef);
			Assert.Equal(LibraryResourceKind.Log, entries[0].Kind);
			Assert.Equal("media-a", entries[1].ResourceRef);
			Assert.Equal(LibraryResourceKind.Vault, entries[1].Kind);

			PropertyInfo[] properties = typeof(LibraryResourceEntry).GetProperties();
			for(int i = 0; i < properties.Length; ++i)
			{
				string name = properties[i].Name;
				Assert.NotEqual("ProviderKind", name);
				Assert.NotEqual("BindingId", name);
				Assert.NotEqual("LogProvider", name);
				Assert.NotEqual("VaultProvider", name);
				Assert.DoesNotContain("Token", name);
				Assert.DoesNotContain("Secret", name);
			}

			string listingText = entries[0].ToString() + entries[1].ToString();
			Assert.DoesNotContain("memory-log", listingText);
			Assert.DoesNotContain("love-history-a", listingText);
			Assert.DoesNotContain(LibraryTestHelpers.CopyALogId.ToString(), listingText);
		}
		#endregion

		#region copy resolution tests
		[Fact]
		public async Task MissingWrongAndOfflineCopySidesAreReportedSeparately()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			await LibraryTestHelpers.CreateLogAsync(
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"1"
			);

			Library library = new Library("love");
			library.RegisterLog(
				"history-a",
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"memory-log",
				"love-history-a"
			);
			library.RegisterVault(
				"media-a",
				vaultProvider,
				"memory-vault",
				"love-media-a"
			);
			library.RegisterVault(
				"not-a-log",
				vaultProvider,
				"memory-vault",
				"love-not-a-log"
			);

			LibraryCatalog catalog = new LibraryCatalog();
			catalog.RegisterLibrary(library);
			CopyBindingResolver resolver = new CopyBindingResolver(catalog);

			resolver.RegisterCopy(
				LibraryTestHelpers.CreateBinding(
					"wrong-log",
					"love",
					"not-a-log",
					"love",
					"media-a",
					false,
					LibraryTestHelpers.CreateMetadata("test", "wrong log", false, "n/a")
				)
			);
			LibraryKindMismatchException wrongLog =
				await Assert.ThrowsAsync<LibraryKindMismatchException>(
					async () =>
					{
						await resolver.OpenCopyAsync(
							LibraryTestHelpers.PosterityChronicleId,
							"wrong-log"
						);
					}
				);
			Assert.Contains("not Log", wrongLog.Message);

			resolver.RegisterCopy(
				LibraryTestHelpers.CreateBinding(
					"missing-vault",
					"love",
					"history-a",
					"love",
					"media-missing",
					false,
					LibraryTestHelpers.CreateMetadata("test", "missing vault", false, "n/a")
				)
			);
			LibraryNotFoundException missingVault =
				await Assert.ThrowsAsync<LibraryNotFoundException>(
					async () =>
					{
						await resolver.OpenCopyAsync(
							LibraryTestHelpers.PosterityChronicleId,
							"missing-vault"
						);
					}
				);
			Assert.Contains("not registered", missingVault.Message);

			library.RegisterUnboundLog("history-stale", "memory-log", "love-history-stale");
			resolver.RegisterCopy(
				LibraryTestHelpers.CreateBinding(
					"stale",
					"love",
					"history-stale",
					"love",
					"media-a",
					false,
					LibraryTestHelpers.CreateMetadata("test", "stale", false, "n/a")
				)
			);
			LibraryStaleBindingException stale =
				await Assert.ThrowsAsync<LibraryStaleBindingException>(
					async () =>
					{
						await resolver.OpenCopyAsync(
							LibraryTestHelpers.PosterityChronicleId,
							"stale"
						);
					}
				);
			Assert.Contains("no live provider binding", stale.Message);
		}

		[Fact]
		public void EmptyResourceReferenceIsRejected()
		{
			Library library = new Library("love");
			Assert.Throws<ArgumentException>(
				() =>
				{
					library.RegisterUnboundLog("  ", "memory-log", "love-history-a");
				}
			);
		}
		#endregion
	}
}
