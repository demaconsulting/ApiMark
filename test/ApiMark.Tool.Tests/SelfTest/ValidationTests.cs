// cspell:ignore runint baseint settargetdouble
using ApiMark.Tool.Cli;
using ApiMark.Tool.SelfTest;
using DemaConsulting.TestResults;
using DemaConsulting.TestResults.IO;
using Xunit;

namespace ApiMark.Tool.Tests.SelfTest;

/// <summary>Unit tests for <see cref="Validation"/>.</summary>
[Collection("Console")]
public sealed class ValidationTests
{
    /// <summary>
    ///     Validates that the header, the separator, and every row of the validation information
    ///     table have the same width.
    /// </summary>
    [Fact]
    public void Validation_Run_InformationTable_AllRowsHaveSameWidth()
    {
        // Arrange: a log file to capture the output of a silent context
        var logFile = Path.Join(Path.GetTempPath(), $"validation_test_{Guid.NewGuid():N}.log");
        try
        {
            using (var context = Context.Create(["--silent", "--log", logFile]))
            {
                // Act: run validation, which writes the information table
                Validation.Run(context);
            }

            // Assert: the header, separator, and all five value rows have one width
            var rows = File.ReadAllLines(logFile).Where(line => line.StartsWith('|')).ToList();
            Assert.Equal(7, rows.Count);
            Assert.All(rows, row => Assert.Equal(rows[0].Length, row.Length));
            Assert.Contains(rows, row => row.StartsWith("| Time Stamp", StringComparison.Ordinal));
        }
        finally
        {
            if (File.Exists(logFile))
            {
                File.Delete(logFile);
            }
        }
    }

