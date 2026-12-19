// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore resetint processint anchorclash

using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Exact-output tests for the overload index (aggregated summary and return column), overload-specific
///     cross-reference links and anchors, method type-parameter tables, inline code spans for
///     <c>paramref</c>/<c>typeparamref</c>/<c>langword</c>, and example placement on overload pages, in both
///     gradual-disclosure and single-file modes.
/// </summary>
public partial class DotNetEmitterOverloadIndexTests
{
    private static readonly string[] TypeParameterHeaders = ["Type Parameter", "Description"];

    private static readonly string[] ResultTypeRow = ["T", "The result type; `T` may be a reference type."];

    private static readonly string[] ValueTypeRow = ["T", "The value type; `value` has type `T`."];

    private static readonly string[] ArgumentNullRow = ["ArgumentNullException", "Thrown when `name` is `null`."];

    /// <summary>Matches characters dropped from a heading slug.</summary>
    [GeneratedRegex(@"[^\p{L}\p{N} _-]")]
    private static partial Regex NonSlugCharacters();

    /// <summary>Matches a Markdown link to a page anchor.</summary>
    [GeneratedRegex(@"\]\(([^)#\s]+\.md)#([^)\s]+)\)")]
    private static partial Regex AnchorLinkPattern();

    /// <summary>Matches a Markdown link with a code-span label to a page anchor.</summary>
    [GeneratedRegex(@"\[`([^`]+)`\]\(([^)#\s]+\.md)#([^)\s]+)\)")]
    private static partial Regex CodeSpanAnchorLinkPattern();

    /// <summary>Matches the member-kind suffix of a combined member page's section heading (<c> (Property)</c>).</summary>
    [GeneratedRegex(@" \((?:Field|Property|Event|Method|Constructor)\)$")]
    private static partial Regex CombinedSectionKindPattern();

    /// <summary>Matches a paragraph that is exactly one explicit HTML anchor.</summary>
    [GeneratedRegex("^<a id=\"([^\"]+)\"></a>$")]
    private static partial Regex ExplicitAnchorPattern();

    /// <summary>The page key of the <c>UndoHistory</c> type page.</summary>
    private const string HistoryKey = "ApiMark.DotNet.Fixtures/UndoHistory";

    /// <summary>The summary text the overload index uses when the overload summaries differ.</summary>
    private const string OverloadedSummary = "Overloaded; see the member page.";

    /// <summary>The escaped heading of the generic <c>Transact</c> overload.</summary>
    private const string GenericHeading = "Transact\\<T\\>(string, Func\\<T\\>)";

