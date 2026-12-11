using System.Globalization;
using System.Text.RegularExpressions;
using ApiMark.Tool.Cli;
using DemaConsulting.HelpCards.Catalog;
using DemaConsulting.HelpCards.Integration;
using DemaConsulting.HelpCards.Testing;
using Xunit;

namespace ApiMark.Tool.Tests.Cli;

/// <summary>
///     Unit tests for the HelpCommand class.
/// </summary>
public class HelpCommandTests
{
    /// <summary>
    ///     The widest line a printed help card may have.
    /// </summary>
    private const int MaxLineWidth = 120;

    /// <summary>
    ///     The terminal width at which the prose of every printed help card must fit.
    /// </summary>
    private const int TerminalWidth = 80;

    /// <summary>
    ///     The version the width test prints for the <c>{{version}}</c> token: a long prerelease version
    ///     with a commit hash, fixed so that the measured width does not depend on how the build stamps the
    ///     tool (a local build prints <c>0.0.0+hash</c>, a CI build <c>0.0.0-run.N+hash</c>).
    /// </summary>
    private const string RepresentativeVersion = "10.0.0-preview.123+0123456789abcdef0123456789abcdef01234567";

    /// <summary>
    ///     Test that the help verb alone prints the topic index and exits with code 0.
    /// </summary>
    [Fact]
    public void HelpCommand_TryRun_HelpVerb_PrintsTopicIndexAndReturnsZero()
    {
        // Arrange: a help command that writes to memory
        using var output = new StringWriter();
        using var error = new StringWriter();
        var command = HelpCommand.Create(output, error);

        // Act: run the help verb
        var answered = command.TryRun(["help"], out var exitCode);

        // Assert: the command answered, succeeded, and printed the topic heading and a row (topic id, two or more spaces, description) for every root topic
        Assert.True(answered);
        Assert.Equal(0, exitCode);
        Assert.Matches($@"(?m)^Help topics \({Regex.Escape(HelpCommand.ToolName)} help <topic>\):", output.ToString());
        foreach (var topic in HelpCommand.RootCardIds)
        {
            Assert.Matches($@"(?m)^[ \t]*{Regex.Escape(topic)}[ \t]{{2,}}\S", output.ToString());
        }
    }

    /// <summary>
    ///     Test that the shipped catalog passes validation with warnings treated as errors; the
    ///     validation covers the expected topics, the purpose tags, and the command examples.
    /// </summary>
    [Fact]
    public void HelpCommand_CreateOptions_ShippedCatalog_PassesValidation()
    {
        // Arrange: validate exactly the composition the tool ships, with warnings as errors
        var configuration = HelpCommand.CreateOptions().GetCatalogConfiguration();
        var options = new HelpValidationOptions { WarningsAreErrors = true };

        // Act: validate the catalog; the validator throws an exception that lists every defect
        var exception = Record.Exception(() => HelpCardValidator.AssertValid(configuration, options));

        // Assert: no defect was found
        Assert.Null(exception);
    }

    /// <summary>
    ///     Test that the topic of every language that honors <c>--enforce-docs</c> lists the option.
    /// </summary>
    /// <param name="topic">The language help topic.</param>
    [Theory]
    [InlineData("dotnet")]
    [InlineData("cpp")]
    [InlineData("vhdl")]
    public void HelpCommand_TryRun_LanguageTopic_ListsEnforceDocsOption(string topic)
    {
        // Arrange: a help command that writes to memory
        using var output = new StringWriter();
        using var error = new StringWriter();
        var command = HelpCommand.Create(output, error);

        // Act: print the language topic
        var answered = command.TryRun(["help", topic], out var exitCode);

        // Assert: the topic was answered and --enforce-docs is an entry of its Options list, not only a mention
        // in prose or a link
        Assert.True(answered);
        Assert.Equal(0, exitCode);
        Assert.Contains("--enforce-docs", ParseOptionEntries(output.ToString()));
    }

    /// <summary>
    ///     Parses the entries of the Options list of a printed language topic. The list starts after the
    ///     "## Options" heading; an entry is a line that begins with "- " followed by the option name, indented
    ///     lines continue the previous entry, and the list ends at the first line of prose after it.
    /// </summary>
    /// <param name="output">The text printed for the language topic.</param>
    /// <returns>The option name of each entry, in listed order.</returns>
    private static IReadOnlyList<string> ParseOptionEntries(string output)
    {
        var options = new List<string>();
        var inSection = false;
        foreach (var line in output.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (!inSection)
            {
                inSection = line.TrimStart('>', ' ').StartsWith("## Options", StringComparison.Ordinal);
                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || char.IsWhiteSpace(line[0]))
            {
                continue;
            }

            var match = Regex.Match(line, @"^- (-{1,2}[\w-]+)");
            if (!match.Success)
            {
                break;
            }

            options.Add(match.Groups[1].Value);
        }

        return options;
    }

