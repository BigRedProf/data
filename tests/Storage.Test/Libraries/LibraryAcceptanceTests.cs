using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Libraries;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using StorageVault = BigRedProf.Data.Storage.Vault.Vault;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Libraries
{
	public class LibraryAcceptanceTests
	{
		#region acceptance tests
		[Fact]
		public async Task RegisterExampleCopiesOpenDefaultAndExplicitThenRejectAmbiguousOpen()
		{
			PosterityFixture fixture = await PosterityFixture.CreateAsync();

			OpenedCopy defaultCopy = await fixture.Resolver.OpenCopyAsync(
				LibraryTestHelpers.PosterityChronicleId
			);
			Assert.Equal("A", defaultCopy.CopyId);
			Assert.Equal(LibraryTestHelpers.PosterityChronicleId, defaultCopy.ChronicleId);
			Assert.Equal("1", await LibraryTestHelpers.ReadAllBitsAsync(defaultCopy.Log));
			await LibraryTestHelpers.CloseLogAsync(defaultCopy.Log);

			OpenedCopy snapshot = await fixture.Resolver.OpenCopyAsync(
				LibraryTestHelpers.PosterityChronicleId,
				"D"
			);
			Assert.Equal("D", snapshot.CopyId);
			Assert.Equal("1000", await LibraryTestHelpers.ReadAllBitsAsync(snapshot.Log));
			await LibraryTestHelpers.CloseLogAsync(snapshot.Log);

			fixture.Resolver.RemoveDefault(LibraryTestHelpers.PosterityChronicleId);
			LibraryAmbiguousBindingException ambiguous =
				await Assert.ThrowsAsync<LibraryAmbiguousBindingException>(
					async () =>
					{
						await fixture.Resolver.OpenCopyAsync(LibraryTestHelpers.PosterityChronicleId);
					}
				);
			Assert.Contains("no configured default", ambiguous.Message);

			OpenedCopy explicitA = await fixture.Resolver.OpenCopyAsync(
				LibraryTestHelpers.PosterityChronicleId,
				"A"
			);
			Assert.Equal("A", explicitA.CopyId);
			await LibraryTestHelpers.CloseLogAsync(explicitA.Log);
		}

		[Fact]
		public async Task ResolveStandaloneLogAndVaultWithoutChronicleCode()
		{
			MemoryLogProvider weatherProvider = new MemoryLogProvider();
			MemoryVaultProvider standaloneVaultProvider = new MemoryVaultProvider();
			await LibraryTestHelpers.CreateLogAsync(
				weatherProvider,
				LibraryTestHelpers.WeatherLogId,
				"11"
			);
			Code photo = new Code("1011001");
			StorageVault seedVault = new StorageVault(standaloneVaultProvider);
			Multihash photoId = seedVault.Deposit(photo);

			Library love = new Library(LibraryTestHelpers.LoveLibraryId);
			love.RegisterLog(
				"weather",
				weatherProvider,
				LibraryTestHelpers.WeatherLogId,
				LibraryTestHelpers.MemoryLogProviderKind,
				"love-weather"
			);
			love.RegisterVault(
				"standalone-media",
				standaloneVaultProvider,
				LibraryTestHelpers.MemoryVaultProviderKind,
				"love-standalone-media"
			);

			LibraryResourceEntry weather = love.Resolve("weather");
			Assert.Equal(LibraryResourceKind.Log, weather.Kind);
			LibraryResourceEntry media = love.Resolve("standalone-media");
			Assert.Equal(LibraryResourceKind.Vault, media.Kind);

			ILog weatherLog = await love.OpenLogAsync("weather");
			Assert.Equal("11", await LibraryTestHelpers.ReadAllBitsAsync(weatherLog));
			await LibraryTestHelpers.CloseLogAsync(weatherLog);

			StorageVault vault = love.OpenVault("standalone-media");
			Assert.True(vault.Exists(photoId));
			Assert.Equal(photo, vault.Retrieve(photoId));
		}

		[Fact]
		public async Task OpeningForReadingDoesNotAcquireAuthorshipOrExposeWriterTokens()
		{
			PosterityFixture fixture = await PosterityFixture.CreateAsync();
			OpenedCopy opened = await fixture.Resolver.OpenCopyAsync(
				LibraryTestHelpers.PosterityChronicleId,
				"A"
			);

			PropertyInfo[] properties = typeof(OpenedCopy).GetProperties();
			for(int i = 0; i < properties.Length; ++i)
			{
				string name = properties[i].Name;
				Assert.DoesNotContain("Token", name);
				Assert.DoesNotContain("Writer", name);
				Assert.DoesNotContain("Secret", name);
			}

			await using(ILogWriter writer = await opened.Log.OpenWriterAsync(LibraryTestHelpers.WriterToken()))
			{
				Assert.NotNull(writer);
			}

			await LibraryTestHelpers.CloseLogAsync(opened.Log);
		}

		[Fact]
		public async Task OfflineCopyPreservesHistoryReportsUnavailableAndRemapsForIsolatedRestore()
		{
			PosterityFixture fixture = await PosterityFixture.CreateAsync();
			fixture.Resolver.SetCopyOffline(LibraryTestHelpers.PosterityChronicleId, "C", true);

			CopyBinding historical = fixture.Resolver.GetCopy(
				LibraryTestHelpers.PosterityChronicleId,
				"C"
			);
			Assert.True(historical.Metadata.Offline);
			Assert.Equal("archive", historical.Metadata.Role);
			Assert.Equal("External drive", historical.Metadata.Label);
			Assert.Equal("verified through 900 last week", historical.Metadata.VerificationNotes);
			Assert.Equal("C", historical.CopyId);
			Assert.Equal(LibraryTestHelpers.PosterityChronicleId, historical.ChronicleId);

			LibraryUnavailableException offline =
				await Assert.ThrowsAsync<LibraryUnavailableException>(
					async () =>
					{
						await fixture.Resolver.OpenCopyAsync(
							LibraryTestHelpers.PosterityChronicleId,
							"C"
						);
					}
				);
			Assert.Contains("offline", offline.Message);

			MemoryLogProvider restoreLogProvider = new MemoryLogProvider();
			MemoryVaultProvider restoreVaultProvider = new MemoryVaultProvider();
			await LibraryTestHelpers.CreateLogAsync(
				restoreLogProvider,
				LibraryTestHelpers.RestoreLogId,
				"111"
			);
			StorageVault restoreSeed = new StorageVault(restoreVaultProvider);
			Multihash restoredPhoto = restoreSeed.Deposit(fixture.CopyCPhoto);

			Library restoreLibrary = new Library(LibraryTestHelpers.RestoreLibraryId);
			restoreLibrary.RegisterLog(
				"history-c",
				restoreLogProvider,
				LibraryTestHelpers.RestoreLogId,
				LibraryTestHelpers.MemoryLogProviderKind,
				"restore-history-c"
			);
			restoreLibrary.RegisterVault(
				"media-c",
				restoreVaultProvider,
				LibraryTestHelpers.MemoryVaultProviderKind,
				"restore-media-c"
			);
			fixture.Catalog.RegisterLibrary(restoreLibrary);

			fixture.Resolver.RemapCopy(
				LibraryTestHelpers.PosterityChronicleId,
				"C",
				new QualifiedResourceRef(LibraryTestHelpers.RestoreLibraryId, "history-c"),
				new QualifiedResourceRef(LibraryTestHelpers.RestoreLibraryId, "media-c")
			);
			fixture.Resolver.SetCopyOffline(LibraryTestHelpers.PosterityChronicleId, "C", false);

			CopyBinding remapped = fixture.Resolver.GetCopy(
				LibraryTestHelpers.PosterityChronicleId,
				"C"
			);
			Assert.Equal(LibraryTestHelpers.PosterityChronicleId, remapped.ChronicleId);
			Assert.Equal("C", remapped.CopyId);
			Assert.Equal("verified through 900 last week", remapped.Metadata.VerificationNotes);
			Assert.False(remapped.Metadata.Offline);

			OpenedCopy restored = await fixture.Resolver.OpenCopyAsync(
				LibraryTestHelpers.PosterityChronicleId,
				"C"
			);
			Assert.Equal(LibraryTestHelpers.PosterityChronicleId, restored.ChronicleId);
			Assert.Equal("111", await LibraryTestHelpers.ReadAllBitsAsync(restored.Log));
			Assert.True(restored.Vault.Exists(restoredPhoto));
			Assert.Equal(fixture.CopyCPhoto, restored.Vault.Retrieve(restoredPhoto));
			await LibraryTestHelpers.CloseLogAsync(restored.Log);
		}
		#endregion

		#region nested types
		private sealed class PosterityFixture
		{
			#region constructors
			private PosterityFixture(
				LibraryCatalog catalog,
				CopyBindingResolver resolver,
				Code copyCPhoto
			)
			{
				Catalog = catalog;
				Resolver = resolver;
				CopyCPhoto = copyCPhoto;
			}
			#endregion

			#region properties
			public LibraryCatalog Catalog
			{
				get;
			}

			public CopyBindingResolver Resolver
			{
				get;
			}

			public Code CopyCPhoto
			{
				get;
			}
			#endregion

			#region functions
			public static async Task<PosterityFixture> CreateAsync()
			{
				MemoryLogProvider loveLogs = new MemoryLogProvider();
				MemoryVaultProvider loveVaults = new MemoryVaultProvider();
				MemoryLogProvider omahaLogs = new MemoryLogProvider();
				MemoryVaultProvider omahaVaults = new MemoryVaultProvider();
				MemoryLogProvider externalLogs = new MemoryLogProvider();
				MemoryVaultProvider externalVaults = new MemoryVaultProvider();

				await LibraryTestHelpers.CreateLogAsync(loveLogs, LibraryTestHelpers.CopyALogId, "1");
				await LibraryTestHelpers.CreateLogAsync(loveLogs, LibraryTestHelpers.CopyDLogId, "1000");
				await LibraryTestHelpers.CreateLogAsync(omahaLogs, LibraryTestHelpers.CopyBLogId, "11");
				await LibraryTestHelpers.CreateLogAsync(externalLogs, LibraryTestHelpers.CopyCLogId, "111");

				Code copyAPhoto = new Code("101");
				Code copyDPhoto = new Code("1001");
				Code copyBPhoto = new Code("110");
				Code copyCPhoto = new Code("1110");
				new StorageVault(loveVaults).Deposit(copyAPhoto);
				new StorageVault(loveVaults).Deposit(copyDPhoto);
				new StorageVault(omahaVaults).Deposit(copyBPhoto);
				new StorageVault(externalVaults).Deposit(copyCPhoto);

				Library love = new Library(LibraryTestHelpers.LoveLibraryId);
				love.RegisterLog(
					"history-a",
					loveLogs,
					LibraryTestHelpers.CopyALogId,
					LibraryTestHelpers.MemoryLogProviderKind,
					"love-history-a"
				);
				love.RegisterVault(
					"media-a",
					loveVaults,
					LibraryTestHelpers.MemoryVaultProviderKind,
					"love-media-a"
				);
				love.RegisterLog(
					"history-d",
					loveLogs,
					LibraryTestHelpers.CopyDLogId,
					LibraryTestHelpers.MemoryLogProviderKind,
					"love-history-d"
				);
				love.RegisterVault(
					"media-d",
					loveVaults,
					LibraryTestHelpers.MemoryVaultProviderKind,
					"love-media-d"
				);

				Library omaha = new Library(LibraryTestHelpers.OmahaLibraryId);
				omaha.RegisterLog(
					"history-b",
					omahaLogs,
					LibraryTestHelpers.CopyBLogId,
					LibraryTestHelpers.MemoryLogProviderKind,
					"omaha-history-b"
				);
				omaha.RegisterVault(
					"media-b",
					omahaVaults,
					LibraryTestHelpers.MemoryVaultProviderKind,
					"omaha-media-b"
				);

				Library external = new Library(LibraryTestHelpers.ExternalLibraryId);
				external.RegisterLog(
					"history-c",
					externalLogs,
					LibraryTestHelpers.CopyCLogId,
					LibraryTestHelpers.MemoryLogProviderKind,
					"external-history-c"
				);
				external.RegisterVault(
					"media-c",
					externalVaults,
					LibraryTestHelpers.MemoryVaultProviderKind,
					"external-media-c"
				);

				LibraryCatalog catalog = new LibraryCatalog();
				catalog.RegisterLibrary(love);
				catalog.RegisterLibrary(omaha);
				catalog.RegisterLibrary(external);

				CopyBindingResolver resolver = new CopyBindingResolver(catalog);
				resolver.RegisterCopy(
					LibraryTestHelpers.CreateBinding(
						"A",
						LibraryTestHelpers.LoveLibraryId,
						"history-a",
						LibraryTestHelpers.LoveLibraryId,
						"media-a",
						true,
						LibraryTestHelpers.CreateMetadata(
							"production",
							"Love",
							false,
							"authoritative through 1000"
						)
					)
				);
				resolver.RegisterCopy(
					LibraryTestHelpers.CreateBinding(
						"B",
						LibraryTestHelpers.OmahaLibraryId,
						"history-b",
						LibraryTestHelpers.OmahaLibraryId,
						"media-b",
						false,
						LibraryTestHelpers.CreateMetadata(
							"follower",
							"Omaha",
							false,
							"verified through 990"
						)
					)
				);
				resolver.RegisterCopy(
					LibraryTestHelpers.CreateBinding(
						"C",
						LibraryTestHelpers.ExternalLibraryId,
						"history-c",
						LibraryTestHelpers.ExternalLibraryId,
						"media-c",
						false,
						LibraryTestHelpers.CreateMetadata(
							"archive",
							"External drive",
							false,
							"verified through 900 last week"
						)
					)
				);
				resolver.RegisterCopy(
					LibraryTestHelpers.CreateBinding(
						"D",
						LibraryTestHelpers.LoveLibraryId,
						"history-d",
						LibraryTestHelpers.LoveLibraryId,
						"media-d",
						false,
						LibraryTestHelpers.CreateMetadata(
							"snapshot",
							"Love snapshot",
							false,
							"preserved through 800"
						)
					)
				);

				return new PosterityFixture(catalog, resolver, copyCPhoto);
			}
			#endregion
		}
		#endregion
	}
}
