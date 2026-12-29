using CommandLine;

namespace BigRedProf.Data.PackRatCompiler.Test
{
	public class ProgramTests
	{
		#region methods
		[Fact]
		[Trait("Region", "methods")]
		public void HandleParseError_ShouldExitCleanlyForVersionRequested()
		{
			IEnumerable<Error> errors = ParseAndGetErrors("--version");

			int exitCode = Program.HandleParseError(errors);

			Assert.Equal(0, exitCode);
		}

		[Fact]
		[Trait("Region", "methods")]
		public void HandleParseError_ShouldExitCleanlyForHelpRequested()
		{
			IEnumerable<Error> errors = ParseAndGetErrors("--help");

			int exitCode = Program.HandleParseError(errors);

			Assert.Equal(0, exitCode);
		}

		[Fact]
		[Trait("Region", "methods")]
		public void HandleParseError_ShouldReportInvalidUsageForOtherErrors()
		{
			// Omits the required -o/--outputPath option.
			IEnumerable<Error> errors = ParseAndGetErrors();

			int exitCode = Program.HandleParseError(errors);

			Assert.Equal(1, exitCode);
		}

		private static IEnumerable<Error> ParseAndGetErrors(params string[] args)
		{
			ParserResult<CommandLineOptions> result =
				CommandLine.Parser.Default.ParseArguments<CommandLineOptions>(args);
			NotParsed<CommandLineOptions> notParsed = Assert.IsType<NotParsed<CommandLineOptions>>(result);
			return notParsed.Errors;
		}
		#endregion
	}
}
