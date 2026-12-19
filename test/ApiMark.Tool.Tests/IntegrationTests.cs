using System.Text.RegularExpressions;
using ApiMark.Tool.Cli;
using ApiMark.Tool.SelfTest;
using DemaConsulting.FileScope;
using DemaConsulting.HelpCards.Catalog;
using DemaConsulting.HelpCards.Testing;
using Xunit;

namespace ApiMark.Tool.Tests;

/// <summary>
///     System-level integration tests that run the ApiMark tool out of process via <c>dotnet</c>.
/// </summary>
public class IntegrationTests
{
    /// <summary>
    ///     The path of the tool assembly in the test output folder.
    /// </summary>
    private readonly string _dllPath;

    /// <summary>
    ///     Initializes the test by locating the tool assembly.
    /// </summary>
    public IntegrationTests()
    {
        // The DLL is in the same folder as the test assembly because the test project references the tool
        _dllPath = Path.Join(AppContext.BaseDirectory, "ApiMark.Tool.dll");

        Assert.True(File.Exists(_dllPath), $"Could not find the ApiMark tool DLL at {_dllPath}");
    }

    /// <summary>
    ///     Test that the help verb lists the help topics.
    /// </summary>
    [Fact]
    public void ApiMarkTool_HelpTopics_HelpVerb_ListsTopics()
    {
        // Arrange: (none — constructor initializes _dllPath)

        // Act: run the tool with the help verb
        var exitCode = Runner.Run(
            out var output,
            "dotnet",
            _dllPath,
            "help");

        // Assert: the topic heading and a row for every topic are printed, without the banner
        Assert.Equal(0, exitCode);
        Assert.Matches($@"(?m)^Help topics \({Regex.Escape(HelpCommand.ToolName)} help <topic>\):", output);
        foreach (var topic in HelpCommand.RootCardIds)
        {
            Assert.Matches($@"(?m)^[ \t]*{Regex.Escape(topic)}[ \t]{{2,}}\S", output);
        }

        Assert.DoesNotContain("Copyright", output);
    }

    /// <summary>
    ///     Test that an unknown help topic returns the usage-error exit code.
    /// </summary>
    [Fact]
    public void ApiMarkTool_HelpTopics_UnknownTopic_ReturnsUsageError()
    {
        // Arrange: (none — constructor initializes _dllPath)

        // Act: ask for a topic that does not exist
        var exitCode = Runner.Run(
            out var output,
            "dotnet",
            _dllPath,
            "help",
            "no-such-topic");

        // Assert: exit code 2 and a message that names the topic
        Assert.Equal(2, exitCode);
        Assert.Contains("no-such-topic", output);
    }

