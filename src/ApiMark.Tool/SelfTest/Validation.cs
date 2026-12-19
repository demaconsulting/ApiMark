using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Tool.Cli;
using DemaConsulting.FileScope;
using DemaConsulting.TestResults.IO;

namespace ApiMark.Tool.SelfTest;

/// <summary>
///     Provides self-validation functionality for ApiMark Tool.
/// </summary>
/// <remarks>
///     Besides the version and help tests, every self-test runs the tool end to end in-process
///     (through <see cref="Program.Run"/> with a child <see cref="Context"/>) against sample sources
///     it writes into its own temporary directory, and passes only when the exit code, the
///     reported findings, and the generated Markdown are exactly as expected. A passing run
///     therefore shows that the installed tool generates and checks API documentation correctly,
///     not only that it starts.
/// </remarks>
internal static partial class Validation
{
    /// <summary>
    ///     Regular expression that matches a Markdown link to a relative <c>.md</c> page with an optional
    ///     <c>#fragment</c>, or to a <c>#fragment</c> in the same page. Absolute URLs are not matched.
    /// </summary>
    [GeneratedRegex(@"\]\((?:(?<path>[^)#:\s]+\.md)(?:#(?<anchor>[^)\s]+))?|#(?<anchor>[^)\s]+))\)")]
    private static partial Regex MarkdownLinkPattern();

    /// <summary>Regular expression that matches an ATX heading line and captures its text.</summary>
    [GeneratedRegex(@"^#{1,6}\s+(?<text>.+?)\s*$")]
    private static partial Regex HeadingPattern();

    /// <summary>
    ///     Regular expression that matches the optional closing sequence of an ATX heading: a run of
    ///     <c>#</c> at the end of the heading text that is the whole text or follows a space or tab.
    /// </summary>
    [GeneratedRegex(@"(?:^|[ \t]+)#+[ \t]*$")]
    private static partial Regex HeadingClosingSequencePattern();

    /// <summary>Regular expression that matches an inline link and captures its label.</summary>
    [GeneratedRegex(@"\[(?<label>[^\]]*)\]\([^)]*\)")]
    private static partial Regex InlineLinkPattern();

    /// <summary>Regular expression that matches a raw HTML tag that is not backslash-escaped.</summary>
    [GeneratedRegex(@"(?<!\\)<[^<>]*>")]
    private static partial Regex HtmlTagPattern();

    /// <summary>
    ///     Regular expression that matches an explicit anchor element (<c>&lt;a id="..."&gt;</c> or
    ///     <c>&lt;a name="..."&gt;</c>) and captures its id.
    /// </summary>
    [GeneratedRegex(@"<a\s+(?:id|name)=""(?<id>[^""]*)""")]
    private static partial Regex ExplicitAnchorPattern();