    /// <summary>
    ///     Validates that Validation.Run writes the results file into a folder that does not exist yet.
    /// </summary>
    [Fact]
    public void Validation_Run_WithResultsFileInMissingFolder_WritesFile()
    {
        // Arrange: a TRX path below a folder that does not exist
        var rootDir = Path.Join(Path.GetTempPath(), $"validation_test_{Guid.NewGuid():N}");
        var trxFile = Path.Join(rootDir, "results", "validation.trx");
        try
        {
            using var context = Context.Create(["--silent", "--results", trxFile]);

            // Act: run validation with the results file in the missing folder
            Validation.Run(context);

            // Assert: the folder and the TRX file were created, and no error was reported
            Assert.Contains("<TestRun", File.ReadAllText(trxFile), StringComparison.Ordinal);
            Assert.Equal(0, context.ExitCode);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    /// <summary>
    ///     Validates that Validation.Run reports an error and sets ExitCode to 1 when the folder of
    ///     the results file cannot be created because a file has its name.
    /// </summary>
    [Fact]
    public void Validation_Run_WithResultsFolderBlockedByFile_ReportsError()
    {
        // Arrange: a file that stands where the folder of the results file must be, and a log to capture errors
        var blockingFile = Path.Join(Path.GetTempPath(), $"validation_test_{Guid.NewGuid():N}.txt");
        var logFile = Path.Join(Path.GetTempPath(), $"validation_test_{Guid.NewGuid():N}.log");
        File.WriteAllText(blockingFile, "not a folder");
        try
        {
            var trxFile = Path.Join(blockingFile, "validation.trx");
            using (var context = Context.Create(["--silent", "--log", logFile, "--results", trxFile]))
            {
                // Act: run validation with the results file below the blocking file
                Validation.Run(context);

                // Assert: the error sets exit code 1
                Assert.Equal(1, context.ExitCode);
            }

            // Assert: the error is reported in the usual form
            Assert.Contains("Error: Failed to write results file:", File.ReadAllText(logFile), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(blockingFile);
            if (File.Exists(logFile))
            {
                File.Delete(logFile);
            }
        }
    }

    /// <summary>
    ///     Validates that running self-validation with a valid context exits with code 0.
    /// </summary>
    [Fact]
    public void Validation_Run_WithValidContext_ExitsZero()
    {
        // Arrange: create a context with --validate and --silent to suppress console output
        using var context = Context.Create(["--validate", "--silent"]);

        // Act
        Validation.Run(context);

        // Assert: all self-tests must pass and ExitCode must be 0
        Assert.Equal(0, context.ExitCode);
    }

    /// <summary>
    ///     Validates that Validation.Run writes a .trx results file when --results specifies a .trx path.
    /// </summary>
    [Fact]
    public void Validation_Run_WithResultsTrxFile_CreatesTrxFile()
    {
        // Arrange: create a temporary .trx path and a context requesting results output
        var trxPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".trx");

        try
        {
            using var context = Context.Create(["--validate", "--silent", "--results", trxPath]);

            // Act
            Validation.Run(context);

            // Assert: the .trx file must exist and round-trip both test names and outcomes
            Assert.True(File.Exists(trxPath), "TRX results file must be created");
            var trxContent = File.ReadAllText(trxPath);
            var trxResults = TrxSerializer.Deserialize(trxContent);
            Assert.Equal(9, trxResults.Results.Count);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_VersionDisplay" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_HelpDisplay" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_DotNetGeneration" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_GradualDisclosureOutput" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_VhdlGeneration" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_DotNetEnforceDocs" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(trxResults.Results, r => r.Name == "ApiMark_VhdlEnforceDocs" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_CppGeneration" &&
                     (r.Outcome == TestOutcome.Passed || r.Outcome == TestOutcome.NotExecuted));
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_CppEnforceDocs" &&
                     (r.Outcome == TestOutcome.Passed || r.Outcome == TestOutcome.NotExecuted));
        }
        finally
        {
            // Clean up the temporary results file regardless of test outcome
            if (File.Exists(trxPath))
            {
                File.Delete(trxPath);
            }
        }
    }

    /// <summary>
    ///     Validates that Validation.Run writes an .xml results file when --results specifies a .xml path.
    /// </summary>
    [Fact]
    public void Validation_Run_WithResultsXmlFile_CreatesXmlFile()
    {
        // Arrange: create a temporary .xml path and a context requesting results output
        var xmlPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");

        try
        {
            using var context = Context.Create(["--validate", "--silent", "--results", xmlPath]);

            // Act
            Validation.Run(context);

            // Assert: the .xml file must exist and round-trip both test names and outcomes
            Assert.True(File.Exists(xmlPath), "XML results file must be created");
            var xmlContent = File.ReadAllText(xmlPath);
            var xmlResults = JUnitSerializer.Deserialize(xmlContent);
            Assert.Equal(9, xmlResults.Results.Count);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_VersionDisplay" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_HelpDisplay" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_DotNetGeneration" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_GradualDisclosureOutput" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_VhdlGeneration" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_DotNetEnforceDocs" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(xmlResults.Results, r => r.Name == "ApiMark_VhdlEnforceDocs" && r.Outcome == TestOutcome.Passed);
            Assert.Contains(
                xmlResults.Results,
                r => r.Name == "ApiMark_CppGeneration" &&
                     (r.Outcome == TestOutcome.Passed || r.Outcome == TestOutcome.NotExecuted));
            Assert.Contains(
                xmlResults.Results,
                r => r.Name == "ApiMark_CppEnforceDocs" &&
                     (r.Outcome == TestOutcome.Passed || r.Outcome == TestOutcome.NotExecuted));
        }
        finally
        {
            // Clean up the temporary results file regardless of test outcome
            if (File.Exists(xmlPath))
            {
                File.Delete(xmlPath);
            }
        }
    }

    /// <summary>
    ///     Validates that an unsupported results file extension causes ExitCode to be set to 1.
    /// </summary>
    [Fact]
    public void Validation_Run_WithUnsupportedResultsExtension_SetsExitCodeToOne()
    {
        // Arrange: create a context with an unsupported .json extension for results
        var jsonPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        using var context = Context.Create(["--validate", "--silent", "--results", jsonPath]);

        // Act
        Validation.Run(context);

        // Assert: unsupported extension must cause WriteError and set ExitCode to 1
        Assert.Equal(1, context.ExitCode);
    }

    /// <summary>
    ///     Validates that Validation.Run produces output mentioning both self-test names.
    /// </summary>
    [Fact]
    public void Validation_Run_WritesVersionAndHelpTestResults()
    {
        // Arrange: create a temporary log file to capture output
        var logPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".log");

        try
        {
            // Act: run validation inside a block so the context is disposed (flushing the log)
            // before the file is read
            using (var context = Context.Create(["--validate", "--silent", "--log", logPath]))
            {
                Validation.Run(context);
            }

            // Assert: the log must contain both self-test names
            var output = File.ReadAllText(logPath);
            Assert.Multiple(
                () => Assert.Contains("ApiMark_VersionDisplay", output),
                () => Assert.Contains("ApiMark_HelpDisplay", output));
        }
        finally
        {
            // Clean up the temporary log file regardless of test outcome
            if (File.Exists(logPath))
            {
                File.Delete(logPath);
            }
        }
    }

