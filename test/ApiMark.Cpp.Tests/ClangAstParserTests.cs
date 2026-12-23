// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore mklink nmklink

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Integration-flavored unit tests for <see cref="ClangAstParser"/> that require clang to be available.</summary>
/// <remarks>
///     Shares the <c>"ClangEnvironment"</c> xUnit collection (see <see cref="ClangEnvironmentCollection"/>)
///     with <see cref="CppGeneratorTests"/> so that tests here which mutate the process-wide
///     <c>APIMARK_CLANG_TIMEOUT_MS</c> environment variable cannot race against that class's
///     real clang invocations.
/// </remarks>
[Collection("ClangEnvironment")]
public partial class ClangAstParserTests
{
    /// <summary>Matches the PID reported in a timeout exception message.</summary>
    [GeneratedRegex(@"PID: (\d+)")]
    private static partial Regex PidPattern();

    /// <summary>Checks whether clang is available on the current system by attempting to run "clang --version".</summary>
    /// <returns><see langword="true"/> when clang is discoverable; <see langword="false"/> otherwise.</returns>
    private static bool IsClangAvailable()
    {
        try
        {
            var envPath = Environment.GetEnvironmentVariable("APIMARK_CLANG_PATH");
            var clang = !string.IsNullOrEmpty(envPath) ? envPath : "clang";
            var psi = new ProcessStartInfo(clang, "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(psi);
            if (process == null)
            {
                return false;
            }

            if (!process.WaitForExit(5000))
            {
                // Timeout — kill the process tree and treat as unavailable
                process.Kill(entireProcessTree: true);
                return false;
            }
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Builds <see cref="CppGeneratorOptions"/> pointing at the fixture include directory.</summary>
    private static CppGeneratorOptions BuildOptions() => new()
    {
        LibraryName = "Fixtures",
        PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
    };

    /// <summary>The clang argument that selects an ARM target, under which the ARM fixture header parses.</summary>
    internal const string ArmTargetArgument = "--target=arm-none-eabi";

    /// <summary>
    ///     The clang argument that selects an x86-64 target, under which the ARM fixture header fails.
    ///     Tests pass it explicitly rather than relying on clang's default target, which is ARM on
    ///     some hosts (for example Apple silicon).
    /// </summary>
    internal const string X86TargetArgument = "--target=x86_64-unknown-linux-gnu";

    /// <summary>Checks whether clang is available and can target ARM.</summary>
    /// <returns><see langword="true"/> when clang runs and lists an <c>arm</c> target.</returns>
    internal static bool IsArmTargetAvailable() => IsTargetAvailable("arm");

    /// <summary>Checks whether clang is available and can target x86-64.</summary>
    /// <returns><see langword="true"/> when clang runs and lists an <c>x86-64</c> target.</returns>
    internal static bool IsX86TargetAvailable() => IsTargetAvailable("x86-64");

    /// <summary>
    ///     Checks whether clang is available and can target the given architecture, by running
    ///     <c>clang --print-targets</c> (clang from <c>APIMARK_CLANG_PATH</c>, else from the PATH).
    /// </summary>
    /// <remarks>
    ///     Some clang builds omit back ends; tests that parse target-specific headers skip there
    ///     instead of failing.
    /// </remarks>
    /// <param name="target">The target name as listed by <c>clang --print-targets</c>.</param>
    /// <returns><see langword="true"/> when clang runs and lists <paramref name="target"/>.</returns>
    private static bool IsTargetAvailable(string target)
    {
        try
        {
            var envPath = Environment.GetEnvironmentVariable("APIMARK_CLANG_PATH");
            var clang = !string.IsNullOrEmpty(envPath) ? envPath : "clang";
            var psi = new ProcessStartInfo(clang, "--print-targets")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(psi);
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

    /// <summary>Builds <see cref="CppGeneratorOptions"/> for the ARM fixture root with the given extra clang arguments.</summary>
    /// <param name="clangArgs">The additional compiler arguments.</param>
    /// <returns>The options.</returns>
    private static CppGeneratorOptions BuildArmOptions(params string[] clangArgs) => new()
    {
        LibraryName = "Arm",
        PublicIncludeRoots = [FixturePaths.GetArmFixtureIncludeDir()],
        AdditionalCompilerArguments = clangArgs,
    };

    /// <summary>
    ///     Validates that an additional <c>--target=arm-none-eabi</c> argument reaches clang, so a
    ///     header calling an ARM builtin parses without errors and its function is returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TargetClangArgument_ParsesTargetSpecificHeader()
    {
        // Skip when clang, or its ARM target, is not available
        if (!IsArmTargetAvailable())
        {
            Assert.Skip("clang with an ARM target is not available on this system.");
        }

        // Arrange
        var header = Path.Join(FixturePaths.GetArmFixtureIncludeDir(), "fixtures", "Barrier.h");

        // Act
        var result = ClangAstParser.Parse([header], BuildArmOptions(ArmTargetArgument));

        // Assert: no errors, and the free function is parsed
        Assert.Empty(result.Errors);
        var fixturesNs = result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
        Assert.Contains(fixturesNs.FreeFunctions, f => f.Name == "barrier");
    }

    /// <summary>
    ///     Validates that an additional <c>--target=x86_64-unknown-linux-gnu</c> argument reaches
    ///     clang, so the same header fails with clang's error about the ARM builtin — proving the
    ///     target argument decides whether it parses, independent of clang's default target.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_X86TargetClangArgument_ReportsBuiltinError()
    {
        // Skip when clang, or its x86-64 target, is not available
        if (!IsX86TargetAvailable())
        {
            Assert.Skip("clang with an x86-64 target is not available on this system.");
        }

        // Arrange
        var header = Path.Join(FixturePaths.GetArmFixtureIncludeDir(), "fixtures", "Barrier.h");

        // Act
        var result = ClangAstParser.Parse([header], BuildArmOptions(X86TargetArgument));

        // Assert: clang reports the undeclared ARM builtin
        Assert.Contains(result.Errors, e => e.Contains("__builtin_arm_dsb", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that additional arguments come after the tool's own arguments, so an extra
    ///     <c>-std=c++20</c> overrides the default C++17 standard and concepts parse.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_StandardClangArgument_OverridesCppStandard()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: the default CppStandard (c++17) rejects concepts; the extra argument selects C++20
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures20",
            PublicIncludeRoots = [FixturePaths.GetCpp20FixtureIncludeDir()],
            AdditionalCompilerArguments = ["-std=c++20"],
        };
        var header = Path.Join(FixturePaths.GetCpp20FixtureNamespaceDir(), "ConceptFixtures.h");

        // Act
        var result = ClangAstParser.Parse([header], options);

        // Assert
        Assert.Equal("c++17", options.CppStandard);
        Assert.Empty(result.Errors);
        Assert.Contains(result.Namespaces.Single(ns => ns.QualifiedName == "fixtures").Concepts, c => c.Name == "Hashable");
    }

    /// <summary>Parses an inline header containing emphasis comments and returns the free-function docs by name.</summary>
    /// <param name="headerText">The header source.</param>
    /// <returns>A map from free function name to its documentation comment.</returns>
    private static Dictionary<string, CppDocComment?> ParseEmphasisHeader(string headerText) =>
        ParseInlineHeader(headerText).Namespaces
            .SelectMany(ns => ns.FreeFunctions)
            .ToDictionary(f => f.Name, f => f.Doc);

    /// <summary>Parses an inline header written to a temporary include root and returns the parse result.</summary>
    /// <param name="headerText">The header source.</param>
    /// <returns>The compilation result of the header.</returns>
    private static CppCompilationResult ParseInlineHeader(string headerText) => ParseInlineHeader(headerText, null);

    /// <summary>Parses an inline header written to a temporary include root with a language standard and returns the parse result.</summary>
    /// <param name="headerText">The header source.</param>
    /// <param name="cppStandard">The language standard, such as <c>c++2b</c>, or <see langword="null"/> for the default.</param>
    /// <returns>The compilation result of the header, including any errors clang reported.</returns>
    private static CppCompilationResult ParseInlineHeader(string headerText, string? cppStandard)
    {
        var dir = Path.Join(Path.GetTempPath(), $"apimark-emphasis-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var header = Path.Join(dir, "emphasis.h");
            File.WriteAllText(header, headerText);
            var options = new CppGeneratorOptions { LibraryName = "Emphasis", PublicIncludeRoots = [dir] };
            if (cppStandard != null)
            {
                options.CppStandard = cppStandard;
            }

            return ClangAstParser.Parse([header], options);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <c>@throws</c>, <c>@throw</c>, and <c>@exception</c> become exception entries named by the
    ///     exception type, in source order, whether clang gives the type as a command argument (recent versions)
    ///     or as the first word of the text (clang 18).
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ThrowsAndException_ReturnsExceptions()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Risky.
            /// @throws std::out_of_range When the index is out of range.
            /// @exception std::bad_alloc When memory runs out.
            /// @throw MyError
            void risky();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["risky"];
        Assert.NotNull(doc);
        Assert.Equal("Risky.", doc.Summary);
        Assert.Equal(
            [
                new CppParamDoc("std::out_of_range", "When the index is out of range."),
                new CppParamDoc("std::bad_alloc", "When memory runs out."),
                new CppParamDoc("MyError", string.Empty),
            ],
            doc.Exceptions);
    }

    /// <summary>
    ///     Validates that <c>@retval</c> becomes return-value entries named by the value and that <c>@see</c> and
    ///     <c>@sa</c> become see-also entries, in source order.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_RetvalAndSeeAlso_ReturnsStructuredEntries()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Opens a file.
            /// @return The status.
            /// @retval 0 Success.
            /// @retval -1 Failure.
            /// @see close_file
            /// @sa reopen_file, the user guide
            int open_file();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["open_file"];
        Assert.NotNull(doc);
        Assert.Equal("The status.", doc.Returns);
        Assert.Equal([new CppParamDoc("0", "Success."), new CppParamDoc("-1", "Failure.")], doc.ReturnValues);
        Assert.Equal(["close_file", "reopen_file, the user guide"], doc.SeeAlso);
    }

    /// <summary>
    ///     Validates that text clang splits into several text nodes within one source line (at <c>&lt;</c> and
    ///     <c>&amp;</c>) is joined as written (with HTML-significant characters escaped): in the summary, in a details list item (which
    ///     does not end the list), and in see-also references naming templates and operators.
    /// </summary>
    /// <remarks>
    ///     Regression test: a space was inserted between the split nodes (<c>std::vector &lt;int &gt;</c>,
    ///     <c>operator &lt; &lt;</c>), and in a list the node <c>&lt;int</c> was taken for a new line that ended the
    ///     list.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_SeeAlsoTemplateAndOperatorNames_KeepsTextAsWritten()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Converts x<int&y values.
            ///
            /// Items:
            /// - returns std::vector<int> items
            /// - second item
            ///
            /// After the list.
            /// @see std::vector<int>
            /// @sa operator<<, operator()
            /// @see ns::Widget::operator==(const Widget&) const
            void convert();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["convert"];
        Assert.NotNull(doc);
        Assert.Equal("Converts x\\<int\\&y values.", doc.Summary);
        Assert.Equal("Items:\n\n- returns std::vector\\<int\\> items\n- second item\n\nAfter the list.", doc.Details);
        Assert.Equal(
            ["std::vector\\<int\\>", "operator\\<\\<, operator()", "ns::Widget::operator==(const Widget&) const"],
            doc.SeeAlso);
    }

    /// <summary>
    ///     Validates that the admonition commands become labeled sections in source order, with their display
    ///     labels, and that <c>@remark</c> text is part of the details.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LabeledBlockCommands_ReturnsSectionsInSourceOrder()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Labeled.
            /// @warning W.
            /// @note N.
            /// @attention A.
            /// @pre P.
            /// @post Q.
            /// @invariant I.
            /// @deprecated D.
            /// @since S.
            /// @todo T.
            /// @bug B.
            /// @author Au.
            /// @version V.
            /// @date Da.
            /// @copyright C.
            /// @remark R.
            void labeled();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["labeled"];
        Assert.NotNull(doc);
        Assert.Equal(
            [
                new CppDocSection("Warning", "W."),
                new CppDocSection("Note", "N."),
                new CppDocSection("Attention", "A."),
                new CppDocSection("Precondition", "P."),
                new CppDocSection("Postcondition", "Q."),
                new CppDocSection("Invariant", "I."),
                new CppDocSection("Deprecated", "D."),
                new CppDocSection("Since", "S."),
                new CppDocSection("To do", "T."),
                new CppDocSection("Bug", "B."),
                new CppDocSection("Author", "Au."),
                new CppDocSection("Version", "V."),
                new CppDocSection("Date", "Da."),
                new CppDocSection("Copyright", "C."),
            ],
            doc.Sections);
        Assert.Equal("R.", doc.Details);
    }

    /// <summary>
    ///     Validates that a titled <c>@par</c> block becomes a section labeled with its title, whether clang gives
    ///     the title as a command argument or as the text on the command's line (clang 18), and that an untitled
    ///     <c>@par</c> block becomes a details paragraph.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ParTitle_ReturnsTitledSection()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Paragraphs.
            /// @par Thread safety
            /// Safe to call from any thread.
            /// @par
            /// Untitled block text.
            void paragraphs();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["paragraphs"];
        Assert.NotNull(doc);
        Assert.Equal([new CppDocSection("Thread safety", "Safe to call from any thread.")], doc.Sections);
        Assert.Equal("Untitled block text.", doc.Details);
    }

    /// <summary>
    ///     Validates that <see cref="ClangAstParser.TryGetSameLineTitle"/> reads a title on the <c>@par</c> line and
    ///     returns <see langword="false"/>, without throwing, for a node whose <c>inner</c>, paragraph, text, or
    ///     location is not of the JSON kind clang writes.
    /// </summary>
    [Fact]
    public void ClangAstParser_TryGetSameLineTitle_UnexpectedJsonKinds_ReturnsFalse()
    {
        // Arrange: a well-formed @par node, then the same node with each value of an unexpected kind
        const string valid = """
            {"kind":"BlockCommandComment","loc":{"offset":10,"tokLen":4},
             "inner":[{"kind":"ParagraphComment","inner":[{"kind":"TextComment","loc":{"offset":14},"text":" Safety"}]}]}
            """;
        string[] malformed =
        [
            "[]",
            """{"inner":{"kind":"ParagraphComment"}}""",
            """{"inner":["text"]}""",
            """{"inner":[{"inner":"text"}]}""",
            """{"inner":[{"inner":[42]}]}""",
            """
            {"loc":{"offset":"10","tokLen":4},
             "inner":[{"inner":[{"kind":"TextComment","loc":{"offset":14},"text":" Safety"}]}]}
            """,
            """
            {"loc":{"offset":10,"tokLen":4},
             "inner":[{"inner":[{"kind":"TextComment","loc":{"offset":14},"text":7}]}]}
            """,
        ];

        // Act
        using var validDocument = JsonDocument.Parse(valid);
        var found = ClangAstParser.TryGetSameLineTitle(validDocument.RootElement, out _, out var title);
        var malformedResults = malformed
            .Select(json =>
            {
                using var document = JsonDocument.Parse(json);
                return ClangAstParser.TryGetSameLineTitle(document.RootElement, out _, out _);
            })
            .ToList();

        // Assert
        Assert.True(found);
        Assert.Equal("Safety", title);
        Assert.All(malformedResults, Assert.False);
    }

    /// <summary>
    ///     Validates that every untagged paragraph after the summary becomes a details paragraph, with Markdown list
    ///     items on their own lines, joined in source order with the text of <c>@details</c>.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UntaggedParagraphsAfterBrief_BecomeDetailsWithLists()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief B.
            ///
            /// Intro:
            /// - item a
            /// - item b
            ///
            /// Second paragraph
            /// wrapped.
            /// @details Tagged details.
            void described();

            /// Plain summary.
            ///
            /// Plain details.
            void plain();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("B.", docs["described"]!.Summary);
        Assert.Equal(
            "Intro:\n\n- item a\n- item b\n\nSecond paragraph wrapped.\n\nTagged details.",
            docs["described"]!.Details);
        Assert.Equal("Plain summary.", docs["plain"]!.Summary);
        Assert.Equal("Plain details.", docs["plain"]!.Details);
    }

    /// <summary>
    ///     Validates that a plain paragraph written before <c>@brief</c> moves to the front of the details, so the
    ///     <c>@brief</c> text is the summary and no text is lost.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_PlainParagraphBeforeBrief_MovesToDetails()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// Plain first.
            /// @brief Real brief.
            /// @details More.
            void ordered();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("Real brief.", docs["ordered"]!.Summary);
        Assert.Equal("Plain first.\n\nMore.", docs["ordered"]!.Details);
    }

    /// <summary>
    ///     Validates that a formula (<c>\f$...\f$</c>, <c>\f[...\f]</c>) becomes a code span inside the text it is
    ///     written in, keeping the text after it, in a brief, a parameter description, and a details paragraph, and
    ///     at the start of a comment.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_InlineFormula_KeepsTextAfterFormula()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief A formula \f$x^2\f$ AFTER tail.
            /// @param x The value (\f$x > 0\f$), positive.
            ///
            /// Display \f[ a + b \f] done.
            void formula(int x);

            /// \f$y\f$ starts the summary.
            void leading();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["formula"];
        Assert.NotNull(doc);
        Assert.Equal("A formula `x^2` AFTER tail.", doc.Summary);
        Assert.Equal("The value (`x > 0`), positive.", Assert.Single(doc.Params).Description);
        Assert.Equal("Display `a + b` done.", doc.Details);
        Assert.Equal("`y` starts the summary.", docs["leading"]!.Summary);
    }

    /// <summary>
    ///     Validates that HTML <c>&lt;tt&gt;</c> and <c>&lt;code&gt;</c> render code spans and <c>&lt;a href&gt;</c>
    ///     a Markdown link (angle-bracketed when the target has parentheses), while an unclosed tag, a target that
    ///     cannot be a link destination, or a script target leaves the text as written.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_HtmlCodeAndLinkTags_RenderCodeSpansAndLinks()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief A <tt>TT</tt> and <code>a `b`</code> and <a href="http://x">LINK</a>.
            /// @details See <a href="https://e.com/f(1)">wiki</a>, <a href="bad url">plain</a>, <a href="http://y"></a>.
            void tags();

            /// @brief Open <code>never closed
            void unclosed();