    /// <summary>
    ///     Runs self-validation tests and optionally writes results to a file.
    /// </summary>
    /// <param name="context">The context containing command-line arguments and program state.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is null.</exception>
    /// <remarks>
    ///     If any self-test fails, <c>context.WriteError</c> is called for each failure, which sets
    ///     <c>context.ExitCode</c> to 1 as a side-effect. If a results file is requested and its
    ///     extension is unsupported, <c>context.WriteError</c> is also called, resulting in a
    ///     non-zero exit code.
    /// </remarks>
    public static void Run(Context context)
    {
        // Validate input
        ArgumentNullException.ThrowIfNull(context);

        // Print validation header with system information
        PrintValidationHeader(context);

        // Create test results collection
        var testResults = new DemaConsulting.TestResults.TestResults
        {
            Name = "ApiMark Tool Self-Validation"
        };

        // Run core functionality tests
        RunTest(context, testResults, "ApiMark_VersionDisplay", VersionDisplayTest);
        RunTest(context, testResults, "ApiMark_HelpDisplay", HelpDisplayTest);

        // Run functional generator tests
        RunTest(context, testResults, "ApiMark_DotNetGeneration", DotNetGenerationTest);
        RunTest(context, testResults, "ApiMark_GradualDisclosureOutput", GradualDisclosureOutputTest);
        RunTest(context, testResults, "ApiMark_CppGeneration", CppGenerationTest, CppSkipReason);
        RunTest(context, testResults, "ApiMark_VhdlGeneration", VhdlGenerationTest);

        // Run documentation-coverage enforcement tests
        RunTest(context, testResults, "ApiMark_DotNetEnforceDocs", DotNetEnforceDocsTest);
        RunTest(context, testResults, "ApiMark_CppEnforceDocs", CppEnforceDocsTest, CppSkipReason);
        RunTest(context, testResults, "ApiMark_VhdlEnforceDocs", VhdlEnforceDocsTest);

        // Calculate totals
        var totalTests = testResults.Results.Count;
        var passedTests = testResults.Results.Count(t => t.Outcome == DemaConsulting.TestResults.TestOutcome.Passed);
        var failedTests = testResults.Results.Count(t => t.Outcome == DemaConsulting.TestResults.TestOutcome.Failed);
        // DemaConsulting.TestResults.TestOutcome has no dedicated "Skipped" value; NotExecuted is
        // used to represent tests that were intentionally skipped (e.g. clang unavailable) rather
        // than failed. NotExecuted is never counted toward failedTests or the exit code.
        var skippedTests = testResults.Results.Count(t => t.Outcome == DemaConsulting.TestResults.TestOutcome.NotExecuted);

        // Print summary
        context.WriteLine("");
        context.WriteLine($"Total Tests: {totalTests}");
        context.WriteLine($"Passed: {passedTests}");
        context.WriteLine($"Skipped: {skippedTests}");
        if (failedTests > 0)
        {
            context.WriteError($"Failed: {failedTests}");
        }
        else
        {
            context.WriteLine($"Failed: {failedTests}");
        }

        // Write results file if requested
        if (context.ResultsFile != null)
        {
            WriteResultsFile(context, testResults);
        }
    }

    /// <summary>
    ///     Minimum width of the name column of the validation information table.
    /// </summary>
    private const int MinimumNameWidth = 19;

    /// <summary>
    ///     Minimum width of the value column of the validation information table.
    /// </summary>
    /// <remarks>
    ///     Typical values fit in 50 characters; a longer value (for example a long Linux OS
    ///     description) widens the whole column so every row of the table keeps the same width.
    /// </remarks>
    private const int MinimumValueWidth = 50;

