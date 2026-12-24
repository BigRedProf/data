using BigRedProf.Data.Storage.Libraries;
using System.Threading.Tasks;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Libraries
{
	public class LibraryManifestTests
	{
		#region round trip
		[Fact]
		public async Task ManifestRoundTripsLibrariesResourcesAndCopyBindings()
		{
			LibraryAcceptanceRoundTrip fixture = await LibraryAcceptanceRoundTrip.CreateAsync();
			LibraryManifestDocument exported = LibraryManifest.Export(fixture.Catalog, fixture.Resolver);
			string json = LibraryManifest.Write(exported);

			Assert.DoesNotContain("writerToken", json);
			Assert.DoesNotContain("secret", json);
			Assert.Contains("\"libraryId\":\"love\"", json);
			Assert.Contains("\"resourceRef\":\"history-a\"", json);
			Assert.Contains("\"kind\":\"Log\"", json);
			Assert.Contains("\"chronicleId\":\"digihouse/posterity/live\"", json);
			Assert.Contains("\"copyId\":\"A\"", json);
			Assert.Contains("\"isDefault\":true", json);
			Assert.Contains("\"log\":\"love:history-a\"", json);
			Assert.Contains("\"vault\":\"love:media-a\"", json);

			LibraryManifestDocument parsed = LibraryManifest.Parse(json);
			string rewritten = LibraryManifest.Write(parsed);
			Assert.Equal(json, rewritten);

			LibraryCatalog catalog;
			CopyBindingResolver resolver;
			LibraryManifest.Load(parsed, out catalog, out resolver);

			Assert.Equal(3, catalog.ListLibraryIds().Count);
			Assert.Equal("external", catalog.ListLibraryIds()[0]);
			Assert.Equal("love", catalog.ListLibraryIds()[1]);
			Assert.Equal("omaha", catalog.ListLibraryIds()[2]);
			CopyBinding copyA = resolver.GetCopy(LibraryTestHelpers.PosterityChronicleId, "A");
			Assert.True(copyA.IsDefault);
			Assert.Equal("love:history-a", copyA.LogRef.ToQualifiedString());
			Assert.Equal("love:media-a", copyA.VaultRef.ToQualifiedString());
			Assert.Equal("authoritative through 1000", copyA.Metadata.VerificationNotes);

			CopyBinding copyC = resolver.GetCopy(LibraryTestHelpers.PosterityChronicleId, "C");
			Assert.Equal("verified through 900 last week", copyC.Metadata.VerificationNotes);

			LibraryStaleBindingException unbound =
				await Assert.ThrowsAsync<LibraryStaleBindingException>(
					async () =>
					{
						await catalog.OpenLogAsync(copyA.LogRef);
					}
				);
			Assert.Contains("no live provider binding", unbound.Message);
		}
		#endregion

		#region rejection tests
		[Fact]
		public void MalformedSyntaxIsRejected()
		{
			LibraryManifestException malformed = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse("{libraries:[}");
				}
			);
			Assert.NotNull(malformed.Message);
		}

		[Fact]
		public void DuplicateResourceRefsAreRejected()
		{
			string json =
				"{\"bindings\":[],\"libraries\":[{\"libraryId\":\"love\",\"resources\":["
				+ "{\"bindingId\":\"a\",\"kind\":\"Log\",\"providerKind\":\"memory-log\",\"resourceRef\":\"history-a\"},"
				+ "{\"bindingId\":\"b\",\"kind\":\"Vault\",\"providerKind\":\"memory-vault\",\"resourceRef\":\"history-a\"}"
				+ "]}]}";

			LibraryManifestException duplicate = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse(json);
				}
			);
			Assert.Contains("duplicate resourceRef", duplicate.Message);
		}

		[Fact]
		public void DuplicateCopyIdsAreRejected()
		{
			string json =
				"{\"bindings\":["
				+ "{\"chronicleId\":\"digihouse/posterity/live\",\"copyId\":\"A\",\"isDefault\":true,\"log\":\"love:history-a\",\"vault\":\"love:media-a\"},"
				+ "{\"chronicleId\":\"digihouse/posterity/live\",\"copyId\":\"A\",\"isDefault\":false,\"log\":\"love:history-d\",\"vault\":\"love:media-d\"}"
				+ "],\"libraries\":[]}";

			LibraryManifestException duplicate = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse(json);
				}
			);
			Assert.Contains("duplicate copyId", duplicate.Message);
		}

		[Fact]
		public void DuplicateDefaultsPerChronicleAreRejected()
		{
			string json =
				"{\"bindings\":["
				+ "{\"chronicleId\":\"digihouse/posterity/live\",\"copyId\":\"A\",\"isDefault\":true,\"log\":\"love:history-a\",\"vault\":\"love:media-a\"},"
				+ "{\"chronicleId\":\"digihouse/posterity/live\",\"copyId\":\"D\",\"isDefault\":true,\"log\":\"love:history-d\",\"vault\":\"love:media-d\"}"
				+ "],\"libraries\":[]}";

			LibraryManifestException duplicate = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse(json);
				}
			);
			Assert.Contains("duplicate defaults", duplicate.Message);
		}

		[Fact]
		public void InvalidKindsAreRejected()
		{
			string json =
				"{\"bindings\":[],\"libraries\":[{\"libraryId\":\"love\",\"resources\":["
				+ "{\"bindingId\":\"a\",\"kind\":\"Tape\",\"providerKind\":\"memory-log\",\"resourceRef\":\"history-a\"}"
				+ "]}]}";

			LibraryManifestException invalid = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse(json);
				}
			);
			Assert.Contains("kind", invalid.Message);
		}

		[Fact]
		public void SecretAndWriterTokenFieldsAreRejected()
		{
			string writerTokenJson =
				"{\"bindings\":[],\"libraries\":[],\"writerToken\":\"1010\"}";
			LibraryManifestException writerToken = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse(writerTokenJson);
				}
			);
			Assert.Contains("writer-token", writerToken.Message);

			string secretJson =
				"{\"bindings\":[],\"libraries\":[{\"libraryId\":\"love\",\"resources\":[],\"secret\":\"hidden\"}]}";
			LibraryManifestException secret = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryManifest.Parse(secretJson);
				}
			);
			Assert.Contains("secret", secret.Message);
		}

		[Fact]
		public void DuplicateJsonKeysAreRejected()
		{
			LibraryManifestException duplicate = Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryJson.Parse("{\"libraries\":[],\"libraries\":[]}");
				}
			);
			Assert.Contains("duplicate key", duplicate.Message);
		}
		#endregion

		#region nested types
		private sealed class LibraryAcceptanceRoundTrip
		{
			#region constructors
			private LibraryAcceptanceRoundTrip(
				LibraryCatalog catalog,
				CopyBindingResolver resolver
			)
			{
				Catalog = catalog;
				Resolver = resolver;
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
			#endregion

			#region functions
			public static Task<LibraryAcceptanceRoundTrip> CreateAsync()
			{
				Library love = new Library("love");
				love.RegisterUnboundLog("history-a", "memory-log", "love-history-a");
				love.RegisterUnboundVault("media-a", "memory-vault", "love-media-a");
				love.RegisterUnboundLog("history-d", "memory-log", "love-history-d");
				love.RegisterUnboundVault("media-d", "memory-vault", "love-media-d");

				Library omaha = new Library("omaha");
				omaha.RegisterUnboundLog("history-b", "memory-log", "omaha-history-b");
				omaha.RegisterUnboundVault("media-b", "memory-vault", "omaha-media-b");

				Library external = new Library("external");
				external.RegisterUnboundLog("history-c", "memory-log", "external-history-c");
				external.RegisterUnboundVault("media-c", "memory-vault", "external-media-c");

				LibraryCatalog catalog = new LibraryCatalog();
				catalog.RegisterLibrary(love);
				catalog.RegisterLibrary(omaha);
				catalog.RegisterLibrary(external);

				CopyBindingResolver resolver = new CopyBindingResolver(catalog);
				resolver.RegisterCopy(
					LibraryTestHelpers.CreateBinding(
						"A",
						"love",
						"history-a",
						"love",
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
						"omaha",
						"history-b",
						"omaha",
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
						"external",
						"history-c",
						"external",
						"media-c",
						false,
						LibraryTestHelpers.CreateMetadata(
							"archive",
							"External drive",
							true,
							"verified through 900 last week"
						)
					)
				);
				resolver.RegisterCopy(
					LibraryTestHelpers.CreateBinding(
						"D",
						"love",
						"history-d",
						"love",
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

				return Task.FromResult(new LibraryAcceptanceRoundTrip(catalog, resolver));
			}
			#endregion
		}
		#endregion
	}
}
