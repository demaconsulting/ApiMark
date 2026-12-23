// cspell:ignore FEFF Überblick Grüße Namensraum
using System.Text.RegularExpressions;
using ApiMark.DotNet.Fixtures;
using ApiMark.Tool;
using ApiMark.Tool.Cli;
using Xunit;

namespace ApiMark.Tool.Tests;

/// <summary>Integration tests for <see cref="Program"/>.</summary>
[Collection("Console")]
public class ProgramTests
{
    /// <summary>
    ///     Validates that invoking the <c>dotnet</c> subcommand with a valid fixture
    ///     assembly and XML documentation file exits with code 0 and writes
    ///     <c>api.md</c> to the output directory.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetCommand_GeneratesExpectedOutput()
    {
        // Arrange: locate the fixture assembly and its XML doc using runtime type resolution
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
            ]);

            // Assert: tool exits successfully and produces the mandatory api.md entrypoint
            Assert.Equal(0, exitCode);
            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                "Expected api.md in output directory");
        }
        finally
        {
            // Clean up the temporary output directory
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Regression test proving that the <c>dotnet</c> subcommand now honors
    ///     <c>--library-description</c>: the supplied text (not the compiled
    ///     <c>AssemblyDescriptionAttribute</c> description) must appear in the generated
    ///     <c>api.md</c>. Previously the <c>dotnet</c> backend silently ignored this option.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetWithLibraryDescriptionFlag_UsesSuppliedDescriptionInOutput()
    {
        // Arrange: locate the fixture assembly and its XML doc using runtime type resolution
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        const string suppliedDescription = "A fast geometry library.";

        try
        {
            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--library-description", suppliedDescription,
            ]);

            // Assert: tool exits successfully and api.md contains the supplied description
            // rather than the compiled assembly's AssemblyDescriptionAttribute text
            Assert.Equal(0, exitCode);
            var apiMdPath = Path.Join(outputDir, "api.md");
            Assert.True(File.Exists(apiMdPath), "Expected api.md in output directory");
            var apiMdContent = File.ReadAllText(apiMdPath);
            Assert.Contains(suppliedDescription, apiMdContent, StringComparison.Ordinal);
            Assert.DoesNotContain("Test fixture assemblies", apiMdContent, StringComparison.Ordinal);
        }
        finally
        {
            // Clean up the temporary output directory
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }


    [Fact]
    public void Program_Main_DotNetWithExcludeFlag_ExcludesMatchingTypeFromOutput()
    {
        // Arrange: locate the fixture assembly and its XML doc using runtime type resolution
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--exclude", "ApiMark.DotNet.Fixtures.SampleClass",
            ]);

            // Assert: tool exits successfully, still produces the entrypoint, but omits
            // the page for the excluded type
            Assert.Equal(0, exitCode);
            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                "Expected api.md in output directory");
            Assert.False(
                File.Exists(Path.Join(outputDir, "ApiMark.DotNet.Fixtures", "SampleClass.md")),
                "Expected SampleClass.md to be omitted when excluded via --exclude");
        }
        finally
        {
            // Clean up the temporary output directory
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that invoking the <c>dotnet</c> subcommand with a repeatable
    ///     <c>--reference-paths</c> flag pointed at the external "base library" fixture assembly
    ///     resolves cross-assembly <c>&lt;inheritdoc /&gt;</c> content in the generated output.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetWithReferencePathsFlag_ResolvesExternalInheritdocInOutput()
    {
        // Arrange: locate the fixture assembly, its XML doc, and the external fixture assembly
        // copied alongside it in the same test output directory
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var externalAssemblyPath = Path.Join(
            Path.GetDirectoryName(assemblyPath),
            "ApiMark.DotNet.Fixtures.External.dll");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--reference-paths", externalAssemblyPath,
            ]);

            // Assert: tool exits successfully and the member page carries the
            // externally-inherited summary text
            Assert.Equal(0, exitCode);
            var memberPagePath = Path.Join(
                outputDir,
                "ApiMark.DotNet.Fixtures",
                "ExternalInheritDocClass",
                "ExternalInterfaceMethod.md");
            Assert.True(File.Exists(memberPagePath), "Expected ExternalInterfaceMethod.md member page");
            Assert.Contains(
                "Performs the external interface method's action.",
                File.ReadAllText(memberPagePath));
        }
        finally
        {
            // Clean up the temporary output directory
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that the dotnet subcommand defaults to <c>PublicAndProtected</c> visibility (a protected
    ///     member page is generated) and that an explicit <c>--visibility Public</c> suppresses it.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetVisibilityDefault_IsPublicAndProtectedUnlessOverridden()
    {
        // Arrange
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var defaultDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var publicDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        const string protectedPage = "ApiMark.DotNet.Fixtures/AbstractFixtureClass/ProtectedProperty.md";

        try
        {
            // Act
            var defaultExit = Program.Main(["dotnet", "--assembly", assemblyPath, "--xml-doc", xmlDocPath, "--output", defaultDir]);
            var publicExit = Program.Main(["dotnet", "--assembly", assemblyPath, "--xml-doc", xmlDocPath, "--output", publicDir, "--visibility", "Public"]);

            // Assert
            Assert.Equal(0, defaultExit);
            Assert.Equal(0, publicExit);
            Assert.True(File.Exists(Path.Join(defaultDir, protectedPage)), "Default visibility must document protected members.");
            Assert.False(File.Exists(Path.Join(publicDir, protectedPage)), "Explicit Public must hide protected members.");
        }
        finally
        {
            foreach (var dir in new[] { defaultDir, publicDir }.Where(Directory.Exists))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Runs the dotnet subcommand against the fixture assembly with the supplied
    ///     <c>--external-link</c> entries (plus the logging abstractions DLL as a reference path)
    ///     and returns the exit code and the text of the <c>TypeLinkFixture/Log.md</c> page.
    /// </summary>
    /// <param name="externalLinks">The raw <c>--external-link</c> values to pass.</param>
    /// <returns>The exit code and the page text (empty when the page was not generated).</returns>
    private static (int ExitCode, string PageText) RunWithExternalLinks(params string[] externalLinks)
    {
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var loggingDll = Path.Join(
            Path.GetDirectoryName(assemblyPath),
            "Microsoft.Extensions.Logging.Abstractions.dll");
        Assert.True(File.Exists(loggingDll), "Test setup: logging abstractions DLL must be next to the fixtures");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());

        var args = new List<string>
        {
            "dotnet",
            "--assembly", assemblyPath,
            "--xml-doc", xmlDocPath,
            "--output", outputDir,
            "--reference-paths", loggingDll,
        };
        foreach (var link in externalLinks)
        {
            args.Add("--external-link");
            args.Add(link);
        }

        try
        {
            var exitCode = Program.Main([.. args]);
            var page = Path.Join(outputDir, "ApiMark.DotNet.Fixtures", "TypeLinkFixture", "Log.md");
            return (exitCode, File.Exists(page) ? File.ReadAllText(page) : string.Empty);
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that a valid <c>--external-link</c> mapping turns the external type into a link
    ///     into the mapped documentation root.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetWithExternalLink_LinksExternalType()
    {
        // Act
        var (exitCode, page) = RunWithExternalLinks("Microsoft.Extensions.Logging.Abstractions=../OtherLib/api");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("OtherLib/api/Microsoft.Extensions.Logging/ILogger{1}.md", page, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the assembly name in an <c>--external-link</c> entry matches
    ///     case-insensitively.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetWithExternalLink_AssemblyNameIsCaseInsensitive()
    {
        // Act
        var (exitCode, page) = RunWithExternalLinks("MICROSOFT.EXTENSIONS.LOGGING.ABSTRACTIONS=../OtherLib/api");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("OtherLib/api/Microsoft.Extensions.Logging/ILogger{1}.md", page, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that when the same assembly is mapped twice (including with different
    ///     casing) the last mapping wins.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetWithDuplicateExternalLink_LastEntryWins()
    {
        // Act
        var (exitCode, page) = RunWithExternalLinks(
            "Microsoft.Extensions.Logging.Abstractions=../OldLib/api",
            "microsoft.extensions.logging.abstractions=../NewLib/api");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("NewLib/api/", page, StringComparison.Ordinal);
        Assert.DoesNotContain("OldLib/api/", page, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that blank <c>--external-link</c> values are skipped, leaving the type
    ///     unlinked (External Types table fallback) without failing the run.
    /// </summary>
    [Fact]
    public void Program_Main_DotNetWithBlankExternalLink_IsSkipped()
    {
        // Act
        var (exitCode, page) = RunWithExternalLinks(string.Empty);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.NotEmpty(page);
        Assert.Contains("ILogger", page, StringComparison.Ordinal);
        Assert.DoesNotContain("OtherLib", page, StringComparison.Ordinal);
        Assert.DoesNotContain("ILogger{1}.md", page, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that malformed or missing <c>--external-link</c> values exit non-zero with a
    ///     diagnostic naming the option.
    /// </summary>
    /// <param name="value">The malformed value; <see langword="null"/> omits the value token.</param>
    [Theory]
    [InlineData("NoSeparator")]
    [InlineData("=../path")]
    [InlineData("Assembly=")]
    [InlineData(null)]
    public void Program_Main_DotNetWithMalformedExternalLink_ReturnsNonZeroExitCode(string? value)
    {
        // Arrange
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        var args = new List<string> { "dotnet", "--assembly", assemblyPath, "--xml-doc", xmlDocPath, "--output", outputDir, "--external-link" };
        if (value is not null)
        {
            args.Add(value);
        }

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([.. args]);

            // Assert
            Assert.NotEqual(0, exitCode);
            Assert.Contains("--external-link", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that, without <c>--visibility</c>, <c>CreateGenerator</c> resolves the
    ///     per-language default: <c>Public</c> for cpp (no clang is invoked; only construction).
    /// </summary>
    [Fact]
    public void Program_CreateGenerator_CppWithoutVisibility_DefaultsToPublic()
    {
        // Arrange
        using var context = Context.Create(["cpp", "--includes", "include", "--output", "out"]);

        // Act
        var generator = CreateGeneratorViaReflection(context);

        // Assert: the cpp options carry the Public ordinal
        var options = generator.GetType()
            .GetField("_options", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(generator)!;
        var visibility = options.GetType().GetProperty("Visibility")!.GetValue(options)!;
        Assert.Equal("Public", visibility.ToString());
    }

    /// <summary>
    ///     Validates that, without <c>--visibility</c>, <c>CreateGenerator</c> resolves the
    ///     <c>PublicAndProtected</c> default for dotnet.
    /// </summary>
    [Fact]
    public void Program_CreateGenerator_DotNetWithoutVisibility_DefaultsToPublicAndProtected()
    {
        // Arrange
        using var context = Context.Create(["dotnet", "--assembly", "a.dll", "--xml-doc", "a.xml", "--output", "out"]);

        // Act
        var generator = CreateGeneratorViaReflection(context);

        // Assert
        var options = generator.GetType()
            .GetField("_options", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(generator)!;
        var visibility = options.GetType().GetProperty("Visibility")!.GetValue(options)!;
        Assert.Equal("PublicAndProtected", visibility.ToString());
    }

    /// <summary>
    ///     Validates that vhdl (which has no visibility concept) is created successfully without
    ///     <c>--visibility</c>, i.e. the fallback <c>Public</c> default parses cleanly.
    /// </summary>
    [Fact]
    public void Program_CreateGenerator_VhdlWithoutVisibility_CreatesGenerator()
    {
        // Arrange
        using var context = Context.Create(["vhdl", "--source", "*.vhd", "--output", "out"]);

        // Act
        var generator = CreateGeneratorViaReflection(context);

        // Assert
        Assert.NotNull(generator);
        Assert.Equal("VhdlGenerator", generator.GetType().Name);
    }

    /// <summary>Invokes the private <c>Program.CreateGenerator</c> method for a parsed context.</summary>
    /// <param name="context">The parsed context; its inline library description is passed as the landing text, with no namespace texts.</param>
    /// <returns>The constructed generator.</returns>
    private static object CreateGeneratorViaReflection(Context context)
    {
        var method = typeof(Program).GetMethod(
            "CreateGenerator",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        return method.Invoke(null, [context, context.LibraryDescription, new Dictionary<string, string>()])!;
    }

    /// <summary>
    ///     Validates that supplying an unrecognized <c>--visibility</c> value exits
    ///     with a non-zero code and writes an error message containing the invalid value.
    /// </summary>
    [Fact]
    public void Program_Main_WithInvalidVisibility_ReturnsNonZeroExitCode()
    {
        // Arrange: supply a visibility value that does not map to any ApiVisibility member;
        // --xml-doc must also be present so the tool reaches the visibility validation step
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--visibility", "InvalidValue",
            ]);

            // Assert: invalid visibility must produce a non-zero exit code and a diagnostic
            // that names the offending value so the user can identify and correct the error
            Assert.NotEqual(0, exitCode);
            Assert.Contains("InvalidValue", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            // Restore the original error stream regardless of outcome
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that supplying a path to a non-existent assembly exits with
    ///     a non-zero code and writes a descriptive error message containing the path.
    /// </summary>
    [Fact]
    public void Program_Main_WithMissingAssembly_PrintsErrorAndFails()
    {
        // Arrange: use paths that are guaranteed not to exist; --xml-doc must also be present
        // so that validation reaches the generator stage where the missing assembly is detected
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", "path/does/not/exist.dll",
                "--xml-doc", "path/does/not/exist.xml",
                "--output", outputDir,
            ]);

            // Assert: missing assembly must produce a non-zero exit code and a descriptive error message
            // that identifies the assembly-not-found condition so the user can diagnose the problem
            Assert.NotEqual(0, exitCode);
            Assert.False(string.IsNullOrWhiteSpace(errorWriter.ToString()), "Expected error message on stderr");
            Assert.Contains("Assembly file not found", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            // Restore the original error stream regardless of outcome
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that invoking the tool with no arguments exits with a non-zero
    ///     code because no language subcommand was specified.
    /// </summary>
    [Fact]
    public void Program_Main_WithNoArguments_ReturnsNonZeroExitCode()
    {
        // Act: pass an empty argument array
        var exitCode = Program.Main([]);

        // Assert: missing subcommand must produce a non-zero exit code
        Assert.NotEqual(0, exitCode);
    }

    /// <summary>
    ///     Validates that the <c>--version</c> flag prints version information and
    ///     exits with code 0.
    /// </summary>
    [Fact]
    public void Program_Main_WithVersionFlag_PrintsVersionAndExitsZero()
    {
        // Arrange: capture stdout so the test does not pollute the test runner output
        var originalOut = Console.Out;
        using var outputWriter = new StringWriter();

        try
        {
            Console.SetOut(outputWriter);

            // Act
            var exitCode = Program.Main(["--version"]);

            // Assert: --version must exit 0 and print something to stdout
            Assert.Equal(0, exitCode);
            Assert.False(string.IsNullOrWhiteSpace(outputWriter.ToString()), "Expected version text on stdout");
        }
        finally
        {
            // Restore the original output stream regardless of outcome
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that invoking the <c>dotnet</c> subcommand without the required
    ///     <c>--xml-doc</c> option exits with a non-zero code and a clear diagnostic
    ///     that names the missing option.
    /// </summary>
    [Fact]
    public void Program_Main_WithDotNetSubcommand_MissingXmlDoc_ReturnsNonZeroExitCode()
    {
        // Arrange: provide --assembly and --output but omit --xml-doc
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--output", outputDir,
            ]);

            // Assert: --xml-doc is required for dotnet, so the exit code must be non-zero
            // and the diagnostic message must name the missing option
            Assert.NotEqual(0, exitCode);
            Assert.Contains("--xml-doc", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            // Restore the original error stream regardless of outcome
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that invoking the <c>cpp</c> subcommand without the required
    ///     <c>--includes</c> option exits with a non-zero code and a clear diagnostic
    ///     that names the missing option.
    /// </summary>
    [Fact]
    public void Program_Main_WithCppSubcommand_MissingIncludes_ReturnsNonZeroExitCode()
    {
        // Arrange: provide --output to pass the output validation, but omit --includes
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main(["cpp", "--output", outputDir]);

            // Assert: --includes is required for cpp, so the exit code must be non-zero
            // and the diagnostic message must name the missing option
            Assert.NotEqual(0, exitCode);
            Assert.Contains("--includes", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            // Restore the original error stream regardless of outcome
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that <c>--silent</c> and <c>--log</c> are accepted alongside the
    ///     <c>dotnet</c> subcommand, that the tool exits with code 0, that the log
    ///     file is created and non-empty, and that no output is written to stdout or
    ///     stderr when <c>--silent</c> is active.
    /// </summary>
    [Fact]
    public void Program_Main_WithSilentAndLog_DotNetCommand_ExitsZero()
    {
        // Arrange
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var logFile = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".log");
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);
            Console.SetError(errWriter);

            // Act
            var exitCode = Program.Main([
                "--silent",
                "--log", logFile,
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
            ]);

            // Assert: exits zero; console is fully silent; log file exists and is non-empty
            Assert.Equal(0, exitCode);
            Assert.Equal(string.Empty, outWriter.ToString());
            Assert.Equal(string.Empty, errWriter.ToString());
            Assert.True(File.Exists(logFile), "Expected log file to be created");
            Assert.True(new FileInfo(logFile).Length > 0, "Expected log file to be non-empty");
        }
        finally
        {
            // Restore console streams and clean up temporary paths regardless of outcome
            Console.SetOut(originalOut);
            Console.SetError(originalError);

            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }

            if (File.Exists(logFile))
            {
                File.Delete(logFile);
            }
        }
    }

    /// <summary>
    ///     Validates that the <c>--help</c> flag prints usage information and exits with code 0.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_PrintsHelpAndExitsZero()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: --help must exit 0 and print usage and options sections
            Assert.Equal(0, exitCode);
            var output = writer.ToString();
            Assert.Contains("Usage:", output);
            Assert.Contains("Options:", output);
            Assert.Contains("Languages:", output);
            Assert.Contains("--enforce-docs TIER", output);
            Assert.Contains($"({HelpCommand.ToolName} help dotnet)", output);
            Assert.Contains($"({HelpCommand.ToolName} help cpp)", output);
            Assert.Contains($"({HelpCommand.ToolName} help vhdl)", output);
            Assert.Contains($"{HelpCommand.ToolName} help response-files", output);
            Assert.Contains($"{HelpCommand.ToolName} help [topic]", output);
            Assert.EndsWith(HelpCommand.Default.Footer, output.TrimEnd());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that every line of the <c>--help</c> output fits an 80-column terminal.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_KeepsEveryLineWithin80Columns()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: no line, including the banner, is wider than 80 columns
            Assert.Equal(0, exitCode);
            var lines = writer.ToString().ReplaceLineEndings("\n").Split('\n');
            Assert.All(lines, line => Assert.True(line.Length <= 80, $"Line is {line.Length} columns: '{line}'"));
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that the <c>--help</c> usage text describes <c>--depth</c> as the level of the
    ///     first heading that the other headings move with, not as a limit on the output depth.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_DescribesDepthAsFirstHeadingLevel()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: the --depth entry names the first heading, says the other headings move with it,
            // and says it is not a limit (the description wraps, so whitespace is normalized first)
            Assert.Equal(0, exitCode);
            var output = Regex.Replace(writer.ToString(), @"\s+", " ");
            Assert.Contains("--depth N Level of the first heading", output, StringComparison.Ordinal);
            Assert.Contains("all other headings move with it", output, StringComparison.Ordinal);
            Assert.Contains("not a limit on how deep the output goes", output, StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that <c>Main</c> answers the help verb from the help cards before the options are parsed.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpVerb_PrintsHelpIndex()
    {
        // Arrange: capture console output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act: invoke Main with the help verb, which is not an option or a language
            var exitCode = Program.Main(["help"]);

            // Assert: the topic heading and a row for every root topic are printed without the banner, and the exit code is success
            var output = writer.ToString();
            Assert.Equal(0, exitCode);
            Assert.Matches($@"(?m)^Help topics \({Regex.Escape(HelpCommand.ToolName)} help <topic>\):", output);
            foreach (var topic in HelpCommand.RootCardIds)
            {
                Assert.Matches($@"(?m)^[ \t]*{Regex.Escape(topic)}[ \t]{{2,}}\S", output);
            }
            Assert.DoesNotContain("Copyright", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that <c>--validate</c> runs self-validation tests and exits with code 0
    ///     when all internal tests pass.
    /// </summary>
    [Fact]
    public void Program_Main_WithValidateFlag_ExitsZero()
    {
        // Arrange: capture stdout to suppress validation output from the test runner
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--validate"]);

            // Assert: self-validation must complete without errors
            Assert.Equal(0, exitCode);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that standard flags such as <c>--help</c> are accepted after the language
    ///     subcommand token (single-pass parser requirement).
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpAfterSubcommand_PrintsHelpAndExitsZero()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act: --help appears after the language token to exercise the single-pass parser
            var exitCode = Program.Main(["dotnet", "--help"]);

            // Assert: --help must still short-circuit to help display regardless of position
            Assert.Equal(0, exitCode);
            Assert.Contains("Usage:", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that the <c>--api-headers</c> flag is recognized by the parser and
    ///     does not cause an argument exception; when <c>--includes</c> is absent the tool
    ///     still fails with the expected includes-required diagnostic.
    /// </summary>
    [Fact]
    public void Program_Main_CppWithApiHeadersFlag_FlagIsAccepted()
    {
        // Arrange: provide --api-headers but omit --includes so parsing completes but validation fails
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main(["cpp", "--api-headers", "**/*.h", "--output", outputDir]);

            // Assert: fails due to missing --includes (not due to unknown flag),
            // confirming --api-headers was accepted by the parser
            Assert.NotEqual(0, exitCode);
            Assert.Contains("--includes", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that the vhdl subcommand returns a non-zero exit code when no
    ///     --source pattern is provided.
    /// </summary>
    [Fact]
    public void Program_Main_WithVhdlSubcommand_MissingSourceFiles_ReturnsNonZeroExitCode()
    {
        // Arrange: provide --output but omit --source
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main(["vhdl", "--output", outputDir]);

            // Assert: at least one non-exclusion source pattern is required
            Assert.NotEqual(0, exitCode);
            Assert.Contains("--source", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that <c>--format single-file --depth 4</c> exits with a non-zero code
    ///     and writes a diagnostic naming both flags, because member headings in single-file
    ///     output are at <c>depth+3</c> and a depth of 4 would produce H7, which exceeds H6.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileFormatAndDepth4_ReturnsNonZeroExitCode()
    {
        // Arrange: use the fixture assembly so the tool reaches the cross-argument validation
        // step; the error must be caught before the generator is constructed
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--format", "single-file",
                "--depth", "4",
            ]);

            // Assert: the cross-argument constraint must produce a non-zero exit and a
            // diagnostic that names --depth so the user can identify and correct the error
            Assert.NotEqual(0, exitCode);
            Assert.Contains("--depth", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            // Restore the original error stream regardless of outcome
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that <c>--format gradual --depth 4</c> exits with code 0 because the
    ///     single-file depth constraint does not apply to the gradual-disclosure format.
    /// </summary>
    [Fact]
    public void Program_Main_WithGradualFormatAndDepth4_ExitsZero()
    {
        // Arrange: use the fixture assembly with gradual format and depth 4 — this combination
        // is valid because gradual-disclosure emitters do not nest headings beyond depth+1
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--format", "gradual",
                "--depth", "4",
            ]);

            // Assert: gradual format with depth 4 is valid and must exit zero
            Assert.Equal(0, exitCode);
        }
        finally
        {
            // Clean up the temporary output directory regardless of outcome
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Runs <c>Program.Main</c> for the fixture assembly with the supplied extra arguments,
    ///     capturing the error output and the generated <c>api.md</c>.
    /// </summary>
    /// <param name="extraArgs">Arguments appended after the dotnet subcommand options.</param>
    /// <returns>The exit code, the error output, and the api.md text (empty when it was not written).</returns>
    private static (int ExitCode, string Error, string ApiMarkdown) RunDotNetFixture(params string[] extraArgs)
    {
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                .. extraArgs,
            ]);
            var apiPath = Path.Join(outputDir, "api.md");
            var apiMarkdown = File.Exists(apiPath) ? File.ReadAllText(apiPath) : string.Empty;
            return (exitCode, errorWriter.ToString(), apiMarkdown);
        }
        finally
        {
            // Restore the error stream and remove the output regardless of outcome
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--title</c> together with <c>--no-title</c> is rejected with exit code 1
    ///     and a message naming both options, in both output formats.
    /// </summary>
    /// <param name="format">The output format.</param>
    [Theory]
    [InlineData("single-file")]
    [InlineData("gradual")]
    public void Program_Main_WithTitleAndNoTitle_ReturnsNonZeroExitCode(string format)
    {
        // Act: ask for a replacement title and no title at the same time
        var (exitCode, error, apiMarkdown) = RunDotNetFixture("--format", format, "--title", "Reference", "--no-title");

        // Assert: the contradiction is an error and nothing is generated
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: --title and --no-title cannot be used together.", error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, apiMarkdown);
    }

    /// <summary>
    ///     Validates that <c>--title</c> replaces the top heading of single-file output end to end.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileAndTitle_WritesTitleHeading()
    {
        // Act
        var (exitCode, _, apiMarkdown) = RunDotNetFixture("--format", "single-file", "--title", "Fixture Reference");

        // Assert: the file starts with the duplicate-heading directive, then the custom title heading
        Assert.Equal(0, exitCode);
        Assert.StartsWith("<!-- markdownlint-disable MD024 -->\n\n# Fixture Reference\n", apiMarkdown, StringComparison.Ordinal);
        Assert.DoesNotContain("API Reference", apiMarkdown, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <c>--no-title</c> allows <c>--format single-file --depth 4</c>, because the
    ///     top heading level is removed, and that the first heading is then at level 4.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileNoTitleAndDepth4_ExitsZero()
    {
        // Act
        var (exitCode, error, apiMarkdown) = RunDotNetFixture("--format", "single-file", "--no-title", "--depth", "4");

        // Assert: accepted, no title, and the first heading (a namespace) is H4
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.DoesNotContain("API Reference", apiMarkdown, StringComparison.Ordinal);
        var firstHeading = apiMarkdown.ReplaceLineEndings("\n").Split('\n').First(line => line.StartsWith('#'));
        Assert.StartsWith("#### ", firstHeading, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <c>--no-title</c> raises the single-file depth limit by one only, so
    ///     <c>--depth 5</c> is still rejected with the computed range.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileNoTitleAndDepth5_ReturnsNonZeroExitCode()
    {
        // Act
        var (exitCode, error, _) = RunDotNetFixture("--format", "single-file", "--no-title", "--depth", "5");

        // Assert: the computed limit is reported
        Assert.Equal(1, exitCode);
        Assert.Contains("--depth must be 1-4 for single-file output", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <c>--no-title</c> does not change gradual-disclosure output: the index page
    ///     keeps its heading.
    /// </summary>
    [Fact]
    public void Program_Main_WithGradualAndNoTitle_KeepsIndexHeading()
    {
        // Act
        var (exitCode, _, apiMarkdown) = RunDotNetFixture("--format", "gradual", "--no-title");

        // Assert: the index page still starts with its default heading
        Assert.Equal(0, exitCode);
        Assert.StartsWith("# ApiMark.DotNet.Fixtures API Reference", apiMarkdown, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <c>--compact-members</c> writes the members of single-file output as anchored
    ///     bold entries end to end, so no heading is deeper than the type level.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileCompactMembers_WritesMembersAsAnchoredEntries()
    {
        // Act
        var (exitCode, _, apiMarkdown) = RunDotNetFixture("--format", "single-file", "--compact-members");

        // Assert: anchored entries are present and no member-level (####) heading is written
        Assert.Equal(0, exitCode);
        var lines = apiMarkdown.ReplaceLineEndings("\n").Split('\n');
        Assert.Contains(lines, line => line.StartsWith("<a id=\"", StringComparison.Ordinal) && line.Contains("</a>**", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.StartsWith("#### ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that <c>--compact-members</c> and <c>--no-title</c> each raise the single-file
    ///     depth limit by one: with both, <c>--depth 5</c> is accepted.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileNoTitleCompactMembersAndDepth5_ExitsZero()
    {
        // Act
        var (exitCode, error, apiMarkdown) = RunDotNetFixture(
            "--format", "single-file", "--no-title", "--compact-members", "--depth", "5");

        // Assert: accepted, the first heading (a namespace) is H5 and types are H6
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        var firstHeading = apiMarkdown.ReplaceLineEndings("\n").Split('\n').First(line => line.StartsWith('#'));
        Assert.StartsWith("##### ", firstHeading, StringComparison.Ordinal);
        Assert.Contains("\n###### SampleClass", apiMarkdown.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <c>--compact-members</c> alone allows a depth of 1 to 4, so <c>--depth 5</c>
    ///     is rejected with the computed range.
    /// </summary>
    [Fact]
    public void Program_Main_WithSingleFileCompactMembersAndDepth5_ReturnsNonZeroExitCode()
    {
        // Act
        var (exitCode, error, _) = RunDotNetFixture("--format", "single-file", "--compact-members", "--depth", "5");

        // Assert: the computed limit is reported
        Assert.Equal(1, exitCode);
        Assert.Contains("--depth must be 1-4 for single-file output", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the <c>--help</c> usage text lists the heading options.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_ListsHeadingOptions()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: the title and member-layout options are listed
            Assert.Equal(0, exitCode);
            var output = writer.ToString();
            Assert.Contains("--title TEXT", output, StringComparison.Ordinal);
            Assert.Contains("--no-title", output, StringComparison.Ordinal);
            Assert.Contains("--compact-members", output, StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Builds <c>--exclude</c> arguments that remove every top-level fixture type except
    ///     <paramref name="keepFullName"/>, scoping a documentation-coverage scan down to a
    ///     single, deterministic type without modifying the shared fixtures project.
    /// </summary>
    /// <param name="keepFullName">The fully-qualified fixture type name to keep visible.</param>
    /// <returns>A flat list of alternating <c>--exclude</c>/pattern argument pairs.</returns>
    private static string[] ExcludeAllFixtureTypesExcept(string keepFullName) =>
        typeof(SampleClass).Assembly.GetTypes()
            .Where(t => !t.IsNested)
            .Select(t => t.FullName!.Replace('+', '.'))
            .Where(fullName => fullName != keepFullName)
            .SelectMany(fullName => new[] { "--exclude", fullName })
            .ToArray();

    /// <summary>
    ///     Validates that <c>--enforce-docs</c> with the default <c>Warning</c> severity reports
    ///     undocumented items to standard output but still exits with code 0.
    /// </summary>
    [Fact]
    public void Program_Main_EnforceDocsWarningSeverity_ReportsViolationsButExitsZero()
    {
        // Arrange: scope the scan to SampleClass only, whose Refresh method and implicit
        // constructor are intentionally undocumented in the real fixture XML doc
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        using var outWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--enforce-docs", "Public",
                .. ExcludeAllFixtureTypesExcept("ApiMark.DotNet.Fixtures.SampleClass"),
            ]);

            // Assert: default severity (Warning) reports but does not fail the build
            Assert.Equal(0, exitCode);
            Assert.Contains("[Undocumented]", outWriter.ToString(), StringComparison.Ordinal);
            Assert.Contains("Refresh", outWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs-severity Error</c> causes a non-zero exit code and an
    ///     error message when undocumented items are found.
    /// </summary>
    [Fact]
    public void Program_Main_EnforceDocsErrorSeverity_ReturnsNonZeroExitCode()
    {
        // Arrange: same scope as the warning-severity test, but with Error severity
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var outWriter = new StringWriter();
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--enforce-docs", "Public",
                "--enforce-docs-severity", "Error",
                .. ExcludeAllFixtureTypesExcept("ApiMark.DotNet.Fixtures.SampleClass"),
            ]);

            // Assert: Error severity must fail the build when violations are found
            Assert.NotEqual(0, exitCode);
            Assert.Contains("undocumented", errorWriter.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs</c> exits with code 0 and reports zero undocumented
    ///     items when the scoped type is fully documented.
    /// </summary>
    [Fact]
    public void Program_Main_EnforceDocsNoViolations_ExitsZeroAndReportsZeroUndocumented()
    {
        // Arrange: scope the scan to OuterClass (and its nested Inner type), both of which
        // declare fully documented, explicit constructors
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        using var outWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--enforce-docs", "Public",
                "--enforce-docs-severity", "Error",
                .. ExcludeAllFixtureTypesExcept("ApiMark.DotNet.Fixtures.OuterClass"),
            ]);

            // Assert: fully-documented scope must exit zero even with Error severity configured
            Assert.Equal(0, exitCode);
            Assert.Contains("Documentation coverage: 0 undocumented", outWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that supplying an unrecognized <c>--enforce-docs</c> value exits with a
    ///     non-zero code and writes an error message containing the invalid value.
    /// </summary>
    [Fact]
    public void Program_Main_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode()
    {
        // Arrange
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--enforce-docs", "InvalidTier",
            ]);

            // Assert
            Assert.NotEqual(0, exitCode);
            Assert.Contains("InvalidTier", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that supplying an unrecognized <c>--enforce-docs-severity</c> value exits
    ///     with a non-zero code and writes an error message containing the invalid value.
    /// </summary>
    [Fact]
    public void Program_Main_WithInvalidEnforceDocsSeverityValue_ReturnsNonZeroExitCode()
    {
        // Arrange
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                "--enforce-docs", "Public",
                "--enforce-docs-severity", "InvalidSeverity",
            ]);

            // Assert
            Assert.NotEqual(0, exitCode);
            Assert.Contains("InvalidSeverity", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that an unrecognized <c>--enforce-docs</c> value is validated for the
    ///     <c>cpp</c> subcommand (no longer a no-op — see the removed
    ///     <c>Program_Main_EnforceDocsWithCppSubcommand_PrintsInformationalNote</c> and
    ///     <c>Program_Main_InvalidEnforceDocsValueWithCppSubcommand_DoesNotThrowForEnforceDocs</c>
    ///     tests) and exits with a non-zero code before clang is ever invoked, since validation
    ///     happens in <c>CreateGenerator</c> before <c>Parse</c> runs.
    /// </summary>
    [Fact]
    public void Program_Main_Cpp_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode()
    {
        // Arrange
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "cpp",
                "--includes", ".",
                "--output", outputDir,
                "--enforce-docs", "NotARealVisibilityTier",
            ]);

            // Assert: the invalid value is now validated (and rejected) for cpp too
            Assert.NotEqual(0, exitCode);
            Assert.Contains("NotARealVisibilityTier", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>A header that compiles only for an ARM target, because it calls an ARM builtin.</summary>
    private const string ArmBarrierHeader = """
        #pragma once

        namespace fixtures {

        /// @brief Issues a full-system data synchronization barrier.
        inline void barrier()
        {
            __builtin_arm_dsb(15);
        }

        } // namespace fixtures
        """;

    /// <summary>
    ///     Checks whether the clang the tool would run is available and can target the given
    ///     architecture, by running <c>clang --print-targets</c> (clang from <c>APIMARK_CLANG_PATH</c>,
    ///     else from the PATH).
    /// </summary>
    /// <param name="target">The target name as listed by <c>clang --print-targets</c>, such as <c>arm</c>.</param>
    /// <returns><see langword="true"/> when clang runs and lists <paramref name="target"/>.</returns>
    private static bool IsClangTargetAvailable(string target)
    {
        try
        {
            var envPath = Environment.GetEnvironmentVariable("APIMARK_CLANG_PATH");
            var clang = !string.IsNullOrEmpty(envPath) ? envPath : "clang";
            var psi = new System.Diagnostics.ProcessStartInfo(clang, "--print-targets")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = System.Diagnostics.Process.Start(psi);
            if (process == null)
            {
                return false;
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10000))
            {
                // Timeout — kill the process tree and treat clang as unavailable
                process.Kill(entireProcessTree: true);
                return false;
            }

            return process.ExitCode == 0 &&
                   Regex.IsMatch(stdoutTask.Result, $@"^\s*{Regex.Escape(target)}\s+-", RegexOptions.Multiline);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Writes <see cref="ArmBarrierHeader"/> to <c>include/fixtures/Barrier.h</c> under a new
    ///     temporary folder.
    /// </summary>
    /// <returns>The temporary folder and its include folder.</returns>
    private static (string Root, string IncludeDir) WriteArmBarrierHeader()
    {
        var root = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var includeDir = Path.Join(root, "include");
        Directory.CreateDirectory(Path.Join(includeDir, "fixtures"));
        File.WriteAllText(Path.Join(includeDir, "fixtures", "Barrier.h"), ArmBarrierHeader);
        return (root, includeDir);
    }

    /// <summary>
    ///     Validates that <c>--clang-arg --target=arm-none-eabi</c> reaches clang, so a header that
    ///     uses an ARM builtin is documented.
    /// </summary>
    [Fact]
    public void Program_Main_CppWithClangArgTarget_DocumentsTargetSpecificHeader()
    {
        // Skip when clang, or its ARM target, is not available
        if (!IsClangTargetAvailable("arm"))
        {
            Assert.Skip("clang with an ARM target is not available on this system.");
        }

        // Arrange
        var (root, includeDir) = WriteArmBarrierHeader();
        var outputDir = Path.Join(root, "api");

        try
        {
            // Act
            var exitCode = Program.Main([
                "cpp",
                "--includes", includeDir,
                "--output", outputDir,
                "--clang-arg", "--target=arm-none-eabi",
                "--silent",
            ]);

            // Assert: the run succeeds and the free function is documented
            Assert.Equal(0, exitCode);
            Assert.True(
                File.Exists(Path.Join(outputDir, "fixtures", "barrier.md")),
                "Expected a page for fixtures::barrier");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <c>--clang-arg --target=x86_64-unknown-linux-gnu</c> reaches clang, so the same
    ///     header fails with clang's error about the ARM builtin. The x86-64 target is passed
    ///     explicitly so the result does not depend on clang's default target (ARM on some hosts).
    /// </summary>
    [Fact]
    public void Program_Main_CppWithClangArgX86Target_ReportsClangError()
    {
        // Skip when clang, or its x86-64 target, is not available
        if (!IsClangTargetAvailable("x86-64"))
        {
            Assert.Skip("clang with an x86-64 target is not available on this system.");
        }

        // Arrange
        var (root, includeDir) = WriteArmBarrierHeader();
        var outputDir = Path.Join(root, "api");
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "cpp",
                "--includes", includeDir,
                "--output", outputDir,
                "--clang-arg", "--target=x86_64-unknown-linux-gnu",
            ]);

            // Assert: the run fails and reports the clang error for the ARM builtin
            Assert.Equal(1, exitCode);
            Assert.Contains("__builtin_arm_dsb", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs</c> with the default <c>Warning</c> severity reports
    ///     undocumented VHDL items to standard output but still exits with code 0.
    /// </summary>
    [Fact]
    public void Program_Main_Vhdl_EnforceDocsWarningSeverity_ReportsViolationsButExitsZero()
    {
        // Arrange: an entity with no doc comment, scoped to a single temp source file
        var sourceDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDir);
        var sourceFile = Path.Join(sourceDir, "undocumented.vhd");
        File.WriteAllText(sourceFile, """
            LIBRARY ieee;
            USE ieee.std_logic_1164.ALL;

            ENTITY undocumented_entity IS
                PORT (
                    y : OUT STD_LOGIC
                );
            END ENTITY undocumented_entity;
            """);
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        using var outWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);

            // Act
            var exitCode = Program.Main([
                "vhdl",
                "--source", Path.Join(sourceDir, "*.vhd"),
                "--output", outputDir,
                "--enforce-docs", "Public",
            ]);

            // Assert: default severity (Warning) reports but does not fail the build
            Assert.Equal(0, exitCode);
            Assert.Contains("[Undocumented]", outWriter.ToString(), StringComparison.Ordinal);
            Assert.Contains("undocumented_entity", outWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
            Directory.Delete(sourceDir, recursive: true);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs-severity Error</c> causes a non-zero exit code and an
    ///     error message when undocumented VHDL items are found.
    /// </summary>
    [Fact]
    public void Program_Main_Vhdl_EnforceDocsErrorSeverity_ReturnsNonZeroExitCode()
    {
        // Arrange: same undocumented entity as the warning-severity test, but with Error severity
        var sourceDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDir);
        var sourceFile = Path.Join(sourceDir, "undocumented.vhd");
        File.WriteAllText(sourceFile, """
            LIBRARY ieee;
            USE ieee.std_logic_1164.ALL;

            ENTITY undocumented_entity IS
                PORT (
                    y : OUT STD_LOGIC
                );
            END ENTITY undocumented_entity;
            """);
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var outWriter = new StringWriter();
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "vhdl",
                "--source", Path.Join(sourceDir, "*.vhd"),
                "--output", outputDir,
                "--enforce-docs", "Public",
                "--enforce-docs-severity", "Error",
            ]);

            // Assert: Error severity must fail the build when violations are found
            Assert.NotEqual(0, exitCode);
            Assert.Contains("undocumented", errorWriter.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            Directory.Delete(sourceDir, recursive: true);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs</c> exits with code 0 and reports zero undocumented
    ///     items when the VHDL source is fully documented.
    /// </summary>
    [Fact]
    public void Program_Main_Vhdl_EnforceDocsNoViolations_ExitsZeroAndReportsZeroUndocumented()
    {
        // Arrange: fully-documented entity
        var sourceDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDir);
        var sourceFile = Path.Join(sourceDir, "documented.vhd");
        File.WriteAllText(sourceFile, """
            LIBRARY ieee;
            USE ieee.std_logic_1164.ALL;

            --! @brief A fully documented entity.
            ENTITY documented_entity IS
                PORT (
                    y : OUT STD_LOGIC --! The output signal.
                );
            END ENTITY documented_entity;
            """);
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        using var outWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);

            // Act
            var exitCode = Program.Main([
                "vhdl",
                "--source", Path.Join(sourceDir, "*.vhd"),
                "--output", outputDir,
                "--enforce-docs", "Public",
                "--enforce-docs-severity", "Error",
            ]);

            // Assert: fully-documented source must exit zero even with Error severity configured
            Assert.Equal(0, exitCode);
            Assert.Contains("Documentation coverage: 0 undocumented", outWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
            Directory.Delete(sourceDir, recursive: true);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that supplying an unrecognized <c>--enforce-docs</c> value for the
    ///     <c>vhdl</c> subcommand exits with a non-zero code and writes an error message
    ///     containing the invalid value, mirroring dotnet's and cpp's validation.
    /// </summary>
    [Fact]
    public void Program_Main_Vhdl_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode()
    {
        // Arrange
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetError(errorWriter);

            // Act
            var exitCode = Program.Main([
                "vhdl",
                "--source", "*.vhd",
                "--output", outputDir,
                "--enforce-docs", "NotARealVisibilityTier",
            ]);

            // Assert
            Assert.NotEqual(0, exitCode);
            Assert.Contains("NotARealVisibilityTier", errorWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>Public</c>, <c>PublicAndProtected</c>, and <c>All</c> are all
    ///     accepted for the <c>vhdl</c> subcommand and behave identically, since VHDL has no
    ///     visibility/accessibility concept (see <c>ApiMark.Vhdl.DocumentationCoverageChecker</c>).
    /// </summary>
    [Theory]
    [InlineData("Public")]
    [InlineData("PublicAndProtected")]
    [InlineData("All")]
    public void Program_Main_Vhdl_AllThreeEnforceTierValues_AreAcceptedAndReportSameCount(string tier)
    {
        // Arrange
        var sourceDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDir);
        var sourceFile = Path.Join(sourceDir, "undocumented.vhd");
        File.WriteAllText(sourceFile, """
            LIBRARY ieee;
            USE ieee.std_logic_1164.ALL;

            ENTITY undocumented_entity IS
                PORT (
                    y : OUT STD_LOGIC
                );
            END ENTITY undocumented_entity;
            """);
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        using var outWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);

            // Act
            var exitCode = Program.Main([
                "vhdl",
                "--source", Path.Join(sourceDir, "*.vhd"),
                "--output", outputDir,
                "--enforce-docs", tier,
            ]);

            // Assert: every recognized tier value is accepted and reports the same violation count
            Assert.Equal(0, exitCode);
            Assert.Contains("Documentation coverage: 2 undocumented", outWriter.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
            Directory.Delete(sourceDir, recursive: true);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that Main prints an argument error as exactly <c>Error: </c> and the intended
    ///     message, with no <c>(Parameter 'args')</c> suffix.
    /// </summary>
    [Fact]
    public void Program_Main_WithInvalidArgs_ReportsErrorWithoutParameterName()
    {
        // Arrange: capture stderr
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        try
        {
            Console.SetError(errorWriter);

            // Act: invoke Main with an invalid argument
            var exitCode = Program.Main(["--invalid-argument"]);

            // Assert: exit code 1 and the message carries no parameter-name suffix
            Assert.Equal(1, exitCode);
            Assert.Equal("Error: Unsupported argument '--invalid-argument'", errorWriter.ToString().Trim());
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    /// <summary>
    ///     Validates that Main reports a file failure (a log file whose folder cannot be created)
    ///     as one <c>Error:</c> line with exit code 1 instead of crashing.
    /// </summary>
    [Fact]
    public void Program_Main_WithBlockedLogFolder_ReportsErrorAndReturnsOne()
    {
        // Arrange: a file that stands where the folder of the log file must be; capture stderr
        var blockingFile = Path.Join(Path.GetTempPath(), $"program_test_{Guid.NewGuid():N}.txt");
        File.WriteAllText(blockingFile, "not a folder");
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        try
        {
            Console.SetError(errorWriter);

            // Act: invoke Main with a log file that cannot be created
            var exitCode = Program.Main(["--log", Path.Join(blockingFile, "tool.log")]);

            // Assert: Main's expected-error catch printed one 'Error:' line and returned 1
            var error = errorWriter.ToString().Trim();
            Assert.Equal(1, exitCode);
            Assert.StartsWith("Error: Failed to open log file", error, StringComparison.Ordinal);
            Assert.Single(error.Split('\n'));
        }
        finally
        {
            Console.SetError(originalError);
            File.Delete(blockingFile);
        }
    }

    /// <summary>
    ///     Validates that the classification used by Main's expected-error catch includes every
    ///     argument, file, data, and parser failure type.
    /// </summary>
    /// <remarks>
    ///     Only the classification is verified here. Main's catch, stderr format, and exit code are
    ///     verified end to end by the <c>Program_Main_*</c> error tests with an argument failure and a
    ///     file failure, because the other types are reported by the generators before they reach Main.
    /// </remarks>
    [Fact]
    public void Program_IsExpectedError_ExpectedFailure_ReturnsTrue()
    {
        // Arrange: one failure of every expected kind, including IOException subclasses
        Exception[] failures =
        [
            new ArgumentException("message"),
            new ArgumentNullException("name"),
            new InvalidOperationException("message"),
            new IOException("message"),
            new FileNotFoundException("message"),
            new DirectoryNotFoundException("message"),
            new UnauthorizedAccessException("message"),
            new FormatException("message"),
            new InvalidDataException("message"),
            new System.Text.Json.JsonException("message"),
            new System.Xml.XmlException("message"),
            new BadImageFormatException("message"),
        ];

        // Act / Assert: each is classed as an expected error
        Assert.All(failures, failure => Assert.True(Program.IsExpectedError(failure), failure.GetType().Name));
    }

    /// <summary>
    ///     Validates that a programming fault is not classed as an expected error.
    /// </summary>
    [Fact]
    public void Program_IsExpectedError_UnexpectedFailure_ReturnsFalse()
    {
        // Arrange: a failure that indicates a defect, not bad input
        var exception = new NullReferenceException("message");

        // Act: classify the failure
        var expected = Program.IsExpectedError(exception);

        // Assert: it stays on the unexpected-error path
        Assert.False(expected);
    }

    /// <summary>
    ///     Validates that rerunning the tool after a VHDL entity was removed deletes the page of that
    ///     entity and nothing else: the pages still written and a user file in the folder stay.
    /// </summary>
    [Fact]
    public void Program_Main_VhdlEntityRemoved_DeletesStalePageOnly()
    {
        // Arrange: a source with two entities and a user page in the output folder
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha", "beta");
        var firstExit = workspace.Run();
        var userPage = workspace.OutputPath("notes.md");
        File.WriteAllText(userPage, "# My notes\n");
        var betaWritten = File.Exists(workspace.OutputPath("beta.md"));

        // Act: remove entity beta from the source and run again
        workspace.WriteSource("alpha");
        var secondExit = workspace.Run();

        // Assert: only the page of the removed entity is gone
        Assert.Equal(0, firstExit);
        Assert.Equal(0, secondExit);
        Assert.True(betaWritten);
        Assert.False(File.Exists(workspace.OutputPath("beta.md")));
        Assert.True(File.Exists(workspace.OutputPath("alpha.md")));
        Assert.True(File.Exists(workspace.OutputPath("api.md")));
        Assert.True(File.Exists(userPage));
    }

    /// <summary>
    ///     Validates that switching from gradual to single-file output deletes the gradual pages, so only
    ///     <c>api.md</c> and the user's own files are left.
    /// </summary>
    [Fact]
    public void Program_Main_FormatSwitchedToSingleFile_DeletesGradualPages()
    {
        // Arrange: gradual output of two entities and a user page
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha", "beta");
        var firstExit = workspace.Run();
        File.WriteAllText(workspace.OutputPath("notes.md"), "# My notes\n");

        // Act: the same source as a single file
        var secondExit = workspace.Run("--format", "single-file");

        // Assert: api.md and the user page are the only pages left
        Assert.Equal(0, firstExit);
        Assert.Equal(0, secondExit);
        Assert.Equal(["api.md", "notes.md"], workspace.Pages());
    }

    /// <summary>
    ///     Validates that <c>--keep-stale-pages</c> keeps the page of a removed entity, and that a later
    ///     run without the option still deletes it.
    /// </summary>
    [Fact]
    public void Program_Main_WithKeepStalePages_KeepsStalePages()
    {
        // Arrange: gradual output of two entities
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha", "beta");
        var firstExit = workspace.Run();

        // Act: remove entity beta and run with --keep-stale-pages
        workspace.WriteSource("alpha");
        var keepExit = workspace.Run("--keep-stale-pages");
        var keptAfterKeepRun = File.Exists(workspace.OutputPath("beta.md"));
        var normalExit = workspace.Run();

        // Assert: the keep run kept the page; the next normal run deleted it
        Assert.Equal(0, firstExit);
        Assert.Equal(0, keepExit);
        Assert.Equal(0, normalExit);
        Assert.True(keptAfterKeepRun);
        Assert.False(File.Exists(workspace.OutputPath("beta.md")));
    }

    /// <summary>
    ///     Validates that a run that fails while writing pages deletes no page of the earlier run.
    /// </summary>
    [Fact]
    public void Program_Main_WritingPagesFails_KeepsEarlierPages()
    {
        // Arrange: an earlier run wrote alpha and beta; the next source has alpha and delta, and a
        // folder named delta.md blocks the page of delta, so writing the pages fails part way
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha", "beta");
        var firstExit = workspace.Run();
        workspace.WriteSource("alpha", "delta");
        Directory.CreateDirectory(workspace.OutputPath("delta.md"));

        // Act: run with the blocked page
        var secondExit = workspace.Run();

        // Assert: the run fails with an error and the stale page of beta is still there
        Assert.Equal(0, firstExit);
        Assert.Equal(1, secondExit);
        Assert.Contains("Error:", workspace.Error, StringComparison.Ordinal);
        Assert.True(File.Exists(workspace.OutputPath("beta.md")));

        // Act: remove the blocking folder and run again
        Directory.Delete(workspace.OutputPath("delta.md"));
        var thirdExit = workspace.Run();

        // Assert: the successful run deletes the stale page that the failed run kept
        Assert.Equal(0, thirdExit);
        Assert.False(File.Exists(workspace.OutputPath("beta.md")));
        Assert.True(File.Exists(workspace.OutputPath("delta.md")));
    }

    /// <summary>
    ///     Validates that the <c>--help</c> usage text lists the <c>--keep-stale-pages</c> option.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_ListsKeepStalePagesOption()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: the option is listed
            Assert.Equal(0, exitCode);
            Assert.Contains("--keep-stale-pages", writer.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that two runs with different <c>--manifest-key</c> values into one output folder keep
    ///     each other's pages across reruns, and that each run still deletes its own stale pages.
    /// </summary>
    [Fact]
    public void Program_Main_TwoManifestKeysShareFolder_KeepEachOthersPages()
    {
        // Arrange: two sources documented into one folder, and a user page there
        using var workspace = new VhdlWorkspace();
        workspace.WriteSourceFile("a.vhd", "alpha", "beta");
        workspace.WriteSourceFile("b.vhd", "gamma", "delta");

        // Act: both runs, then both runs again with the same sources
        int[] exits =
        [
            workspace.RunOn("a.vhd", "--manifest-key", "a"),
            workspace.RunOn("b.vhd", "--manifest-key", "b"),
        ];
        File.WriteAllText(workspace.OutputPath("notes.md"), "# My notes\n");
        exits = [.. exits, workspace.RunOn("a.vhd", "--manifest-key", "a"), workspace.RunOn("b.vhd", "--manifest-key", "b")];

        // Assert: every page of both runs is still there
        Assert.All(exits, exit => Assert.Equal(0, exit));
        Assert.All(["alpha.md", "beta.md", "gamma.md", "delta.md", "api.md", "notes.md"], page => Assert.True(workspace.HasFile(page), page));

        // Act: each source loses one entity, and both runs repeat
        workspace.WriteSourceFile("a.vhd", "alpha");
        workspace.WriteSourceFile("b.vhd", "gamma");
        var thirdA = workspace.RunOn("a.vhd", "--manifest-key", "a");
        var thirdB = workspace.RunOn("b.vhd", "--manifest-key", "b");

        // Assert: each run's stale page is gone; the current pages, api.md and the user page stay
        Assert.Equal(0, thirdA);
        Assert.Equal(0, thirdB);
        Assert.False(workspace.HasFile("beta.md"));
        Assert.False(workspace.HasFile("delta.md"));
        Assert.All(["alpha.md", "gamma.md", "api.md", "notes.md"], page => Assert.True(workspace.HasFile(page), page));
        Assert.True(workspace.HasFile(".apimark-manifest-a"));
        Assert.True(workspace.HasFile(".apimark-manifest-b"));
        Assert.False(workspace.HasFile(".apimark-manifest"));
    }

    /// <summary>
    ///     Validates that a run with <c>--manifest-key</c> that fails while writing pages records them in
    ///     its keyed page list, deletes nothing, and that the next successful run with the key deletes the
    ///     stale page.
    /// </summary>
    [Fact]
    public void Program_Main_WritingPagesFails_WithManifestKey_RecordsPagesInKeyedList()
    {
        // Arrange: an earlier run with key k wrote alpha and beta; a folder named delta.md then blocks
        // the page of delta, so writing the pages fails part way
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha", "beta");
        var firstExit = workspace.Run("--manifest-key", "k");
        workspace.WriteSource("alpha", "delta");
        Directory.CreateDirectory(workspace.OutputPath("delta.md"));

        // Act: run with the blocked page
        var secondExit = workspace.Run("--manifest-key", "k");

        // Assert: the run fails, the keyed list is the only list, and beta's page is kept
        Assert.Equal(0, firstExit);
        Assert.Equal(1, secondExit);
        Assert.True(workspace.HasFile(".apimark-manifest-k"));
        Assert.False(workspace.HasFile(".apimark-manifest"));
        Assert.True(workspace.HasFile("beta.md"));

        // Act: remove the blocking folder and run again with the key
        Directory.Delete(workspace.OutputPath("delta.md"));
        var thirdExit = workspace.Run("--manifest-key", "k");

        // Assert: the stale page is gone
        Assert.Equal(0, thirdExit);
        Assert.False(workspace.HasFile("beta.md"));
        Assert.True(workspace.HasFile("delta.md"));
    }

    /// <summary>
    ///     Validates that the <c>--help</c> usage text lists the <c>--manifest-key</c> option.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_ListsManifestKeyOption()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: the option is listed
            Assert.Equal(0, exitCode);
            Assert.Contains("--manifest-key KEY", writer.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Validates that a run whose output folder is also the folder of a <c>--page-list-peer</c> (written
    ///     with a trailing separator and a different spelling) fails with one error that names both folders
    ///     and the page list, before it writes a page or a page list.
    /// </summary>
    [Fact]
    public void Program_Main_PageListPeerIsOutputFolder_ReportsErrorAndWritesNothing()
    {
        // Arrange: a source, and a peer that names the output folder of the run
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha");
        var peer = workspace.OutputPath(".") + Path.DirectorySeparatorChar;

        // Act
        var exitCode = workspace.Run("--manifest-key", "Docs", "--page-list-peer", "elsewhere", "--page-list-peer", peer);

        // Assert: exit code 1, one error naming the peer and the page list, and nothing written
        Assert.Equal(1, exitCode);
        Assert.Contains("is also the folder", workspace.Error, StringComparison.Ordinal);
        Assert.Contains($"'{peer}'", workspace.Error, StringComparison.Ordinal);
        Assert.Contains("'.apimark-manifest-docs'", workspace.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(workspace.OutputPath(string.Empty)));
    }

    /// <summary>
    ///     Validates that a run whose output folder is also the folder of a <c>--page-list-peer</c>, with
    ///     <c>--log</c> inside that output folder, fails with exit code 1 and the error on standard error
    ///     without creating its log, the output folder, or anything in it.
    /// </summary>
    [Fact]
    public void Program_Main_PageListPeerIsOutputFolder_WithLogInOutputFolder_WritesNoLog()
    {
        // Arrange: a source, a peer that names the output folder, and a log inside the output folder
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha");
        var peer = workspace.OutputPath(string.Empty);
        var logFile = workspace.OutputPath("run.log");

        // Act
        var exitCode = workspace.Run("--manifest-key", "docs", "--page-list-peer", peer, "--log", logFile);

        // Assert: exit code 1, the error on standard error, and no log and no output folder
        Assert.Equal(1, exitCode);
        Assert.StartsWith("Error: the output folder", workspace.Error, StringComparison.Ordinal);
        Assert.Contains("is also the folder", workspace.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(logFile));
        Assert.False(Directory.Exists(workspace.OutputPath(string.Empty)));
    }

    /// <summary>
    ///     Validates that a run whose <c>--page-list-peer</c> folders are other folders generates its pages
    ///     and page list as usual.
    /// </summary>
    [Fact]
    public void Program_Main_PageListPeerIsOtherFolder_GeneratesPages()
    {
        // Arrange: a source, and a peer folder next to the output folder
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("alpha");
        var peer = workspace.OutputPath(Path.Join("..", "api-public"));

        // Act
        var exitCode = workspace.Run("--manifest-key", "docs", "--page-list-peer", peer);

        // Assert: the pages and the keyed list are written
        Assert.Equal(0, exitCode);
        Assert.True(workspace.HasFile("alpha.md"));
        Assert.True(workspace.HasFile(".apimark-manifest-docs"));
        Assert.Equal(string.Empty, workspace.Error);
    }

    /// <summary>
    ///     Validates that the <c>--help</c> usage text lists the <c>--page-list-peer</c> option.
    /// </summary>
    [Fact]
    public void Program_Main_WithHelpFlag_ListsPageListPeerOption()
    {
        // Arrange: capture stdout to inspect the help output
        var originalOut = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            // Act
            var exitCode = Program.Main(["--help"]);

            // Assert: the option is listed
            Assert.Equal(0, exitCode);
            Assert.Contains("--page-list-peer DIR", writer.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     A temporary folder holding a landing-text Markdown file, removed on disposal.
    /// </summary>
    private sealed class LandingFile : IDisposable
    {
        /// <summary>Initializes the folder and writes the file.</summary>
        /// <param name="bytes">The file content.</param>
        /// <param name="folderName">Name of the folder below the temporary root that holds the file.</param>
        /// <param name="fileName">Name of the file.</param>
        public LandingFile(byte[] bytes, string folderName = "docs", string fileName = "README.md")
        {
            Root = Path.Join(Path.GetTempPath(), $"apimark_landing_{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.Join(Root, folderName));
            FilePath = Path.Join(Root, folderName, fileName);
            File.WriteAllBytes(FilePath, bytes);
        }

        /// <summary>Initializes the folder and writes <paramref name="text"/> as UTF-8 without a byte order mark.</summary>
        /// <param name="text">The file content.</param>
        public LandingFile(string text)
            : this(new System.Text.UTF8Encoding(false).GetBytes(text))
        {
        }

        /// <summary>Gets the temporary root folder.</summary>
        public string Root { get; }

        /// <summary>Gets the full path of the file.</summary>
        public string FilePath { get; }

        /// <summary>Removes the temporary folder.</summary>
        public void Dispose()
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Runs <c>Program.Main</c> for the fixture assembly with the supplied extra arguments, capturing
    ///     standard output, standard error, and the bytes of the generated <c>api.md</c>.
    /// </summary>
    /// <param name="extraArgs">Arguments appended after the dotnet subcommand options.</param>
    /// <returns>The exit code, the output, the error output, and the api.md bytes (empty when it was not written).</returns>
    private static (int ExitCode, string Output, string Error, byte[] ApiBytes) RunDotNetFixtureCapturing(params string[] extraArgs)
    {
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var outWriter = new StringWriter();
        using var errorWriter = new StringWriter();

        try
        {
            Console.SetOut(outWriter);
            Console.SetError(errorWriter);
            var exitCode = Program.Main([
                "dotnet",
                "--assembly", assemblyPath,
                "--xml-doc", xmlDocPath,
                "--output", outputDir,
                .. extraArgs,
            ]);
            var apiPath = Path.Join(outputDir, "api.md");
            var apiBytes = File.Exists(apiPath) ? File.ReadAllBytes(apiPath) : [];
            return (exitCode, outWriter.ToString(), errorWriter.ToString(), apiBytes);
        }
        finally
        {
            // Restore the streams and remove the output regardless of outcome
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>The landing text used by the library-description-file tests: a README-style document.</summary>
    private const string ReadmeLandingText =
        "# Fixture Guide\n\nIntro text.\n\n## Install\n\n```sh\n# a shell comment\ndotnet add package Fixture\n```\n";

    /// <summary>
    ///     Validates that <c>--library-description-file</c> writes the file's text as the api.md landing
    ///     text, with its headings demoted below the title, code-fence lines untouched, and a Namespaces
    ///     heading before the generated namespace table.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFile_WritesTextWithDemotedHeadings()
    {
        // Arrange
        using var landing = new LandingFile(ReadmeLandingText);

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing("--library-description-file", landing.FilePath);
        var api = System.Text.Encoding.UTF8.GetString(apiBytes);

        // Assert: the title stays the only H1; # → ##, ## → ###; the fence is kept; ## Namespaces follows
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Single(api.Split('\n'), line => line.StartsWith("# ", StringComparison.Ordinal) && !line.Contains("shell comment", StringComparison.Ordinal));
        Assert.Contains("\n## Fixture Guide\n\nIntro text.\n\n### Install\n\n```sh\n# a shell comment\n", api, StringComparison.Ordinal);
        Assert.Contains("\n## Namespaces\n\n**Start here:**", api, StringComparison.Ordinal);
        Assert.DoesNotContain("Test fixture assemblies", api, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that in single-file output the landing file's headings start at the namespace
    ///     level, below the title.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFile_SingleFile_HeadingsBelowTitle()
    {
        // Arrange
        using var landing = new LandingFile(ReadmeLandingText);

        // Act
        var (exitCode, _, _, apiBytes) = RunDotNetFixtureCapturing(
            "--format", "single-file", "--library-description-file", landing.FilePath);
        var api = System.Text.Encoding.UTF8.GetString(apiBytes);

        // Assert: the title is H1, the file's # is H2 and its ## is H3
        Assert.Equal(0, exitCode);
        Assert.Contains("\n## Fixture Guide\n", api, StringComparison.Ordinal);
        Assert.Contains("\n### Install\n", api, StringComparison.Ordinal);
        Assert.Single(api.Split('\n'), line => line.StartsWith("# ", StringComparison.Ordinal) && !line.Contains("shell comment", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that giving both the inline description and the description file is an error
    ///     that names both options and both MSBuild properties, and writes nothing.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionAndFile_ReturnsNonZeroAndNamesBoth()
    {
        // Arrange
        using var landing = new LandingFile(ReadmeLandingText);

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing(
            "--library-description", "Inline.", "--library-description-file", landing.FilePath);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("--library-description and --library-description-file cannot be used together", error, StringComparison.Ordinal);
        Assert.Contains("ApiMarkLibraryDescription and ApiMarkLibraryDescriptionFile", error, StringComparison.Ordinal);
        Assert.Empty(apiBytes);
    }

    /// <summary>
    ///     Validates that a missing description file fails the run with a message naming the file,
    ///     before any page is written.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFileMissing_ReturnsNonZeroAndNamesFile()
    {
        // Arrange: a path in a folder that exists, to a file that does not
        using var landing = new LandingFile(ReadmeLandingText);
        var missing = Path.Join(landing.Root, "docs", "missing.md");

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing("--library-description-file", missing);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains($"Library description file '{missing}' was not found", error, StringComparison.Ordinal);
        Assert.Empty(apiBytes);
    }

    /// <summary>
    ///     Validates that a description file that is not valid UTF-8 fails the run with a clear message.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFileInvalidUtf8_ReturnsNonZero()
    {
        // Arrange: Latin-1 "café" (0xE9 alone is not valid UTF-8)
        using var landing = new LandingFile([0x63, 0x61, 0x66, 0xE9, 0x0A]);

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing("--library-description-file", landing.FilePath);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("is not valid UTF-8", error, StringComparison.Ordinal);
        Assert.Empty(apiBytes);
    }

    /// <summary>
    ///     Validates that a description file with a byte order mark and CRLF line endings produces an
    ///     api.md without the byte order mark and with LF line endings only, keeping non-ASCII text.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFileWithBomAndCrLf_OutputHasNoBomAndLfOnly()
    {
        // Arrange: BOM + CRLF + non-ASCII text
        var text = "# Überblick\r\n\r\nGrüße, 世界.\r\n";
        using var landing = new LandingFile([.. new System.Text.UTF8Encoding(true).GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(text)]);

        // Act
        var (exitCode, _, _, apiBytes) = RunDotNetFixtureCapturing("--library-description-file", landing.FilePath);
        var api = System.Text.Encoding.UTF8.GetString(apiBytes);

        // Assert: no BOM anywhere, no CR, the text kept exactly with its heading demoted
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain('\uFEFF', api);
        Assert.DoesNotContain('\r', api);
        Assert.Contains("\n## Überblick\n\nGrüße, 世界.\n", api, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an empty description file counts as no landing text, so the .NET page falls
    ///     back to the assembly's compiled description, as an empty inline description does.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFileEmpty_FallsBackToAssemblyDescription()
    {
        // Arrange: a file holding only a byte order mark and blank lines
        using var landing = new LandingFile([0xEF, 0xBB, 0xBF, 0x0D, 0x0A, 0x20, 0x0A]);

        // Act
        var (exitCode, _, _, apiBytes) = RunDotNetFixtureCapturing("--library-description-file", landing.FilePath);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Test fixture assemblies", System.Text.Encoding.UTF8.GetString(apiBytes), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a description file whose path has spaces and non-ASCII characters is read.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFilePathWithSpacesAndNonAscii_Read()
    {
        // Arrange
        using var landing = new LandingFile(System.Text.Encoding.UTF8.GetBytes("Read from a spaced path."), "my docs ü", "Read Me é.md");

        // Act
        var (exitCode, _, _, apiBytes) = RunDotNetFixtureCapturing("--library-description-file", landing.FilePath);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Read from a spaced path.", System.Text.Encoding.UTF8.GetString(apiBytes), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a relative <c>--library-description-file</c> path is resolved against the
    ///     current directory of the tool process.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFileRelativePath_ResolvedAgainstCurrentDirectory()
    {
        // Arrange: the file under a folder with a space, named relative to the working directory
        using var landing = new LandingFile(System.Text.Encoding.UTF8.GetBytes("# Relative\n\nResolved."), "doc folder");
        var assemblyPath = typeof(SampleClass).Assembly.Location;
        var xmlDocPath = Path.ChangeExtension(assemblyPath, ".xml");
        var toolDll = Path.Join(AppContext.BaseDirectory, "ApiMark.Tool.dll");

        // Act: run the tool in a separate process whose working directory is the temporary root
        var exitCode = Runner.RunInDirectory(
            out var output,
            landing.Root,
            "dotnet",
            toolDll,
            "dotnet",
            "--assembly", assemblyPath,
            "--xml-doc", xmlDocPath,
            "--output", "api",
            "--library-description-file", "doc folder/README.md");

        // Assert: the text was found relative to the working directory
        Assert.True(exitCode == 0, output);
        var api = File.ReadAllText(Path.Join(landing.Root, "api", "api.md"));
        Assert.Contains("\n## Relative\n\nResolved.\n", api, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a long description file never triggers the long-description warning, which is
    ///     only about inline text.
    /// </summary>
    [Fact]
    public void Program_Main_LibraryDescriptionFileLong_NoWarning()
    {
        // Arrange: 200 lines of text
        using var landing = new LandingFile(string.Concat(Enumerable.Range(0, 200).Select(i => $"Line {i}.\n")));

        // Act
        var (exitCode, output, _, _) = RunDotNetFixtureCapturing("--library-description-file", landing.FilePath);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("APIMARK001", output, StringComparison.Ordinal);
    }

    /// <summary>Builds an inline description of <paramref name="lines"/> short lines joined by <paramref name="lineEnding"/>.</summary>
    /// <param name="lines">The number of lines.</param>
    /// <param name="lineEnding">The line ending between lines.</param>
    /// <returns>The description text.</returns>
    private static string InlineLines(int lines, string lineEnding = "\n") =>
        string.Join(lineEnding, Enumerable.Range(1, lines).Select(i => $"Line {i}."));

    /// <summary>
    ///     Validates that an inline description of 21 lines writes the coded warning APIMARK001, which
    ///     suggests the description file, and still exits zero.
    /// </summary>
    [Fact]
    public void Program_Main_InlineDescription21Lines_WarnsApimark001ExitsZero()
    {
        // Act
        var (exitCode, output, error, _) = RunDotNetFixtureCapturing("--library-description", InlineLines(21));

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Contains("Warning APIMARK001: The library description is 21 lines (", output, StringComparison.Ordinal);
        Assert.Contains("--library-description-file (MSBuild: ApiMarkLibraryDescriptionFile)", output, StringComparison.Ordinal);
    }

    /// <summary>Validates that an inline description of exactly 20 lines, with a trailing line ending, does not warn.</summary>
    [Fact]
    public void Program_Main_InlineDescription20Lines_NoWarning()
    {
        // Act
        var (exitCode, output, _, _) = RunDotNetFixtureCapturing("--library-description", InlineLines(20) + "\n");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("APIMARK001", output, StringComparison.Ordinal);
    }

    /// <summary>Validates that CRLF line endings count once, so 20 CRLF-separated lines do not warn.</summary>
    [Fact]
    public void Program_Main_InlineDescriptionCrLf20Lines_NoWarning()
    {
        // Act
        var (exitCode, output, _, _) = RunDotNetFixtureCapturing("--library-description", InlineLines(20, "\r\n") + "\r\n");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("APIMARK001", output, StringComparison.Ordinal);
    }

    /// <summary>Validates that a one-line inline description of 2,001 characters warns.</summary>
    [Fact]
    public void Program_Main_InlineDescription2001Chars_Warns()
    {
        // Act
        var (exitCode, output, _, _) = RunDotNetFixtureCapturing("--library-description", new string('x', 2001));

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Warning APIMARK001: The library description is 1 line (2,001 characters) long", output, StringComparison.Ordinal);
    }

    /// <summary>Validates that an inline description of exactly 2,000 characters does not warn.</summary>
    [Fact]
    public void Program_Main_InlineDescription2000Chars_NoWarning()
    {
        // Act
        var (exitCode, output, _, _) = RunDotNetFixtureCapturing("--library-description", new string('x', 2000));

        // Assert
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("APIMARK001", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the VHDL subcommand writes a description file as the landing text with its
    ///     headings demoted below the title.
    /// </summary>
    [Fact]
    public void Program_Main_VhdlLibraryDescriptionFile_WritesDemotedLandingText()
    {
        // Arrange
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("counter");
        using var landing = new LandingFile("# Cores\n\nReusable cores.\n");

        // Act
        var exitCode = workspace.Run("--library-description-file", landing.FilePath);

        // Assert: ## Cores between the title and the Entities section
        Assert.Equal(0, exitCode);
        var api = File.ReadAllText(workspace.OutputPath("api.md"));
        Assert.Contains("\n## Cores\n\nReusable cores.\n\n## Entities\n", api, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the C++ subcommand writes a description file as the landing text with its
    ///     headings demoted and a Namespaces heading before the namespace table.
    /// </summary>
    [Fact]
    public void Program_Main_CppLibraryDescriptionFile_WritesDemotedLandingText()
    {
        // Skip when clang is not available for the host's usual targets
        if (!IsClangTargetAvailable("x86-64") && !IsClangTargetAvailable("aarch64") && !IsClangTargetAvailable("arm64"))
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: one documented class in one namespace
        using var landing = new LandingFile("# Demo\n\nA demo library.\n");
        var includeDir = Path.Join(landing.Root, "include");
        Directory.CreateDirectory(Path.Join(includeDir, "demo"));
        File.WriteAllText(Path.Join(includeDir, "demo", "widget.h"), "namespace demo {\n/// A widget.\nclass Widget {};\n}\n");
        var outputDir = Path.Join(landing.Root, "api");

        // Act
        var exitCode = Program.Main([
            "cpp",
            "--includes", includeDir,
            "--output", outputDir,
            "--library-description-file", landing.FilePath,
            "--silent",
        ]);

        // Assert
        Assert.Equal(0, exitCode);
        var api = File.ReadAllText(Path.Join(outputDir, "api.md"));
        Assert.Contains("\n## Demo\n\nA demo library.\n\n## Namespaces\n", api, StringComparison.Ordinal);
    }

    /// <summary>The fixture namespace without a NamespaceDoc class that the namespace-doc tests document.</summary>
    private const string InnerNamespace = "ApiMark.DotNet.Fixtures.Inner";

    /// <summary>
    ///     Validates that <c>--namespace-doc</c> writes the file's text below the namespace heading of
    ///     single-file output, with its headings demoted to the type level, its byte order mark removed,
    ///     its CRLF line endings converted, and its non-ASCII text kept; the path has spaces, non-ASCII
    ///     characters, and an <c>=</c>.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDoc_SingleFile_WritesTextBelowNamespaceHeading()
    {
        // Arrange: BOM + CRLF + non-ASCII text in a file whose path has spaces, ü, and =
        var text = "# Überblick\r\n\r\nGrüße aus dem Namensraum.\r\n\r\n## Use\r\n\r\nCall it.\r\n";
        using var file = new LandingFile(
            [.. new System.Text.UTF8Encoding(true).GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(text)],
            "ns docs ü",
            "a=b.md");

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing(
            "--format", "single-file", "--namespace-doc", $"{InnerNamespace}={file.FilePath}");
        var api = System.Text.Encoding.UTF8.GetString(apiBytes);

        // Assert: namespace H2, then the text with # at H3 and ## at H4; no BOM or CR in the page
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Contains($"\n## {InnerNamespace}\n\n### Überblick\n\nGrüße aus dem Namensraum.\n\n#### Use\n\nCall it.\n", api, StringComparison.Ordinal);
        Assert.DoesNotContain('\uFEFF', api);
        Assert.DoesNotContain('\r', api);
    }

    /// <summary>
    ///     Validates that the first prose paragraph of a namespace doc file is the namespace's description
    ///     in the api.md namespace table.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDoc_SummaryInIndexTable()
    {
        // Arrange
        using var file = new LandingFile("# Inner\n\nThe inner overview.\n\nMore.\n");

        // Act
        var (exitCode, _, _, apiBytes) = RunDotNetFixtureCapturing("--namespace-doc", $"{InnerNamespace}={file.FilePath}");
        var api = System.Text.Encoding.UTF8.GetString(apiBytes);

        // Assert: the Inner row ends with the paragraph
        Assert.Equal(0, exitCode);
        var row = Assert.Single(api.Split('\n'), l => l.StartsWith($"| [{InnerNamespace}]", StringComparison.Ordinal));
        Assert.EndsWith("| The inner overview. |", row, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace that is not in the documented API writes
    ///     the coded warning APIMARK002 and still exits zero.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDoc_UnknownNamespace_WarnsApimark002ExitsZero()
    {
        // Arrange
        using var file = new LandingFile("Text.\n");

        // Act
        var (exitCode, output, error, _) = RunDotNetFixtureCapturing("--namespace-doc", $"No.Such.Namespace={file.FilePath}");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Contains("Warning APIMARK002: The namespace doc file for 'No.Such.Namespace' is ignored", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace that has a NamespaceDoc class fails the run
    ///     with an error naming the namespace, before any page is written.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDoc_WithCarrier_ReturnsNonZeroNamingNamespace()
    {
        // Arrange: ApiMark.DotNet.Fixtures has a NamespaceDoc class
        using var file = new LandingFile("Text.\n");

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing("--namespace-doc", $"ApiMark.DotNet.Fixtures={file.FilePath}");

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("Namespace 'ApiMark.DotNet.Fixtures' is documented both by a NamespaceDoc class and by a namespace doc file", error, StringComparison.Ordinal);
        Assert.Empty(apiBytes);
    }

    /// <summary>
    ///     Validates that an empty namespace doc file counts as no text, so it does not conflict with the
    ///     namespace's NamespaceDoc class.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDocEmptyFile_NoTextAndNoConflict()
    {
        // Arrange: only a byte order mark and blank lines
        using var file = new LandingFile([0xEF, 0xBB, 0xBF, 0x0D, 0x0A, 0x20, 0x0A]);

        // Act
        var (exitCode, _, error, _) = RunDotNetFixtureCapturing("--namespace-doc", $"ApiMark.DotNet.Fixtures={file.FilePath}");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
    }

    /// <summary>
    ///     Validates that a missing or invalid UTF-8 namespace doc file fails the run with a message naming
    ///     the namespace and the file, before any page is written.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDocMissingOrInvalidFile_ReturnsNonZeroNamingNamespaceAndFile()
    {
        // Arrange: Latin-1 "café", and a path to a file that does not exist
        using var invalid = new LandingFile([0x63, 0x61, 0x66, 0xE9, 0x0A]);
        var missing = Path.Join(invalid.Root, "docs", "missing.md");

        // Act
        var (missingExit, _, missingError, missingApi) = RunDotNetFixtureCapturing("--namespace-doc", $"{InnerNamespace}={missing}");
        var (invalidExit, _, invalidError, invalidApi) = RunDotNetFixtureCapturing("--namespace-doc", $"{InnerNamespace}={invalid.FilePath}");

        // Assert
        Assert.Equal(1, missingExit);
        Assert.Contains($"Namespace doc file '{missing}' for namespace '{InnerNamespace}' was not found", missingError, StringComparison.Ordinal);
        Assert.Empty(missingApi);
        Assert.Equal(1, invalidExit);
        Assert.Contains($"for namespace '{InnerNamespace}' is not valid UTF-8", invalidError, StringComparison.Ordinal);
        Assert.Empty(invalidApi);
    }

    /// <summary>
    ///     Validates that a malformed or repeated <c>--namespace-doc</c> value fails the run with an
    ///     argument error.
    /// </summary>
    /// <param name="first">The first value.</param>
    /// <param name="second">The second value, or an empty string for none.</param>
    /// <param name="expected">Text the error must contain.</param>
    [Theory]
    [InlineData("Foo.Bar", "", "requires a Namespace=path value")]
    [InlineData("=docs/a.md", "", "requires a Namespace=path value")]
    [InlineData("Foo.Bar=a.md", "Foo.Bar=b.md", "maps namespace 'Foo.Bar' more than once")]
    public void Program_Main_NamespaceDocMalformedOrRepeated_ReturnsNonZero(string first, string second, string expected)
    {
        // Arrange
        string[] args = second.Length == 0 ? ["--namespace-doc", first] : ["--namespace-doc", first, "--namespace-doc", second];

        // Act
        var (exitCode, _, error, apiBytes) = RunDotNetFixtureCapturing(args);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains(expected, error, StringComparison.Ordinal);
        Assert.Empty(apiBytes);
    }

    /// <summary>
    ///     Validates that the VHDL subcommand rejects <c>--namespace-doc</c>, since VHDL has no namespaces,
    ///     so a mapping is never silently dropped.
    /// </summary>
    [Fact]
    public void Program_Main_NamespaceDoc_Vhdl_ReturnsNonZero()
    {
        // Arrange
        using var workspace = new VhdlWorkspace();
        workspace.WriteSource("counter");
        using var file = new LandingFile("Text.\n");

        // Act
        var exitCode = workspace.Run("--namespace-doc", $"work={file.FilePath}");

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("--namespace-doc is not supported for the vhdl subcommand", workspace.Error, StringComparison.Ordinal);
        Assert.False(workspace.HasFile("api.md"));
    }

    /// <summary>
    ///     Validates that the C++ subcommand writes a namespace doc file on the namespace page, with its
    ///     headings demoted, and its first paragraph in the api.md namespace table.
    /// </summary>
    [Fact]
    public void Program_Main_CppNamespaceDoc_WritesNamespaceText()
    {
        // Skip when clang is not available for the host's usual targets
        if (!IsClangTargetAvailable("x86-64") && !IsClangTargetAvailable("aarch64") && !IsClangTargetAvailable("arm64"))
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: one documented class in a namespace without a doc comment
        using var file = new LandingFile("# Shapes\n\nThe shape types.\n");
        var includeDir = Path.Join(file.Root, "include");
        Directory.CreateDirectory(Path.Join(includeDir, "demo"));
        File.WriteAllText(Path.Join(includeDir, "demo", "shape.h"), "namespace demo::shapes {\n/// A shape.\nclass Shape {};\n}\n");
        var outputDir = Path.Join(file.Root, "api");

        // Act
        var exitCode = Program.Main([
            "cpp",
            "--includes", includeDir,
            "--output", outputDir,
            "--namespace-doc", $"demo::shapes={file.FilePath}",
            "--silent",
        ]);

        // Assert
        Assert.Equal(0, exitCode);
        var page = File.ReadAllText(Path.Join(outputDir, "demo.shapes.md"));
        Assert.Contains("\n## Shapes\n\nThe shape types.\n\n## Types\n", page, StringComparison.Ordinal);
        Assert.Contains("| The shape types. |", File.ReadAllText(Path.Join(outputDir, "api.md")), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A temporary VHDL source folder and output folder for running the tool in-process several times.
    /// </summary>
    private sealed class VhdlWorkspace : IDisposable
    {
        /// <summary>Root of the temporary folders.</summary>
        private readonly string _root = Path.Join(Path.GetTempPath(), $"apimark_stale_{Guid.NewGuid():N}");

        /// <summary>Initializes the workspace and creates its source folder.</summary>
        public VhdlWorkspace()
        {
            Directory.CreateDirectory(Path.Join(_root, "src"));
        }

        /// <summary>Gets the standard error text of the last run.</summary>
        public string Error { get; private set; } = string.Empty;

        /// <summary>Gets the output folder.</summary>
        private string Output => Path.Join(_root, "api");

        /// <summary>Writes the VHDL source with one documented entity per name, replacing the earlier source.</summary>
        /// <param name="entities">The entity names.</param>
        public void WriteSource(params string[] entities) => WriteSourceFile("design.vhd", entities);

        /// <summary>Writes a VHDL source file with one documented entity per name, replacing the earlier file.</summary>
        /// <param name="fileName">Name of the source file in the source folder.</param>
        /// <param name="entities">The entity names.</param>
        public void WriteSourceFile(string fileName, params string[] entities)
        {
            var text = string.Concat(entities.Select(name =>
                $"-- The {name} entity.\nENTITY {name} IS\n    PORT ( {name}_in : IN BIT );\nEND ENTITY {name};\n\n"));
            File.WriteAllText(Path.Join(_root, "src", fileName), text);
        }

        /// <summary>Runs the tool on all the source files into the output folder.</summary>
        /// <param name="extraArgs">Further options.</param>
        /// <returns>The exit code.</returns>
        public int Run(params string[] extraArgs) => RunOn("*.vhd", extraArgs);

        /// <summary>Runs the tool on the matching source files into the output folder.</summary>
        /// <param name="sourcePattern">File name or wildcard pattern in the source folder.</param>
        /// <param name="extraArgs">Further options.</param>
        /// <returns>The exit code.</returns>
        public int RunOn(string sourcePattern, params string[] extraArgs)
        {
            var originalOut = Console.Out;
            var originalError = Console.Error;
            using var outWriter = new StringWriter();
            using var errorWriter = new StringWriter();
            try
            {
                Console.SetOut(outWriter);
                Console.SetError(errorWriter);
                return Program.Main(["vhdl", "--source", Path.Join(_root, "src", sourcePattern), "--output", Output, .. extraArgs]);
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalError);
                Error = errorWriter.ToString();
            }
        }

        /// <summary>Gets the path of a file in the output folder.</summary>
        /// <param name="relative">The file name relative to the output folder.</param>
        /// <returns>The full path.</returns>
        public string OutputPath(string relative) => Path.Join(Output, relative);

        /// <summary>Determines whether a file exists in the output folder.</summary>
        /// <param name="relative">The file name relative to the output folder.</param>
        /// <returns><see langword="true"/> when the file exists.</returns>
        public bool HasFile(string relative) => File.Exists(OutputPath(relative));

        /// <summary>Lists the Markdown files in the output folder.</summary>
        /// <returns>Their '/'-separated relative paths in ordinal order.</returns>
        public string[] Pages() =>
        [
            .. Directory.GetFiles(Output, "*.md", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(Output, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];

        /// <summary>Removes the temporary folders.</summary>
        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
    }
}