    /// <summary>
    ///     Test that every card prints in lines no wider than the maximum line width.
    /// </summary>
    [Fact]
    public void HelpCommand_TryRun_EveryCard_FitsMaximumLineWidth()
    {
        // Arrange: the cards the tool ships
        var catalog = HelpCatalog.Create(HelpCommand.CreateOptions().GetCatalogConfiguration());

        // Act: print every card with the shipped options but a fixed version, with its links and tokens
        // expanded, and measure its widest line
        var widths = catalog.Cards.Select(card =>
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var shipped = HelpCommand.CreateOptions(output, error);
            var cli = HelpCli.Create(new HelpCliOptions
            {
                ToolName = shipped.ToolName,
                Version = RepresentativeVersion,
                ConfigureCatalog = shipped.ConfigureCatalog,
                CommandTemplate = shipped.CommandTemplate,
                DefaultWidth = shipped.DefaultWidth,
                Output = output,
                Error = error
            });
            var answered = cli.TryRun(["help", card.Id], out var exitCode);
            return (card.Id, Answered: answered, ExitCode: exitCode, Width: output.ToString().Split('\n').Max(line => line.TrimEnd('\r').Length));
        }).ToList();

        // Assert: every card was answered with exit code 0, and none has a line wider than the maximum
        Assert.NotEmpty(widths);
        Assert.All(widths, width =>
        {
            Assert.True(width.Answered, $"Card '{width.Id}' was not answered.");
            Assert.Equal(0, width.ExitCode);
            Assert.True(
                width.Width <= MaxLineWidth,
                $"Card '{width.Id}' has a line of {width.Width} characters; the maximum is {MaxLineWidth}.");
        });
    }

    /// <summary>
    ///     Test that every card printed at the terminal width of 80 columns has no prose line wider than 80
    ///     columns; lines inside fenced code blocks keep their breaks and are left to the 120-column test.
    /// </summary>
    [Fact]
    public void HelpCommand_TryRun_EveryCardAtTerminalWidth_ProseFitsTerminalWidth()
    {
        // Arrange: the cards the tool ships
        var catalog = HelpCatalog.Create(HelpCommand.CreateOptions().GetCatalogConfiguration());

        // Act: print every card in text format at the terminal width with a fixed version, and collect
        // the lines outside fenced code blocks that are wider than the terminal
        var results = catalog.Cards.Select(card =>
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var shipped = HelpCommand.CreateOptions(output, error);
            var cli = HelpCli.Create(new HelpCliOptions
            {
                ToolName = shipped.ToolName,
                Version = RepresentativeVersion,
                ConfigureCatalog = shipped.ConfigureCatalog,
                CommandTemplate = shipped.CommandTemplate,
                DefaultWidth = shipped.DefaultWidth,
                Output = output,
                Error = error
            });
            var answered = cli.TryRun(
                ["help", card.Id, "--width", TerminalWidth.ToString(CultureInfo.InvariantCulture)],
                out var exitCode);
            return (card.Id, Answered: answered, ExitCode: exitCode, WideLines: FindWideProseLines(output.ToString()));
        }).ToList();

        // Assert: every card was answered with exit code 0, and none has a prose line wider than the terminal
        Assert.NotEmpty(results);
        Assert.All(results, result =>
        {
            Assert.True(result.Answered, $"Card '{result.Id}' was not answered.");
            Assert.Equal(0, result.ExitCode);
            Assert.True(
                result.WideLines.Count == 0,
                $"Card '{result.Id}' has prose lines wider than {TerminalWidth} columns:\n"
                + string.Join("\n", result.WideLines));
        });
    }

    /// <summary>
    ///     Finds the lines of printed help text that are outside fenced code blocks and wider than the
    ///     terminal width.
    /// </summary>
    /// <param name="text">The printed help text.</param>
    /// <returns>The wide prose lines, in order.</returns>
    private static List<string> FindWideProseLines(string text)
    {
        var wideLines = new List<string>();
        var inFence = false;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (!inFence && line.Length > TerminalWidth)
            {
                wideLines.Add(line);
            }
        }

        return wideLines;
    }
}