    /// <summary>
    ///     Test that every command example in the help cards gives the result that its card states.
    /// </summary>
    [Fact]
    public void ApiMarkTool_HelpExamples_AllCommandExamples_GiveStatedResults()
    {
        // Arrange: the catalog the tool ships, the input files that the examples read, and the sample
        // .NET assembly of the self-validation, which the .NET examples read as MyLib.dll and MyLib.xml
        var catalog = HelpCatalog.Create(HelpCommand.CreateOptions().GetCatalogConfiguration());
        var exampleFiles = Directory.GetFiles(Path.Join(AppContext.BaseDirectory, "TestData", "HelpExamples"));
        var sampleDirectory = Path.Join(Path.GetTempPath(), $"apimark_help_sample_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(sampleDirectory);
            var (assemblyPath, xmlDocPath) = Validation.WriteSampleAssembly(sampleDirectory);
            var inputs = exampleFiles
                .Select(file => (Source: file, Name: Path.GetFileName(file)))
                .Append((Source: assemblyPath, Name: "MyLib.dll"))
                .Append((Source: xmlDocPath, Name: "MyLib.xml"))
                .ToList();

            // Act: run every command example against the built tool in the runner's scratch folder; the runner
            // compares the exit codes and the 'expect' fragments. The inputs are copied in before every command
            // unless the card saved a file of the same name from its own source example, which wins.
            var report = HelpExampleRunner.Run(catalog, invocation =>
            {
                foreach (var (source, name) in inputs)
                {
                    var target = Path.Join(invocation.WorkingDirectory, name);
                    if (!File.Exists(target))
                    {
                        File.Copy(source, target);
                    }
                }

                var exitCode = Runner.RunInDirectory(
                    out var output,
                    invocation.WorkingDirectory,
                    "dotnet",
                    [_dllPath, .. invocation.Arguments]);
                return new HelpExampleOutcome(exitCode, output);
            });

            // Assert: the cards hold command examples, and every one gave the result its card states
            Assert.True(report.CommandsRun > 0, "The help cards contain no command examples.");
            report.AssertSucceeded();
        }
        finally
        {
            // Clean up the sample assembly folder
            if (Directory.Exists(sampleDirectory))
            {
                Directory.Delete(sampleDirectory, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Test that --log and --results write into folders that do not exist yet, creating them.
    /// </summary>
    [Fact]
    public void ApiMarkTool_OutputFiles_MissingFolder_CreatesFolders()
    {
        // Arrange: log and results paths below folders that do not exist
        var rootDir = Path.Join(Path.GetTempPath(), $"integration_test_{Guid.NewGuid():N}");
        var logFile = Path.Join(rootDir, "logs", "tool.log");
        var resultsFile = Path.Join(rootDir, "results", "validation.trx");
        try
        {
            // Act: run validation with both output files in missing folders
            var exitCode = Runner.Run(
                out var output,
                "dotnet",
                _dllPath,
                "--validate",
                "--log",
                logFile,
                "--results",
                resultsFile);

            // Assert: success, and both files were written into the new folders
            Assert.True(exitCode == 0, output);
            Assert.Contains("Total Tests:", File.ReadAllText(logFile), StringComparison.Ordinal);
            Assert.Contains("<TestRun", File.ReadAllText(resultsFile), StringComparison.Ordinal);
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
    ///     Test that a log folder that cannot be created is reported as an error with exit code 1.
    /// </summary>
    [Fact]
    public void ApiMarkTool_LogFlag_FolderCannotBeCreated_ReportsError()
    {
        // Arrange: a file that stands where the folder of the log file must be
        var blockingFile = Path.Join(Path.GetTempPath(), $"integration_test_{Guid.NewGuid():N}.txt");
        File.WriteAllText(blockingFile, "not a folder");
        try
        {
            // Act: run the tool with a log file inside the blocking file
            var exitCode = Runner.Run(
                out var output,
                "dotnet",
                _dllPath,
                "--log",
                Path.Join(blockingFile, "tool.log"));

            // Assert: a single error line and exit code 1, not a crash
            Assert.Equal(1, exitCode);
            Assert.StartsWith("Error: Failed to open log file", output.Trim(), StringComparison.Ordinal);
            Assert.DoesNotContain("Unexpected error", output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    /// <summary>
    ///     Test that a results folder that cannot be created is reported as an error with exit code 1.
    /// </summary>
    [Fact]
    public void ApiMarkTool_ResultsFlag_FolderCannotBeCreated_ReportsError()
    {
        // Arrange: a file that stands where the folder of the results file must be
        var blockingFile = Path.Join(Path.GetTempPath(), $"integration_test_{Guid.NewGuid():N}.txt");
        File.WriteAllText(blockingFile, "not a folder");
        try
        {
            // Act: run validation with the results file inside the blocking file
            var exitCode = Runner.Run(
                out var output,
                "dotnet",
                _dllPath,
                "--validate",
                "--results",
                Path.Join(blockingFile, "validation.trx"));

            // Assert: the tests ran, the write failure is an error line, and the exit code is 1, not a crash
            Assert.Equal(1, exitCode);
            Assert.Contains("Total Tests:", output, StringComparison.Ordinal);
            Assert.Contains("Error: Failed to write results file:", output, StringComparison.Ordinal);
            Assert.DoesNotContain("Unexpected error", output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    /// <summary>
    ///     Test that rerunning the tool deletes exactly the pages of its earlier run that it does not write
    ///     again: the pages of a removed type, and the gradual pages after a switch to single-file output,
    ///     while every folder stays (an emptied one without files) and a file the user put in the output
    ///     folder is never touched.
    /// </summary>
    [Fact]
    public void ApiMarkTool_StalePages_ItemRemovedAndFormatSwitched_DeletesOnlyPagesItWrote()
    {
        // Arrange: the sample assembly and an output folder that also holds a user file
        var rootDir = Path.Join(Path.GetTempPath(), $"integration_test_{Guid.NewGuid():N}");
        var output = Path.Join(rootDir, "api");
        try
        {
            Directory.CreateDirectory(output);
            var (assemblyPath, xmlDocPath) = Validation.WriteSampleAssembly(rootDir);
            var userFile = Path.Join(output, "notes.md");
            File.WriteAllText(userFile, "# My notes\n");
            string[] common = [_dllPath, "dotnet", "--assembly", assemblyPath, "--xml-doc", xmlDocPath, "--output", output];

            // Act: gradual output with both types, then without Thermostat, then single-file output
            var firstExit = Runner.Run(out var firstOutput, "dotnet", common);
            var thermostatPageWritten = File.Exists(Path.Join(output, "ApiMarkSample", "Thermostat.md"));
            var secondExit = Runner.Run(out var secondOutput, "dotnet", [.. common, "--exclude", "ApiMarkSample.Thermostat"]);
            var thermostatPageAfterRemoval = File.Exists(Path.Join(output, "ApiMarkSample", "Thermostat.md"));
            var thermostatFolder = Path.Join(output, "ApiMarkSample", "Thermostat");
            var thermostatFolderAfterRemoval = Directory.Exists(thermostatFolder);
            var thermostatFilesAfterRemoval = thermostatFolderAfterRemoval
                ? Directory.GetFiles(thermostatFolder, "*", SearchOption.AllDirectories)
                : [];
            var readingPageAfterRemoval = File.Exists(Path.Join(output, "ApiMarkSample", "Reading.md"));
            var thirdExit = Runner.Run(out var thirdOutput, "dotnet", [.. common, "--format", "single-file"]);

            // Assert: every run succeeds; the removed type's pages go after the second run, and its
            // emptied folder stays without files
            Assert.True(firstExit == 0, firstOutput);
            Assert.True(secondExit == 0, secondOutput);
            Assert.True(thirdExit == 0, thirdOutput);
            Assert.True(thermostatPageWritten);
            Assert.False(thermostatPageAfterRemoval);
            Assert.True(thermostatFolderAfterRemoval);
            Assert.Empty(thermostatFilesAfterRemoval);
            Assert.True(readingPageAfterRemoval);

            // Assert: after the format switch the only files left are the page list, api.md, and the
            // user file; the gradual folders stay without files
            var files = Directory.GetFiles(output, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(output, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal);
            Assert.Equal([".apimark-manifest", "api.md", "notes.md"], files);
            Assert.Equal("# My notes\n", File.ReadAllText(userFile));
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
    ///     Test that two runs with different <c>--manifest-key</c> values that share one output folder keep
    ///     each other's pages across reruns, and that each run still deletes its own stale pages.
    /// </summary>
    [Fact]
    public void ApiMarkTool_StalePages_TwoManifestKeysShareFolder_KeepEachOthersPages()
    {
        // Arrange: two VHDL sources and one output folder that also holds a user file
        var rootDir = Path.Join(Path.GetTempPath(), $"integration_test_{Guid.NewGuid():N}");
        var output = Path.Join(rootDir, "api");
        try
        {
            Directory.CreateDirectory(output);
            var userFile = Path.Join(output, "notes.md");
            File.WriteAllText(userFile, "# My notes\n");
            var sourceA = Path.Join(rootDir, "a.vhd");
            var sourceB = Path.Join(rootDir, "b.vhd");
            WriteVhdlSource(sourceA, "alpha", "beta");
            WriteVhdlSource(sourceB, "gamma", "delta");
            string[] runA = [_dllPath, "vhdl", "--source", sourceA, "--output", output, "--manifest-key", "a"];
            string[] runB = [_dllPath, "vhdl", "--source", sourceB, "--output", output, "--manifest-key", "b"];

            // Act: both runs, then both again with the same sources
            var exits = new[] { runA, runB, runA, runB }
                .Select(args => (Exit: Runner.Run(out var text, "dotnet", args), Text: text))
                .ToList();
            var pagesAfterRerun = Pages(output);

            // Act: each source loses one entity, and both runs repeat
            WriteVhdlSource(sourceA, "alpha");
            WriteVhdlSource(sourceB, "gamma");
            exits.Add((Runner.Run(out var thirdA, "dotnet", runA), thirdA));
            exits.Add((Runner.Run(out var thirdB, "dotnet", runB), thirdB));

            // Assert: every run succeeds; the reruns kept every page of both runs
            Assert.All(exits, run => Assert.True(run.Exit == 0, run.Text));
            Assert.Equal(["alpha.md", "api.md", "beta.md", "delta.md", "gamma.md", "notes.md"], pagesAfterRerun);

            // Assert: each run's stale page is gone; the current pages, api.md and the user file stay
            Assert.Equal(["alpha.md", "api.md", "gamma.md", "notes.md"], Pages(output));
            Assert.Equal("# My notes\n", File.ReadAllText(userFile));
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
    ///     Test that a run whose output folder is, through a link (a junction on Windows, a symbolic link
    ///     elsewhere), the folder of a <c>--page-list-peer</c> fails with one error before it writes a page,
    ///     a page list, or its <c>--log</c> file inside that folder, in both directions, while a run whose
    ///     peer is another folder succeeds.
    /// </summary>
    [Fact]
    public void ApiMarkTool_PageListPeer_SameFolderThroughLink_FailsBeforeWriting()
    {
        // Arrange: a VHDL source, a real output folder, and a link to it
        using var scratch = ScratchDirectory.Create("integration_test_");
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        try
        {
            scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        var source = scratch.PathOf("a.vhd");
        WriteVhdlSource(source, "alpha");
        var real = scratch.CreateFolder("api");
        Assert.True(scratch.TryCreateLink(kind, "alias", "api", out var alias, out var reason), reason);
        string[] common = [_dllPath, "vhdl", "--source", source, "--manifest-key", "docs"];

        // Act: the real folder with the link as peer, the link with the real folder as peer, both with
        // their log inside the shared folder, then a run whose peer is another folder
        var log = Path.Join(real, "run.log");
        var throughReal = Runner.Run(out var realOutput, "dotnet", [.. common, "--output", real, "--page-list-peer", alias, "--log", log]);
        var throughLink = Runner.Run(out var linkOutput, "dotnet", [.. common, "--output", alias, "--page-list-peer", real, "--log", log]);
        var entriesAfterConflicts = Directory.GetFileSystemEntries(real);
        var unrelated = Runner.Run(out var unrelatedOutput, "dotnet", [.. common, "--output", real, "--page-list-peer", scratch.PathOf("public")]);

        // Assert: both conflicting runs fail with the error and write nothing, not even their log; the
        // third run writes its pages
        Assert.Equal(1, throughReal);
        Assert.Equal(1, throughLink);
        Assert.Contains("is also the folder", realOutput, StringComparison.Ordinal);
        Assert.Contains("is also the folder", linkOutput, StringComparison.Ordinal);
        Assert.Empty(entriesAfterConflicts);
        Assert.True(unrelated == 0, unrelatedOutput);
        Assert.True(File.Exists(Path.Join(real, "alpha.md")));
        Assert.True(File.Exists(Path.Join(real, ".apimark-manifest-docs")));
    }

    /// <summary>Writes a VHDL source file with one documented entity per name.</summary>
    /// <param name="path">Path of the source file.</param>
    /// <param name="entities">The entity names.</param>
    private static void WriteVhdlSource(string path, params string[] entities) =>
        File.WriteAllText(path, string.Concat(entities.Select(name =>
            $"-- The {name} entity.\nENTITY {name} IS\n    PORT ( {name}_in : IN BIT );\nEND ENTITY {name};\n\n")));

    /// <summary>
    ///     Test that a <c>--source</c> file named without wildcards that does not exist fails the run with an
    ///     error that names it, before any page is written or deleted.
    /// </summary>
    [Fact]
    public void ApiMarkTool_VhdlSource_MissingNamedFile_FailsWithoutChangingPages()
    {
        // Arrange: a first run documents a.vhd
        using var scratch = ScratchDirectory.Create("integration_test_");
        var source = scratch.PathOf("a.vhd");
        WriteVhdlSource(source, "alpha");
        var api = scratch.PathOf("api");
        var first = Runner.Run(out var firstOutput, "dotnet", _dllPath, "vhdl", "--source", source, "--output", api);
        Assert.True(first == 0, firstOutput);
        var pagesBefore = Pages(api);
        var indexBefore = File.ReadAllText(Path.Join(api, "api.md"));

        // Act: run again with a second source that does not exist
        var exitCode = Runner.Run(
            out var output,
            "dotnet",
            _dllPath,
            "vhdl",
            "--source",
            source,
            "--source",
            scratch.PathOf("typo.vhd"),
            "--output",
            api);

        // Assert: the run fails with the error naming the file, and the pages are unchanged
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: File not found", output, StringComparison.Ordinal);
        Assert.Contains("typo.vhd", output, StringComparison.Ordinal);
        Assert.Equal(pagesBefore, Pages(api));
        Assert.Equal(indexBefore, File.ReadAllText(Path.Join(api, "api.md")));
    }

    /// <summary>
    ///     Test that a <c>--source</c> pattern without wildcards that names a folder fails the run with an
    ///     error that names it and the pattern that selects its files, before any page is written or deleted.
    /// </summary>
    [Fact]
    public void ApiMarkTool_VhdlSource_NamedFolder_FailsWithoutChangingPages()
    {
        // Arrange: a first run documents a.vhd; the folder rtl holds b.vhd
        using var scratch = ScratchDirectory.Create("integration_test_");
        var source = scratch.PathOf("a.vhd");
        WriteVhdlSource(source, "alpha");
        scratch.CreateFolder("rtl");
        WriteVhdlSource(scratch.PathOf("rtl/b.vhd"), "beta");
        var rtl = scratch.PathOf("rtl");
        var api = scratch.PathOf("api");
        var first = Runner.Run(out var firstOutput, "dotnet", _dllPath, "vhdl", "--source", source, "--output", api);
        Assert.True(first == 0, firstOutput);
        var pagesBefore = Pages(api);
        var indexBefore = File.ReadAllText(Path.Join(api, "api.md"));

        // Act: run again with a second source that names the folder rather than its files
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "vhdl", "--source", source, "--source", rtl, "--output", api);

        // Assert: the run fails with the error naming the folder and the pattern for its files, and the pages are unchanged
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: File not found", output, StringComparison.Ordinal);
        Assert.Contains($"is a folder; use '{rtl}/**'", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Unexpected error", output, StringComparison.Ordinal);
        Assert.Equal(pagesBefore, Pages(api));
        Assert.Equal(indexBefore, File.ReadAllText(Path.Join(api, "api.md")));
    }

    /// <summary>
    ///     Test that a page whose path is a hard link to a file outside the output folder is replaced as a
    ///     name and never written through: the other name keeps its content. A hard link needs no
    ///     privilege on any operating system.
    /// </summary>
    [Fact]
    public void ApiMarkTool_Outputs_HardLinkAtPagePath_IsReplacedNotWrittenThrough()
    {
        // Arrange: a VHDL source, and a page path that is a hard link to an outside file
        using var scratch = ScratchDirectory.Create("integration_test_");
        try
        {
            scratch.RequireLink(LinkKind.HardLink);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        var source = scratch.PathOf("a.vhd");
        WriteVhdlSource(source, "alpha");
        var outsidePage = scratch.WriteText("outside-page.md", "outside page");
        Assert.True(scratch.TryCreateLink(LinkKind.HardLink, "api/api.md", "outside-page.md", out var page, out var reason), reason);

        // Act: run the tool
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "vhdl", "--source", source, "--output", scratch.PathOf("api"));

        // Assert: the page holds this run's output, and the outside file is untouched
        Assert.True(exitCode == 0, output);
        Assert.Contains("alpha", File.ReadAllText(page), StringComparison.Ordinal);
        Assert.Equal("outside page", File.ReadAllText(outsidePage));
    }

    /// <summary>
    ///     Test that a folder link inside the output folder (a junction on Windows, a symbolic link
    ///     elsewhere) on the way to a page fails the run with an error that names the page, and that
    ///     nothing is written into the folder the link leads to.
    /// </summary>
    [Fact]
    public void ApiMarkTool_Outputs_FolderLinkInsideOutputFolder_FailsWithoutWritingOutside()
    {
        // Arrange: the sample assembly, and the namespace folder of its pages linked to an outside folder
        using var scratch = ScratchDirectory.Create("integration_test_");
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        try
        {
            scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        var (assemblyPath, xmlDocPath) = Validation.WriteSampleAssembly(scratch.CreateFolder("sample"));
        var outside = scratch.CreateFolder("outside");
        Assert.True(scratch.TryCreateLink(kind, "api/ApiMarkSample", "outside", out _, out var reason), reason);

        // Act: run the tool
        var exitCode = Runner.Run(
            out var output,
            "dotnet",
            _dllPath,
            "dotnet",
            "--assembly",
            assemblyPath,
            "--xml-doc",
            xmlDocPath,
            "--output",
            scratch.PathOf("api"));

        // Assert: the run fails with the error, and the outside folder stays empty
        Assert.Equal(1, exitCode);
        Assert.Contains("symbolic link or junction inside the output folder", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    /// <summary>Lists the Markdown files in a folder.</summary>
    /// <param name="folder">The folder to list.</param>
    /// <returns>Their '/'-separated relative paths in ordinal order.</returns>
    private static string[] Pages(string folder) =>
    [
        .. Directory.GetFiles(folder, "*.md", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    ///     Test that an option of the tool given as the --log value is a missing-value error, not a file name.
    /// </summary>
    [Fact]
    public void ApiMarkTool_LogFlag_FollowedByOption_ReportsMissingValue()
    {
        // Arrange: an empty working folder, so a stray file named '--silent' would be visible
        var workDir = Path.Join(Path.GetTempPath(), $"integration_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        try
        {
            // Act: run the tool with another option where the log file name belongs
            var exitCode = Runner.RunInDirectory(
                out var output,
                workDir,
                "dotnet",
                _dllPath,
                "--log",
                "--silent");

            // Assert: exit code 1, the plain missing-value message, and no file created
            Assert.Equal(1, exitCode);
            Assert.Equal("Error: --log requires a filename argument but got another flag '--silent'", output.Trim());
            Assert.Empty(Directory.GetFileSystemEntries(workDir));
        }
        finally
        {
            Directory.Delete(workDir, true);
        }
    }
}
