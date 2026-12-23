// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections.Generic;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Unit tests for <see cref="CppEmitterSingleFile"/>.</summary>
public class CppEmitterSingleFileTests
{
    /// <summary>Builds a representative synthetic API model without invoking clang.</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildData()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };

        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", new CppDocComment("A test library.", null, [], null));
        ns.Classes.Add(new CppClass(
            "Widget",
            [],
            [],
            [
                new CppFunction("GetValue", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Gets the current value.", null, [], null)),
            ],
            [],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("A widget.", null, [], null)));
        ns.FreeFunctions.Add(new CppFunction("MakeWidget", "Widget", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Creates a widget.", null, [], "A widget.")));
        ns.Enums.Add(new CppEnum("Color", [new CppEnumValue("Red", new CppDocComment("Red.", null, [], null))], false, null, new CppDocComment("Color options.", null, [], null)));
        nsDecls["testlib"] = ns;

        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "testlib::Widget", "testlib/Widget" },
            { "testlib::Color", "testlib/Color" },
        });

        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Validates that the single-file emitter creates exactly one writer.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MinimalData_CreatesExactlyOneWriter()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.Single(factory.Writers);
    }

    /// <summary>Validates that the single-file emitter creates the api writer only.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MinimalData_CreatesApiFileOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"));
    }

    /// <summary>
    ///     Validates that with no title the headings of a Markdown landing text start at the namespace
    ///     level, which is the configured depth.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_NoTitleLandingTextWithHeadings_AtNamespaceLevel()
    {
        // Arrange: depth 2 without a title puts the namespaces at H2
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        emitter.Options.Description = "Intro.\n\n# Building\n\n### Deep";
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 2, OmitTitle = true };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: # at H2 and ### at H4 (offset kept), before the H2 namespace heading
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var intro = operations.IndexOf(new ParagraphOperation("Intro."));
        Assert.True(intro >= 0);
        Assert.Equal(new HeadingOperation(2, "Building"), operations[intro + 1]);
        Assert.Equal(new HeadingOperation(4, "Deep"), operations[intro + 2]);
        Assert.Equal(new HeadingOperation(2, "testlib"), operations[intro + 3]);
    }

    /// <summary>
    ///     Validates that with compact members a landing-text heading whose id equals a member entry's
    ///     id is seen by the page's anchor allocator, so the entry is numbered past it.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembersLandingHeadingCollidesWithEntry_AnchorsUnique()
    {
        // Arrange: find the first member entry and its id on a page without a landing text
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };
        var baselineFactory = new InMemoryMarkdownWriterFactory();
        var (baselineEmitter, baselineDecls, baselineResolver) = BuildData();
        new CppEmitterSingleFile(baselineEmitter, baselineDecls, baselineResolver).Emit(baselineFactory, config, new InMemoryContext());
        var entry = baselineFactory.GetWriter("", "api").Operations.OfType<ParagraphOperation>()
            .Select(p => System.Text.RegularExpressions.Regex.Match(p.Text, "^<a id=\"([^\"]+)\"></a>\\*\\*(.+)\\*\\*$"))
            .First(m => m.Success);
        var entryId = entry.Groups[1].Value;

        // Arrange: a landing text whose heading has the same text as the entry
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        emitter.Options.Description = $"## {entry.Groups[2].Value}";

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the entry no longer takes the heading's id
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().ToList();
        Assert.DoesNotContain(paragraphs, p => p.Text.StartsWith($"<a id=\"{entryId}\">", StringComparison.Ordinal));
        Assert.Contains(paragraphs, p => p.Text.StartsWith($"<a id=\"{entryId}-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a namespace doc file is written right after the namespace heading, in place of
    ///     the doc comment, with its shallowest heading at the type level (depth+2) and the others kept
    ///     relative to it and clamped at level 6.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_NamespaceFileWithHeadings_AtTypeLevel()
    {
        // Arrange: depth 3 puts the namespaces at H4 and the types at H5
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        nsDecls["testlib"].File = MarkdownFragment.Parse("# Overview\n\nNamespace text.\n\n## Details\n\n### Deeper");
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 3 };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: # → H5, ## → H6, ### clamped at H6, right after the H4 namespace heading
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var namespaceIndex = operations.IndexOf(new HeadingOperation(4, "testlib"));
        Assert.True(namespaceIndex >= 0);
        MarkdownOperation[] expected =
        [
            new HeadingOperation(5, "Overview"),
            new ParagraphOperation("Namespace text."),
            new HeadingOperation(6, "Details"),
            new HeadingOperation(6, "Deeper"),
        ];
        Assert.Equal(expected, operations.Skip(namespaceIndex + 1).Take(expected.Length));
    }

    /// <summary>Validates that the api file contains a library-name heading.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MinimalData_ApiFileContainsLibraryNameHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("TestLib", StringComparison.Ordinal));
    }

    /// <summary>Validates that the api file contains a namespace-level heading.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MinimalData_ApiFileContainsNamespaceHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("testlib", StringComparison.Ordinal));
    }

    /// <summary>Validates that class declarations are emitted as H3 sections in single-file output.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_ClassData_ContainsClassSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 3 && h.Text == "Widget");
    }

    /// <summary>Validates that free functions are emitted as H3 sections in single-file output.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FreeFunction_ContainsFreeFunctionSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 3 && h.Text.StartsWith("MakeWidget(", StringComparison.Ordinal));
    }

    /// <summary>Validates that enums are emitted as H3 sections in single-file output.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_Enum_ContainsEnumSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 3 && h.Text == "Color");
    }

    /// <summary>Validates that namespace-level type aliases are emitted as H3 sections in single-file output.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_TypeAlias_ContainsTypeAliasSection()
    {
        // Arrange: build a namespace with a single type alias
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.TypeAliases.Add(new CppTypeAlias(
            "WidgetHandle",
            "unsigned int",
            false,
            null,
            new CppDocComment("Handle to a Widget.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: alias name appears as an H3 heading and underlying type appears in the writer content
        var writer = factory.GetWriter("", "api");
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 3 && h.Text == "WidgetHandle");
        var signatures = writer.Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code.Contains("WidgetHandle", StringComparison.Ordinal)
            && s.Code.Contains("unsigned int", StringComparison.Ordinal));
    }

    /// <summary>Validates that namespace-level concepts are emitted as H3 sections with their declaration in single-file output.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_Concept_ContainsConceptSection()
    {
        // Arrange: build a namespace with a single documented concept
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Concepts.Add(new CppConcept(
            "Small",
            [new CppTemplateParam("T")],
            "template <typename T>",
            "sizeof(T) <= 8",
            false,
            null,
            new CppDocComment("Satisfied by small types.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: concept name is an H3 heading, followed by its declaration and summary
        var writer = factory.GetWriter("", "api");
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Level == 3 && h.Text == "Small");
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code == "// testlib::Small\ntemplate <typename T>\nconcept Small = sizeof(T) <= 8;");
        Assert.Contains(writer.Operations.OfType<ParagraphOperation>(), p => p.Text == "Satisfied by small types.");
    }

    /// <summary>
    ///     Validates that with compact members a namespace-level concept stays a type-level heading
    ///     with its declaration and summary, because only member-level headings become anchored entries.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembersConcept_StaysTypeHeadingWithDeclaration()
    {
        // Arrange: a namespace with a single documented concept, emitted with compact members
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Concepts.Add(new CppConcept(
            "Small",
            [new CppTemplateParam("T")],
            "template <typename T>",
            "sizeof(T) <= 8",
            false,
            null,
            new CppDocComment("Satisfied by small types.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the concept is still an H3 heading with its declaration and summary, and no anchor is written
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, "Small"), operations);
        Assert.Contains(
            operations.OfType<SignatureOperation>(),
            s => s.Code == "// testlib::Small\ntemplate <typename T>\nconcept Small = sizeof(T) <= 8;");
        Assert.Contains(new ParagraphOperation("Satisfied by small types."), operations);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("<a id=", StringComparison.Ordinal));
    }

    /// <summary>Validates that a public nested enum is emitted as an H4 sub-entry of its class with its values.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_NestedEnum_ContainsEnumSubEntry()
    {
        // Arrange: build a class with one documented nested enum
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        var mode = new CppEnum("Mode", [new CppEnumValue("Fast", new CppDocComment("Runs fast.", null, [], null))], false, null, new CppDocComment("Run modes.", null, [], null));
        ns.Classes.Add(new CppClass("Runner", [], [], [], [], [], [], false, false, null, null) { Enums = [mode] });
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the enum is an H4 heading under the class, with its summary and values
        var writer = factory.GetWriter("", "api");
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Level == 4 && h.Text == "Mode");
        Assert.Contains(writer.Operations.OfType<ParagraphOperation>(), p => p.Text == "Run modes.");
        Assert.Contains(writer.Operations.OfType<TableOperation>(), t => t.Rows.Any(r => r[0] == "Fast" && r[1] == "Runs fast."));
    }

    /// <summary>
    ///     Emits the declaration model of <see cref="CppEmitterGradualDisclosureTests.BuildDeclarationData"/> in the
    ///     single-file format.
    /// </summary>
    /// <returns>The operations written to <c>api.md</c>.</returns>
    private static List<object> EmitDeclarationData()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = CppEmitterGradualDisclosureTests.BuildDeclarationData();
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
        return factory.GetWriter("", "api").Operations.Cast<object>().ToList();
    }

    /// <summary>
    ///     Validates that a class section shows the qualified name with the template parameters, the <c>#include</c>,
    ///     the template header, and the declaration line, as the gradual type page does.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_ClassSection_ShowsDeclarationLine()
    {
        // Arrange / Act
        var signatures = EmitDeclarationData().OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains(
            "// testlib::v1::Array<T, N>\n#include \"fixtures/decl.h\"\ntemplate <typename T, std::size_t N = 4>\nclass Array final : Base<Array>",
            signatures);
    }

    /// <summary>Validates that a nested class section is qualified with its enclosing class, as on its gradual page.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_NestedClass_QualifiesWithEnclosingClass()
    {
        // Arrange / Act
        var signatures = EmitDeclarationData().OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains("// testlib::v1::Array::Node\n#include \"fixtures/decl.h\"\nstruct Node", signatures);
        Assert.DoesNotContain(signatures, s => s.StartsWith("// testlib::v1::Node", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that an enum section shows the qualified name, the <c>#include</c>, and the declaration line, and
    ///     each enumerator with its initializer as written.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_EnumSection_ShowsSignature()
    {
        // Arrange / Act
        var operations = EmitDeclarationData();

        // Assert
        Assert.Contains(
            "// testlib::v1::Mode\n#include \"fixtures/decl.h\"\nenum class Mode : unsigned char",
            operations.OfType<SignatureOperation>().Select(s => s.Code));
        Assert.Contains(operations.OfType<TableOperation>(), t => t.Rows.Select(r => r[0]).SequenceEqual(["Off", "On = 0x10"]));
    }

    /// <summary>Validates that the heading of an inline namespace is followed by the inline-namespace note.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_InlineNamespace_WritesInlineNote()
    {
        // Arrange / Act
        var operations = EmitDeclarationData();

        // Assert
        var heading = operations.FindIndex(op => op is HeadingOperation { Text: "testlib::v1" });
        Assert.True(heading >= 0, "Expected the namespace heading");
        Assert.Equal(
            "Inline namespace: its declarations are also members of `testlib`.",
            Assert.IsType<ParagraphOperation>(operations[heading + 1]).Text);
    }

    /// <summary>Validates that a namespace-scope variable template is emitted as an H3 section with its declaration.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_Variable_ContainsVariableSection()
    {
        // Arrange: build a namespace with a single documented variable template
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Variables.Add(new CppVariable(
            "pi",
            "const T",
            [new CppTemplateParam("T")],
            true,
            true,
            null,
            null,
            false,
            null,
            new CppDocComment("Pi in the requested type.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the variable name is an H3 heading, followed by its declaration and summary
        var writer = factory.GetWriter("", "api");
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Level == 3 && h.Text == "pi");
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code == "// testlib::pi\ntemplate <typename T>\ninline constexpr T pi;");
        Assert.Contains(writer.Operations.OfType<ParagraphOperation>(), p => p.Text == "Pi in the requested type.");
    }

    /// <summary>
    ///     Validates that with compact members namespace-scope variables stay type-level headings with
    ///     their declarations, because only member-level headings become anchored entries; a
    ///     <c>constexpr</c> function pointer reads as written there too.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembersVariables_StayTypeHeadingsWithDeclarations()
    {
        // Arrange: a namespace with a variable template and a constexpr function pointer, emitted with compact members
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Variables.Add(new CppVariable(
            "pi",
            "const T",
            [new CppTemplateParam("T")],
            true,
            true,
            null,
            null,
            false,
            null,
            new CppDocComment("Pi in the requested type.", null, [], null)));
        ns.Variables.Add(new CppVariable(
            "Callback",
            "void (*const)(int)",
            [],
            true,
            false,
            null,
            null,
            false,
            null,
            new CppDocComment("The default callback.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: both variables are H3 headings with their declarations, nothing is deeper, and no anchor is written
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, "pi"), operations);
        Assert.Contains(new HeadingOperation(3, "Callback"), operations);
        Assert.Equal(3, operations.OfType<HeadingOperation>().Max(h => h.Level));
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("// testlib::pi\ntemplate <typename T>\ninline constexpr T pi;", signatures);
        Assert.Contains("// testlib::Callback\nconstexpr void (*Callback)(int);", signatures);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("<a id=", StringComparison.Ordinal));
    }

    /// <summary>Validates that class-scoped type aliases appear as sub-entries below the owning class.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_ClassScopedTypeAlias_ContainsAliasSubEntry()
    {
        // Arrange: build a class with a class-scoped type alias
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass(
            "Widget",
            [],
            [],
            [],
            [],
            [],
            [new CppTypeAlias("size_type", "unsigned int", false, null, new CppDocComment("Size type.", null, [], null))],
            false,
            false,
            null,
            new CppDocComment("A widget.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: class-scoped alias appears as an H4 heading (depth+3 with default depth=1) with a signature
        var writer = factory.GetWriter("", "api");
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 4 && h.Text == "size_type");
        var signatures = writer.Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code.Contains("size_type", StringComparison.Ordinal)
            && s.Code.Contains("unsigned int", StringComparison.Ordinal));
    }

    /// <summary>Validates that non-default heading depth offsets are applied consistently.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_NonDefaultHeadingDepth_OffsetsHeadings()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(
            factory,
            new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 2 },
            new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 2 && h.Text.Contains("TestLib", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Level == 3 && h.Text.Contains("testlib", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Level == 4 && h.Text == "Widget");
        Assert.Contains(headings, h => h.Level == 5 && h.Text.StartsWith("GetValue(", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a field with a non-null <see cref="CppField.Value"/> (a simple-literal
    ///     constexpr initializer) renders <c>= value</c> in its signature block.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FieldWithLiteralValue_SignatureContainsValue()
    {
        // Arrange: a class with a single constexpr field carrying a resolved literal value
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass(
            "Limits",
            [],
            [],
            [],
            [new CppField("MaxCount", "int", CppAccessibility.Public, true, false, null, new CppDocComment("Maximum count.", null, [], null), "42")],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("Limit constants.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the field's signature block includes the literal value
        var signatures = factory.GetWriter("", "api").Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code.Contains("MaxCount = 42;", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a field with a <see langword="null"/> <see cref="CppField.Value"/> (e.g. a
    ///     computed expression that was deliberately not folded) renders no <c>=</c> in its signature.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FieldWithoutValue_SignatureContainsNoEquals()
    {
        // Arrange: a class with a single field carrying no resolved literal value
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass(
            "Limits",
            [],
            [],
            [],
            [new CppField("ComputedLimit", "int", CppAccessibility.Public, true, false, null, new CppDocComment("Computed limit.", null, [], null))],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("Limit constants.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the field's signature block has no "=" since no literal value was resolved
        var signatures = factory.GetWriter("", "api").Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code.Contains("ComputedLimit;", StringComparison.Ordinal));
        Assert.DoesNotContain(signatures, s => s.Code.Contains('='));
    }

    /// <summary>Emits one documented class whose fields have the given types into single-file output.</summary>
    /// <param name="config">The emission configuration.</param>
    /// <param name="fields">The field names and types, as clang reports the types.</param>
    /// <returns>The signature blocks of <c>api.md</c>.</returns>
    private static List<SignatureOperation> EmitFieldTypes(EmitConfig config, params (string Name, string Type)[] fields)
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass(
            "Holder",
            [],
            [],
            [],
            fields.Select(f => new CppField(f.Name, f.Type, CppAccessibility.Public, false, false, null, new CppDocComment("A field.", null, [], null))).ToList(),
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("Holds fields.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, config, new InMemoryContext());
        return factory.GetWriter("", "api").Operations.OfType<SignatureOperation>().ToList();
    }

    /// <summary>
    ///     Validates that a function-pointer field's section shows the name inside the declarator
    ///     (<c>void (*callback)(int);</c>), not after the type spelling.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FunctionPointerField_NameInsideDeclarator()
    {
        // Arrange / Act
        var signatures = EmitFieldTypes(new EmitConfig { Format = OutputFormat.SingleFile }, ("callback", "void (*)(int)"));

        // Assert
        Assert.Contains(signatures, s => s.Code == "// testlib::Holder::callback\nvoid (*callback)(int);");
    }

    /// <summary>
    ///     Validates that with compact members an array field's entry shows the name before the bounds
    ///     (<c>int values[4];</c>).
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembers_ArrayField_NameBeforeBounds()
    {
        // Arrange / Act
        var signatures = EmitFieldTypes(new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true }, ("values", "int[4]"));

        // Assert
        Assert.Contains(signatures, s => s.Code == "// testlib::Holder::values\nint values[4];");
    }

    /// <summary>
    ///     Emits a free function <c>on_change</c> with a function-pointer parameter and a class <c>Holder</c>
    ///     whose method <c>fill</c> takes a reference to an array and a member-function pointer into single-file
    ///     output.
    /// </summary>
    /// <param name="config">The emission configuration.</param>
    /// <returns>The signature blocks of <c>api.md</c>.</returns>
    private static List<SignatureOperation> EmitDeclaratorParameters(EmitConfig config)
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.FreeFunctions.Add(new CppFunction(
            "on_change",
            "void",
            [new CppParameter("cb", "void (*)(int)")],
            CppAccessibility.Public, false, false, false, false, false, false, null,
            new CppDocComment("Registers a callback.", null, [new CppParamDoc("cb", "Called on change.")], null)));
        var fill = new CppFunction(
            "fill",
            "void",
            [new CppParameter("values", "int (&)[4]"), new CppParameter("handler", "void (testlib::Holder::*)(int)")],
            CppAccessibility.Public, false, false, false, false, false, false, null,
            new CppDocComment("Fills the values.", null, [], null));
        ns.Classes.Add(new CppClass("Holder", [], [], [fill], [], [], [], false, false, null, new CppDocComment("Holds values.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, config, new InMemoryContext());
        return factory.GetWriter("", "api").Operations.OfType<SignatureOperation>().ToList();
    }

    /// <summary>
    ///     Validates that a free function's section shows a function-pointer parameter with its name inside the
    ///     declarator (<c>void (*cb)(int)</c>), not after the type spelling.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FunctionPointerParameter_NameInsideDeclarator()
    {
        // Arrange / Act
        var signatures = EmitDeclaratorParameters(new EmitConfig { Format = OutputFormat.SingleFile });

        // Assert
        Assert.Contains(signatures, s => s.Code == "void testlib::on_change(void (*cb)(int))");
    }

    /// <summary>
    ///     Validates that with compact members a method's entry shows a reference-to-array and a
    ///     member-function-pointer parameter with their names inside the declarators.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembers_DeclaratorParameters_NameInsideDeclarator()
    {
        // Arrange / Act
        var signatures = EmitDeclaratorParameters(new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true });

        // Assert
        Assert.Contains(signatures, s => s.Code == "// testlib::Holder::fill\nvoid fill(int (&values)[4], void (testlib::Holder::*handler)(int))");
    }

    /// <summary>
    ///     Emits into single-file output a variadic free function <c>log</c> with a default argument, a free
    ///     function <c>get_handler</c> returning a function pointer, and a class <c>Widget</c> whose const noexcept
    ///     method <c>get</c> returns a function pointer and whose const method <c>Log</c> is variadic.
    /// </summary>
    /// <param name="config">The emission configuration.</param>
    /// <returns>The operations of <c>api.md</c>.</returns>
    private static IReadOnlyList<MarkdownOperation> EmitSignatureShapes(EmitConfig config)
    {
        var doc = new CppDocComment("A function.", null, [], null);
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.FreeFunctions.Add(new CppFunction(
            "log",
            "void",
            [new CppParameter("fmt", "const char *"), new CppParameter("level", "int", "0")],
            CppAccessibility.Public, false, false, false, true, false, false, null, doc));
        ns.FreeFunctions.Add(new CppFunction(
            "get_handler",
            "void (*)(int)",
            [new CppParameter("id", "int")],
            CppAccessibility.Public, false, false, false, false, false, false, null, doc));
        var get = new CppFunction("get", "void (*)(int)", [new CppParameter("id", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, doc)
        {
            Qualifiers = "const noexcept",
        };
        var log = new CppFunction("Log", "void", [new CppParameter("format", "const char *")], CppAccessibility.Public, false, false, false, true, false, false, null, doc)
        {
            Qualifiers = "const",
        };
        ns.Classes.Add(new CppClass("Widget", [], [], [get, log], [], [], [], false, false, null, new CppDocComment("A widget.", null, [], null)));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var factory = new InMemoryMarkdownWriterFactory();
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, config, new InMemoryContext());
        return factory.GetWriter("", "api").Operations;
    }

    /// <summary>
    ///     Validates that a free function's section shows its default arguments and the C-style variadic
    ///     ellipsis in the signature, as every other signature does.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FreeFunctionDefaultsAndVariadic_ShownInSignature()
    {
        // Arrange / Act
        var operations = EmitSignatureShapes(new EmitConfig { Format = OutputFormat.SingleFile });

        // Assert
        Assert.Contains(operations.OfType<SignatureOperation>(), s => s.Code == "void testlib::log(const char *fmt, int level = 0, ...)");
    }

    /// <summary>
    ///     Validates that a free function returning a function pointer shows its qualified name and parameters
    ///     inside the return type's declarator, and the Returns paragraph of a method the return type.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FunctionPointerReturn_NameInsideReturnDeclarator()
    {
        // Arrange / Act
        var operations = EmitSignatureShapes(new EmitConfig { Format = OutputFormat.SingleFile });

        // Assert
        Assert.Contains(operations.OfType<SignatureOperation>(), s => s.Code == "void (*testlib::get_handler(int id))(int)");
        Assert.Contains(operations.OfType<ParagraphOperation>(), p => p.Text == @"**Returns:** void (\*)(int)");
    }

    /// <summary>
    ///     Validates that with compact members a method's entry shows its qualifiers after the parameter list
    ///     inside the function-pointer return declarator, and a variadic method its ellipsis and qualifier.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembers_QualifiedMethod_ShowsQualifiersAndDeclaratorReturn()
    {
        // Arrange / Act
        var operations = EmitSignatureShapes(new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true });

        // Assert
        var signatures = operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code == "// testlib::Widget::get\nvoid (*get(int id) const noexcept)(int)");
        Assert.Contains(signatures, s => s.Code == "// testlib::Widget::Log\nvoid Log(const char *format, ...) const");
    }

    /// <summary>
    ///     Validates that the headings of a variadic free function and method end their parameter-type lists
    ///     with <c>...</c>, so they differ from a non-variadic overload.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_VariadicFunction_HeadingListsEllipsis()
    {
        // Arrange / Act
        var headings = EmitSignatureShapes(new EmitConfig { Format = OutputFormat.SingleFile }).OfType<HeadingOperation>().ToList();

        // Assert
        Assert.Contains(headings, h => h.Text == @"log(const char \*, int, ...)");
        Assert.Contains(headings, h => h.Text == @"Log(const char \*, ...) const");
    }

    /// <summary>
    ///     Validates that a member function template's section shows its template header before the signature
    ///     and a Template Parameter table with the <c>@tparam</c> description.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MemberFunctionTemplate_ShowsHeaderAndTemplateParameters()
    {
        // Arrange: a class with one documented member function template
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var doc = new CppDocComment("Converts the value.", null, [], "The value.") { TemplateParams = [new CppParamDoc("T", "The target type.")] };
        var asMethod = new CppFunction("as", "T", [], CppAccessibility.Public, false, false, false, false, false, false, null, doc)
        {
            TemplateParams = [new CppTemplateParam("T") { Declaration = "typename T" }],
        };
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass("Holder", [], [], [asMethod], [], [], [], false, false, null, new CppDocComment("Holds.", null, [], null)));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));

        // Act
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(operations.OfType<SignatureOperation>(), s => s.Code == "// testlib::Holder::as\ntemplate <typename T>\nT as()");
        Assert.Contains(operations.OfType<TableOperation>(), t => t.Headers[0] == "Template Parameter" && t.Rows.Any(r => r[0] == "T" && r[1] == "The target type."));
    }

    /// <summary>Validates that a configured title replaces the default top heading text.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CustomTitle_UsesTitleHeading()
    {
        // Arrange: a custom title at the default depth
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, Title = "Probe Reference" };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the first heading is the custom title at H1 and the default text is gone
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(new HeadingOperation(1, "Probe Reference"), headings[0]);
        Assert.DoesNotContain(headings, h => h.Text.Contains("API Reference", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that omitting the title leaves out the top heading and puts the namespace
    ///     heading, and every heading below it, one level higher at the configured depth.
    /// </summary>
    /// <param name="depth">The configured heading depth.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void CppEmitterSingleFile_Emit_OmitTitle_FirstHeadingIsNamespaceAtDepth(int depth)
    {
        // Arrange: omit the title at the given depth
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = depth, OmitTitle = true };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: no title, namespace first at the depth, class one level below, member two below
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Contains("API Reference", StringComparison.Ordinal));
        Assert.Equal(new HeadingOperation(depth, "testlib"), headings[0]);
        Assert.Contains(new HeadingOperation(depth + 1, "Widget"), headings);
        Assert.Contains(new HeadingOperation(depth + 2, "GetValue()"), headings);
    }

    /// <summary>
    ///     Validates that with compact members the namespace and class stay headings and each member
    ///     becomes a bold entry whose anchor is the slug of the member text.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembers_MembersAreAnchoredEntries()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: types are still headings, the member is an anchored entry, and nothing is deeper than H3
        var operations = factory.GetWriter("", "api").Operations;
        var headings = operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(new HeadingOperation(3, "Widget"), headings);
        Assert.DoesNotContain(headings, h => h.Text == "GetValue()");
        Assert.Equal(3, headings.Max(h => h.Level));
        // textlint:disable-next-line
        Assert.Contains(new ParagraphOperation("<a id=\"getvalue\"></a>**GetValue()**"), operations);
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
    public void CppEmitterSingleFile_Emit_CompactMembersMemberLevelAboveH6_ThrowsWithoutOpeningWriter(int headingDepth, bool omitTitle)
    {
        // Arrange: a configuration whose type level (depth+2) is H7
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        var config = new EmitConfig
        {
            Format = OutputFormat.SingleFile,
            HeadingDepth = headingDepth,
            OmitTitle = omitTitle,
            CompactMembers = true,
        };

        // Act / Assert: the level is rejected and no writer was created
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext()));
        Assert.Empty(factory.Writers);
    }

    /// <summary>
    ///     Validates that members with the same name in different classes get the GitHub-numbered
    ///     anchors the default member headings would get (get, get-1, ...), so links still resolve.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembersRepeatedNames_GetNumberedAnchors()
    {
        // Arrange: two classes that each have get()
        static CppClass ClassWithGet(string name) => new(
            name,
            [],
            [],
            [new CppFunction("get", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Gets.", null, [], null))],
            [],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("A class.", null, [], null));
        var options = new CppGeneratorOptions { LibraryName = "Probe", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("probe", null);
        ns.Classes.Add(ClassWithGet("alpha"));
        ns.Classes.Add(ClassWithGet("beta"));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["probe"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the second get() is numbered as GitHub numbers the second "get()" heading
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("<a id=\"get\"></a>**get()**", paragraphs);
        Assert.Contains("<a id=\"get-1\"></a>**get()**", paragraphs);
    }

    /// <summary>
    ///     Validates that with compact members a member whose name has the slug of a later type heading
    ///     gets an anchor numbered past that heading, so every heading and anchor id on the page is unique.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMemberNamedLikeLaterType_AllIdsUnique()
    {
        // Arrange: class Alpha with a method beta(), and a later class Beta
        var doc = new CppDocComment("Documented.", null, [], null);
        var alpha = new CppClass(
            "Alpha",
            [],
            [],
            [new CppFunction("beta", "void", [], CppAccessibility.Public, false, false, false, false, false, false, null, doc)],
            [],
            [],
            [],
            false,
            false,
            null,
            doc);
        var beta = new CppClass("Beta", [], [], [], [], [], [], false, false, null, doc);
        var options = new CppGeneratorOptions { LibraryName = "Probe", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("probe", null);
        ns.Classes.Add(alpha);
        ns.Classes.Add(beta);
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["probe"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the type heading Beta keeps the id beta, so the earlier member entry takes beta-1
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, "Beta"), operations);
        Assert.Contains(new ParagraphOperation("<a id=\"beta-1\"></a>**beta()**"), operations);
    }

    /// <summary>
    ///     Validates that with compact members the <c>*</c> of a pointer parameter and of an operator
    ///     name is escaped in the entry text, so the entry renders literally, while each anchor keeps
    ///     the slug of the member text.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembersPointerAndOperator_EscapesEntryText()
    {
        // Arrange: a class whose members are spelled as clang spells them
        var doc = new CppDocComment("A member.", null, [], null);
        var buffer = new CppClass(
            "Buffer",
            [],
            [],
            [
                new CppFunction("set", "void", [new CppParameter("text", "const char *")], CppAccessibility.Public, false, false, false, false, false, false, null, doc),
                new CppFunction("operator*", "Buffer", [new CppParameter("count", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, doc),
            ],
            [],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("A buffer.", null, [], null));
        var options = new CppGeneratorOptions { LibraryName = "Probe", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("probe", null);
        ns.Classes.Add(buffer);
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["probe"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: each asterisk is escaped, and the ids are those of the default member headings
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        // textlint:disable-next-line
        Assert.Contains(@"<a id=""setconst-char-""></a>**set(const char \*)**", paragraphs);
        // textlint:disable-next-line
        Assert.Contains(@"<a id=""operatorint""></a>**operator\*(int)**", paragraphs);
    }

    /// <summary>Validates that the default configuration writes no explicit anchors, keeping the output unchanged.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_DefaultConfig_NoAnchorsEmitted()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: members are headings and no paragraph carries an anchor
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(4, "GetValue()"), operations);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("<a id=", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a class's visible using-declarations are listed as written under a Using Declarations
    ///     heading below the class's members, while a private one is omitted at the default visibility.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_UsingDeclarations_ListedInSection()
    {
        // Arrange: a class template with a documented public, an undocumented public, and a private using-declaration
        var derived = new CppClass("Derived", [], [], [], [], [], [], false, false, null, new CppDocComment("Derives.", null, [], null))
        {
            UsingDeclarations =
            [
                new CppUsingDeclaration("run", "using Base<T>::run;", CppAccessibility.Public, null, new CppDocComment("Runs the base.", null, [], null)),
                new CppUsingDeclaration("step", "using Base<T>::step;", CppAccessibility.Public, null, null),
                new CppUsingDeclaration("hidden", "using Base<T>::hidden;", CppAccessibility.Private, null, null),
            ],
        };
        var options = new CppGeneratorOptions { LibraryName = "Probe", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("probe", null);
        ns.Classes.Add(derived);
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["probe"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(4, "Using Declarations"));
        Assert.True(headingIndex >= 0);
        var table = Assert.IsType<TableOperation>(operations[headingIndex + 1]);
        Assert.Equal(["Declaration", CppEmitter.DescriptionColumnHeader], table.Headers);
        Assert.Equal(
            [["`using Base<T>::run;`", "Runs the base."], ["`using Base<T>::step;`", CppEmitter.NoDescriptionPlaceholder]],
            table.Rows);
    }
    /// <summary>
    ///     Validates that the single-file emitter completes its <c>api.md</c> page, with and without
    ///     compact members, so that the page is published.
    /// </summary>
    /// <param name="compactMembers">Whether member headings are written as compact entries.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CppEmitterSingleFile_Emit_ValidModel_CompletesPage(bool compactMembers)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = compactMembers }, new InMemoryContext());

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
    public void CppEmitterSingleFile_Emit_ValidModel_StartsWithDuplicateHeadingsDirective(bool compactMembers, bool omitTitle)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = compactMembers, OmitTitle = omitTitle, HeadingDepth = 2 };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the first block of api.md is the directive, and it appears once
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new ParagraphOperation("<!-- markdownlint-disable MD024 -->"), operations[0]);
        Assert.Single(operations, op => op is ParagraphOperation { Text: "<!-- markdownlint-disable MD024 -->" });
    }

    /// <summary>
    ///     Validates that single-file headings, member bullets, table cells, and the Returns paragraph escape
    ///     the Markdown-significant characters of C++ names and types, while a pipe is left for the table
    ///     writer and a using-declaration is written as a code span.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MarkdownSignificantSignatures_EscapesHeadingsListsAndCells()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildMarkdownSignificantModel();

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: headings render the names literally; the pipe operator is unchanged
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, @"Box\<int\>"), operations);
        Assert.Contains(new HeadingOperation(3, "operator|(Flags, Flags)"), operations);
        Assert.Contains(new HeadingOperation(3, @"take(Box\<int\> \*)"), operations);
        Assert.Contains(new HeadingOperation(4, @"operator\*(int \*)"), operations);

        // Assert: the member bullet and the Returns paragraph keep their asterisks literal
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(@"- **operator\*(int \*)**: Documented.", paragraphs);
        Assert.Contains(@"**Returns:** int \*", paragraphs);

        // Assert: table cells are escaped, and the using-declaration is a code span with a longer fence
        var cells = operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(@"Box\<int\> \*", cells);
        Assert.Contains(@"int \*", cells);
        Assert.Contains(@"\_None", cells);
        Assert.Contains("``using Base<T>::`odd`;``", cells);
    }

    /// <summary>
    ///     Validates that with compact members the entry of an escaped member keeps its escapes, and its anchor
    ///     is the GitHub slug of the rendered text, which equals the slug of the raw signature.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactEscapedMembers_AnchorIsSlugOfRenderedText()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildMarkdownSignificantModel();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());

        // Assert: the entry text is escaped once and the anchor is the slug of the raw signature
        var anchor = PageAnchorAllocator.Slug("operator*(int *)");
        Assert.Contains(
            new ParagraphOperation($@"<a id=""{anchor}""></a>**operator\*(int \*)**"),
            factory.GetWriter("", "api").Operations);
    }

    /// <summary>
    ///     Builds a namespace <c>testlib</c> whose names and types contain Markdown-significant characters: the
    ///     enum <c>Flags</c> with the value <c>_None</c>, the free functions <c>operator|(Flags, Flags)</c> and
    ///     <c>take(Box&lt;int&gt; *)</c>, the class <c>Ptrs</c> with the member <c>int *operator*(int *)</c>, the
    ///     class template <c>Box</c> and its specialization <c>Box&lt;int&gt;</c>, and the class template
    ///     <c>Derived</c> deriving from <c>Base&lt;T&gt;</c> with a using-declaration that contains a backtick.
    /// </summary>
    /// <returns>The emitter and the namespace declarations.</returns>
    private static (CppEmitter Emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> NsDecls, CppTypeLinkResolver Resolver) BuildMarkdownSignificantModel()
    {
        var doc = new CppDocComment("Documented.", null, [], null);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Enums.Add(new CppEnum("Flags", [new CppEnumValue("_None", doc), new CppEnumValue("Read", doc)], false, null, doc));
        ns.FreeFunctions.Add(new CppFunction(
            "operator|", "bool", [new CppParameter("a", "Flags"), new CppParameter("b", "Flags")], CppAccessibility.Public, false, false, false, false, false, false, null, doc));
        ns.FreeFunctions.Add(new CppFunction(
            "take", "void", [new CppParameter("p", "Box<int> *")], CppAccessibility.Public, false, false, false, false, false, false, null, doc));
        ns.Classes.Add(new CppClass(
            "Ptrs",
            [],
            [],
            [new CppFunction("operator*", "int *", [new CppParameter("b", "int *")], CppAccessibility.Public, false, false, false, false, false, false, null, doc)],
            [],
            [],
            [],
            false,
            false,
            null,
            doc));
        ns.Classes.Add(new CppClass("Box", [], [new CppTemplateParam("T")], [], [], [], [], false, false, null, doc));
        ns.Classes.Add(new CppClass("Box<int>", [], [], [], [], [], [], false, false, null, doc));
        ns.Classes.Add(new CppClass("Derived", [new CppBaseType("Base<T>")], [new CppTemplateParam("T")], [], [], [], [], false, false, null, doc)
        {
            UsingDeclarations = [new CppUsingDeclaration("odd", "using Base<T>::`odd`;", CppAccessibility.Public, null, doc)],
        });
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>A doc comment with details, a labeled section, an exception, a return value, and a see-also reference.</summary>
    private static readonly CppDocComment TaggedDoc = new("Resizes.", "Details.", [new CppParamDoc("size", "The size.")], "The old size.")
    {
        Exceptions = [new CppParamDoc("std::length_error", "When too large.")],
        ReturnValues = [new CppParamDoc("0", "Was empty.")],
        SeeAlso = ["shrink"],
        Sections = [new CppDocSection("Warning", "Not thread-safe.")],
    };

    /// <summary>Builds a model with a documented namespace, a class with a tagged method, and a tagged free function.</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildTaggedData()
    {
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("testlib", new CppDocComment("A test library.", "Library details.", [], null)
        {
            Sections = [new CppDocSection("Since", "2.0")],
        });
        ns.Classes.Add(new CppClass(
            "Widget",
            [],
            [],
            [new CppFunction("Resize", "int", [new CppParameter("size", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, TaggedDoc)],
            [],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("A widget.", null, [], null)));
        ns.FreeFunctions.Add(new CppFunction("Count", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Counts.", null, [], "The count.")));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Emits the tagged model as a single file and returns the texts of its operations in write order.</summary>
    /// <param name="config">The emit configuration.</param>
    /// <returns>One string per heading, paragraph, and table cell.</returns>
    private static List<string> EmitTagged(EmitConfig config)
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildTaggedData();
        new CppEmitterSingleFile(emitter, nsDecls, resolver).Emit(factory, config, new InMemoryContext());
        return factory.GetWriter("", "api").Operations.SelectMany(op => op switch
        {
            HeadingOperation h => [$"# {h.Text}"],
            ParagraphOperation p => [p.Text],
            TableOperation t => t.Headers.Concat(t.Rows.SelectMany(r => r)),
            _ => Enumerable.Empty<string>(),
        }).ToList();
    }

    /// <summary>Validates that a free function's section writes its <c>@return</c> text as a Returns line.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_FreeFunctionWithReturn_WritesReturnsLine()
    {
        // Arrange / Act
        var texts = EmitTagged(new EmitConfig { Format = OutputFormat.SingleFile });

        // Assert
        var heading = texts.IndexOf("# Count()");
        Assert.True(heading >= 0);
        Assert.Equal(["Counts.", "**Returns:** The count."], texts.Skip(heading + 1).Take(2));
    }

    /// <summary>
    ///     Validates that a member section writes every doc slot (details, labeled section, parameters, returns,
    ///     return values, exceptions, see also) in the shared order.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_MemberWithDocSections_WritesAllSections()
    {
        // Arrange / Act
        var texts = EmitTagged(new EmitConfig { Format = OutputFormat.SingleFile });

        // Assert
        var expectedOrder = new[] { "Details.", "> **Warning:** Not thread-safe.", "The size.", "**Returns:** The old size.", "Return Value", "Was empty.", "Exception", "std::length_error", "When too large.", "**See also:** `shrink`" };
        var heading = texts.IndexOf("# Resize(int)");
        Assert.True(heading >= 0);
        Assert.Equal(expectedOrder, texts.Skip(heading).Where(expectedOrder.Contains));
    }

    /// <summary>
    ///     Validates that with compact members a member entry still writes every doc slot, after the anchored
    ///     bold entry that replaces its heading.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_CompactMembersWithDocSections_WritesSectionsUnderEntry()
    {
        // Arrange / Act
        var texts = EmitTagged(new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true });

        // Assert
        var entry = texts.FindIndex(t => t.Contains("**Resize(int)**", StringComparison.Ordinal));
        Assert.True(entry >= 0);
        var after = texts.Skip(entry).ToList();
        Assert.Contains("> **Warning:** Not thread-safe.", after);
        Assert.Contains("**Returns:** The old size.", after);
        Assert.Contains("When too large.", after);
        Assert.Contains("**See also:** `shrink`", after);
    }

    /// <summary>Validates that a namespace's doc comment is written in full under its heading, without a placeholder.</summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_NamespaceDoc_WritesDocUnderHeading()
    {
        // Arrange / Act
        var texts = EmitTagged(new EmitConfig { Format = OutputFormat.SingleFile });

        // Assert
        var heading = texts.IndexOf("# testlib");
        Assert.Equal(["A test library.", "Library details.", "> **Since:** 2.0", "# Widget"], texts.Skip(heading + 1).Take(4));
    }

    /// <summary>
    ///     Validates that the global namespace section is headed <c>(global namespace)</c> and its declarations are
    ///     written unqualified, while a real namespace named <c>global</c> keeps its own heading and qualifier.
    /// </summary>
    [Fact]
    public void CppEmitterSingleFile_Emit_GlobalNamespace_WritesGlobalNamespaceHeadingAndUnqualifiedSignatures()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var globalNs = new CppEmitter.NamespaceDeclarations(CppEmitter.GlobalNamespaceDisplayName, null, string.Empty);
        globalNs.FreeFunctions.Add(new CppFunction("c_api", "int", [new CppParameter("x", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        globalNs.Classes.Add(new CppClass("Widget", [], [], [new CppFunction("size", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, null)], [], [], [], false, false, null, null));
        var named = new CppEmitter.NamespaceDeclarations("global");
        named.FreeFunctions.Add(new CppFunction("in_global", "void", [], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal)
        {
            [CppEmitter.GlobalNamespaceKey] = globalNs,
            ["global"] = named,
        };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));

        // Act
        new CppEmitterSingleFile(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver)
            .Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(2, "(global namespace)"), operations);
        Assert.Contains(new HeadingOperation(2, "global"), operations);
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains("int c_api(int x)", signatures);
        Assert.Contains("// Widget::size\nint size()", signatures);
        Assert.Contains("void global::in_global()", signatures);
    }
}