    /// <summary>Emits the fixture assembly in gradual-disclosure format.</summary>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory EmitGradual()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = BuildEmitter();
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Emits the fixture assembly in single-file format.</summary>
    /// <returns>The recorded operations of the single output file.</returns>
    private static List<MarkdownOperation> EmitSingle()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = BuildEmitter();
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
        return factory.GetWriter("", "api").Operations.ToList();
    }

    /// <summary>Parses the fixture assembly.</summary>
    /// <returns>The emitter.</returns>
    private static DotNetEmitter BuildEmitter() =>
        (DotNetEmitter)new DotNetGenerator(new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
            Visibility = ApiVisibility.Public,
        }).Parse(new InMemoryContext());

    /// <summary>Returns the first row of any table on a page whose first cell starts with the given text.</summary>
    /// <param name="factory">The factory.</param>
    /// <param name="key">The page key.</param>
    /// <param name="prefix">The expected start of the first cell.</param>
    /// <returns>The matching row.</returns>
    private static string[] Row(InMemoryMarkdownWriterFactory factory, string key, string prefix) =>
        factory.Writers[key].Operations.OfType<TableOperation>().SelectMany(t => t.Rows)
            .Single(r => r[0].StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>Returns the paragraph texts of a page.</summary>
    /// <param name="factory">The factory.</param>
    /// <param name="key">The page key.</param>
    /// <returns>The paragraph texts.</returns>
    private static List<string> Paragraphs(InMemoryMarkdownWriterFactory factory, string key) =>
        factory.Writers[key].Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();

    /// <summary>Computes the GitHub heading slug: lowercase, punctuation dropped, spaces become hyphens.</summary>
    /// <param name="heading">The heading text as written (backslash escapes allowed).</param>
    /// <returns>The anchor slug.</returns>
    private static string Slug(string heading) =>
        NonSlugCharacters().Replace(heading.ToLowerInvariant(), string.Empty).Replace(' ', '-');

    /// <summary>Returns the operations that follow the heading starting with <paramref name="headingStart"/> up to the next heading of the same or higher level.</summary>
    /// <param name="ops">All operations.</param>
    /// <param name="headingStart">The start of the heading text.</param>
    /// <returns>The section body operations.</returns>
    private static List<MarkdownOperation> Section(IReadOnlyList<MarkdownOperation> ops, string headingStart)
    {
        var start = ops.ToList().FindIndex(o => o is HeadingOperation h && h.Text.StartsWith(headingStart, StringComparison.Ordinal));
        Assert.True(start >= 0, $"Heading '{headingStart}' not found");
        var level = ((HeadingOperation)ops[start]).Level;
        return ops.Skip(start + 1).TakeWhile(o => o is not HeadingOperation h || h.Level > level).ToList();
    }

    /// <summary>Validates the index summary of a group with different overload summaries is neutral, not the first overload's text.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadIndex_DifferingSummaries_UsesNeutralText()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(OverloadedSummary, Row(factory, "ApiMark.DotNet.Fixtures/ConversionExtensions", "[ToAvalonia (4 overloads)]")[2]);
        Assert.Equal(OverloadedSummary, Row(factory, HistoryKey, "[Transact (2 overloads)]")[2]);
    }

    /// <summary>Validates the index summary of a group whose overloads share one summary is that summary.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadIndex_IdenticalSummaries_UsesSharedSummary()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal("Clears the history.", Row(factory, HistoryKey, "[Clear (2 overloads)]")[2]);
    }

    /// <summary>Emits the fixture assembly using an XML doc file with the summaries of selected members removed.</summary>
    /// <param name="memberPrefix">The XML doc member id prefix whose summaries are stripped.</param>
    /// <param name="onlyFirst">When true, only the first matching member loses its summary.</param>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory EmitWithoutSummaries(string memberPrefix, bool onlyFirst)
    {
        var doc = System.Xml.Linq.XDocument.Load(FixturePaths.GetFixtureXmlDoc());
        var members = doc.Descendants("member")
            .Where(m => ((string?)m.Attribute("name"))?.StartsWith(memberPrefix, StringComparison.Ordinal) == true)
            .ToList();
        Assert.Equal(2, members.Count);
        foreach (var member in onlyFirst ? members.Take(1) : members)
        {
            member.Element("summary")!.Remove();
        }

        var path = Path.Join(Path.GetTempPath(), $"apimark-{Guid.NewGuid():N}.xml");
        try
        {
            doc.Save(path);
            var factory = new InMemoryMarkdownWriterFactory();
            var emitter = (DotNetEmitter)new DotNetGenerator(new DotNetGeneratorOptions
            {
                AssemblyPath = FixturePaths.GetFixtureDll(),
                XmlDocPath = path,
                Visibility = ApiVisibility.Public,
            }).Parse(new InMemoryContext());
            new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());
            return factory;
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates an overload group where no overload has a summary shows neutral text, not the no-description placeholder.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadIndex_AllSummariesMissing_UsesNeutralText()
    {
        // Arrange / Act
        var factory = EmitWithoutSummaries("M:ApiMark.DotNet.Fixtures.UndoHistory.Clear", onlyFirst: false);

        // Assert
        Assert.Equal(OverloadedSummary, Row(factory, HistoryKey, "[Clear (2 overloads)]")[2]);
    }

    /// <summary>Validates an overload group where only some overloads lack a summary shows neutral text.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadIndex_SomeSummariesMissing_UsesNeutralText()
    {
        // Arrange / Act
        var factory = EmitWithoutSummaries("M:ApiMark.DotNet.Fixtures.UndoHistory.Clear", onlyFirst: true);

        // Assert
        Assert.Equal(OverloadedSummary, Row(factory, HistoryKey, "[Clear (2 overloads)]")[2]);
    }

    /// <summary>Validates the return column lists every distinct return type, including <c>void</c>, in overload order.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadIndex_ReturnColumn_ListsDistinctTypesIncludingVoid()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert: overloads are ordered by parameter type name (Byte, Int32, Int64, Single)
        Assert.Equal(
            "[Color](Color.md), [Point](Point.md), [Size](Size.md), [Rect](Rect.md)",
            Row(factory, "ApiMark.DotNet.Fixtures/ConversionExtensions", "[ToAvalonia (4 overloads)]")[1]);
        Assert.Equal("void, T", Row(factory, HistoryKey, "[Transact (2 overloads)]")[1]);
        Assert.Equal("void", Row(factory, HistoryKey, "[Clear (2 overloads)]")[1]);
    }

    /// <summary>Validates the exact headings of the Transact overload page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadPage_HasExactHeadings()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            new[] { "Transact", "Transact(string, Action)", GenericHeading },
            factory.Writers[HistoryKey + "/Transact"].Operations.OfType<HeadingOperation>().Select(h => h.Text));
    }

    /// <summary>Validates the example sits under the generic overload's own heading and nowhere else (gradual disclosure).</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadPage_ExampleOnlyUnderGenericHeading()
    {
        // Arrange / Act
        var factory = EmitGradual();
        var ops = factory.Writers[HistoryKey + "/Transact"].Operations;

        // Assert
        Assert.DoesNotContain(Section(ops, "Transact(string, Action)"), o => o is CodeBlockOperation);
        var block = Assert.Single(Section(ops, "Transact\\<T\\>"), o => o is CodeBlockOperation);
        Assert.Equal(new CodeBlockOperation("csharp", "var count = history.Transact(\"count\", () => 3);"), block);
    }

    /// <summary>Validates the example sits under the generic overload's own heading and nowhere else (single file).</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_Overloads_ExampleOnlyUnderGenericSection()
    {
        // Arrange / Act
        var ops = EmitSingle();

        // Assert
        var generic = Section(ops, "Transact\\<T\\>(string");
        var block = Assert.Single(generic, o => o is CodeBlockOperation { Language: "csharp" });
        Assert.Equal("var count = history.Transact(\"count\", () => 3);", ((CodeBlockOperation)block).Code);
        Assert.DoesNotContain(Section(ops, "Transact(string, Action)"), o => o is CodeBlockOperation { Language: "csharp" });
    }

    /// <summary>Validates the generic overload documents its type parameter in a table on the overload page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadPage_GenericOverloadHasTypeParameterTable()
    {
        // Arrange / Act
        var factory = EmitGradual();
        var section = Section(factory.Writers[HistoryKey + "/Transact"].Operations, "Transact\\<T\\>");

        // Assert
        var table = Assert.Single(section.OfType<TableOperation>(), t => t.Headers[0] == "Type Parameter");
        Assert.Equal(TypeParameterHeaders, table.Headers);
        var row = Assert.Single(table.Rows);
        Assert.Equal(ResultTypeRow, row);
        Assert.DoesNotContain(Section(factory.Writers[HistoryKey + "/Transact"].Operations, "Transact(string, Action)"), o => o is TableOperation t && t.Headers[0] == "Type Parameter");
    }

    /// <summary>Validates the generic overload documents its type parameter in a table in single-file output.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_GenericOverload_HasTypeParameterTable()
    {
        // Arrange / Act
        var section = Section(EmitSingle(), "Transact\\<T\\>(string");

        // Assert
        var table = Assert.Single(section.OfType<TableOperation>(), t => t.Headers[0] == "Type Parameter");
        Assert.Equal(ResultTypeRow, Assert.Single(table.Rows));
    }

    /// <summary>Validates overload-specific crefs keep the signature in the link text and link to the overload's heading anchor.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadCref_LinksToOverloadHeadingAnchor()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert: same-page-group link from the generic overload to the void overload
        var transact = Section(factory.Writers[HistoryKey + "/Transact"].Operations, "Transact\\<T\\>").OfType<ParagraphOperation>().Select(Flatten).ToList();
        Assert.Contains(
            "Runs `action` as one undoable step and returns its result; use [`UndoHistory.Transact(string, Action)`](Transact.md#transactstring-action) when no result is needed.",
            transact);

        // Assert: cross-type link to an overload, and a link to the generic overload
        Assert.Contains(
            "Converts using [`ConversionExtensions.ToAvalonia(int)`](../ConversionExtensions/ToAvalonia.md#toavaloniaint) and then calls [`UndoHistory.Transact<T>(string, Func<T>)`](Transact.md#transacttstring-funct).",
            Paragraphs(factory, HistoryKey + "/Convert").Select(p => p.Replace('\n', ' ')));
    }

    /// <summary>Flattens the source line breaks of a paragraph into spaces.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The single-line text.</returns>
    private static string Flatten(ParagraphOperation paragraph) => paragraph.Text.Replace('\n', ' ');

    /// <summary>
    ///     Validates a cref to a method with <c>out</c>, nullable, and default parameters keeps the
    ///     method's heading spelling in the link text and links to that overload's heading anchor.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CrefToByRefAndNullableParameters_LinkTextMatchesHeading()
    {
        // Arrange
        const string key = "ApiMark.DotNet.Fixtures/CrefSignatureClass";
        const string heading = "TryExport(out ExportedFile?, out string?, CancellationToken)";

        // Act
        var factory = EmitGradual();

        // Assert: the overload page has the heading the link text repeats
        Assert.Contains(heading, factory.Writers[key + "/TryExport"].Operations.OfType<HeadingOperation>().Select(h => h.Text));
        var paragraphs = factory.Writers[key].Operations.OfType<ParagraphOperation>().Select(Flatten).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains(
                $"[`CrefSignatureClass.{heading}`](CrefSignatureClass/TryExport.md#{Slug(heading)})",
                StringComparison.Ordinal));
        Assert.Contains(
            paragraphs,
            p => p.Contains(
                "[`CrefSignatureClass.Run(ExportedFile, InParameterEvent?, int?, CancellationToken)`](CrefSignatureClass/Run.md)",
                StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates single-file output labels a cref to a method with <c>out</c> and nullable
    ///     parameters exactly as gradual-disclosure output does, without a link.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_CrefToByRefMethod_RendersKeywordsWithoutLink()
    {
        // Arrange / Act
        var ops = EmitSingle();
        var paragraphs = Section(ops, "CrefSignatureClass").OfType<ParagraphOperation>().Select(Flatten).ToList();

        // Assert
        var paragraph = Assert.Single(
            paragraphs,
            p => p.Contains("`CrefSignatureClass.TryExport(out ExportedFile?, out string?, CancellationToken)`", StringComparison.Ordinal));
        Assert.DoesNotContain("](", paragraph, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates a cref to a checked operator or a checked explicit conversion links to the
    ///     checked operator's own anchor on the operators page, which names the operator and differs
    ///     from the anchor of its unchecked counterpart.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CheckedOperatorCref_LinksToCheckedOperatorAnchor()
    {
        // Arrange
        const string key = "ApiMark.DotNet.Fixtures/CheckedOperatorsStruct";
        const string checkedAddition = "operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)";
        const string checkedExplicit = "explicit operator checked byte(CheckedOperatorsStruct)";
        var operand = "CheckedOperatorsStruct".ToLowerInvariant();
        var checkedAdditionAnchor = $"operator-checked-plus-{operand}-{operand}";
        var checkedExplicitAnchor = $"explicit-operator-checked-byte-{operand}";

        // Act
        var factory = EmitGradual();

        // Assert: the type page remarks link each checked operator to its own anchor
        var paragraphs = factory.Writers[key].Operations.OfType<ParagraphOperation>().Select(Flatten).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains(
                $"[`CheckedOperatorsStruct.{checkedAddition}`](CheckedOperatorsStruct/operators.md#{checkedAdditionAnchor})",
                StringComparison.Ordinal));
        Assert.Contains(
            paragraphs,
            p => p.Contains(
                $"[`CheckedOperatorsStruct.{checkedExplicit}`](CheckedOperatorsStruct/operators.md#{checkedExplicitAnchor})",
                StringComparison.Ordinal));

        // Assert: both anchors exist on the operators page, next to the unchecked ones
        var anchors = ExplicitAnchors(factory.Writers[key + "/operators"]);
        Assert.Contains(checkedAdditionAnchor, anchors);
        Assert.Contains(checkedExplicitAnchor, anchors);
        Assert.Contains($"operator-plus-{operand}-{operand}", anchors);
        Assert.Contains($"explicit-operator-byte-{operand}", anchors);
    }

    /// <summary>
    ///     Validates that crefs to operators with the same operand types (<c>+</c> and <c>*</c>) link to
    ///     different anchors that name the operator, and that operators whose parameter types differ only
    ///     in punctuation (<c>int</c> and <c>int[]</c>) get numbered anchors.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SameOperandOperatorCrefs_LinkToDistinctAnchors()
    {
        // Arrange
        const string key = "ApiMark.DotNet.Fixtures/SameOperandOperatorsStruct";
        var operand = "SameOperandOperatorsStruct".ToLowerInvariant();
        var pair = $"{operand}-{operand}";

        // Act
        var factory = EmitGradual();

        // Assert: the remarks link + and * to their own anchors
        var remarks = factory.Writers[key].Operations.OfType<ParagraphOperation>().Select(Flatten)
            .Single(p => p.Contains("Adds with", StringComparison.Ordinal));
        Assert.Contains($"(SameOperandOperatorsStruct/operators.md#operator-plus-{pair})", remarks, StringComparison.Ordinal);
        Assert.Contains($"(SameOperandOperatorsStruct/operators.md#operator-multiply-{pair})", remarks, StringComparison.Ordinal);
        Assert.Contains($"(SameOperandOperatorsStruct/operators.md#operator-plus-{operand}-int)", remarks, StringComparison.Ordinal);
        Assert.Contains($"(SameOperandOperatorsStruct/operators.md#operator-plus-{operand}-int-1)", remarks, StringComparison.Ordinal);

        // Assert: every operator of the page has its own anchor naming the operator
        var anchors = ExplicitAnchors(factory.Writers[key + "/operators"]);
        Assert.Equal(
            new[]
            {
                $"operator-plus-{pair}",
                $"operator-plus-{operand}-int",
                $"operator-plus-{operand}-int-1",
                $"operator-unary-plus-{operand}",
                $"operator-minus-{pair}",
                $"operator-negate-{operand}",
                $"operator-multiply-{pair}",
                $"operator-divide-{pair}",
                $"operator-modulus-{pair}",
            }.Order(StringComparer.Ordinal),
            anchors.Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     Validates that on every operators page each operator heading is directly preceded by its own
    ///     explicit anchor and no two anchors of a page are equal.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OperatorsPages_AnchorsUniquePerPage()
    {
        // Arrange / Act
        var factory = EmitGradual();
        var pages = factory.Writers.Where(w => w.Key.EndsWith("/operators", StringComparison.Ordinal)).ToList();

        // Assert
        Assert.Contains(pages, p => p.Key.EndsWith("AllOperatorsStruct/operators", StringComparison.Ordinal));
        foreach (var (key, writer) in pages)
        {
            var operations = writer.Operations.ToList();
            var headingIndexes = Enumerable.Range(0, operations.Count).Where(i => operations[i] is HeadingOperation { Level: 2 }).ToList();
            Assert.All(headingIndexes, i => Assert.Matches(ExplicitAnchorPattern(), Assert.IsType<ParagraphOperation>(operations[i - 1]).Text));
            var anchors = ExplicitAnchors(writer);
            Assert.Equal(headingIndexes.Count, anchors.Count);
            Assert.True(anchors.Distinct(StringComparer.Ordinal).Count() == anchors.Count, $"{key} repeats an anchor");
        }
    }

    /// <summary>Returns the ids of the explicit anchors written as their own paragraphs on a page.</summary>
    /// <param name="writer">The recorded page.</param>
    /// <returns>The anchor ids in page order.</returns>
    private static List<string> ExplicitAnchors(InMemoryMarkdownWriter writer) =>
        writer.Operations.OfType<ParagraphOperation>()
            .Select(p => ExplicitAnchorPattern().Match(p.Text))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .ToList();

    /// <summary>
    ///     Validates single-file output names checked operators by their C# syntax in the member
    ///     headings and in the unlinked cref labels of the type's remarks.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_CheckedOperators_UseCheckedOperatorHeadings()
    {
        // Arrange / Act
        var section = Section(EmitSingle(), "CheckedOperatorsStruct");

        // Assert: member headings use the checked keyword and never the metadata name
        var headings = section.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains("operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)", headings);
        Assert.Contains("explicit operator checked byte(CheckedOperatorsStruct)", headings);
        Assert.DoesNotContain(headings, h => h.Contains("op_", StringComparison.Ordinal));

        // Assert: the remarks label the checked operator like its heading, without a link
        var paragraph = Assert.Single(
            section.OfType<ParagraphOperation>().Select(Flatten),
            p => p.Contains("`CheckedOperatorsStruct.operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)`", StringComparison.Ordinal));
        Assert.Contains("`CheckedOperatorsStruct.explicit operator checked byte(CheckedOperatorsStruct)`", paragraph, StringComparison.Ordinal);
        Assert.DoesNotContain("](", paragraph, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that crefs to overloads whose headings share a slug (a parameterless overload, whose
    ///     slug equals the page's H1, and overloads taking <c>int</c>, <c>int[]</c>, and <c>int?</c>)
    ///     link to the ids GitHub gives their headings, numbered in page order, and that the index
    ///     links the existing <c>Process(int)</c>/<c>Process(int[])</c> pair to different sections.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CollidingOverloadHeadingCrefs_LinkToNumberedAnchors()
    {
        // Arrange
        const string key = "ApiMark.DotNet.Fixtures/OverloadAnchorClass";
        const string page = "OverloadAnchorClass/Reset.md";
        using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var intVsArray = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.IntVsIntArrayClass");

        // Act
        var factory = EmitGradual();
        var index = DotNetEmitterGradualDisclosure.BuildMemberPageIndex(intVsArray, "Ns", _ => true);

        // Assert: the page's headings get these ids from the renderer
        Assert.Equal(
            new[] { "reset", "reset-1", "resetint", "resetint-1", "resetint-2" },
            HeadingIds(factory.Writers[key + "/Reset"]).Select(h => h.Id));

        // Assert: each cref links to its own overload's id
        var remarks = factory.Writers[key].Operations.OfType<ParagraphOperation>().Select(Flatten)
            .Single(p => p.StartsWith("Resets with", StringComparison.Ordinal));
        Assert.Contains($"[`OverloadAnchorClass.Reset`]({page}#reset-1)", remarks, StringComparison.Ordinal);
        Assert.Contains($"[`OverloadAnchorClass.Reset(int)`]({page}#resetint)", remarks, StringComparison.Ordinal);
        Assert.Contains($"[`OverloadAnchorClass.Reset(int[])`]({page}#resetint-1)", remarks, StringComparison.Ordinal);
        Assert.Contains($"[`OverloadAnchorClass.Reset(int?)`]({page}#resetint-2)", remarks, StringComparison.Ordinal);

        // Assert: the scalar and array overloads of an existing fixture link to different sections
        Assert.Equal("Ns/IntVsIntArrayClass/Process#processint", index["M:ApiMark.DotNet.Fixtures.IntVsIntArrayClass.Process(System.Int32)"]);
        Assert.Equal("Ns/IntVsIntArrayClass/Process#processint-1", index["M:ApiMark.DotNet.Fixtures.IntVsIntArrayClass.Process(System.Int32[])"]);
    }

    /// <summary>
    ///     Validates every anchor in a generated link is an id the renderer gives a heading of the linked
    ///     page (numbered as GitHub numbers repeated heading slugs), or an explicit anchor of that page;
    ///     that no two ids of a page are equal; and that a link labeled with a member's code-span name
    ///     resolves to the section of that member, not to another section with the same slug.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_AllLinkAnchors_MatchRealHeadings()
    {
        // Arrange / Act
        var factory = EmitGradual();
        var linkPattern = AnchorLinkPattern();
        var labeledLinkPattern = CodeSpanAnchorLinkPattern();
        var checkedAnchors = 0;
        var checkedSections = 0;

        // Assert
        foreach (var (key, writer) in factory.Writers)
        {
            var folder = key.Contains('/') ? key[..key.LastIndexOf('/')] : string.Empty;
            var texts = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text)
                .Concat(writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r))
                .ToList();

            // Every anchor exists on its page, and the page repeats no id
            foreach (var match in texts.SelectMany(t => linkPattern.Matches(t).Cast<Match>()))
            {
                var ids = PageIds(factory, key, folder, match.Groups[1].Value);
                Assert.True(ids.Count == ids.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count(), $"{match.Groups[1].Value} repeats an id");
                Assert.Contains(match.Groups[2].Value, ids.Select(i => i.Id));
                checkedAnchors++;
            }

            // A link labeled with a member's name lands on the section headed by that member
            foreach (var match in texts.SelectMany(t => labeledLinkPattern.Matches(t.Replace('\n', ' ')).Cast<Match>()))
            {
                var section = PageIds(factory, key, folder, match.Groups[2].Value).Single(i => i.Id == match.Groups[3].Value);
                var heading = CombinedSectionKindPattern().Replace(section.Heading.Replace("\\", string.Empty, StringComparison.Ordinal), string.Empty);
                heading = heading.EndsWith("()", StringComparison.Ordinal) ? heading[..^2] : heading;
                Assert.True(
                    match.Groups[1].Value.EndsWith("." + heading, StringComparison.Ordinal),
                    $"{key}: link '{match.Value}' lands on section '{section.Heading}'");
                checkedSections++;
            }
        }

        Assert.True(checkedAnchors >= 7, "Expected at least the anchors of the UndoHistory and OverloadAnchorClass fixtures");
        Assert.True(checkedSections >= 7, "Expected at least the labeled links of the UndoHistory and OverloadAnchorClass fixtures");
    }

    /// <summary>
    ///     Validates that an operator whose explicit anchor would repeat the heading id of another
    ///     operator on the page (<c>operator -(AnchorClash)</c> against the heading
    ///     <c>operator +(Negate, AnchorClash)</c>) gets a numbered anchor, and that a cref to it links
    ///     to that anchor and so lands on its own section rather than on the other operator's.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OperatorCrefToClashingAnchor_LandsOnOwnSection()
    {
        // Arrange
        const string key = "ApiMark.DotNet.Fixtures/AnchorClash";

        // Act
        var factory = EmitGradual();

        // Assert: the renderer's heading ids, and the explicit anchor written before each heading
        var operations = factory.Writers[key + "/operators"].Operations.ToList();
        Assert.Equal(
            new[] { "operators", "operator-negate-anchorclash", "operator--anchorclash" },
            HeadingIds(factory.Writers[key + "/operators"]).Select(h => h.Id));
        var minusHeading = operations.FindIndex(o => o is HeadingOperation { Text: "operator -(AnchorClash)" });
        Assert.Equal(new ParagraphOperation("<a id=\"operator-negate-anchorclash-1\"></a>"), operations[minusHeading - 1]);

        // Assert: the cref to operator - links to its own, numbered anchor
        var remarks = factory.Writers[key].Operations.OfType<ParagraphOperation>().Select(Flatten)
            .Single(p => p.StartsWith("Negates with", StringComparison.Ordinal));
        Assert.Contains(
            "[`AnchorClash.operator -(AnchorClash)`](AnchorClash/operators.md#operator-negate-anchorclash-1)",
            remarks,
            StringComparison.Ordinal);
        Assert.Contains(
            "[`AnchorClash.operator +(Negate, AnchorClash)`](AnchorClash/operators.md#operator-plus-negate-anchorclash)",
            remarks,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Returns the ids of a linked page: every heading's id as the renderer assigns it (see
    ///     <see cref="HeadingIds"/>) and every explicit anchor, paired with the heading it precedes.
    /// </summary>
    /// <param name="factory">The factory holding the emitted pages.</param>
    /// <param name="key">The key of the linking page.</param>
    /// <param name="folder">The folder of the linking page.</param>
    /// <param name="relativePath">The link's relative path to the target page.</param>
    /// <returns>The ids of the target page with the text of the heading each one reaches.</returns>
    private static List<(string Id, string Heading)> PageIds(InMemoryMarkdownWriterFactory factory, string key, string folder, string relativePath)
    {
        var target = new Uri(new Uri("http://x/" + folder + "/"), relativePath).AbsolutePath.TrimStart('/')[..^3];
        Assert.True(factory.Writers.TryGetValue(target, out var writer), $"{key} links to missing page {target}");
        var operations = writer!.Operations.ToList();
        var explicitAnchors = Enumerable.Range(0, operations.Count - 1)
            .Select(i => (Match: operations[i] is ParagraphOperation p ? ExplicitAnchorPattern().Match(p.Text) : Match.Empty, Next: operations[i + 1]))
            .Where(x => x.Match.Success && x.Next is HeadingOperation)
            .Select(x => (x.Match.Groups[1].Value, ((HeadingOperation)x.Next).Text));
        return HeadingIds(writer).Concat(explicitAnchors).ToList();
    }

    /// <summary>
    ///     Returns the id GitHub gives each heading of a page, in page order: the heading's slug, with
    ///     <c>-1</c>, <c>-2</c>, … appended to each repeat (skipping ids already taken).
    /// </summary>
    /// <param name="writer">The recorded page.</param>
    /// <returns>Each heading's id paired with its text.</returns>
    private static List<(string Id, string Heading)> HeadingIds(InMemoryMarkdownWriter writer)
    {
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        var ids = new List<(string Id, string Heading)>();
        foreach (var heading in writer.Operations.OfType<HeadingOperation>())
        {
            var slug = Slug(heading.Text);
            var id = slug;
            while (occurrences.ContainsKey(id))
            {
                occurrences[slug]++;
                id = $"{slug}-{occurrences[slug]}";
            }

            occurrences[id] = 0;
            ids.Add((id, heading.Text));
        }

        return ids;
    }

    /// <summary>Validates parameter, type-parameter, and keyword references render as code spans in every prose location (gradual disclosure).</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_InlineReferences_RenderAsCodeSpansEverywhere()
    {
        // Arrange / Act
        var factory = EmitGradual();
        const string key = "ApiMark.DotNet.Fixtures/InlineCodeDocs/Format";
        var ops = factory.Writers[key].Operations;

        // Assert
        var paragraphs = Paragraphs(factory, key);
        Assert.Contains("Formats `value` of type `T`, or `null`.", paragraphs);
        Assert.Contains("**Returns:** The text, or `null` when `value` is empty.", paragraphs);
        Assert.Contains("Passing `null` for `name` throws.", paragraphs);
        Assert.Contains("Call with `name` set to `null` to see the exception.", paragraphs);
        var tables = ops.OfType<TableOperation>().ToList();
        Assert.Contains(ValueTypeRow, tables.SelectMany(t => t.Rows));
        Assert.Contains(tables.SelectMany(t => t.Rows), r => r[0] == "name" && r[^1] == "The label; `null` is not allowed.");
        Assert.Contains(tables.SelectMany(t => t.Rows), r => r[0] == "value" && r[^1] == "The value of type `T` for `name`.");
        Assert.Contains(ArgumentNullRow, tables.SelectMany(t => t.Rows));
    }

    /// <summary>Validates parameter, type-parameter, and keyword references render as code spans in every prose location (single file).</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_InlineReferences_RenderAsCodeSpansEverywhere()
    {
        // Arrange / Act
        var ops = EmitSingle();
        var section = Section(ops, "Format\\<T\\>");

        // Assert
        var paragraphs = section.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("Formats `value` of type `T`, or `null`.", paragraphs);
        Assert.Contains("**Returns:** The text, or `null` when `value` is empty.", paragraphs);
        var rows = section.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(ValueTypeRow, rows);
        Assert.Contains(ArgumentNullRow, rows);
    }
}