    /// <summary>
    ///     Prints the validation header with system information.
    /// </summary>
    /// <param name="context">The context for output.</param>
    private static void PrintValidationHeader(Context context)
    {
        var heading = new string('#', context.HeadingDepth);
        context.WriteLine($"{heading} ApiMark Tool");
        context.WriteLine("");

        // Collect the rows first so both columns can be as wide as their longest entry
        (string Name, string Value)[] rows =
        [
            ("Tool Version", Program.Version),
            ("Machine Name", Environment.MachineName),
            ("OS Version", RuntimeInformation.OSDescription),
            ("DotNet Runtime", RuntimeInformation.FrameworkDescription),
            ("Time Stamp", $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC")
        ];
        var nameWidth = Math.Max(MinimumNameWidth, rows.Max(row => row.Name.Length));
        var valueWidth = Math.Max(MinimumValueWidth, rows.Max(row => row.Value.Length));

        // Write the header, the separator, and every row with the same column widths
        context.WriteLine($"| {"Information".PadRight(nameWidth)} | {"Value".PadRight(valueWidth)} |");
        context.WriteLine($"| :{new string('-', nameWidth - 1)} | :{new string('-', valueWidth - 1)} |");
        foreach (var (name, value) in rows)
        {
            context.WriteLine($"| {name.PadRight(nameWidth)} | {value.PadRight(valueWidth)} |");
        }

        context.WriteLine("");
    }

    /// <summary>
    ///     Runs one self-test, prints its outcome, and records it in the test results.
    /// </summary>
    /// <param name="context">The context for output.</param>
    /// <param name="testResults">The test results collection to append the result to.</param>
    /// <param name="testName">The name of the test.</param>
    /// <param name="test">The test body; returns <see langword="null"/> on success or a failure message.</param>
    /// <param name="skipReason">
    ///     Optional pre-check; returns <see langword="null"/> when the test can run or the reason it is
    ///     skipped. A skipped test is recorded as <c>NotExecuted</c> and reported with
    ///     <c>context.WriteLine</c>, so it never affects the exit code.
    /// </param>
    private static void RunTest(
        Context context,
        DemaConsulting.TestResults.TestResults testResults,
        string testName,
        Func<string?> test,
        Func<string?>? skipReason = null)
    {
        var startTime = DateTime.UtcNow;
        var result = CreateTestResult(testName);

        try
        {
            var skip = skipReason?.Invoke();
            var failure = skip == null ? test() : null;
            if (skip != null)
            {
                result.Outcome = DemaConsulting.TestResults.TestOutcome.NotExecuted;
                context.WriteLine($"⊘ {testName} - Skipped: {skip}");
            }
            else if (failure == null)
            {
                result.Outcome = DemaConsulting.TestResults.TestOutcome.Passed;
                context.WriteLine($"✓ {testName} - Passed");
            }
            else
            {
                result.Outcome = DemaConsulting.TestResults.TestOutcome.Failed;
                result.ErrorMessage = failure;
                context.WriteError($"✗ {testName} - Failed: {failure}");
            }
        }
        // Generic catch is justified here as this is a test framework — any exception should be
        // recorded as a test failure to ensure robust test execution and reporting.
        catch (Exception ex)
        {
            result.Outcome = DemaConsulting.TestResults.TestOutcome.Failed;
            result.ErrorMessage = $"Exception: {ex.Message}";
            context.WriteError($"✗ {testName} - Failed: {ex.Message}");
        }

        result.Duration = DateTime.UtcNow - startTime;
        testResults.Results.Add(result);
    }

    /// <summary>
    ///     Checks that <c>--version</c> prints exactly the tool version and exits with code 0.
    /// </summary>
    /// <returns><see langword="null"/> on success; otherwise the failure message.</returns>
    private static string? VersionDisplayTest()
    {
        using var workspace = new TemporaryDirectory();
        var run = RunApiMark(workspace, "--version");
        return CheckExitCode(run, 0)
               ?? (run.Log.Trim() == Program.Version ? null : $"Expected version '{Program.Version}' but got '{run.Log.Trim()}'");
    }

    /// <summary>
    ///     Checks that <c>--help</c> prints the usage, the global options, and every language
    ///     subcommand with a pointer to its help topic, and exits with code 0.
    /// </summary>
    /// <returns><see langword="null"/> on success; otherwise the failure message.</returns>
    private static string? HelpDisplayTest()
    {
        using var workspace = new TemporaryDirectory();
        var run = RunApiMark(workspace, "--help");
        return CheckExitCode(run, 0)
               ?? CheckContains(
                   "help output",
                   run.Log,
                   "Usage: apimark [OPTIONS] [LANGUAGE [LANGUAGE-OPTIONS]]",
                   "Options:",
                   "--validate",
                   "--output DIR",
                   "apimark help dotnet",
                   "apimark help cpp",
                   "apimark help vhdl");
    }

    /// <summary>
    ///     Runs the tool in-process with the given arguments, capturing its output in a log file in
    ///     <paramref name="workspace"/>.
    /// </summary>
    /// <param name="workspace">The temporary directory of the calling test.</param>
    /// <param name="args">The command-line arguments; never includes <c>--validate</c>, to avoid recursion.</param>
    /// <returns>The exit code and the captured output of the run.</returns>
    private static ApiMarkRun RunApiMark(TemporaryDirectory workspace, params string[] args)
    {
        var logFile = Path.Join(workspace.DirectoryPath, $"run-{Guid.NewGuid():N}.log");

        // Dispose the run context before reading the log so the log file is flushed and closed
        // (an open log file cannot be read or deleted on Windows)
        int exitCode;
        using (var runContext = Context.Create(["--silent", "--log", logFile, .. args]))
        {
            Program.Run(runContext);
            exitCode = runContext.ExitCode;
        }

        var log = File.ReadAllText(logFile);
        File.Delete(logFile);
        return new ApiMarkRun(exitCode, log);
    }

    /// <summary>
    ///     Compares the exit code of a run with the expected one.
    /// </summary>
    /// <param name="run">The run to check.</param>
    /// <param name="expected">The expected exit code.</param>
    /// <returns><see langword="null"/> when they match; otherwise the failure message.</returns>
    private static string? CheckExitCode(ApiMarkRun run, int expected) =>
        run.ExitCode == expected
            ? null
            : $"Expected exit code {expected} but got {run.ExitCode}: {run.Log.Trim()}";

    /// <summary>
    ///     Checks that a text contains every expected fragment.
    /// </summary>
    /// <param name="what">A description of the text, used in the failure message.</param>
    /// <param name="text">The text to check.</param>
    /// <param name="expected">The fragments the text must contain.</param>
    /// <returns><see langword="null"/> when all are present; otherwise a message naming the first missing one.</returns>
    private static string? CheckContains(string what, string text, params string[] expected)
    {
        var normalized = text.ReplaceLineEndings("\n");
        var missing = expected.FirstOrDefault(e => !normalized.Contains(e, StringComparison.Ordinal));
        return missing == null ? null : $"Expected {what} to contain '{missing}'";
    }

    /// <summary>
    ///     Checks that a text contains none of the given fragments.
    /// </summary>
    /// <param name="what">A description of the text, used in the failure message.</param>
    /// <param name="text">The text to check.</param>
    /// <param name="unexpected">The fragments the text must not contain.</param>
    /// <returns><see langword="null"/> when none is present; otherwise a message naming the first one found.</returns>
    private static string? CheckDoesNotContain(string what, string text, params string[] unexpected)
    {
        var normalized = text.ReplaceLineEndings("\n");
        var found = unexpected.FirstOrDefault(u => normalized.Contains(u, StringComparison.Ordinal));
        return found == null ? null : $"Expected {what} not to contain '{found}'";
    }

    /// <summary>
    ///     Checks that a directory contains exactly the expected files.
    /// </summary>
    /// <param name="directory">The directory to check.</param>
    /// <param name="expected">The expected file paths, relative to <paramref name="directory"/>, using <c>/</c>.</param>
    /// <returns><see langword="null"/> when the file set matches; otherwise the failure message.</returns>
    /// <remarks>
    ///     The page lists (<see cref="OutputManifest.FileName"/>, or one named by a key) that a run
    ///     writes into the root of the output folder are not pages, so
    ///     <see cref="OutputManifest.IsPageListFile"/> leaves them out of the comparison; the checks
    ///     compare pages only.
    /// </remarks>
    private static string? CheckFiles(string directory, params string[] expected)
    {
        var actual = Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
                .Where(f => !OutputManifest.IsPageListFile(f))
                .Order(StringComparer.Ordinal)
                .ToList()
            : [];
        var sorted = expected.Order(StringComparer.Ordinal).ToList();
        return actual.SequenceEqual(sorted, StringComparer.Ordinal)
            ? null
            : $"Expected files [{string.Join(", ", sorted)}] but got [{string.Join(", ", actual)}]";
    }

    /// <summary>
    ///     Checks that no page under a directory repeats an anchor id, and that every relative Markdown
    ///     page link in every page resolves to an existing page under the directory and, when the link
    ///     has a <c>#fragment</c>, to an anchor of that page (see <see cref="ReadPageAnchors"/>).
    /// </summary>
    /// <param name="directory">The output directory to check.</param>
    /// <returns>
    ///     <see langword="null"/> when no page repeats an id and every link resolves; otherwise a
    ///     message naming the first page that repeats an id or the first broken link.
    /// </returns>
    /// <remarks>
    ///     A repeated id is reported even when no link targets it, because GitHub sends every link to
    ///     such an id to the first element that carries it, so a link to the second one would land on
    ///     the wrong section.
    /// </remarks>
    internal static string? CheckLinksResolve(string directory)
    {
        // Read the ids of every page first, so a page that repeats an id fails even if it is not linked
        var pages = Directory.GetFiles(directory, "*.md", SearchOption.AllDirectories).Select(Path.GetFullPath).ToList();
        var anchorsByPage = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            var ids = ReadPageAnchors(File.ReadLines(page));
            var repeated = ids.GroupBy(id => id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
            if (repeated != null)
            {
                return $"Page {Path.GetRelativePath(directory, page)} repeats anchor id '{repeated.Key}'";
            }

            anchorsByPage[page] = new HashSet<string>(ids, StringComparer.Ordinal);
        }

        // Then check that every link reaches an existing page and, with a fragment, an id of that page
        foreach (var page in pages)
        {
            foreach (Match match in MarkdownLinkPattern().Matches(File.ReadAllText(page)))
            {
                var path = match.Groups["path"].Success ? match.Groups["path"].Value : null;
                var anchor = match.Groups["anchor"].Success ? match.Groups["anchor"].Value : null;
                var target = path == null ? page : Path.GetFullPath(Path.Join(Path.GetDirectoryName(page), path));
                var link = match.Value[2..^1];
                if (!anchorsByPage.TryGetValue(target, out var anchors))
                {
                    return $"Broken link '{link}' in {Path.GetRelativePath(directory, page)}";
                }

                if (anchor != null && !anchors.Contains(anchor))
                {
                    return $"Broken anchor in link '{link}' in {Path.GetRelativePath(directory, page)}";
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Reads the anchor ids of a Markdown page in page order, as GitHub assigns them: the id of
    ///     every heading, numbered for repeated headings, and the id of every explicit
    ///     <c>&lt;a id&gt;</c> or <c>&lt;a name&gt;</c> anchor. Lines inside fenced code blocks are ignored.
    /// </summary>
    /// <param name="lines">The lines of the page.</param>
    /// <returns>Every id of the page in page order; an id appears twice when the page repeats it.</returns>
    /// <remarks>
    ///     <para>
    ///         A heading's id is the slug (<see cref="BuildHeadingAnchor"/>) of its rendered text (see
    ///         <see cref="RenderHeadingText"/>). The first heading with a slug keeps it and every repeat
    ///         gets <c>-1</c>, <c>-2</c>, and so on, skipping ids already taken by earlier headings, as
    ///         GitHub numbers them (<see cref="NumberAnchor"/>): <c># A</c>, <c>## A</c>,
    ///         <c>## A-1</c>, <c>## A</c> give <c>a</c>, <c>a-1</c>, <c>a-1-1</c>, <c>a-2</c>.
    ///     </para>
    ///     <para>
    ///         GitHub numbers headings only, so an explicit anchor adds its literal id and takes no part
    ///         in the numbering; an explicit id equal to a heading id or to another explicit id is
    ///         therefore listed twice, which <see cref="CheckLinksResolve"/> reports. The ids are
    ///         computed independently of the emitters, so a defect in their anchor generation is
    ///         detected instead of reproduced.
    ///     </para>
    /// </remarks>
    internal static IReadOnlyList<string> ReadPageAnchors(IEnumerable<string> lines)
    {
        var ids = new List<string>();
        var headingCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var inFence = false;
        foreach (var line in lines)
        {
            // A fence line toggles the code block; nothing inside a code block is a heading or an anchor
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
            }
            else if (!inFence)
            {
                ids.AddRange(ReadLineAnchors(line, headingCounts));
            }
        }

        return ids;
    }

    /// <summary>
    ///     Reads the anchor ids that one line outside a code block contributes: the numbered id of the
    ///     line's heading, if it is one, followed by the ids of its explicit anchors.
    /// </summary>
    /// <param name="line">The line, outside any fenced code block.</param>
    /// <param name="headingCounts">The page's heading numbering table (see <see cref="NumberAnchor"/>); updated.</param>
    /// <returns>The ids of the line in order.</returns>
    /// <remarks>Split out of <see cref="ReadPageAnchors"/> so each method has one concern.</remarks>
    private static IEnumerable<string> ReadLineAnchors(string line, Dictionary<string, int> headingCounts)
    {
        var heading = HeadingPattern().Match(line);
        string[] headingIds = heading.Success
            ? [NumberAnchor(headingCounts, BuildHeadingAnchor(RenderHeadingText(heading.Groups["text"].Value)))]
            : [];
        return headingIds.Concat(ExplicitAnchorPattern().Matches(line).Select(match => match.Groups["id"].Value));
    }

    /// <summary>
    ///     Approximates the rendered text of an ATX heading, from which GitHub builds the heading's id:
    ///     the optional closing <c>#</c> sequence is removed, each inline link is replaced by its label,
    ///     raw HTML tags are removed, and the spaces and tabs left at either end are stripped.
    /// </summary>
    /// <param name="headingText">The heading text after the opening <c>#</c> sequence.</param>
    /// <returns>The text whose slug is the heading's id.</returns>
    /// <remarks>
    ///     Backslash escapes and code span backticks need no handling, because the slug drops the
    ///     backslash and the backtick. Emphasis delimiters are not removed: the emitters escape every
    ///     <c>*</c> and every <c>_</c> that could form emphasis, so their headings contain none.
    /// </remarks>
    private static string RenderHeadingText(string headingText)
    {
        var text = HeadingClosingSequencePattern().Replace(headingText, string.Empty);
        text = InlineLinkPattern().Replace(text, "${label}");
        return HtmlTagPattern().Replace(text, string.Empty).Trim(' ', '\t');
    }

    /// <summary>
    ///     Returns the id GitHub gives a heading with slug <paramref name="slug"/> at this point of the
    ///     page, and records it: the slug the first time, then <c>{slug}-1</c>, <c>{slug}-2</c>, and so
    ///     on, skipping every id already taken by an earlier heading.
    /// </summary>
    /// <param name="headingCounts">
    ///     The page's heading numbering table: every id taken, each slug mapped to the number of repeats
    ///     numbered from it so far. Updated.
    /// </param>
    /// <param name="slug">The heading's slug.</param>
    /// <returns>The heading's id.</returns>
    /// <remarks>Implements the numbering of GitHub's heading slugger, independently of the emitters.</remarks>
    private static string NumberAnchor(Dictionary<string, int> headingCounts, string slug)
    {
        var id = slug;
        while (headingCounts.ContainsKey(id))
        {
            headingCounts[slug]++;
            id = $"{slug}-{headingCounts[slug]}";
        }

        headingCounts[id] = 0;
        return id;
    }

    /// <summary>
    ///     Builds the GitHub-style anchor slug of a heading with the rules the emitters use: lowercase,
    ///     every character other than letters, digits, spaces, hyphens, and underscores removed (including
    ///     Markdown backslash escapes), and spaces replaced by hyphens.
    /// </summary>
    /// <remarks>
    ///     Implemented independently of the emitters (rather than calling them) so that a defect in the
    ///     emitters' anchor generation is detected instead of reproduced.
    /// </remarks>
    /// <param name="heading">The heading text as written to the page.</param>
    /// <returns>The anchor slug without the leading <c>#</c>.</returns>
    private static string BuildHeadingAnchor(string heading) =>
        string.Concat(heading.ToLowerInvariant()
            .Where(c => c == ' ' || char.IsLetterOrDigit(c) || c is '-' or '_')
            .Select(c => c == ' ' ? '-' : c));

    /// <summary>
    ///     Writes test results to a file in TRX or JUnit format.
    /// </summary>
    /// <param name="context">The context for output.</param>
    /// <param name="testResults">The test results to write.</param>
    private static void WriteResultsFile(Context context, DemaConsulting.TestResults.TestResults testResults)
    {
        if (context.ResultsFile == null)
        {
            return;
        }

        try
        {
            var extension = Path.GetExtension(context.ResultsFile).ToLowerInvariant();
            var content = extension switch
            {
                ".trx" => TrxSerializer.Serialize(testResults),
                ".xml" => JUnitSerializer.Serialize(testResults),
                _ => null,
            };

            if (content is null)
            {
                context.WriteError($"Error: Unsupported results file format '{extension}'. Use .trx or .xml extension.");
                return;
            }

            // Create the folder of the results file when it does not exist, then write the file
            var folder = Path.GetDirectoryName(Path.GetFullPath(context.ResultsFile));
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(context.ResultsFile, content);
            context.WriteLine($"Results written to {context.ResultsFile}");
        }
        // Generic catch is justified here as a top-level handler: folder-creation and file-write
        // failures (IOException, UnauthorizedAccessException, NotSupportedException, and
        // ArgumentException for a malformed path) are all reported as an error, not a crash
        catch (Exception ex)
        {
            context.WriteError($"Error: Failed to write results file: {ex.Message}");
        }
    }

    /// <summary>
    ///     Creates a new test result object with common properties.
    /// </summary>
    /// <param name="testName">The name of the test.</param>
    /// <returns>A new test result object.</returns>
    private static DemaConsulting.TestResults.TestResult CreateTestResult(string testName)
    {
        return new DemaConsulting.TestResults.TestResult
        {
            Name = testName,
            ClassName = "Validation",
            CodeBase = "ApiMark.Tool"
        };
    }

    /// <summary>
    ///     The outcome of one in-process run of the tool.
    /// </summary>
    /// <param name="ExitCode">The exit code of the run.</param>
    /// <param name="Log">Everything the run wrote to its output.</param>
    private sealed record ApiMarkRun(int ExitCode, string Log);

    /// <summary>
    ///     Represents a temporary directory that is automatically deleted when disposed.
    /// </summary>
    /// <remarks>
    ///     A thin wrapper over a FileScope <see cref="ScratchDirectory"/>: a unique folder under the system
    ///     temporary folder (readable only by its owner on Linux and macOS) that is deleted on disposal
    ///     without following links, so a link a test run leaves inside it never leads the cleanup
    ///     outside it. Disposal never throws.
    /// </remarks>
    private sealed class TemporaryDirectory : IDisposable
    {
        /// <summary>
        ///     The scratch folder this instance owns.
        /// </summary>
        private readonly ScratchDirectory _scratch;

        /// <summary>
        ///     Initializes a new instance of the <see cref="TemporaryDirectory"/> class.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the folder cannot be created.</exception>
        public TemporaryDirectory()
        {
            try
            {
                _scratch = ScratchDirectory.Create("apimark_validation_");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"Failed to create temporary directory: {ex.Message}", ex);
            }
        }

        /// <summary>
        ///     Gets the path to the temporary directory.
        /// </summary>
        public string DirectoryPath => _scratch.Path;

        /// <summary>
        ///     Gets the full path of a file or directory inside the temporary directory.
        /// </summary>
        /// <param name="relativePath">The path relative to the temporary directory.</param>
        /// <returns>The full path.</returns>
        public string PathOf(string relativePath) => _scratch.PathOf(relativePath);

        /// <summary>
        ///     Creates a subdirectory inside the temporary directory.
        /// </summary>
        /// <param name="relativePath">The path of the subdirectory relative to the temporary directory.</param>
        /// <returns>The full path of the created subdirectory.</returns>
        public string CreateSubdirectory(string relativePath) => _scratch.CreateFolder(relativePath);

        /// <summary>
        ///     Deletes the temporary directory and all its contents without following links; best effort.
        /// </summary>
        public void Dispose() => _scratch.Dispose();
    }
}
