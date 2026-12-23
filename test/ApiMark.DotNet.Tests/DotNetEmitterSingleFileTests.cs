// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="DotNetEmitterSingleFile"/>.</summary>
public class DotNetEmitterSingleFileTests
{
    /// <summary>Builds DotNetGeneratorOptions pointing at the fixture assembly.</summary>
    private static DotNetGeneratorOptions BuildOptions() => new()
    {
        AssemblyPath = FixturePaths.GetFixtureDll(),
        XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
        Visibility = ApiVisibility.Public,
    };

    /// <summary>Validates that the single-file emitter creates exactly one writer.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ValidModel_CreatesExactlyOneWriter()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.Single(factory.Writers);
    }

    /// <summary>Validates that the single-file emitter creates the api writer only.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ValidModel_CreatesApiFileOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"), "Expected api writer to be created");
    }

    /// <summary>Validates that the api file contains an assembly-level heading.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ValidModel_ApiFileContainsAssemblyHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("Fixtures", StringComparison.Ordinal));
    }

    /// <summary>Validates that the api file contains a namespace-level heading.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ValidModel_ApiFileContainsNamespaceHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a heading containing the fixture namespace name exists
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("ApiMark.DotNet.Fixtures", StringComparison.Ordinal));
    }

    /// <summary>Validates that the api file contains a type-level heading for SampleClass.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ValidModel_ApiFileContainsTypeHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a heading for SampleClass exists
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("SampleClass", StringComparison.Ordinal));
    }

    /// <summary>Validates that all heading levels are offset by HeadingDepth when it is set to a non-default value.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NonDefaultHeadingDepth_OffsetsHeadings()
    {
        // Arrange: HeadingDepth = 2 means assembly → H2, namespace → H3, type → H4
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 2 };

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: check heading levels by Level property
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();

        // Assembly heading must be H2
        Assert.Contains(headings, h => h.Text.Contains("Fixtures", StringComparison.Ordinal) && h.Level == 2);

        // Namespace heading must be H3
        Assert.Contains(headings, h => h.Text.Contains("ApiMark.DotNet.Fixtures", StringComparison.Ordinal) && h.Level == 3);

        // Type heading must be H4
        Assert.Contains(headings, h => h.Text.Contains("SampleClass", StringComparison.Ordinal) && h.Level == 4);
    }

    /// <summary>Validates that an AssemblyDescriptionAttribute value is emitted as a paragraph after the assembly-level heading.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_AssemblyWithDescription_EmitsDescriptionParagraph()
    {
        // Arrange: the fixture assembly carries a Description property in its csproj
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a paragraph containing the assembly description appears in the output
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("fixture", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that an explicitly-supplied <see cref="DotNetGeneratorOptions.LibraryDescription"/>
    ///     takes precedence over the assembly's compiled AssemblyDescriptionAttribute.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_LibraryDescriptionSupplied_OverridesAssemblyDescription()
    {
        // Arrange: the fixture assembly carries a Description property in its csproj, but an
        // explicit LibraryDescription option should win
        var options = BuildOptions();
        options.LibraryDescription = "TEST OVERRIDE";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the overriding paragraph is emitted instead of the compiled attribute value
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("TEST OVERRIDE", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Text.Contains("Test fixture assemblies", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a whitespace-only <see cref="DotNetGeneratorOptions.LibraryDescription"/>
    ///     is treated as "not supplied" and falls back to the compiled AssemblyDescriptionAttribute,
    ///     matching the documented <c>string.IsNullOrWhiteSpace</c> fallback condition.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_LibraryDescriptionWhitespace_FallsBackToAssemblyDescription()
    {
        // Arrange: a whitespace-only LibraryDescription must not be treated as supplied
        var options = BuildOptions();
        options.LibraryDescription = "   ";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the compiled attribute value is emitted instead of the whitespace option
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("fixture", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that the headings of a Markdown landing text start at the namespace level, below
    ///     the title, with their relative levels kept.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_LandingTextWithHeadings_AtNamespaceLevel()
    {
        // Arrange: a landing text starting at #, at depth 2 (title H2, namespaces H3)
        var options = BuildOptions();
        options.LibraryDescription = "# Widgets\n\nIntro.\n\n## Usage";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 2 };

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: the title, then the text's # at H3 and ## at H4, then the first namespace at H3
        var operations = factory.GetWriter("", "api").Operations;
        var title = operations.OfType<HeadingOperation>().First();
        Assert.Equal(2, title.Level);
        var titleIndex = operations.ToList().IndexOf(title);
        Assert.Equal(new HeadingOperation(3, "Widgets"), operations[titleIndex + 1]);
        Assert.Equal(new ParagraphOperation("Intro."), operations[titleIndex + 2]);
        Assert.Equal(new HeadingOperation(4, "Usage"), operations[titleIndex + 3]);
        var namespaceHeading = Assert.IsType<HeadingOperation>(operations[titleIndex + 4]);
        Assert.Equal(3, namespaceHeading.Level);
        Assert.Contains("ApiMark.DotNet.Fixtures", namespaceHeading.Text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that with compact members a landing-text heading whose id equals a member entry's
    ///     id is seen by the page's anchor allocator, so the entry is numbered past it and every id on
    ///     the page stays unique.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_CompactMembersLandingHeadingCollidesWithEntry_AnchorsUnique()
    {
        // Arrange: find the first member entry and its id on a page without a landing text
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };
        var baselineFactory = new InMemoryMarkdownWriterFactory();
        var baselineEmitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        new DotNetEmitterSingleFile(baselineEmitter, baselineEmitter.Model).Emit(baselineFactory, config, new InMemoryContext());
        var entry = baselineFactory.GetWriter("", "api").Operations.OfType<ParagraphOperation>()
            .Select(p => Regex.Match(p.Text, "^<a id=\"([^\"]+)\"></a>\\*\\*(.+)\\*\\*$"))
            .First(m => m.Success);
        var entryId = entry.Groups[1].Value;
        var entryText = entry.Groups[2].Value;

        // Arrange: a landing text whose heading has the same text, so the same id
        var options = BuildOptions();
        options.LibraryDescription = $"# {entryText}\n\nIntro.";
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: the landing heading is a heading, and no entry anchor takes its id any more
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(2, entryText), operations);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.StartsWith($"<a id=\"{entryId}\">", StringComparison.Ordinal));
        Assert.Contains(operations.OfType<ParagraphOperation>(), p => p.Text.StartsWith($"<a id=\"{entryId}-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a namespace doc file is written right after its namespace heading with its
    ///     shallowest heading at the type level (depth+2) and its other headings kept relative to it.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NamespaceFileWithHeadings_AtTypeLevel()
    {
        // Arrange: depth 1 (title H1, namespaces H2, types H3)
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string>
        {
            ["ApiMark.DotNet.Fixtures.Inner"] = "## Overview\n\nInner text.\n\n### Details\n\nMore.",
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: ## → ###, ### → ####, directly after the namespace's own H2
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var namespaceIndex = operations.FindIndex(o => o is HeadingOperation { Level: 2 } h &&
            h.Text.EndsWith("ApiMark.DotNet.Fixtures.Inner", StringComparison.Ordinal));
        Assert.True(namespaceIndex > 0);
        MarkdownOperation[] text =
        [
            new HeadingOperation(3, "Overview"),
            new ParagraphOperation("Inner text."),
            new HeadingOperation(4, "Details"),
            new ParagraphOperation("More."),
        ];
        Assert.Equal(text, operations.Skip(namespaceIndex + 1).Take(text.Length));
    }

    /// <summary>
    ///     Validates that with compact members a namespace-text heading whose id equals a member entry's
    ///     id is seen by the page's anchor allocator, so the entry is numbered past it.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_CompactMembersNamespaceHeadingCollidesWithEntry_AnchorsUnique()
    {
        // Arrange: find the first member entry and its id on a page without namespace text
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };
        var baselineFactory = new InMemoryMarkdownWriterFactory();
        var baselineEmitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        new DotNetEmitterSingleFile(baselineEmitter, baselineEmitter.Model).Emit(baselineFactory, config, new InMemoryContext());
        var entry = baselineFactory.GetWriter("", "api").Operations.OfType<ParagraphOperation>()
            .Select(p => Regex.Match(p.Text, "^<a id=\"([^\"]+)\"></a>\\*\\*(.+)\\*\\*$"))
            .First(m => m.Success);
        var entryId = entry.Groups[1].Value;
        var entryText = entry.Groups[2].Value;

        // Arrange: a namespace text whose heading has the same text, so the same id
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string> { ["ApiMark.DotNet.Fixtures.Inner"] = $"# {entryText}\n\nIntro." };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: the namespace heading is a type-level heading, and the entry is numbered past it
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, entryText), operations);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.StartsWith($"<a id=\"{entryId}\">", StringComparison.Ordinal));
        Assert.Contains(operations.OfType<ParagraphOperation>(), p => p.Text.StartsWith($"<a id=\"{entryId}-", StringComparison.Ordinal));
    }

    /// <summary>Validates that the NamespaceDoc XML summary is emitted as a paragraph following the namespace heading.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NamespaceWithDoc_EmitsNamespaceSummary()
    {
        // Arrange: the fixture namespace has an internal static NamespaceDoc class with a summary
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a paragraph containing part of the NamespaceDoc summary appears in the output
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("testing the ApiMark", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Validates that the NamespaceDoc XML remarks are emitted as a paragraph following the namespace summary.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NamespaceWithDoc_EmitsNamespaceRemarks()
    {
        // Arrange: the fixture namespace NamespaceDoc carrier declares <remarks>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a paragraph containing the NamespaceDoc remarks appears in the output
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("Namespace-level remarks for verification", StringComparison.Ordinal));
    }

    /// <summary>Validates that the NamespaceDoc XML example is emitted as a code block in single-file output.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NamespaceWithDoc_EmitsNamespaceExampleCodeBlock()
    {
        // Arrange: the fixture namespace NamespaceDoc carrier declares <example><code>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the NamespaceDoc example code appears as a code block
        var apiWriter = factory.GetWriter("", "api");
        var codeBlocks = apiWriter.Operations.OfType<CodeBlockOperation>().ToList();
        Assert.Contains(codeBlocks, c => c.Code.Contains("var x = 1", StringComparison.Ordinal));
    }

    /// <summary>Validates that a type's <c>&lt;remarks&gt;</c> table list is rendered as a Markdown table in single-file output.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_TypeWithListRemarks_RendersTableInMarkdown()
    {
        // Arrange: TableListDocClass declares a <list type="table"> in its <remarks>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a paragraph containing the rendered Markdown table appears in the output
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(
            paragraphs,
            p => p.Text.Contains("| Format | Behavior |", StringComparison.Ordinal) &&
                 p.Text.Contains("| --- | --- |", StringComparison.Ordinal) &&
                 p.Text.Contains("Writes all output to a single `api.md` file.", StringComparison.Ordinal));
    }

    /// <summary>Validates that a compact bullet list paragraph appears before per-member heading sections within a type section.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_TypeWithMembers_EmitsBulletListBeforeMemberHeadings()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a ParagraphOperation whose text starts with "- **" (the bullet list) appears before
        // a HeadingOperation at depth+3 level that represents a member heading for SampleClass
        var apiWriter = factory.GetWriter("", "api");
        var ops = apiWriter.Operations.ToList();

        // Find the SampleClass heading index
        var sampleClassHeadingIdx = ops
            .Select((op, i) => (op, i))
            .First(x => x.op is HeadingOperation h && h.Text.Contains("SampleClass", StringComparison.Ordinal))
            .i;

        // Find the bullet list paragraph after SampleClass heading
        var bulletParagraphIdx = ops
            .Select((op, i) => (op, i))
            .FirstOrDefault(x => x.i > sampleClassHeadingIdx && x.op is ParagraphOperation p && p.Text.StartsWith("- **", StringComparison.Ordinal))
            .i;

        // Find the first H4 member heading after SampleClass heading (depth=1 → members at H4)
        var firstMemberHeadingIdx = ops
            .Select((op, i) => (op, i))
            .FirstOrDefault(x => x.i > sampleClassHeadingIdx && x.op is HeadingOperation h && h.Level == 4)
            .i;

        Assert.True(bulletParagraphIdx > 0, "A bullet-list paragraph must be present in the SampleClass section.");
        Assert.True(firstMemberHeadingIdx > 0, "A member-level heading must be present in the SampleClass section.");
        Assert.True(bulletParagraphIdx < firstMemberHeadingIdx, "The bullet-list paragraph must appear before the first member heading.");
    }

    /// <summary>Validates that constructor members appear before other members in single-file output.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_TypeWithConstructorAndMethods_ConstructorAppearsFirst()
    {
        // Arrange: OuterClass has both a constructor and a property; constructor must appear first
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: within the OuterClass section, find all H4 member headings and confirm the
        // constructor heading (".ctor" / "OuterClass") appears before the property heading ("Value")
        var apiWriter = factory.GetWriter("", "api");
        var ops = apiWriter.Operations.ToList();

        var outerClassIdx = ops
            .Select((op, i) => (op, i))
            .First(x => x.op is HeadingOperation h && h.Text == "OuterClass")
            .i;

        // Find H4 headings after OuterClass that mention constructor-related text and property text
        var h4HeadingsAfterOuter = ops
            .Select((op, i) => (op, i))
            .Where(x => x.i > outerClassIdx && x.op is HeadingOperation h && h.Level == 4)
            .Select(x => (idx: x.i, text: ((HeadingOperation)x.op).Text))
            .ToList();

        var ctorIdx = h4HeadingsAfterOuter.FirstOrDefault(x => x.text.Contains("OuterClass(", StringComparison.Ordinal) || x.text == "OuterClass()").idx;
        var valueIdx = h4HeadingsAfterOuter.FirstOrDefault(x => x.text == "Value").idx;

        Assert.True(ctorIdx > 0, "A constructor heading must be present in the OuterClass section.");
        Assert.True(valueIdx > 0, "A Value property heading must be present in the OuterClass section.");
        Assert.True(ctorIdx < valueIdx, "The constructor heading must appear before the Value property heading.");
    }

    /// <summary>Validates that delegate types do not emit compiler-generated member sections.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_DelegateType_NoMemberSectionsEmitted()
    {
        // Arrange: ServiceEvent is a public delegate in the fixture assembly
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: no heading containing "Invoke", "BeginInvoke", or "EndInvoke" appears after ServiceEvent
        var apiWriter = factory.GetWriter("", "api");
        var ops = apiWriter.Operations.ToList();

        var serviceEventIdx = ops
            .Select((op, i) => (op, i))
            .First(x => x.op is HeadingOperation h && h.Text.Contains("ServiceEvent", StringComparison.Ordinal))
            .i;

        // Find the next type-level heading after ServiceEvent to bound our search
        var nextTypeHeadingIdx = ops
            .Select((op, i) => (op, i))
            .FirstOrDefault(x => x.i > serviceEventIdx && x.op is HeadingOperation h && h.Level == 3)
            .i;

        var upperBound = nextTypeHeadingIdx > serviceEventIdx ? nextTypeHeadingIdx : ops.Count;

        var hasCompilerMember = ops
            .Skip(serviceEventIdx + 1)
            .Take(upperBound - serviceEventIdx - 1)
            .Any(op => op is HeadingOperation h &&
                       (h.Text.Contains("Invoke", StringComparison.Ordinal)));

        Assert.False(hasCompilerMember, "Delegate compiler-generated members (Invoke, BeginInvoke, EndInvoke) must not be emitted.");
    }

    /// <summary>Validates that nested types have a parent-context notice paragraph indicating their containing type.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NestedType_EmitsParentNotice()
    {
        // Arrange: OuterClass.Inner is a nested type — it must carry a "Nested type of `OuterClass`." notice
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: a ParagraphOperation containing "Nested type of" and "OuterClass" appears in the output
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p =>
            p.Text.Contains("Nested type of", StringComparison.Ordinal) &&
            p.Text.Contains("OuterClass", StringComparison.Ordinal));
    }

    /// <summary>Validates that parameter type cells in single-file output are plain text, not Markdown links.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_MethodWithParameter_TypeCellIsPlainText()
    {
        // Arrange: SampleClass.GetGreeting(string name) — the Type cell must be "string" not a Markdown link
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: find the parameter table for GetGreeting and verify the Type cell does not contain a Markdown link
        var apiWriter = factory.GetWriter("", "api");
        var tables = apiWriter.Operations.OfType<TableOperation>().ToList();

        // Find a parameter table (headers: Parameter, Type, Description) whose first row Type cell is "string"
        var paramTable = tables.FirstOrDefault(t =>
            t.Headers.Length == 3 &&
            t.Headers[0] == "Parameter" &&
            t.Headers[1] == "Type" &&
            t.Rows.Any(r => r[0] == "name" && r[1] == "string"));

        Assert.NotNull(paramTable);
        var nameRow = paramTable.Rows.First(r => r[0] == "name");
        Assert.Equal("string", nameRow[1]);
        Assert.DoesNotContain("[", nameRow[1], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a type's <c>&lt;summary&gt;</c> numbered list is rendered as real
    ///     multi-line ordered Markdown items in single-file output (Issue 2: the single-file
    ///     emitter's type sections also switched from the single-line GetSummary to the
    ///     multi-line GetSummaryMarkdown).
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_TypeWithListSummary_RendersNumberedListInMarkdown()
    {
        // Arrange: SummaryNumberListDocClass declares a <list type="number"> in its <summary>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the single api.md writer renders the summary's list as real ordered Markdown
        // items, with the trailing prose rendered as its own paragraph
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("1. First summary numbered item.", StringComparison.Ordinal) &&
                 p.Contains("1. Third summary numbered item.", StringComparison.Ordinal));
        Assert.Contains(paragraphs, p => p.Contains("Trailing summary prose after the list.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a member's <c>&lt;summary&gt;</c> numbered list is rendered as real
    ///     multi-line ordered Markdown items in single-file output, mirroring the type-level
    ///     coverage above (Issue 2: the single-file emitter's member sections also switched
    ///     from the single-line GetSummary to the multi-line GetSummaryMarkdown).
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_MemberWithListSummary_RendersNumberedListInMarkdown()
    {
        // Arrange: SummaryNumberListDocClass.DoNumberedWork declares a <list type="number"> in its <summary>
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the single api.md writer renders the member summary's list as real ordered
        // Markdown items, with the trailing prose rendered as its own paragraph
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("1. First member numbered item.", StringComparison.Ordinal) &&
                 p.Contains("1. Third member numbered item.", StringComparison.Ordinal));
        Assert.Contains(paragraphs, p => p.Contains("Trailing member summary prose after the list.", StringComparison.Ordinal));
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
    ///     Validates that a type with no <c>&lt;summary&gt;</c> but with <c>&lt;remarks&gt;</c>
    ///     content does NOT show the "No description provided." placeholder in single-file
    ///     output, and that the remarks content is still shown.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_TypeWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks()
    {
        // Arrange: a synthetic XML doc giving NumberListDocClass only <remarks>, no <summary>
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.NumberListDocClass">
              <remarks>Remarks-only type description text.</remarks>
            </member>
            """);
        try
        {
            var options = BuildOptions();
            options.XmlDocPath = docPath;
            var factory = new InMemoryMarkdownWriterFactory();
            var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

            // Act
            new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

            // Assert: within NumberListDocClass's own section (between its heading and the next
            // heading at the same or a shallower level), the remarks text appears and the
            // placeholder does not. Other members/types in the single combined page legitimately
            // still show the placeholder for their own (untouched) missing documentation, so the
            // assertion must be scoped to this type's section rather than the whole page.
            var apiWriter = factory.GetWriter("", "api");
            var operations = apiWriter.Operations.ToList();
            var headingIndex = operations.FindIndex(o =>
                o is HeadingOperation h && h.Text.Contains("NumberListDocClass", StringComparison.Ordinal));
            Assert.True(headingIndex >= 0, "Expected to find a heading for NumberListDocClass.");
            var sectionLevel = ((HeadingOperation)operations[headingIndex]).Level;
            var sectionEnd = operations.FindIndex(headingIndex + 1, o =>
                o is HeadingOperation h && h.Level <= sectionLevel);
            if (sectionEnd < 0)
            {
                sectionEnd = operations.Count;
            }

            var sectionParagraphs = operations
                .Skip(headingIndex + 1)
                .Take(sectionEnd - headingIndex - 1)
                .OfType<ParagraphOperation>()
                .Select(p => p.Text)
                .ToList();
            Assert.Contains(sectionParagraphs, p => p.Contains("Remarks-only type description text.", StringComparison.Ordinal));
            Assert.DoesNotContain(sectionParagraphs, p => p.Contains("No description provided", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a member with no <c>&lt;summary&gt;</c> but with <c>&lt;remarks&gt;</c>
    ///     content does NOT show the "No description provided." placeholder in single-file
    ///     output, and that the remarks content is still shown (Issue 4, member-level path).
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_MemberWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks()
    {
        // Arrange: a synthetic XML doc giving SampleClass.GetGreeting(string) only <remarks>, no <summary>
        var docPath = WriteXmlDoc("""
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.GetGreeting(System.String)">
              <remarks>Remarks-only member description text.</remarks>
            </member>
            """);
        try
        {
            var options = BuildOptions();
            options.XmlDocPath = docPath;
            var factory = new InMemoryMarkdownWriterFactory();
            var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

            // Act
            new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

            // Assert: within GetGreeting's own section (between its heading and the next heading
            // at the same or a shallower level), the remarks text appears and the placeholder
            // does not. Other members/types in the single combined page legitimately still show
            // the placeholder for their own (untouched) missing documentation, so the assertion
            // must be scoped to this member's section rather than the whole page.
            var apiWriter = factory.GetWriter("", "api");
            var operations = apiWriter.Operations.ToList();

            // Find SampleClass's own type heading first, since ExampleDocClass also declares
            // a method named GetGreeting — searching for "GetGreeting" alone would incorrectly
            // match that unrelated method's heading if it is emitted first.
            var typeHeadingIndex = operations.FindIndex(o =>
                o is HeadingOperation h && h.Text.Contains("SampleClass", StringComparison.Ordinal));
            Assert.True(typeHeadingIndex >= 0, "Expected to find a heading for SampleClass.");

            var headingIndex = operations.FindIndex(typeHeadingIndex + 1, o =>
                o is HeadingOperation h && h.Text.Contains("GetGreeting", StringComparison.Ordinal));
            Assert.True(headingIndex >= 0, "Expected to find a heading for GetGreeting.");
            var sectionLevel = ((HeadingOperation)operations[headingIndex]).Level;
            var sectionEnd = operations.FindIndex(headingIndex + 1, o =>
                o is HeadingOperation h && h.Level <= sectionLevel);
            if (sectionEnd < 0)
            {
                sectionEnd = operations.Count;
            }

            var sectionParagraphs = operations
                .Skip(headingIndex + 1)
                .Take(sectionEnd - headingIndex - 1)
                .OfType<ParagraphOperation>()
                .Select(p => p.Text)
                .ToList();
            Assert.Contains(sectionParagraphs, p => p.Contains("Remarks-only member description text.", StringComparison.Ordinal));
            Assert.DoesNotContain(sectionParagraphs, p => p.Contains("No description provided", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that single-file mode's rendering of <c>&lt;see cref&gt;</c> references is
    ///     completely unaffected by the cross-reference linking feature: crefs that would render
    ///     as real Markdown links in gradual-disclosure mode must still render as plain
    ///     code-span-only text in single-file mode, because single-file mode never supplies a
    ///     <c>CrefLinkContext</c> to the <c>XmlDocReader</c>.
    /// </summary>
    [Fact]
    public void CrefLinking_SingleFileMode_SeeCrefToVisibleType_RemainsCodeSpanOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the same cref that gradual-disclosure mode links to "../SampleClass.md" renders
        // here as plain code-span text with no Markdown link syntax
        var writer = factory.GetWriter("", "api");
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("`SampleClass`", StringComparison.Ordinal) &&
            p.Contains("References another in-assembly, publicly visible type", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("References another in-assembly, publicly visible type", StringComparison.Ordinal) &&
            p.Contains("](", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a <c>&lt;see cref&gt;</c> inside a <c>NamespaceDoc</c> carrier's
    ///     <c>&lt;remarks&gt;</c> renders as plain code-span text with no Markdown link in
    ///     single-file mode, mirroring the type/member cref behavior: single-file mode never
    ///     supplies a <c>CrefLinkContext</c>, even when fetching namespace-level documentation
    ///     via <c>NamespaceDescription</c>'s on-demand accessors.
    /// </summary>
    [Fact]
    public void CrefLinking_SingleFileMode_NamespaceDocRemarksSeeCref_RemainsCodeSpanOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the <see cref="SampleClass"/> in the NamespaceDoc <remarks> must render as plain
        // code-span text with no Markdown link syntax
        var writer = factory.GetWriter("", "api");
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("`SampleClass`", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("`SampleClass`", StringComparison.Ordinal) &&
            p.Contains("](", StringComparison.Ordinal));
    }

    /// <summary>Validates that the single-file parameter table shows default values in the Parameter column.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_DefaultValueParameter_ShowsDefaultInParameterTable()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var writer = factory.GetWriter("", "api");
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        Assert.Contains(tables, t => t.Rows.Any(r => r[0] == "indented = true"));
        Assert.Contains(writer.Operations.OfType<SignatureOperation>(), s => s.Code == "public string ToJson(bool indented = true)");
    }

    /// <summary>Validates that init-only properties (including positional record properties) render <c>init;</c> in single-file output.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_InitOnlyProperties_RenderInitAccessor()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var signatures = factory.GetWriter("", "api").Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("public string InitOnlyProperty { get; init; }", signatures);
        Assert.Contains("public string Name { get; init; }", signatures);
        Assert.DoesNotContain("public string InitOnlyProperty { get; }", signatures);
    }

    /// <summary>Validates that single-file output lists an indexer's index parameters with their descriptions.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_Indexer_ListsIndexParameterDescriptions()
    {
        // Arrange / Act
        var operations = EmitFixture().Operations.ToList();

        // Assert: the table follows the CrefLinkingClass indexer's signature
        var signatureIndex = operations.FindIndex(o => o is SignatureOperation s && s.Code == "public int this[int index] { get; }");
        Assert.True(signatureIndex >= 0, "Indexer signature not found");
        var table = operations.Skip(signatureIndex).OfType<TableOperation>().First();
        Assert.Equal("Parameter", table.Headers[0]);
        Assert.Equal(new[] { "index", "int", "The index to read." }, Assert.Single(table.Rows));
    }

    /// <summary>Emits the fixture assembly in single-file format.</summary>
    /// <returns>The in-memory writer holding the single <c>api.md</c> output.</returns>
    private static InMemoryMarkdownWriter EmitFixture()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
        return factory.GetWriter("", "api");
    }

    /// <summary>Validates that single-file output contains no breadcrumb navigation paragraphs.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ValidModel_EmitsNoBreadcrumbs()
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        Assert.DoesNotContain(writer.Operations.OfType<ParagraphOperation>(), p => p.Text.Contains(" › ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the member bullet list of a type lists explicit interface implementations among
    ///     its other members by the names the bullets show, not by their metadata names.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ExplicitInterfaceMembers_OrderedByShownName()
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert: the first member bullet list after the type heading, each label up to its parameter list
        var operations = writer.Operations.ToList();
        var headingIndex = operations.FindIndex(op => op is HeadingOperation { Text: "ExplicitOrderShapes" });
        Assert.True(headingIndex >= 0, "ExplicitOrderShapes heading not found");
        var bullets = operations.Skip(headingIndex).OfType<ParagraphOperation>()
            .First(p => p.Text.StartsWith("- **", StringComparison.Ordinal)).Text;
        var names = bullets.Split('\n').Select(line => line[4..line.IndexOfAny(['(', '*'], 4)]).ToList();
        Assert.Equal(
            [
                "ExplicitOrderShapes", "Add", "First", "IEnumerable.GetEnumerator", @"IEnumerable\<int\>.GetEnumerator",
                "IOrderLineInfo.LineNumber", "IOrderLineInfo.Seek", "IOrderLineInfo.Seek", "Last", "Next", "Zap",
            ],
            names);
    }

    /// <summary>
    ///     Validates that single-file output escapes names that contain Markdown syntax characters in
    ///     the namespace and member headings, the member bullets, and the parameter cells.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_UnderscoreAndPointerNames_EscapedInBulletsAndHeadings()
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        var headings = writer.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains(@"ApiMark.DotNet.Fixtures.Markdown\_", headings);
        Assert.Contains(@"operator \*(MarkdownPair\<int\>\*, PointerOperand)", headings);
        Assert.Contains(@"\_\_Reset\_\_()", headings);
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains(@"- **\_rawValue**: The raw value.", StringComparison.Ordinal));
        var firstCells = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(@"\_count", firstCells);
        Assert.Contains(@"\_TValue", firstCells);
    }

    /// <summary>Validates the default-value variants not covered by the basic default test.</summary>
    [Theory]
    [InlineData("format = \"N0\"")]
    [InlineData("name = null")]
    [InlineData("point = default")]
    [InlineData("mode = DefaultValueMode.Slow")]
    [InlineData("value = default")]
    [InlineData("value = 7")]
    [InlineData("rate = 1.5m")]
    [InlineData("count = null")]
    [InlineData("separator = ','")]
    [InlineData("limit = 42L")]
    public void DotNetEmitterSingleFile_Emit_DefaultValueVariants_RenderDefaults(string expected)
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        Assert.Contains(writer.Operations.OfType<TableOperation>(), t => t.Rows.Any(r => r[0] == expected));
    }

    /// <summary>Validates that generic method signatures show type parameters and constraints.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_GenericMethod_SignatureHasTypeParametersAndConstraints()
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(signatures, s => s.Contains("Map<TIn, TOut>(TIn value)", StringComparison.Ordinal) && s.Contains("where TIn : class, IDisposable", StringComparison.Ordinal));
    }

    /// <summary>Validates record and struct kind keywords in type signatures.</summary>
    [Theory]
    [InlineData("public record struct RecordStructSample")]
    [InlineData("public readonly record struct ReadOnlyRecordStructSample")]
    [InlineData("public record GenericRecordSample<T>")]
    public void DotNetEmitterSingleFile_Emit_RecordAndStructKinds_ShowKindKeywords(string expectedPrefix)
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        Assert.Contains(writer.Operations.OfType<SignatureOperation>(), s => s.Code.StartsWith(expectedPrefix, StringComparison.Ordinal));
    }

    /// <summary>Validates that <c>lang</c> attributes select the fence language of example code blocks in single-file output.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_LangExample_TagsCodeBlocksWithLanguage()
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        var languages = writer.Operations.OfType<CodeBlockOperation>().Select(b => b.Language).ToList();
        Assert.Contains("xml", languages);
        Assert.Contains("powershell", languages);
    }

    /// <summary>Validates that nullable parameter types keep their <c>?</c> annotation in single-file parameter cells.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NullableParameter_KeepsAnnotation()
    {
        // Arrange / Act
        var writer = EmitFixture();

        // Assert
        Assert.Contains(
            writer.Operations.OfType<TableOperation>(),
            t => t.Rows.Any(r => r[1].Contains("NullPoint", StringComparison.Ordinal) && r[1].TrimEnd('`').EndsWith('?')));
    }

    /// <summary>Validates that single-file output for types declared without a namespace emits a "(global namespace)" section.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_GlobalNamespaceTypes_EmitsGlobalNamespaceSection()
    {
        // Arrange
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetGlobalFixtureDll(),
            XmlDocPath = FixturePaths.GetGlobalFixtureXmlDoc(),
            Visibility = ApiVisibility.Public,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var writer = Assert.Single(factory.Writers).Value;
        var headings = writer.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains("(global namespace)", headings);
        Assert.Contains(headings, h => h.Contains("GlobalNamespaceClass", StringComparison.Ordinal));
    }

    /// <summary>Validates the exact bullet labels, headings, and signatures the single-file emitter writes for nullable, params, and accessor shapes.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_NullableParamsAndAccessorShapes_RendersExactText()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = Assert.Single(factory.Writers).Value.Operations;
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("- **Reconnect(MatrixPort? newSource, MatrixPort? newTarget)**: Reconnects the ports.", StringComparison.Ordinal));
        Assert.Contains(paragraphs, p => p.Contains("- **Join(string separator, params string?[] parts)**: Joins the parts.", StringComparison.Ordinal));
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains("Reconnect(MatrixPort?, MatrixPort?)", headings);
        Assert.Contains("Join(string, params string?[])", headings);
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("public void Reconnect(MatrixPort? newSource, MatrixPort? newTarget)", signatures);
        Assert.Contains("public string Join(string separator, params string?[] parts)", signatures);
        Assert.Contains("public virtual void Resize(int width, int height)", signatures);
        Assert.Contains("public sealed override void Resize(int width, int height)", signatures);
        Assert.Contains("public int PrivateSet { get; }", signatures);
        Assert.DoesNotContain(signatures, s => s.Contains("private set", StringComparison.Ordinal));
        Assert.DoesNotContain(signatures, s => s.Contains("void?", StringComparison.Ordinal));
    }

    /// <summary>Validates that a configured title replaces the default top heading text.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_CustomTitle_UsesTitleHeading()
    {
        // Arrange: a custom title at the default depth
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        var config = new EmitConfig { Format = OutputFormat.SingleFile, Title = "Fixture Reference" };

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: the first heading is the custom title at H1 and the default text is gone
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(new HeadingOperation(1, "Fixture Reference"), headings[0]);
        Assert.DoesNotContain(headings, h => h.Text.Contains("API Reference", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that omitting the title leaves out the top heading and puts the namespace
    ///     headings, and every heading below them, one level higher at the configured depth.
    /// </summary>
    /// <param name="depth">The configured heading depth.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void DotNetEmitterSingleFile_Emit_OmitTitle_FirstHeadingIsNamespaceAtDepth(int depth)
    {
        // Arrange: omit the title at the given depth
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = depth, OmitTitle = true };

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: no title, a namespace first at the depth, types one level below, members two below
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Contains("API Reference", StringComparison.Ordinal));
        Assert.Equal(depth, headings[0].Level);
        Assert.Contains(new HeadingOperation(depth, "ApiMark.DotNet.Fixtures"), headings);
        Assert.Contains(new HeadingOperation(depth + 1, "SampleClass"), headings);
        Assert.Equal(depth + 2, headings.Max(h => h.Level));
    }

    /// <summary>
    ///     Validates that with compact members the namespaces and types stay headings and every
    ///     member becomes an anchored bold entry, so no heading is deeper than the type level.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_CompactMembers_MembersAreAnchoredEntries()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        var defaultFactory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act: emit compact and default output from the same model
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());
        var defaultEmitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        new DotNetEmitterSingleFile(defaultEmitter, defaultEmitter.Model).Emit(defaultFactory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: types remain H3, nothing is deeper, and each default H4 heading became one anchored
        // entry whose text is the heading text with its unescaped emphasis delimiters escaped (an
        // existing escape such as \* or \_ in the Markdown heading text is kept as it is)
        var operations = factory.GetWriter("", "api").Operations;
        var headings = operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(new HeadingOperation(3, "SampleClass"), headings);
        Assert.Equal(3, headings.Max(h => h.Level));
        var memberHeadings = defaultFactory.GetWriter("", "api").Operations.OfType<HeadingOperation>().Where(h => h.Level == 4).ToList();
        var entries = operations.OfType<ParagraphOperation>().Where(p => p.Text.StartsWith("<a id=\"", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(memberHeadings);
        Assert.Equal(memberHeadings.Count, entries.Count);
        static string EscapeDelimiters(string text) =>
            System.Text.RegularExpressions.Regex.Replace(text, @"\\.|[*_]", m => m.Length == 2 ? m.Value : "\\" + m.Value);
        Assert.All(entries.Zip(memberHeadings), pair => Assert.EndsWith($"</a>**{EscapeDelimiters(pair.Second.Text)}**", pair.First.Text, StringComparison.Ordinal));
        Assert.Contains(entries, e => e.Text.EndsWith(@"**operator \*(AllOperatorsStruct, AllOperatorsStruct)**", StringComparison.Ordinal));
        Assert.Equal(entries.Count, entries.Select(e => e.Text[..e.Text.IndexOf("</a>", StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Validates that with compact members and a type level deeper than H6 the emitter throws
    ///     before creating the <c>api.md</c> writer, so no writer is opened and left undisposed.
    /// </summary>
    /// <param name="headingDepth">The configured heading depth.</param>
    /// <param name="omitTitle">Whether the title is omitted, which moves every heading up one level.</param>
    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void DotNetEmitterSingleFile_Emit_CompactMembersMemberLevelAboveH6_ThrowsWithoutOpeningWriter(int headingDepth, bool omitTitle)
    {
        // Arrange: a configuration whose type level (depth+2) is H7
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        var config = new EmitConfig
        {
            Format = OutputFormat.SingleFile,
            HeadingDepth = headingDepth,
            OmitTitle = omitTitle,
            CompactMembers = true,
        };

        // Act / Assert: the level is rejected and no writer was created
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext()));
        Assert.Empty(factory.Writers);
    }

    /// <summary>Validates that the default configuration writes no explicit anchors, keeping the output unchanged.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_DefaultConfig_NoAnchorsEmitted()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: members are H4 headings and no paragraph carries an anchor
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(operations.OfType<HeadingOperation>(), h => h.Level == 4);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("<a id=", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the single-file emitter completes its <c>api.md</c> page, with and without
    ///     compact members, so that the page is published.
    /// </summary>
    /// <param name="compactMembers">Whether member headings are written as compact entries.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DotNetEmitterSingleFile_Emit_FixtureAssembly_CompletesPage(bool compactMembers)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = compactMembers }, new InMemoryContext());

        // Assert
        Assert.True(Assert.Single(factory.Writers).Value.IsCompleted);
    }

    /// <summary>
    ///     Validates that the single file starts with the directive that turns off the duplicate-heading
    ///     lint rule, as in every language, also with compact members and with the title left out.
    /// </summary>
    /// <param name="compactMembers">Whether member headings are written as compact entries.</param>
    /// <param name="omitTitle">Whether the top heading is left out.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void DotNetEmitterSingleFile_Emit_FixtureAssembly_StartsWithDuplicateHeadingsDirective(bool compactMembers, bool omitTitle)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = compactMembers, OmitTitle = omitTitle, HeadingDepth = 2 };

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, config, new InMemoryContext());

        // Assert: the first block of api.md is the directive, and it appears once
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new ParagraphOperation("<!-- markdownlint-disable MD024 -->"), operations[0]);
        Assert.Single(operations, op => op is ParagraphOperation { Text: "<!-- markdownlint-disable MD024 -->" });
    }

    /// <summary>
    ///     Validates that the single-file output documents the constructor of a type with
    ///     <c>required</c> members (despite the compiler's <c>[Obsolete]</c> marker) and renders the
    ///     <c>required</c> modifier in the member signatures.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_RequiredMembersType_ListsConstructorAndRequiredModifier()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(operations.OfType<HeadingOperation>(), h => h.Text == "RequiredExportOptions()");
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("public RequiredExportOptions()", signatures);
        Assert.Contains("public required string Path { get; init; }", signatures);
        Assert.Contains("[SetsRequiredMembers]\npublic RequiredConstructorsClass(string name)", signatures);
    }

    /// <summary>
    ///     Validates that single-file output at the All tier names explicitly implemented interface
    ///     operators and members in C# syntax in its headings and signatures, and writes no operator anchors.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ExplicitInterfaceOperators_UseCSharpHeadings()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var options = BuildOptions();
        options.Visibility = ApiVisibility.All;
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations;
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains("IAdditionOperators\\<GenericMathVector, GenericMathVector, GenericMathVector\\>.operator checked +(GenericMathVector, GenericMathVector)", headings);
        Assert.Contains("implicit IConvertibleShape\\<ConvertibleShape\\>.operator ConvertibleShape(int)", headings);
        Assert.Contains("IIndexerSource.Item[int]", headings);
        // Only an ordinary interface method that is merely named like an operator keeps its op_ name
        Assert.Contains("IOperatorNamedMethods.op_Addition(int, int)", headings);
        Assert.DoesNotContain(headings, h => h.Contains(".op_", StringComparison.Ordinal) && !h.StartsWith("IOperatorNamedMethods.", StringComparison.Ordinal));
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("int IIndexerSource.this[int index] { get; set; }", signatures);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("<a id=", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that at the Public tier the single file documents an explicit implementation whose
    ///     interface member is public (heading, signature with both accessors of an explicit property),
    ///     leaves out those of internal and non-public interfaces, and lists only public interfaces in
    ///     the type declaration.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_PublicTier_ListsExplicitImplementations()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations;
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("IGenericContract\\<string\\>.Run(string)", headings);
        Assert.Contains("IPublicHook.Hook()", headings);
        Assert.Contains("IMixedAccessContract.Run()", headings);
        Assert.DoesNotContain(headings, h => h.StartsWith("IInternalContract.", StringComparison.Ordinal));
        Assert.DoesNotContain(headings, h => h.StartsWith("IProtectedHook.", StringComparison.Ordinal));
        Assert.DoesNotContain(headings, h => h.StartsWith("IMixedAccessContract.Hook", StringComparison.Ordinal));
        Assert.Contains("void IGenericContract<string>.Run(string payload)", signatures);
        Assert.Contains("int IPublicHook.Level { get; set; }", signatures);
        Assert.Contains("public class ContractImplementer : IGenericContract<string>", signatures);
        Assert.Contains("public class Implementer : IPublicHook", signatures);
    }
}