            /// @brief A <a href="javascript:alert(1)">script</a> link.
            void scripted();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("A `TT` and `` a `b` `` and [LINK](http://x).", docs["tags"]!.Summary);
        Assert.Equal("See [wiki](<https://e.com/f(1)>), plain, [http://y](http://y).", docs["tags"]!.Details);
        Assert.Equal("Open never closed", docs["unclosed"]!.Summary);
        Assert.Equal("A script link.", docs["scripted"]!.Summary);
    }

    /// <summary>
    ///     Validates that <c>@ref target</c> renders the target as a code span with trailing punctuation outside it
    ///     and that <c>@ref target "label"</c> renders the label followed by the target as a code span.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_RefCommand_RendersCodeSpanAndLabel()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief See @ref other "the other function" and \ref widget.
            void referencing();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("See the other function (`other`) and `widget`.", docs["referencing"]!.Summary);
    }

    /// <summary>
    ///     Validates that <c>@c</c> and <c>@p</c> keep balanced parentheses and the <c>::</c> scope operator inside
    ///     the code span while sentence punctuation stays outside, and that code with a backtick uses a longer fence.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_InlineCodeWithParentheses_KeepsParenthesesInCodeSpan()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Calls @c f(), then @p g(x). Uses @c std:: and @c a`b.
            void calls();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("Calls `f()`, then `g(x)`. Uses `std::` and ``a`b``.", docs["calls"]!.Summary);
    }

    /// <summary>
    ///     Validates that the doc comment of a namespace in an owned header documents the namespace: the first
    ///     documented block wins, and an undocumented namespace has no doc.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_NamespaceDocComment_SetsNamespaceDoc()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief The library.
            namespace lib {
            /// @brief A function.
            void f();
            }

            /// @brief A later block.
            namespace lib {
            /// @brief Another function.
            void g();
            }

            namespace bare {
            /// @brief A function.
            void h();
            }
            """;

        // Act
        var result = ParseInlineHeader(header);

        // Assert
        Assert.Equal("The library.", result.Namespaces.Single(ns => ns.QualifiedName == "lib").Doc?.Summary);
        Assert.Null(result.Namespaces.Single(ns => ns.QualifiedName == "bare").Doc);
    }

    /// <summary>
    ///     Validates that the doc comment of a nested namespace definition (<c>namespace a::b</c>), which clang
    ///     attaches to both namespaces, documents the innermost namespace only.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_NestedNamespaceDefinitionDoc_AppliesToInnermostOnly()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief The inner namespace.
            namespace outer::inner {
            /// @brief A function.
            void f();
            }

            namespace outer {
            /// @brief A function.
            void g();
            }
            """;

        // Act
        var result = ParseInlineHeader(header);

        // Assert
        Assert.Equal("The inner namespace.", result.Namespaces.Single(ns => ns.QualifiedName == "outer::inner").Doc?.Summary);
        Assert.Null(result.Namespaces.Single(ns => ns.QualifiedName == "outer").Doc);
    }

    /// <summary>
    ///     Validates that a using-declaration that names a method or field of a class template base
    ///     (<c>using Base&lt;Derived&gt;::impl;</c>) takes the doc comment of the template's member, which clang
    ///     does not attach to the instantiated member.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UsingDeclarationOfClassTemplateBaseMember_TakesTemplateMemberDoc()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            template <typename D>
            struct Base {
                /// @brief Implements it.
                void impl() {}

                /// @brief Converts it.
                /// @tparam T The target.
                template <typename T>
                T as() const { return T(); }

                /// @brief The count.
                int count = 0;
            };

            /// @brief Derived.
            struct Derived : Base<Derived> {
                using Base<Derived>::impl;
                using Base<Derived>::as;
                using Base<Derived>::count;
            };
            }
            """;

        // Act
        var result = ParseInlineHeader(header);

        // Assert
        var derived = result.Namespaces.Single(ns => ns.QualifiedName == "lib").Classes.Single(c => c.Name == "Derived");
        Assert.Equal("Implements it.", derived.Members.Single(m => m.Name == "impl").Doc?.Summary);
        Assert.Equal("Converts it.", derived.Members.Single(m => m.Name == "as").Doc?.Summary);
        Assert.Equal("The count.", derived.Fields.Single(f => f.Name == "count").Doc?.Summary);
    }

    /// <summary>
    ///     Validates that the doc comment of an anonymous union or struct is added as a labeled section to each field
    ///     flattened out of it, while the fields keep their own summaries (a field without one keeps none).
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_AnonymousUnionDoc_AddsSectionToFlattenedFields()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            /// @brief Holds a value.
            struct Holder {
                /// @brief The storage.
                union {
                    /// @brief As an integer.
                    int i;
                    float f;
                };

                /// @brief A pair.
                struct {
                    /// @brief The first.
                    int a;
                };
            };
            }
            """;

        // Act
        var result = ParseInlineHeader(header);

        // Assert
        var holder = result.Namespaces.Single(ns => ns.QualifiedName == "lib").Classes.Single(c => c.Name == "Holder");
        var i = holder.Fields.Single(f => f.Name == "i");
        Assert.Equal("As an integer.", i.Doc?.Summary);
        Assert.Equal([new CppDocSection("Anonymous union", "The storage.")], i.Doc?.Sections);
        var f = holder.Fields.Single(f => f.Name == "f");
        Assert.Null(f.Doc?.Summary);
        Assert.Equal([new CppDocSection("Anonymous union", "The storage.")], f.Doc?.Sections);
        Assert.Equal([new CppDocSection("Anonymous struct", "A pair.")], holder.Fields.Single(f => f.Name == "a").Doc?.Sections);
    }

    /// <summary>Validates that Doxygen inline commands and HTML tags render as Markdown emphasis.</summary>
    [Fact]
    public void ClangAstParser_Parse_InlineEmphasis_RendersMarkdownEmphasis()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Does @b bold, then \em soft. and <b>html bold</b>, <i>html italic</i>
            /// @param value Uses @c code and @p value; <strong>strong</strong> <em>em</em>.
            /// @return A @a result.
            int Emphasized(int value);

            /// @brief Plain **raw** text.
            ///
            /// @details Details with <b>unclosed bold
            void Plain();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        var doc = docs["Emphasized"];
        Assert.NotNull(doc);
        Assert.Equal("Does **bold**, then *soft*. and **html bold**, *html italic*", doc.Summary);
        Assert.Equal("Uses `code` and `value`; **strong** *em*.", Assert.Single(doc.Params).Description);
        Assert.Equal("A *result*.", doc.Returns);
        var plain = docs["Plain"];
        Assert.NotNull(plain);
        Assert.Equal("Plain **raw** text.", plain.Summary);
        Assert.Equal("Details with unclosed bold", plain.Details);
    }

    /// <summary>Validates that nested same-family HTML emphasis tags match one-for-one.</summary>
    [Fact]
    public void ClangAstParser_Parse_NestedHtmlEmphasis_MatchesTagsOneForOne()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Nested <b><strong>x</strong></b> done.
            void Nested();

            /// @brief Outer <b>open <strong>inner</strong> never closed
            void Unterminated();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("Nested **x** done.", docs["Nested"]!.Summary);
        Assert.Equal("Outer open inner never closed", docs["Unterminated"]!.Summary);
    }

    /// <summary>Validates that Doxygen code blocks keep a <c>{.lang}</c> hint and default to cpp.</summary>
    [Fact]
    public void ClangAstParser_Parse_CodeBlockLanguage_HonorsHintAndDefaults()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Python hint.
            /// @code{.py}
            /// print(1)
            /// @endcode
            void WithHint();

            /// @brief Invalid hint.
            /// @code{.bad!lang}
            /// x
            /// @endcode
            void WithBadHint();

            /// @brief No hint.
            /// @code
            /// int a = 1;
            /// @endcode
            void NoHint();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal(new CppCodeExample("print(1)", "py"), Assert.Single(docs["WithHint"]!.Examples));
        Assert.Equal(new CppCodeExample("x", "cpp"), Assert.Single(docs["WithBadHint"]!.Examples));
        Assert.Equal(new CppCodeExample("int a = 1;", "cpp"), Assert.Single(docs["NoHint"]!.Examples));
    }

    /// <summary>Validates that every <c>@code</c> block of a comment is returned, in source order, each with its language.</summary>
    [Fact]
    public void ClangAstParser_Parse_MultipleCodeBlocks_ReturnsEachInOrder()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Two examples.
            /// @code
            /// int a = 1;
            /// @endcode
            /// Then in Python:
            /// @code{.py}
            /// a = 1
            /// @endcode
            void Two();
            """;

        // Act
        var doc = ParseEmphasisHeader(header)["Two"]!;

        // Assert
        Assert.Equal([new CppCodeExample("int a = 1;", "cpp"), new CppCodeExample("a = 1", "py")], doc.Examples);
        Assert.Equal("Then in Python:", doc.Details);
    }

    /// <summary>
    ///     Validates that an empty <c>@code</c>/<c>@endcode</c> block, also one with only a language hint, is kept as an
    ///     empty example, because the author wrote the block.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_EmptyCodeBlocks_KeptAsEmptyExamples()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Empty.
            /// @code
            /// @endcode
            void Empty();

            /// @brief Hint only.
            /// @code{.py}
            /// @endcode
            void HintOnly();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal(new CppCodeExample(string.Empty, "cpp"), Assert.Single(docs["Empty"]!.Examples));
        Assert.Equal(new CppCodeExample(string.Empty, "py"), Assert.Single(docs["HintOnly"]!.Examples));
    }

    /// <summary>
    ///     Validates that the direction written on <c>@param[in]</c>, <c>@param[out]</c>, and <c>@param[in,out]</c> is
    ///     returned, and that a plain <c>@param</c> has none.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ParamDirections_Returned()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Copies.
            /// @param[in] source The source.
            /// @param[out] target The target.
            /// @param[in,out] state The state.
            /// @param count The count.
            void Copy(const int *source, int *target, int *state, int count);
            """;

        // Act
        var parameters = ParseEmphasisHeader(header)["Copy"]!.Params;

        // Assert
        Assert.Equal(["in", "out", "in,out", null], parameters.Select(p => p.Direction));
    }

    /// <summary>
    ///     Validates that a <c>\link</c> command is shown as <c>text (`target`)</c> in the text it is written in, and
    ///     that the comment after it, which clang reads as part of the command, is kept as text.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LinkCommand_RendersTextAndTarget()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Uses \link Widget the widget\endlink for drawing.
            /// More text here.
            /// @param x The value.
            void Draw(int x);

            /** Summary.
             *  See \link Paint \endlink and more.
             *
             *  Second <paragraph>.
             */
            void Paint();

            /// @brief Unclosed \link Other the other
            /// Next line.
            void Unclosed();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("Uses the widget (`Widget`) for drawing. More text here.", docs["Draw"]!.Summary);
        Assert.Equal("@param x The value.", docs["Draw"]!.Details);
        Assert.Equal("Summary. See `Paint` and more.", docs["Paint"]!.Summary);
        Assert.Equal("Second \\<paragraph\\>.", docs["Paint"]!.Details);
        Assert.Equal("Unclosed the other (`Other`) Next line.", docs["Unclosed"]!.Summary);
        Assert.Null(docs["Unclosed"]!.Details);
    }

    /// <summary>
    ///     Validates that <see cref="ClangAstParser.EscapeProseText"/> escapes only <c>&lt;</c>, <c>&gt;</c>, and an
    ///     <c>&amp;</c> that could start an entity reference but does not, leaving Markdown and entity references as
    ///     written, and that <see cref="ClangAstParser.UnescapeMarkdown"/> reverses exactly those escapes.
    /// </summary>
    [Fact]
    public void ClangAstParser_EscapeProseText_HtmlSignificantOnly_Escaped()
    {
        // Act / Assert
        Assert.Equal("a \\< b && c \\> d", ClangAstParser.EscapeProseText("a < b && c > d"));
        Assert.Equal("x &amp; y &#169; &#x1F; \\&b & c", ClangAstParser.EscapeProseText("x &amp; y &#169; &#x1F; &b & c"));
        Assert.Equal("**b** [t](u) `c` _e_ | p \\*", ClangAstParser.EscapeProseText("**b** [t](u) `c` _e_ | p \\*"));
        Assert.Equal("std::vector<int> \\* &b", ClangAstParser.UnescapeMarkdown("std::vector\\<int\\> \\* \\&b"));
    }

    /// <summary>
    ///     Validates that <see cref="ClangAstParser.EscapeHeadingSyntax"/> escapes a leading <c>#</c> and raw HTML
    ///     heading tags in prose, but not inside a code span (also one that spans lines) or a fenced code block, and
    ///     leaves already escaped text alone.
    /// </summary>
    [Fact]
    public void ClangAstParser_EscapeHeadingSyntax_ProseOnly_EscapesHeadings()
    {
        // Act / Assert
        Assert.Equal("\\# Title", ClangAstParser.EscapeHeadingSyntax("# Title"));
        Assert.Equal("a\n  \\## Sub", ClangAstParser.EscapeHeadingSyntax("a\n  ## Sub"));
        Assert.Equal("Text \\<h2>x\\</H3 class=\"y\">", ClangAstParser.EscapeHeadingSyntax("Text <h2>x</H3 class=\"y\">"));
        Assert.Equal("`<h2>` and `a\n# b`", ClangAstParser.EscapeHeadingSyntax("`<h2>` and `a\n# b`"));
        Assert.Equal("```\n# code\n<h1>\n```\n\\# after", ClangAstParser.EscapeHeadingSyntax("```\n# code\n<h1>\n```\n# after"));
        Assert.Equal("\\<h2\\> and a#b and <hr>", ClangAstParser.EscapeHeadingSyntax("\\<h2\\> and a#b and <hr>"));
    }

    /// <summary>
    ///     Validates that a doc comment cannot add a heading to the page: a paragraph that starts with <c>#</c> and a raw
    ///     HTML heading tag are escaped, while a heading tag inside a code span is kept.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DocText_HeadingSyntaxEscaped()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Summary.
            ///
            /// # Not a heading
            ///
            /// <h2>Raw</h2> tag and `<h3>` code.
            void Headings();
            """;

        // Act
        var doc = ParseEmphasisHeader(header)["Headings"]!;

        // Assert
        Assert.Equal("\\# Not a heading\n\n\\<h2\\>Raw\\</h2\\> tag and `<h3>` code.", doc.Details);
    }

    /// <summary>
    ///     Validates that only Doxygen doc comments document a declaration: plain <c>//</c> and <c>/* */</c> comments
    ///     (a copyright banner, a TODO note, NOLINT markers, commented-out code) give no documentation, a plain comment
    ///     between a doc comment and its declaration is not part of the documentation, and every Doxygen form
    ///     (<c>///</c>, <c>//!</c>, <c>/** */</c>, <c>/*! */</c>, and the trailing <c>///&lt;</c> and <c>//!&lt;</c>) still
    ///     documents its declaration.
    /// </summary>
    /// <remarks>Regression test (#187): every comment next to a declaration was published as its description.</remarks>
    [Fact]
    public void ClangAstParser_Parse_PlainComments_NotDocumentation()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            // Copyright (c) Example Corp. All rights reserved.
            namespace repro {

            // TODO: remove this hack
            void hack();

            /* plain block comment */
            void plain_block();

            /// Doc.
            // NOLINTNEXTLINE(readability-identifier-naming)
            void nolint_next();

            /// Triple slash.
            void triple();

            //! Exclamation.
            void exclamation();

            /** Javadoc block. */
            void javadoc();

            /*! Qt block. */
            void qt();

            /// A record.
            struct Record {
                int a; // NOLINT(misc-non-private-member-variables-in-classes)
                // int removed;
                int b;
                int c; ///< Trailing triple.
                int d; //!< Trailing exclamation.
            };

            } // namespace repro
            """;

        // Act
        var ns = ParseInlineHeader(header).Namespaces.Single(n => n.QualifiedName == "repro");
        var docs = ns.FreeFunctions.ToDictionary(f => f.Name, f => f.Doc);
        var fields = ns.Classes.Single(c => c.Name == "Record").Fields.ToDictionary(f => f.Name, f => f.Doc);

        // Assert: plain comments document nothing
        Assert.Null(ns.Doc);
        Assert.Null(docs["hack"]);
        Assert.Null(docs["plain_block"]);
        Assert.Null(fields["a"]);
        Assert.Null(fields["b"]);

        // Assert: a plain comment between the doc comment and the declaration is not part of it
        Assert.Equal("Doc.", docs["nolint_next"]?.Summary);
        Assert.Null(docs["nolint_next"]?.Details);

        // Assert: every Doxygen form still documents its declaration
        Assert.Equal("Triple slash.", docs["triple"]?.Summary);
        Assert.Equal("Exclamation.", docs["exclamation"]?.Summary);
        Assert.Equal("Javadoc block.", docs["javadoc"]?.Summary);
        Assert.Equal("Qt block.", docs["qt"]?.Summary);
        Assert.Equal("Trailing triple.", fields["c"]?.Summary);
        Assert.Equal("Trailing exclamation.", fields["d"]?.Summary);
    }

    /// <summary>
    ///     Validates that separator banners are not documentation: lines of four or more slashes (also around a plain
    ///     section comment, or one line of text after four slashes) and a block comment opened with three or more stars
    ///     give no documentation, while a doc comment framed by slash lines keeps its own text and a slash inside doc
    ///     text (a path) is kept.
    /// </summary>
    /// <remarks>Regression test (#187): clang reads such lines as doc comments, unlike Doxygen.</remarks>
    [Fact]
    public void ClangAstParser_Parse_SeparatorBanners_NotDocumentation()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /////////////////////////////////////////
            // Section: helpers
            /////////////////////////////////////////
            void banner();

            /*****************************************
             * Star banner
             *****************************************/
            void star_banner();

            /////////////////////////////////////////
            /// Framed doc.
            /////////////////////////////////////////
            void framed();

            //// Four slashes.
            void four_slashes();

            /** Reads /usr/share/data. */
            void path_doc();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Null(docs["banner"]);
        Assert.Null(docs["star_banner"]);
        Assert.Null(docs["four_slashes"]);
        Assert.Equal("Framed doc.", docs["framed"]?.Summary);
        Assert.Null(docs["framed"]?.Details);
        Assert.Equal("Reads /usr/share/data.", docs["path_doc"]?.Summary);
    }

    /// <summary>
    ///     Validates that a block comment opened with three stars is not documentation when its text starts right after
    ///     the stars (<c>/***text */</c>, <c>/***Banner***/</c>), while a <c>/**</c> comment whose text starts with
    ///     whitespace and then emphasis (<c>/** *emphasis* */</c>) is.
    /// </summary>
    /// <remarks>Regression test (#187 review): the extra star was only recognized when followed by whitespace.</remarks>
    [Fact]
    public void ClangAstParser_Parse_StarBannerWithoutSpace_NotDocumentation()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /***text */
            void star_text();

            /***Banner***/
            void star_tight();

            /** *Emphasis* first. */
            void emphasis_first();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Null(docs["star_text"]);
        Assert.Null(docs["star_tight"]);
        Assert.Equal("*Emphasis* first.", docs["emphasis_first"]?.Summary);
    }

    /// <summary>
    ///     Validates that a comment whose command text or code starts with a star is documentation: only the text right
    ///     after the comment's opener decides a star banner, not the text of a <c>@brief</c> (also written right after
    ///     the command) or a <c>@code</c> line.
    /// </summary>
    /// <remarks>Regression test (#187 review): the first text anywhere in the comment was checked, so such docs were lost.</remarks>
    [Fact]
    public void ClangAstParser_Parse_StarAfterCommand_IsDocumentation()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief *Important* operation.
            void spaced_brief();

            ///@brief*Tight* operation.
            void tight_brief();

            ///@code
            /// *p = 1;
            ///@endcode
            void code_first();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("*Important* operation.", docs["spaced_brief"]?.Summary);
        Assert.Equal("*Tight* operation.", docs["tight_brief"]?.Summary);
        var code = Assert.Single(docs["code_first"]!.Examples);
        Assert.Equal("*p = 1;", code.Code);
    }

    /// <summary>
    ///     Validates that a Markdown fenced code block (backticks with a language, or tildes without one) is returned as
    ///     a code example with its lines as written (<c>&lt;</c>, <c>&amp;&amp;</c>, <c>'\t'</c>, and a blank line kept),
    ///     not as prose, that the text before and after it stays in the description (an escape in a code span kept as
    ///     written), and that a fence in the first paragraph of a <c>/** */</c> comment ends the summary.
    /// </summary>
    /// <remarks>Regression test (#187): the fence and its code were flattened into one line of prose.</remarks>
    [Fact]
    public void ClangAstParser_Parse_MarkdownFencedCodeBlock_ReturnedAsExample()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Fenced example.
            ///
            /// Before the fence.
            /// ```cpp
            /// std::vector<int> v{1, 2};
            /// if (a && b) { c = '\t'; }
            ///
            /// int y = 2;
            /// ```
            /// After the fence, `'\n'` stays code.
            ///
            /// ~~~
            /// plain tilde block
            /// ~~~
            void fenced();

            /** Javadoc summary
             *  ```{.py}
             *  print(1)
             *  ```
             *  Text after.
             */
            void javadoc_fence();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);
        var fenced = docs["fenced"]!;
        var javadoc = docs["javadoc_fence"]!;

        // Assert: the code blocks are examples, in source order, with their lines as written
        Assert.Equal(
            [
                new CppCodeExample("std::vector<int> v{1, 2};\nif (a && b) { c = '\\t'; }\n\nint y = 2;", "cpp"),
                new CppCodeExample("plain tilde block", "cpp"),
            ],
            fenced.Examples);
        Assert.Equal([new CppCodeExample("print(1)", "py")], javadoc.Examples);

        // Assert: the prose around the blocks stays in the description, without the fences
        Assert.Equal("Fenced example.", fenced.Summary);
        Assert.Equal("Before the fence.\n\nAfter the fence, `'\\n'` stays code.", fenced.Details);
        Assert.Equal("Javadoc summary", javadoc.Summary);
        Assert.Equal("Text after.", javadoc.Details);
    }

    /// <summary>
    ///     Validates that a Markdown indented code block (a paragraph indented four columns past the comment text, after
    ///     a blank line) is returned as a code example with its lines as written, while an indented continuation of a
    ///     list item and a wrapped prose line indented past the text stay prose.
    /// </summary>
    /// <remarks>Regression test (#187): the indented code was flattened into escaped prose.</remarks>
    [Fact]
    public void ClangAstParser_Parse_MarkdownIndentedCodeBlock_ReturnedAsExample()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Indented example.
            ///
            /// Include it:
            ///
            ///     #include <repro.h>
            ///     int z = 3;
            ///
            /// - item one
            ///
            ///       continued item paragraph
            ///
            /// Some text that
            ///     wraps with indentation.
            void indented();
            """;

        // Act
        var doc = ParseEmphasisHeader(header)["indented"]!;

        // Assert
        Assert.Equal([new CppCodeExample("#include <repro.h>\nint z = 3;", "cpp")], doc.Examples);
        Assert.Equal(
            "Include it:\n\n- item one\n\ncontinued item paragraph\n\nSome text that wraps with indentation.",
            doc.Details);
    }

    /// <summary>
    ///     Validates that a Markdown indented code block after a blank line in the text of a <c>@details</c> or
    ///     <c>@remarks</c> command (on the command's line, on the line after it, or after an empty command line) is
    ///     returned as a code example, while the command's text stays in the details.
    /// </summary>
    /// <remarks>Regression test (#187 review): the indented code of command-owned details was flattened into prose.</remarks>
    [Fact]
    public void ClangAstParser_Parse_MarkdownIndentedCodeBlock_InDetailsCommand_ReturnedAsExample()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Same line.
            /// @details Details text.
            ///
            ///     code_one();
            ///
            /// More.
            void same_line();

            /**
             * @brief Next line.
             * @remarks
             * Intro.
             *
             *     code_two();
             */
            void next_line();

            /// @brief Empty command.
            /// @details
            ///
            ///     code_three();
            void empty_command();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);
        var sameLine = docs["same_line"]!;
        var nextLine = docs["next_line"]!;
        var emptyCommand = docs["empty_command"]!;

        // Assert
        Assert.Equal([new CppCodeExample("code_one();", "cpp")], sameLine.Examples);
        Assert.Equal("Details text.\n\nMore.", sameLine.Details);
        Assert.Equal([new CppCodeExample("code_two();", "cpp")], nextLine.Examples);
        Assert.Equal("Intro.", nextLine.Details);
        Assert.Equal([new CppCodeExample("code_three();", "cpp")], emptyCommand.Examples);
    }

    /// <summary>
    ///     Validates that the indentation of a Markdown indented code block is measured in source columns from the
    ///     comment's prose: an undecorated paragraph aligned with the text after an indented <c>/**</c> opener
    ///     stays prose, and code indented four columns past <c> *  </c> prose is returned without leading spaces; a tab
    ///     counts as one column, so a tab-indented aligned paragraph stays prose.
    /// </summary>
    /// <remarks>
    ///     Regression test (#187): indentation measured from the text after the decoration made the aligned paragraph a
    ///     code block and left a leading space on the code, and tabs counted as one column before the text but as tab
    ///     stops of four inside it made a tab-indented aligned paragraph a code block.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MarkdownIndentedCodeBlock_MeasuredInSourceColumns()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace layout
            {
                /** Creates a String from a printf-style parameter list.

                    I don't like this method. I don't use it myself.
                */
                void aligned();

                /** Summary.
                 *
                 *  Details.
                 *
                 *      code();
                 */
                void starred();
            """ + "\n" +
            "\t\t/** Summary.\n\n\t\t    Details.\n\t\t*/\n\t\tvoid tab_spaces();\n\n" +
            "\t\t/** Tab summary.\n\n\t\t\tTab details paragraph.\n\t\t*/\n\t\tvoid tab_tabs();\n\n" +
            "\t\t/** Summary.\n\n\t\t        code();\n\t\t*/\n\t\tvoid tab_code();\n" +
            "}\n";

        // Act
        var docs = ParseEmphasisHeader(header);
        var aligned = docs["aligned"]!;
        var starred = docs["starred"]!;
        var tabSpaces = docs["tab_spaces"]!;
        var tabTabs = docs["tab_tabs"]!;
        var tabCode = docs["tab_code"]!;

        // Assert: the code loses exactly the indentation that makes it code
        Assert.Equal([new CppCodeExample("code();", "cpp")], starred.Examples);
        Assert.Equal("Details.", starred.Details);

        // Assert: the aligned paragraph is prose
        Assert.Empty(aligned.Examples);
        Assert.Equal("Creates a String from a printf-style parameter list.", aligned.Summary);
        Assert.Equal("I don't like this method. I don't use it myself.", aligned.Details);

        // Assert: a tab counts as one column, as clang counts it, so tab-indented aligned paragraphs are prose
        Assert.Empty(tabSpaces.Examples);
        Assert.Equal("Details.", tabSpaces.Details);
        Assert.Empty(tabTabs.Examples);
        Assert.Equal("Tab details paragraph.", tabTabs.Details);

        // Assert: four more columns after the tabs still make code, without the indentation
        Assert.Equal([new CppCodeExample("code();", "cpp")], tabCode.Examples);
    }

    /// <summary>
    ///     Validates that C++ text with the form of a Markdown link is shown as written (<c>operator[](3)</c>,
    ///     <c>[](3)</c>, <c>handlers[i](x)</c>), that a Markdown or HTML link to a relative Doxygen <c>.html</c> page is
    ///     shown as its text, that other links and code spans are kept, and that a see-also name with brackets reads
    ///     back as written.
    /// </summary>
    /// <remarks>Regression test (#187): such text was rendered as broken Markdown links.</remarks>
    [Fact]
    public void ClangAstParser_Parse_CppProseBrackets_NotLinks()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Equivalent to operator[](3).
            ///
            /// Empty [](3), call handlers[i](x), see [the guide](group__Foo.html#a1) and
            /// <a href="classFoo.html">Foo</a>; keep [web](https://x.org/a.html) and
            /// [docs](https://example.com/d), and `a[i](x)` stays code.
            /// @sa operator[](int)
            void brackets();
            """;

        // Act
        var doc = ParseEmphasisHeader(header)["brackets"]!;

        // Assert
        Assert.Equal("Equivalent to operator\\[](3).", doc.Summary);
        Assert.Equal(
            "Empty \\[](3), call handlers\\[i](x), see the guide and Foo; keep [web](https://x.org/a.html) and " +
            "[docs](https://example.com/d), and `a[i](x)` stays code.",
            doc.Details);
        Assert.Equal("operator[](int)", ClangAstParser.UnescapeMarkdown(Assert.Single(doc.SeeAlso)));
    }

    /// <summary>
    ///     Validates that the Doxygen <c>%</c> prefix that suppresses auto-linking is removed before a word
    ///     (<c>%Matrix</c>, <c>%Eigen::Array</c>, also inside emphasis), while a percent after a number, before a printf
    ///     or strftime conversion, in a code span, in a code block, and written as <c>\%</c> is kept.
    /// </summary>
    /// <remarks>Regression test (#187): the prefix was shown, as in <c>The %Matrix class</c>.</remarks>
    [Fact]
    public void ClangAstParser_Parse_DoxygenPercentPrefix_Removed()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief The %Matrix class (%Eigen::Array) is **%Bold** and 50% faster.
            ///
            /// Formats with %d, %lu, and %Y; `{:%Y}` and @c %Foo stay; \%Kept stays.
            /// @code
            /// printf("%d", %Value);
            /// @endcode
            void percent();
            """;

        // Act
        var doc = ParseEmphasisHeader(header)["percent"]!;

        // Assert
        Assert.Equal("The Matrix class (Eigen::Array) is **Bold** and 50% faster.", doc.Summary);
        Assert.Equal("Formats with %d, %lu, and %Y; `{:%Y}` and `%Foo` stay; \\%Kept stays.", doc.Details);
        Assert.Equal([new CppCodeExample("printf(\"%d\", %Value);", "cpp")], doc.Examples);
    }

    /// <summary>
    ///     Validates that <see cref="ClangAstParser.RewriteDoxygenProse"/> escapes the bracket of C++ text that has the
    ///     form of a Markdown link, replaces a link to a relative Doxygen <c>.html</c> page by its text, removes the
    ///     Doxygen <c>%</c> prefix, and leaves escaped brackets, images, other links, code spans, fenced blocks,
    ///     conversions, and <c>\%</c> alone, idempotently.
    /// </summary>
    [Fact]
    public void ClangAstParser_RewriteDoxygenProse_LinksAndPercent_RewrittenOutsideCode()
    {
        // Act / Assert: C++ text in the form of a link is shown as written
        Assert.Equal("operator\\[](3)", ClangAstParser.RewriteDoxygenProse("operator[](3)"));
        Assert.Equal("\\[](3), v\\[i](x), a[1]\\[2](x), f()\\[0](y)", ClangAstParser.RewriteDoxygenProse("[](3), v[i](x), a[1][2](x), f()[0](y)"));
        Assert.Equal("x\\[](3) and ![a](b.png) and ![c](d.html)", ClangAstParser.RewriteDoxygenProse("x\\[](3) and ![a](b.png) and ![c](d.html)"));
        Assert.Equal("a\\<int\\>\\[0](x) and <b>[w](https://x.org)</b>", ClangAstParser.RewriteDoxygenProse("a\\<int\\>[0](x) and <b>[w](https://x.org)</b>"));

        // Act / Assert: links to relative Doxygen pages show their text; other links stay
        Assert.Equal("t, u, w and Foo", ClangAstParser.RewriteDoxygenProse("[t](file.html), [u](<page (1).html>), [w](a.HTM?x=1) and [%Foo](b.html#c)"));
        Assert.Equal(
            "[t](https://x.org/a.html) [m](docs/guide.md) [r](#anchor)",
            ClangAstParser.RewriteDoxygenProse("[t](https://x.org/a.html) [m](docs/guide.md) [r](#anchor)"));

        // Act / Assert: the Doxygen percent prefix is removed before a word only
        Assert.Equal(
            "Matrix, (Eigen::Array), **Bold**, 50%, %d, %lu, %Y, 5%Foo, \\%Kept, %%Foo, 100 %",
            ClangAstParser.RewriteDoxygenProse("%Matrix, (%Eigen::Array), **%Bold**, 50%, %d, %lu, %Y, 5%Foo, \\%Kept, %%Foo, 100 %"));

        // Act / Assert: code spans and fenced blocks are left alone; a blank line ends an unclosed span
        Assert.Equal("`a[i](x)` and `%Foo`", ClangAstParser.RewriteDoxygenProse("`a[i](x)` and `%Foo`"));
        Assert.Equal("```\nv[i](x) %Foo\n```\nFoo", ClangAstParser.RewriteDoxygenProse("```\nv[i](x) %Foo\n```\n%Foo"));
        Assert.Equal("`open\n\nFoo", ClangAstParser.RewriteDoxygenProse("`open\n\n%Foo"));

        // Act / Assert: the rewrite is idempotent
        const string mixed = "operator[](3) [t](a.html) %Matrix";
        var once = ClangAstParser.RewriteDoxygenProse(mixed);
        Assert.Equal(once, ClangAstParser.RewriteDoxygenProse(once));
    }

    /// <summary>
    ///     Validates that <see cref="ClangAstParser.RewriteDoxygenProse"/> keeps the <c>%</c> of printf and strftime
    ///     conversions only (<c>%d</c>, <c>%s</c>, <c>%zu</c>, <c>%Y</c>, <c>%m</c>, <c>%H</c>, <c>%Ey</c>) and removes
    ///     it before any other word, one letter (<c>%Q</c>, <c>%K</c>) or more.
    /// </summary>
    /// <remarks>Regression test (#187 review): every one-letter word kept its prefix, so <c>%Q</c> was shown.</remarks>
    [Fact]
    public void ClangAstParser_RewriteDoxygenProse_OneLetterNonConversion_PrefixRemoved()
    {
        // Act / Assert: one-letter words that are no conversion lose the prefix
        Assert.Equal("Q and K", ClangAstParser.RewriteDoxygenProse("%Q and %K"));

        // Act / Assert: printf and strftime conversions keep it
        Assert.Equal(
            "%d %s %zu %Y-%m-%d %H %Ey",
            ClangAstParser.RewriteDoxygenProse("%d %s %zu %Y-%m-%d %H %Ey"));
    }

    /// <summary>
    ///     Validates that only the characters HTML would misread are escaped in doc-comment prose (<c>&lt;</c>,
    ///     <c>&gt;</c>, an <c>&amp;</c> that starts no entity reference), that Markdown written in a comment (emphasis,
    ///     links, list markers) passes through, that backtick code spans (also one clang splits at <c>&lt;</c> and
    ///     <c>&amp;</c>) are kept as written, that an unterminated span is escaped, and that inline markup is converted.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DocText_EscapedOutsideCodeSpans()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief A angle <T> and a < b && c > d.
            void Angles();

            /// @brief Use `std::vector<int> &v` or `a && b` with *care* and @b bold.
            void Spans();

            /// @brief See [the docs](https://example.com/d) and _this_, x &amp; y, a &b.
            void Markdown();

            /// @brief An `unterminated <span>.
            void Unterminated();

            /// @brief Summary.
            ///
            /// Details:
            /// - item_one <x>
            /// * item [two]
            void Lists();

            /// @brief Throws.
            /// @throws std::out_of_range When out of range.
            /// @par Title [x]
            /// Body.
            /// @see std::vector<int>
            void Throws();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("A angle \\<T\\> and a \\< b && c \\> d.", docs["Angles"]!.Summary);
        Assert.Equal("Use `std::vector<int> &v` or `a && b` with *care* and **bold**.", docs["Spans"]!.Summary);
        Assert.StartsWith("See [the docs](https://example.com/d) and _this_, x ", docs["Markdown"]!.Summary, StringComparison.Ordinal);
        Assert.EndsWith(" y, a \\&b.", docs["Markdown"]!.Summary, StringComparison.Ordinal);
        Assert.Equal("An `unterminated \\<span\\>.", docs["Unterminated"]!.Summary);
        Assert.Equal("Details:\n\n- item_one \\<x\\>\n* item [two]", docs["Lists"]!.Details);
        Assert.Equal("std::out_of_range", Assert.Single(docs["Throws"]!.Exceptions).Name);
        Assert.Equal("Title [x]", Assert.Single(docs["Throws"]!.Sections).Label);
        Assert.Equal("std::vector\\<int\\>", Assert.Single(docs["Throws"]!.SeeAlso));
    }

    /// <summary>Validates that null headers are rejected before any clang discovery occurs.</summary>
    [Fact]
    public void ClangAstParser_Parse_NullHeaders_ThrowsArgumentNullException()
    {
        // Arrange
        var options = BuildOptions();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => ClangAstParser.Parse(null!, options));
    }

    /// <summary>Validates that a null options argument is rejected before any clang discovery occurs.</summary>
    [Fact]
    public void ClangAstParser_Parse_NullOptions_ThrowsArgumentNullException()
    {
        // Arrange: a non-empty header list that would otherwise be valid
        var headers = new List<string> { "placeholder.h" };

        // Act / Assert: null options must be rejected immediately
        Assert.Throws<ArgumentNullException>(() => ClangAstParser.Parse(headers, null!));
    }

    /// <summary>Validates that an empty header list is rejected before any clang discovery occurs.</summary>
    [Fact]
    public void ClangAstParser_Parse_EmptyHeaders_ThrowsArgumentException()
    {
        // Arrange
        var options = BuildOptions();

        // Act / Assert
        Assert.Throws<ArgumentException>(() => ClangAstParser.Parse([], options));
    }

    /// <summary>Validates that an invalid explicit clang path produces a clear <see cref="InvalidOperationException"/>.</summary>
    [Fact]
    public void ClangAstParser_Parse_InvalidExplicitClangPath_ThrowsInvalidOperationException()
    {
        // Arrange
        var options = BuildOptions();
        options.ClangPath = Path.Join(Path.GetTempPath(), $"missing-clang-{Guid.NewGuid():N}.exe");
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act / Assert
        Assert.Throws<InvalidOperationException>(() => ClangAstParser.Parse(headers, options));
    }

    /// <summary>Validates that parsing fixture headers returns non-empty namespaces.</summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ReturnsNonEmptyNamespaces()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        Assert.NotEmpty(result.Namespaces);
    }

    /// <summary>Validates that parsing fixture headers produces the fixtures namespace.</summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ContainsFixturesNamespace()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        Assert.Contains(result.Namespaces, ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
    }

    /// <summary>Validates that the fixtures namespace contains a SampleClass.</summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_FixturesNamespaceContainsSampleClass()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        Assert.Contains(fixturesNs.Classes, c => c.Name == "SampleClass");
    }

    /// <summary>Validates that the SampleClass in the fixtures namespace has members.</summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_SampleClassHasMembers()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        Assert.NotEmpty(sampleClass.Members);
    }

    /// <summary>Parses the C++20 concept fixture header with <c>-std=c++20</c>.</summary>
    /// <returns>The <c>fixtures</c> namespace of the parse result.</returns>
    private static CppNamespaceDecl ParseConceptFixture()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures20",
            PublicIncludeRoots = [FixturePaths.GetCpp20FixtureIncludeDir()],
            CppStandard = "c++20",
        };
        var headers = new List<string> { Path.Join(FixturePaths.GetCpp20FixtureNamespaceDir(), "ConceptFixtures.h") };
        var result = ClangAstParser.Parse(headers, options);
        Assert.Empty(result.Errors);
        return result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
    }

    /// <summary>Validates that namespace-scope concepts are returned with their template parameters.</summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptFixture_ReturnsConceptsWithTemplateParameters()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseConceptFixture();

        // Assert: every concept is returned, with its template parameter names in order
        Assert.Equal(
            new[] { "Hashable", "Small", "SmallerThan", "UndocumentedConcept" },
            fixturesNs.Concepts.Select(c => c.Name).Order(StringComparer.Ordinal));
        var smallerThan = fixturesNs.Concepts.Single(c => c.Name == "SmallerThan");
        Assert.Equal(new[] { "T", "MaxBytes" }, smallerThan.TemplateParams.Select(p => p.Name));
        Assert.NotNull(smallerThan.Location);
        Assert.EndsWith("ConceptFixtures.h", smallerThan.Location.File, StringComparison.Ordinal);
    }

    /// <summary>Validates that the template header of a concept is recorded as written, on one line.</summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptFixture_RecordsTemplateHeaderAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseConceptFixture();

        // Assert: the header keeps typename/class and non-type parameter spellings
        Assert.Equal("template <typename T>", fixturesNs.Concepts.Single(c => c.Name == "Hashable").TemplateHeader);
        Assert.Equal("template <class T, int MaxBytes>", fixturesNs.Concepts.Single(c => c.Name == "SmallerThan").TemplateHeader);
    }

    /// <summary>Validates that single-line and multi-line constraint expressions are recorded as written.</summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptFixture_RecordsConstraintAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseConceptFixture();

        // Assert: a multi-line requires-expression keeps its line breaks; a simple expression is exact
        Assert.Equal(
            "requires(T value) {\n    value.hash();\n} && (sizeof(T) > 0)",
            fixturesNs.Concepts.Single(c => c.Name == "Hashable").ConstraintExpression);
        Assert.Equal("sizeof(T) <= MaxBytes", fixturesNs.Concepts.Single(c => c.Name == "SmallerThan").ConstraintExpression);
        Assert.Equal("true", fixturesNs.Concepts.Single(c => c.Name == "UndocumentedConcept").ConstraintExpression);
    }

    /// <summary>Validates that a constraint spelled through a function-like macro keeps the macro invocation as written.</summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptFixture_KeepsMacroInvocationInConstraint()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseConceptFixture();

        // Assert: the macro arguments are kept, not only the macro name
        Assert.Equal("FIXTURES_IS_SMALL(T)", fixturesNs.Concepts.Single(c => c.Name == "Small").ConstraintExpression);
    }

    /// <summary>Validates that the Doxygen comment of a concept is attached, and an uncommented concept has none.</summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptFixture_AttachesDocComment()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseConceptFixture();

        // Assert
        Assert.Equal(
            "Satisfied by types that provide a hash() member function.",
            fixturesNs.Concepts.Single(c => c.Name == "Hashable").Doc?.Summary);
        Assert.Null(fixturesNs.Concepts.Single(c => c.Name == "UndocumentedConcept").Doc?.Summary);
    }

    /// <summary>
    ///     Validates that a concept in a header with a UTF-8 byte-order mark and CRLF line endings, and
    ///     with a <c>[[deprecated]]</c> attribute after its name, is recovered exactly and marked deprecated.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptWithBomCrlfAndAttribute_RecoversConstraintAndDeprecation()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: write a BOM + CRLF header whose concept carries an attribute before the = sign
        var dir = Path.Join(Path.GetTempPath(), $"apimark-concept-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var header = Path.Join(dir, "legacy.h");
            var text = "#pragma once\r\nnamespace legacy {\r\n/// @brief Old size limit.\r\ntemplate <class T>\r\n" +
                       "concept Tiny [[deprecated(\"use Small\")]] =\r\n    sizeof(T) <= 4 &&\r\n    sizeof(T) > 0;\r\n}\r\n";
            File.WriteAllText(header, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var options = new CppGeneratorOptions { LibraryName = "Legacy", PublicIncludeRoots = [dir], CppStandard = "c++20" };

            // Act
            var result = ClangAstParser.Parse([header], options);

            // Assert: offsets account for the BOM, CRLF becomes LF, the attribute is skipped
            var concept = result.Namespaces.Single(ns => ns.QualifiedName == "legacy").Concepts.Single();
            Assert.Equal("Tiny", concept.Name);
            Assert.Equal("template <class T>", concept.TemplateHeader);
            Assert.Equal("sizeof(T) <= 4 &&\n    sizeof(T) > 0", concept.ConstraintExpression);
            Assert.True(concept.IsDeprecated);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that a constraint spelled through a function-like macro whose arguments contain
    ///     <c>)</c> inside a string literal, a character literal, a raw string, and a comment keeps the
    ///     whole macro invocation as written.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ConceptMacroWithParenthesisInLiterals_KeepsWholeInvocation()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: each macro argument list holds a ')' that must not close it
        var dir = Path.Join(Path.GetTempPath(), $"apimark-concept-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var header = Path.Join(dir, "literals.h");
            var text = "#pragma once\n#define SAME_SIZE(T, S) (sizeof(T) == sizeof(S))\nnamespace literals {\n" +
                       "template <class T>\nconcept TwoBytes = SAME_SIZE(T, \")\");\n" +
                       "template <class T>\nconcept OneByte = SAME_SIZE(T, /* ) */ ')');\n" +
                       "template <class T>\nconcept RawTwo = SAME_SIZE(T, R\"x()\")x\");\n" +
                       "template <class T>\nconcept Thousand = SAME_SIZE(T, char[1'000]);\n}\n";
            File.WriteAllText(header, text);
            var options = new CppGeneratorOptions { LibraryName = "Literals", PublicIncludeRoots = [dir], CppStandard = "c++20" };

            // Act
            var result = ClangAstParser.Parse([header], options);

            // Assert
            var concepts = result.Namespaces.Single(ns => ns.QualifiedName == "literals").Concepts;
            Assert.Equal("SAME_SIZE(T, \")\")", concepts.Single(c => c.Name == "TwoBytes").ConstraintExpression);
            Assert.Equal("SAME_SIZE(T, /* ) */ ')')", concepts.Single(c => c.Name == "OneByte").ConstraintExpression);
            Assert.Equal("SAME_SIZE(T, R\"x()\")x\")", concepts.Single(c => c.Name == "RawTwo").ConstraintExpression);
            Assert.Equal("SAME_SIZE(T, char[1'000])", concepts.Single(c => c.Name == "Thousand").ConstraintExpression);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that union members declared before any access specifier are public, like
    ///     struct members, while a member after <c>private:</c> stays private.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_UnionMembersDefaultToPublic()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = new List<string> { Path.Join(FixturePaths.GetFixtureNamespaceDir(), "UnionFixtures.h") };

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert: the union's leading fields and method are public; the field after private: is private
        var fixturesNs = result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
        var union = fixturesNs.Classes.Single(c => c.Name == "NumericValue");
        Assert.Equal(CppAccessibility.Public, union.Fields.Single(f => f.Name == "AsInt").Accessibility);
        Assert.Equal(CppAccessibility.Public, union.Fields.Single(f => f.Name == "AsFloat").Accessibility);
        Assert.Equal(CppAccessibility.Public, union.Members.Single(m => m.Name == "Reset").Accessibility);
        Assert.Equal(CppAccessibility.Private, union.Fields.Single(f => f.Name == "Reserved").Accessibility);
    }

    /// <summary>Validates that the members of a union nested inside a struct default to public.</summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_NestedUnionMembersDefaultToPublic()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = new List<string> { Path.Join(FixturePaths.GetFixtureNamespaceDir(), "UnionFixtures.h") };

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert: both fields of the nested union TaggedValue::Payload are public
        var fixturesNs = result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
        var tagged = fixturesNs.Classes.Single(c => c.Name == "TaggedValue");
        var payload = tagged.NestedClasses.Single(c => c.Name == "Payload");
        Assert.Equal(CppAccessibility.Public, payload.Fields.Single(f => f.Name == "Integer").Accessibility);
        Assert.Equal(CppAccessibility.Public, payload.Fields.Single(f => f.Name == "Real").Accessibility);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a simple string literal
    ///     is parsed with its quoted display value.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprStringField_HasQuotedValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var defaultName = sampleClass.Fields.FirstOrDefault(f => f.Name == "DefaultName");
        Assert.NotNull(defaultName);
        Assert.Equal("\"default\"", defaultName.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a simple integer literal
    ///     is parsed with its plain numeric display value.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprIntField_HasNumericValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var maxCount = sampleClass.Fields.FirstOrDefault(f => f.Name == "MaxCount");
        Assert.NotNull(maxCount);
        Assert.Equal("42", maxCount.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a computed expression
    ///     (e.g. <c>2 * 21</c>) is parsed with a <see langword="null"/> value - the parser must
    ///     never fold or evaluate compound expressions.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprComputedField_HasNullValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var computedLimit = sampleClass.Fields.FirstOrDefault(f => f.Name == "ComputedLimit");
        Assert.NotNull(computedLimit);
        Assert.Null(computedLimit.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a leading unary minus
    ///     directly over a simple integer literal (e.g. <c>-5</c>) still renders a value - a
    ///     negative literal is the literal the user wrote directly, not a computed expression.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprNegativeIntField_HasNumericValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var negativeOffset = sampleClass.Fields.FirstOrDefault(f => f.Name == "NegativeOffset");
        Assert.NotNull(negativeOffset);
        Assert.Equal("-5", negativeOffset.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a boolean literal
    ///     is parsed with its lowercase <c>true</c>/<c>false</c> display value.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprBoolField_HasBooleanValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var isEnabledByDefault = sampleClass.Fields.FirstOrDefault(f => f.Name == "IsEnabledByDefault");
        Assert.NotNull(isEnabledByDefault);
        Assert.Equal("true", isEnabledByDefault.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a NUL character literal
    ///     is parsed with its escaped <c>'\0'</c> display value - mirrors the C# NulSeparator
    ///     const char regression coverage.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprCharField_EscapesNulCharacter()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var nulSeparator = sampleClass.Fields.FirstOrDefault(f => f.Name == "NulSeparator");
        Assert.NotNull(nulSeparator);
        Assert.Equal("'\\0'", nulSeparator.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a simple floating-point
    ///     literal is parsed with clang's own decimal/scientific spelling preserved verbatim.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprFloatingField_HasDecimalValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var pi = sampleClass.Fields.FirstOrDefault(f => f.Name == "Pi");
        Assert.NotNull(pi);
        Assert.Equal("3.5", pi.Value);
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> field whose initializer is a doubly-negated literal
    ///     (e.g. <c>- -5</c>, a <c>UnaryOperator</c> nested over another <c>UnaryOperator</c>) is
    ///     parsed with a <see langword="null"/> value - only a single leading <c>+</c>/<c>-</c>
    ///     directly over a genuine literal is reconstructed, so a nested unary chain must never
    ///     be rendered as e.g. <c>--5</c> (which misleadingly reads as a decrement expression).
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprDoubleNegatedField_HasNullValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert
        var fixturesNs = result.Namespaces.FirstOrDefault(ns => ns.QualifiedName.Contains("fixtures", StringComparison.Ordinal));
        Assert.NotNull(fixturesNs);
        var sampleClass = fixturesNs.Classes.FirstOrDefault(c => c.Name == "SampleClass");
        Assert.NotNull(sampleClass);
        var doubleNegated = sampleClass.Fields.FirstOrDefault(f => f.Name == "DoubleNegated");
        Assert.NotNull(doubleNegated);
        Assert.Null(doubleNegated.Value);
    }

    /// <summary>Validates that parsing well-formed fixture headers produces an empty errors collection.</summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ErrorsCollectionIsEmpty()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var options = BuildOptions();
        var headers = Directory.GetFiles(FixturePaths.GetFixtureNamespaceDir(), "*.h").ToList();

        // Act
        var result = ClangAstParser.Parse(headers, options);

        // Assert: clean fixture headers must not produce any error-class diagnostics
        // (the message lists them in full, since Assert.Empty truncates long paths)
        Assert.True(result.Errors.Count == 0, string.Join(Environment.NewLine, result.Errors));
    }

    /// <summary>
    ///     Validates that <see cref="ClangAstParser.Parse"/>, invoked directly (bypassing
    ///     <see cref="CppGenerator"/>), still resolves an angle-bracket <c>#include</c> via a
    ///     <see cref="CppGeneratorOptions.PublicIncludeRoots"/> entry supplied with different
    ///     casing than its on-disk spelling, on a case-sensitive file system.
    /// </summary>
    /// <remarks>
    ///     Regression test: <see cref="ClangAstParser"/> previously normalized
    ///     <see cref="CppGeneratorOptions.PublicIncludeRoots"/> only for its own ownership check,
    ///     while the clang <c>-I</c> arguments built by <c>BuildArguments</c> still read the
    ///     un-normalized <see cref="CppGeneratorOptions"/> supplied by the caller. That was masked
    ///     when parsing was reached via <see cref="CppGenerator.Parse"/> (which normalizes the
    ///     roots itself before calling this method), but a direct caller supplying a differently
    ///     cased root would give clang an unusable <c>-I</c> path and fail to resolve the include,
    ///     even though ownership filtering used the corrected path. <see cref="ClangAstParser.Parse"/>
    ///     now normalizes the roots itself, once, before building the clang arguments.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_CalledDirectlyWithDifferentlyCasedIncludeRoot_ResolvesAngleBracketInclude()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: an include root "MyLib" containing a header reachable only via an
        // angle-bracket #include (which is resolved via the -I search path, unlike a
        // quoted #include which also checks the including file's own directory), and a
        // separate entry header — outside the root — that includes it by angle brackets
        // and referenced with a differently-cased spelling of the same root ("MYLIB").
        var tempParent = Path.Join(Path.GetTempPath(), "ApiMarkClangAstParserTests_" + Guid.NewGuid().ToString("N"));
        var actualIncludeDir = Path.Join(tempParent, "MyLib");
        Directory.CreateDirectory(actualIncludeDir);
        File.WriteAllText(
            Path.Join(actualIncludeDir, "dep.h"),
            "class Dep { public: int Value() const { return 1; } };");
        var entryHeader = Path.Join(tempParent, "entry.h");
        File.WriteAllText(entryHeader, "#include <dep.h>\nDep MakeDep();");
        try
        {
            var differentlyCasedIncludeDir = Path.Join(tempParent, "MYLIB");
            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [differentlyCasedIncludeDir],
            };

            // Act: call ClangAstParser.Parse directly, bypassing CppGenerator entirely, so
            // this exercises BuildArguments with the caller-supplied (not pre-normalized) options
            var result = ClangAstParser.Parse([entryHeader], options);

            // Assert: no error-class diagnostics — proving clang located dep.h via the -I flag
            // built from the differently-cased root
            Assert.Empty(result.Errors);
        }
        finally
        {
            Directory.Delete(tempParent, recursive: true);
        }
    }

    /// <summary>
    ///     Checks whether a process with the given ID is still alive, used to confirm that
    ///     <c>ClangAstParser.RunProcess</c> actually killed a hung process rather than merely
    ///     abandoning it.
    /// </summary>
    /// <param name="pid">Process ID to check.</param>
    /// <returns><see langword="true"/> when a process with this ID exists and has not exited.</returns>
    private static bool IsProcessRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            // No process with this ID exists — it has fully exited and been reaped
            return false;
        }
    }

    /// <summary>
    ///     Marker text the hanging script writes to stdout before it hangs, so the timeout test
    ///     can assert that genuinely-produced partial output is captured and truncated correctly
    ///     rather than merely asserting the presence of the "Partial stdout" label.
    /// </summary>
    private const string HangStdoutMarker = "HANG_MARKER_STDOUT";

    /// <summary>
    ///     Marker text the hanging script writes to stderr before it hangs; see <see cref="HangStdoutMarker"/>.
    /// </summary>
    private const string HangStderrMarker = "HANG_MARKER_STDERR";

    /// <summary>
    ///     Writes a tiny script that ignores every argument it is given, emits a known marker to
    ///     stdout and stderr, and then sleeps far longer than any test timeout, so it can stand
    ///     in for a hung clang invocation without depending on clang (or any OS-specific hang
    ///     trigger such as an Xcode license prompt) being reproducible in this environment.
    /// </summary>
    /// <param name="directory">Directory to create the script file in.</param>
    /// <returns>Absolute path to the created, executable script.</returns>
    private static string CreateHangingScript(string directory)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // .NET's Process.Start special-cases .cmd/.bat files on Windows even with
            // UseShellExecute = false: it transparently wraps them with "cmd.exe /c" before
            // calling CreateProcess, so this can be used directly as CppGeneratorOptions.ClangPath
            // without the caller needing to invoke cmd.exe itself. Verified empirically (process
            // starts successfully) and by this test passing in CI.
            var scriptPath = Path.Join(directory, "hang.cmd");
            File.WriteAllText(
                scriptPath,
                "@echo off\r\n" +
                $"echo {HangStdoutMarker}\r\n" +
                $"echo {HangStderrMarker} 1>&2\r\n" +
                "ping -n 1000 127.0.0.1 >nul\r\n");
            return scriptPath;
        }

        var shPath = Path.Join(directory, "hang.sh");
        File.WriteAllText(
            shPath,
            "#!/bin/sh\n" +
            $"echo {HangStdoutMarker}\n" +
            $"echo {HangStderrMarker} >&2\n" +
            "sleep 1000\n");
        File.SetUnixFileMode(
            shPath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        return shPath;
    }

    /// <summary>
    ///     Validates that a clang invocation which never exits is killed and reported as an
    ///     <see cref="InvalidOperationException"/> bearing diagnostic detail, instead of hanging
    ///     the test (and, in CI, the whole job) indefinitely.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClangHangs_ThrowsWithDiagnosticsAndKillsProcess()
    {
        // Arrange: a fake "clang" that ignores its arguments and sleeps indefinitely, combined
        // with a short thread-local timeout override so this test does not actually wait for
        // the production 120-second timeout
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkClangHangTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hangingScript = CreateHangingScript(tempDir);
            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [],
                ClangPath = hangingScript,
            };

            ClangAstParser.TimeoutOverrideMillisecondsForTests = 5000;
            try
            {
                // Act
                var ex = Assert.Throws<InvalidOperationException>(
                    () => ClangAstParser.Parse(["dummy.h"], options));

                // Assert: the exception carries enough diagnostic detail to triage a real hang
                // from CI output alone, without needing to reproduce it locally
                Assert.Contains("did not exit within 5000ms", ex.Message, StringComparison.Ordinal);
                Assert.Contains("OS:", ex.Message, StringComparison.Ordinal);
                Assert.Contains("PID:", ex.Message, StringComparison.Ordinal);
                Assert.Contains("Elapsed:", ex.Message, StringComparison.Ordinal);
                Assert.Contains("Command:", ex.Message, StringComparison.Ordinal);
                Assert.Contains(hangingScript, ex.Message, StringComparison.Ordinal);

                // Assert: the partial output genuinely produced by the hung process before it
                // was killed was captured and reported, not merely that the labels are present.
                // The exact size is platform-dependent (CRLF vs LF line endings), so match the
                // marker's presence within its labeled section rather than an exact size.
                Assert.Matches(
                    new Regex(@"Partial stdout \(\d+ bytes\): " + Regex.Escape(HangStdoutMarker)),
                    ex.Message);
                Assert.Matches(
                    new Regex(@"Partial stderr \(\d+ chars\): " + Regex.Escape(HangStderrMarker)),
                    ex.Message);

                // Assert: the hung process (and not just its parent, if any) was actually killed
                // rather than merely abandoned — a regression that removes or breaks
                // TryKillProcess would otherwise still pass the message assertions above while
                // leaving the 1000-second child running
                var pid = int.Parse(
                    PidPattern().Match(ex.Message).Groups[1].Value,
                    CultureInfo.InvariantCulture);
                SpinWait.SpinUntil(() => !IsProcessRunning(pid), TimeSpan.FromSeconds(5));

                Assert.False(IsProcessRunning(pid), $"Process {pid} should have been killed after the timeout.");
            }
            finally
            {
                // Reset the override — thread-pool thread reuse would otherwise leak a
                // 5000ms timeout into an unrelated later test running on the same thread
                ClangAstParser.TimeoutOverrideMillisecondsForTests = null;
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <see cref="CppGeneratorOptions.ClangTimeoutMilliseconds"/> — set
    ///     directly on the options object, NOT via the <see cref="ClangAstParser.TimeoutOverrideMillisecondsForTests"/>
    ///     test seam — is honored by the production code path, proving the configurable
    ///     timeout actually reaches <c>RunProcess</c>.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClangTimeoutMillisecondsOption_HonoredWithoutTestSeam()
    {
        // Arrange: a fake "clang" that hangs, with a short timeout supplied via the
        // production CppGeneratorOptions.ClangTimeoutMilliseconds option (not the test seam)
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkClangTimeoutOptionTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hangingScript = CreateHangingScript(tempDir);
            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [],
                ClangPath = hangingScript,
                ClangTimeoutMilliseconds = 300,
            };

            // Act / Assert: the option-supplied timeout (300ms), not the 120000ms default,
            // must be what RunProcess reports and enforces
            var ex = Assert.Throws<InvalidOperationException>(
                () => ClangAstParser.Parse(["dummy.h"], options));
            Assert.Contains("did not exit within 300ms", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the <c>APIMARK_CLANG_TIMEOUT_MS</c> environment variable is honored
    ///     when <see cref="CppGeneratorOptions.ClangTimeoutMilliseconds"/> is not set.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClangTimeoutEnvVar_OverridesDefaultTimeout()
    {
        // Arrange: a fake "clang" that hangs, with no options-level timeout set
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkClangTimeoutEnvTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hangingScript = CreateHangingScript(tempDir);
            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [],
                ClangPath = hangingScript,
            };

            // Capture and restore the prior value — a runner that already sets this variable
            // (e.g. to tune CI timeouts) must not lose that configuration for later tests
            var originalValue = Environment.GetEnvironmentVariable(ClangAstParser.ClangTimeoutEnvVar);
            Environment.SetEnvironmentVariable(ClangAstParser.ClangTimeoutEnvVar, "300");
            try
            {
                // Act / Assert
                var ex = Assert.Throws<InvalidOperationException>(
                    () => ClangAstParser.Parse(["dummy.h"], options));
                Assert.Contains("did not exit within 300ms", ex.Message, StringComparison.Ordinal);
            }
            finally
            {
                Environment.SetEnvironmentVariable(ClangAstParser.ClangTimeoutEnvVar, originalValue);
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that an invalid (non-numeric or non-positive) <c>APIMARK_CLANG_TIMEOUT_MS</c>
    ///     value produces a clear <see cref="InvalidOperationException"/> instead of silently
    ///     falling back to the default or throwing an unhelpful <see cref="FormatException"/>.
    /// </summary>
    /// <remarks>
    ///     Uses the same hanging-script <see cref="CppGeneratorOptions.ClangPath"/> technique as
    ///     the other timeout tests (rather than <see cref="BuildOptions"/> plus real fixture
    ///     headers) so this test does not depend on clang being installed: the invalid
    ///     environment variable value is validated and thrown before the (fake) clang process is
    ///     ever started, so a real clang installation is never required to exercise this path.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ClangTimeoutEnvVar_InvalidValue_ThrowsInvalidOperationException()
    {
        // Arrange
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkClangTimeoutInvalidTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var hangingScript = CreateHangingScript(tempDir);
            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [],
                ClangPath = hangingScript,
            };

            // Capture and restore the prior value — a runner that already sets this variable
            // (e.g. to tune CI timeouts) must not lose that configuration for later tests
            var originalValue = Environment.GetEnvironmentVariable(ClangAstParser.ClangTimeoutEnvVar);
            Environment.SetEnvironmentVariable(ClangAstParser.ClangTimeoutEnvVar, "not-a-number");
            try
            {
                // Act / Assert
                var ex = Assert.Throws<InvalidOperationException>(
                    () => ClangAstParser.Parse(["dummy.h"], options));
                Assert.Contains(ClangAstParser.ClangTimeoutEnvVar, ex.Message, StringComparison.Ordinal);
            }
            finally
            {
                Environment.SetEnvironmentVariable(ClangAstParser.ClangTimeoutEnvVar, originalValue);
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Builds <see cref="CppGeneratorOptions"/> for the macro fixture root, with the
    ///     self-contained test-framework folder as a system include path.
    /// </summary>
    /// <returns>The options.</returns>
    private static CppGeneratorOptions BuildMacroOptions() => new()
    {
        LibraryName = "Macros",
        PublicIncludeRoots = [FixturePaths.GetMacroFixtureIncludeDir()],
        SystemIncludePaths = [FixturePaths.GetMacroFrameworkIncludeDir()],
    };

    /// <summary>Parses the macro fixture header and returns its <c>fixtures</c> namespace.</summary>
    /// <returns>The <c>fixtures</c> namespace of the parse result.</returns>
    private static CppNamespaceDecl ParseMacroFixture()
    {
        var header = Path.Join(FixturePaths.GetMacroFixtureNamespaceDir(), "MacroTestFixtures.h");
        var result = ClangAstParser.Parse([header], BuildMacroOptions());
        Assert.Empty(result.Errors);
        return result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
    }

    /// <summary>
    ///     Validates that a class produced by a test-class macro is attributed to the header where
    ///     the macro is used, not to the framework header that defines the macro.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestClass_AttributesClassToUseSiteHeader()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert: the class is returned, located in the fixture header, with its comment
        var testClass = Assert.Single(fixturesNs.Classes, c => c.Name == "MacroTestClass");
        Assert.NotNull(testClass.Location);
        Assert.EndsWith("MacroTestFixtures.h", testClass.Location.File, StringComparison.Ordinal);
        Assert.Equal("Tests produced by a test-class macro.", testClass.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that a plain declaration written after a macro use is still returned, rather
    ///     than lost because the file of the previous location was the framework header.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DeclarationAfterMacroUse_ReturnsDeclaration()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert
        var plain = Assert.Single(fixturesNs.Classes, c => c.Name == "PlainAfterMacro");
        Assert.NotNull(plain.Location);
        Assert.EndsWith("MacroTestFixtures.h", plain.Location.File, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the class a GoogleTest-style test macro generates is returned under its
    ///     generated name, with the comment above the macro use.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestCase_ReturnsGeneratedClassName()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert
        var testCase = Assert.Single(fixturesNs.Classes, c => c.Name == "MacroSuite_MacroCase_Test");
        Assert.Equal("Verifies a test produced by a test macro.", testCase.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that declarations whose names are reserved for the implementation (two leading
    ///     underscores, or an underscore and an uppercase letter) are omitted, while a name with an
    ///     underscore and a lowercase letter is kept.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ReservedIdentifiers_OmitsDeclarations()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var plain = ParseMacroFixture().Classes.Single(c => c.Name == "PlainAfterMacro");

        // Assert
        Assert.DoesNotContain(plain.Members, m => m.Name == "__ReservedHelper");
        Assert.DoesNotContain(plain.NestedClasses, c => c.Name == "_ReservedDetail");
        Assert.Contains(plain.Fields, f => f.Name == "_lowercaseCount");
        Assert.Contains(plain.Members, m => m.Name == "GetValue");
    }

    /// <summary>
    ///     Validates that the hidden helper a test-method macro declares, whose name is reserved
    ///     for the implementation, is omitted while the test method itself is returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestClass_OmitsReservedHelperMethod()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testClass = ParseMacroFixture().Classes.Single(c => c.Name == "MacroTestClass");

        // Assert
        Assert.DoesNotContain(testClass.Members, m => m.Name.StartsWith("__GetTestMethodInfo_", StringComparison.Ordinal));
        Assert.Contains(testClass.Members, m => m.Name == "DocumentedTestMethod");
    }

    /// <summary>
    ///     Validates that the defaulted and deleted constructors and assignment operators a test
    ///     macro generates are omitted.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestCase_OmitsGeneratedSpecialMembers()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testCase = ParseMacroFixture().Classes.Single(c => c.Name == "MacroSuite_MacroCase_Test");

        // Assert
        Assert.DoesNotContain(testCase.Members, m => m.IsConstructor);
        Assert.DoesNotContain(testCase.Members, m => m.Name == "operator=");
    }

    /// <summary>
    ///     Validates that a deleted copy constructor written directly in a header, not produced by
    ///     a macro, is still returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UserWrittenDeletedMemberAfterMacroUse_KeepsMember()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var plain = ParseMacroFixture().Classes.Single(c => c.Name == "PlainAfterMacro");

        // Assert
        var copyConstructor = Assert.Single(plain.Members, m => m.IsConstructor);
        Assert.True(copyConstructor.IsDeleted);
    }

    /// <summary>
    ///     Validates that defaulted and deleted constructors written by hand are still returned
    ///     when only their name is spelled through a macro.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_HandWrittenSpecialMembersWithMacroSpelledName_KeepsMembers()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var renamed = ParseMacroFixture().Classes.Single(c => c.Name == "RenamedByMacro");

        // Assert: both the defaulted constructor and the deleted copy constructor are returned
        var constructors = renamed.Members.Where(m => m.IsConstructor).ToList();
        Assert.Equal(2, constructors.Count);
        Assert.Contains(constructors, m => !m.IsDeleted && m.Parameters.Count == 0);
        Assert.Contains(constructors, m => m.IsDeleted && m.Parameters.Count == 1);
    }

    /// <summary>
    ///     Validates that a method produced by a test-method macro, to which clang attaches no
    ///     comment, takes the <c>///</c> comment written above the macro use, with its Doxygen
    ///     commands interpreted.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestMethod_UsesCommentAboveMacroUse()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testClass = ParseMacroFixture().Classes.Single(c => c.Name == "MacroTestClass");

        // Assert
        var method = testClass.Members.Single(m => m.Name == "DocumentedTestMethod");
        Assert.NotNull(method.Doc);
        Assert.Equal("Verifies that a macro-produced method takes its comment.", method.Doc.Summary);
        Assert.Equal("Nothing to return.", method.Doc.Returns);
    }

    /// <summary>
    ///     Validates that a method produced by a test-method macro takes a <c>/** */</c> block
    ///     comment written above the macro use.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestMethodWithBlockComment_UsesBlockComment()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testClass = ParseMacroFixture().Classes.Single(c => c.Name == "MacroTestClass");

        // Assert
        var method = testClass.Members.Single(m => m.Name == "BlockDocumentedTestMethod");
        Assert.Equal("Verifies a block comment above a macro use.", method.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that a comment separated from the macro use by a blank line does not document
    ///     the method the macro produces.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroTestMethodSeparatedFromComment_HasNoDoc()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testClass = ParseMacroFixture().Classes.Single(c => c.Name == "MacroTestClass");

        // Assert
        var method = testClass.Members.Single(m => m.Name == "UndocumentedTestMethod");
        Assert.Null(method.Doc);
    }

    /// <summary>
    ///     Validates that a data member produced by a macro takes the comment written above the
    ///     macro use, while a member from a use without a comment stays undocumented.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroProducedField_UsesCommentAboveMacroUse()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var counters = ParseMacroFixture().Classes.Single(c => c.Name == "MacroCounters");

        // Assert: the pasted retryCount member takes its use-site comment; undocumentedCount has none
        Assert.Equal("The number of retries, declared by a macro.", counters.Fields.Single(f => f.Name == "retryCount").Doc?.Summary);
        Assert.Null(counters.Fields.Single(f => f.Name == "undocumentedCount").Doc);
    }

    /// <summary>
    ///     Validates that a free function produced by a macro takes the comment written above the
    ///     macro use, with its Doxygen commands interpreted, while a function from a use without a
    ///     comment stays undocumented.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroProducedFreeFunction_UsesCommentAboveMacroUse()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert: RegisterAlpha takes the summary and @return of its use-site comment
        var documented = fixturesNs.FreeFunctions.Single(f => f.Name == "RegisterAlpha");
        Assert.NotNull(documented.Doc);
        Assert.Equal("Registers the alpha suite, declared by a macro.", documented.Doc.Summary);
        Assert.Equal("The registration result.", documented.Doc.Returns);
        Assert.Null(fixturesNs.FreeFunctions.Single(f => f.Name == "RegisterUndocumented").Doc);
    }

    /// <summary>
    ///     Validates that an enum produced by a macro takes the comment written above the macro use,
    ///     while an enum from a use without a comment stays undocumented.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroProducedEnum_UsesCommentAboveMacroUse()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert: the pasted WidgetKind enum takes its use-site comment; UndocumentedKind has none
        Assert.Equal("The kinds of a widget, declared by a macro.", fixturesNs.Enums.Single(e => e.Name == "WidgetKind").Doc?.Summary);
        Assert.Null(fixturesNs.Enums.Single(e => e.Name == "UndocumentedKind").Doc);
    }

    /// <summary>
    ///     Validates that a type alias produced by a macro takes the comment written above the macro
    ///     use, while an alias from a use without a comment stays undocumented.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroProducedTypeAlias_UsesCommentAboveMacroUse()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert: the pasted WidgetHandle alias takes its use-site comment; UndocumentedHandle has none
        Assert.Equal("The handle of a widget, declared by a macro.", fixturesNs.TypeAliases.Single(a => a.Name == "WidgetHandle").Doc?.Summary);
        Assert.Null(fixturesNs.TypeAliases.Single(a => a.Name == "UndocumentedHandle").Doc);
    }

    /// <summary>Parses one header under <c>include/fixtures/</c> and returns its <c>fixtures</c> namespace.</summary>
    /// <param name="headerFileName">The header file name.</param>
    /// <returns>The <c>fixtures</c> namespace of the parse result.</returns>
    private static CppNamespaceDecl ParseFixtureHeader(string headerFileName)
    {
        var header = Path.Join(FixturePaths.GetFixtureNamespaceDir(), headerFileName);
        var result = ClangAstParser.Parse([header], BuildOptions());
        Assert.Empty(result.Errors);
        return result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
    }

    /// <summary>Parses the declaration fixture header and returns its namespaces by qualified name.</summary>
    /// <returns>The namespaces of <c>DeclarationFixtures.h</c>, keyed by qualified name.</returns>
    private static Dictionary<string, CppNamespaceDecl> ParseDeclarationFixture()
    {
        var header = Path.Join(FixturePaths.GetFixtureNamespaceDir(), "DeclarationFixtures.h");
        var result = ClangAstParser.Parse([header], BuildOptions());
        Assert.Empty(result.Errors);
        return result.Namespaces.ToDictionary(ns => ns.QualifiedName, StringComparer.Ordinal);
    }

    /// <summary>
    ///     Validates that classes are returned with their class key (<c>class</c>, <c>struct</c>, <c>union</c>) and
    ///     their bases as written: the written access only (none for <c>struct Crtp : Base&lt;Crtp&gt;</c>),
    ///     <c>virtual</c>, and a pack expansion.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClassKeysAndBases_ReturnsWrittenAccessVirtualAndPack()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseDeclarationFixture()["fixtures::declarations"].Classes.ToDictionary(c => c.Name, StringComparer.Ordinal);

        // Assert: class keys as declared
        Assert.Equal("struct", classes["Point"].ClassKey);
        Assert.Equal("union", classes["Value"].ClassKey);
        Assert.Equal("class", classes["Array"].ClassKey);
        Assert.Equal("class", classes["Derived"].ClassKey);

        // Assert: bases as written
        Assert.Equal(new CppBaseType("Widget") { Access = "public" }, Assert.Single(classes["Derived"].BaseTypes));
        Assert.Equal(new CppBaseType("Base<Crtp>"), Assert.Single(classes["Crtp"].BaseTypes));
        Assert.Equal(
            [new CppBaseType("Point") { Access = "private" }, new CppBaseType("Widget") { Access = "protected", IsVirtual = true }],
            classes["Mixed"].BaseTypes);
        Assert.Equal(new CppBaseType("Bs") { IsPackExpansion = true }, Assert.Single(classes["Pack"].BaseTypes));
    }

    /// <summary>
    ///     Validates that enumerations are returned with their scoped keyword, their fixed underlying type as written,
    ///     and each enumerator's initializer as written, also for a nested enumeration.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_EnumDeclaration_ReturnsScopedKeywordUnderlyingTypeAndInitializers()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var ns = ParseDeclarationFixture()["fixtures::declarations"];
        var enums = ns.Enums.ToDictionary(e => e.Name, StringComparer.Ordinal);
        var kind = Assert.Single(ns.Classes.Single(c => c.Name == "Widget").Enums);

        // Assert: declaration line parts
        Assert.Equal<(string?, string?)>(("class", "unsigned char"), (enums["Mode"].ScopedKeyword, enums["Mode"].UnderlyingType));
        Assert.Equal<(string?, string?)>((null, "unsigned"), (enums["Flags"].ScopedKeyword, enums["Flags"].UnderlyingType));
        Assert.Equal<(string?, string?)>((null, null), (enums["Color"].ScopedKeyword, enums["Color"].UnderlyingType));
        Assert.Equal<(string?, string?)>(("struct", "short"), (enums["Level"].ScopedKeyword, enums["Level"].UnderlyingType));
        Assert.Equal<(string?, string?)>(("class", null), (enums["Phase"].ScopedKeyword, enums["Phase"].UnderlyingType));
        Assert.Equal<(string?, string?)>(("class", "char"), (kind.ScopedKeyword, kind.UnderlyingType));

        // Assert: initializers as written; none for an enumerator without one
        Assert.Equal(new string?[] { null, "0x10" }, enums["Mode"].Values.Select(v => v.Initializer));
        Assert.Equal(new string?[] { "1u << 0", "1u << 1" }, enums["Flags"].Values.Select(v => v.Initializer));
        Assert.Equal(new string?[] { "1", null }, enums["Color"].Values.Select(v => v.Initializer));
        Assert.Equal(new string?[] { "-1" }, enums["Level"].Values.Select(v => v.Initializer));
        Assert.Equal(new string?[] { "'a'", null }, kind.Values.Select(v => v.Initializer));
    }

    /// <summary>
    ///     Validates that the fixed underlying type of an enumeration is kept as written when an attribute precedes the
    ///     name or a comment separates the name from the enum-base, and that no type is shown when none is written.
    /// </summary>
    /// <remarks>
    ///     An attribute-specifier-seq is only allowed before the enumeration name (clang rejects one between the name
    ///     and the enum-base), so a comment is what may separate the name from the <c>:</c>. clang reports
    ///     <c>unsigned int</c> for <c>unsigned</c> and <c>int</c> for every scoped enumeration, so only reading the
    ///     header past the comment gives the written type, or no type.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_EnumBaseAfterAttributeOrComment_ReturnsWrittenUnderlyingType()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief The enumerations.
            namespace enums {
            /// @brief Unscoped with an attribute before the name.
            enum [[deprecated]] Legacy : unsigned { L1 };
            /// @brief Scoped with an attribute before the name and a comment before the enum-base.
            enum class [[deprecated]] Tagged /* storage */ : unsigned { T1 };
            /// @brief Scoped with a line comment before the enum-base.
            enum class Commented // the storage type
                : unsigned { C1 };
            /// @brief Scoped with an attribute and a comment but no enum-base.
            enum class [[deprecated]] Plain /* no base */ { P1 };
            }
            """;

        // Act
        var enums = ParseInlineHeader(header).Namespaces
            .Single(ns => ns.QualifiedName == "enums").Enums
            .ToDictionary(e => e.Name, StringComparer.Ordinal);

        // Assert: the type as written past the attribute and comments; none when no enum-base follows
        Assert.Equal("unsigned", enums["Legacy"].UnderlyingType);
        Assert.Equal("unsigned", enums["Tagged"].UnderlyingType);
        Assert.Equal("unsigned", enums["Commented"].UnderlyingType);
        Assert.Null(enums["Plain"].UnderlyingType);

        // Assert: the attributes are still read from the declaration
        Assert.Equal(["deprecated"], enums["Tagged"].Attributes);
        Assert.Equal(["deprecated"], enums["Plain"].Attributes);
        Assert.Empty(enums["Commented"].Attributes);
    }

    /// <summary>Validates that an inline namespace is marked inline and its enclosing namespace is not.</summary>
    [Fact]
    public void ClangAstParser_Parse_InlineNamespace_MarkedInline()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var namespaces = ParseDeclarationFixture();

        // Assert
        Assert.True(namespaces["fixtures::declarations::v1"].IsInline);
        Assert.False(namespaces["fixtures::declarations"].IsInline);
    }

    /// <summary>
    ///     Validates that an unnamed record or enumeration named by a <c>typedef</c> is marked typedef-named, at
    ///     namespace scope and in a class.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TypedefNamedTags_MarkedTypedefNamed()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("TypedefRecordFixtures.h");
        var host = fixturesNs.Classes.Single(c => c.Name == "TypedefRecordHost");

        // Assert
        Assert.True(fixturesNs.Classes.Single(c => c.Name == "point_t").IsTypedefNamed);
        Assert.Equal("union", fixturesNs.Classes.Single(c => c.Name == "number_t").ClassKey);
        Assert.True(fixturesNs.Enums.Single(e => e.Name == "power_mode_t").IsTypedefNamed);
        Assert.True(host.NestedClasses.Single(c => c.Name == "cell_t").IsTypedefNamed);
        Assert.True(host.Enums.Single(e => e.Name == "cell_kind_t").IsTypedefNamed);
        Assert.False(host.IsTypedefNamed);
    }

    /// <summary>Parses the C++20 declaration fixture header and returns its <c>fixtures::declarations</c> namespace.</summary>
    /// <returns>The namespace of <c>include-cpp20/fixtures/DeclarationCpp20Fixtures.h</c>.</returns>
    private static CppNamespaceDecl ParseCpp20DeclarationFixture()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures20",
            PublicIncludeRoots = [FixturePaths.GetCpp20FixtureIncludeDir()],
            CppStandard = "c++20",
        };
        var header = Path.Join(FixturePaths.GetCpp20FixtureNamespaceDir(), "DeclarationCpp20Fixtures.h");
        var result = ClangAstParser.Parse([header], options);
        Assert.Empty(result.Errors);
        return result.Namespaces.Single(ns => ns.QualifiedName == "fixtures::declarations");
    }

    /// <summary>
    ///     Validates that a C++23 explicit object parameter (deducing <c>this</c>) is marked, in a member function
    ///     template and a plain member function, and an ordinary parameter is not.
    /// </summary>
    /// <remarks>
    ///     Explicit object parameters need clang 18 or later; the test is skipped when the installed clang (such as an
    ///     older Apple clang) reports errors for the header.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ExplicitObjectParameter_MarksParameter()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief A record whose members deduce this.
            struct Deducing {
                /// @brief Returns the object.
                template <typename Self>
                auto &&get(this Self &&self) { return self; }
                /// @brief Returns one.
                int val(this Deducing d) { return 1; }
                /// @brief Returns its argument.
                int plain(int x) { return x; }
            };
            """;

        // Act: an older clang rejects the standard or the header
        CppCompilationResult? result = null;
        try
        {
            result = ParseInlineHeader(header, "c++2b");
        }
        catch (InvalidOperationException)
        {
            // clang did not accept the language standard; skipped below
        }

        if (result == null || result.Errors.Count > 0)
        {
            Assert.Skip("The installed clang does not support explicit object parameters.");
        }

        var members = result.Namespaces.SelectMany(ns => ns.Classes).Single(c => c.Name == "Deducing").Members.ToDictionary(m => m.Name, StringComparer.Ordinal);

        // Assert
        Assert.True(Assert.Single(members["get"].Parameters).IsExplicitObject);
        Assert.Equal("auto &&", members["get"].ReturnTypeName);
        Assert.True(Assert.Single(members["val"].Parameters).IsExplicitObject);
        Assert.False(Assert.Single(members["plain"].Parameters).IsExplicitObject);
    }

    /// <summary>
    ///     Validates that the requires-clauses of function, class, alias, and variable templates and the trailing
    ///     requires-clauses of free and member functions are returned as written, a two-line one joined to one line.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_RequiresClauses_ReturnsLeadingAndTrailingAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var ns = ParseCpp20DeclarationFixture();
        var functions = ns.FreeFunctions.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var box = ns.Classes.Single(c => c.Name == "Box");

        // Assert: leading requires-clauses
        Assert.Equal("Sized<T>", functions["copy"].RequiresClause);
        Assert.Equal("Sized<T> && Sized<U>", functions["same_size"].RequiresClause);
        Assert.Equal("Sized<T>", box.RequiresClause);
        Assert.Equal("Sized<T>", ns.TypeAliases.Single(a => a.Name == "BoxOf").RequiresClause);
        Assert.Equal("Sized<T>", ns.Variables.Single(v => v.Name == "is_boxable").RequiresClause);

        // Assert: trailing requires-clauses
        Assert.Equal("(sizeof(T) > 1)", functions["sink"].TrailingRequiresClause);
        Assert.Equal("(sizeof(U) > 1)", box.Members.Single(m => m.Name == "put").TrailingRequiresClause);

        // Assert: each clause only where it is written
        Assert.Null(functions["copy"].TrailingRequiresClause);
        Assert.Null(functions["sink"].RequiresClause);
        Assert.Null(functions["mixed"].RequiresClause);
    }

    /// <summary>
    ///     Validates that the template parameters clang invents for the <c>auto</c> parameters of an abbreviated
    ///     function template are not returned, while a written template parameter of the same function is.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_AbbreviatedFunctionTemplate_OmitsImplicitTemplateParameters()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var ns = ParseCpp20DeclarationFixture();
        var functions = ns.FreeFunctions.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var take = ns.Classes.Single(c => c.Name == "Box").Members.Single(m => m.Name == "take");

        // Assert
        Assert.Empty(functions["abbreviated"].TemplateParams);
        Assert.Equal("Sized auto", Assert.Single(functions["abbreviated"].Parameters).TypeName);
        Assert.Equal("T", Assert.Single(functions["mixed"].TemplateParams).Name);
        Assert.Empty(take.TemplateParams);
    }

    /// <summary>
    ///     Validates that an explicit specialization of a function template is marked as one, with its template
    ///     arguments as written and no template parameters, and the primary template is not.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FunctionTemplateSpecialization_ReturnsTemplateArguments()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var maxOf = ParseDeclarationFixture()["fixtures::declarations"].FreeFunctions.Where(f => f.Name == "max_of").ToList();
        var primary = maxOf.Single(f => !f.IsSpecialization);
        var specialization = maxOf.Single(f => f.IsSpecialization);

        // Assert
        Assert.Equal("<int>", specialization.TemplateArguments);
        Assert.Empty(specialization.TemplateParams);
        Assert.True(specialization.IsConstexpr);
        Assert.Equal("const int &", specialization.ReturnTypeName);
        Assert.Null(primary.TemplateArguments);
        Assert.Equal("T", Assert.Single(primary.TemplateParams).Name);
    }

    /// <summary>
    ///     Validates that explicitly defaulted functions are marked defaulted, a deleted one is not, and a defaulted
    ///     constructor that is only implicitly <c>constexpr</c> is not marked <c>constexpr</c>.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DefaultedFunctions_MarkedDefaulted()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var members = ParseDeclarationFixture()["fixtures::declarations"].Classes.Single(c => c.Name == "Defaults").Members;
        var ordered = ParseCpp20DeclarationFixture().Classes.Single(c => c.Name == "Ordered").Members;
        var defaultConstructor = members.Single(m => m.IsConstructor && m.Parameters.Count == 0);
        var moveConstructor = members.Single(m => m.IsConstructor && m.Parameters.Count == 1);
        var assignment = members.Single(m => m.Name == "operator=");

        // Assert
        Assert.True(defaultConstructor.IsDefaulted);
        Assert.False(defaultConstructor.IsConstexpr);
        Assert.True(moveConstructor.IsDefaulted);
        Assert.True(assignment.IsDeleted);
        Assert.False(assignment.IsDefaulted);
        Assert.All(ordered, member => Assert.True(member.IsDefaulted));
        Assert.All(ordered, member => Assert.False(member.IsConstexpr));
    }

    /// <summary>
    ///     Validates that placeholder return types (<c>auto</c>, <c>decltype(auto)</c>, <c>const auto &amp;</c>, and a
    ///     defaulted <c>auto operator&lt;=&gt;</c>) are returned as declared, not as clang deduced them, and other
    ///     return types are unchanged.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DeducedReturnTypes_ReturnedAsDeclared()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var ns = ParseDeclarationFixture()["fixtures::declarations"];
        var members = ns.Classes.Single(c => c.Name == "Defaults").Members.Where(m => !m.IsConstructor).ToDictionary(m => m.Name, StringComparer.Ordinal);
        var functions = ns.FreeFunctions.Where(f => f.Name != "max_of").ToDictionary(f => f.Name, StringComparer.Ordinal);
        var spaceship = ParseCpp20DeclarationFixture().Classes.Single(c => c.Name == "Ordered").Members.Single(m => m.Name == "operator<=>");

        // Assert
        Assert.Equal("auto", members["deduced"].ReturnTypeName);
        Assert.Equal("decltype(auto)", members["forward"].ReturnTypeName);
        Assert.Equal("const auto &", members["first"].ReturnTypeName);
        Assert.Equal("int", members["twice"].ReturnTypeName);
        Assert.Equal("auto", functions["deduced"].ReturnTypeName);
        Assert.Equal("decltype(auto)", functions["forward_ref"].ReturnTypeName);
        Assert.Equal("auto", spaceship.ReturnTypeName);
    }

    /// <summary>
    ///     Validates that the <c>inline</c>, <c>constexpr</c>, and <c>consteval</c> specifiers of functions are
    ///     returned only where they are written.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FunctionSpecifiers_ReturnsWrittenSpecifiersOnly()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var ns = ParseDeclarationFixture()["fixtures::declarations"];
        var members = ns.Classes.Single(c => c.Name == "Defaults").Members.Where(m => !m.IsConstructor).ToDictionary(m => m.Name, StringComparer.Ordinal);
        var functions = ns.FreeFunctions.Where(f => !f.IsSpecialization).ToDictionary(f => f.Name, StringComparer.Ordinal);
        var answer = ParseCpp20DeclarationFixture().FreeFunctions.Single(f => f.Name == "answer");

        // Assert
        Assert.True(members["twice"].IsStatic && members["twice"].IsConstexpr);
        Assert.True(members["count"].IsInline);
        Assert.False(members["count"].IsConstexpr);
        Assert.False(members["deduced"].IsInline);
        Assert.True(functions["max_of"].IsConstexpr);
        Assert.True(functions["deduced"].IsInline);
        Assert.False(functions["deduced"].IsConstexpr);
        Assert.True(answer.IsConsteval);
        Assert.False(answer.IsConstexpr);
    }

    /// <summary>
    ///     Validates that the specifiers and placeholder return type of a function are read past a leading standard or
    ///     GNU attribute and past an empty macro, that an <c>inline</c> a macro produces is seen, and that a keyword
    ///     inside a comment or an attribute argument does not count.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FunctionHeadsWithAttributesAndMacros_ReadAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            #define FIXTURE_API
            #define FIXTURE_EXPORT(x)
            #define FIXTURE_INLINE inline
            /// @brief A.
            [[nodiscard]] constexpr auto attributed() { return 1; }
            /// @brief B.
            FIXTURE_API constexpr auto exported() { return 2; }
            /// @brief C.
            FIXTURE_EXPORT(1) inline decltype(auto) wrapped(int &x) { return (x); }
            /// @brief D.
            __attribute__((always_inline)) inline auto gnu() { return 3; }
            /// @brief E.
            FIXTURE_INLINE auto macro_inline() { return 5; }
            /// @brief F.
            constexpr /* auto */ int commented() { return 4; }
            /// @brief G.
            [[deprecated("use constexpr auto")]] inline auto old() { return 6; }
            """;

        // Act
        var functions = ParseInlineHeader(header).Namespaces.SelectMany(ns => ns.FreeFunctions).ToDictionary(f => f.Name, StringComparer.Ordinal);

        // Assert
        Assert.Equal(("auto", true, false), (functions["attributed"].ReturnTypeName, functions["attributed"].IsConstexpr, functions["attributed"].IsInline));
        Assert.Equal(("auto", true, false), (functions["exported"].ReturnTypeName, functions["exported"].IsConstexpr, functions["exported"].IsInline));
        Assert.Equal(("decltype(auto)", false, true), (functions["wrapped"].ReturnTypeName, functions["wrapped"].IsConstexpr, functions["wrapped"].IsInline));
        Assert.Equal(("auto", false, true), (functions["gnu"].ReturnTypeName, functions["gnu"].IsConstexpr, functions["gnu"].IsInline));
        Assert.Equal(("auto", false, true), (functions["macro_inline"].ReturnTypeName, functions["macro_inline"].IsConstexpr, functions["macro_inline"].IsInline));
        Assert.Equal(("int", true, false), (functions["commented"].ReturnTypeName, functions["commented"].IsConstexpr, functions["commented"].IsInline));
        Assert.Equal(("auto", false, true), (functions["old"].ReturnTypeName, functions["old"].IsConstexpr, functions["old"].IsInline));
    }

    /// <summary>
    ///     Validates that a <c>constexpr</c> or <c>consteval</c> a macro produces is returned on a function and a
    ///     variable, while a macro expanding to nothing, a keyword in an inactive <c>#if</c> branch, and the implicit
    ///     <c>constexpr</c> of a defaulted constructor give none.
    /// </summary>
    /// <remarks>
    ///     Regression test: every <c>FMT_CONSTEXPR</c> function was shown without <c>constexpr</c>, and a keyword in an
    ///     inactive branch of the head was shown as declared.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MacroProducedSpecifiers_ReturnedAsDeclared()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            #define SPEC_CONSTEXPR constexpr
            #define SPEC_CONSTEVAL consteval
            #define SPEC_NOTHING
            #define SPEC_INLINE inline
            /// @brief Twice.
            SPEC_CONSTEXPR auto twice(int x) -> int { return 2 * x; }
            /// @brief Thrice.
            SPEC_INLINE SPEC_CONSTEXPR int thrice(int x) { return 3 * x; }
            /// @brief Answer.
            SPEC_CONSTEVAL int answer() { return 42; }
            /// @brief Plain.
            SPEC_NOTHING int plain() { return 1; }
            /// @brief Branch.
            inline
            #if defined(SPEC_NEVER)
            constexpr
            #endif
            int branch() { return 4; }
            /// @brief Widget.
            struct widget {
                /// @brief Creates.
                widget() = default;
            };
            /// @brief Limit.
            SPEC_CONSTEXPR int limit = 3;
            """;

        // Act
        var result = ParseInlineHeader(header, "c++20");
        var functions = result.Namespaces.SelectMany(ns => ns.FreeFunctions).ToDictionary(f => f.Name, StringComparer.Ordinal);
        var constructor = result.Namespaces.SelectMany(ns => ns.Classes).Single(c => c.Name == "widget").Members.Single(m => m.IsConstructor);
        var limit = result.Namespaces.SelectMany(ns => ns.Variables).Single(v => v.Name == "limit");

        // Assert: (constexpr, consteval, inline)
        Assert.Equal((true, false, false), (functions["twice"].IsConstexpr, functions["twice"].IsConsteval, functions["twice"].IsInline));
        Assert.Equal((true, false, true), (functions["thrice"].IsConstexpr, functions["thrice"].IsConsteval, functions["thrice"].IsInline));
        Assert.Equal((false, true, false), (functions["answer"].IsConstexpr, functions["answer"].IsConsteval, functions["answer"].IsInline));
        Assert.Equal((false, false, false), (functions["plain"].IsConstexpr, functions["plain"].IsConsteval, functions["plain"].IsInline));
        Assert.Equal((false, false, true), (functions["branch"].IsConstexpr, functions["branch"].IsConsteval, functions["branch"].IsInline));
        Assert.False(constructor.IsConstexpr);
        Assert.True(limit.IsConstexpr);
    }

    /// <summary>
    ///     Validates that the specifiers of data members and namespace-scope variables are the ones written: a
    ///     <c>static constexpr</c> member is not marked <c>inline</c> though clang reports it so, <c>mutable</c>,
    ///     <c>thread_local</c>, and <c>constinit</c> are kept, a bit-field keeps its width as written, a placeholder
    ///     type is kept as written with its initializer, and a namespace-scope <c>static</c> function is marked static.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DeclarationSpecifiers_ReturnsWrittenSpecifiersOnly()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            /// @brief S.
            struct S {
                /// @brief A.
                static inline int label = 1;
                /// @brief B.
                static constexpr int max_value = 100;
                /// @brief C.
                mutable int cache;
                /// @brief D.
                unsigned flags : 2 + 1;
                /// @brief E.
                static thread_local int per_thread;
                /// @brief F.
                static constinit inline int count = 7;
            };
            /// @brief T.
            template <int V>
            struct T {
                /// @brief G.
                static constexpr auto value = V;
            };
            /// @brief H.
            constinit int counter = 0;
            /// @brief I.
            inline thread_local int g_per_thread = 0;
            /// @brief J.
            static inline int internal() { return 1; }
            }
            """;

        // Act
        var lib = ParseInlineHeader(header, "c++20").Namespaces.Single(ns => ns.QualifiedName == "lib");
        var fields = lib.Classes.Single(c => c.Name == "S").Fields.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var value = lib.Classes.Single(c => c.Name == "T").Fields.Single();
        var variables = lib.Variables.ToDictionary(v => v.Name, StringComparer.Ordinal);

        // Assert: data members
        Assert.Equal((true, true, false), (fields["label"].IsStatic, fields["label"].IsInline, fields["label"].IsConstexpr));
        Assert.Equal((true, false, true), (fields["max_value"].IsStatic, fields["max_value"].IsInline, fields["max_value"].IsConstexpr));
        Assert.True(fields["cache"].IsMutable);
        Assert.Equal("2 + 1", fields["flags"].BitWidth);
        Assert.Null(fields["cache"].BitWidth);
        Assert.True(fields["per_thread"].IsThreadLocal);
        Assert.Equal((true, true, "7"), (fields["count"].IsConstinit, fields["count"].IsInline, fields["count"].Value));
        Assert.Equal(("auto", true, "V"), (value.TypeName, value.IsConstexpr, value.Value));

        // Assert: namespace scope
        Assert.Equal((true, "0"), (variables["counter"].IsConstinit, variables["counter"].Value));
        Assert.Equal((true, true), (variables["g_per_thread"].IsThreadLocal, variables["g_per_thread"].IsInline));
        Assert.True(lib.FreeFunctions.Single(f => f.Name == "internal").IsStatic);
    }

    /// <summary>
    ///     Validates that the standard attributes of functions, data members, variables, classes, and enumerations are
    ///     read from their attribute nodes, as written in the standard form or as the standard attribute a GNU
    ///     spelling stands for, with the message of <c>deprecated</c>.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_Attributes_ReturnsSpellingsAndDeprecationMessage()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            /// @brief A.
            [[nodiscard]] int value();
            /// @brief B.
            [[nodiscard("why")]] int why();
            /// @brief C.
            [[noreturn]] void fail();
            /// @brief D.
            [[deprecated("use \"value\"")]] int legacy();
            /// @brief E.
            [[deprecated]] int oldest();
            /// @brief F.
            __attribute__((warn_unused_result)) int gnu();
            /// @brief G.
            int plain();
            /// @brief H.
            struct [[deprecated("use S2")]] S {
                /// @brief I.
                [[maybe_unused]] int spare;
            };
            /// @brief J.
            enum class [[deprecated]] E { A };
            /// @brief K.
            [[maybe_unused]] inline int g_spare = 0;
            }
            """;

        // Act
        var lib = ParseInlineHeader(header, "c++20").Namespaces.Single(ns => ns.QualifiedName == "lib");
        var functions = lib.FreeFunctions.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var cls = lib.Classes.Single();

        // Assert: functions
        Assert.Equal(["nodiscard"], functions["value"].Attributes);
        Assert.Equal(["nodiscard(\"why\")"], functions["why"].Attributes);
        Assert.Equal(["noreturn"], functions["fail"].Attributes);
        Assert.Equal(["deprecated(\"use \\\"value\\\"\")"], functions["legacy"].Attributes);
        Assert.Equal("use \"value\"", functions["legacy"].DeprecationMessage);
        Assert.Equal(["deprecated"], functions["oldest"].Attributes);
        Assert.Equal(string.Empty, functions["oldest"].DeprecationMessage);
        Assert.Equal(["nodiscard"], functions["gnu"].Attributes);
        Assert.Empty(functions["plain"].Attributes);
        Assert.Null(functions["plain"].DeprecationMessage);

        // Assert: other declarations
        Assert.Equal(["deprecated(\"use S2\")"], cls.Attributes);
        Assert.Equal("use S2", cls.DeprecationMessage);
        Assert.Equal(["maybe_unused"], cls.Fields.Single().Attributes);
        Assert.Equal(["deprecated"], lib.Enums.Single().Attributes);
        Assert.Equal(["maybe_unused"], lib.Variables.Single().Attributes);
    }

    /// <summary>
    ///     Validates that the literal value of a constant is read as written in the header (<c>3.14159</c>,
    ///     <c>0x10</c>), not as clang prints it, and that a computed value is still not shown.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LiteralValues_ReadAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            /// @brief A.
            inline constexpr double pi = 3.14159;
            /// @brief B.
            inline constexpr unsigned mask = 0x10;
            /// @brief C.
            inline constexpr int computed = 2 * 21;
            /// @brief S.
            struct S {
                /// @brief D.
                static constexpr double e = 2.71828;
                /// @brief E.
                static constexpr int neg = -0x1;
            };
            }
            """;

        // Act
        var lib = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "lib");
        var variables = lib.Variables.ToDictionary(v => v.Name, StringComparer.Ordinal);
        var fields = lib.Classes.Single().Fields.ToDictionary(f => f.Name, StringComparer.Ordinal);

        // Assert
        Assert.Equal("3.14159", variables["pi"].Value);
        Assert.Equal("0x10", variables["mask"].Value);
        Assert.Null(variables["computed"].Value);
        Assert.Equal("2.71828", fields["e"].Value);
        Assert.Equal("-0x1", fields["neg"].Value);
    }

    /// <summary>
    ///     Validates that a namespace-scope <c>inline constexpr</c> variable is returned with its type,
    ///     qualifiers, literal value, and doc comment.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_NamespaceVariable_ReturnsQualifiersAndValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        var variable = Assert.Single(fixturesNs.Variables, v => v.Name == "MaxWidgets");
        Assert.Equal("const int", variable.TypeName);
        Assert.True(variable.IsConstexpr);
        Assert.True(variable.IsInline);
        Assert.Null(variable.StorageClass);
        Assert.Equal("16", variable.Value);
        Assert.Equal("The largest number of widgets a panel can hold.", variable.Doc?.Summary);
    }

    /// <summary>Validates that an <c>extern</c> variable is returned with its storage class and no value.</summary>
    [Fact]
    public void ClangAstParser_Parse_ExternVariable_ReturnsStorageClass()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        var variable = Assert.Single(fixturesNs.Variables, v => v.Name == "WidgetCounter");
        Assert.Equal("extern", variable.StorageClass);
        Assert.False(variable.IsConstexpr);
        Assert.Null(variable.Value);
    }

    /// <summary>
    ///     Validates that the value of a constexpr variable is not shown when its initializer is
    ///     computed or when its literal is longer than 64 characters.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ComputedAndLongLiteralVariables_HaveNullValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        Assert.Null(fixturesNs.Variables.Single(v => v.Name == "ComputedWidgets").Value);
        Assert.Null(fixturesNs.Variables.Single(v => v.Name == "LongBanner").Value);
        Assert.Equal("\"widget\"", fixturesNs.Variables.Single(v => v.Name == "DefaultWidgetName").Value);
    }

    /// <summary>
    ///     Validates that a constexpr field keeps a literal value longer than 64 characters, because the
    ///     length limit applies to namespace-scope variables only.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FixtureHeaders_ConstexprLongStringField_KeepsFullValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        var field = Assert.Single(fixturesNs.Classes.Single(c => c.Name == "VarHost").Fields, f => f.Name == "LongFieldBanner");
        Assert.Equal("\"This field banner text is deliberately longer than sixty-four characters.\"", field.Value);
    }

    /// <summary>Validates that a variable template is returned with its template parameters and doc comment.</summary>
    [Fact]
    public void ClangAstParser_Parse_VariableTemplate_ReturnsTemplateParameters()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        var variable = Assert.Single(fixturesNs.Variables, v => v.Name == "Pi");
        Assert.Equal("T", Assert.Single(variable.TemplateParams).Name);
        Assert.Equal("The value of pi in the requested type.", variable.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that the out-of-line definition of a static data member is not returned as a
    ///     namespace variable, while the member stays a field of its class.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_OutOfLineStaticMemberDefinition_IsNotVariable()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        Assert.DoesNotContain(fixturesNs.Variables, v => v.Name == "count");
        Assert.Contains(fixturesNs.Classes.Single(c => c.Name == "VarHost").Fields, f => f.Name == "count");
    }

    /// <summary>Validates that a <c>[[deprecated]]</c> variable is returned marked deprecated.</summary>
    [Fact]
    public void ClangAstParser_Parse_DeprecatedVariable_IsMarkedDeprecated()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariableFixtures.h");

        // Assert
        Assert.True(fixturesNs.Variables.Single(v => v.Name == "OldMaxWidgets").IsDeprecated);
        Assert.False(fixturesNs.Variables.Single(v => v.Name == "MaxWidgets").IsDeprecated);
    }

    /// <summary>Validates that a <c>typedef</c> is returned as a type alias with its underlying type and doc comment.</summary>
    [Fact]
    public void ClangAstParser_Parse_Typedef_ReturnsTypeAlias()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("TypeAliasFixtures.h");

        // Assert
        var alias = Assert.Single(fixturesNs.TypeAliases, a => a.Name == "callback_t");
        Assert.Equal("void (*)(int)", alias.UnderlyingTypeName);
        Assert.Empty(alias.TemplateParams);
        Assert.Equal("A callback that receives an event code.", alias.Doc?.Summary);
    }

    /// <summary>Validates that an alias template is returned with its template parameters and doc comment.</summary>
    [Fact]
    public void ClangAstParser_Parse_AliasTemplate_ReturnsTemplateParameters()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("TypeAliasFixtures.h");

        // Assert
        var alias = Assert.Single(fixturesNs.TypeAliases, a => a.Name == "vec_t");
        Assert.Equal("std::vector<T>", alias.UnderlyingTypeName);
        Assert.Equal("T", Assert.Single(alias.TemplateParams).Name);
        Assert.Equal("A growable list of items of one type.", alias.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that the implicit builtin typedefs clang declares in every translation unit
    ///     (such as <c>__int128_t</c> and <c>__builtin_va_list</c>) are never returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TypedefFixture_OmitsImplicitBuiltinTypedefs()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var header = Path.Join(FixturePaths.GetFixtureNamespaceDir(), "TypeAliasFixtures.h");

        // Act
        var result = ClangAstParser.Parse([header], BuildOptions());

        // Assert
        var aliasNames = result.Namespaces.SelectMany(ns => ns.TypeAliases).Select(a => a.Name).ToList();
        Assert.Contains("callback_t", aliasNames);
        Assert.DoesNotContain(aliasNames, name => name.StartsWith("__", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a function declared in a global <c>extern "C"</c> block is returned in the
    ///     global namespace with its doc comment.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ExternCBlock_FunctionBelongsToGlobalNamespace()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        var header = Path.Join(FixturePaths.GetFixtureNamespaceDir(), "ExternCFixtures.h");

        // Act
        var result = ClangAstParser.Parse([header], BuildOptions());

        // Assert
        Assert.Empty(result.Errors);
        var globalNs = Assert.Single(result.Namespaces, ns => ns.QualifiedName.Length == 0);
        var function = Assert.Single(globalNs.FreeFunctions, f => f.Name == "device_init");
        Assert.Equal("Initializes the device.", function.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that declarations in an <c>extern "C"</c> block inside a namespace, in an
    ///     <c>extern "C++"</c> block nested in it, and in a brace-less linkage specification belong to
    ///     the enclosing namespace.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_NestedLinkageBlocks_MembersBelongToEnclosingNamespace()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("ExternCFixtures.h");

        // Assert
        Assert.Contains(fixturesNs.Classes, c => c.Name == "CLinkageRecord");
        Assert.Contains(fixturesNs.FreeFunctions, f => f.Name == "cpp_inside");
        Assert.Contains(fixturesNs.FreeFunctions, f => f.Name == "c_single");
    }

    /// <summary>Parses <c>ClassScopeFixtures.h</c> and returns its <c>ScopedValue</c> struct.</summary>
    /// <returns>The parsed <c>ScopedValue</c> class.</returns>
    private static CppClass ParseScopedValue() =>
        ParseFixtureHeader("ClassScopeFixtures.h").Classes.Single(c => c.Name == "ScopedValue");

    /// <summary>Validates that a public nested enum is returned with its values, while a protected one is not.</summary>
    [Fact]
    public void ClangAstParser_Parse_NestedEnum_ReturnsPublicEnumOnly()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var taggedValue = ParseScopedValue();

        // Assert
        var kind = Assert.Single(taggedValue.Enums);
        Assert.Equal("Kind", kind.Name);
        Assert.Equal(["Integer", "Double"], kind.Values.Select(v => v.Name));
        Assert.Equal("The kinds of value.", kind.Doc?.Summary);
    }

    /// <summary>Validates that public class-scope <c>typedef</c> and <c>using</c> aliases are returned, and a protected one is not.</summary>
    [Fact]
    public void ClangAstParser_Parse_ClassScopeTypedef_ReturnsPublicAliases()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var taggedValue = ParseScopedValue();

        // Assert
        var intType = Assert.Single(taggedValue.TypeAliases, a => a.Name == "int_type");
        Assert.Equal("int", intType.UnderlyingTypeName);
        Assert.Contains(taggedValue.TypeAliases, a => a.Name == "size_type");
        Assert.DoesNotContain(taggedValue.TypeAliases, a => a.Name == "protected_type");
    }

    /// <summary>
    ///     Validates that the members of an anonymous union are fields of the enclosing class with
    ///     their doc comments, that the members of a private anonymous struct are private fields, and
    ///     that a named field of an unnamed struct type stays one field.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_AnonymousMembers_FlattenedIntoEnclosingClass()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var taggedValue = ParseScopedValue();

        // Assert
        var i = Assert.Single(taggedValue.Fields, f => f.Name == "i");
        Assert.Equal(CppAccessibility.Public, i.Accessibility);
        Assert.Equal("The integer value.", i.Doc?.Summary);
        Assert.Equal(CppAccessibility.Public, taggedValue.Fields.Single(f => f.Name == "d").Accessibility);
        Assert.Equal(CppAccessibility.Private, taggedValue.Fields.Single(f => f.Name == "hidden").Accessibility);
        Assert.Contains(taggedValue.Fields, f => f.Name == "named");
        Assert.DoesNotContain(taggedValue.Fields, f => f.Name == "x");
        Assert.DoesNotContain(taggedValue.Fields, f => string.IsNullOrEmpty(f.Name));
    }

    /// <summary>
    ///     Validates that explicit and partial class template specializations are returned next to the
    ///     primary template, named with their template arguments as written, and that an explicit
    ///     instantiation is not returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClassTemplateSpecializations_ReturnsExplicitAndPartialOnly()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("SpecializationFixtures.h");

        // Assert
        var primary = Assert.Single(fixturesNs.Classes, c => c.Name == "traits");
        Assert.False(primary.IsSpecialization);
        var explicitSpecialization = Assert.Single(fixturesNs.Classes, c => c.Name == "traits<int>");
        Assert.True(explicitSpecialization.IsSpecialization);
        Assert.Empty(explicitSpecialization.TemplateParams);
        Assert.Equal("Describes int.", explicitSpecialization.Doc?.Summary);
        var partial = Assert.Single(fixturesNs.Classes, c => c.Name == "traits<T *>");
        Assert.Equal("T", Assert.Single(partial.TemplateParams).Name);
        Assert.Contains(fixturesNs.Classes, c => c.Name == "traits<traits<int>>");
        Assert.DoesNotContain(fixturesNs.Classes, c => c.Name == "traits<long>");
    }

    /// <summary>
    ///     Validates that using-declarations bring the named base methods and field into the derived
    ///     class with the using-declaration's access, and that the methods take the using-declaration's
    ///     comment while the field keeps its own.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UsingDeclarations_AddBaseMembersWithUsingAccess()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("SpecializationFixtures.h").Classes.Single(c => c.Name == "UsingDerived");

        // Assert
        var runs = derived.Members.Where(m => m.Name == "run").ToList();
        Assert.Equal(2, runs.Count);
        Assert.All(runs, m => Assert.Equal(CppAccessibility.Public, m.Accessibility));
        Assert.All(runs, m => Assert.Equal("Runs, exposed from the base class.", m.Doc?.Summary));
        Assert.Contains(runs, m => m.Parameters.Count == 1 && m.Parameters[0].Name == "count");
        var value = Assert.Single(derived.Fields, f => f.Name == "value");
        Assert.Equal(CppAccessibility.Public, value.Accessibility);
        Assert.Equal("The stored value.", value.Doc?.Summary);
    }

    /// <summary>Parses <c>include-cpp20/fixtures/TemplateParamFixtures.h</c> with <c>c++20</c> and returns its <c>fixtures</c> namespace.</summary>
    /// <returns>The <c>fixtures</c> namespace of the parse result.</returns>
    private static CppNamespaceDecl ParseTemplateParamFixture() => ParseCpp20FixtureHeader("TemplateParamFixtures.h");

    /// <summary>Parses one header under <c>include-cpp20/fixtures/</c> with <c>c++20</c> and returns its <c>fixtures</c> namespace.</summary>
    /// <param name="headerFileName">The header file name.</param>
    /// <returns>The <c>fixtures</c> namespace of the parse result.</returns>
    private static CppNamespaceDecl ParseCpp20FixtureHeader(string headerFileName)
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures20",
            PublicIncludeRoots = [FixturePaths.GetCpp20FixtureIncludeDir()],
            CppStandard = "c++20",
        };
        var header = Path.Join(FixturePaths.GetCpp20FixtureNamespaceDir(), headerFileName);
        var result = ClangAstParser.Parse([header], options);
        Assert.Empty(result.Errors);
        return result.Namespaces.Single(ns => ns.QualifiedName == "fixtures");
    }

    /// <summary>
    ///     Validates that class template parameters are recorded as written (class or typename,
    ///     constraint, non-type type, template template, default, and pack) with their <c>@tparam</c> docs.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TemplateParameters_RecordedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var buffer = ParseTemplateParamFixture().Classes.Single(c => c.Name == "Buffer");

        // Assert
        Assert.Equal(
            ["class T", "unsigned long N = 4", "Integral I = int", "template <typename> class C = Box", "typename... Ts"],
            buffer.TemplateParams.Select(p => p.Declaration));
        Assert.Equal(["T", "N", "I", "C", "Ts"], buffer.TemplateParams.Select(p => p.Name));
        Assert.True(buffer.TemplateParams[4].IsPack);
        Assert.False(buffer.TemplateParams[0].IsPack);
        Assert.Equal(["T", "N"], buffer.Doc!.TemplateParams.Select(p => p.Name));
        Assert.Equal("The capacity.", buffer.Doc.TemplateParams[1].Description);
    }

    /// <summary>Validates that a function template records its template parameters and <c>@tparam</c> doc.</summary>
    [Fact]
    public void ClangAstParser_Parse_FunctionTemplate_RecordsTemplateParametersAndDocs()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var larger = ParseTemplateParamFixture().FreeFunctions.Single(f => f.Name == "larger");

        // Assert
        Assert.Equal("typename T", Assert.Single(larger.TemplateParams).Declaration);
        Assert.Equal("The value type.", Assert.Single(larger.Doc!.TemplateParams).Description);
    }

    /// <summary>Validates that unnamed template parameters are kept with an empty name and their declaration.</summary>
    [Fact]
    public void ClangAstParser_Parse_UnnamedTemplateParameters_AreKept()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var tag = ParseTemplateParamFixture().Classes.Single(c => c.Name == "UnnamedTag");

        // Assert
        Assert.Equal(["typename", "int = 0"], tag.TemplateParams.Select(p => p.Declaration));
        Assert.All(tag.TemplateParams, p => Assert.Empty(p.Name));
    }

    /// <summary>
    ///     Validates that a template parameter whose default ends in a <c>&gt;</c> that clang splits from a
    ///     <c>&gt;&gt;</c> token keeps its default as written, nested or not, also with a real <c>&gt;&gt;</c>, a
    ///     comparison, or a literal holding <c>&gt;</c> inside it, and with a comment before the name.
    /// </summary>
    /// <remarks>
    ///     Regression test: clang records the split <c>&gt;</c> in its scratch space like a macro expansion, so the
    ///     declaration was rebuilt without its default (<c>typename A</c> for <c>typename A = box&lt;int&gt;</c>).
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_TemplateParameterDefaultsEndingInSplitAngles_RecordedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: each default closes on the first '>' of a '>>' token
        const string header = """
            #pragma once
            namespace split {
            template <typename T> struct box {};
            /// @brief One.
            template <typename A = box<int>> struct one {};
            /// @brief Nested.
            template <typename A = box<box<box<int>>>> struct nested {};
            /// @brief Tight.
            template <typename T, typename A = box<T>>struct tight {};
            /// @brief Shifted.
            template <typename A = box<decltype(1 >> 2)>> struct shifted {};
            /// @brief Compared.
            template <int /* = 9 */ N = (1 > 2), typename S = box<char>> struct compared {};
            /// @brief Literal.
            template <char C = '>', typename A = box<decltype(">>")>> struct literal {};
            }
            """;

        // Act
        var classes = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "split").Classes
            .ToDictionary(c => c.Name, c => c.TemplateParams.Select(p => p.Declaration).ToList(), StringComparer.Ordinal);

        // Assert
        Assert.Equal(["typename A = box<int>"], classes["one"]);
        Assert.Equal(["typename A = box<box<box<int>>>"], classes["nested"]);
        Assert.Equal(["typename T", "typename A = box<T>"], classes["tight"]);
        Assert.Equal(["typename A = box<decltype(1 >> 2)>"], classes["shifted"]);
        Assert.Equal(["int /* = 9 */ N = (1 > 2)", "typename S = box<char>"], classes["compared"]);
        Assert.Equal(["char C = '>'", "typename A = box<decltype(\">>\")>"], classes["literal"]);
    }

    /// <summary>
    ///     Validates that a class template defined without the defaults that an earlier declaration gives its
    ///     parameters shows those defaults as written there, and that a default a macro writes or an <c>#if</c>
    ///     chooses is shown as clang reports it.
    /// </summary>
    /// <remarks>
    ///     Regression test: the definition showed its parameters without the defaults its uses rely on
    ///     (<c>using default_table = table&lt;&gt;;</c>), as for the JSON library's <c>basic_json</c> and Eigen's
    ///     <c>Matrix</c>, and a default with an <c>#if</c> line inside it was shown with the directives on one line.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_TemplateParameterDefaultsOnEarlierDeclaration_ShownOnDefinition()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: defaults on forward declarations, written as text, by a macro, and with an #if inside
        const string header = """
            #pragma once
            #define FWD_DEFAULT_TYPE long
            namespace fwd {
            template <typename K, typename V> struct pair_map {};
            template <typename T> struct alloc {};
            template <template <typename K, typename V> class Map = pair_map, class Flag = bool,
                      int N = 3 /* three */, typename A = alloc<Flag>> class table;
            /// @brief The table.
            template <template <typename K, typename V> class Map, class Flag, int N, typename A> class table {};
            using default_table = table<>;
            template <typename T = FWD_DEFAULT_TYPE, int M =
            #if defined(FWD_NEVER)
                1
            #else
                2
            #endif
                > struct chosen;
            /// @brief Chosen.
            template <typename T, int M> struct chosen {};
            /// @brief Branchy.
            template <int M =
            #if defined(FWD_NEVER)
                1
            #else
                2
            #endif
                > struct branchy {};
            /// @brief Continued.
            template <int M = 1 + \
                2, typename T = int // the type
                > struct continued {};
            }
            """;

        // Act
        var classes = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "fwd").Classes
            .ToDictionary(c => c.Name, c => c.TemplateParams.Select(p => p.Declaration).ToList(), StringComparer.Ordinal);

        // Assert: a default that cannot be put on one line is shown as clang reports it, or elided
        Assert.Equal(
            ["template <typename K, typename V> class Map = pair_map", "class Flag = bool", "int N = 3", "typename A = alloc<Flag>"],
            classes["table"]);
        Assert.Equal(["typename T = long", "int M = 2"], classes["chosen"]);
        Assert.Equal(["int M = 2"], classes["branchy"]);
        Assert.Equal(["int M = /* ... */", "typename T = int"], classes["continued"]);
    }

    /// <summary>
    ///     Validates that template parameters a macro writes keep their default (the <c>= 0</c> of an
    ///     <c>FMT_ENABLE_IF</c>-style macro, a default type a macro names) and a template template parameter keeps its
    ///     parameter list, and that a macro expanding to nothing after a default does not lose it.
    /// </summary>
    /// <remarks>
    ///     Regression test: such a parameter was rebuilt without its default, and a template template parameter as
    ///     <c>template &lt;...&gt; class Pair</c>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MacroWrittenTemplateParameters_KeepDefaultsAndParameterLists()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            #define MAC_ENABLE_IF(...) enable_if_t<(__VA_ARGS__), int> = 0
            #define MAC_TPL_DECL template <template <typename U, typename V> class Pair, typename X>
            #define MAC_DEFAULT_TYPE long
            #define MAC_EMPTY
            namespace mac {
            template <bool B, typename T = void> struct enable_if {};
            template <typename T> struct enable_if<true, T> { using type = T; };
            template <bool B, typename T = void> using enable_if_t = typename enable_if<B, T>::type;
            /// @brief Converts.
            template <typename To, typename From, MAC_ENABLE_IF(sizeof(To) >= sizeof(From))>
            To convert(From value) { return To(value); }
            /// @brief Via macro.
            MAC_TPL_DECL class via_macro {};
            /// @brief Defaults from macros.
            template <typename T = MAC_DEFAULT_TYPE, typename U = int MAC_EMPTY> struct defaulted {};
            }
            """;

        // Act
        var ns = ParseInlineHeader(header).Namespaces.Single(n => n.QualifiedName == "mac");
        var convert = ns.FreeFunctions.Single(f => f.Name == "convert").TemplateParams.Select(p => p.Declaration).ToList();
        var classes = ns.Classes.ToDictionary(c => c.Name, c => c.TemplateParams.Select(p => p.Declaration).ToList(), StringComparer.Ordinal);

        // Assert
        Assert.Equal(["typename To", "typename From"], convert.Take(2));
        Assert.EndsWith("enable_if_t<(sizeof(To) >= sizeof(From)), int> = 0", convert[2], StringComparison.Ordinal);
        Assert.Equal(["template <typename U, typename V> class Pair", "typename X"], classes["via_macro"]);
        Assert.Equal(["typename T = long", "typename U = int"], classes["defaulted"]);
    }

    /// <summary>
    ///     Validates that the fixed-name guard a test-method-initialize macro declares next to the user's
    ///     method is omitted, while the user's method is returned with the comment above the macro use.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroFrameworkGuardMethod_IsOmitted()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testClass = ParseMacroFixture().Classes.Single(c => c.Name == "MacroTestClass");

        // Assert
        Assert.DoesNotContain(testClass.Members, m => m.Name.Contains("_ONLY_ONE_", StringComparison.Ordinal));
        var setup = Assert.Single(testClass.Members, m => m.Name == "Setup");
        Assert.Equal("Prepares each test.", setup.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that the namespace-scope guard a test-module-initialize macro declares is omitted
    ///     while the user's function is returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroFrameworkGuardFunction_IsOmitted()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert
        Assert.DoesNotContain(fixturesNs.FreeFunctions, f => f.Name.Contains("_ONLY_ONE_", StringComparison.Ordinal));
        Assert.Contains(fixturesNs.FreeFunctions, f => f.Name == "ModuleSetup");
    }

    /// <summary>
    ///     Validates that macro-produced members a user chooses are kept: a name from a macro argument,
    ///     a pasted name, and a fixed name from a macro whose use declares no argument-named member.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroArgumentPastedAndFixedOnlyNames_AreKept()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var testClass = ParseMacroFixture().Classes.Single(c => c.Name == "MacroTestClass");

        // Assert
        Assert.Contains(testClass.Members, m => m.Name == "width");
        Assert.Contains(testClass.Members, m => m.Name == "set_width");
        Assert.Contains(testClass.Members, m => m.Name == "TestCount");
    }

    /// <summary>
    ///     Validates that bullet, nested and ordered list items in <c>@details</c> become a Markdown list: a blank
    ///     line before the first item, one item per line and nested items indented relative to the first item.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DetailsWithList_RendersMarkdownList()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: the issue example plus a nested item and ordered items
        const string header = """
            #pragma once
            /// @brief Parses input.
            /// @details Supported formats:
            /// - plain text
            ///   - nested
            /// 1. JSON
            /// 2) YAML
            bool parse(const char* text);

            /// @brief Lists only.
            /// @remarks
            /// * first
            /// + second
            void listOnly();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("Parses input.", docs["parse"]!.Summary);
        Assert.Equal("Supported formats:\n\n- plain text\n  - nested\n1. JSON\n2) YAML", docs["parse"]!.Details);
        Assert.Equal("* first\n+ second", docs["listOnly"]!.Details);
    }

    /// <summary>
    ///     Validates that list items in <c>@details</c> that start with an inline command or an HTML tag (which clang
    ///     splits into a bare <c>" - "</c> text node and the command node) are kept as Markdown list items with one
    ///     space between the marker and the inline node, for bullet, ordered and nested items, also when the previous
    ///     item ends with an inline command or HTML tag.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DetailsListItemsStartingWithInlineNodes_RendersMarkdownList()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: each item starts with an inline command or HTML tag and ends without trailing text
        const string header = """
            #pragma once
            /// @brief Formats.
            /// @details Formats:
            /// - @c json
            /// - <b>xml</b>
            /// - @b bold
            /// - @e em
            /// 1. @p x
            /// 2) <i>html</i>
            ///   - <em>nested</em>
            void format(int x);
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal(
            "Formats:\n\n- `json`\n- **xml**\n- **bold**\n- *em*\n1. `x`\n2) *html*\n  - *nested*",
            docs["format"]!.Details);
    }

    /// <summary>
    ///     Validates that prose not indented past the first list item ends the list in <c>@details</c>: the prose
    ///     becomes its own paragraph (also when it starts with an inline command), while an indented line continues
    ///     the item, and a second list after the prose starts a new list block with its own base indentation.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DetailsWithTwoListsSeparatedByProse_RendersTwoListBlocks()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: a continuation line, prose between the lists and a second list with a deeper base indentation
        const string header = """
            #pragma once
            /// @brief Modes.
            /// @details Intro:
            /// - a
            ///   wrapped a
            /// - b
            /// Middle prose
            /// continues.
            ///   - c
            ///   - d
            /// @b Note: bold prose.
            /// 1. e
            void modes();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal(
            "Intro:\n\n- a wrapped a\n- b\n\nMiddle prose continues.\n\n- c\n- d\n\n**Note**: bold prose.\n\n1. e",
            docs["modes"]!.Details);
    }

    /// <summary>
    ///     Validates that wrapped <c>@details</c> prose without list items is still joined into one line, and that
    ///     summary text starting with a list-like marker is not split.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DetailsWithoutList_StaysSingleLine()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            /// @brief Wrapped brief
            /// - not a list here.
            /// @details First line of the details
            /// continues on the next line   with  extra spaces
            /// and ends here.
            void wrapped();
            """;

        // Act
        var docs = ParseEmphasisHeader(header);

        // Assert
        Assert.Equal("Wrapped brief - not a list here.", docs["wrapped"]!.Summary);
        Assert.Equal(
            "First line of the details continues on the next line with extra spaces and ends here.",
            docs["wrapped"]!.Details);
    }

    /// <summary>
    ///     Validates that free functions declared with a calling convention (<c>__cdecl</c>,
    ///     <c>__stdcall</c>, <c>__fastcall</c>, <c>__vectorcall</c>, or the attribute form) are returned
    ///     with their return type and without the convention.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_CallingConventionFunctions_ReturnTypeWithoutConvention()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var functions = ParseFixtureHeader("CallingConventionFixtures.h").FreeFunctions;

        // Assert
        Assert.Equal("int", functions.Single(f => f.Name == "cc_start").ReturnTypeName);
        Assert.Equal("const char *", functions.Single(f => f.Name == "cc_name").ReturnTypeName);
        Assert.Equal("long", functions.Single(f => f.Name == "cc_fast").ReturnTypeName);
        Assert.Equal("double", functions.Single(f => f.Name == "cc_vector").ReturnTypeName);
        Assert.Equal("int", functions.Single(f => f.Name == "cc_attribute").ReturnTypeName);
        Assert.Equal("int *", functions.Single(f => f.Name == "cc_pointer").ReturnTypeName);
        Assert.Equal("Starts the module.", functions.Single(f => f.Name == "cc_start").Doc?.Summary);
    }

    /// <summary>Validates that methods declared with a calling convention are returned with their return type and without the convention.</summary>
    [Fact]
    public void ClangAstParser_Parse_CallingConventionMethods_ReturnTypeWithoutConvention()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var widget = ParseFixtureHeader("CallingConventionFixtures.h").Classes.Single(c => c.Name == "CallingConventionWidget");

        // Assert
        Assert.Equal("int", widget.Members.Single(m => m.Name == "Get").ReturnTypeName);
        var make = widget.Members.Single(m => m.Name == "Make");
        Assert.Equal("int", make.ReturnTypeName);
        Assert.True(make.IsStatic);
    }

    /// <summary>
    ///     Validates that the function-pointer types of a parameter, field, variable, and typedef declared with a
    ///     calling convention are returned without it.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_CallingConventionPointerTypes_OmitConvention()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("CallingConventionFixtures.h");

        // Assert
        var register = fixturesNs.FreeFunctions.Single(f => f.Name == "cc_register");
        Assert.Equal("void", register.ReturnTypeName);
        Assert.Equal("void (*)(int)", Assert.Single(register.Parameters).TypeName);
        Assert.Equal("void (*)(int)", fixturesNs.Variables.Single(v => v.Name == "cc_handler").TypeName);
        Assert.Equal("void (*)(int)", fixturesNs.TypeAliases.Single(a => a.Name == "cc_callback_t").UnderlyingTypeName);
        var widget = fixturesNs.Classes.Single(c => c.Name == "CallingConventionWidget");
        Assert.Equal("void (*)(int)", widget.Fields.Single(f => f.Name == "on_change").TypeName);
    }

    /// <summary>
    ///     Validates that default arguments holding commas, parentheses, braces, string literals with a parenthesis,
    ///     a raw string, a lambda, <c>sizeof</c>, and a line break are returned as written, on one line, and that a
    ///     literal keeps its suffix.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DefaultArguments_ReturnedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var functions = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions;

        // Assert
        var defaults = functions.Single(f => f.Name == "defaults_as_written").Parameters.Select(p => p.DefaultValue).ToList();
        Assert.Equal(
            [
                "std::map<int, int>{}",
                "\")\"",
                "R\"(a)b)\"",
                "default_area(2, 3)",
                "[](int x) { return x; }",
                "sizeof(int) * 4",
                "2 + 3",
            ],
            defaults);
        Assert.Equal("1.5f", functions.Single(f => f.Name == "scale").Parameters[1].DefaultValue);
        Assert.Equal("0U", functions.Single(f => f.Name == "crc32").Parameters[2].DefaultValue);
        Assert.Equal("-1", functions.Single(f => f.Name == "count_capped").Parameters[1].DefaultValue);
    }

    /// <summary>
    ///     Validates that default arguments written with an object-like and a function-like macro are returned as
    ///     written, with the macro names and arguments rather than their expansions.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroDefaultArguments_ReturnedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions.Single(f => f.Name == "defaults_from_macros");

        // Assert
        Assert.Equal(["FIXTURE_DEFAULT_LEVEL", "FIXTURE_SCALE(2)"], function.Parameters.Select(p => p.DefaultValue));
    }

    /// <summary>
    ///     Validates that a default argument whose <c>=</c> comes from a macro, so it cannot be read as written, is
    ///     returned as the literal value clang reports rather than dropped.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroSuppliedDefaultArgument_FallsBackToValue()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions.Single(f => f.Name == "default_from_macro_equals");

        // Assert
        Assert.Equal("5", Assert.Single(function.Parameters).DefaultValue);
    }

    /// <summary>
    ///     Validates that a default argument longer than 64 characters is returned as the <c>/* ... */</c> placeholder,
    ///     so the parameter still reads as optional without a cut expression.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LongDefaultArgument_ReturnedAsPlaceholder()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions.Single(f => f.Name == "long_default");

        // Assert
        Assert.Equal("/* ... */", Assert.Single(function.Parameters).DefaultValue);
    }

    /// <summary>
    ///     Validates the 64-character limit at its boundary: a default of exactly 64 characters is returned as written,
    ///     and one of 65 characters is returned as the <c>/* ... */</c> placeholder.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_BoundaryLengthDefaultArguments_KeptUpToLimit()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string kept = "\"a default string literal that is exactly sixty-four characters\"";

        // Act
        var function = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions.Single(f => f.Name == "boundary_defaults");

        // Assert
        Assert.Equal(64, kept.Length);
        Assert.Equal([kept, "/* ... */"], function.Parameters.Select(p => p.DefaultValue));
    }

    /// <summary>
    ///     Validates that a default argument whose expression spans a preprocessor conditional is not joined into one
    ///     line that mixes the branches, but returned as the <c>/* ... */</c> placeholder, because it is not a literal.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DefaultArgumentAcrossDirective_ReturnedAsPlaceholder()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions.Single(f => f.Name == "default_across_directive");

        // Assert
        Assert.Equal("/* ... */", Assert.Single(function.Parameters).DefaultValue);
    }

    /// <summary>
    ///     Validates that a multi-line default argument holding <c>//</c> inside a string literal or a block comment is
    ///     returned as written on one line, and that one holding a line comment is returned as the <c>/* ... */</c>
    ///     placeholder.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MultiLineDefaultsWithSlashes_ReturnedAsWrittenUnlessLineComment()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("DefaultParamFixtures.h").FreeFunctions.Single(f => f.Name == "defaults_with_slashes");

        // Assert
        Assert.Equal(
            ["\"http://x\" \"y\"", "1 + /* see http://x */ 2", "/* ... */"],
            function.Parameters.Select(p => p.DefaultValue));
    }

    /// <summary>
    ///     Validates that C-style variadic functions and constructors are flagged variadic with their declared
    ///     parameters and defaults, and that parameter packs keep their pack types.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_VariadicAndPackParameters_ReturnedAsDeclared()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("VariadicFunction.h");

        // Assert: C-style variadic functions, constructor, and const method
        var format = fixturesNs.FreeFunctions.Single(f => f.Name == "Format");
        Assert.True(format.IsVariadic);
        Assert.Equal("const char *", Assert.Single(format.Parameters).TypeName);
        var logger = fixturesNs.Classes.Single(c => c.Name == "VariadicLogger");
        var constructor = logger.Members.Single(m => m.IsConstructor);
        Assert.True(constructor.IsVariadic);
        Assert.Equal("0", Assert.Single(constructor.Parameters).DefaultValue);
        var log = logger.Members.Single(m => m.Name == "Log");
        Assert.True(log.IsVariadic);
        Assert.Equal("const", log.Qualifiers);

        // Assert: parameter packs are not C-style variadic and keep their pack types
        var formatArgs = fixturesNs.FreeFunctions.Single(f => f.Name == "FormatArgs");
        Assert.False(formatArgs.IsVariadic);
        Assert.Equal("Args &&...", formatArgs.Parameters[1].TypeName);
        Assert.Equal("Ts (*)(int)...", Assert.Single(fixturesNs.FreeFunctions.Single(f => f.Name == "ForEachCallback").Parameters).TypeName);
    }

    /// <summary>
    ///     Validates that the return type of a function returning a function pointer, member-function pointer, array
    ///     reference, or pointer to a function returning a function pointer is returned as an abstract declarator.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DeclaratorReturnTypes_ReturnTypeIsAbstractDeclarator()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("FunctionDeclaratorFixtures.h");
        var functions = fixturesNs.FreeFunctions;
        var widget = fixturesNs.Classes.Single(c => c.Name == "DeclaratorReturnWidget");

        // Assert: the member-pointer class is relative to the namespace with every clang version
        Assert.Equal("void (*)(int)", functions.Single(f => f.Name == "declarator_handler").ReturnTypeName);
        Assert.Equal("void (DeclaratorReturnTarget::*)(int)", functions.Single(f => f.Name == "declarator_method").ReturnTypeName);
        Assert.Equal("int (&)[3]", functions.Single(f => f.Name == "declarator_row").ReturnTypeName);
        Assert.Equal("void (*(*)(double))(char)", functions.Single(f => f.Name == "declarator_factory").ReturnTypeName);
        Assert.Equal("void (*)(int)", widget.Members.Single(m => m.Name == "handler").ReturnTypeName);
        Assert.Equal("int (&)[3]", widget.Members.Single(m => m.Name == "row").ReturnTypeName);
        Assert.Equal("void (*)(int)", widget.Members.Single(m => m.Name == "operator()").ReturnTypeName);
        Assert.Equal("void", widget.Members.Single(m => m.Name == "flush").ReturnTypeName);
    }

    /// <summary>
    ///     Validates that the return type of a function returning a member-function pointer into a class template
    ///     specialization whose argument is a parenthesized comparison is returned as an abstract declarator, with no
    ///     qualifiers, rather than split at the parenthesis inside the template argument.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MemberPointerIntoParenthesizedTemplate_ReturnTypeIsAbstractDeclarator()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("FunctionDeclaratorFixtures.h").FreeFunctions.Single(f => f.Name == "declarator_box_method");

        // Assert: the member-pointer class is relative to the namespace with every clang version
        Assert.Equal("void (DeclaratorReturnBox<(1 > 2)>::*)(int)", function.ReturnTypeName);
        Assert.Empty(function.Parameters);
        Assert.Equal(string.Empty, function.Qualifiers);
    }

    /// <summary>
    ///     Validates that a free function and a method declared with a trailing return type are flagged so, with the
    ///     trailing type as the return type, and that other functions are not.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TrailingReturnTypes_FlaggedWithDeclaredReturnType()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("FunctionDeclaratorFixtures.h");
        var trailing = fixturesNs.FreeFunctions.Single(f => f.Name == "declarator_trailing");
        var widget = fixturesNs.Classes.Single(c => c.Name == "DeclaratorReturnWidget");
        var trailingMethod = widget.Members.Single(m => m.Name == "trailing_handler");

        // Assert
        Assert.True(trailing.HasTrailingReturn);
        Assert.Equal("void (*)(int)", trailing.ReturnTypeName);
        Assert.True(trailingMethod.HasTrailingReturn);
        Assert.Equal("void (*)(int)", trailingMethod.ReturnTypeName);
        Assert.Equal("const", trailingMethod.Qualifiers);
        Assert.False(fixturesNs.FreeFunctions.Single(f => f.Name == "declarator_handler").HasTrailingReturn);
    }

    /// <summary>
    ///     Validates that the cv-qualifiers, ref-qualifier, and exception specification written after a parameter list
    ///     are returned as the function's qualifiers, including inside a return declarator.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_FunctionQualifiers_ReturnedAfterParameterList()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var widget = ParseFixtureHeader("FunctionDeclaratorFixtures.h").Classes.Single(c => c.Name == "DeclaratorReturnWidget");

        // Assert
        Assert.Equal("const noexcept", widget.Members.Single(m => m.Name == "handler").Qualifiers);
        Assert.Equal("&&", widget.Members.Single(m => m.Name == "row").Qualifiers);
        Assert.Equal("noexcept(sizeof(int) == 4)", widget.Members.Single(m => m.Name == "flush").Qualifiers);
        Assert.Equal("const", widget.Members.Single(m => m.Name == "value").Qualifiers);
        Assert.Equal(string.Empty, widget.Members.Single(m => m.Name == "deleted_handler").Qualifiers);
    }

    /// <summary>
    ///     Validates that an <c>__attribute__((...))</c> spelling clang prints among the qualifiers of a function type,
    ///     as for a GNU <c>noreturn</c> function, is left out of the function's qualifiers and return type.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_AttributedFunctionTypes_QualifiersWithoutAttribute()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: clang spells these types "void (int) __attribute__((noreturn)) noexcept" and
        // "void () __attribute__((noreturn)) const noexcept"
        var dir = Path.Join(Path.GetTempPath(), $"apimark-attributed-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var header = Path.Join(dir, "attributed.h");
            File.WriteAllText(
                header,
                "#pragma once\nnamespace attributed {\n" +
                "/// @brief Exits.\n/// @param code The exit code.\n" +
                "void attributed_exit(int code) noexcept __attribute__((noreturn));\n" +
                "/// @brief Stops.\nstruct Stopper {\n" +
                "    /// @brief Stops the stopper.\n    void stop() const noexcept __attribute__((noreturn));\n" +
                "};\n}\n");
            var options = new CppGeneratorOptions { LibraryName = "Attributed", PublicIncludeRoots = [dir] };

            // Act
            var result = ClangAstParser.Parse([header], options);

            // Assert
            var ns = result.Namespaces.Single(n => n.QualifiedName == "attributed");
            var exit = ns.FreeFunctions.Single(f => f.Name == "attributed_exit");
            Assert.Equal("void", exit.ReturnTypeName);
            Assert.Equal("noexcept", exit.Qualifiers);
            var stop = ns.Classes.Single(c => c.Name == "Stopper").Members.Single(m => m.Name == "stop");
            Assert.Equal("void", stop.ReturnTypeName);
            Assert.Equal("const noexcept", stop.Qualifiers);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <c>virtual</c>, pure (<c>= 0</c>), <c>override</c>, <c>final</c>, <c>static</c>, and
    ///     <c>= delete</c> are returned as declared.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_VirtualSpecifiers_Returned()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseFixtureHeader("FunctionDeclaratorFixtures.h").Classes;
        var widget = classes.Single(c => c.Name == "DeclaratorReturnWidget");
        var derived = classes.Single(c => c.Name == "DeclaratorReturnDerived");

        // Assert: the base declares virtual and pure virtual members
        var pure = widget.Members.Single(m => m.Name == "virtual_handler");
        Assert.True(pure.IsVirtual);
        Assert.True(pure.IsPure);
        Assert.True(widget.Members.Single(m => m.Name == "value").IsVirtual);
        Assert.False(widget.Members.Single(m => m.Name == "value").IsPure);
        Assert.True(widget.Members.Single(m => m.Name == "static_handler").IsStatic);
        Assert.True(widget.Members.Single(m => m.Name == "deleted_handler").IsDeleted);

        // Assert: the derived class overrides without repeating virtual
        var overrides = derived.Members.Single(m => m.Name == "virtual_handler");
        Assert.True(overrides.IsOverride);
        Assert.False(overrides.IsVirtual);
        Assert.False(overrides.IsFinal);
        var final = derived.Members.Single(m => m.Name == "value");
        Assert.True(final.IsFinal);
        Assert.False(final.IsOverride);
    }

    /// <summary>
    ///     Validates that a conversion function declared in a class is returned as a member flagged as a conversion,
    ///     with its conversion type as the return type and its qualifiers.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ConversionFunction_ReturnedAsConversionMember()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var widget = ParseFixtureHeader("FunctionDeclaratorFixtures.h").Classes.Single(c => c.Name == "DeclaratorReturnWidget");

        // Assert
        var conversion = Assert.Single(widget.Members, m => m.Name == "operator bool");
        Assert.True(conversion.IsConversion);
        Assert.Equal("bool", conversion.ReturnTypeName);
        Assert.Equal("const noexcept", conversion.Qualifiers);
        Assert.False(widget.Members.Single(m => m.Name == "operator()").IsConversion);
    }

    /// <summary>
    ///     Validates that the explicit specifier of constructors, constructor templates, conversion functions, and
    ///     conversion templates is returned as written, after <c>constexpr</c> or before it, after a macro or an
    ///     attribute, and with a comment in between, that implicit ones (one with <c>explicit</c> only in a comment)
    ///     have none, that an inherited constructor keeps the specifier of the base constructor, and that a plain comment
    ///     between the start of a declaration and its name does not hide the doc comment above it.
    /// </summary>
    /// <remarks>
    ///     Regression test: clang's JSON AST has no explicit-specifier field, and it was never returned; and (#187) the
    ///     plain comment in such a declaration hid its doc comment while clang attached every comment.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ExplicitConstructorsAndConversions_ReturnExplicitSpecifier()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseFixtureHeader("ExplicitSpecifierFixtures.h").Classes;
        var widget = classes.Single(c => c.Name == "ExplicitWidget");
        var derived = classes.Single(c => c.Name == "ExplicitDerived");
        string Constructor(CppClass cls, string parameterType) =>
            cls.Members.Single(m => m.IsConstructor && m.TemplateParams.Count == 0 && m.Parameters is [{ } p] && p.TypeName == parameterType)
                .ExplicitSpecifier;
        string Member(string name) => widget.Members.Single(m => m.Name == name).ExplicitSpecifier;

        // Assert: explicit constructors, however the specifier is surrounded
        Assert.Equal("explicit", Constructor(widget, "int"));
        Assert.Equal("explicit", Constructor(widget, "char"));
        Assert.Equal("explicit", Constructor(widget, "bool"));
        Assert.Equal("explicit", Constructor(widget, "short"));
        Assert.Equal("explicit", Constructor(widget, "long"));
        Assert.Equal("explicit", Constructor(widget, "float"));
        Assert.Equal("explicit", widget.Members.Single(m => m.IsConstructor && m.TemplateParams.Count == 1).ExplicitSpecifier);

        // Assert: a plain comment between the start of the declaration and the name does not hide the doc comment
        // above it, since only doc comments are attached
        Assert.Equal(
            "Creates a widget from a short value.",
            widget.Members.Single(m => m.IsConstructor && m.Parameters is [{ TypeName: "short" }]).Doc?.Summary);
        Assert.Equal(
            "Creates a widget from an unsigned value, implicitly.",
            widget.Members.Single(m => m.IsConstructor && m.Parameters is [{ TypeName: "unsigned int" }]).Doc?.Summary);
        Assert.NotNull(widget.Members.Single(m => m.IsConstructor && m.Parameters is [{ TypeName: "int" }]).Doc);

        // Assert: implicit constructors, including one with the word only in a comment
        Assert.Equal(string.Empty, Constructor(widget, "double"));
        Assert.Equal(string.Empty, Constructor(widget, "unsigned int"));

        // Assert: conversions, after an attribute, after virtual, and as a template
        Assert.Equal("explicit", Member("operator bool"));
        Assert.Equal("explicit", Member("operator long"));
        Assert.Equal("explicit", Member("operator T *"));
        Assert.Equal(string.Empty, Member("operator int"));

        // Assert: an inherited constructor is explicit exactly when the base one is
        Assert.Equal("explicit", Constructor(derived, "int"));
        Assert.Equal(string.Empty, Constructor(derived, "double"));
    }

    /// <summary>
    ///     Validates that a C++20 conditional explicit specifier is returned with its condition as written: constant
    ///     conditions, a condition after a comment, a condition on a constructor template, nested parentheses around a
    ///     string literal holding a parenthesis, a condition over two lines joined to one, a condition holding a line
    ///     comment as a placeholder, and on a conversion function; an attribute whose argument mentions explicit does
    ///     not count, and the plain comment before the condition does not hide the doc comment above it.
    /// </summary>
    /// <remarks>
    ///     Regression test: the explicit specifier was never returned, and a comment between the keyword and the
    ///     condition (<c>explicit /* c */ (false)</c>) gave a plain <c>explicit</c>; and (#187) that comment hid the doc
    ///     comment while clang attached every comment.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ConditionalExplicit_ReturnedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var box = ParseCpp20FixtureHeader("ConditionalExplicitFixtures.h").Classes.Single(c => c.Name == "ConditionalBox");
        string Constructor(params string[] parameterTypes) =>
            box.Members.Single(m => m.IsConstructor && m.TemplateParams.Count == 0 && m.Parameters.Select(p => p.TypeName).SequenceEqual(parameterTypes))
                .ExplicitSpecifier;

        // Assert: constructors
        Assert.Equal("explicit(sizeof(T) > 4)", Constructor("T"));
        Assert.Equal("explicit(true)", Constructor("const char *"));
        Assert.Equal("explicit(false)", Constructor("long"));
        Assert.Equal("explicit(false)", Constructor("short"));
        Assert.Equal("explicit((sizeof(\")\") == 2))", Constructor("char"));
        Assert.Equal("explicit(sizeof(T) > 2 && sizeof(T) < 16)", Constructor("T", "T"));
        Assert.Equal("explicit(/* ... */)", Constructor("T", "T", "T"));
        Assert.Equal(
            "explicit(sizeof(U) != sizeof(T))",
            box.Members.Single(m => m.IsConstructor && m.TemplateParams.Count == 1).ExplicitSpecifier);

        // Assert: the plain comments in the declarations do not hide the doc comments above them, since only doc
        // comments are attached
        Assert.Equal(
            "Creates a box from a short value, implicitly; a comment precedes the condition.",
            box.Members.Single(m => m.IsConstructor && m.Parameters is [{ TypeName: "short" }]).Doc?.Summary);
        Assert.Equal(
            "Creates a box from three values; explicit for wide types.",
            box.Members.Single(m => m.IsConstructor && m.Parameters.Count == 3).Doc?.Summary);
        Assert.NotNull(box.Members.Single(m => m.IsConstructor && m.Parameters is [{ TypeName: "long" }]).Doc);

        // Assert: conversions
        Assert.Equal("explicit(sizeof(T) == 4)", box.Members.Single(m => m.Name == "operator bool").ExplicitSpecifier);
        Assert.Equal(string.Empty, box.Members.Single(m => m.Name == "operator long").ExplicitSpecifier);
    }

    /// <summary>
    ///     Validates that conversion functions and conversion templates are named after their conversion type as
    ///     declared, with the template parameter and alias names written in the header, at every template depth, in a
    ///     partial specialization and a variadic class template, and that a deduced conversion keeps its placeholder.
    /// </summary>
    /// <remarks>
    ///     Regression test: they were named with clang's canonical spelling, such as
    ///     <c>operator type-parameter-0-0 *</c> and <c>operator unsigned long</c>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ConversionTemplates_NamedWithDeclaredTypes()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseFixtureHeader("ConversionTemplateFixtures.h").Classes;
        var box = classes.Single(c => c.Name == "ConversionBox");
        static IEnumerable<string> Conversions(CppClass cls) => cls.Members.Where(m => m.IsConversion).Select(m => m.Name);

        // Assert: a non-template class
        Assert.Equal(
            ["operator T *", "operator const T &", "operator size_type", "operator auto"],
            Conversions(classes.Single(c => c.Name == "ConversionWidget")));

        // Assert: a class template, its nested class template, and its nested class
        Assert.Equal(["operator pointer", "operator T", "operator U *", "operator ConversionPair<T, U>"], Conversions(box));
        Assert.Equal(["operator V &", "operator U"], Conversions(box.NestedClasses.Single(c => c.Name == "Inner")));
        Assert.Equal(["operator T"], Conversions(box.NestedClasses.Single(c => c.Name == "Node")));

        // Assert: a partial specialization and a variadic class template
        Assert.Equal(["operator T *", "operator U"], Conversions(classes.Single(c => c.Name == "ConversionBox<T *>" && c.IsSpecialization)));
        Assert.Equal(["operator U"], Conversions(classes.Single(c => c.Name == "ConversionTuple")));

        // Assert: no member anywhere in the header is named with a canonical template parameter
        static IEnumerable<CppClass> WithNested(CppClass cls) => cls.NestedClasses.SelectMany(WithNested).Prepend(cls);
        Assert.DoesNotContain(
            classes.SelectMany(WithNested).SelectMany(c => c.Members),
            m => m.Name.Contains("type-parameter-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the return type of a function returning a function pointer to a class template
    ///     specialization whose argument is a character literal holding a parenthesis, angle bracket, comma, quote, or
    ///     backslash, with any encoding prefix, is returned as an abstract declarator with the parameters and
    ///     qualifiers split off, for free functions, a member-function pointer, a trailing return, and a method.
    /// </summary>
    /// <remarks>Regression test: a <c>(</c> or <c>)</c> inside the literal was taken for a real parenthesis.</remarks>
    [Fact]
    public void ClangAstParser_Parse_LiteralTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("LiteralTemplateArgumentFixtures.h");
        var functions = fixturesNs.FreeFunctions;
        CppFunction Function(string name) => functions.Single(f => f.Name == name);

        // Assert: free functions returning function pointers, with one int parameter and no qualifiers
        var expected = new Dictionary<string, string>
        {
            ["literal_open_handler"] = "LiteralBox<'('> (*)(double)",
            ["literal_close_handler"] = "LiteralBox<')'> (*)(double)",
            ["literal_less_handler"] = "LiteralBox<'<'> (*)(double)",
            ["literal_greater_handler"] = "LiteralBox<'>'> (*)(double)",
            ["literal_comma_handler"] = "LiteralBox<','> (*)(double)",
            ["literal_quote_handler"] = "LiteralBox<'\\''> (*)(double)",
            ["literal_backslash_handler"] = "LiteralBox<'\\\\'> (*)(double)",
            ["literal_wide_handler"] = "WideLiteralBox<L'('> (*)(double)",
            ["literal_utf16_handler"] = "Utf16LiteralBox<u'('> (*)(double)",
            ["literal_utf32_handler"] = "Utf32LiteralBox<U')'> (*)(double)",
        };
        foreach (var (name, returnType) in expected)
        {
            var function = Function(name);
            Assert.Equal(returnType, function.ReturnTypeName);
            Assert.Equal("int", Assert.Single(function.Parameters).TypeName);
            Assert.Equal(string.Empty, function.Qualifiers);
        }

        // Assert: a member-function pointer (its class relative to the namespace with every clang version), a
        // trailing return, and a method with qualifiers
        var method = Function("literal_method");
        Assert.Equal("void (LiteralBox<'('>::*)(int)", method.ReturnTypeName);
        Assert.Empty(method.Parameters);
        var trailing = Function("literal_trailing");
        Assert.True(trailing.HasTrailingReturn);
        Assert.Equal("LiteralBox<'('> (*)(int)", trailing.ReturnTypeName);
        var handler = fixturesNs.Classes.Single(c => c.Name == "LiteralWidget").Members.Single(m => m.Name == "handler");
        Assert.Equal("LiteralBox<')'> (*)(int)", handler.ReturnTypeName);
        Assert.Equal("const noexcept", handler.Qualifiers);
    }

    /// <summary>
    ///     Validates that a function whose parameter types hold a character or string literal with a parenthesis, in a
    ///     template argument or a <c>decltype</c> operand, returns <c>void</c> with the parameter types as clang spells
    ///     them, including a function whose default arguments hold such literals.
    /// </summary>
    /// <remarks>Regression test: the return type was <c>void)</c> or swallowed the parameter list.</remarks>
    [Fact]
    public void ClangAstParser_Parse_LiteralParenthesesInParameterTypes_ReturnTypeAndParametersKept()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var functions = ParseFixtureHeader("LiteralTemplateArgumentFixtures.h").FreeFunctions;
        CppFunction Function(string name) => functions.Single(f => f.Name == name);

        // Assert
        var expected = new Dictionary<string, string>
        {
            ["literal_take_open"] = "LiteralBox<'('> (*)(int)",
            ["literal_take_row"] = "LiteralBox<')'> (&)[3]",
            ["literal_take_char"] = "decltype(')')",
            ["literal_take_text"] = "decltype(\"a)b\")",
        };
        foreach (var (name, parameterType) in expected)
        {
            var function = Function(name);
            Assert.Equal("void", function.ReturnTypeName);
            Assert.Equal(parameterType, Assert.Single(function.Parameters).TypeName);
            Assert.Equal(string.Empty, function.Qualifiers);
        }

        var defaults = Function("literal_defaults");
        Assert.Equal("void", defaults.ReturnTypeName);
        Assert.Equal(
            ["LiteralBox<'('>", "LiteralBox<'>'>", "const char *", "char", "char", "char", "char", "const char *", "const char *"],
            defaults.Parameters.Select(p => p.TypeName));
    }

    /// <summary>
    ///     Validates that an exception specification holding a character literal with a parenthesis is returned whole
    ///     as the function's qualifiers, with the return type <c>void</c>.
    /// </summary>
    /// <remarks>Regression test: the return type was <c>void)</c> and the specification lost its last parenthesis.</remarks>
    [Fact]
    public void ClangAstParser_Parse_LiteralInExceptionSpecification_QualifiersKept()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var flush = ParseFixtureHeader("LiteralTemplateArgumentFixtures.h").FreeFunctions.Single(f => f.Name == "literal_flush");

        // Assert
        Assert.Equal("void", flush.ReturnTypeName);
        Assert.Equal("noexcept(sizeof(LiteralBox<')'>) > 0)", flush.Qualifiers);
        Assert.Empty(flush.Parameters);
    }

    /// <summary>
    ///     Validates that conversion functions to class template specializations whose argument is a character literal
    ///     holding a parenthesis or angle bracket are named with the conversion type as declared, with the explicit
    ///     specifier read.
    /// </summary>
    /// <remarks>Regression test: they were named <c>operator LiteralBox</c>, clang's name without the arguments.</remarks>
    [Fact]
    public void ClangAstParser_Parse_LiteralTemplateArgumentConversions_NamedWithDeclaredTypes()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var widget = ParseFixtureHeader("LiteralTemplateArgumentFixtures.h").Classes.Single(c => c.Name == "LiteralWidget");
        var conversions = widget.Members.Where(m => m.IsConversion).ToList();

        // Assert
        Assert.Equal(["operator LiteralBox<'('>", "operator LiteralBox<'<'>"], conversions.Select(m => m.Name));
        Assert.Equal("explicit", conversions[0].ExplicitSpecifier);
        Assert.Equal(string.Empty, conversions[1].ExplicitSpecifier);
        Assert.All(conversions, m => Assert.Equal("const", m.Qualifiers));
    }

    /// <summary>
    ///     Validates that default arguments holding character and string literals with parentheses, angle brackets,
    ///     and a comma, a template argument holding such a literal, and a raw string are returned as written.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LiteralDefaultArguments_ReturnedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var function = ParseFixtureHeader("LiteralTemplateArgumentFixtures.h").FreeFunctions.Single(f => f.Name == "literal_defaults");

        // Assert
        Assert.Equal(
            [
                "LiteralBox<'('>{}",
                "LiteralBox<'>'>{}",
                "\"a)b\"",
                "'('",
                "')'",
                "'<'",
                "'>'",
                "\",\"",
                "R\"x(q)\")x\"",
            ],
            function.Parameters.Select(p => p.DefaultValue));
    }

    /// <summary>
    ///     Validates that explicit specializations whose template argument is a character literal holding a
    ///     greater-than character or a closing parenthesis are named with the argument as written.
    /// </summary>
    /// <remarks>Regression test: they were named <c>LiteralBox&lt;'&gt;</c> and <c>LiteralBox&lt;...&gt;</c>.</remarks>
    [Fact]
    public void ClangAstParser_Parse_LiteralTemplateArgumentSpecializations_NamedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseFixtureHeader("LiteralTemplateArgumentFixtures.h").Classes;

        // Assert
        Assert.False(Assert.Single(classes, c => c.Name == "LiteralBox").IsSpecialization);
        Assert.True(Assert.Single(classes, c => c.Name == "LiteralBox<'>'>").IsSpecialization);
        Assert.True(Assert.Single(classes, c => c.Name == "LiteralBox<')'>").IsSpecialization);
        Assert.Equal(3, classes.Count(c => c.Name.StartsWith("LiteralBox", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Validates that clang spells the field types whose template arguments hold comparisons and shifts as written:
    ///     a parenthesized comparison kept in parentheses, an unparenthesized less-than, shift, or less-or-equal
    ///     comparison, a greater-than or less-than comparison inside array bounds, and nested lists closed by
    ///     <c>&gt;&gt;</c>.
    /// </summary>
    /// <remarks>
    ///     OTS evidence for the spellings the scanners rely on; clang 18 and 22 print them identically.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ComparisonTemplateArgumentTypes_SpelledAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseFixtureHeader("ComparisonTemplateArgumentFixtures.h").Classes;
        var holder = classes.Single(c => c.Name == "ComparisonHolder").Fields.ToDictionary(f => f.Name, f => f.TypeName);
        var bounds = classes.Single(c => c.Name == "ComparisonBounds").Fields.ToDictionary(f => f.Name, f => f.TypeName);

        // Assert: fields of a class
        Assert.Equal("ComparisonBox<(1 > 2)>[2]", holder["greater_row"]);
        Assert.Equal("ComparisonBox<(1 < 2)>[2]", holder["less_row"]);
        Assert.Equal("ComparisonNumberBox<(comparison_shift >> 1)>[2]", holder["shift_row"]);
        Assert.Equal("ComparisonPairBox<int, (3 > 2)>[2]", holder["pair_row"]);
        Assert.Equal("ComparisonTypeBox<ComparisonBox<(1 > 2)>>[2]", holder["nested_row"]);
        Assert.Equal("ComparisonBox<1 < 2>[2]", holder["unparenthesized_row"]);
        Assert.Equal("ComparisonNumberBox<1 << 2>[2]", holder["shifted_row"]);
        Assert.Equal("ComparisonBox<comparison_low <= comparison_high>[2]", holder["less_equal_row"]);
        Assert.Equal("ComparisonBox<(1 > 2)> (*)(int)", holder["greater_callback"]);

        // Assert: fields of a class template, whose bounds depend on its parameter
        Assert.Equal("ComparisonTypeBox<int[N > 1 ? 1 : 2]>[2]", bounds["greater_row"]);
        Assert.Equal("ComparisonTypeBox<int[N < 2 ? 1 : 2]>[2]", bounds["less_row"]);
        Assert.Equal("ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*)(int)", bounds["less_callback"]);
    }

    /// <summary>
    ///     Validates that the return type of a function returning an array reference, a function pointer, or a
    ///     member-function pointer whose template arguments hold a comparison is returned as an abstract declarator
    ///     with the parameters and qualifiers split off, and that parameters of such types are kept.
    /// </summary>
    /// <remarks>
    ///     Regression test: an unparenthesized <c>&lt;</c> kept the template arguments open, so the parameter list
    ///     was not found, and a comparison inside array bounds hid a member-pointer group.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ComparisonTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("ComparisonTemplateArgumentFixtures.h");
        CppFunction Function(string name) => fixturesNs.FreeFunctions.Single(f => f.Name == name);
        var bounds = fixturesNs.Classes.Single(c => c.Name == "ComparisonBounds").Members;
        var holder = fixturesNs.Classes.Single(c => c.Name == "ComparisonHolder").Members;

        // Assert: free functions returning an array reference and function pointers
        var row = Function("comparison_row");
        Assert.Equal("ComparisonBox<(1 > 2)> (&)[2]", row.ReturnTypeName);
        Assert.Empty(row.Parameters);
        var expected = new Dictionary<string, string>
        {
            ["comparison_less_handler"] = "ComparisonBox<(1 < 2)> (*)(double)",
            ["comparison_unparenthesized_handler"] = "ComparisonBox<1 < 2> (*)(double)",
        };
        foreach (var (name, returnType) in expected)
        {
            var function = Function(name);
            Assert.Equal(returnType, function.ReturnTypeName);
            Assert.Equal("int", Assert.Single(function.Parameters).TypeName);
            Assert.Equal(string.Empty, function.Qualifiers);
        }

        // Assert: members of a class template returning a function pointer and a member-function pointer
        var lessHandler = bounds.Single(m => m.Name == "less_handler");
        Assert.Equal("ComparisonBox<N < 2> (*)(double)", lessHandler.ReturnTypeName);
        Assert.Equal("int", Assert.Single(lessHandler.Parameters).TypeName);
        var greaterMethod = bounds.Single(m => m.Name == "greater_method");
        Assert.Equal("void (ComparisonTypeBox<int[N > 1 ? 1 : 2]>::*)(int)", greaterMethod.ReturnTypeName);
        Assert.Empty(greaterMethod.Parameters);
        Assert.Equal(string.Empty, greaterMethod.Qualifiers);

        // Assert: parameters of such types
        Assert.Equal(
            "ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*)(int)",
            Assert.Single(bounds.Single(m => m.Name == "take_less").Parameters).TypeName);
        Assert.Equal(
            "ComparisonBox<1 < 2> (*)(int)",
            Assert.Single(holder.Single(m => m.Name == "take_unparenthesized").Parameters).TypeName);
        Assert.Equal(
            "ComparisonBox<(1 < 2)> (&)[2]",
            Assert.Single(holder.Single(m => m.Name == "take_less_row").Parameters).TypeName);
    }

    /// <summary>
    ///     Validates that explicit specializations whose template argument holds a greater-than comparison inside
    ///     array bounds, braces, or parentheses, or an unparenthesized shift, are named with the argument as written,
    ///     and that explicit and partial specializations whose argument is a template-id written with spaces around
    ///     its angle brackets fall back to clang's arguments instead of a name cut short.
    /// </summary>
    /// <remarks>
    ///     Regression test: they lost their last <c>&gt;</c>, or fell back to clang's canonical argument
    ///     (<c>ComparisonSelector&lt;fixtures::ComparisonNumberBox&lt;4&gt;&gt;</c>); the spaced template-ids
    ///     (<c>ComparisonSelector&lt;ComparisonTypeBox &lt; int &gt; &gt;</c>) were named
    ///     <c>ComparisonSelector&lt;ComparisonTypeBox &lt; int&gt;</c>. clang 18 spells the partial specialization's
    ///     argument without its namespace.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ComparisonTemplateArgumentSpecializations_NamedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var classes = ParseFixtureHeader("ComparisonTemplateArgumentFixtures.h").Classes;
        var names = classes.Where(c => c.IsSpecialization).Select(c => c.Name).ToList();

        // Assert
        Assert.Contains("ComparisonSelector<ComparisonTypeBox<int[2 > 1]>>", names);
        Assert.Contains("ComparisonSelector<ComparisonBox<bool{2 > 1}>>", names);
        Assert.Contains("ComparisonSelector<ComparisonBox<(1 > 2)>>", names);
        Assert.Contains("ComparisonSelector<ComparisonNumberBox<1 << 2>>", names);
        Assert.Contains("ComparisonSelector<fixtures::ComparisonTypeBox<int>>", names);
        Assert.Contains(
            names,
            name => name is "ComparisonSelector<fixtures::ComparisonTypeBox<T *>>" or "ComparisonSelector<ComparisonTypeBox<T *>>");
        Assert.Equal(6, names.Count);
    }

    /// <summary>
    ///     Validates that a class template specialization whose head goes on after preprocessor lines (a base clause
    ///     or <c>final</c> chosen by <c>#if</c>/<c>#else</c>, with a line continuation, a comment, and a multi-line
    ///     comment around them) is named with all its template arguments as written.
    /// </summary>
    /// <remarks>
    ///     Regression test: the <c>#if</c> after the closing <c>&gt;</c> was not taken to continue the declaration, so
    ///     the name fell back to clang's arguments, which lose the non-type ones (Boost's
    ///     <c>empty_value&lt;T, N, true&gt;</c> was named <c>empty_value&lt;T&gt;</c>).
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_PreprocessorSplitSpecializationHeads_NamedWithAllArguments()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace pp {
            /// @brief Primary.
            template <class T, unsigned N, bool E> class holder {};
            /// @brief Partial.
            template <class T, unsigned N>
            class holder<T, N, true> // a quote ' and a bracket >
            #if defined(PP_NEVER) && \
                defined(PP_ALSO_NEVER)
                : public T {
            #else
                : T {
            #endif
            };
            /// @brief Explicit.
            template <>
            class holder<int, 2, false>
              /* block */
              #ifdef PP_NEVER /* a comment over
                                 two lines */
              final
              #endif
            {
            };
            }
            """;

        // Act
        var classes = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "pp").Classes;
        var names = classes.Where(c => c.IsSpecialization).Select(c => c.Name).ToList();

        // Assert
        Assert.Equal(["holder<T, N, true>", "holder<int, 2, false>"], names);
    }

    /// <summary>
    ///     Validates that an explicit specialization argument qualified by a macro is named as clang resolves it, for
    ///     a class, a variable, and a function, while an argument qualified as declared, an expression argument, and a
    ///     literal argument stay as written.
    /// </summary>
    /// <remarks>
    ///     Regression test: the macro stayed in the name and page path
    ///     (<c>formatter&lt;SPDLOG_NAMESPACE::stopwatch&gt;</c>, <c>formatter{SPDLOG_NAMESPACE__stopwatch}.md</c>).
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MacroQualifiedSpecializationArguments_NamedAsClangResolves()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            #define SPEC_NS spec
            namespace spec {
            struct stopwatch {};
            namespace inner { struct lap {}; }
            namespace alias = inner;
            template <typename T> struct formatter {};
            template <typename A, typename B> struct pair_of {};
            template <typename T, typename U = int> struct with_default {};
            template <bool B> struct flag {};
            template <char C> struct letter {};
            /// @brief Macro-qualified.
            template <> struct formatter<SPEC_NS::stopwatch> {};
            /// @brief Qualified as declared.
            template <> struct formatter<inner::lap> {};
            /// @brief Second argument.
            template <> struct pair_of<int, SPEC_NS::inner::lap> {};
            /// @brief Default omitted, comment kept out.
            template <> struct with_default<SPEC_NS::stopwatch /* ::x */> {};
            /// @brief Namespace alias.
            template <> struct with_default<alias::lap> {};
            /// @brief Expression.
            template <> struct flag<(sizeof(inner::lap) > 0)> {};
            /// @brief Literal.
            template <> struct letter<':'> {};
            /// @brief Nested.
            template <> struct formatter<pair_of<SPEC_NS::stopwatch, int>> {};
            template <typename T> constexpr int size_v = 0;
            /// @brief Size.
            template <> constexpr int size_v<SPEC_NS::stopwatch> = 1;
            template <typename T> int id() { return 0; }
            /// @brief Id.
            template <> inline int id<SPEC_NS::stopwatch>() { return 1; }
            }
            """;

        // Act
        var ns = ParseInlineHeader(header).Namespaces.Single(n => n.QualifiedName == "spec");
        var names = ns.Classes.Where(c => c.IsSpecialization).Select(c => c.Name).ToList();

        // Assert
        Assert.Equal(
            [
                "formatter<spec::stopwatch>",
                "formatter<inner::lap>",
                "pair_of<int, spec::inner::lap>",
                "with_default<spec::stopwatch>",
                "with_default<spec::inner::lap>",
                "flag<(sizeof(inner::lap) > 0)>",
                "letter<':'>",
                "formatter<spec::pair_of<spec::stopwatch, int>>",
            ],
            names);
        Assert.Contains(ns.Variables, v => v.Name == "size_v<spec::stopwatch>");
        Assert.Equal("<spec::stopwatch>", ns.FreeFunctions.Single(f => f.Name == "id" && f.IsSpecialization).TemplateArguments);
    }

    /// <summary>
    ///     Validates that explicit and partial variable template specializations are named with their template
    ///     argument as written, and fall back to clang's arguments when the argument is a template-id written with
    ///     spaces around its angle brackets.
    /// </summary>
    /// <remarks>
    ///     Regression test: the spaced template-ids (<c>comparison_selected&lt;ComparisonTypeBox &lt; int &gt; &gt;</c>)
    ///     were named <c>comparison_selected&lt;ComparisonTypeBox &lt; int&gt;</c>. clang 18 spells the partial
    ///     specialization's argument without its namespace.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ComparisonTemplateArgumentVariableSpecializations_NamedAsWrittenOrByClang()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var variables = ParseFixtureHeader("ComparisonTemplateArgumentFixtures.h").Variables;
        var names = variables.Where(v => v.IsSpecialization).Select(v => v.Name).ToList();

        // Assert
        Assert.Contains("comparison_selected<ComparisonBox<(1 > 2)>>", names);
        Assert.Contains("comparison_selected<fixtures::ComparisonTypeBox<int>>", names);
        Assert.Contains(
            names,
            name => name is "comparison_selected<fixtures::ComparisonTypeBox<T *>>" or "comparison_selected<ComparisonTypeBox<T *>>");
        Assert.Equal(3, names.Count);
    }

    /// <summary>
    ///     Validates that default arguments holding parenthesized less-than and greater-than comparisons, and a
    ///     conditional on such a comparison, are returned as written.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ComparisonDefaultArguments_ReturnedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("ComparisonTemplateArgumentFixtures.h");
        var configure = fixturesNs.Classes.Single(c => c.Name == "ComparisonHolder").Members.Single(m => m.Name == "configure");
        var take = fixturesNs.FreeFunctions.Single(f => f.Name == "comparison_take");

        // Assert
        Assert.Equal(
            ["(comparison_low < comparison_high)", "(comparison_low > comparison_high)"],
            configure.Parameters.Select(p => p.DefaultValue));
        Assert.Equal(
            new string?[] { null, "(comparison_low < comparison_high) ? 1 : 2" },
            take.Parameters.Select(p => p.DefaultValue));
        Assert.Equal("ComparisonBox<(1 > 2)> (*)(int)", take.Parameters[0].TypeName);
    }

    /// <summary>
    ///     Validates that a comment holding an apostrophe inside the template arguments of an explicit specialization
    ///     opens no character literal, so the arguments are still read up to their closing <c>&gt;</c>, and that each
    ///     comment is dropped from the name, so a line comment cannot comment out the closing <c>&gt;</c>.
    /// </summary>
    /// <remarks>Regression test: the name kept the comments, as in <c>Box&lt;'y' // isn't a digit &gt;</c>.</remarks>
    [Fact]
    public void ClangAstParser_Parse_SpecializationArgumentsWithCommentApostrophes_NamedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: block and line comments with apostrophes between the arguments and the closing '>', which the
        // names must not keep
        var dir = Path.Join(Path.GetTempPath(), $"apimark-commented-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var header = Path.Join(dir, "commented.h");
            File.WriteAllText(
                header,
                "#pragma once\nnamespace commented {\n" +
                "/// @brief A box.\n/// @tparam C The character.\ntemplate <char C> struct Box {};\n" +
                "/// @brief The box for a greater-than character.\ntemplate <> struct Box<'>' /* it's the last */> {};\n" +
                "/// @brief The box for a letter.\ntemplate <> struct Box<'y' // isn't a digit\n> {};\n" +
                "}\n");
            var options = new CppGeneratorOptions { LibraryName = "Commented", PublicIncludeRoots = [dir] };

            // Act
            var result = ClangAstParser.Parse([header], options);

            // Assert
            var classes = result.Namespaces.Single(n => n.QualifiedName == "commented").Classes;
            Assert.Contains(classes, c => c.IsSpecialization && c.Name == "Box<'>'>");
            Assert.Contains(classes, c => c.IsSpecialization && c.Name == "Box<'y'>");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that an explicit specialization whose C++20 string template argument holds two spaces in a row is
    ///     named with the string as written, while the whitespace around the argument outside the literal is collapsed.
    /// </summary>
    /// <remarks>Regression test: the spaces inside the string were collapsed, naming <c>TextBox&lt;"a b"&gt;</c>.</remarks>
    [Fact]
    public void ClangAstParser_Parse_StringTemplateArgumentSpecialization_LiteralWhitespaceKept()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: a specialization for text with two spaces in a row, with extra whitespace outside the literal
        var dir = Path.Join(Path.GetTempPath(), $"apimark-spaced-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var header = Path.Join(dir, "spaced.h");
            File.WriteAllText(
                header,
                "#pragma once\nnamespace spaced {\n" +
                "/// @brief Fixed-size text.\n/// @tparam N The number of characters.\n" +
                "template <decltype(sizeof(0)) N> struct FixedText {\n" +
                "    /// @brief The characters.\n    char text[N];\n" +
                "    /// @brief Copies a string literal.\n    /// @param s The string literal.\n" +
                "    constexpr FixedText(const char (&s)[N]) { for (decltype(sizeof(0)) i = 0; i < N; ++i) { text[i] = s[i]; } }\n" +
                "};\n" +
                "/// @brief A box.\n/// @tparam Text The text.\ntemplate <FixedText Text> struct TextBox {};\n" +
                "/// @brief The box for spaced text.\ntemplate <> struct TextBox<  \"a  b\"\n> {};\n" +
                "}\n");
            var options = new CppGeneratorOptions { LibraryName = "Spaced", PublicIncludeRoots = [dir], CppStandard = "c++20" };

            // Act
            var result = ClangAstParser.Parse([header], options);

            // Assert
            Assert.Empty(result.Errors);
            var classes = result.Namespaces.Single(n => n.QualifiedName == "spaced").Classes;
            Assert.Contains(classes, c => c.IsSpecialization && c.Name == "TextBox<\"a  b\">");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the return type of a function returning a function pointer to a class template
    ///     specialization whose argument is a C++20 string literal holding a parenthesis, an escaped quote, or a comma,
    ///     or a UTF-8 character literal, is returned as an abstract declarator, and that a parameter of such a type and
    ///     default arguments holding such specializations are kept.
    /// </summary>
    /// <remarks>Regression test: a <c>(</c> or <c>)</c> inside the literal was taken for a real parenthesis.</remarks>
    [Fact]
    public void ClangAstParser_Parse_StringTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var functions = ParseCpp20FixtureHeader("StringTemplateArgumentFixtures.h").FreeFunctions;
        CppFunction Function(string name) => functions.Single(f => f.Name == name);

        // Assert: returns
        Assert.Equal("TextBox<\"a)b\"> (*)(double)", Function("text_close_handler").ReturnTypeName);
        Assert.Equal("TextBox<\"x\\\"(y\"> (*)(double)", Function("text_escaped_handler").ReturnTypeName);
        Assert.Equal("TextBox<\",\"> (*)(double)", Function("text_comma_handler").ReturnTypeName);
        Assert.Equal("Utf8LiteralBox<u8'('> (*)(double)", Function("utf8_open_handler").ReturnTypeName);
        Assert.Equal("int", Assert.Single(Function("text_escaped_handler").Parameters).TypeName);

        // Assert: parameters and defaults
        var take = Function("text_take");
        Assert.Equal("void", take.ReturnTypeName);
        Assert.Equal("TextBox<\"a)b\"> (*)(int)", Assert.Single(take.Parameters).TypeName);
        var defaults = Function("text_defaults");
        Assert.Equal("void", defaults.ReturnTypeName);
        Assert.Equal(["TextBox<\"a)b\">", "TextBox<\",\">"], defaults.Parameters.Select(p => p.TypeName));
        Assert.Equal(["TextBox<\"a)b\">{}", "TextBox<\",\">{}"], defaults.Parameters.Select(p => p.DefaultValue));
    }

    /// <summary>
    ///     Validates that an exception specification holding a C++20 string template argument with two spaces in a
    ///     row is returned as the function's qualifiers with the string as written.
    /// </summary>
    /// <remarks>Regression test: the qualifiers collapsed the spaces inside the string to one.</remarks>
    [Fact]
    public void ClangAstParser_Parse_StringTemplateArgumentInExceptionSpecification_LiteralWhitespaceKept()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var check = ParseCpp20FixtureHeader("StringTemplateArgumentFixtures.h").FreeFunctions.Single(f => f.Name == "text_spaced_check");

        // Assert
        Assert.Equal("void", check.ReturnTypeName);
        Assert.Equal("noexcept(sizeof(TextBox<\"a  b\">) > 0)", check.Qualifiers);
        Assert.Empty(check.Parameters);
    }

    /// <summary>
    ///     Validates that a function declared without parameter names or a comment and then defined with
    ///     them is returned once, with the definition's parameter names and doc comment and the
    ///     declaration's default argument.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_RedeclaredFunction_ReturnedOnceWithLaterNamesAndDoc()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("RedeclarationFixtures.h");

        // Assert
        var sum = Assert.Single(fixturesNs.FreeFunctions, f => f.Name == "redeclared_sum");
        Assert.Equal("int", sum.ReturnTypeName);
        Assert.Equal(["a", "b"], sum.Parameters.Select(p => p.Name));
        Assert.Equal("2", sum.Parameters[1].DefaultValue);
        Assert.Equal("Adds two values.", sum.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that an <c>extern</c> variable and its definition, an opaque enum and its definition,
    ///     and a repeated <c>typedef</c> are each returned once, the enum with its values and the variable
    ///     with the qualifiers of its definition.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_RedeclaredVariableEnumAndTypedef_ReturnedOnce()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("RedeclarationFixtures.h");

        // Assert
        var counter = Assert.Single(fixturesNs.Variables, v => v.Name == "redeclared_counter");
        Assert.Equal("Counts the calls.", counter.Doc?.Summary);
        Assert.Null(counter.StorageClass);
        Assert.True(counter.IsInline);
        var mode = Assert.Single(fixturesNs.Enums, e => e.Name == "RedeclaredMode");
        Assert.Equal(["First", "Second"], mode.Values.Select(v => v.Name));
        Assert.Equal("The modes of a redeclared enum.", mode.Doc?.Summary);
        var handle = Assert.Single(fixturesNs.TypeAliases, a => a.Name == "redeclared_handle_t");
        Assert.Equal("A handle declared twice.", handle.Doc?.Summary);
    }

    /// <summary>Validates that a function template declared and then defined is returned once, with its template parameter and doc.</summary>
    [Fact]
    public void ClangAstParser_Parse_RedeclaredFunctionTemplate_ReturnedOnce()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("RedeclarationFixtures.h");

        // Assert
        var identity = Assert.Single(fixturesNs.FreeFunctions, f => f.Name == "redeclared_identity");
        Assert.Equal("T", Assert.Single(identity.TemplateParams).Name);
        Assert.Equal("Returns its argument.", identity.Doc?.Summary);
    }

    /// <summary>Validates that a function declared in one namespace block and defined in a later block of the same namespace is returned once.</summary>
    [Fact]
    public void ClangAstParser_Parse_RedeclarationInReopenedNamespace_ReturnedOnce()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("RedeclarationFixtures.h");

        // Assert
        var scale = Assert.Single(fixturesNs.FreeFunctions, f => f.Name == "redeclared_scale");
        Assert.Equal("Scales a value.", scale.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that a module-cleanup macro which, like CppUnitTest.h's <c>TEST_MODULE_CLEANUP</c>,
    ///     declares a prototype, a guard, and the definition head of the user's function with a calling
    ///     convention returns the function once, with a <c>void</c> return type and the comment above the
    ///     macro use, and no guard.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MacroModuleCleanup_ReturnedOnceWithVoidReturn()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseMacroFixture();

        // Assert
        var cleanup = Assert.Single(fixturesNs.FreeFunctions, f => f.Name == "ModuleCleanup");
        Assert.Equal("void", cleanup.ReturnTypeName);
        Assert.Equal("Cleans up the test module.", cleanup.Doc?.Summary);
        Assert.DoesNotContain(fixturesNs.FreeFunctions, f => f.Name.Contains("_ONLY_ONE_", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that member function templates, a static member template, a constructor template, and a
    ///     protected member template are returned once each with their template parameters and docs, and
    ///     that the instantiations clang adds after them are not returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MemberFunctionTemplates_ReturnedWithTemplateParameters()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var widget = ParseFixtureHeader("MemberTemplateFixtures.h").Classes.Single(c => c.Name == "TemplateMemberWidget");

        // Assert: one entry per template, with the templated signature rather than an instantiation
        var asMethod = Assert.Single(widget.Members, m => m.Name == "as");
        Assert.Equal("T", asMethod.ReturnTypeName);
        Assert.Equal("typename T", Assert.Single(asMethod.TemplateParams).Declaration);
        Assert.Equal("The target type.", Assert.Single(asMethod.Doc!.TemplateParams).Description);
        var make = Assert.Single(widget.Members, m => m.Name == "make");
        Assert.True(make.IsStatic);
        Assert.Equal(["typename T", "int N = 2"], make.TemplateParams.Select(p => p.Declaration));
        Assert.Equal("T", Assert.Single(make.Parameters).TypeName);
        var constructor = Assert.Single(widget.Members, m => m.IsConstructor);
        Assert.Equal("U", Assert.Single(constructor.TemplateParams).Name);
        Assert.Equal("U", Assert.Single(constructor.Parameters).TypeName);
        Assert.Equal(CppAccessibility.Protected, Assert.Single(widget.Members, m => m.Name == "protected_as").Accessibility);
    }

    /// <summary>
    ///     Validates that a using-declaration naming a base member function template adds it to the derived
    ///     class with the using-declaration's access and comment and the template's parameters.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UsingDeclaration_MemberFunctionTemplate_AddedToDerived()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("MemberTemplateFixtures.h").Classes.Single(c => c.Name == "TemplateMemberDerived");

        // Assert
        var asMethod = Assert.Single(derived.Members, m => m.Name == "as");
        Assert.Equal(CppAccessibility.Public, asMethod.Accessibility);
        Assert.Equal("T", Assert.Single(asMethod.TemplateParams).Name);
        Assert.Equal("Converts the value, exposed from the base class.", asMethod.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that unnamed records and an unnamed enum named by a namespace-scope <c>typedef</c> are
    ///     returned as the class or enum of the typedef's name with their fields, values, and docs, that the
    ///     typedef is not returned as an alias as well, and that a second typedef declarator naming a
    ///     pointer stays an alias.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TypedefNamedRecords_ReturnedAsNamedClassesAndEnum()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var fixturesNs = ParseFixtureHeader("TypedefRecordFixtures.h");

        // Assert: the records and the enum take the typedef names
        var point = Assert.Single(fixturesNs.Classes, c => c.Name == "point_t");
        Assert.Equal(["x", "y"], point.Fields.Select(f => f.Name));
        Assert.Equal("The horizontal coordinate.", point.Fields[0].Doc?.Summary);
        Assert.Equal("A point in the plane.", point.Doc?.Summary);
        Assert.Equal(["i", "f"], fixturesNs.Classes.Single(c => c.Name == "number_t").Fields.Select(f => f.Name));
        var mode = Assert.Single(fixturesNs.Enums, e => e.Name == "power_mode_t");
        Assert.Equal(["power_on", "power_off"], mode.Values.Select(v => v.Name));
        Assert.Contains(fixturesNs.Classes, c => c.Name == "multi_t");

        // Assert: the naming typedefs are not aliases, the pointer typedef is
        Assert.DoesNotContain(fixturesNs.TypeAliases, a => a.Name is "point_t" or "number_t" or "power_mode_t" or "multi_t");
        Assert.Equal("struct multi_t *", Assert.Single(fixturesNs.TypeAliases, a => a.Name == "multi_ptr_t").UnderlyingTypeName);
    }

    /// <summary>
    ///     Validates that an unnamed record and an unnamed enum named by a public class-scope <c>typedef</c>
    ///     are returned as a nested class and a nested enum named after the typedef.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClassScopeTypedefNamedRecord_ReturnedAsNestedClass()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var host = ParseFixtureHeader("TypedefRecordFixtures.h").Classes.Single(c => c.Name == "TypedefRecordHost");

        // Assert
        var cell = Assert.Single(host.NestedClasses, c => c.Name == "cell_t");
        Assert.Equal("a", Assert.Single(cell.Fields).Name);
        Assert.Equal("A cell of the host.", cell.Doc?.Summary);
        Assert.Equal("cell_empty", Assert.Single(Assert.Single(host.Enums, e => e.Name == "cell_kind_t").Values).Name);
        Assert.Empty(host.TypeAliases);
    }

    /// <summary>
    ///     Validates that explicit and partial specializations of a member class template are returned as
    ///     nested specializations named with their template arguments as written, next to the primary.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MemberClassTemplateSpecializations_ReturnedAsNestedSpecializations()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var host = ParseFixtureHeader("MemberSpecializationFixtures.h").Classes.Single(c => c.Name == "SpecializationHost");

        // Assert
        Assert.False(Assert.Single(host.NestedClasses, c => c.Name == "inner").IsSpecialization);
        var explicitSpecialization = Assert.Single(host.NestedClasses, c => c.Name == "inner<int>");
        Assert.True(explicitSpecialization.IsSpecialization);
        Assert.Empty(explicitSpecialization.TemplateParams);
        Assert.Equal("number", Assert.Single(explicitSpecialization.Fields).Name);
        Assert.Equal("Describes int.", explicitSpecialization.Doc?.Summary);
        var partial = Assert.Single(host.NestedClasses, c => c.Name == "inner<T*>");
        Assert.True(partial.IsSpecialization);
        Assert.Equal("T", Assert.Single(partial.TemplateParams).Name);
    }

    /// <summary>
    ///     Validates that a partial specialization of a member class template of a class template, whose name is
    ///     spelled through a macro so its arguments cannot be read from the header, names clang's canonical
    ///     template parameters after the parameters in scope at each template depth: the host's and its own.
    /// </summary>
    /// <remarks>
    ///     Regression test: only depth-0 canonical names were renamed, and after the specialization's own
    ///     parameters, so the arguments read <c>&lt;C, type-parameter-1-0 *&gt;</c>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MacroNamedMemberPartialSpecialization_NamesParametersOfEachDepth()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var host = ParseFixtureHeader("MemberSpecializationFixtures.h").Classes.Single(c => c.Name == "SpecializationTemplateHost");

        // Assert
        var partial = Assert.Single(host.NestedClasses, c => c.IsSpecialization);
        Assert.Equal("pair_inner<A, C *>", partial.Name);
        Assert.Equal("C", Assert.Single(partial.TemplateParams).Name);
    }

    /// <summary>
    ///     Validates that a partial specialization written through a macro, whose arguments cannot be read from the
    ///     header, names a dependent template-id of its arguments without a scope qualifier, so the name is the same
    ///     with every clang version.
    /// </summary>
    /// <remarks>
    ///     Regression test: clang 22 reports the argument as <c>outer::view&lt;type-parameter-0-0&gt;</c> and clang 18
    ///     as <c>view&lt;type-parameter-0-0&gt;</c>, so the name and page path depended on the clang version.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MacroWrittenPartialSpecialization_DependentTemplateIdUnqualified()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace outer {
            inline namespace v1 {
            /// @brief A view.
            template <typename Char> class view {};
            namespace detail {
            /// @brief A constant for a type.
            template <typename T, typename Char> struct type_constant {};
            #define OUTER_TYPE_CONSTANT(Type) template <typename Char> struct type_constant<Type, Char> {}
            /// @brief The constant of a view.
            OUTER_TYPE_CONSTANT(view<Char>);
            #define OUTER_CHAR_CONSTANT(Type) template <> struct type_constant<Type, char> {}
            /// @brief The constant of a view of char.
            OUTER_CHAR_CONSTANT(view<char>);
            }
            }
            }
            """;

        // Act
        var result = ParseInlineHeader(header);

        // Assert: the dependent template-id is unqualified; a complete type is qualified by every clang version
        var names = result.Namespaces.SelectMany(ns => ns.Classes).Select(c => c.Name).ToList();
        Assert.Contains("type_constant<view<Char>, Char>", names);
        Assert.Contains("type_constant<outer::view<char>, char>", names);
    }

    /// <summary>
    ///     Validates that the constructors of a class template and of a partial specialization are named after the
    ///     class alone, without its template arguments.
    /// </summary>
    /// <remarks>
    ///     Regression test: they were named <c>A&lt;T&gt;</c>, and with clang 18 a constructor of a partial
    ///     specialization was named <c>box&lt;type-parameter-0-0, M, true&gt;</c>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ClassTemplateConstructors_NamedWithoutTemplateArguments()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace ctors {
            /// @brief A class template.
            template <typename T> class A {
            public:
                /// @brief Creates the value.
                A() {}
            };
            /// @brief A box.
            template <class U, unsigned M, bool B> class box {};
            /// @brief A box of a set flag.
            template <class U, unsigned M> class box<U, M, true> : U {
            public:
                /// @brief Creates the box.
                box() = default;
            };
            }
            """;

        // Act
        var classes = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "ctors").Classes;

        // Assert
        Assert.Equal("A", Assert.Single(classes.Single(c => c.Name == "A").Members, m => m.IsConstructor).Name);
        Assert.Equal("box", Assert.Single(classes.Single(c => c.Name == "box<U, M, true>").Members, m => m.IsConstructor).Name);
    }

    /// <summary>
    ///     Validates that a dependent template name passed as a template template argument keeps its qualifier in the
    ///     underlying type of an alias template, also one whose qualifier holds template arguments or dependent
    ///     template components of its own (<c>Q::template nested&lt;int&gt;::template fn</c>), at any depth.
    /// </summary>
    /// <remarks>
    ///     Regression test: clang 18 prints <c>Q::template fn</c> there as <c>template fn</c>, so the alias read
    ///     <c>apply&lt;template fn, T...&gt;</c>; the restored qualifier then stopped at an earlier <c>template</c>
    ///     keyword and lost <c>Q::</c>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_DependentTemplateNameArgument_KeepsQualifier()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace meta {
            /// @brief Applies a template.
            template <template <class...> class F, class... T> struct apply {};
            /// @brief Quotes a template.
            template <template <class...> class F> struct quote { template <class... T> using fn = F<T...>; };
            /// @brief Applies the template a quoted class holds.
            template <class Q, class... T> using apply_q = apply<Q::template fn, T...>;
            /// @brief Applies a template through its quote.
            template <template <class...> class F, class... T> using apply_quote = apply<quote<F>::template fn, T...>;
            /// @brief Applies a template nested in a dependent template.
            template <class Q, class... T> using apply_nested = apply<Q::template nested<int>::template fn, T...>;
            /// @brief Applies a template nested two dependent templates deep.
            template <class Q, class... T> using apply_deep = apply<meta::quote<Q::template outer>::template inner<T...>::template fn, T...>;
            }
            """;

        // Act
        var aliases = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "meta").TypeAliases;

        // Assert
        Assert.Equal("apply<Q::template fn, T...>", aliases.Single(a => a.Name == "apply_q").UnderlyingTypeName);
        Assert.Equal("apply<quote<F>::template fn, T...>", aliases.Single(a => a.Name == "apply_quote").UnderlyingTypeName);
        Assert.Equal("apply<Q::template nested<int>::template fn, T...>", aliases.Single(a => a.Name == "apply_nested").UnderlyingTypeName);
        Assert.Equal(
            "apply<meta::quote<Q::template outer>::template inner<T...>::template fn, T...>",
            aliases.Single(a => a.Name == "apply_deep").UnderlyingTypeName);
    }

    /// <summary>
    ///     Validates that explicit and partial variable template specializations are returned as variables
    ///     marked as specializations, named with their template arguments as written, with their values and
    ///     docs, and that explicit and implicit instantiations are not returned.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_VariableTemplateSpecializations_ReturnsExplicitAndPartialOnly()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var variables = ParseFixtureHeader("MemberSpecializationFixtures.h").Variables;

        // Assert
        Assert.False(Assert.Single(variables, v => v.Name == "spec_size_v").IsSpecialization);
        var explicitSpecialization = Assert.Single(variables, v => v.Name == "spec_size_v<int>");
        Assert.True(explicitSpecialization.IsSpecialization);
        Assert.Empty(explicitSpecialization.TemplateParams);
        Assert.Equal("4", explicitSpecialization.Value);
        Assert.Equal("The size class of int.", explicitSpecialization.Doc?.Summary);
        var partial = Assert.Single(variables, v => v.Name == "spec_size_v<T*>");
        Assert.Equal("T", Assert.Single(partial.TemplateParams).Name);
        Assert.Equal("8", partial.Value);
        Assert.Equal(3, variables.Count(v => v.Name.StartsWith("spec_size_v", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Validates that using-declarations naming a base alias, class, enum, and typedef are returned as class type
    ///     aliases named after the target and aliasing the name as written, documented by the using-declaration's
    ///     comment, else the target's.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TypeUsingDeclarations_ReturnedAsClassAliases()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("UsingDeclarationFixtures.h").Classes.Single(c => c.Name == "UsingTypeDerived");

        // Assert
        Assert.Equal(["value_type", "node", "kind", "size_type"], derived.TypeAliases.Select(a => a.Name));
        var valueType = derived.TypeAliases[0];
        Assert.Equal("UsingTypeBase::value_type", valueType.UnderlyingTypeName);
        Assert.Equal("The value type, exposed from the base class.", valueType.Doc?.Summary);
        Assert.Equal("A node of the base.", derived.TypeAliases[1].Doc?.Summary);
        Assert.Equal("UsingTypeBase::size_type", derived.TypeAliases[3].UnderlyingTypeName);
    }

    /// <summary>
    ///     Validates that a using-declaration naming a member function template of a base declared in another header
    ///     adds it to the derived class with its template parameters as written in the base's header.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UsingDeclaration_BaseTemplateInOtherHeader_ReadsParametersFromBaseHeader()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("UsingDeclarationFixtures.h").Classes.Single(c => c.Name == "UsingTypeDerived");

        // Assert
        var convert = Assert.Single(derived.Members, m => m.Name == "convert");
        Assert.Equal("typename U", Assert.Single(convert.TemplateParams).Declaration);
        Assert.Equal("Converts the derived object, exposed from the base class.", convert.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that an inheriting-constructor declaration adds the base constructors to the derived class, named
    ///     after it, with the base constructor's access and template parameters (read as written from the base's own
    ///     header) and the using-declaration's comment, and that the base copy and move constructors and an inherited
    ///     constructor the class hides are not added.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_InheritingConstructors_ListedOnDerivedWithBaseAccess()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("UsingDeclarationFixtures.h").Classes.Single(c => c.Name == "UsingTypeDerived");
        var constructors = derived.Members.Where(m => m.IsConstructor).ToList();

        // Assert: the inherited constructors, named after the derived class
        Assert.All(constructors, c => Assert.Equal("UsingTypeDerived", c.Name));
        var fromValue = Assert.Single(constructors, c => c.Parameters is [{ TypeName: "int" }]);
        Assert.Equal(CppAccessibility.Public, fromValue.Accessibility);
        Assert.Equal("Inherits the constructors of the base class.", fromValue.Doc?.Summary);
        var fromPointer = Assert.Single(constructors, c => c.Parameters is [{ TypeName: "T *" }]);
        Assert.Equal("typename T", Assert.Single(fromPointer.TemplateParams).Declaration);
        Assert.Equal(CppAccessibility.Protected, Assert.Single(constructors, c => c.Parameters is [{ TypeName: "const char *" }]).Accessibility);

        // Assert: the class's own constructor hides the inherited one; copy and move are not inherited
        var fromTwo = Assert.Single(constructors, c => c.Parameters.Count == 2);
        Assert.Equal("Creates a derived object from two values, hiding the inherited constructor.", fromTwo.Doc?.Summary);
        Assert.Equal(4, constructors.Count);
    }

    /// <summary>
    ///     Validates that using-declarations naming members of a dependent base are returned as written, with the name
    ///     they bring in, their access, and their doc comments.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_DependentUsingDeclarations_ReturnedAsWritten()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("UsingDeclarationFixtures.h").Classes.Single(c => c.Name == "DependentDerived");

        // Assert
        Assert.Equal(
            ["using DependentBase<T>::run;", "using typename DependentBase<T>::value_type;", "using DependentBase<T>::DependentBase;"],
            derived.UsingDeclarations.Select(u => u.Declaration));
        Assert.Equal(["run", "value_type", "DependentBase"], derived.UsingDeclarations.Select(u => u.Name));
        Assert.All(derived.UsingDeclarations, u => Assert.Equal(CppAccessibility.Public, u.Accessibility));
        Assert.Equal("Runs the base, exposed from the dependent base.", derived.UsingDeclarations[0].Doc?.Summary);
    }

    /// <summary>Validates that a pack-expansion using-declaration of dependent bases is returned with its ellipsis.</summary>
    [Fact]
    public void ClangAstParser_Parse_PackExpansionUsingDeclaration_KeepsEllipsis()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var overloaded = ParseFixtureHeader("UsingDeclarationFixtures.h").Classes.Single(c => c.Name == "Overloaded");

        // Assert
        var usingDeclaration = Assert.Single(overloaded.UsingDeclarations);
        Assert.Equal("using Ts::operator()...;", usingDeclaration.Declaration);
        Assert.Equal("operator()", usingDeclaration.Name);
    }

    /// <summary>
    ///     Validates that a using-declaration of a dependent base's conversion operator whose type is qualified is named
    ///     after the whole operator, not after the last <c>::</c> of its type.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ConversionUsingDeclaration_NamedAfterOperator()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange / Act
        var derived = ParseFixtureHeader("UsingDeclarationFixtures.h").Classes.Single(c => c.Name == "ConvertingDerived");

        // Assert
        var usingDeclaration = Assert.Single(derived.UsingDeclarations);
        Assert.Equal("using ConvertingBase<T>::operator UsingTypeBase::size_type;", usingDeclaration.Declaration);
        Assert.Equal("operator UsingTypeBase::size_type", usingDeclaration.Name);
    }

    /// <summary>
    ///     The longest string .NET can hold (<c>0x3FFFFFDF</c> characters); clang output longer than this
    ///     could not be read into one string before the output was streamed.
    /// </summary>
    private const long MaxStringLength = 0x3FFFFFDF;

    /// <summary>
    ///     Writes a stand-in for clang that ignores its arguments and runs the given script body: a
    ///     <c>.cmd</c> file on Windows, else an executable <c>sh</c> script.
    /// </summary>
    /// <param name="directory">The folder to create the script in.</param>
    /// <param name="windowsBody">The <c>cmd</c> lines, without <c>@echo off</c>.</param>
    /// <param name="shellBody">The <c>sh</c> lines, without the <c>#!/bin/sh</c> line.</param>
    /// <returns>The absolute path of the script.</returns>
    private static string CreateFakeClangScript(string directory, string windowsBody, string shellBody)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Process.Start runs a .cmd file through cmd.exe itself (see CreateHangingScript)
            var scriptPath = Path.Join(directory, "fake-clang.cmd");
            File.WriteAllText(scriptPath, "@echo off\r\n" + windowsBody.ReplaceLineEndings("\r\n"));
            return scriptPath;
        }

        var shPath = Path.Join(directory, "fake-clang.sh");
        File.WriteAllText(shPath, "#!/bin/sh\n" + shellBody.ReplaceLineEndings("\n"));
        File.SetUnixFileMode(
            shPath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        return shPath;
    }

    /// <summary>
    ///     Writes a stand-in for clang that prints the given files to stdout in order, the middle one
    ///     <paramref name="repeatCount"/> times, and exits with code 0.
    /// </summary>
    /// <param name="directory">The folder to create the script in.</param>
    /// <param name="headPath">The file printed first.</param>
    /// <param name="repeatedPath">The file printed <paramref name="repeatCount"/> times.</param>
    /// <param name="repeatCount">The number of times to print <paramref name="repeatedPath"/>.</param>
    /// <param name="tailPath">The file printed last.</param>
    /// <returns>The absolute path of the script.</returns>
    private static string CreateRepeatingClangScript(
        string directory,
        string headPath,
        string repeatedPath,
        int repeatCount,
        string tailPath)
    {
        // cmd's own type command writes only a few tens of MB per second, so on Windows the files are
        // written with one Windows PowerShell call (part of Windows) through the raw stdout stream
        var count = repeatCount.ToString(CultureInfo.InvariantCulture);
        return CreateFakeClangScript(
            directory,
            $$"""
            powershell -NoProfile -NonInteractive -Command "$o = [Console]::OpenStandardOutput(); $h = [IO.File]::ReadAllBytes('{{headPath}}'); $r = [IO.File]::ReadAllBytes('{{repeatedPath}}'); $t = [IO.File]::ReadAllBytes('{{tailPath}}'); $o.Write($h, 0, $h.Length); foreach ($i in 1..{{count}}) { $o.Write($r, 0, $r.Length) }; $o.Write($t, 0, $t.Length); $o.Flush()"
            exit /b 0

            """,
            $"""
            cat "{headPath}"
            i=0
            while [ "$i" -lt {count} ]; do cat "{repeatedPath}"; i=$((i+1)); done
            cat "{tailPath}"
            exit 0

            """);
    }

    /// <summary>
    ///     Validates that clang JSON output longer than the longest .NET string is parsed, and the
    ///     declarations of the supplied header are returned, because the output is streamed rather than
    ///     read into one string.
    /// </summary>
    /// <remarks>
    ///     A stand-in for clang prints over 1.07 billion characters: a translation unit whose first
    ///     declaration, a class in a header that is not supplied, holds millions of fields, followed by
    ///     a class in the supplied header. The test needs about as much free space in the temporary
    ///     folder while it runs, and deletes every file it creates.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_AstOutputLongerThanMaximumStringLength_ReturnsOwnedDeclarations()
    {
        // Arrange: a supplied header under the include root, and a header outside it
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkLargeAstTest_" + Guid.NewGuid().ToString("N"));
        var includeDir = Path.Join(tempDir, "include");
        var depsDir = Path.Join(tempDir, "deps");
        Directory.CreateDirectory(includeDir);
        Directory.CreateDirectory(depsDir);
        try
        {
            var header = Path.Join(includeDir, "widget.h");
            var otherHeader = Path.Join(depsDir, "other.h");
            File.WriteAllText(header, "/// A widget.\nclass Widget {};\n");
            File.WriteAllText(otherHeader, "struct Other {\n  int field;\n};\n");
            var headerJson = header.Replace('\\', '/');
            var otherJson = otherHeader.Replace('\\', '/');

            // Arrange: the JSON pieces — the translation unit and the class of the other header, a
            // chunk of about 10 MiB of its fields, and the end of that class plus the supplied header's class
            var headPath = Path.Join(tempDir, "head.json");
            File.WriteAllText(
                headPath,
                "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
                "{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\"," +
                $"\"loc\":{{\"offset\":7,\"file\":\"{otherJson}\",\"line\":1,\"col\":8,\"tokLen\":5}}," +
                "\"range\":{\"begin\":{\"offset\":0,\"col\":1,\"tokLen\":6},\"end\":{\"offset\":29,\"line\":3,\"col\":1,\"tokLen\":1}}," +
                "\"name\":\"Other\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[");
            const string field =
                "{\"id\":\"0x3\",\"kind\":\"FieldDecl\",\"loc\":{\"offset\":20,\"line\":2,\"col\":7,\"tokLen\":5}," +
                "\"range\":{\"begin\":{\"offset\":16,\"col\":3,\"tokLen\":3},\"end\":{\"offset\":20,\"col\":7,\"tokLen\":5}}," +
                "\"name\":\"field\",\"type\":{\"qualType\":\"int\"}},";
            var chunkPath = Path.Join(tempDir, "chunk.json");
            var fieldsPerChunk = (10 * 1024 * 1024 / field.Length) + 1;
            using (var chunk = new StreamWriter(chunkPath))
            {
                for (var i = 0; i < fieldsPerChunk; i++)
                {
                    chunk.Write(field);
                }
            }

            var tailPath = Path.Join(tempDir, "tail.json");
            File.WriteAllText(
                tailPath,
                "{\"id\":\"0x4\",\"kind\":\"FieldDecl\",\"loc\":{},\"name\":\"last\",\"type\":{\"qualType\":\"int\"}}]}," +
                "{\"id\":\"0x5\",\"kind\":\"CXXRecordDecl\"," +
                $"\"loc\":{{\"offset\":20,\"file\":\"{headerJson}\",\"line\":2,\"col\":7,\"tokLen\":6}}," +
                "\"range\":{\"begin\":{\"offset\":14,\"col\":1,\"tokLen\":5},\"end\":{\"offset\":28,\"col\":15,\"tokLen\":1}}," +
                "\"name\":\"Widget\",\"tagUsed\":\"class\",\"completeDefinition\":true}]}\n");

            // Arrange: enough chunks that the whole output, the files the script prints, is longer than
            // the longest string
            var chunkLength = new FileInfo(chunkPath).Length;
            var fixedLength = new FileInfo(headPath).Length + new FileInfo(tailPath).Length;
            var repeatCount = (int)(((MaxStringLength - fixedLength) / chunkLength) + 1);
            var script = CreateRepeatingClangScript(tempDir, headPath, chunkPath, repeatCount, tailPath);
            Assert.True(
                fixedLength + (repeatCount * chunkLength) > MaxStringLength,
                "The stand-in for clang must print more than the longest string.");
            var options = new CppGeneratorOptions
            {
                LibraryName = "Large",
                PublicIncludeRoots = [includeDir],
                ClangPath = script,
            };

            // Act
            var result = ClangAstParser.Parse([header], options);

            // Assert: only the supplied header's class is returned, with its location, and no errors
            Assert.Empty(result.Errors);
            var widget = Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes));
            Assert.Equal("Widget", widget.Name);
            Assert.Equal(2, widget.Location?.Line);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that a large header that is not supplied, holding thousands of declarations, contributes
    ///     nothing, while the supplied headers' declarations are returned: also those included inside its
    ///     namespace and <c>extern "C"</c> blocks, and the constructors and members a supplied class takes from
    ///     a base class declared in it, with the base constructors' access.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LargeUnownedInclude_ReturnsOnlyOwnedDeclarations()
    {
        // Skip when clang is not available
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange: a large dependency header outside the include root, generated here
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkLargeIncludeTest_" + Guid.NewGuid().ToString("N"));
        var includeDir = Path.Join(tempDir, "include");
        var depsDir = Path.Join(tempDir, "deps");
        Directory.CreateDirectory(Path.Join(includeDir, "lib"));
        Directory.CreateDirectory(depsDir);
        try
        {
            var big = new System.Text.StringBuilder("#pragma once\nnamespace big {\n");
            big.Append("/// A base class.\nclass Base {\npublic:\n  /// From a value.\n  explicit Base(int value) : value_(value) {}\n");
            big.Append("  /// A helper.\n  int helper() const { return value_; }\nprotected:\n  /// From text.\n  explicit Base(const char* text) : value_(text[0]) {}\n");
            big.Append("private:\n  int value_;\n};\n");
            for (var i = 0; i < 3000; i++)
            {
                big.Append(CultureInfo.InvariantCulture, $"/// Item {i}.\nstruct Item{i} {{ int value; int twice() const {{ return value * 2 + {i}; }} }};\n");
                big.Append(CultureInfo.InvariantCulture, $"template <typename T> T scale{i}(T v) {{ return v * {i}; }}\n");
            }

            big.Append("}\nnamespace wrap {\n#include \"../include/lib/inside.h\"\n}\n");
            big.Append("extern \"C\" {\n#include \"../include/lib/inside_c.h\"\n}\n");
            File.WriteAllText(Path.Join(depsDir, "big.h"), big.ToString());

            // Arrange: the supplied headers — one derived from the dependency's base, and two that the
            // dependency includes inside its namespace and extern "C" blocks
            var derivedHeader = Path.Join(includeDir, "lib", "derived.h");
            var insideHeader = Path.Join(includeDir, "lib", "inside.h");
            var insideCHeader = Path.Join(includeDir, "lib", "inside_c.h");
            File.WriteAllText(
                derivedHeader,
                "#pragma once\n#include \"../../deps/big.h\"\nnamespace lib {\n/// A derived class.\nclass Derived : public big::Base {\npublic:\n" +
                "  /// Takes the base constructors.\n  using big::Base::Base;\n  /// Takes the base helper.\n  using big::Base::helper;\n};\n}\n");
            File.WriteAllText(insideHeader, "#pragma once\n/// A class inside a dependency namespace.\nclass Inside { public: int value; };\n");
            File.WriteAllText(insideCHeader, "#pragma once\n/// A function inside an extern block.\nint inside_function(int value);\n");
            var options = new CppGeneratorOptions { LibraryName = "Large", PublicIncludeRoots = [includeDir] };

            // Act
            var result = ClangAstParser.Parse([derivedHeader, insideHeader, insideCHeader], options);

            // Assert: no errors, and only the supplied headers' namespaces
            Assert.Empty(result.Errors);
            Assert.Equal(
                new[] { "", "lib", "wrap" },
                result.Namespaces
                    .Where(ns => ns.Classes.Count + ns.FreeFunctions.Count > 0)
                    .Select(ns => ns.QualifiedName)
                    .Order(StringComparer.Ordinal));

            // Assert: the declarations included inside the dependency's blocks
            var inside = Assert.Single(result.Namespaces.Single(ns => ns.QualifiedName == "wrap").Classes);
            Assert.Equal("Inside", inside.Name);
            var function = Assert.Single(result.Namespaces.Single(ns => ns.QualifiedName.Length == 0).FreeFunctions);
            Assert.Equal("inside_function", function.Name);

            // Assert: the derived class takes the base helper and constructors, with the base access
            var derived = Assert.Single(result.Namespaces.Single(ns => ns.QualifiedName == "lib").Classes);
            Assert.Equal("Derived", derived.Name);
            Assert.Contains(derived.Members, m => m.Name == "helper" && !m.IsConstructor);
            var constructors = derived.Members.Where(m => m.IsConstructor).ToList();
            Assert.Equal(2, constructors.Count);
            Assert.All(constructors, c => Assert.Equal("Derived", c.Name));
            Assert.Equal(CppAccessibility.Public, Assert.Single(constructors, c => c.Parameters is [{ TypeName: "int" }]).Accessibility);
            Assert.Equal(CppAccessibility.Protected, Assert.Single(constructors, c => c.Parameters is [{ TypeName: "const char *" }]).Accessibility);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that clang JSON output that ends before its root object does is reported as an
    ///     <see cref="InvalidOperationException"/>.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_TruncatedJsonOutput_ThrowsInvalidOperationException()
    {
        // Arrange: a stand-in for clang that prints the start of a translation unit only
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkTruncatedAstTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var jsonPath = Path.Join(tempDir, "truncated.json");
            File.WriteAllText(jsonPath, "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\"");
            var options = new CppGeneratorOptions
            {
                LibraryName = "Truncated",
                PublicIncludeRoots = [],
                ClangPath = CreateFakeClangScript(tempDir, $"type \"{jsonPath}\"\nexit /b 0\n", $"cat \"{jsonPath}\"\nexit 0\n"),
            };

            // Act
            var ex = Assert.Throws<InvalidOperationException>(() => ClangAstParser.Parse(["dummy.h"], options));

            // Assert
            Assert.Contains("Failed to parse clang JSON AST output", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that clang exiting with an error without printing JSON is reported as an
    ///     <see cref="InvalidOperationException"/> that carries clang's error output.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_ClangFailsWithoutOutput_ThrowsInvalidOperationException()
    {
        // Arrange: a stand-in for clang that prints an error and fails
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkFailingClangTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var options = new CppGeneratorOptions
            {
                LibraryName = "Failing",
                PublicIncludeRoots = [],
                ClangPath = CreateFakeClangScript(
                    tempDir,
                    "echo fake clang failure 1>&2\nexit /b 3\n",
                    "echo fake clang failure >&2\nexit 3\n"),
            };

            // Act
            var ex = Assert.Throws<InvalidOperationException>(() => ClangAstParser.Parse(["dummy.h"], options));

            // Assert: the exit code and clang's error output are reported
            Assert.Contains("clang exited with code 3 and produced no JSON output", ex.Message, StringComparison.Ordinal);
            Assert.Contains("fake clang failure", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Skips a test that checks the removal of the folder created for clang when
    ///     <c>DEMA_KEEP_TEMP=1</c> asks to keep scratch folders, because that folder is then kept.
    /// </summary>
    private static void SkipWhenKeepingTemporaryFolders()
    {
        if (Environment.GetEnvironmentVariable("DEMA_KEEP_TEMP") == "1")
        {
            Assert.Skip("DEMA_KEEP_TEMP=1 keeps scratch folders on disposal.");
        }
    }

    /// <summary>The JSON of an empty translation unit, printed by the stand-ins for clang below.</summary>
    private const string EmptyTranslationUnitJson =
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[]}";

    /// <summary>
    ///     Writes a stand-in for clang that records the file it is given (its last argument) in
    ///     <paramref name="recordPath"/>, runs the extra lines, and then either prints an empty
    ///     translation unit and exits with 0, or prints nothing and exits with 1.
    /// </summary>
    /// <param name="scratch">The test's scratch folder, which receives the script and its JSON.</param>
    /// <param name="recordPath">The file that receives the path of the file clang is given.</param>
    /// <param name="windowsExtra">Extra <c>cmd</c> lines, run with the given file in <c>%last%</c>.</param>
    /// <param name="shellExtra">Extra <c>sh</c> lines, run with the given file in <c>$last</c>.</param>
    /// <param name="succeed">Whether the stand-in prints JSON and succeeds.</param>
    /// <returns>The absolute path of the script.</returns>
    private static string CreateRecordingClangScript(
        ScratchDirectory scratch,
        string recordPath,
        string windowsExtra,
        string shellExtra,
        bool succeed)
    {
        var jsonPath = scratch.WriteText("tu.json", EmptyTranslationUnitJson);
        var windowsEnd = succeed ? $"type \"{jsonPath}\"\nexit /b 0\n" : "exit /b 1\n";
        var shellEnd = succeed ? $"cat \"{jsonPath}\"\nexit 0\n" : "exit 1\n";
        return CreateFakeClangScript(
            scratch.Path,
            ":next\nif \"%~1\"==\"\" goto done\nset \"last=%~1\"\nshift\ngoto next\n:done\n" +
            $">\"{recordPath}\" echo %last%\n" + windowsExtra + windowsEnd,
            $"for last; do :; done\nprintf '%s\\n' \"$last\" > \"{recordPath}\"\n" + shellExtra + shellEnd);
    }

    /// <summary>
    ///     Validates that the files ApiMark creates for clang are in a new folder of their own under the
    ///     system temporary folder, which is removed when parsing ends.
    /// </summary>
    /// <remarks>
    ///     A stand-in for clang records the file it is given and copies it while it runs. The test is
    ///     skipped when <c>DEMA_KEEP_TEMP=1</c> asks to keep scratch folders.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ClangFiles_AreInOwnTemporaryFolderRemovedAfterParse()
    {
        // Arrange: a header, and a stand-in for clang that records and copies the file it is given
        SkipWhenKeepingTemporaryFolders();
        using var scratch = ScratchDirectory.Create("ApiMarkClangScratchTests_");
        var header = scratch.WriteText("include/widget.h", "class Widget {};\n");
        var recordPath = scratch.PathOf("given.txt");
        var copyPath = scratch.PathOf("copy.h");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Scratch",
            PublicIncludeRoots = [],
            ClangPath = CreateRecordingClangScript(
                scratch,
                recordPath,
                $"copy /y \"%last%\" \"{copyPath}\" >nul\n",
                $"cp \"$last\" \"{copyPath}\"\n",
                succeed: true),
        };

        // Act
        ClangAstParser.Parse([header], options);

        // Assert: clang was given the combined header, in its own apimark_clang_ folder under the
        // temporary folder, and that folder is gone. The folders are compared by their real paths,
        // because the temporary folder may be reached through a link (/var is /private/var on macOS).
        var given = File.ReadAllText(recordPath).Trim();
        var folder = Path.GetDirectoryName(given)!;
        Assert.StartsWith("apimark_clang_", Path.GetFileName(folder), StringComparison.Ordinal);
        using var trusted = Scope.Trusted(Path.GetTempPath());
        Assert.Equal(
            Path.TrimEndingDirectorySeparator(trusted.GetRealPath(Path.GetTempPath())),
            Path.TrimEndingDirectorySeparator(trusted.GetRealPath(Path.GetDirectoryName(folder)!)));
        Assert.Contains(header.Replace('\\', '/'), File.ReadAllText(copyPath), StringComparison.Ordinal);
        Assert.False(Directory.Exists(folder), $"The temporary folder '{folder}' should have been removed.");
    }

    /// <summary>
    ///     Validates that the folder of the files created for clang is removed when clang fails.
    /// </summary>
    /// <remarks>
    ///     The test is skipped when <c>DEMA_KEEP_TEMP=1</c> asks to keep scratch folders.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_ClangFailsWithoutOutput_RemovesTemporaryFolder()
    {
        // Arrange: a stand-in for clang that records the file it is given and fails without output
        SkipWhenKeepingTemporaryFolders();
        using var scratch = ScratchDirectory.Create("ApiMarkClangScratchTests_");
        var header = scratch.WriteText("include/widget.h", "class Widget {};\n");
        var recordPath = scratch.PathOf("given.txt");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Scratch",
            PublicIncludeRoots = [],
            ClangPath = CreateRecordingClangScript(scratch, recordPath, string.Empty, string.Empty, succeed: false),
        };

        // Act
        Assert.Throws<InvalidOperationException>(() => ClangAstParser.Parse([header], options));

        // Assert: the folder of the file clang was given is gone
        var folder = Path.GetDirectoryName(File.ReadAllText(recordPath).Trim())!;
        Assert.False(Directory.Exists(folder), $"The temporary folder '{folder}' should have been removed.");
    }

    /// <summary>
    ///     Validates that a link to a folder left in the temporary folder is removed as a link, without
    ///     deleting the files of the folder it points to.
    /// </summary>
    /// <remarks>
    ///     The test is skipped when <c>DEMA_KEEP_TEMP=1</c> asks to keep scratch folders.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_LinkLeftInTemporaryFolder_RemovesLinkAndKeepsTarget()
    {
        // Arrange: a folder with a file, and a stand-in for clang that plants a link to it next to the
        // file it is given (a junction on Windows, a symbolic link elsewhere)
        SkipWhenKeepingTemporaryFolders();
        using var scratch = ScratchDirectory.Create("ApiMarkClangScratchTests_");
        var header = scratch.WriteText("include/widget.h", "class Widget {};\n");
        var keep = scratch.WriteText("target/keep.txt", "keep me");
        var target = Path.GetDirectoryName(keep)!;
        var recordPath = scratch.PathOf("given.txt");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Scratch",
            PublicIncludeRoots = [],
            ClangPath = CreateRecordingClangScript(
                scratch,
                recordPath,
                $"for %%F in (\"%last%\") do set \"dir=%%~dpF\"\nmklink /J \"%dir%planted\" \"{target}\" >nul\n",
                $"ln -s \"{target}\" \"$(dirname \"$last\")/planted\"\n",
                succeed: true),
        };

        // Act
        ClangAstParser.Parse([header], options);

        // Assert: the folder (and the link in it) is gone, and the link's target is untouched
        var folder = Path.GetDirectoryName(File.ReadAllText(recordPath).Trim())!;
        Assert.False(Directory.Exists(folder), $"The temporary folder '{folder}' should have been removed.");
        Assert.Equal("keep me", File.ReadAllText(keep));
    }

    /// <summary>The message of the write failure that <see cref="FullDiskStream"/> reports.</summary>
    private const string DiskFullMessage = "There is not enough space on the disk.";

    /// <summary>
    ///     A stream that fails every write as a full disk does, standing in for the temporary file that
    ///     clang's output is copied into.
    /// </summary>
    private sealed class FullDiskStream : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override void Flush()
        {
            // Nothing is ever written, so there is nothing to flush
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException(DiskFullMessage);

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(new IOException(DiskFullMessage));
    }

    /// <summary>
    ///     Validates that a failed write of clang's output to the temporary file, as on a full disk, is
    ///     reported as an <see cref="InvalidOperationException"/> that names the temporary file and carries
    ///     the write failure, rather than as a timeout of clang blocked on its full stdout pipe.
    /// </summary>
    /// <remarks>
    ///     A stand-in for clang prints 64 MiB, far more than a pipe holds, so it blocks once nothing reads
    ///     its output; the parser must stop it at once. The test replaces the temporary file's stream with
    ///     one that fails every write, through the thread-local test seam.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_TemporaryFileWriteFails_ThrowsInvalidOperationException()
    {
        // Arrange: a stand-in for clang that prints much more than a pipe buffer holds
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkFullDiskTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var headPath = Path.Join(tempDir, "head.json");
            var chunkPath = Path.Join(tempDir, "chunk.json");
            File.WriteAllText(headPath, "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[");
            File.WriteAllText(chunkPath, new string(' ', 1024 * 1024));
            var options = new CppGeneratorOptions
            {
                LibraryName = "FullDisk",
                PublicIncludeRoots = [],
                ClangPath = CreateFakeClangScript(
                    tempDir,
                    $"type \"{headPath}\"\nfor /l %%i in (1,1,64) do type \"{chunkPath}\"\nexit /b 0\n",
                    $"cat \"{headPath}\"\ni=0\nwhile [ \"$i\" -lt 64 ]; do cat \"{chunkPath}\"; i=$((i+1)); done\nexit 0\n"),
            };

            // Arrange: every write to the temporary file fails as on a full disk
            ClangAstParser.SpoolStreamOverrideForTests = _ => new FullDiskStream();
            try
            {
                // Act
                var ex = Assert.Throws<InvalidOperationException>(() => ClangAstParser.Parse(["dummy.h"], options));

                // Assert: the temporary file and the write failure are reported
                Assert.Contains("Failed to write clang's JSON output to the temporary file", ex.Message, StringComparison.Ordinal);
                Assert.Contains("apimark_ast_", ex.Message, StringComparison.Ordinal);
                Assert.Contains(DiskFullMessage, ex.Message, StringComparison.Ordinal);
                Assert.IsType<IOException>(ex.InnerException);
            }
            finally
            {
                // Reset the override — thread-pool thread reuse would otherwise leak it into a later test
                ClangAstParser.SpoolStreamOverrideForTests = null;
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Writes synthetic clang output whose classes print their properties in different orders.
    /// </summary>
    /// <remarks>
    ///     The output holds, in order: <c>Foreign</c> in a header that is not supplied, printed in clang's
    ///     order; <c>Stranger</c> in that header with its <c>loc</c> before its <c>id</c> and <c>kind</c>;
    ///     <c>Widget</c> in the supplied header with its <c>loc</c> before its <c>id</c> and <c>kind</c>;
    ///     and <c>Gadget</c>, whose location prints no file, so it is in the file of the location before it,
    ///     the supplied header. Each struct has one <c>int</c> field named after it.
    /// </remarks>
    /// <param name="ownedHeader">The supplied header.</param>
    /// <param name="otherHeader">The header that is not supplied.</param>
    /// <returns>The JSON text.</returns>
    private static string BuildOutOfOrderLocationAst(string ownedHeader, string otherHeader)
    {
        static string Record(string id, string name, string loc, bool locFirst, int offset)
        {
            var identity = $"\"id\":\"{id}\",\"kind\":\"CXXRecordDecl\"";
            var location = $"\"loc\":{loc}";
            var head = locFirst ? $"{location},{identity}" : $"{identity},{location}";
            var range = $"\"range\":{{\"begin\":{{\"offset\":{offset - 7},\"col\":1,\"tokLen\":6}},\"end\":{{\"offset\":{offset + 30},\"col\":1,\"tokLen\":1}}}}";
            var field = $"{{\"id\":\"{id}1\",\"kind\":\"FieldDecl\"," +
                $"\"loc\":{{\"offset\":{offset + 15},\"col\":9,\"tokLen\":5}}," +
                $"\"range\":{{\"begin\":{{\"offset\":{offset + 11},\"col\":5,\"tokLen\":3}},\"end\":{{\"offset\":{offset + 15},\"col\":9,\"tokLen\":5}}}}," +
                $"\"name\":\"{name}Field\",\"type\":{{\"qualType\":\"int\"}}}}";
            return $"{{{head},{range},\"name\":\"{name}\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[{field}]}}";
        }

        var owned = JsonSerializer.Serialize(ownedHeader);
        var other = JsonSerializer.Serialize(otherHeader);
        return "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
            Record("0x10", "Foreign", $"{{\"offset\":7,\"file\":{other},\"line\":1,\"col\":8,\"tokLen\":7}}", false, 7) + "," +
            Record("0x20", "Stranger", "{\"offset\":57,\"line\":5,\"col\":8,\"tokLen\":8}", true, 57) + "," +
            Record("0x30", "Widget", $"{{\"offset\":7,\"file\":{owned},\"line\":1,\"col\":8,\"tokLen\":6}}", true, 7) + "," +
            Record("0x40", "Gadget", "{\"offset\":57,\"line\":5,\"col\":8,\"tokLen\":6}", false, 57) + "]}";
    }

    /// <summary>
    ///     Validates that pruning attributes a declaration whose <c>loc</c> comes before its <c>id</c> and
    ///     <c>kind</c> once both are read: one in the supplied header keeps its members, one in a header
    ///     that is not supplied loses them, and the location still moves the replayed file for the
    ///     declarations after it.
    /// </summary>
    [Fact]
    public void ClangAstParser_ReadAstDocument_LocationBeforeIdAndKind_KeepsMembers()
    {
        // Arrange: a supplied header and a header that is not supplied, under one public include root
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkPruneOrderTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var ownedHeader = Path.Join(tempDir, "owned.h");
            var otherHeader = Path.Join(tempDir, "other.h");
            File.WriteAllText(ownedHeader, string.Empty);
            File.WriteAllText(otherHeader, string.Empty);
            var json = BuildOutOfOrderLocationAst(ownedHeader, otherHeader);
            var options = new CppGeneratorOptions { LibraryName = "PruneOrder", PublicIncludeRoots = [tempDir] };

            // Act
            var pruned = ClangAstParser.PruneAstForTests(json, [ownedHeader], options);

            // Assert: the owned classes keep their members, including the one after the out-of-order
            // location that placed it in the supplied header; the classes of the other header lose them
            Assert.Contains("\"WidgetField\"", pruned, StringComparison.Ordinal);
            Assert.Contains("\"GadgetField\"", pruned, StringComparison.Ordinal);
            Assert.DoesNotContain("\"ForeignField\"", pruned, StringComparison.Ordinal);
            Assert.DoesNotContain("\"StrangerField\"", pruned, StringComparison.Ordinal);
            Assert.Contains("\"Foreign\"", pruned, StringComparison.Ordinal);
            Assert.Contains("\"Stranger\"", pruned, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that pruning treats a location whose file path holds a NUL character, which no file system
    ///     accepts, as a file that is not owned, instead of failing: the class in it loses its members and the
    ///     class of the supplied header after it keeps them.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by fuzzing (<c>fuzz/corpus/clang-json/regression-nul-file-path.seed</c>):
    ///     the path was resolved with <see cref="Path.GetFullPath(string)"/>, which throws
    ///     <see cref="ArgumentException"/> for a NUL character.
    /// </remarks>
    [Fact]
    public void ClangAstParser_ReadAstDocument_FilePathWithNulCharacter_IsNotOwned()
    {
        // Arrange: a supplied header, and synthetic output with a class in a path that holds a NUL character
        // followed by a class in the supplied header
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkPruneNulTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var ownedHeader = Path.Join(tempDir, "owned.h");
            File.WriteAllText(ownedHeader, string.Empty);
            var nulPath = JsonSerializer.Serialize(ownedHeader + "\0.h");
            var owned = JsonSerializer.Serialize(ownedHeader);
            static string Record(string id, string name, string file) =>
                $"{{\"id\":\"{id}\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":{file},\"line\":1,\"col\":8,\"tokLen\":1}}," +
                $"\"name\":\"{name}\",\"tagUsed\":\"struct\",\"completeDefinition\":true," +
                $"\"inner\":[{{\"id\":\"{id}1\",\"kind\":\"FieldDecl\",\"name\":\"{name}Field\",\"type\":{{\"qualType\":\"int\"}}}}]}}";
            var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
                Record("0x10", "Broken", nulPath) + "," + Record("0x20", "Widget", owned) + "]}";
            var options = new CppGeneratorOptions { LibraryName = "PruneNul", PublicIncludeRoots = [tempDir] };

            // Act
            var pruned = ClangAstParser.PruneAstForTests(json, [ownedHeader], options);

            // Assert: the class of the unusable path is not owned; the class of the supplied header still is
            Assert.Contains("\"Broken\"", pruned, StringComparison.Ordinal);
            Assert.DoesNotContain("\"BrokenField\"", pruned, StringComparison.Ordinal);
            Assert.Contains("\"WidgetField\"", pruned, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that pruning ignores a location value of an unexpected JSON type (an <c>offset</c>,
    ///     <c>file</c>, or <c>line</c> that is not the number or string clang prints, in a node's <c>loc</c>, its
    ///     <c>spellingLoc</c> or <c>expansionLoc</c>, a <c>range</c>, or any other object probed as a location)
    ///     instead of failing, and keeps replaying the locations after it: the class of the supplied header that
    ///     follows keeps its members.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect that the <c>clang-json</c> fuzz target exposes since its oracle stopped accepting
    ///     the exception (<c>fuzz/corpus/clang-json/regression-location-*-of-unexpected-type.seed</c>,
    ///     one seed each for <c>offset</c>, <c>file</c>, and <c>line</c>): the value was read with
    ///     <see cref="Utf8JsonReader.TryGetInt32(out int)"/> or <see cref="Utf8JsonReader.GetString"/>, which throw
    ///     <see cref="InvalidOperationException"/> for a token of another type.
    /// </remarks>
    /// <param name="properties">The properties of the class before the supplied header's class, with the unexpected value.</param>
    [Theory]
    [InlineData("\"loc\":{\"offset\":\"7\",\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":{\"line\":1},\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":[1,{}],\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":7,\"file\":5,\"line\":1,\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":7,\"file\":true,\"line\":1,\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":7,\"file\":{\"file\":\"a.h\"},\"line\":1,\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":7,\"file\":[\"a.h\"],\"line\":1,\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":7,\"line\":\"1\",\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"offset\":7,\"line\":{\"line\":1},\"col\":8,\"tokLen\":1}")]
    [InlineData("\"loc\":{\"spellingLoc\":{\"offset\":\"7\",\"col\":8,\"tokLen\":1},\"expansionLoc\":{\"offset\":7,\"file\":5,\"line\":[],\"col\":8,\"tokLen\":1}}")]
    [InlineData("\"range\":{\"begin\":{\"offset\":7,\"file\":null,\"col\":8,\"tokLen\":1},\"end\":{\"offset\":\"9\",\"col\":9,\"tokLen\":1}}")]
    [InlineData("\"type\":{\"offset\":\"x\"},\"extra\":{\"offset\":{\"offset\":1},\"col\":1,\"tokLen\":1}")]
    public void ClangAstParser_ReadAstDocument_LocationValuesOfUnexpectedType_AreIgnored(string properties)
    {
        // Arrange: a supplied header, and synthetic output with a class that holds the unexpected value
        // followed by a class in the supplied header
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkPruneTypeTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var ownedHeader = Path.Join(tempDir, "owned.h");
            File.WriteAllText(ownedHeader, string.Empty);
            var owned = JsonSerializer.Serialize(ownedHeader);
            var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
                $"{{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",{properties},\"name\":\"Odd\",\"tagUsed\":\"struct\"}}," +
                $"{{\"id\":\"0x20\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":{owned},\"line\":1,\"col\":8,\"tokLen\":1}}," +
                "\"name\":\"Widget\",\"tagUsed\":\"struct\",\"completeDefinition\":true," +
                "\"inner\":[{\"id\":\"0x21\",\"kind\":\"FieldDecl\",\"name\":\"WidgetField\",\"type\":{\"qualType\":\"int\"}}]}]}";
            var options = new CppGeneratorOptions { LibraryName = "PruneType", PublicIncludeRoots = [tempDir] };

            // Act
            var pruned = ClangAstParser.PruneAstForTests(json, [ownedHeader], options);

            // Assert: pruning succeeds, keeps the class with the unexpected value, and still owns the class of
            // the supplied header after it
            Assert.Contains("\"Odd\"", pruned, StringComparison.Ordinal);
            Assert.Contains("\"WidgetField\"", pruned, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the in-memory conversion entry point reads header text only from the sources it is given:
    ///     a default argument is shown as written in the in-memory header, whose path does not exist on disk, and
    ///     without that source it falls back to what the JSON holds.
    /// </summary>
    [Fact]
    public void ClangAstParser_ParseAstForTests_HeaderSourceInMemory_RecoversDefaultArgumentAsWritten()
    {
        // Arrange: a selected header that does not exist on disk, its text in memory, and synthetic output of a
        // function whose default argument is the binary expression "1 + 2" at offsets 15 to 19 of that text
        var header = Path.Join(Path.GetTempPath(), "ApiMarkSeamTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var source = System.Text.Encoding.UTF8.GetBytes("void f(int x = 1 + 2);\n");
        var json = BuildDefaultArgumentAst(JsonSerializer.Serialize(header));
        var options = new CppGeneratorOptions { LibraryName = "Seam", PublicIncludeRoots = [root] };

        // Act: convert with the header in memory, and with no source for it
        var withSource = ClangAstParser.ParseAstForTests(
            json,
            [header],
            options,
            new Dictionary<string, byte[]>(StringComparer.Ordinal) { [header] = source });
        var withoutSource = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: the default argument is sliced from the in-memory header; without it, it is not, and no file was
        // read or created, and no clang error is reported
        var parameter = Assert.Single(Assert.Single(withSource.Namespaces.SelectMany(ns => ns.FreeFunctions)).Parameters);
        Assert.Equal("1 + 2", parameter.DefaultValue);
        var fallback = Assert.Single(Assert.Single(withoutSource.Namespaces.SelectMany(ns => ns.FreeFunctions)).Parameters);
        Assert.NotEqual("1 + 2", fallback.DefaultValue);
        Assert.NotNull(fallback.DefaultValue);
        Assert.Empty(withSource.Errors);
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    ///     Builds synthetic clang output for the header text <c>void f(int x = 1 + 2);</c>, as clang prints it: the
    ///     function's name at offset 5 and the default argument from offset 15 to 19.
    /// </summary>
    /// <param name="file">The header path, as a JSON string literal.</param>
    /// <param name="expressionRange">
    ///     The JSON text of the <c>range</c> of the default argument expression; <see langword="null"/> for the range
    ///     clang prints, from offset 15 to 19.
    /// </param>
    /// <returns>The JSON text of the translation unit.</returns>
    private static string BuildDefaultArgumentAst(string file, string? expressionRange = null) =>
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
        $"{{\"id\":\"0x10\",\"kind\":\"FunctionDecl\",\"loc\":{{\"offset\":5,\"file\":{file},\"line\":1,\"col\":6,\"tokLen\":1}}," +
        "\"range\":{\"begin\":{\"offset\":0,\"col\":1,\"tokLen\":4},\"end\":{\"offset\":20,\"col\":21,\"tokLen\":1}}," +
        "\"name\":\"f\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[" +
        "{\"id\":\"0x11\",\"kind\":\"ParmVarDecl\",\"loc\":{\"offset\":11,\"col\":12,\"tokLen\":1}," +
        "\"range\":{\"begin\":{\"offset\":7,\"col\":8,\"tokLen\":3},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}," +
        "\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[" +
        "{\"id\":\"0x12\",\"kind\":\"BinaryOperator\",\"range\":" +
        (expressionRange ?? "{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}") +
        // textlint:disable-next-line
        ",\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"opcode\":\"+\"," +
        "\"inner\":[{\"id\":\"0x13\",\"kind\":\"IntegerLiteral\",\"range\":{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":15,\"col\":16,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"value\":\"1\"}," +
        "{\"id\":\"0x14\",\"kind\":\"IntegerLiteral\",\"range\":{\"begin\":{\"offset\":19,\"col\":20,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"value\":\"2\"}]}]}]}]}";

    /// <summary>
    ///     Validates that a source-location endpoint of a JSON shape clang does not print is tolerated when a default
    ///     argument is sliced from the header: an offset or token length that is a number but not an <see cref="int"/>
    ///     (a fraction, an exponent, or a value beyond <see cref="int.MaxValue"/>), an endpoint or expansion location
    ///     that is not an object, and a <c>file</c> that is not a string. The conversion succeeds; the default argument
    ///     falls back to what the JSON holds, except that a <c>file</c> that is not a string is ignored, as if it were
    ///     not printed, so the default is still sliced.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by the first <c>clang-ast</c> fuzz campaign
    ///     (<c>fuzz/corpus/clang-ast/regression-endpoint-offset-of-unexpected-type.seed</c>): the offset and token length
    ///     were read with <see cref="JsonElement.GetInt32"/>, which throws <see cref="FormatException"/> for a number
    ///     that is not an <see cref="int"/>, and the endpoint and its <c>file</c> were read without a type check.
    /// </remarks>
    /// <param name="expressionRange">The JSON text of the range of the default argument expression.</param>
    /// <param name="expected">The default argument expected in the result.</param>
    [Theory]
    [InlineData("{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1},\"end\":{\"offset\":1e99,\"col\":20,\"tokLen\":1}}", "/* ... */")]
    [InlineData("{\"begin\":{\"offset\":7.5,\"col\":16,\"tokLen\":1},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}", "/* ... */")]
    [InlineData("{\"begin\":{\"offset\":2147483648,\"col\":16,\"tokLen\":1},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}", "/* ... */")]
    [InlineData("{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1e10}}", "/* ... */")]
    [InlineData("{\"begin\":\"x\",\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}", "/* ... */")]
    [InlineData("{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1},\"end\":{\"expansionLoc\":5,\"offset\":19,\"col\":20,\"tokLen\":1}}", "/* ... */")]
    [InlineData("{\"begin\":{\"offset\":15,\"file\":5,\"col\":16,\"tokLen\":1},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}", "1 + 2")]
    [InlineData("{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1},\"end\":{\"spellingLoc\":{},\"expansionLoc\":{\"offset\":2147483000,\"col\":20,\"tokLen\":2147483000}}}", "/* ... */")]
    public void ClangAstParser_WalkTranslationUnit_RangeEndpointValuesOfUnexpectedType_AreIgnored(string expressionRange, string expected)
    {
        // Arrange: the selected header in memory, and the default argument's range with the unexpected value
        var header = Path.Join(Path.GetTempPath(), "ApiMarkEndpointTypeTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = BuildDefaultArgumentAst(JsonSerializer.Serialize(header), expressionRange);
        var options = new CppGeneratorOptions { LibraryName = "EndpointType", PublicIncludeRoots = [root] };
        var sources = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [header] = System.Text.Encoding.UTF8.GetBytes("void f(int x = 1 + 2);\n"),
        };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, sources);

        // Assert: the function is converted, with the default argument sliced or its fallback
        var parameter = Assert.Single(Assert.Single(result.Namespaces.SelectMany(ns => ns.FreeFunctions)).Parameters);
        Assert.Equal(expected, parameter.DefaultValue);
    }

    /// <summary>
    ///     Validates that a node property that clang prints as a string or a boolean, but that has another JSON type,
    ///     is ignored, as if it were not printed: a <c>kind</c>, <c>name</c>, <c>storageClass</c>, or
    ///     <c>type.qualType</c> that is not a string, a <c>type</c> that is not an object, and an <c>isImplicit</c>
    ///     that is not a boolean, on a member of an owned class. The conversion succeeds and the class keeps its
    ///     ordinary field.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by the first <c>clang-ast</c> fuzz campaign
    ///     (<c>fuzz/corpus/clang-ast/regression-kind-of-unexpected-type.seed</c>): the shared JSON helpers read these
    ///     values with <see cref="JsonElement.GetString"/> and <see cref="JsonElement.GetBoolean"/>, which throw
    ///     <see cref="InvalidOperationException"/> for a value of another type.
    /// </remarks>
    /// <param name="member">The JSON text of the member with the unexpected value.</param>
    [Theory]
    [InlineData("{\"id\":\"0x12\",\"kind\":[\"FieldDecl\"],\"name\":\"odd\"}")]
    [InlineData("{\"id\":\"0x12\",\"kind\":7,\"name\":\"odd\"}")]
    [InlineData("{\"id\":\"0x12\",\"kind\":\"FieldDecl\",\"name\":5,\"type\":{\"qualType\":\"int\"}}")]
    [InlineData("{\"id\":\"0x12\",\"kind\":\"FieldDecl\",\"name\":\"odd\",\"type\":{\"qualType\":5}}")]
    [InlineData("{\"id\":\"0x12\",\"kind\":\"FieldDecl\",\"name\":\"odd\",\"type\":\"int\"}")]
    [InlineData("{\"id\":\"0x12\",\"kind\":\"VarDecl\",\"name\":\"odd\",\"storageClass\":1,\"type\":{\"qualType\":\"int\"}}")]
    [InlineData("{\"id\":\"0x12\",\"kind\":\"FieldDecl\",\"name\":\"odd\",\"isImplicit\":\"yes\",\"type\":{\"qualType\":\"int\"}}")]
    public void ClangAstParser_WalkTranslationUnit_NodePropertiesOfUnexpectedType_AreIgnored(string member)
    {
        // Arrange: an owned struct with an ordinary field and a member with the unexpected value
        var header = Path.Join(Path.GetTempPath(), "ApiMarkPropertyTypeTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
            $"{{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":{JsonSerializer.Serialize(header)},\"line\":1,\"col\":8,\"tokLen\":6}}," +
            "\"name\":\"Widget\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[" +
            "{\"id\":\"0x11\",\"kind\":\"FieldDecl\",\"loc\":{\"offset\":20,\"line\":2,\"col\":9,\"tokLen\":5},\"name\":\"value\",\"type\":{\"qualType\":\"int\"}}," +
            member + "]}]}";
        var options = new CppGeneratorOptions { LibraryName = "PropertyType", PublicIncludeRoots = [root] };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: the struct is converted with its ordinary field
        var widget = Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes));
        Assert.Contains(widget.Fields, field => field.Name == "value");
    }

    /// <summary>
    ///     Validates that a tree of a shape clang does not print is skipped where it holds no declaration the walk can
    ///     read, instead of failing the conversion: a root that is not an object, an <c>inner</c> that is not an array
    ///     (of the root or of a class), and elements of an <c>inner</c> array that are not objects. The classes around
    ///     them are still converted.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by the first <c>clang-ast</c> fuzz campaign
    ///     (<c>fuzz/corpus/clang-ast/regression-root-of-unexpected-type.seed</c>): the walk read the root, the
    ///     <c>inner</c> arrays, and their elements with <see cref="JsonElement.TryGetProperty(string, out JsonElement)"/>
    ///     and <see cref="JsonElement.EnumerateArray"/>, which throw <see cref="InvalidOperationException"/> for a value
    ///     of another type.
    /// </remarks>
    /// <param name="ast">The JSON text of the output; <c>FILE</c> stands for the selected header as a JSON string.</param>
    /// <param name="expectedClasses">The number of classes expected in the result.</param>
    [Theory]
    [InlineData("\"TranslationUnitDecl\"", 0)]
    [InlineData("5", 0)]
    [InlineData("true", 0)]
    [InlineData("[{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":7,\"file\":FILE},\"name\":\"A\",\"completeDefinition\":true}]", 0)]
    [InlineData("{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":{}}", 0)]
    [InlineData("{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":5}", 0)]
    [InlineData(
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[5,\"x\",null,[]," +
        "{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":7,\"file\":FILE,\"line\":1,\"col\":8,\"tokLen\":6},\"name\":\"Widget\"," +
        "\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":{}}," +
        "{\"id\":\"0x20\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":30,\"line\":2,\"col\":8,\"tokLen\":6},\"name\":\"Gadget\"," +
        "\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[7,\"y\"," +
        "{\"id\":\"0x21\",\"kind\":\"FieldDecl\",\"loc\":{\"offset\":45,\"line\":3,\"col\":9,\"tokLen\":5},\"name\":\"value\",\"type\":{\"qualType\":\"int\"}}]}]}",
        2)]
    public void ClangAstParser_WalkTranslationUnit_TreeOfUnexpectedShape_IsSkipped(string ast, int expectedClasses)
    {
        // Arrange: the selected header in place of FILE
        var header = Path.Join(Path.GetTempPath(), "ApiMarkTreeShapeTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = ast.Replace("FILE", JsonSerializer.Serialize(header), StringComparison.Ordinal);
        var options = new CppGeneratorOptions { LibraryName = "TreeShape", PublicIncludeRoots = [root] };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: only the classes of the readable parts are converted, the field of the second one included
        var classes = result.Namespaces.SelectMany(ns => ns.Classes).ToList();
        Assert.Equal(expectedClasses, classes.Count);
        Assert.All(classes.Where(c => c.Name == "Gadget"), gadget => Assert.Equal("value", Assert.Single(gadget.Fields).Name));
    }

    /// <summary>
    ///     Validates that the <c>inner</c> of an owned namespace that is not an array, which clang never prints, is
    ///     skipped when the doc comment of the namespace is read, instead of failing the conversion: the namespace holds
    ///     no declaration the walk can read, and the struct after it is still converted.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by review of the <c>clang-ast</c> fuzz findings
    ///     (<c>fuzz/corpus/clang-ast/regression-namespace-inner-of-unexpected-type.seed</c>): the doc comment of a
    ///     declaration was read with <see cref="JsonElement.EnumerateArray"/> on its <c>inner</c>, which throws
    ///     <see cref="InvalidOperationException"/> for a value of another type.
    /// </remarks>
    /// <param name="inner">The JSON text of the <c>inner</c> value of the namespace.</param>
    [Theory]
    [InlineData("5")]
    [InlineData("\"x\"")]
    [InlineData("{}")]
    [InlineData("true")]
    public void ClangAstParser_WalkTranslationUnit_NamespaceInnerOfUnexpectedType_IsSkipped(string inner)
    {
        // Arrange: an owned namespace with the unexpected inner, then an owned struct
        var header = Path.Join(Path.GetTempPath(), "ApiMarkNamespaceInnerTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[" +
            $"{{\"id\":\"0x10\",\"kind\":\"NamespaceDecl\",\"loc\":{{\"offset\":10,\"file\":{JsonSerializer.Serialize(header)},\"line\":1,\"col\":11,\"tokLen\":2}}," +
            $"\"name\":\"ns\",\"inner\":{inner}}}," +
            "{\"id\":\"0x20\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":30,\"line\":2,\"col\":8,\"tokLen\":6},\"name\":\"Widget\"," +
            "\"tagUsed\":\"struct\",\"completeDefinition\":true}]}";
        var options = new CppGeneratorOptions { LibraryName = "NamespaceInner", PublicIncludeRoots = [root] };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: the struct after the namespace is converted
        Assert.Equal("Widget", Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes)).Name);
    }

    /// <summary>The head of an owned struct <c>Widget</c> for the flag tests; <c>FILE</c> stands for the header.</summary>
    private const string FlagWidgetHead =
        "{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":7,\"file\":FILE,\"line\":1,\"col\":8,\"tokLen\":6}," +
        "\"name\":\"Widget\",\"tagUsed\":\"struct\",\"completeDefinition\":true";

    /// <summary>The head of a member function <c>run</c> of <c>Widget</c> for the flag tests.</summary>
    private const string FlagMethodHead =
        "{\"id\":\"0x11\",\"kind\":\"CXXMethodDecl\",\"loc\":{\"offset\":24,\"line\":2,\"col\":10,\"tokLen\":3}," +
        "\"name\":\"run\",\"type\":{\"qualType\":\"void (int, ...)\"}";

    /// <summary>The head of an owned free function <c>run</c> for the flag tests; <c>FILE</c> stands for the header.</summary>
    private const string FlagFunctionHead =
        "{\"id\":\"0x10\",\"kind\":\"FunctionDecl\",\"loc\":{\"offset\":5,\"file\":FILE,\"line\":1,\"col\":6,\"tokLen\":3}," +
        "\"name\":\"run\",\"type\":{\"qualType\":\"void (int, ...)\"}";

    /// <summary>A class template <c>Box</c> whose record has the complete-definition flag that follows it.</summary>
    private const string FlagTemplateHead =
        "{\"id\":\"0x12\",\"kind\":\"ClassTemplateDecl\",\"loc\":{\"offset\":29,\"line\":1,\"col\":30,\"tokLen\":3},\"name\":\"Box\"," +
        "\"inner\":[{\"id\":\"0x13\",\"kind\":\"TemplateTypeParmDecl\",\"name\":\"T\",\"tagUsed\":\"typename\",\"depth\":0,\"index\":0}," +
        "{\"id\":\"0x14\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":29,\"line\":1,\"col\":30,\"tokLen\":3},\"name\":\"Box\"," +
        "\"tagUsed\":\"struct\",\"completeDefinition\":";

    /// <summary>
    ///     Validates that a boolean flag of a declaration that is not a boolean, which clang never prints, is read as
    ///     not set, as if it were not printed, instead of failing the conversion: the <c>isImplicit</c>,
    ///     <c>isDeprecated</c>, <c>variadic</c>, and <c>explicitlyDeleted</c> flags of a member function and a free
    ///     function, the <c>isImplicit</c> and <c>isDeprecated</c> flags of a class and an enum, and the
    ///     <c>completeDefinition</c> flag of the record of a class template, of a nested record, and of the record of a
    ///     nested class template; and a member function's <c>storageClass</c> that is not a string. The declaration
    ///     named by <paramref name="expected"/> is converted, and so is the struct <c>Tail</c> after it.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by review of the <c>clang-ast</c> fuzz findings
    ///     (<c>fuzz/corpus/clang-ast/regression-*-flag-of-unexpected-type.seed</c>): these flags were read inline with
    ///     <see cref="JsonElement.GetBoolean"/>, and the storage class with <see cref="JsonElement.GetString"/>, which
    ///     throw <see cref="InvalidOperationException"/> for a value of another type, instead of through the
    ///     type-checked shared helpers.
    /// </remarks>
    /// <param name="declaration">The JSON text of the owned declaration; <c>FILE</c> stands for the header.</param>
    /// <param name="expected">
    ///     The name of the declaration expected in the result: a class, an enum, a free function, or a
    ///     <c>Class::member</c>.
    /// </param>
    [Theory]
    [InlineData(FlagWidgetHead + ",\"inner\":[" + FlagMethodHead + ",\"isImplicit\":\"yes\"}]}", "Widget::run")]
    [InlineData(FlagWidgetHead + ",\"inner\":[" + FlagMethodHead + ",\"isDeprecated\":1}]}", "Widget::run")]
    [InlineData(FlagWidgetHead + ",\"inner\":[" + FlagMethodHead + ",\"variadic\":1}]}", "Widget::run")]
    [InlineData(FlagWidgetHead + ",\"inner\":[" + FlagMethodHead + ",\"explicitlyDeleted\":\"yes\"}]}", "Widget::run")]
    [InlineData(FlagWidgetHead + ",\"inner\":[" + FlagMethodHead + ",\"storageClass\":5}]}", "Widget::run")]
    [InlineData(FlagWidgetHead + ",\"isImplicit\":\"yes\"}", "Widget")]
    [InlineData(FlagWidgetHead + ",\"isDeprecated\":1}", "Widget")]
    [InlineData(
        FlagWidgetHead + ",\"inner\":[{\"id\":\"0x11\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":28,\"line\":2,\"col\":12,\"tokLen\":5}," +
        "\"name\":\"Inner\",\"tagUsed\":\"struct\",\"completeDefinition\":\"true\"}]}",
        "Widget")]
    [InlineData(FlagWidgetHead + ",\"inner\":[" + FlagTemplateHead + "1}]}]}", "Widget")]
    [InlineData(
        "{\"id\":\"0x10\",\"kind\":\"ClassTemplateDecl\",\"loc\":{\"offset\":29,\"file\":FILE,\"line\":1,\"col\":30,\"tokLen\":3},\"name\":\"Box\"," +
        "\"inner\":[{\"id\":\"0x13\",\"kind\":\"TemplateTypeParmDecl\",\"name\":\"T\",\"tagUsed\":\"typename\",\"depth\":0,\"index\":0}," +
        "{\"id\":\"0x14\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":29,\"line\":1,\"col\":30,\"tokLen\":3},\"name\":\"Box\"," +
        "\"tagUsed\":\"struct\",\"completeDefinition\":1}]}",
        "Tail")]
    [InlineData(FlagFunctionHead + ",\"isImplicit\":\"yes\"}", "run")]
    [InlineData(FlagFunctionHead + ",\"isDeprecated\":1}", "run")]
    [InlineData(FlagFunctionHead + ",\"variadic\":1}", "run")]
    [InlineData(FlagFunctionHead + ",\"explicitlyDeleted\":\"yes\"}", "run")]
    [InlineData(
        "{\"id\":\"0x10\",\"kind\":\"EnumDecl\",\"loc\":{\"offset\":5,\"file\":FILE,\"line\":1,\"col\":6,\"tokLen\":5}," +
        "\"name\":\"Color\",\"isDeprecated\":\"yes\"}",
        "Color")]
    public void ClangAstParser_WalkTranslationUnit_BooleanFlagsOfUnexpectedType_AreIgnored(string declaration, string expected)
    {
        // Arrange: the owned declaration with the unexpected value, then an owned struct
        var header = Path.Join(Path.GetTempPath(), "ApiMarkFlagTypeTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[" +
            declaration.Replace("FILE", JsonSerializer.Serialize(header), StringComparison.Ordinal) +
            ",{\"id\":\"0x90\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":90,\"line\":9,\"col\":8,\"tokLen\":4},\"name\":\"Tail\"," +
            "\"tagUsed\":\"struct\",\"completeDefinition\":true}]}";
        var options = new CppGeneratorOptions { LibraryName = "FlagType", PublicIncludeRoots = [root] };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: the declaration and the struct after it are converted
        var names = result.Namespaces.SelectMany(ns =>
                ns.Classes.SelectMany(cls => cls.Members.Select(member => $"{cls.Name}::{member.Name}").Prepend(cls.Name))
                    .Concat(ns.FreeFunctions.Select(function => function.Name))
                    .Concat(ns.Enums.Select(cppEnum => cppEnum.Name)))
            .ToList();
        Assert.Contains(expected, names);
        Assert.Contains("Tail", names);
    }

    /// <summary>
    ///     Validates that a class template specialization whose name offset is past the end of the header bytes is
    ///     converted as for a header that cannot be read, instead of failing: the name is not known to be qualified, so
    ///     the specialization is documented, and so is one whose offset is within the header.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by the first <c>clang-ast</c> fuzz campaign
    ///     (<c>fuzz/corpus/clang-ast/regression-name-offset-past-end-of-header.seed</c>): the check for a qualified
    ///     declarator name read the header byte before the name offset without a bounds check and threw
    ///     <see cref="IndexOutOfRangeException"/>.
    /// </remarks>
    /// <param name="offset">The name offset of the specialization in the 15-byte header <c>struct Box {};</c>.</param>
    [Theory]
    [InlineData(100)]
    [InlineData(16)]
    [InlineData(15)]
    [InlineData(7)]
    public void ClangAstParser_WalkTranslationUnit_SpecializationNameOffsetPastEndOfHeader_IsTolerated(int offset)
    {
        // Arrange: the selected header in memory, and an explicit specialization named at the offset
        var header = Path.Join(Path.GetTempPath(), "ApiMarkNameOffsetTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[" +
            $"{{\"id\":\"0x10\",\"kind\":\"ClassTemplateSpecializationDecl\",\"loc\":{{\"offset\":{offset},\"file\":{JsonSerializer.Serialize(header)}," +
            "\"line\":1,\"col\":8,\"tokLen\":3},\"name\":\"Box\",\"tagUsed\":\"struct\",\"completeDefinition\":true}]}";
        var options = new CppGeneratorOptions { LibraryName = "NameOffset", PublicIncludeRoots = [root] };
        var sources = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [header] = System.Text.Encoding.UTF8.GetBytes("struct Box {};\n"),
        };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, sources);

        // Assert: the specialization is converted
        Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes));
    }

    /// <summary>
    ///     Validates that a literal or default-argument expression of a JSON shape clang does not print is tolerated:
    ///     a literal <c>value</c>, an <c>opcode</c>, or a referenced declaration of another type, and an <c>inner</c>
    ///     that is not an array, in the initializer of a static constant and in the default argument of a member
    ///     function. The conversion succeeds and the class keeps the member.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found by the third <c>clang-ast</c> fuzz campaign
    ///     (<c>fuzz/corpus/clang-ast/regression-literal-value-of-unexpected-type.seed</c>): the literal and default
    ///     value extraction read these values with <see cref="JsonElement.GetString"/>,
    ///     <see cref="JsonElement.GetArrayLength"/>, and <see cref="JsonElement.TryGetProperty(string, out JsonElement)"/>,
    ///     which throw <see cref="InvalidOperationException"/> for a value of another type.
    /// </remarks>
    /// <param name="member">The JSON text of the member with the unexpected value.</param>
    /// <param name="name">The name of the member.</param>
    [Theory]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"VarDecl\",\"name\":\"Max\",\"type\":{\"qualType\":\"const int\"},\"storageClass\":\"static\",\"constexpr\":true,\"init\":\"c\",\"inner\":[{\"id\":\"0x12\",\"kind\":\"IntegerLiteral\",\"type\":{\"qualType\":\"int\"},\"value\":true}]}", "Max")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"VarDecl\",\"name\":\"Max\",\"type\":{\"qualType\":\"const int\"},\"storageClass\":\"static\",\"constexpr\":true,\"init\":\"c\",\"inner\":[{\"id\":\"0x12\",\"kind\":\"ImplicitCastExpr\",\"inner\":5}]}", "Max")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"VarDecl\",\"name\":\"Max\",\"type\":{\"qualType\":\"const int\"},\"storageClass\":\"static\",\"constexpr\":true,\"init\":\"c\",\"inner\":[{\"id\":\"0x12\",\"kind\":\"UnaryOperator\",\"opcode\":5,\"inner\":[{\"id\":\"0x13\",\"kind\":\"IntegerLiteral\",\"value\":\"1\"}]}]}", "Max")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"CXXMethodDecl\",\"name\":\"run\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[{\"id\":\"0x12\",\"kind\":\"ParmVarDecl\",\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":{}}]}", "run")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"CXXMethodDecl\",\"name\":\"run\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[{\"id\":\"0x12\",\"kind\":\"ParmVarDecl\",\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[5]}]}", "run")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"CXXMethodDecl\",\"name\":\"run\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[{\"id\":\"0x12\",\"kind\":\"ParmVarDecl\",\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[{\"id\":\"0x13\",\"kind\":\"DeclRefExpr\",\"referencedDecl\":5}]}]}", "run")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"CXXMethodDecl\",\"name\":\"run\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[{\"id\":\"0x12\",\"kind\":\"ParmVarDecl\",\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[{\"id\":\"0x13\",\"kind\":\"CXXBoolLiteralExpr\",\"value\":[]}]}]}", "run")]
    [InlineData("{\"id\":\"0x11\",\"kind\":\"CXXMethodDecl\",\"name\":\"run\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[{\"id\":\"0x12\",\"kind\":\"ParmVarDecl\",\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[{\"id\":\"0x13\",\"kind\":\"UnaryOperator\",\"opcode\":{},\"inner\":[{\"id\":\"0x14\",\"kind\":\"StringLiteral\",\"value\":7}]}]}]}", "run")]
    public void ClangAstParser_WalkTranslationUnit_LiteralValuesOfUnexpectedType_AreIgnored(string member, string name)
    {
        // Arrange: an owned struct with the member
        var header = Path.Join(Path.GetTempPath(), "ApiMarkLiteralTypeTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[" +
            $"{{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":{JsonSerializer.Serialize(header)},\"line\":1,\"col\":8,\"tokLen\":6}}," +
            $"\"name\":\"Widget\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[{member}]}}]}}";
        var options = new CppGeneratorOptions { LibraryName = "LiteralType", PublicIncludeRoots = [root] };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: the struct is converted with the member
        var widget = Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes));
        Assert.Contains(name, widget.Fields.Select(field => field.Name).Concat(widget.Members.Select(method => method.Name)));
    }

    /// <summary>
    ///     Validates that a member of a class template whose location <c>offset</c> is not a number, which clang
    ///     never prints, is ignored when the members of the template definition are matched with the members of its
    ///     instantiations: the conversion succeeds and the class whose using-declaration started the match is
    ///     returned with the member it names.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect found while planning the <c>clang-ast</c> fuzz target
    ///     (<c>fuzz/corpus/clang-ast/regression-template-member-offset-of-unexpected-type.seed</c>): the offset was
    ///     read with <see cref="JsonElement.TryGetInt64(out long)"/>, which throws
    ///     <see cref="InvalidOperationException"/> for a value that is not a number.
    /// </remarks>
    /// <param name="offset">The JSON text of the unexpected offset value.</param>
    [Theory]
    [InlineData("\"7\"")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("true")]
    [InlineData("null")]
    public void ClangAstParser_WalkTranslationUnit_TemplateMemberOffsetOfUnexpectedType_IsIgnored(string offset)
    {
        // Arrange: an owned class template whose definition and implicit instantiation have a member with the
        // unexpected offset, and an owned class whose using-declaration names the instantiated member by id only,
        // so that the declaration index (and with it the template member match) is built
        var header = Path.Join(Path.GetTempPath(), "ApiMarkOffsetTypeTest_" + Guid.NewGuid().ToString("N"), "include", "api.h");
        var root = Path.GetDirectoryName(header)!;
        var json = BuildTemplateMemberAst(JsonSerializer.Serialize(header), offset);
        var options = new CppGeneratorOptions { LibraryName = "OffsetType", PublicIncludeRoots = [root] };

        // Act
        var result = ClangAstParser.ParseAstForTests(json, [header], options, new Dictionary<string, byte[]>());

        // Assert: the conversion succeeds and the derived class has the member its using-declaration names
        var derived = Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes), c => c.Name == "Derived");
        Assert.Contains(derived.Members, member => member.Name == "run");
    }

    /// <summary>
    ///     Builds synthetic clang output of a class template <c>Base</c> with a member function <c>run</c>, its
    ///     implicit instantiation, and a class <c>Derived</c> whose <c>using Base&lt;Derived&gt;::run;</c> names the
    ///     instantiated member by id only, as older clang versions print it.
    /// </summary>
    /// <param name="file">The header path, as a JSON string literal.</param>
    /// <param name="offset">The JSON text of the location offset of both members named <c>run</c>.</param>
    /// <returns>The JSON text of the translation unit.</returns>
    private static string BuildTemplateMemberAst(string file, string offset)
    {
        const string Range = "\"range\":{\"begin\":{\"offset\":1,\"col\":1,\"tokLen\":1},\"end\":{\"offset\":2,\"col\":2,\"tokLen\":1}}";
        string Member(string id) =>
            $"{{\"id\":\"{id}\",\"kind\":\"CXXMethodDecl\",\"loc\":{{\"offset\":{offset},\"col\":8,\"tokLen\":3}},{Range}," +
            "\"name\":\"run\",\"type\":{\"qualType\":\"void ()\"}}";
        return "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
            $"{{\"id\":\"0x20\",\"kind\":\"ClassTemplateDecl\",\"loc\":{{\"offset\":30,\"file\":{file},\"line\":1,\"col\":31,\"tokLen\":4}},{Range}," +
            "\"name\":\"Base\",\"inner\":[" +
            $"{{\"id\":\"0x21\",\"kind\":\"TemplateTypeParmDecl\",\"loc\":{{\"offset\":19,\"col\":20,\"tokLen\":1}},{Range},\"name\":\"T\",\"tagUsed\":\"typename\",\"depth\":0,\"index\":0}}," +
            $"{{\"id\":\"0x22\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":30,\"col\":31,\"tokLen\":4}},{Range},\"name\":\"Base\",\"tagUsed\":\"struct\"," +
            $"\"completeDefinition\":true,\"inner\":[{Member("0x23")}]}}," +
            $"{{\"id\":\"0x24\",\"kind\":\"ClassTemplateSpecializationDecl\",\"loc\":{{\"offset\":30,\"col\":31,\"tokLen\":4}},{Range},\"name\":\"Base\"," +
            $"\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[{Member("0x25")}]}}]}}," +
            $"{{\"id\":\"0x30\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":60,\"line\":2,\"col\":8,\"tokLen\":7}},{Range},\"name\":\"Derived\"," +
            "\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[" +
            $"{{\"id\":\"0x31\",\"kind\":\"UsingDecl\",\"loc\":{{\"offset\":90,\"col\":20,\"tokLen\":3}},{Range},\"name\":\"Base<Derived>::run\"}}," +
            $"{{\"id\":\"0x32\",\"kind\":\"UsingShadowDecl\",\"loc\":{{\"offset\":90,\"col\":20,\"tokLen\":3}},{Range},\"isImplicit\":true," +
            "\"target\":{\"id\":\"0x25\",\"kind\":\"CXXMethodDecl\",\"name\":\"run\"}}]}]}";
    }

    /// <summary>
    ///     Validates that a class of the supplied header whose <c>loc</c> comes before its <c>id</c> and
    ///     <c>kind</c> is returned with its members and source line, while a class of a header that is
    ///     not supplied, printed the same way, is not.
    /// </summary>
    /// <remarks>
    ///     A stand-in for clang prints the synthetic output of <see cref="BuildOutOfOrderLocationAst"/>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_LocationBeforeIdAndKind_ReturnsOwnedClassWithMembers()
    {
        // Arrange: a stand-in for clang that prints the synthetic output
        var tempDir = Path.Join(Path.GetTempPath(), "ApiMarkParseOrderTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var ownedHeader = Path.Join(tempDir, "owned.h");
            var otherHeader = Path.Join(tempDir, "other.h");
            File.WriteAllText(ownedHeader, string.Empty);
            File.WriteAllText(otherHeader, string.Empty);
            var astPath = Path.Join(tempDir, "ast.json");
            File.WriteAllText(astPath, BuildOutOfOrderLocationAst(ownedHeader, otherHeader));
            var options = new CppGeneratorOptions
            {
                LibraryName = "ParseOrder",
                PublicIncludeRoots = [tempDir],
                ClangPath = CreateFakeClangScript(
                    tempDir,
                    $"type \"{astPath}\"\nexit /b 0\n",
                    $"cat \"{astPath}\"\nexit 0\n"),
            };

            // Act
            var result = ClangAstParser.Parse([ownedHeader], options);

            // Assert: the out-of-order owned class is returned with its field and the line of its name;
            // the classes of the other header are not
            var classes = result.Namespaces.SelectMany(ns => ns.Classes).ToList();
            var widget = Assert.Single(classes, c => c.Name == "Widget");
            Assert.Equal("WidgetField", Assert.Single(widget.Fields).Name);
            Assert.NotNull(widget.Location);
            Assert.Equal(1, widget.Location.Line);
            Assert.Contains(classes, c => c.Name == "Gadget");
            Assert.DoesNotContain(classes, c => c.Name is "Foreign" or "Stranger");
            Assert.Empty(result.Errors);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the source locations clang writes into the names of lambdas and unnamed types are removed with
    ///     the scope qualifier before them, keeping only the first word of the name, whatever the path holds (Windows
    ///     drive letters, parentheses, spaces), and that other text is unchanged.
    /// </summary>
    /// <param name="type">The type spelling as clang prints it.</param>
    /// <param name="expected">The spelling without source locations.</param>
    [Theory]
    [InlineData(@"conf::(lambda at C:\Users\me\Program Files (x86)\p.hpp:18:19)", "(lambda)")]
    [InlineData("const (lambda at /home/me/src/p.hpp:5:20)", "const (lambda)")]
    [InlineData(@"struct (unnamed at C:\src\p.hpp:55:5)", "struct (unnamed)")]
    [InlineData("struct (unnamed struct at /src/p.hpp:55:5)", "struct (unnamed)")]
    [InlineData("ns::Outer::(anonymous union at /a b/p.h:3:5) *", "(anonymous) *")]
    [InlineData("std::function<void (int)>", "std::function<void (int)>")]
    [InlineData("(lambda at C:\\x.h:1:2), (lambda at C:\\y.h:3:4)", "(lambda), (lambda)")]
    public void ClangAstParser_RemoveSourceLocations_UnnamedEntityNames_KeepKindOnly(string type, string expected)
    {
        // Act
        var result = ClangAstParser.RemoveSourceLocations(type);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Validates that a namespace-scope variable and a static data member that hold a lambda have the type
    ///     <c>auto</c>, as written, with no source path in any type.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_LambdaVariable_TypeIsAutoWithoutSourcePath()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            /// @brief L.
            inline auto lam = [](int x) { return x; };

            /// @brief S.
            constexpr auto square = [](int x) { return x * x; };

            /// @brief H.
            struct Holder {
                /// @brief C.
                static inline auto callback = [] {};
            };
            }
            """;

        // Act
        var lib = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "lib");

        // Assert
        Assert.Equal("auto", lib.Variables.Single(v => v.Name == "lam").TypeName);
        Assert.Equal("auto", lib.Variables.Single(v => v.Name == "square").TypeName);
        Assert.Equal("auto", lib.Classes.Single().Fields.Single(f => f.Name == "callback").TypeName);
    }

    /// <summary>
    ///     Validates that the type of a field of an unnamed struct type is written without the source location clang
    ///     puts in its name, identically with every clang version.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_UnnamedStructFieldType_OmitsSourceLocation()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace lib {
            /// @brief H.
            struct Holder {
                struct {
                    int a;
                } named;
            };
            }
            """;

        // Act
        var holder = ParseInlineHeader(header).Namespaces.Single(ns => ns.QualifiedName == "lib").Classes.Single();

        // Assert
        Assert.Equal("struct (unnamed)", holder.Fields.Single(f => f.Name == "named").TypeName);
    }

    /// <summary>
    ///     Validates that member-pointer types are written relative to the enclosing namespaces and classes, the same
    ///     with clang 18 (which qualifies the class fully and drops inline namespaces) and clang 22 (which keeps the
    ///     spelling as written): fields, a nested class, an explicitly qualified class, another class, an inline
    ///     namespace, a class template, an alias, a member pointer to a member pointer (two qualifier chains), and a
    ///     free-function parameter.
    /// </summary>
    [Fact]
    public void ClangAstParser_Parse_MemberPointerTypes_RelativeToEnclosingScope()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            namespace other {
            struct Thing { int value; };
            }

            namespace conf {
            struct Statics {
                int Statics::*self;
                int conf::Statics::*qualified;
                int other::Thing::*foreign;
                using Method = void (Statics::*)() const;
                using Chain = int conf::Statics::* conf::Statics::*;
                struct Inner {
                    int Inner::*inner;
                };
            };

            int apply(int Statics::*member);

            template <typename T>
            struct Box {
                T Box::*box;
            };

            inline namespace v1 {
            struct Versioned {
                int Versioned::*versioned;
            };
            }
            }
            """;

        // Act
        var namespaces = ParseInlineHeader(header).Namespaces;
        var conf = namespaces.Single(ns => ns.QualifiedName == "conf");
        var statics = conf.Classes.Single(c => c.Name == "Statics");

        // Assert
        Assert.Equal("int Statics::*", statics.Fields.Single(f => f.Name == "self").TypeName);
        Assert.Equal("int Statics::*", statics.Fields.Single(f => f.Name == "qualified").TypeName);
        Assert.Equal("int other::Thing::*", statics.Fields.Single(f => f.Name == "foreign").TypeName);
        Assert.Equal("void (Statics::*)() const", statics.TypeAliases.Single(a => a.Name == "Method").UnderlyingTypeName);
        Assert.Equal("int Statics::*Statics::*", statics.TypeAliases.Single(a => a.Name == "Chain").UnderlyingTypeName);
        Assert.Equal("int Inner::*", statics.NestedClasses.Single().Fields.Single().TypeName);
        Assert.Equal("int Statics::*", conf.FreeFunctions.Single(f => f.Name == "apply").Parameters.Single().TypeName);
        Assert.Equal("T Box<T>::*", conf.Classes.Single(c => c.Name == "Box").Fields.Single().TypeName);
        Assert.Equal("int Versioned::*", namespaces.Single(ns => ns.QualifiedName == "conf::v1").Classes.Single().Fields.Single().TypeName);
    }

    /// <summary>
    ///     Validates that a global qualifier before the class of a member-pointer type (<c>int ::conf::Statics::*</c>,
    ///     <c>int ::Thing::*</c>), which clang 22 keeps as written and clang 18 leaves out, is removed with the
    ///     enclosing scopes it names, in a class, an inline namespace, a member-function pointer, and the global
    ///     namespace, so the type is the same with every clang version and never names a scope that does not exist.
    /// </summary>
    /// <remarks>
    ///     Regression test: the enclosing scopes were removed but the global qualifier was kept, so
    ///     <c>int ::conf::Statics::*</c> inside <c>conf::Statics</c> became <c>int ::Statics::*</c>.
    /// </remarks>
    [Fact]
    public void ClangAstParser_Parse_MemberPointerTypes_GlobalQualifierRemoved()
    {
        if (!IsClangAvailable())
        {
            Assert.Skip("clang is not available on this system.");
        }

        // Arrange
        const string header = """
            #pragma once
            struct Thing { int value; };

            int ::Thing::*global_member;

            namespace other {
            struct Thing { int value; };
            }

            namespace conf {
            struct Statics {
                int ::conf::Statics::*rooted;
                int ::other::Thing::*foreign;
                int ::Thing::*global;
                void (::conf::Statics::*method)(int);
            };

            inline namespace v1 {
            struct Versioned {
                int ::conf::v1::Versioned::*versioned;
            };
            }
            }
            """;

        // Act
        var namespaces = ParseInlineHeader(header).Namespaces;
        var statics = namespaces.Single(ns => ns.QualifiedName == "conf").Classes.Single(c => c.Name == "Statics");

        // Assert
        Assert.Equal("int Thing::*", namespaces.Single(ns => ns.QualifiedName.Length == 0).Variables.Single(v => v.Name == "global_member").TypeName);
        Assert.Equal("int Statics::*", statics.Fields.Single(f => f.Name == "rooted").TypeName);
        Assert.Equal("int other::Thing::*", statics.Fields.Single(f => f.Name == "foreign").TypeName);
        Assert.Equal("int Thing::*", statics.Fields.Single(f => f.Name == "global").TypeName);
        Assert.Equal("void (Statics::*)(int)", statics.Fields.Single(f => f.Name == "method").TypeName);
        Assert.Equal("int Versioned::*", namespaces.Single(ns => ns.QualifiedName == "conf::v1").Classes.Single().Fields.Single().TypeName);
    }
}
