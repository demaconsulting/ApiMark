// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore resetint resetstring undertie Bint Fyint xint FEFF

using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="DotNetEmitterGradualDisclosure"/>.</summary>
public class DotNetEmitterGradualDisclosureTests
{
    /// <summary>Builds DotNetGeneratorOptions pointing at the fixture assembly.</summary>
    private static DotNetGeneratorOptions BuildOptions() => new()
    {
        AssemblyPath = FixturePaths.GetFixtureDll(),
        XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
        Visibility = ApiVisibility.Public,
    };

    /// <summary>
    ///     Validates that every page path computed by <c>BuildMemberPageIndex</c> (surfaced on
    ///     <c>DotNetAstModel.MemberPageIndex</c>) corresponds to an actual page written by the
    ///     gradual-disclosure emitter — mitigating the risk that the index's independently
    ///     reimplemented grouping logic silently drifts from the real page-writing logic.
    /// </summary>
    [Fact]
    public void BuildMemberPageIndex_AllEntries_MatchActualWrittenPages()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: every computed member page path (ignoring any "#anchor" fragment) is an actual page the emitter wrote
        Assert.NotEmpty(emitter.Model.MemberPageIndex);
        foreach (var (memberId, entry) in emitter.Model.MemberPageIndex)
        {
            var pagePath = entry.Split('#')[0];
            Assert.True(
                factory.Writers.ContainsKey(pagePath),
                $"MemberPageIndex entry for '{memberId}' points at '{pagePath}', but no such page was written.");
        }
    }

    /// <summary>Validates that the gradual-disclosure emitter creates the api index page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesApiIndexPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"), "Expected api index page to be created");
    }

    /// <summary>
    ///     Validates that the Types count of every <c>api.md</c> namespace row is the number of types its
    ///     namespace page lists: the types declared directly in the namespace, without the nested types
    ///     (listed on the pages of the types they are nested in) or the types of child namespaces.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ApiIndexTypeCounts_MatchNamespacePageTypeRows()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert: the fixture namespace has types nested several levels deep, which get pages of their own
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/NestedInterfaceHost{1}/Inner{1}/INested{1}"),
            "Expected a page for a type nested two levels deep");

        // Assert: each namespace row's count equals the rows of its namespace page's type table
        var namespaceTable = factory.GetWriter("", "api").Operations.OfType<TableOperation>().First();
        Assert.NotEmpty(namespaceTable.Rows);
        foreach (var row in namespaceTable.Rows)
        {
            var pageKey = Regex.Match(row[0], @"\]\((.*)\.md\)$").Groups[1].Value;
            var typeRows = factory.Writers[pageKey].Operations
                .OfType<TableOperation>()
                .Where(t => t.Headers[0] == "Type")
                .Sum(t => t.Rows.Count);
            Assert.Equal(typeRows.ToString(System.Globalization.CultureInfo.InvariantCulture), row[1]);
        }
    }

    /// <summary>Validates that an AssemblyDescriptionAttribute value is emitted as a paragraph after the assembly-level heading on the api index page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_AssemblyWithDescription_EmitsDescriptionParagraph()
    {
        // Arrange: the fixture assembly carries a Description property in its csproj
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: a paragraph containing the assembly description appears on the api index page
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("fixture", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that an explicitly-supplied <see cref="DotNetGeneratorOptions.LibraryDescription"/>
    ///     takes precedence over the assembly's compiled AssemblyDescriptionAttribute on the api index page.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_LibraryDescriptionSupplied_OverridesAssemblyDescription()
    {
        // Arrange: the fixture assembly carries a Description property in its csproj, but an
        // explicit LibraryDescription option should win
        var options = BuildOptions();
        options.LibraryDescription = "TEST OVERRIDE";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the overriding paragraph is emitted instead of the compiled attribute value
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("TEST OVERRIDE", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Text.Contains("Test fixture assemblies", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the headings of a Markdown landing text move below the api index title, keep
    ///     their relative levels, and that the namespace map then gets a heading of its own.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_LandingTextWithHeadings_DemotedAndNamespacesHeadingAdded()
    {
        // Arrange: a README-style landing text that starts at #
        var options = BuildOptions();
        options.LibraryDescription = "# Widgets\n\nIntro.\n\n## Usage\n\nUse it.";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: one H1 (the title); the text's # and ## become ## and ###; then ## Namespaces
        // before the Start here line and the namespace table
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Single(operations.OfType<HeadingOperation>(), h => h.Level == 1);
        Assert.Equal(new HeadingOperation(2, "Widgets"), operations[1]);
        Assert.Equal(new ParagraphOperation("Intro."), operations[2]);
        Assert.Equal(new HeadingOperation(3, "Usage"), operations[3]);
        Assert.Equal(new ParagraphOperation("Use it."), operations[4]);
        Assert.Equal(new HeadingOperation(2, "Namespaces"), operations[5]);
        Assert.StartsWith("**Start here:**", Assert.IsType<ParagraphOperation>(operations[6]).Text, StringComparison.Ordinal);
        Assert.IsType<TableOperation>(operations[7]);
    }

    /// <summary>
    ///     Validates that a plain landing text without headings is written as the same single paragraph
    ///     as before, with no extra Namespaces heading.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_PlainLandingText_UnchangedWithoutNamespacesHeading()
    {
        // Arrange: inline Markdown with a list, but no heading
        var options = BuildOptions();
        options.LibraryDescription = "A *fast* library.\n\n- one\n- two";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the text is the paragraph right after the title, and no Namespaces heading is added
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new ParagraphOperation("A *fast* library.\n\n- one\n- two"), operations[1]);
        Assert.DoesNotContain(new HeadingOperation(2, "Namespaces"), operations);
    }

    /// <summary>Validates that the gradual-disclosure emitter creates a namespace page for the fixture namespace.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesNamespacePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: root namespace page exists as a root-level writer
        Assert.True(
            factory.Writers.Keys.Any(k => k.EndsWith("ApiMark.DotNet.Fixtures", StringComparison.Ordinal)),
            "Expected a namespace page containing 'ApiMark.DotNet.Fixtures'");
    }

    /// <summary>Validates that the NamespaceDoc XML remarks are emitted as a paragraph on the namespace page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NamespaceWithDoc_EmitsNamespaceRemarks()
    {
        // Arrange: the fixture namespace NamespaceDoc carrier declares <remarks>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the NamespaceDoc remarks appear as a paragraph on the namespace page
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var paragraphs = nsWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Namespace-level remarks for verification", StringComparison.Ordinal));
    }

    /// <summary>Validates that the NamespaceDoc XML example is emitted as a code block on the namespace page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NamespaceWithDoc_EmitsNamespaceExampleCodeBlock()
    {
        // Arrange: the fixture namespace NamespaceDoc carrier declares <example><code>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the NamespaceDoc example code appears as a code block on the namespace page
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var codeBlocks = nsWriter.Operations.OfType<CodeBlockOperation>().Select(c => c.Code).ToList();
        Assert.Contains(codeBlocks, c => c.Contains("var x = 1", StringComparison.Ordinal));
    }

    /// <summary>Validates that a namespace whose NamespaceDoc has only <c>&lt;remarks&gt;</c> (no <c>&lt;summary&gt;</c>) shows the single-line remarks text in the all-namespaces index table instead of the no-description placeholder.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NamespaceWithRemarksOnly_UsesRemarksInIndexTable()
    {
        // Arrange: the RemarksOnly fixture namespace declares only <remarks> on its NamespaceDoc
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the all-namespaces table on the api page shows the collapsed remarks text
        var apiWriter = factory.GetWriter("", "api");
        var nsTable = apiWriter.Operations.OfType<TableOperation>()
            .Single(t => t.Headers.Contains("Types", StringComparer.Ordinal));
        var row = nsTable.Rows.Single(r => r[0].Contains(
            "ApiMark.DotNet.Fixtures.Inner.RemarksOnly", StringComparison.Ordinal));
        Assert.Equal(
            "Remarks-only namespace fallback line one. Remarks-only namespace fallback line two.",
            row[^1]);
        Assert.DoesNotContain("No description provided", row[^1], StringComparison.Ordinal);
    }

    /// <summary>Validates that a namespace whose NamespaceDoc has only <c>&lt;remarks&gt;</c> (no <c>&lt;summary&gt;</c>) shows the single-line remarks text in the parent's child-namespace table instead of the no-description placeholder.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NamespaceWithRemarksOnly_UsesRemarksInChildTable()
    {
        // Arrange: RemarksOnly is a child of ApiMark.DotNet.Fixtures.Inner, so it appears in that
        // namespace page's child-namespace table
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the child-namespace table on the Inner page shows the collapsed remarks text
        var innerWriter = factory.Writers["ApiMark.DotNet.Fixtures/Inner"];
        var childTable = innerWriter.Operations.OfType<TableOperation>()
            .Single(t => string.Equals(t.Headers[0], "Namespace", StringComparison.Ordinal));
        var row = childTable.Rows.Single(r => r[0].Contains("RemarksOnly", StringComparison.Ordinal));
        Assert.Equal(
            "Remarks-only namespace fallback line one. Remarks-only namespace fallback line two.",
            row[^1]);
        Assert.DoesNotContain("No description provided", row[^1], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a namespace doc file is written on its namespace page below the breadcrumb, its
    ///     headings demoted relative to level 2 and clamped at 6, its code fence and setext heading
    ///     handled, and that the child-namespace and type tables then get headings of their own.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NamespaceFileWithHeadings_DemotedWithTableHeadings()
    {
        // Arrange: Inner has a child namespace and types, and no NamespaceDoc class
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string>
        {
            ["ApiMark.DotNet.Fixtures.Inner"] =
                "# Inner\n\nThe inner types.\n\n```sh\n# not a heading\n```\n\nSetext\n------\n\n###### Deepest\n\nEnd.",
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: title, breadcrumb, then the text (# → ##, setext ## → ###, ###### → clamped ######),
        // then ## Namespaces and its table, then ## Types and its table
        var operations = factory.Writers["ApiMark.DotNet.Fixtures/Inner"].Operations;
        Assert.Equal(1, Assert.IsType<HeadingOperation>(operations[0]).Level);
        Assert.IsType<ParagraphOperation>(operations[1]);
        MarkdownOperation[] text =
        [
            new HeadingOperation(2, "Inner"),
            new ParagraphOperation("The inner types.\n\n```sh\n# not a heading\n```"),
            new HeadingOperation(3, "Setext"),
            new HeadingOperation(6, "Deepest"),
            new ParagraphOperation("End."),
            new HeadingOperation(2, "Namespaces"),
        ];
        Assert.Equal(text, operations.Skip(2).Take(text.Length));
        Assert.Equal("Namespace", Assert.IsType<TableOperation>(operations[8]).Headers[0]);
        Assert.Equal(new HeadingOperation(2, "Types"), operations[9]);
        Assert.Equal("Type", Assert.IsType<TableOperation>(operations[10]).Headers[0]);
    }

    /// <summary>
    ///     Validates that a namespace doc file without headings is written as one paragraph and adds no
    ///     table headings.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_PlainNamespaceFile_NoTableHeadings()
    {
        // Arrange
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string> { ["ApiMark.DotNet.Fixtures.Inner"] = "\uFEFFInner text\r\nover two lines.\r\n" };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the text without its BOM and with LF, right after the breadcrumb; no added headings
        var operations = factory.Writers["ApiMark.DotNet.Fixtures/Inner"].Operations;
        Assert.Equal(new ParagraphOperation("Inner text\nover two lines."), operations[2]);
        Assert.IsType<TableOperation>(operations[3]);
        Assert.DoesNotContain(operations, o => o is HeadingOperation { Level: 2 });
    }

    /// <summary>
    ///     Validates that the first prose paragraph of a namespace doc file is the namespace's
    ///     description in the api index table and in its parent's child-namespace table.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NamespaceFile_SummaryInIndexAndChildTables()
    {
        // Arrange: a heading and a code block come before the first prose paragraph
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string>
        {
            ["ApiMark.DotNet.Fixtures.Inner"] = "# Inner\n\n```\ncode\n```\n\nNested *helper*\ntypes.\n\nSecond paragraph.",
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the api index row and the root namespace page's child row
        var indexTable = factory.GetWriter("", "api").Operations.OfType<TableOperation>()
            .Single(t => t.Headers.Contains("Types", StringComparer.Ordinal));
        var indexRow = indexTable.Rows.Single(r => r[0].Contains("[ApiMark.DotNet.Fixtures.Inner]", StringComparison.Ordinal));
        Assert.Equal("Nested *helper* types.", indexRow[^1]);
        var childTable = factory.Writers["ApiMark.DotNet.Fixtures"].Operations.OfType<TableOperation>()
            .Single(t => string.Equals(t.Headers[0], "Namespace", StringComparison.Ordinal));
        var childRow = childTable.Rows.Single(r => r[0].StartsWith("[ApiMark.DotNet.Fixtures.Inner]", StringComparison.Ordinal));
        Assert.Equal("Nested *helper* types.", childRow[^1]);
    }
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_TypeWithListRemarks_RendersNumberedListInMarkdown()
    {
        // Arrange: NumberListDocClass declares a <list type="number"> in its <remarks>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the NumberListDocClass type page contains the rendered ordered list items
        var typeWriter = factory.Writers["ApiMark.DotNet.Fixtures/NumberListDocClass"];
        var paragraphs = typeWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("1. Restore dependencies.", StringComparison.Ordinal) &&
                 p.Contains("1. Run the tests.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a type's <c>&lt;summary&gt;</c> numbered list is rendered as real
    ///     multi-line ordered Markdown items on the type page body (Issue 2: previously the
    ///     summary was always collapsed to a single line, destroying list structure).
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_TypeWithListSummary_RendersNumberedListInMarkdown()
    {
        // Arrange: SummaryNumberListDocClass declares a <list type="number"> in its <summary>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the type page body renders the summary's list as real ordered Markdown items,
        // with the trailing prose rendered as its own paragraph
        var typeWriter = factory.Writers["ApiMark.DotNet.Fixtures/SummaryNumberListDocClass"];
        var paragraphs = typeWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("1. First summary numbered item.", StringComparison.Ordinal) &&
                 p.Contains("1. Third summary numbered item.", StringComparison.Ordinal));
        Assert.Contains(paragraphs, p => p.Contains("Trailing summary prose after the list.", StringComparison.Ordinal));
    }

    /// <summary>Validates that the gradual-disclosure emitter creates a type page for SampleClass.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesTypePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(
            factory.Writers.Keys.Any(k => k.Contains("SampleClass", StringComparison.Ordinal)),
            "Expected a type page containing 'SampleClass'");
    }

    /// <summary>Validates that the gradual-disclosure emitter creates a dedicated detail page for at least one visible member.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesMemberDetailPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass has a Reset method — its detail page must exist
        Assert.True(
            factory.Writers.Keys.Any(k =>
                k.Contains("SampleClass", StringComparison.Ordinal) &&
                k.Contains("Reset", StringComparison.Ordinal)),
            "Expected a member detail page for SampleClass.Reset");
    }

    /// <summary>Validates that the gradual-disclosure emitter creates separate registry-approved pages for case-twin members.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CaseCollision_CreatesSeparatePages()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: CaseCollisionClass has 'name' and 'Name' that collide on case-insensitive
        // filesystems; the first keeps its plain name and the second gets a numbered page
        var keys = factory.Writers.Keys.ToList();
        Assert.Contains(keys, k => k.EndsWith("CaseCollisionClass/Name", StringComparison.Ordinal));
        Assert.Contains(keys, k => k.EndsWith("CaseCollisionClass/name-2", StringComparison.Ordinal));
    }

    /// <summary>Validates that the api index page heading contains the assembly name.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_ApiIndexContainsAssemblyNameHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: api page heading contains assembly name text
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("ApiMark.DotNet.Fixtures API Reference", StringComparison.Ordinal));
    }

    /// <summary>Validates that a type with overloaded methods produces a consolidated overload page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesMethodOverloadPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: IntVsIntArrayClass has two overloads of Process() — they should share one page
        Assert.True(
            factory.Writers.Keys.Any(k =>
                k.Contains("IntVsIntArrayClass", StringComparison.Ordinal) &&
                k.EndsWith("/Process", StringComparison.OrdinalIgnoreCase)),
            "Expected a consolidated overload page for IntVsIntArrayClass.Process");
    }

    /// <summary>Validates that a type with operator overloads produces an operators.md page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesOperatorsPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: OperatorsStruct declares operator overloads — an operators.md page must be created
        Assert.True(
            factory.Writers.Keys.Any(k =>
                k.Contains("OperatorsStruct", StringComparison.Ordinal) &&
                k.EndsWith("/operators", StringComparison.OrdinalIgnoreCase)),
            "Expected an operators page for OperatorsStruct");
    }

    /// <summary>Validates that a type with a nested type produces a dedicated page for the nested type.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesNestedTypePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: OuterClass.Inner should produce a dedicated page under the OuterClass folder
        Assert.True(
            factory.Writers.Keys.Any(k =>
                k.Contains("OuterClass", StringComparison.Ordinal) &&
                k.Contains("Inner", StringComparison.Ordinal)),
            "Expected a dedicated page for OuterClass.Inner nested type");
    }

    /// <summary>Validates that a child namespace also produces a dedicated Markdown page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesChildNamespacePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the child namespace ApiMark.DotNet.Fixtures.Inner must produce its own page
        Assert.True(
            factory.Writers.Keys.Any(k => k.Contains("Inner", StringComparison.Ordinal) &&
                                          !k.Contains("OuterClass", StringComparison.Ordinal)),
            "Expected a dedicated page for the ApiMark.DotNet.Fixtures.Inner child namespace");
    }

    /// <summary>
    ///     Writes a minimal XML doc file containing <paramref name="membersXml"/> and returns the
    ///     path so the caller can clean it up after use.
    /// </summary>
    /// <param name="membersXml">Raw XML to embed inside the &lt;members&gt; element.</param>
    /// <returns>Path to the temporary XML documentation file.</returns>
    private static string WriteXmlDoc(string membersXml)
    {
        var path = Path.GetTempFileName();
        var xml = $"""
            <?xml version="1.0"?>
            <doc>
              <assembly><name>TestAssembly</name></assembly>
              <members>
                {membersXml}
              </members>
            </doc>
            """;
        File.WriteAllText(path, xml);
        return path;
    }

    /// <summary>
    ///     Validates that a member with no <c>&lt;summary&gt;</c> but with <c>&lt;remarks&gt;</c>
    ///     content does NOT show the "No description provided." placeholder on its detail page,
    ///     and that the remarks content is still shown. The compiled fixture XML doc for
    ///     <c>GeneratedRegexClass.DigitsRegex</c> naturally has only &lt;remarks&gt; (the regex
    ///     source generator replaces the hand-written &lt;summary&gt; at compile time).
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_MemberWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: DigitsRegex's detail page shows its remarks text and not the placeholder
        var memberKey = factory.Writers.Keys.Single(k =>
            k.Contains("GeneratedRegexClass", StringComparison.Ordinal) &&
            k.Contains("DigitsRegex", StringComparison.Ordinal));
        var memberWriter = factory.Writers[memberKey];
        var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Pattern:", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Regression guard: validates that a member with NEITHER <c>&lt;summary&gt;</c> nor
    ///     <c>&lt;remarks&gt;</c> still shows the "No description provided." placeholder on its
    ///     detail page.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_MemberWithNeitherSummaryNorRemarks_StillShowsPlaceholder()
    {
        // Arrange: a synthetic XML doc with no entry at all for GeneratedRegexClass.DigitsRegex
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.GeneratedRegexClass">
              <summary>A class.</summary>
            </member>
            """);
        try
        {
            var options = BuildOptions();
            options.XmlDocPath = docPath;
            var factory = new InMemoryMarkdownWriterFactory();
            var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

            // Act
            new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert: DigitsRegex's detail page still shows the placeholder (regression guard)
            var memberKey = factory.Writers.Keys.Single(k =>
                k.Contains("GeneratedRegexClass", StringComparison.Ordinal) &&
                k.Contains("DigitsRegex", StringComparison.Ordinal));
            var memberWriter = factory.Writers[memberKey];
            var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
            Assert.Contains(paragraphs, p => p.Contains("No description provided", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a TYPE with no <c>&lt;summary&gt;</c> but with <c>&lt;remarks&gt;</c>
    ///     content does NOT show the "No description provided." placeholder on its type page,
    ///     and that the remarks content is still shown. Exercises <c>WriteTypeHeaderSections</c>'
    ///     type-level placeholder-suppression branch directly, which the member-level
    ///     <see cref="DotNetEmitterGradualDisclosure_Emit_MemberWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks"/>
    ///     test does not cover.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_TypeWithRemarksOnly_SuppressesPlaceholderAndShowsRemarksOnTypePage()
    {
        // Arrange: override SampleClass's compiled XML doc entry with a remarks-only type doc
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.SampleClass">
              <remarks>This type's remarks explain its internal behavior.</remarks>
            </member>
            """);
        try
        {
            var options = BuildOptions();
            options.XmlDocPath = docPath;
            var factory = new InMemoryMarkdownWriterFactory();
            var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

            // Act
            new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert: SampleClass's own type page (not its constructor member sub-page, which
            // happens to share the same sanitized file name) shows the remarks text and not the
            // placeholder. The type page key is exactly "<namespace-folder>/SampleClass"; a
            // member sub-page key has one more path segment (e.g. ".../SampleClass/SampleClass"
            // for the constructor).
            var typeKey = factory.Writers.Keys.Single(k => k.EndsWith("/SampleClass", StringComparison.Ordinal) &&
                !k.EndsWith("/SampleClass/SampleClass", StringComparison.Ordinal));
            var typeWriter = factory.Writers[typeKey];
            var paragraphs = typeWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
            Assert.Contains(paragraphs, p => p.Contains("This type's remarks explain its internal behavior.", StringComparison.Ordinal));
            Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates end-to-end that a <c>&lt;see cref&gt;</c> to another in-assembly, visible
    ///     type renders as a real relative Markdown link (still code-span-wrapped), not the
    ///     plain code-span fallback.
    /// </summary>
    [Fact]
    public void CrefLinking_SeeCrefToVisibleType_RendersAsMarkdownLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the method summary links directly to the SampleClass type page
        var memberWriter = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/ReferencesVisibleType"];
        var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("[`SampleClass`](../SampleClass.md)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end-to-end that a <c>&lt;see cref&gt;</c> to another in-assembly, visible
    ///     member renders as a real relative Markdown link to that member's own page.
    /// </summary>
    [Fact]
    public void CrefLinking_SeeCrefToVisibleMember_RendersAsMarkdownLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the method summary links directly to the SampleClass.Reset member page
        var memberWriter = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/ReferencesVisibleMember"];
        var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("[`SampleClass.Reset`](../SampleClass/Reset.md)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end-to-end that a <c>&lt;see cref&gt;</c> to a member filtered out of the
    ///     generated documentation by the active visibility setting keeps today's plain
    ///     code-span fallback — no link is generated for symbols that won't be emitted.
    /// </summary>
    [Fact]
    public void CrefLinking_SeeCrefToFilteredMember_RendersFallbackWithNoLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the private method is not emitted under Public visibility, so the cref falls
        // back to plain code-span text with no Markdown link
        var memberWriter = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/ReferencesFilteredMember"];
        var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("`ProtectedMembersClass.PrivateMethod(int)`", StringComparison.Ordinal));
        // The first paragraph is the breadcrumb navigation (which legitimately contains links); only the body must be link-free
        Assert.DoesNotContain(paragraphs.Skip(1), p => p.Contains("](", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end-to-end that a <c>&lt;see cref&gt;</c> to an external framework type
    ///     keeps today's plain code-span fallback — external crefs are never linked.
    /// </summary>
    [Fact]
    public void CrefLinking_SeeCrefToExternalType_RendersFallbackWithNoLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var memberWriter = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/ReferencesExternalType"];
        var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("`ArgumentNullException`", StringComparison.Ordinal));
        // The first paragraph is the breadcrumb navigation (which legitimately contains links); only the body must be link-free
        Assert.DoesNotContain(paragraphs.Skip(1), p => p.Contains("](", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end-to-end that a malformed, unresolvable <c>&lt;see cref&gt;</c> string
    ///     keeps today's fallback rendering — no link is ever generated for it.
    /// </summary>
    [Fact]
    public void CrefLinking_SeeCrefMalformed_RendersFallbackWithNoLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var memberWriter = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/ReferencesMalformedCref"];
        var paragraphs = memberWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("NotAWellFormedCrefString", StringComparison.Ordinal));
        // The first paragraph is the breadcrumb navigation (which legitimately contains links); only the body must be link-free
        Assert.DoesNotContain(paragraphs.Skip(1), p => p.Contains("](", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end-to-end that a <c>&lt;seealso cref&gt;</c> to another
    ///     in-assembly, visible type also renders as a real relative Markdown link, proving
    ///     both <c>&lt;see&gt;</c> and <c>&lt;seealso&gt;</c> share the same linking path.
    /// </summary>
    [Fact]
    public void CrefLinking_SeeAlsoCrefToVisibleType_RendersAsMarkdownLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the type-level <remarks>See also <seealso cref="SampleClass"/>.</remarks>
        // renders as a real Markdown link on the CrefLinkingClass type page
        var typeWriter = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass"];
        var paragraphs = typeWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("[`SampleClass`](SampleClass.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that a member page's parameter table shows default values in the Parameter column.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DefaultValueParameter_ShowsDefaultInParameterTable()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var memberWriter = factory.Writers["ApiMark.DotNet.Fixtures/DefaultValueClass/ToJson"];
        var table = memberWriter.Operations.OfType<TableOperation>().Single();
        Assert.Equal("Parameter", table.Headers[0]);
        Assert.Equal(3, table.Headers.Length);
        Assert.Equal("indented = true", table.Rows[0][0]);
        Assert.Equal("bool", table.Rows[0][1]);
    }

    /// <summary>Validates breadcrumb paragraphs on type, member, nested-type, and operators pages.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_Pages_HaveRelativeBreadcrumbs()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        string FirstParagraph(string key) => factory.Writers[key].Operations.OfType<ParagraphOperation>().First().Text;
        Assert.Equal("[API Reference](../api.md) › [ApiMark.DotNet.Fixtures](../ApiMark.DotNet.Fixtures.md)", FirstParagraph("ApiMark.DotNet.Fixtures/DefaultValueClass"));
        Assert.Equal(
            "[API Reference](../../api.md) › [ApiMark.DotNet.Fixtures](../../ApiMark.DotNet.Fixtures.md) › [DefaultValueClass](../DefaultValueClass.md)",
            FirstParagraph("ApiMark.DotNet.Fixtures/DefaultValueClass/ToJson"));
        Assert.Equal(
            "[API Reference](../../api.md) › [ApiMark.DotNet.Fixtures](../../ApiMark.DotNet.Fixtures.md) › [OperatorsStruct](../OperatorsStruct.md)",
            FirstParagraph("ApiMark.DotNet.Fixtures/OperatorsStruct/operators"));
        Assert.Equal(
            "[API Reference](../../api.md) › [ApiMark.DotNet.Fixtures](../../ApiMark.DotNet.Fixtures.md) › [OperatorsStruct](../OperatorsStruct.md)",
            FirstParagraph("ApiMark.DotNet.Fixtures/OperatorsStruct/Wrapped"));
    }

    /// <summary>Validates that init-only properties (including positional record properties) render <c>init;</c> on gradual-disclosure pages.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_InitOnlyProperties_RenderInitAccessor()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var allSignatures = factory.Writers
            .Where(w => w.Key.Contains("InitPropertyClass", StringComparison.Ordinal) || w.Key.Contains("SealedRecordClass", StringComparison.Ordinal))
            .SelectMany(w => w.Value.Operations.OfType<SignatureOperation>().Select(s => s.Code))
            .ToList();
        Assert.Contains("public string InitOnlyProperty { get; init; }", allSignatures);
        Assert.Contains("public string Name { get; init; }", allSignatures);
        Assert.DoesNotContain(allSignatures, s => s.Contains("{ get; }", StringComparison.Ordinal) && s.Contains("InitOnlyProperty", StringComparison.Ordinal));
    }

    /// <summary>Validates that nullable value-type parameters and function-typed returns render per-type annotations.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NullableParameterAndFuncReturn_RendersPerTypeFlags()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var paste = factory.Writers["ApiMark.DotNet.Fixtures/NullabilityDiagramElement/PasteAsync"];
        var pasteTable = paste.Operations.OfType<TableOperation>().Single();
        Assert.Contains("NullPoint", pasteTable.Rows[0][1], StringComparison.Ordinal);
        Assert.EndsWith("?", pasteTable.Rows[0][1].TrimEnd('`'), StringComparison.Ordinal);
        var style = factory.Writers["ApiMark.DotNet.Fixtures/NullabilityDiagramElement/Style"];
        var signature = style.Operations.OfType<SignatureOperation>().First();
        Assert.Contains("Func<NullWire, NullWireStyle?>?", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an indexer page lists its index parameters in a Parameters table with their
    ///     descriptions, both written on the indexer and inherited from the interface indexer it
    ///     implements, before the Returns line.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_IndexerPage_ListsIndexParameterDescriptions()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert: the indexer's own description
        var own = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/Item"].Operations.ToList();
        var ownTable = Assert.Single(own.OfType<TableOperation>(), t => t.Headers[0] == "Parameter");
        Assert.Equal(new[] { "index", "int", "The index to read." }, Assert.Single(ownTable.Rows));
        var returnsIndex = own.FindIndex(o => o is ParagraphOperation p && p.Text.StartsWith("**Returns:**", StringComparison.Ordinal));
        Assert.True(own.IndexOf(ownTable) < returnsIndex, "The Parameters table precedes the Returns line");

        // Assert: the description inherited by an implicit implementation
        var inherited = factory.Writers["ApiMark.DotNet.Fixtures/ImplicitIndexerClass/Item"].Operations.OfType<TableOperation>();
        var inheritedTable = Assert.Single(inherited, t => t.Headers[0] == "Parameter");
        Assert.Equal(new[] { "index", "int", "The index to retrieve or set." }, Assert.Single(inheritedTable.Rows));
    }

    /// <summary>Emits the fixture assembly in gradual-disclosure format into a fresh in-memory factory.</summary>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory EmitFixture()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Returns the first paragraph written to the page with the given key.</summary>
    /// <param name="factory">The factory holding the emitted pages.</param>
    /// <param name="key">The page key.</param>
    /// <returns>The first paragraph text.</returns>
    private static string FirstParagraph(InMemoryMarkdownWriterFactory factory, string key) =>
        factory.Writers[key].Operations.OfType<ParagraphOperation>().First().Text;

    /// <summary>Validates that every default-value fixture variant renders its default in the Parameter column.</summary>
    [Theory]
    [InlineData("ToJson", "indented = true")]
    [InlineData("Format", "format = \"N0\"")]
    [InlineData("Name", "name = null")]
    [InlineData("Origin", "point = default")]
    [InlineData("Mode", "mode = DefaultValueMode.Slow")]
    [InlineData("Optional", "value = default")]
    [InlineData("Explicit", "value = 7")]
    [InlineData("Rate", "rate = 1.5m")]
    [InlineData("Count", "count = null")]
    public void DotNetEmitterGradualDisclosure_Emit_DefaultValueVariants_RenderDefaults(string method, string expected)
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var table = factory.Writers[$"ApiMark.DotNet.Fixtures/DefaultValueClass/{method}"].Operations.OfType<TableOperation>().Single();
        Assert.Equal(expected, table.Rows[0][0]);
    }

    /// <summary>Validates the character and long default-value variants (two parameters on one method).</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CharAndLongDefaults_RenderDefaults()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var table = factory.Writers["ApiMark.DotNet.Fixtures/DefaultValueClass/Separate"].Operations.OfType<TableOperation>().Single();
        Assert.Equal("separator = ','", table.Rows[0][0]);
        Assert.Equal("limit = 42L", table.Rows[1][0]);
    }

    /// <summary>Validates breadcrumbs on a method-overload page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadPage_HasBreadcrumb()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var key = factory.Writers.Keys.Single(k => k.StartsWith("ApiMark.DotNet.Fixtures/GenericMethodClass/", StringComparison.Ordinal) && k.EndsWith("/Over", StringComparison.Ordinal));
        Assert.Equal(
            "[API Reference](../../api.md) › [ApiMark.DotNet.Fixtures](../../ApiMark.DotNet.Fixtures.md) › [GenericMethodClass](../GenericMethodClass.md)",
            FirstParagraph(factory, key));
    }

    /// <summary>Validates breadcrumbs on a case-twin member page that received the collision suffix.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CaseTwinMemberPage_HasBreadcrumb()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var key = "ApiMark.DotNet.Fixtures/CaseCollisionClass/name-2";
        Assert.Equal(
            "[API Reference](../../api.md) › [ApiMark.DotNet.Fixtures](../../ApiMark.DotNet.Fixtures.md) › [CaseCollisionClass](../CaseCollisionClass.md)",
            FirstParagraph(factory, key));
    }

    /// <summary>Validates breadcrumbs on a nested type's page and on a member page of the nested type.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NestedType_BreadcrumbsIncludeOuterType()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        Assert.Equal(
            "[API Reference](../../api.md) › [ApiMark.DotNet.Fixtures](../../ApiMark.DotNet.Fixtures.md) › [OuterClass](../OuterClass.md)",
            FirstParagraph(factory, "ApiMark.DotNet.Fixtures/OuterClass/Inner"));
        Assert.Equal(
            "[API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures](../../../ApiMark.DotNet.Fixtures.md) › [OuterClass](../../OuterClass.md) › [Inner](../Inner.md)",
            FirstParagraph(factory, "ApiMark.DotNet.Fixtures/OuterClass/Inner/InnerValue"));
    }

    /// <summary>Validates that generic method pages list the type parameters and constraints in the signature.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GenericMethod_SignatureHasTypeParametersAndConstraints()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var signature = factory.Writers["ApiMark.DotNet.Fixtures/GenericMethodClass/Map"].Operations.OfType<SignatureOperation>().First().Code;
        Assert.Contains("Map<TIn, TOut>(TIn value)", signature, StringComparison.Ordinal);
        Assert.Contains("where TIn : class, IDisposable", signature, StringComparison.Ordinal);
        Assert.Contains("where TOut : struct", signature, StringComparison.Ordinal);
    }

    /// <summary>Validates record and struct kind keywords on type pages.</summary>
    [Theory]
    [InlineData("RecordStructSample", "public record struct RecordStructSample")]
    [InlineData("ReadOnlyRecordStructSample", "public readonly record struct ReadOnlyRecordStructSample")]
    [InlineData("ReadOnlyStructSample", "public readonly struct ReadOnlyStructSample")]
    [InlineData("GenericRecordSample{1}", "public record GenericRecordSample<T>")]
    public void DotNetEmitterGradualDisclosure_Emit_RecordAndStructKinds_ShowKindKeywords(string typeName, string expectedPrefix)
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var signature = factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}"].Operations.OfType<SignatureOperation>().First().Code;
        Assert.StartsWith(expectedPrefix, signature, StringComparison.Ordinal);
    }

    /// <summary>Validates that <c>lang</c> attributes select the fence language of each example code block.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_LangExample_TagsEachCodeBlockWithItsLanguage()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var blocks = factory.Writers["ApiMark.DotNet.Fixtures/LangExampleClass/Configure"].Operations.OfType<CodeBlockOperation>().ToList();
        Assert.Equal(["xml", "powershell", "csharp", "csharp"], blocks.Select(b => b.Language).ToArray());
    }

    /// <summary>Validates that a <c>lang</c> code block nested in a paragraph is honored and prose is not fenced.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_LangExampleInPara_TagsCodeBlocksAndKeepsProseAsParagraphs()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var operations = factory.Writers["ApiMark.DotNet.Fixtures/LangParaExampleClass"].Operations;
        Assert.Equal(["xml", "powershell"], operations.OfType<CodeBlockOperation>().Select(b => b.Language).ToArray());
        Assert.Contains(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("Then run it from a shell.", StringComparison.Ordinal));
    }

    /// <summary>Validates that the cref-weakening exemption does not hide links: only the first paragraph of a member page is a breadcrumb.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_MemberPage_FirstParagraphIsBreadcrumb()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var paragraphs = factory.Writers["ApiMark.DotNet.Fixtures/CrefLinkingClass/ReferencesFilteredMember"].Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(" › ", paragraphs[0].Text, StringComparison.Ordinal);
    }

    /// <summary>Parses and emits the global-namespace fixture assembly.</summary>
    private static InMemoryMarkdownWriterFactory EmitGlobalFixture()
    {
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetGlobalFixtureDll(),
            XmlDocPath = FixturePaths.GetGlobalFixtureXmlDoc(),
            Visibility = ApiVisibility.Public,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Validates that emitting types declared without a namespace does not throw and writes the synthetic global-namespace page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_DoesNotThrowAndCreatesPages()
    {
        // Arrange / Act
        var factory = EmitGlobalFixture();

        // Assert
        Assert.True(factory.HasWriter("", "global-namespace"), "Expected the global-namespace page");
        Assert.True(factory.Writers.ContainsKey("global-namespace/GlobalNamespaceClass"), "Expected the global type page");
        var heading = factory.Writers["global-namespace"].Operations.OfType<HeadingOperation>().First();
        Assert.Equal(1, heading.Level);
        Assert.Equal("(global namespace)", heading.Text);
    }

    /// <summary>Validates that the api index lists the global namespace with its type count.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_ApiIndexListsGlobalNamespace()
    {
        // Arrange / Act
        var factory = EmitGlobalFixture();

        // Assert
        var table = factory.GetWriter("", "api").Operations.OfType<TableOperation>().First();
        var row = Assert.Single(table.Rows, r => r[0] == "[(global namespace)](global-namespace.md)");
        Assert.Equal("2", row[1]);
    }

    /// <summary>Validates that the global-namespace page links to the type pages it contains.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_NamespacePageLinksToTypePages()
    {
        // Arrange / Act
        var factory = EmitGlobalFixture();

        // Assert
        var tables = factory.Writers["global-namespace"].Operations.OfType<TableOperation>().ToList();
        Assert.Contains(tables, t => t.Rows.Any(r => r[0].Contains("(global-namespace/GlobalNamespaceClass.md)", StringComparison.Ordinal)));
    }

    /// <summary>Validates that type, member, and nested-type pages carry a breadcrumb to the global-namespace page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_BreadcrumbLinksToGlobalNamespacePage()
    {
        // Arrange / Act
        var factory = EmitGlobalFixture();

        // Assert
        string FirstParagraph(string key) => factory.Writers[key].Operations.OfType<ParagraphOperation>().First().Text;
        Assert.Equal("[API Reference](../api.md) › [(global namespace)](../global-namespace.md)", FirstParagraph("global-namespace/GlobalNamespaceClass"));
        Assert.Equal(
            "[API Reference](../../api.md) › [(global namespace)](../../global-namespace.md) › [GlobalNamespaceClass](../GlobalNamespaceClass.md)",
            FirstParagraph("global-namespace/GlobalNamespaceClass/Echo"));
        Assert.Equal(
            "[API Reference](../../api.md) › [(global namespace)](../../global-namespace.md) › [GlobalNamespaceClass](../GlobalNamespaceClass.md)",
            FirstParagraph("global-namespace/GlobalNamespaceClass/NestedGlobalClass"));
    }

    /// <summary>Validates that a cref to a global-namespace type resolves to a relative link to its page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_CrefResolvesToTypePage()
    {
        // Arrange / Act
        var factory = EmitGlobalFixture();

        // Assert: the consumer's property summary references GlobalNamespaceClass by cref
        var all = factory.Writers["global-namespace/GlobalNamespaceConsumer/Create"].Operations
            .OfType<ParagraphOperation>().Select(p => p.Text);
        Assert.Contains(all, t => t.Contains("(../GlobalNamespaceClass.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that a type used in another global type's signature is linked to its page.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_SignatureTypeLinksToTypePage()
    {
        // Arrange / Act
        var factory = EmitGlobalFixture();

        // Assert
        var tables = factory.Writers["global-namespace/GlobalNamespaceConsumer"].Operations.OfType<TableOperation>();
        Assert.Contains(tables, t => t.Rows.Any(r => r.Any(c => c.Contains("(GlobalNamespaceClass.md)", StringComparison.Ordinal))));
    }

    /// <summary>Validates that an assembly with no global types produces no global-namespace output.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_NoGlobalNamespaceTypes_NoGlobalNamespaceOutput()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("global-namespace", StringComparison.Ordinal));
        var api = factory.GetWriter("", "api").Operations.OfType<TableOperation>().First();
        Assert.DoesNotContain(api.Rows, r => r[0].Contains("(global namespace)", StringComparison.Ordinal));
    }

    /// <summary>Emits the fixture assembly in gradual-disclosure format at the requested visibility.</summary>
    /// <param name="visibility">The visibility tier.</param>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory EmitFixture(ApiVisibility visibility)
    {
        var options = BuildOptions();
        options.Visibility = visibility;
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Returns the overview row of a type page whose Member cell starts with the given link text prefix.</summary>
    /// <param name="factory">The factory holding the emitted pages.</param>
    /// <param name="typeName">The fixture type name (its page key is under the fixtures namespace).</param>
    /// <param name="linkTextPrefix">The text that the row's link label must start with.</param>
    /// <returns>The matching row cells.</returns>
    private static string[] FindOverviewRow(InMemoryMarkdownWriterFactory factory, string typeName, string linkTextPrefix) =>
        factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}"].Operations
            .OfType<TableOperation>()
            .SelectMany(t => t.Rows)
            .Single(r => r[0].StartsWith($"[{linkTextPrefix}", StringComparison.Ordinal));

    /// <summary>
    ///     Validates the exact overview row (link label with parameter names, nullability, defaults, tuples and
    ///     <c>params</c>) and return-type cell of methods in the nullable-signature and params fixtures.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="expectedMember">The exact expected Member cell.</param>
    /// <param name="expectedType">The exact expected Type cell.</param>
    [Theory]
    [InlineData("NullableSignatureMatrix", "Reconnect", "[Reconnect(MatrixPort? newSource, MatrixPort? newTarget)](NullableSignatureMatrix/Reconnect.md)", "void")]
    [InlineData("NullableSignatureMatrix", "AddAnnotation", "[AddAnnotation(string text, MatrixRect bounds, string? id = null)](NullableSignatureMatrix/AddAnnotation.md)", "void")]
    [InlineData("NullableSignatureMatrix", "TryRename", "[TryRename(MatrixNode node, string name, out string? error)](NullableSignatureMatrix/TryRename.md)", "bool")]
    [InlineData("NullableSignatureMatrix", "Collect", "[Collect(MatrixWire? wire, object? state, Dictionary\\<string, object?\\>? bag)](NullableSignatureMatrix/Collect.md)", "Func\\<[MatrixWire](MatrixWire.md), [MatrixStyle](MatrixStyle.md)?\\>[]")]
    [InlineData("NullableSignatureMatrix", "GetPair", "[GetPair(MatrixPort? port)](NullableSignatureMatrix/GetPair.md)", "(int Id, string? Name)")]
    [InlineData("NullableSignatureMatrix", "FindPair", "[FindPair(string? key)](NullableSignatureMatrix/FindPair.md)", "(int Id, string Name)?")]
    [InlineData("NullableSignatureMatrix", "Take", "[Take((int X, int Y) point, (string? A, string? B)? optional)](NullableSignatureMatrix/Take.md)", "void")]
    [InlineData("ParamsClass", "Sum", "[Sum(params int[] values)](ParamsClass/Sum.md)", "int")]
    [InlineData("ParamsClass", "Join", "[Join(string separator, params string?[] parts)](ParamsClass/Join.md)", "string")]
    [InlineData("ParamsClass", "Log", "[Log(string format, params object?[] args)](ParamsClass/Log.md)", "void")]
    public void DotNetEmitterGradualDisclosure_Emit_NullableMatrixAndParams_OverviewRowsMatchSignature(
        string typeName,
        string methodName,
        string expectedMember,
        string expectedType)
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var row = FindOverviewRow(factory, typeName, $"{methodName}(");
        Assert.Equal(expectedMember, row[0]);
        Assert.Equal(expectedType, row[1]);
    }

    /// <summary>
    ///     Validates that the overview rows and page headings of explicit implementations of an interface
    ///     with nullable type arguments show the annotations as declared, while the page names, built
    ///     from metadata names, stay without them.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="linkTextPrefix">The start of the row's link label.</param>
    /// <param name="expectedMember">The exact expected Member cell.</param>
    /// <param name="pageKey">The key of the member page the row links to.</param>
    /// <param name="expectedHeading">The exact expected H1 of that page.</param>
    [Theory]
    [InlineData(
        "NullableEquatable",
        "IEquatable",
        "[IEquatable\\<NullableEquatable?\\>.Equals(NullableEquatable? other)](NullableEquatable/IEquatable{NullableEquatable}.Equals.md)",
        "NullableEquatable/IEquatable{NullableEquatable}.Equals",
        "IEquatable\\<NullableEquatable?\\>.Equals(NullableEquatable?)")]
    [InlineData(
        "NullableEquatable",
        "IComparable",
        "[IComparable\\<NullableEquatable\\>.CompareTo(NullableEquatable? other)](NullableEquatable/IComparable{NullableEquatable}.CompareTo.md)",
        "NullableEquatable/IComparable{NullableEquatable}.CompareTo",
        "IComparable\\<NullableEquatable\\>.CompareTo(NullableEquatable?)")]
    [InlineData(
        "NullableListHost",
        "IReadOnlyList",
        "[IReadOnlyList\\<string?\\>.Item[int]](NullableListHost/IReadOnlyList{string}.Item.md)",
        "NullableListHost/IReadOnlyList{string}.Item",
        "IReadOnlyList\\<string?\\>.Item[int]")]
    [InlineData(
        "ObliviousEquatable",
        "IEquatable",
        "[IEquatable\\<ObliviousEquatable\\>.Equals(ObliviousEquatable other)](ObliviousEquatable/IEquatable{ObliviousEquatable}.Equals.md)",
        "ObliviousEquatable/IEquatable{ObliviousEquatable}.Equals",
        "IEquatable\\<ObliviousEquatable\\>.Equals(ObliviousEquatable)")]
    public void DotNetEmitterGradualDisclosure_Emit_ExplicitNullableInterfaceMembers_RowsAndHeadingsShowAnnotations(
        string typeName,
        string linkTextPrefix,
        string expectedMember,
        string pageKey,
        string expectedHeading)
    {
        // Arrange / Act
        var factory = EmitFixture(ApiVisibility.All);

        // Assert: the row shows the annotation, the page name does not, and the heading does
        var row = FindOverviewRow(factory, typeName, linkTextPrefix);
        Assert.Equal(expectedMember, row[0]);
        var heading = factory.Writers[$"ApiMark.DotNet.Fixtures/{pageKey}"].Operations.OfType<HeadingOperation>().First();
        Assert.Equal(expectedHeading, heading.Text);
    }

    /// <summary>
    ///     Validates that explicit interface implementations are listed among a type's other members by the
    ///     names their rows show (<c>IOrderLineInfo.LineNumber</c> between <c>First</c> and <c>Last</c>, the
    ///     non-generic <c>IEnumerable.GetEnumerator</c> before the generic one, and an explicit overload
    ///     group before <c>Zap</c>), not by their metadata names.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExplicitInterfaceMembers_OrderedByShownName()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert: the label of each row, up to its parameter list, in table order
        var tables = factory.Writers["ApiMark.DotNet.Fixtures/ExplicitOrderShapes"].Operations
            .OfType<TableOperation>()
            .Select(t => t.Rows.Select(r => Regex.Match(r[0], @"^\[([^(\]]*)").Groups[1].Value.TrimEnd()).ToList())
            .ToList();
        Assert.Contains(tables, names => names.SequenceEqual(["First", "IOrderLineInfo.LineNumber", "Last", "Next"]));
        Assert.Contains(tables, names => names.SequenceEqual(
            ["Add", "IEnumerable.GetEnumerator", @"IEnumerable\<int\>.GetEnumerator", "IOrderLineInfo.Seek", "Zap"]));
    }

    /// <summary>Validates the exact constructor row of the params fixture.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ParamsConstructor_OverviewRowShowsParams()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var row = FindOverviewRow(factory, "ParamsClass", "ParamsClass(");
        Assert.Equal("[ParamsClass(string name, params int[] values)](ParamsClass/ParamsClass.md)", row[0]);
    }

    /// <summary>
    ///     Validates the exact page heading (type-only form, with nullability, <c>params</c>, tuples) of
    ///     single-method member pages.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="methodName">The method name (and page name).</param>
    /// <param name="expectedHeading">The exact expected H1 text.</param>
    [Theory]
    [InlineData("NullableSignatureMatrix", "Reconnect", "Reconnect(MatrixPort?, MatrixPort?)")]
    [InlineData("NullableSignatureMatrix", "AddAnnotation", "AddAnnotation(string, MatrixRect, string?)")]
    [InlineData("NullableSignatureMatrix", "TryRename", "TryRename(MatrixNode, string, out string?)")]
    [InlineData("NullableSignatureMatrix", "Collect", "Collect(MatrixWire?, object?, Dictionary\\<string, object?\\>?)")]
    [InlineData("NullableSignatureMatrix", "Take", "Take((int X, int Y), (string? A, string? B)?)")]
    [InlineData("ParamsClass", "Sum", "Sum(params int[])")]
    [InlineData("ParamsClass", "Join", "Join(string, params string?[])")]
    public void DotNetEmitterGradualDisclosure_Emit_MethodPageHeading_ShowsNullabilityAndParams(
        string typeName,
        string methodName,
        string expectedHeading)
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var heading = factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}/{methodName}"].Operations.OfType<HeadingOperation>().First();
        Assert.Equal(1, heading.Level);
        Assert.Equal(expectedHeading, heading.Text);
    }

    /// <summary>
    ///     Consistency check: for every method of the nullable-signature and params fixtures, the parameter text in
    ///     the overview row equals the parameter text in the signature block.
    /// </summary>
    [Theory]
    [InlineData("NullableSignatureMatrix")]
    [InlineData("ParamsClass")]
    public void DotNetEmitterGradualDisclosure_Emit_MatrixTypes_RowParametersEqualSignatureParameters(string typeName)
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert
        var rows = factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}"].Operations
            .OfType<TableOperation>()
            .Where(t => t.Headers[0] == "Member")
            .SelectMany(t => t.Rows)
            .ToList();
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            var label = row[0].Substring(1, row[0].IndexOf("](", StringComparison.Ordinal) - 1)
                .Replace("\\<", "<", StringComparison.Ordinal).Replace("\\>", ">", StringComparison.Ordinal);
            var pageName = row[0].Substring(row[0].LastIndexOf('/') + 1).Replace(".md)", string.Empty, StringComparison.Ordinal);
            var name = label.Substring(0, label.IndexOf('('));
            var signature = factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}/{pageName}"].Operations.OfType<SignatureOperation>().First().Code;
            var signatureStart = signature.IndexOf($" {name}(", StringComparison.Ordinal) + name.Length + 2;
            var signatureParameters = signature.Substring(signatureStart, signature.LastIndexOf(')') - signatureStart);
            var rowParameters = label.Substring(name.Length + 1, label.Length - name.Length - 2);
            Assert.Equal(signatureParameters, rowParameters);
        }
    }

    /// <summary>Validates that no emitted text anywhere in the fixture output contains <c>void?</c>.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_AllFixtures_NeverRenderNullableVoid()
    {
        // Arrange / Act
        var factory = EmitFixture(ApiVisibility.All);

        // Assert
        var texts = factory.Writers.Values.SelectMany(w => w.Operations).SelectMany(op => op switch
        {
            SignatureOperation s => new[] { s.Code },
            HeadingOperation h => new[] { h.Text },
            ParagraphOperation p => new[] { p.Text },
            TableOperation t => t.Rows.SelectMany(r => r),
            _ => Array.Empty<string>(),
        });
        Assert.DoesNotContain(texts, text => text.Contains("void?", StringComparison.Ordinal));
    }

    /// <summary>Validates the exact signatures of members that have inheritance modifiers, at protected visibility.</summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="memberName">The member (and page) name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("ShapeBase", "Resize", "public virtual void Resize(int width, int height)")]
    [InlineData("ShapeBase", "OnResized", "protected virtual void OnResized()")]
    [InlineData("ShapeDerived", "Resize", "public sealed override void Resize(int width, int height)")]
    [InlineData("ShapeDerived", "OnResized", "protected override void OnResized()")]
    [InlineData("ShapeBase", "Name", "public abstract string Name { get; }")]
    public void DotNetEmitterGradualDisclosure_Emit_InheritanceShapes_PagesShowModifiers(string typeName, string memberName, string expected)
    {
        // Arrange / Act
        var factory = EmitFixture(ApiVisibility.PublicAndProtected);

        // Assert
        var signature = factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}/{memberName}"].Operations.OfType<SignatureOperation>().First().Code;
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that non-public members carry an accessibility marker in overview rows while public members do not.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ProtectedMember_OverviewRowHasProtectedMarker()
    {
        // Arrange / Act
        var factory = EmitFixture(ApiVisibility.PublicAndProtected);

        // Assert
        var protectedRow = FindOverviewRow(factory, "ShapeDerived", "protected OnResized(");
        Assert.Equal("[protected OnResized()](ShapeDerived/OnResized.md)", protectedRow[0]);
        var publicRow = FindOverviewRow(factory, "ShapeDerived", "Resize(");
        Assert.Equal("[Resize(int width, int height)](ShapeDerived/Resize.md)", publicRow[0]);
    }

    /// <summary>Validates that the accessor shapes page hides non-visible setters at each visibility tier.</summary>
    /// <param name="visibility">The visibility tier.</param>
    /// <param name="memberName">The property (and page) name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData(ApiVisibility.Public, "PrivateSet", "public int PrivateSet { get; }")]
    [InlineData(ApiVisibility.Public, "InternalSet", "public int InternalSet { get; }")]
    [InlineData(ApiVisibility.Public, "ProtectedSet", "public int ProtectedSet { get; }")]
    [InlineData(ApiVisibility.PublicAndProtected, "ProtectedSet", "public int ProtectedSet { get; protected set; }")]
    [InlineData(ApiVisibility.All, "PrivateSet", "public int PrivateSet { get; private set; }")]
    public void DotNetEmitterGradualDisclosure_Emit_AccessorShapes_PageSignatureHonorsVisibility(
        ApiVisibility visibility,
        string memberName,
        string expected)
    {
        // Arrange / Act
        var factory = EmitFixture(visibility);

        // Assert
        var signature = factory.Writers[$"ApiMark.DotNet.Fixtures/AccessorShapes/{memberName}"].Operations.OfType<SignatureOperation>().First().Code;
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that a configured title replaces the default index page heading text.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_CustomTitle_IndexUsesTitle()
    {
        // Arrange: a custom title
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig { Title = "Fixture Reference" }, new InMemoryContext());

        // Assert: the index page heading is the custom title at H1
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(new HeadingOperation(1, "Fixture Reference"), headings[0]);
    }

    /// <summary>
    ///     Validates that the gradual-disclosure emitter completes every page it opens, so that each
    ///     page is published: a page writer left without <see cref="IMarkdownWriter.Complete"/> is
    ///     discarded by the file-backed writer.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_FixtureAssembly_CompletesEveryPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: many pages were written, and every one of them was completed
        Assert.True(factory.Writers.Count > 10, "The fixture must produce many pages.");
        Assert.All(factory.Writers, pair => Assert.True(pair.Value.IsCompleted, $"Page '{pair.Key}' was not completed."));
    }

    /// <summary>
    ///     Validates that the C# 14 compound-assignment and instance increment operators, whose headings
    ///     differ only in their symbol, get distinct anchors that name the operator.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildOperatorAnchors_CompoundAssignmentPairs_AnchorsDiffer()
    {
        // Arrange: instance operator +=(int), *=(int), and ++() on a synthetic type
        using var module = ModuleDefinition.CreateModule("AnchorProbe", ModuleKind.Dll);
        var type = new TypeDefinition("Ns", "Acc", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(type);
        var plusAssign = AddOperator(type, "op_AdditionAssignment", isStatic: false, module.TypeSystem.Int32);
        var multiplyAssign = AddOperator(type, "op_MultiplicationAssignment", isStatic: false, module.TypeSystem.Int32);
        var incrementAssign = AddOperator(type, "op_IncrementAssignment", isStatic: false);

        // Act
        var anchors = DotNetEmitterGradualDisclosure.BuildOperatorAnchors([plusAssign, multiplyAssign, incrementAssign]);

        // Assert
        Assert.Equal("operator-plus-assign-int", anchors[plusAssign]);
        Assert.Equal("operator-multiply-assign-int", anchors[multiplyAssign]);
        Assert.Equal("operator-increment-assign", anchors[incrementAssign]);
    }

    /// <summary>
    ///     Validates that operators whose anchor text coincides (parameter types that differ only in
    ///     punctuation) are numbered <c>-1</c>, <c>-2</c> in page order, as GitHub numbers repeated
    ///     heading ids, so every anchor of a page is unique.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildOperatorAnchors_RepeatedAnchor_AppendsCounter()
    {
        // Arrange: operator +(S, int), +(S, int[]), and +(S, int[,]) on a synthetic type
        using var module = ModuleDefinition.CreateModule("AnchorProbe", ModuleKind.Dll);
        var type = new TypeDefinition("Ns", "S", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(type);
        var scalar = AddOperator(type, "op_Addition", isStatic: true, type, module.TypeSystem.Int32);
        var vector = AddOperator(type, "op_Addition", isStatic: true, type, new ArrayType(module.TypeSystem.Int32));
        var matrix = AddOperator(type, "op_Addition", isStatic: true, type, new ArrayType(module.TypeSystem.Int32, 2));

        // Act
        var anchors = DotNetEmitterGradualDisclosure.BuildOperatorAnchors([scalar, vector, matrix]);

        // Assert
        Assert.Equal("operator-plus-s-int", anchors[scalar]);
        Assert.Equal("operator-plus-s-int-1", anchors[vector]);
        Assert.Equal("operator-plus-s-int-2", anchors[matrix]);
    }

    /// <summary>
    ///     Validates that an operator's explicit anchor whose base id equals the heading id of another
    ///     operator on the page is numbered past that heading, because a renderer gives the heading its
    ///     id regardless of explicit anchors: the anchor of <c>operator -(S)</c>, base
    ///     <c>operator-negate-s</c>, would otherwise repeat the id of the heading
    ///     <c>operator +(Negate, S)</c>.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildOperatorAnchors_AnchorEqualsAnotherHeadingSlug_NumberedPastHeading()
    {
        // Arrange: operator +(Negate, S) and operator -(S), in page order, on a synthetic type
        using var module = ModuleDefinition.CreateModule("AnchorProbe", ModuleKind.Dll);
        var type = new TypeDefinition("Ns", "S", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        var negate = new TypeDefinition("Ns", "Negate", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(type);
        module.Types.Add(negate);
        var plus = AddOperator(type, "op_Addition", isStatic: true, negate, type);
        var minus = AddOperator(type, "op_UnaryNegation", isStatic: true, type);

        // Act
        var anchors = DotNetEmitterGradualDisclosure.BuildOperatorAnchors([plus, minus]);

        // Assert: the heading "operator +(Negate, S)" keeps operator-negate-s, so the anchor of - is numbered
        Assert.Equal("operator-negate-s", PageAnchorAllocator.Slug(DotNetEmitter.EscapeMarkdownHeading(DotNetEmitter.BuildMethodDisplayName(plus))));
        Assert.Equal("operator-plus-negate-s", anchors[plus]);
        Assert.Equal("operator-negate-s-1", anchors[minus]);
    }

    /// <summary>
    ///     Validates that overload sections whose headings share a slug are numbered as GitHub numbers
    ///     repeated heading ids, counting the page's H1 first: a parameterless overload, whose heading
    ///     slug equals the H1's, gets <c>-1</c>, and overloads whose parameter types differ only in
    ///     punctuation (<c>int</c>, <c>int[]</c>, <c>int?</c>) get <c>-1</c>, <c>-2</c> in page order,
    ///     while an overload that collides with nothing keeps its plain heading slug.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildOverloadAnchors_CollidingHeadings_NumberedLikeGitHub()
    {
        // Arrange: Reset(), Reset(int), Reset(int[]), Reset(int?), and Reset(string) on a synthetic type
        using var module = ModuleDefinition.CreateModule("AnchorProbe", ModuleKind.Dll);
        var type = new TypeDefinition("Ns", "S", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(type);
        var nullableInt = new GenericInstanceType(module.ImportReference(typeof(Nullable<>)));
        nullableInt.GenericArguments.Add(module.TypeSystem.Int32);
        var none = AddMethod(type, "Reset");
        var scalar = AddMethod(type, "Reset", module.TypeSystem.Int32);
        var vector = AddMethod(type, "Reset", new ArrayType(module.TypeSystem.Int32));
        var nullable = AddMethod(type, "Reset", nullableInt);
        var text = AddMethod(type, "Reset", module.TypeSystem.String);

        // Act
        var anchors = DotNetEmitterGradualDisclosure.BuildOverloadAnchors([none, scalar, vector, nullable, text]);

        // Assert
        Assert.Equal("reset-1", anchors[none]);
        Assert.Equal("resetint", anchors[scalar]);
        Assert.Equal("resetint-1", anchors[vector]);
        Assert.Equal("resetint-2", anchors[nullable]);
        Assert.Equal("resetstring", anchors[text]);
    }

    /// <summary>
    ///     Validates that heading syntax and XML-escaped HTML in the doc prose of an overload page render
    ///     as text: no paragraph line or table cell opens an ATX heading, underlines a text line, or
    ///     holds a raw HTML heading tag, so the page's only headings are the ones the emitter writes,
    ///     and the ids of the overload headings equal the anchors computed before the page is written.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_OverloadProseWithHeadingLines_PageHasOnlyComputedHeadings()
    {
        // Arrange: the fixture's overload group, whose remarks and parameter text hold heading syntax
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.DocProse.DocProseShapes");
        var overloads = type.Methods.Where(m => m.Name == "Process").OrderBy(m => m.Parameters.Count).ToList();
        var computed = DotNetEmitterGradualDisclosure.BuildOverloadAnchors(overloads);

        // Act
        var page = EmitFixture().Writers["ApiMark.DotNet.Fixtures/DocProse/DocProseShapes/Process"].Operations;

        // Assert: no prose line or cell is a heading line, an underline below text, or an HTML heading
        var atxHeading = new Regex(@"^ {0,3}(>\s?)*([-+*]\s+|\d+[.)]\s+)*#{1,6}(\s|$)");
        var underline = new Regex(@"^ {0,3}(=+|-+)[ \t]*$");
        var htmlHeading = new Regex(@"(?<!\\)<h[1-6]", RegexOptions.IgnoreCase);
        var blocks = page.OfType<ParagraphOperation>().Select(p => p.Text)
            .Concat(page.OfType<TableOperation>().SelectMany(t => t.Rows.SelectMany(r => r)))
            .ToList();
        foreach (var lines in blocks.Select(b => b.Split('\n')))
        {
            for (var i = 0; i < lines.Length; i++)
            {
                Assert.False(atxHeading.IsMatch(lines[i]), $"Prose line is a heading: {lines[i]}");
                Assert.False(i > 0 && lines[i - 1].Trim().Length > 0 && underline.IsMatch(lines[i]), $"Prose line underlines text: {lines[i]}");
                Assert.False(htmlHeading.IsMatch(lines[i]), $"Prose line holds an HTML heading: {lines[i]}");
            }
        }

        // Assert: the words are kept, escaped
        var prose = string.Join("\n", blocks);
        Assert.Contains("\\# Usage\nCall it once.\n\\## Process\nTitle\n\\---", prose, StringComparison.Ordinal);
        Assert.Contains(@"\<h2\>Raw\</h2\> returns a List\<T\> and writes \&amp;.", prose, StringComparison.Ordinal);
        Assert.Contains("Steps\n\\===\n\\# Done", prose, StringComparison.Ordinal);
        Assert.Contains(@"\## The value to process.", prose, StringComparison.Ordinal);

        // Assert: the ids of the page's headings, numbered in page order, include every computed anchor
        var allocator = new PageAnchorAllocator();
        var ids = page.OfType<HeadingOperation>().Select(h => allocator.AddHeading(h.Text)).ToList();
        Assert.All(overloads, o => Assert.Contains(computed[o], ids));
    }

    /// <summary>
    ///     Validates that a partial type documented on two of its parts shows both parts' summaries and
    ///     remarks on its type page as separate paragraphs in declaration order, and both summaries,
    ///     joined on one line, in its namespace page row.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_PartialTypeSummaries_ShowEveryPart()
    {
        // Arrange / Act
        var factory = EmitFixture();

        // Assert: the type page's paragraphs after the breadcrumb hold every part's text in order
        var paragraphs = factory.Writers["ApiMark.DotNet.Fixtures/RepeatedDocs/RepeatedDocPartial"].Operations
            .OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("The first part's summary.\n\nThe second part's summary.", paragraphs);
        Assert.Contains("The first part's remarks.\n\nThe second part's remarks.", paragraphs);

        // Assert: the namespace page row joins the summaries on one line
        var row = factory.Writers["ApiMark.DotNet.Fixtures/RepeatedDocs"].Operations.OfType<TableOperation>()
            .SelectMany(t => t.Rows).Single(r => r[0].Contains("RepeatedDocPartial", StringComparison.Ordinal));
        Assert.Equal("The first part's summary. The second part's summary.", row[^1]);
    }

    /// <summary>
    ///     Validates that the overload anchors of names holding C# identifier characters outside ASCII (a
    ///     letter number, connector punctuation, a capital I with dot above, and a combining mark) are
    ///     the ids github-slugger gives the overload headings: the characters are kept (lower-cased),
    ///     not dropped, so a parameterless overload is numbered after its page heading.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildOverloadAnchors_NonAsciiIdentifierCharacters_MatchGitHubIds()
    {
        // Arrange: each overload group of the fixture in page order (parameterless overload first)
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.Anchors.AnchorSlugShapes");
        List<MethodDefinition> Group(string name) =>
            type.Methods.Where(m => m.Name == name).OrderBy(m => m.Parameters.Count).ToList();
        List<string> Anchors(List<MethodDefinition> group)
        {
            var anchors = DotNetEmitterGradualDisclosure.BuildOverloadAnchors(group);
            return group.Select(m => anchors[m]).ToList();
        }

        // Act
        var twelve = Anchors(Group("\u216B"));
        var undertie = Anchors(Group("x\u203Fy"));
        var dottedI = Anchors(Group("\u0130x"));
        var acute = Anchors(Group("Cafe\u0301"));

        // Assert: Roman numeral twelve lower-cased, the undertie and the combining acute kept, and the
        // dotted capital I lower-cased to i and a combining dot above, as github-slugger does
        Assert.Equal(["\u217B-1", "\u217Bint"], twelve);
        Assert.Equal(["x\u203Fy-1", "x\u203Fyint"], undertie);
        Assert.Equal(["i\u0307x-1", "i\u0307xint"], dottedI);
        Assert.Equal(["cafe\u0301-1", "cafe\u0301int"], acute);
    }

    /// <summary>Adds a public instance method returning <c>void</c> with the given parameter types to a synthetic type.</summary>
    /// <param name="type">The declaring type.</param>
    /// <param name="name">The method name.</param>
    /// <param name="parameterTypes">The parameter types.</param>
    /// <returns>The added method.</returns>
    private static MethodDefinition AddMethod(TypeDefinition type, string name, params TypeReference[] parameterTypes)
    {
        var method = new MethodDefinition(name, MethodAttributes.Public | MethodAttributes.HideBySig, type.Module.TypeSystem.Void);
        foreach (var (parameterType, index) in parameterTypes.Select((t, i) => (t, i)))
        {
            method.Parameters.Add(new ParameterDefinition($"p{index}", ParameterAttributes.None, parameterType));
        }

        type.Methods.Add(method);
        return method;
    }

    /// <summary>Adds a special-name operator method with the given parameter types to a synthetic type.</summary>
    /// <param name="type">The declaring type.</param>
    /// <param name="name">The IL operator name.</param>
    /// <param name="isStatic">Whether the operator is static (C# 14 compound-assignment operators are not).</param>
    /// <param name="parameterTypes">The parameter types.</param>
    /// <returns>The added method.</returns>
    private static MethodDefinition AddOperator(TypeDefinition type, string name, bool isStatic, params TypeReference[] parameterTypes)
    {
        var attributes = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig | (isStatic ? MethodAttributes.Static : 0);
        var method = new MethodDefinition(name, attributes, isStatic ? type : type.Module.TypeSystem.Void);
        foreach (var (parameterType, index) in parameterTypes.Select((t, i) => (t, i)))
        {
            method.Parameters.Add(new ParameterDefinition($"p{index}", ParameterAttributes.None, parameterType));
        }

        type.Methods.Add(method);
        return method;
    }
}
