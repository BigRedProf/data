using BigRedProf.Data.Storage.Libraries;
using Xunit;

namespace BigRedProf.Data.Storage.Test.Libraries
{
	public class LibraryJsonTests
	{
		#region parser tests
		[Fact]
		public void ParsesStringsEscapesArraysObjectsBooleansAndNull()
		{
			LibraryJsonValue value = LibraryJson.Parse(
				"{\"flag\":true,\"missing\":null,\"name\":\"Love \\\"Library\\\"\",\"items\":[false,\"a\\nb\"]}"
			);
			Assert.Equal(LibraryJsonKind.Object, value.Kind);
			Assert.True(value.GetObject()["flag"].GetBoolean());
			Assert.True(value.GetObject()["missing"].IsNull());
			Assert.Equal("Love \"Library\"", value.GetObject()["name"].GetString());
			Assert.Equal(2, value.GetObject()["items"].GetArray().Count);
			Assert.False(value.GetObject()["items"].GetArray()[0].GetBoolean());
			Assert.Equal("a\nb", value.GetObject()["items"].GetArray()[1].GetString());
		}

		[Fact]
		public void RejectsNumbersTrailingCommasAndTrailingContent()
		{
			Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryJson.Parse("1");
				}
			);
			Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryJson.Parse("[true,]");
				}
			);
			Assert.Throws<LibraryManifestException>(
				() =>
				{
					LibraryJson.Parse("{\"a\":true} extra");
				}
			);
		}

		[Fact]
		public void WriterEmitsCanonicalKeyOrder()
		{
			LibraryJsonValue value = LibraryJson.Parse("{\"b\":true,\"a\":null}");
			Assert.Equal("{\"a\":null,\"b\":true}", LibraryJson.Write(value));
		}
		#endregion
	}
}