    /// <summary>
    ///     Validates that passing a null context to Validation.Run throws ArgumentNullException.
    /// </summary>
    [Fact]
    public void Validation_Run_NullContext_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert: null context must throw ArgumentNullException
        Assert.Throws<ArgumentNullException>(() => Validation.Run(null!));
    }

    /// <summary>
    ///     Validates that Validation.Run produces output mentioning all three functional
    ///     generation test names.
    /// </summary>
    [Fact]
    public void Validation_Run_WritesFunctionalGenerationTestResults()
    {
        // Arrange: create a temporary log file to capture output
        var logPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".log");

        try
        {
            // Act
            using (var context = Context.Create(["--validate", "--silent", "--log", logPath]))
            {
                Validation.Run(context);
            }

            // Assert: the log must mention all three functional generation tests
            var output = File.ReadAllText(logPath);
            Assert.Multiple(
                () => Assert.Contains("ApiMark_DotNetGeneration", output),
                () => Assert.Contains("ApiMark_GradualDisclosureOutput", output),
                () => Assert.Contains("ApiMark_CppGeneration", output),
                () => Assert.Contains("ApiMark_VhdlGeneration", output),
                () => Assert.Contains("ApiMark_DotNetEnforceDocs", output),
                () => Assert.Contains("ApiMark_CppEnforceDocs", output),
                () => Assert.Contains("ApiMark_VhdlEnforceDocs", output));
        }
        finally
        {
            if (File.Exists(logPath))
            {
                File.Delete(logPath);
            }
        }
    }

    /// <summary>
    ///     Validates that Validation.Run's summary output includes a "Skipped: N" line.
    /// </summary>
    [Fact]
    public void Validation_Run_WritesSkippedSummaryLine()
    {
        // Arrange: create a temporary log file to capture output
        var logPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".log");

        try
        {
            // Act
            using (var context = Context.Create(["--validate", "--silent", "--log", logPath]))
            {
                Validation.Run(context);
            }

            // Assert: the summary must include a "Skipped: N" line regardless of clang availability
            var output = File.ReadAllText(logPath);
            Assert.Matches(@"Skipped: \d+", output);
        }
        finally
        {
            if (File.Exists(logPath))
            {
                File.Delete(logPath);
            }
        }
    }

    /// <summary>
    ///     Validates that the C++ functional tests (generation and enforcement) are Skipped
    ///     (not Failed) and do not affect the exit code when clang cannot be located, by forcing
    ///     <c>APIMARK_CLANG_PATH</c> to point at a nonexistent path for the duration of the test.
    /// </summary>
    [Fact]
    public void Validation_Run_CppTestsSkippedWhenClangUnavailable()
    {
        // Arrange: force clang discovery to fail by overriding the env var with a bogus path;
        // restore the original value in `finally` to avoid poisoning other tests in the run
        const string ClangPathEnvVar = "APIMARK_CLANG_PATH";
        var originalValue = Environment.GetEnvironmentVariable(ClangPathEnvVar);
        var bogusPath = Path.Join(Path.GetTempPath(), $"apimark_no_such_clang_{Guid.NewGuid():N}.exe");
        Environment.SetEnvironmentVariable(ClangPathEnvVar, bogusPath);

        var trxPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".trx");
        try
        {
            using var context = Context.Create(["--validate", "--silent", "--results", trxPath]);

            // Act
            Validation.Run(context);

            // Assert: both C++ tests must be recorded as NotExecuted (skipped), and the overall
            // exit code must remain 0 since a skip is not a failure
            Assert.Equal(0, context.ExitCode);
            var trxContent = File.ReadAllText(trxPath);
            var trxResults = TrxSerializer.Deserialize(trxContent);
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_CppGeneration" && r.Outcome == TestOutcome.NotExecuted);
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_CppEnforceDocs" && r.Outcome == TestOutcome.NotExecuted);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ClangPathEnvVar, originalValue);
            if (File.Exists(trxPath))
            {
                File.Delete(trxPath);
            }
        }
    }

    /// <summary>
    ///     Validates that the DotNet enforce-docs functional self-test passes, confirming that
    ///     the documentation-coverage check of the generated sample assembly reports nothing when
    ///     it is fully documented and exactly the method whose documentation was removed otherwise.
    /// </summary>
    [Fact]
    public void Validation_Run_DotNetEnforceDocsTestPasses()
    {
        // Arrange
        var trxPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".trx");

        try
        {
            using var context = Context.Create(["--validate", "--silent", "--results", trxPath]);

            // Act
            Validation.Run(context);

            // Assert: the enforce-docs test must pass and must not affect the overall exit code
            Assert.Equal(0, context.ExitCode);
            var trxContent = File.ReadAllText(trxPath);
            var trxResults = TrxSerializer.Deserialize(trxContent);
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_DotNetEnforceDocs" && r.Outcome == TestOutcome.Passed);
        }
        finally
        {
            if (File.Exists(trxPath))
            {
                File.Delete(trxPath);
            }
        }
    }

    /// <summary>
    ///     Validates that the VHDL enforce-docs functional self-test passes, confirming that the
    ///     documentation-coverage checker correctly detects an intentionally undocumented
    ///     declaration in the embedded sample source.
    /// </summary>
    [Fact]
    public void Validation_Run_VhdlEnforceDocsTestPasses()
    {
        // Arrange
        var trxPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".trx");

        try
        {
            using var context = Context.Create(["--validate", "--silent", "--results", trxPath]);

            // Act
            Validation.Run(context);

            // Assert: the enforce-docs test must pass and must not affect the overall exit code
            Assert.Equal(0, context.ExitCode);
            var trxContent = File.ReadAllText(trxPath);
            var trxResults = TrxSerializer.Deserialize(trxContent);
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_VhdlEnforceDocs" && r.Outcome == TestOutcome.Passed);
        }
        finally
        {
            if (File.Exists(trxPath))
            {
                File.Delete(trxPath);
            }
        }
    }

    /// <summary>
    ///     Validates that the .NET gradual-disclosure functional self-test passes, confirming that its
    ///     link check accepts the numbered anchor <c>settargetdouble-1</c> of the sample's third
    ///     <c>SetTarget</c> overload, whose heading repeats the slug of another overload.
    /// </summary>
    [Fact]
    public void Validation_Run_DotNetGradualDisclosureWithCollidingOverloads_Passes()
    {
        // Arrange
        var trxPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".trx");

        try
        {
            using var context = Context.Create(["--validate", "--silent", "--results", trxPath]);

            // Act
            Validation.Run(context);

            // Assert: the gradual-disclosure test must pass
            Assert.Equal(0, context.ExitCode);
            var trxResults = TrxSerializer.Deserialize(File.ReadAllText(trxPath));
            Assert.Contains(
                trxResults.Results,
                r => r.Name == "ApiMark_GradualDisclosureOutput" && r.Outcome == TestOutcome.Passed);
        }
        finally
        {
            if (File.Exists(trxPath))
            {
                File.Delete(trxPath);
            }
        }
    }

    /// <summary>
    ///     Validates that repeated heading slugs are numbered as GitHub numbers them, skipping ids
    ///     already taken: <c># A</c>, <c>## A</c>, <c>## A-1</c>, <c>## A</c> give <c>a</c>, <c>a-1</c>,
    ///     <c>a-1-1</c> (the heading's own slug <c>a-1</c> is already taken), and <c>a-2</c>.
    /// </summary>
    [Fact]
    public void Validation_ReadPageAnchors_RepeatedHeadings_NumbersLikeGitHub()
    {
        // Arrange
        string[] lines = ["# A", "", "## A", "", "## A-1", "", "## A"];

        // Act
        var ids = Validation.ReadPageAnchors(lines);

        // Assert
        Assert.Equal(["a", "a-1", "a-1-1", "a-2"], ids);
    }

    /// <summary>
    ///     Validates that a heading's id is built from its rendered text: a link is replaced by its
    ///     label, the closing <c>#</c> sequence and raw HTML tags are dropped, and backslash escapes
    ///     are ignored, while a <c>#</c> inside a word is kept as text.
    /// </summary>
    [Fact]
    public void Validation_ReadPageAnchors_HeadingWithLink_UsesLinkText()
    {
        // Arrange
        string[] lines =
        [
            "### Inherited from [Base](../Base.md)\\<int\\>",
            "## Closing ##",
            "## <span>Tagged</span> C#",
        ];

        // Act
        var ids = Validation.ReadPageAnchors(lines);

        // Assert
        Assert.Equal(["inherited-from-baseint", "closing", "tagged-c"], ids);
    }

    /// <summary>
    ///     Validates that an explicit <c>&lt;a id&gt;</c> or <c>&lt;a name&gt;</c> anchor adds its
    ///     literal id without taking part in the heading numbering, so an explicit id equal to a
    ///     heading id is listed twice.
    /// </summary>
    [Fact]
    public void Validation_ReadPageAnchors_ExplicitAnchor_Included()
    {
        // Arrange
        string[] lines = ["<a id=\"x\"></a>", "## X", "<a name=\"operator-plus\"></a>", "## X"];

        // Act
        var ids = Validation.ReadPageAnchors(lines);

        // Assert: the headings are numbered as if the anchors were not there
        Assert.Equal(["x", "x", "operator-plus", "x-1"], ids);
    }

    /// <summary>Validates that headings and anchors inside a fenced code block are ignored.</summary>
    [Fact]
    public void Validation_ReadPageAnchors_FencedHeading_Ignored()
    {
        // Arrange
        string[] lines = ["# Title", "```csharp", "# not a heading", "<a id=\"code\"></a>", "```", "## Title"];

        // Act
        var ids = Validation.ReadPageAnchors(lines);

        // Assert
        Assert.Equal(["title", "title-1"], ids);
    }

    /// <summary>
    ///     Validates that the link check accepts a link to the numbered id of a repeated heading, and
    ///     reports a page whose explicit anchor repeats the id of one of its headings.
    /// </summary>
    [Fact]
    public void Validation_CheckLinksResolve_NumberedAnchorAndRepeatedId_ResolvedAndReported()
    {
        // Arrange: a page with two headings that share a slug, linked by the numbered id
        var directory = Path.Join(Path.GetTempPath(), $"validation_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Join(directory, "Page.md"), "# Page\n\n## Run(int)\n\n## Run(int[])\n");
            File.WriteAllText(Path.Join(directory, "Index.md"), "# Index\n\nSee [Run(int[])](Page.md#runint-1).\n");

            // Act
            var resolved = Validation.CheckLinksResolve(directory);
            File.WriteAllText(Path.Join(directory, "Page.md"), "# Page\n\n<a id=\"runint\"></a>\n\n## Run(int)\n");
            var repeated = Validation.CheckLinksResolve(directory);

            // Assert
            Assert.Null(resolved);
            Assert.Equal("Page Page.md repeats anchor id 'runint'", repeated);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
