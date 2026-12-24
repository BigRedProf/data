using BigRedProf.Data.Core;
using BigRedProf.Data.Storage.Libraries;
using BigRedProf.Data.Storage.Log;
using BigRedProf.Data.Storage.Vault;
using StorageVault = BigRedProf.Data.Storage.Vault.Vault;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Libraries
{
	public class LibraryCopyKeyTests
	{
		#region constants
		private const string FirstChronicleId = "a\nb";
		private const string FirstCopyId = "c";
		private const string SecondChronicleId = "a";
		private const string SecondCopyId = "b\nc";
		#endregion

		#region regression tests
		[Fact]
		public void GetCopyDistinguishesNewlineBearingChronicleAndCopyIds()
		{
			LibraryCatalog catalog = new LibraryCatalog();
			CopyBindingResolver resolver = CreateResolverWithCollidingPairs(catalog);

			CopyBinding first = resolver.GetCopy(FirstChronicleId, FirstCopyId);
			CopyBinding second = resolver.GetCopy(SecondChronicleId, SecondCopyId);
			Assert.Equal("history-a", first.LogRef.ResourceRef);
			Assert.Equal("history-d", second.LogRef.ResourceRef);
			Assert.Throws<LibraryNotFoundException>(
				() =>
				{
					resolver.GetCopy(FirstChronicleId, SecondCopyId);
				}
			);
			Assert.Throws<LibraryNotFoundException>(
				() =>
				{
					resolver.GetCopy(SecondChronicleId, FirstCopyId);
				}
			);
		}

		[Fact]
		public async Task OpenCopyAsyncDistinguishesNewlineBearingChronicleAndCopyIds()
		{
			MemoryLogProvider logProvider = new MemoryLogProvider();
			MemoryVaultProvider vaultProvider = new MemoryVaultProvider();
			await LibraryTestHelpers.CreateLogAsync(
				logProvider,
				LibraryTestHelpers.CopyALogId,
				"1"
			);
			await LibraryTestHelpers.CreateLogAsync(
				logProvider,
				LibraryTestHelpers.CopyDLogId,
				"1000"
			);
			new StorageVault(vaultProvider).Deposit(new Code("101"));

			Library library = new Library("love");
			library.RegisterLog(
				"history-a",
				logProvider,
				LibraryTestHelpers.CopyALogId,
				LibraryTestHelpers.MemoryLogProviderKind,
				"love-history-a"
			);
			library.RegisterVault(
				"media-a",
				vaultProvider,
				LibraryTestHelpers.MemoryVaultProviderKind,
				"love-media-a"
			);
			library.RegisterLog(
				"history-d",
				logProvider,
				LibraryTestHelpers.CopyDLogId,
				LibraryTestHelpers.MemoryLogProviderKind,
				"love-history-d"
			);
			library.RegisterVault(
				"media-d",
				vaultProvider,
				LibraryTestHelpers.MemoryVaultProviderKind,
				"love-media-d"
			);

			LibraryCatalog catalog = new LibraryCatalog();
			catalog.RegisterLibrary(library);
			CopyBindingResolver resolver = CreateResolverWithCollidingPairs(catalog);

			OpenedCopy first = await resolver.OpenCopyAsync(FirstChronicleId, FirstCopyId);
			Assert.Equal(FirstChronicleId, first.ChronicleId);
			Assert.Equal(FirstCopyId, first.CopyId);
			Assert.Equal("1", await LibraryTestHelpers.ReadAllBitsAsync(first.Log));
			await LibraryTestHelpers.CloseLogAsync(first.Log);

			OpenedCopy second = await resolver.OpenCopyAsync(SecondChronicleId, SecondCopyId);
			Assert.Equal(SecondChronicleId, second.ChronicleId);
			Assert.Equal(SecondCopyId, second.CopyId);
			Assert.Equal("1000", await LibraryTestHelpers.ReadAllBitsAsync(second.Log));
			await LibraryTestHelpers.CloseLogAsync(second.Log);

			await Assert.ThrowsAsync<LibraryNotFoundException>(
				async () =>
				{
					await resolver.OpenCopyAsync(FirstChronicleId, SecondCopyId);
				}
			);
		}

		[Fact]
		public void ManifestRoundTripPreservesNewlineBearingChronicleAndCopyIds()
		{
			Library love = new Library("love");
			love.RegisterUnboundLog("history-a", "memory-log", "love-history-a");
			love.RegisterUnboundVault("media-a", "memory-vault", "love-media-a");
			love.RegisterUnboundLog("history-d", "memory-log", "love-history-d");
			love.RegisterUnboundVault("media-d", "memory-vault", "love-media-d");

			LibraryCatalog catalog = new LibraryCatalog();
			catalog.RegisterLibrary(love);
			CopyBindingResolver resolver = CreateResolverWithCollidingPairs(catalog);

			string json = LibraryManifest.Write(LibraryManifest.Export(catalog, resolver));
			Assert.Contains("\"chronicleId\":\"a\\nb\"", json);
			Assert.Contains("\"copyId\":\"b\\nc\"", json);

			LibraryManifestDocument parsed = LibraryManifest.Parse(json);
			LibraryCatalog loadedCatalog;
			CopyBindingResolver loadedResolver;
			LibraryManifest.Load(parsed, out loadedCatalog, out loadedResolver);

			CopyBinding first = loadedResolver.GetCopy(FirstChronicleId, FirstCopyId);
			CopyBinding second = loadedResolver.GetCopy(SecondChronicleId, SecondCopyId);
			Assert.Equal("history-a", first.LogRef.ResourceRef);
			Assert.Equal("history-d", second.LogRef.ResourceRef);
			Assert.Throws<LibraryNotFoundException>(
				() =>
				{
					loadedResolver.GetCopy(FirstChronicleId, SecondCopyId);
				}
			);

			string escapedJson =
				"{\"bindings\":["
				+ "{\"chronicleId\":\"a\\nb\",\"copyId\":\"c\",\"isDefault\":false,\"log\":\"love:history-a\",\"vault\":\"love:media-a\"},"
				+ "{\"chronicleId\":\"a\",\"copyId\":\"b\\nc\",\"isDefault\":false,\"log\":\"love:history-d\",\"vault\":\"love:media-d\"}"
				+ "],\"libraries\":[{\"libraryId\":\"love\",\"resources\":["
				+ "{\"bindingId\":\"love-history-a\",\"kind\":\"Log\",\"providerKind\":\"memory-log\",\"resourceRef\":\"history-a\"},"
				+ "{\"bindingId\":\"love-media-a\",\"kind\":\"Vault\",\"providerKind\":\"memory-vault\",\"resourceRef\":\"media-a\"},"
				+ "{\"bindingId\":\"love-history-d\",\"kind\":\"Log\",\"providerKind\":\"memory-log\",\"resourceRef\":\"history-d\"},"
				+ "{\"bindingId\":\"love-media-d\",\"kind\":\"Vault\",\"providerKind\":\"memory-vault\",\"resourceRef\":\"media-d\"}"
				+ "]}]}";

			LibraryManifestDocument escaped = LibraryManifest.Parse(escapedJson);
			LibraryCatalog escapedCatalog;
			CopyBindingResolver escapedResolver;
			LibraryManifest.Load(escaped, out escapedCatalog, out escapedResolver);
			Assert.Equal("c", escapedResolver.GetCopy("a\nb", "c").CopyId);
			Assert.Equal("b\nc", escapedResolver.GetCopy("a", "b\nc").CopyId);
		}
		#endregion

		#region private static methods
		private static CopyBindingResolver CreateResolverWithCollidingPairs(
			LibraryCatalog catalog
		)
		{
			CopyBindingResolver resolver = new CopyBindingResolver(catalog);
			CopyMetadata metadata = LibraryTestHelpers.CreateMetadata(
				"test",
				"newline",
				false,
				"n/a"
			);
			resolver.RegisterCopy(
				new CopyBinding(
					FirstChronicleId,
					FirstCopyId,
					new QualifiedResourceRef("love", "history-a"),
					new QualifiedResourceRef("love", "media-a"),
					false,
					metadata
				)
			);
			resolver.RegisterCopy(
				new CopyBinding(
					SecondChronicleId,
					SecondCopyId,
					new QualifiedResourceRef("love", "history-d"),
					new QualifiedResourceRef("love", "media-d"),
					false,
					metadata
				)
			);
			return resolver;
		}
		#endregion
	}
}
