// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections.Generic;
using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Unit tests for <see cref="CppEmitterGradualDisclosure"/>.</summary>
public partial class CppEmitterGradualDisclosureTests
{
    /// <summary>Matches a Markdown link destination ending in <c>.md</c>.</summary>
    [GeneratedRegex(@"\]\(([^)]+\.md)\)")]
    private static partial Regex LinkPattern();

    /// <summary>Builds a representative synthetic API model without invoking clang.</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildRichData()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };

        var widget = new CppClass(
            "Widget",
            [],
            [],
            [
                new CppFunction("GetValue", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Gets the current value.", null, [], null)),
                new CppFunction("operator+", "Widget", [new CppParameter("other", "Widget")], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Adds widgets.", null, [], "Combined widget.")),
            ],
            [],
            [
                new CppClass("Nested", [], [], [], [], [], [], false, false, null, new CppDocComment("Nested widget type.", null, [], null)),
            ],
            [
                new CppTypeAlias("size_type", "std::size_t", false, null, new CppDocComment("Widget size alias.", null, [], null)),
            ],
            false,
            false,
            null,
            new CppDocComment("A widget.", null, [], null));

        var collisionClass = new CppClass(
            "CaseCollisionClass",
            [],
            [],
            [
                new CppFunction("Name", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Gets the name.", null, [], null)),
            ],
            [
                new CppField("name", "int", CppAccessibility.Public, false, false, null, new CppDocComment("The stored name.", null, [], null)),
            ],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("Collision fixture.", null, [], null));

        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", new CppDocComment("A test library.", null, [], null));
        ns.Classes.Add(widget);
        ns.Classes.Add(collisionClass);
        ns.Enums.Add(new CppEnum("Color", [new CppEnumValue("Red", new CppDocComment("Red.", null, [], null))], false, null, new CppDocComment("Color options.", null, [], null)));
        ns.TypeAliases.Add(new CppTypeAlias("widget_id_t", "int", false, null, new CppDocComment("Widget identifier.", null, [], null)));
        ns.FreeFunctions.Add(new CppFunction("MakeWidget", "Widget", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Creates a widget.", null, [], "A widget.")));
        ns.FreeFunctions.Add(new CppFunction("operator<<", "std::ostream &", [new CppParameter("stream", "std::ostream &"), new CppParameter("widget", "Widget")], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Streams a widget.", null, [], "The stream.")));
        nsDecls["testlib"] = ns;

        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "testlib::Widget", "testlib/Widget" },
            { "testlib::Color", "testlib/Color" },
            { "testlib::widget_id_t", "testlib/widget_id_t" },
            { "testlib::Widget::Nested", "testlib/Widget/Nested" },
            { "testlib::Widget::size_type", "testlib/Widget/size_type" },
        });

        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Builds an emitter with no namespaces so the api page fallback path can be verified.</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildEmptyData()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "EmptyLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Validates that the gradual-disclosure emitter creates the api index page.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MinimalData_CreatesApiIndexPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"));
    }

    /// <summary>
    ///     Validates that the headings of a Markdown landing text move below the api index title, keep
    ///     their relative levels, and that the namespace table then gets a heading of its own.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_LandingTextWithHeadings_DemotedAndNamespacesHeadingAdded()
    {
        // Arrange: a README-style landing text that starts at #, with a # line in a code fence
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();
        emitter.Options.Description = "# TestLib\n\n```sh\n# build\n```\n\n## Usage\n\nUse it.";

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: title, the text with its headings one level down, then ## Namespaces and the table
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new HeadingOperation(1, "TestLib API Reference"), operations[0]);
        Assert.Equal(new HeadingOperation(2, "TestLib"), operations[1]);
        Assert.Equal(new ParagraphOperation("```sh\n# build\n```"), operations[2]);
        Assert.Equal(new HeadingOperation(3, "Usage"), operations[3]);
        Assert.Equal(new ParagraphOperation("Use it."), operations[4]);
        Assert.Equal(new HeadingOperation(2, "Namespaces"), operations[5]);
        Assert.IsType<TableOperation>(operations[6]);
    }

    /// <summary>
    ///     Validates that a plain landing text is written as one unchanged paragraph and adds no
    ///     Namespaces heading.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_PlainLandingText_UnchangedWithoutNamespacesHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();
        emitter.Options.Description = "A *small* library.";

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new ParagraphOperation("A *small* library."), operations[1]);
        Assert.IsType<TableOperation>(operations[2]);
        Assert.DoesNotContain(new HeadingOperation(2, "Namespaces"), operations);
    }

    /// <summary>
    ///     Validates that a namespace doc file is written on the namespace page in place of the doc
    ///     comment, with its headings demoted to start at level 2 and its code fence unchanged, before
    ///     the headed declaration tables, and that its first prose paragraph is the api index description.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NamespaceFile_WrittenOnPageAndSummaryInIndex()
    {
        // Arrange: the file replaces the namespace's doc comment ("A test library.")
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();
        nsDecls["testlib"].File = MarkdownFragment.Parse("# Overview\n\nThe *test* library.\n\n# Build\n\n```sh\n# make\n```");

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: page heading, then the text, then the Types section
        var page = factory.GetWriter("", "testlib").Operations;
        MarkdownOperation[] expected =
        [
            new HeadingOperation(2, "Overview"),
            new ParagraphOperation("The *test* library."),
            new HeadingOperation(2, "Build"),
            new ParagraphOperation("```sh\n# make\n```"),
            new HeadingOperation(2, "Types"),
        ];
        Assert.Equal(expected, page.Skip(1).Take(expected.Length));
        Assert.DoesNotContain(page.OfType<ParagraphOperation>(), p => p.Text.Contains("A test library.", StringComparison.Ordinal));
        var row = factory.GetWriter("", "api").Operations.OfType<TableOperation>().First().Rows.Single();
        Assert.Equal("The *test* library.", row[^1]);
    }

    /// <summary>Validates that the gradual-disclosure emitter creates a namespace page.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MinimalData_CreatesNamespacePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "testlib"));
    }

    /// <summary>Validates that the gradual-disclosure emitter creates a type page for Widget.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MinimalData_CreatesTypePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib", "Widget"));
    }

    /// <summary>Validates that the api index page heading contains the library name.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MinimalData_ApiIndexContainsLibraryNameHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("TestLib", StringComparison.Ordinal));
    }

    /// <summary>Validates that a method detail page is written for a regular class member.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MethodMember_CreatesMemberDetailPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib/Widget", "GetValue"));
    }

    /// <summary>Validates that a free-function detail page is written under the namespace folder.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FreeFunction_CreatesFreeFunctionPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib", "MakeWidget"));
    }

    /// <summary>Validates that enum declarations receive their own detail pages.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_Enum_CreatesEnumPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib", "Color"));
    }

    /// <summary>Validates that type aliases receive their own detail pages.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_TypeAlias_CreatesTypeAliasPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib", "widget_id_t"));
        Assert.True(factory.HasWriter("testlib/Widget", "size_type"));
    }

    /// <summary>Validates that class-scoped type aliases receive their own detail pages under the owning class folder.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ClassScopedTypeAlias_CreatesAliasPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: class-scoped alias page at {namespace}/{TypeName}/{AliasName}
        Assert.True(factory.HasWriter("testlib/Widget", "size_type"));
    }

    /// <summary>Validates that nested classes receive pages under their parent class folder.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NestedClass_CreatesNestedClassPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib/Widget", "Nested"));
    }

    /// <summary>Validates that members differing only by case get distinct pages; the first in ordinal order keeps the plain name.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_CaseTwinMembers_GetDistinctPages()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib/CaseCollisionClass", "Name"));
        Assert.True(factory.HasWriter("testlib/CaseCollisionClass", "name-2"));
        Assert.False(factory.HasWriter("testlib/CaseCollisionClass", "name"));
    }

    /// <summary>
    ///     Emits a namespace that holds one documented concept and returns the in-memory output.
    /// </summary>
    /// <returns>The factory holding the generated pages.</returns>
    private static InMemoryMarkdownWriterFactory EmitConceptData()
    {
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
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>
    ///     Emits a namespace that holds one documented <c>inline constexpr</c> variable and returns the
    ///     in-memory output.
    /// </summary>
    /// <returns>The factory holding the generated pages.</returns>
    private static InMemoryMarkdownWriterFactory EmitVariableData()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Variables.Add(new CppVariable(
            "max_widgets",
            "const int",
            [],
            true,
            true,
            null,
            "16",
            false,
            null,
            new CppDocComment("The widget limit.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>
    ///     Validates that a public nested enum gets a page in its class folder, with the class-qualified
    ///     name, and that the type page lists it in an Enums table.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NestedEnum_CreatesEnumPageInClassFolder()
    {
        // Arrange: a class with one documented nested enum
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        var mode = new CppEnum("Mode", [new CppEnumValue("Fast", null)], false, null, new CppDocComment("Run modes.", null, [], null));
        ns.Classes.Add(new CppClass("Runner", [], [], [], [], [], [], false, false, null, null) { Enums = [mode] });
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var enumPage = factory.GetWriter("testlib/Runner", "Mode");
        Assert.Contains(enumPage.Operations.OfType<SignatureOperation>(), s => s.Code == "// testlib::Runner::Mode\nenum Mode");
        var typePage = factory.GetWriter("testlib", "Runner");
        Assert.Contains(typePage.Operations.OfType<HeadingOperation>(), h => h.Text == "Enums");
        Assert.Contains(typePage.Operations.OfType<TableOperation>().SelectMany(t => t.Rows), r => r[0] == "[Mode](Runner/Mode.md)" && r[1] == "Run modes.");
    }

    /// <summary>
    ///     Builds the inline namespace <c>testlib::v1</c> holding the class template <c>Array</c> (with the nested
    ///     struct <c>Node</c>) and the scoped enumeration <c>Mode</c>, both located in <c>fixtures/decl.h</c>.
    /// </summary>
    /// <returns>The emitter, the namespace declarations, and the resolver.</returns>
    internal static (CppEmitter Emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> NsDecls, CppTypeLinkResolver Resolver) BuildDeclarationData()
    {
        var location = new CppSourceLocation(Path.Join(FixturePaths.GetFixtureNamespaceDir(), "decl.h"), 1);
        var doc = new CppDocComment("Documented.", null, [], null);
        var node = new CppClass("Node", [], [], [], [], [], [], false, false, location, doc) { ClassKey = "struct" };
        var array = new CppClass(
            "Array",
            [new CppBaseType("Base<Array>")],
            [new CppTemplateParam("T") { Declaration = "typename T" }, new CppTemplateParam("N") { Declaration = "std::size_t N = 4" }],
            [],
            [],
            [node],
            [],
            false,
            true,
            location,
            doc);
        var mode = new CppEnum(
            "Mode",
            [new CppEnumValue("Off", doc), new CppEnumValue("On", doc) { Initializer = "0x10" }],
            false,
            location,
            doc)
        { ScopedKeyword = "class", UnderlyingType = "unsigned char" };
        var ns = new CppEmitter.NamespaceDeclarations("testlib::v1", doc) { IsInline = true };
        ns.Classes.Add(array);
        ns.Enums.Add(mode);
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib.v1"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>
    ///     Validates that a type page shows the qualified name, the <c>#include</c>, the template header, and the
    ///     declaration line with the class key, <c>final</c>, and the bases as written, in that order, also for a
    ///     nested struct.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ClassPage_ShowsDeclarationLineAfterInclude()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildDeclarationData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Equal(
            "// testlib::v1::Array<T, N>\n#include \"fixtures/decl.h\"\ntemplate <typename T, std::size_t N = 4>\nclass Array final : Base<Array>",
            Assert.Single(factory.GetWriter("testlib.v1", "Array").Operations.OfType<SignatureOperation>()).Code);
        Assert.Equal(
            "// testlib::v1::Array::Node\n#include \"fixtures/decl.h\"\nstruct Node",
            Assert.Single(factory.GetWriter("testlib.v1/Array", "Node").Operations.OfType<SignatureOperation>()).Code);
    }

    /// <summary>
    ///     Validates that an enum page shows the declaration line after the <c>#include</c>, and each enumerator with
    ///     its initializer as written in the values table.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_EnumPage_ShowsDeclarationAndInitializers()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildDeclarationData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var page = factory.GetWriter("testlib.v1", "Mode");
        Assert.Equal(
            "// testlib::v1::Mode\n#include \"fixtures/decl.h\"\nenum class Mode : unsigned char",
            Assert.Single(page.Operations.OfType<SignatureOperation>()).Code);
        Assert.Equal(["Off", "On = 0x10"], page.Operations.OfType<TableOperation>().Single().Rows.Select(r => r[0]));
    }

    /// <summary>Validates that the page of an inline namespace says that its declarations are also members of the enclosing namespace.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_InlineNamespace_WritesInlineNote()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildDeclarationData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var paragraphs = factory.GetWriter("", "testlib.v1").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Equal("Inline namespace: its declarations are also members of `testlib`.", paragraphs[0]);
    }

    /// <summary>
    ///     Validates that the namespace Types table lists each class template specialization right after
    ///     its primary template, even when another class (<c>traits2</c>) sorts between them by raw name.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_Specializations_FollowTheirPrimaryInTypesTable()
    {
        // Arrange: declaration order puts traits2 between the primary and its specializations
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass("traits", [], [new CppTemplateParam("T")], [], [], [], [], false, false, null, null));
        ns.Classes.Add(new CppClass("traits2", [], [], [], [], [], [], false, false, null, null));
        ns.Classes.Add(new CppClass("traits<int>", [], [], [], [], [], [], false, false, null, null) { IsSpecialization = true });
        ns.Classes.Add(new CppClass("traits<T *>", [], [new CppTemplateParam("T")], [], [], [], [], false, false, null, null) { IsSpecialization = true });
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: primary, its specializations (ordinal), then traits2
        var typesTable = factory.GetWriter("", "testlib").Operations.OfType<TableOperation>().First();
        Assert.Equal(
            ["[traits](testlib/traits.md)", @"[traits\<T \*\>](testlib/traits{T_}.md)", @"[traits\<int\>](testlib/traits{int}.md)", "[traits2](testlib/traits2.md)"],
            typesTable.Rows.Select(r => r[0]));
    }

    /// <summary>Validates that a namespace-scope variable receives its own page with its declaration and summary.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_Variable_CreatesVariablePage()
    {
        // Arrange / Act
        var factory = EmitVariableData();

        // Assert
        var writer = factory.GetWriter("testlib", "max_widgets");
        Assert.Equal("max_widgets", writer.Operations.OfType<HeadingOperation>().First().Text);
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code == "// testlib::max_widgets\ninline constexpr int max_widgets = 16;");
        Assert.Contains(writer.Operations.OfType<ParagraphOperation>(), p => p.Text == "The widget limit.");
    }

    /// <summary>Validates that the namespace page lists a variable in a Variables table with its type.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_Variable_NamespacePageListsVariable()
    {
        // Arrange / Act
        var factory = EmitVariableData();

        // Assert
        var writer = factory.GetWriter("", "testlib");
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "Variables");
        var rows = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(rows, row => row[0] == "[max_widgets](testlib/max_widgets.md)" && row[1] == "const int" && row[2] == "The widget limit.");
    }

    /// <summary>Validates that a namespace-level concept receives its own page with its declaration and summary.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_Concept_CreatesConceptPage()
    {
        // Arrange / Act
        var factory = EmitConceptData();

        // Assert: the concept page holds the heading, the full declaration, and the summary
        var writer = factory.GetWriter("testlib", "Small");
        Assert.Equal("Small", writer.Operations.OfType<HeadingOperation>().First().Text);
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("// testlib::Small\ntemplate <typename T>\nconcept Small = sizeof(T) <= 8;", StringComparison.Ordinal));
        Assert.Contains(writer.Operations.OfType<ParagraphOperation>(), p => p.Text == "Satisfied by small types.");
    }

    /// <summary>Validates that the namespace page lists a concept in a Concepts table linking to its page.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_Concept_NamespacePageListsConcept()
    {
        // Arrange / Act
        var factory = EmitConceptData();

        // Assert: a Concepts table row links to the concept page and shows its summary
        var writer = factory.GetWriter("", "testlib");
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "Concepts");
        var rows = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(rows, row => row[0] == "[Small](testlib/Small.md)" && row[1] == "Satisfied by small types.");
    }

    /// <summary>
    ///     Validates that a concept whose source text could not be recovered still gets a page whose
    ///     declaration shows the synthesized template header and <c>...</c> for the constraint.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ConceptWithoutSourceText_ShowsPlaceholderConstraint()
    {
        // Arrange: a concept as the parser models it when the header text is unreadable — a template
        // header synthesized from the parameter names and no constraint expression
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Concepts.Add(new CppConcept(
            "Convertible",
            [new CppTemplateParam("From"), new CppTemplateParam("To")],
            "template <typename From, typename To>",
            null,
            false,
            null,
            new CppDocComment("Satisfied when From converts to To.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var emitter = new CppEmitter(options, nsDecls, resolver);

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the concept page shows the synthesized header and the placeholder constraint
        var writer = factory.GetWriter("testlib", "Convertible");
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains(
                "// testlib::Convertible\ntemplate <typename From, typename To>\nconcept Convertible = ...;",
                StringComparison.Ordinal));
        Assert.Contains(writer.Operations.OfType<ParagraphOperation>(), p => p.Text == "Satisfied when From converts to To.");
    }

    /// <summary>
    ///     Validates that a field with a non-null <see cref="CppField.Value"/> (a simple-literal
    ///     constexpr initializer) renders <c>= value</c> in its signature block.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FieldWithLiteralValue_SignatureContainsValue()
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
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the field's signature block includes the literal value
        var writer = factory.GetWriter("testlib/Limits", "MaxCount");
        var signatures = writer.Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code.Contains("MaxCount = 42;", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a field with a <see langword="null"/> <see cref="CppField.Value"/> (e.g. a
    ///     computed expression that was deliberately not folded) renders no <c>=</c> in its signature.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FieldWithoutValue_SignatureContainsNoEquals()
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
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the field's signature block has no "=" since no literal value was resolved
        var writer = factory.GetWriter("testlib/Limits", "ComputedLimit");
        var signatures = writer.Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => s.Code.Contains("ComputedLimit;", StringComparison.Ordinal));
        Assert.DoesNotContain(signatures, s => s.Code.Contains('='));
    }

    /// <summary>Emits one documented class whose fields have the given types and returns the factory.</summary>
    /// <param name="fields">The field names and types, as clang reports the types.</param>
    /// <returns>The factory holding the emitted pages.</returns>
    private static InMemoryMarkdownWriterFactory EmitFieldTypes(params (string Name, string Type)[] fields)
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
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>
    ///     Validates that a function-pointer field's page shows the name inside the declarator
    ///     (<c>void (*callback)(int);</c>), not after the type spelling.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FunctionPointerField_NameInsideDeclarator()
    {
        // Arrange / Act
        var factory = EmitFieldTypes(("callback", "void (*)(int)"));

        // Assert
        var signature = Assert.Single(factory.GetWriter("testlib/Holder", "callback").Operations.OfType<SignatureOperation>());
        Assert.Equal("// testlib::Holder::callback\nvoid (*callback)(int);", signature.Code);
    }

    /// <summary>Validates that an array field's page shows the name before the bounds (<c>int values[4];</c>).</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ArrayField_NameBeforeBounds()
    {
        // Arrange / Act
        var factory = EmitFieldTypes(("values", "int[4]"));

        // Assert
        var signature = Assert.Single(factory.GetWriter("testlib/Holder", "values").Operations.OfType<SignatureOperation>());
        Assert.Equal("// testlib::Holder::values\nint values[4];", signature.Code);
    }

    /// <summary>
    ///     Emits a free function <c>on_change</c> with a function-pointer parameter and a class <c>Holder</c>
    ///     whose method <c>fill</c> takes a reference to an array and a member-function pointer, and returns the
    ///     factory.
    /// </summary>
    /// <returns>The factory holding the emitted pages.</returns>
    private static InMemoryMarkdownWriterFactory EmitDeclaratorParameters()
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
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>
    ///     Validates that a free function's page shows a function-pointer parameter with its name inside the
    ///     declarator (<c>void (*cb)(int)</c>), while the Parameters table shows the type alone.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FunctionPointerParameter_NameInsideDeclarator()
    {
        // Arrange / Act
        var writer = EmitDeclaratorParameters().GetWriter("testlib", "on_change");

        // Assert
        var signature = Assert.Single(writer.Operations.OfType<SignatureOperation>());
        Assert.Equal("// testlib::on_change\nvoid on_change(void (*cb)(int))", signature.Code);
        Assert.Contains(writer.Operations.OfType<TableOperation>(), t => t.Rows.Any(r => r[0] == "cb" && r[1] == @"void (\*)(int)"));
    }

    /// <summary>
    ///     Validates that a method's page shows a reference-to-array and a member-function-pointer parameter with
    ///     their names inside the declarators (<c>int (&amp;values)[4]</c>, <c>void (testlib::Holder::*handler)(int)</c>).
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ArrayReferenceAndMemberPointerParameters_NameInsideDeclarator()
    {
        // Arrange / Act
        var writer = EmitDeclaratorParameters().GetWriter("testlib/Holder", "fill");

        // Assert
        var signature = Assert.Single(writer.Operations.OfType<SignatureOperation>());
        Assert.Equal("// testlib::Holder::fill\nvoid fill(int (&values)[4], void (testlib::Holder::*handler)(int))", signature.Code);
    }

    /// <summary>
    ///     Emits a free function <c>get_handler</c> returning a function pointer, two overloads of <c>log</c> (one
    ///     variadic), and a class <c>Widget</c> with a const conversion function, a variadic constructor, and two
    ///     overloads of <c>Log</c> (one variadic), and returns the factory.
    /// </summary>
    /// <returns>The factory holding the emitted pages.</returns>
    private static InMemoryMarkdownWriterFactory EmitSignatureShapes()
    {
        var doc = new CppDocComment("A function.", null, [], null);
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.FreeFunctions.Add(new CppFunction(
            "get_handler", "void (*)(int)", [new CppParameter("id", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, doc));
        ns.FreeFunctions.Add(new CppFunction(
            "log", "void", [new CppParameter("fmt", "const char *")], CppAccessibility.Public, false, false, false, false, false, false, null, doc));
        ns.FreeFunctions.Add(new CppFunction(
            "log", "void", [new CppParameter("fmt", "const char *")], CppAccessibility.Public, false, false, false, true, false, false, null, doc));
        CppFunction[] members =
        [
            new("Widget", "void", [new CppParameter("level", "int", "0")], CppAccessibility.Public, false, false, true, true, false, false, null, doc),
            new("Log", "void", [new CppParameter("format", "const char *")], CppAccessibility.Public, false, false, false, false, false, false, null, doc),
            new("Log", "void", [new CppParameter("format", "const char *")], CppAccessibility.Public, false, false, false, true, false, false, null, doc),
            new("operator bool", "bool", [], CppAccessibility.Public, false, false, false, false, false, false, null, doc)
            {
                Qualifiers = "const noexcept",
                IsConversion = true,
            },
        ];
        ns.Classes.Add(new CppClass("Widget", [], [], members, [], [], [], false, false, null, new CppDocComment("A widget.", null, [], null)));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>
    ///     Validates that the page of a free function returning a function pointer shows the name and parameters
    ///     inside the return declarator, and that its Returns section and the namespace Functions table show the
    ///     return type as an abstract declarator without an External Types entry.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FunctionPointerReturn_NameInsideReturnDeclarator()
    {
        // Arrange / Act
        var factory = EmitSignatureShapes();

        // Assert: the signature and Returns section of the function page
        var page = factory.GetWriter("testlib", "get_handler").Operations;
        Assert.Equal("// testlib::get_handler\nvoid (*get_handler(int id))(int)", Assert.Single(page.OfType<SignatureOperation>()).Code);
        Assert.Contains(page.OfType<ParagraphOperation>(), p => p.Text == @"void (\*)(int)");

        // Assert: the Returns cell of the namespace page, and no External Types section
        var nsPage = factory.GetWriter(string.Empty, "testlib").Operations;
        Assert.Contains(nsPage.OfType<TableOperation>(), t => t.Rows.Any(r => r[0].Contains("get_handler", StringComparison.Ordinal) && r[1] == @"void (\*)(int)"));
        Assert.DoesNotContain(nsPage.OfType<HeadingOperation>(), h => h.Text == "External Types");
    }

    /// <summary>
    ///     Validates that the overload headings of a variadic free function, and the link texts of a variadic
    ///     constructor and method, end their parameter-type lists with <c>...</c>.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_VariadicOverloads_LinkTextListsEllipsis()
    {
        // Arrange / Act
        var factory = EmitSignatureShapes();

        // Assert: free-function overload headings and signatures
        var logPage = factory.GetWriter("testlib", "log").Operations;
        Assert.Contains(logPage.OfType<HeadingOperation>(), h => h.Text == @"log(const char \*)");
        Assert.Contains(logPage.OfType<HeadingOperation>(), h => h.Text == @"log(const char \*, ...)");
        Assert.Contains(logPage.OfType<SignatureOperation>(), s => s.Code.EndsWith("void log(const char *fmt, ...)", StringComparison.Ordinal));

        // Assert: constructor and method link texts on the type page
        var rows = factory.GetWriter("testlib", "Widget").Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(rows, r => r.StartsWith("[Widget(int, ...)]", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.StartsWith(@"[Log(const char \*, ...)]", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.StartsWith(@"[Log(const char \*)]", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a conversion function is written on the class operators page, with a heading listing its
    ///     (empty) parameter types and a signature without a return type.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ConversionFunction_OnOperatorsPageWithoutReturnType()
    {
        // Arrange / Act
        var operations = EmitSignatureShapes().GetWriter("testlib/Widget", "operators").Operations;

        // Assert
        Assert.Contains(operations.OfType<HeadingOperation>(), h => h.Text == "operator bool() const");
        Assert.Contains(operations.OfType<SignatureOperation>(), s => s.Code == "// testlib::Widget::operator bool\noperator bool() const noexcept");
    }

    /// <summary>
    ///     Validates that a member function template's page shows its template header before the signature
    ///     and a Template Parameters table with the <c>@tparam</c> description.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MemberFunctionTemplate_ShowsHeaderAndTemplateParameters()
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
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("testlib/Holder", "as").Operations;
        Assert.Equal("// testlib::Holder::as\ntemplate <typename T>\nT as()", Assert.Single(operations.OfType<SignatureOperation>()).Code);
        Assert.Contains(new HeadingOperation(2, "Template Parameters"), operations);
        Assert.Contains(operations.OfType<TableOperation>(), t => t.Rows.Any(r => r[0] == "T" && r[1] == "The target type."));
    }

    /// <summary>
    ///     Validates that the Nested Classes table of a type page lists each specialization of a member class
    ///     template right after its primary template, ahead of a nested class whose raw name sorts between them.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NestedSpecializations_FollowTheirPrimary()
    {
        // Arrange: a class with a member class template, a specialization, and a nested class named inner2
        static CppClass Nested(string name, bool isSpecialization = false) =>
            new(name, [], [], [], [], [], [], false, false, null, new CppDocComment("Nested.", null, [], null)) { IsSpecialization = isSpecialization };
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(new CppClass("Host", [], [], [], [], [Nested("inner<int>", true), Nested("inner2"), Nested("inner")], [], false, false, null, new CppDocComment("Hosts.", null, [], null)));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));

        // Act
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("testlib", "Host").Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(2, "Nested Classes"));
        var table = Assert.IsType<TableOperation>(operations[headingIndex + 1]);
        Assert.Equal(
            ["[inner](Host/inner.md)", @"[inner\<int\>](Host/inner{int}.md)", "[inner2](Host/inner2.md)"],
            table.Rows.Select(r => r[0]));
    }

    /// <summary>
    ///     Validates that a class's visible using-declarations are listed as written in a Using Declarations table on
    ///     its type page, even when the class has no other members, while a private one is omitted at the default
    ///     visibility.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_UsingDeclarations_ListedInTable()
    {
        // Arrange: a class template whose only members are a documented public, an undocumented public, and a private using-declaration
        var derived = new CppClass("Derived", [], [], [], [], [], [], false, false, null, new CppDocComment("Derives.", null, [], null))
        {
            UsingDeclarations =
            [
                new CppUsingDeclaration("run", "using Base<T>::run;", CppAccessibility.Public, null, new CppDocComment("Runs the base.", null, [], null)),
                new CppUsingDeclaration("step", "using Base<T>::step;", CppAccessibility.Public, null, null),
                new CppUsingDeclaration("hidden", "using Base<T>::hidden;", CppAccessibility.Private, null, null),
            ],
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("testlib", null);
        ns.Classes.Add(derived);
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));

        // Act
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("testlib", "Derived").Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(2, "Using Declarations"));
        Assert.True(headingIndex >= 0);
        var table = Assert.IsType<TableOperation>(operations[headingIndex + 1]);
        Assert.Equal(["Declaration", CppEmitter.DescriptionColumnHeader], table.Headers);
        Assert.Equal(
            [["`using Base<T>::run;`", "Runs the base."], ["`using Base<T>::step;`", CppEmitter.NoDescriptionPlaceholder]],
            table.Rows);
    }

    /// <summary>Validates that class-scoped operators are grouped onto a shared operators page.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ClassOperators_CreatesOperatorsPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("testlib/Widget", "operators"));
    }

    /// <summary>Validates that api.md emits a fallback paragraph when no namespaces are present.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_EmptyNamespaces_ApiPageContainsFallbackParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildEmptyData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("No public API declarations found.", paragraphs);
    }

    /// <summary>Validates that namespace-level operators are grouped onto a shared namespace operators page.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NamespaceOperators_CreatesOperatorsPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act: BuildRichData() includes a namespace-level operator<< in the testlib namespace
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: namespace operators are written to {namespace}/operators.md
        Assert.True(factory.HasWriter("testlib", "operators"));
    }

    /// <summary>Builds synthetic data whose names are illegal or reserved on Windows (no clang required).</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildIllegalNameData()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };

        var fooInt = new CppClass(
            "Foo<int>",
            [],
            [],
            [
                new CppFunction("Get", "Aux", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Gets.", null, [], null)),
                new CppFunction("Name", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Gets the name.", null, [], null)),
                new CppFunction("operator+", "int", [new CppParameter("o", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Adds.", null, [], null)),
            ],
            [
                new CppField("name", "int", CppAccessibility.Public, false, false, null, new CppDocComment("Stored.", null, [], null)),
            ],
            [
                new CppClass("Aux", [], [], [], [], [], [], false, false, null, new CppDocComment("Nested aux.", null, [], null)),
            ],
            [
                new CppTypeAlias("a:b", "int", false, null, new CppDocComment("Odd alias.", null, [], null)),
            ],
            false,
            false,
            null,
            new CppDocComment("A template instance.", null, [], null));

        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", new CppDocComment("A test library.", null, [], null));
        ns.Classes.Add(fooInt);
        ns.Classes.Add(new CppClass("Aux", [], [], [], [], [], [], false, false, null, new CppDocComment("Reserved name.", null, [], null)));
        ns.Enums.Add(new CppEnum("CON", [new CppEnumValue("Red", new CppDocComment("Red.", null, [], null))], false, null, new CppDocComment("Reserved enum.", null, [], null)));
        ns.TypeAliases.Add(new CppTypeAlias("a:b", "Aux", false, null, new CppDocComment("Odd alias.", null, [], null)));
        ns.FreeFunctions.Add(new CppFunction("operator<<", "int", [new CppParameter("w", "Aux")], CppAccessibility.Public, false, false, false, false, false, false, null, new CppDocComment("Streams.", null, [], null)));
        nsDecls["testlib"] = ns;

        // A second namespace whose key is a reserved device name
        var auxNs = new CppEmitter.NamespaceDeclarations("aux", new CppDocComment("Reserved namespace.", null, [], null));
        auxNs.Classes.Add(new CppClass("Plain", [], [], [], [], [], [], false, false, null, new CppDocComment("Plain.", null, [], null)));
        nsDecls["aux"] = auxNs;

        var resolver = new CppTypeLinkResolver(CppNames.Build(nsDecls).BuildKnownTypes(nsDecls));

        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Emits the illegal-name data set; the in-memory factory does not validate, so tests assert legality.</summary>
    private static InMemoryMarkdownWriterFactory EmitIllegalNames()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildIllegalNameData();
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Validates that every folder and file segment written for illegal C++ names is legal on Windows and Linux.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_IllegalAndReservedNames_AllWrittenSegmentsAreLegal()
    {
        // Arrange / Act
        var factory = EmitIllegalNames();

        // Assert: the in-memory factory does not validate, so check each recorded key explicitly
        Assert.NotEmpty(factory.Writers);
        foreach (var key in factory.Writers.Keys)
        {
            foreach (var segment in key.Split('/'))
            {
                Assert.True(FileNameRules.IsLegalSegment(segment), $"Illegal segment '{segment}' in '{key}'");
            }
        }
    }

    /// <summary>Validates that template, reserved, and namespace pages are created at their approved paths.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_IllegalAndReservedNames_PagesUseApprovedPaths()
    {
        // Arrange / Act
        var factory = EmitIllegalNames();

        // Assert
        Assert.True(factory.HasWriter("testlib", "Foo{int}"));
        Assert.True(factory.HasWriter("testlib", "Aux_"));
        Assert.True(factory.HasWriter("testlib", "CON_"));
        Assert.True(factory.HasWriter("testlib", "a_b"));
        Assert.True(factory.HasWriter("testlib/Foo{int}", "Get"));
        Assert.True(factory.HasWriter("testlib/Foo{int}", "Name"));
        Assert.True(factory.HasWriter("testlib/Foo{int}", "name-2"));
        Assert.False(factory.HasWriter("testlib/Foo{int}", "name"));
        Assert.True(factory.HasWriter("testlib/Foo{int}", "operators"));
        Assert.True(factory.HasWriter("testlib/Foo{int}", "Aux_"));
        Assert.True(factory.HasWriter("testlib/Foo{int}", "a_b"));
        Assert.True(factory.HasWriter("", "aux_"));
        Assert.True(factory.HasWriter("aux_", "Plain"));
    }

    /// <summary>Validates that every relative link emitted for illegal names resolves to a page that was written.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_IllegalAndReservedNames_AllLinksResolveToWrittenPages()
    {
        // Arrange / Act
        var factory = EmitIllegalNames();

        // Assert: parse every Markdown link in every table cell and resolve it against the page folder
        var linkPattern = LinkPattern();
        var checkedLinks = 0;
        foreach (var (key, writer) in factory.Writers)
        {
            var slash = key.LastIndexOf('/');
            var folder = slash < 0 ? string.Empty : key[..slash];
            foreach (var cell in writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r))
            {
                foreach (System.Text.RegularExpressions.Match match in linkPattern.Matches(cell))
                {
                    var target = Path.GetRelativePath(".", Path.Join(folder, match.Groups[1].Value)).Replace('\\', '/');
                    target = target[..^".md".Length];
                    Assert.True(factory.Writers.ContainsKey(target), $"Link '{match.Groups[1].Value}' on '{key}' resolves to missing page '{target}'");
                    checkedLinks++;
                }
            }
        }

        Assert.True(checkedLinks > 0);
    }

    /// <summary>Builds a function with no documentation for compact test data.</summary>
    private static CppFunction Fn(string name, string returnType, params CppParameter[] parameters) =>
        new(name, returnType, parameters, CppAccessibility.Public, false, false, false, false, false, false, null, null);

    /// <summary>Builds an empty class with the given members for compact test data.</summary>
    private static CppClass Cls(string name, CppFunction[]? methods = null, CppField[]? fields = null, CppClass[]? nested = null) =>
        new(name, [], [], methods ?? [], fields ?? [], nested ?? [], [], false, false, null, null);

    /// <summary>Builds data whose names collide with reserved generated pages and with generic/odd names that need linking.</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildReservedPageData()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };

        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);

        // Namespace named like the api index page, holding a class named like the operators page
        var apiNs = new CppEmitter.NamespaceDeclarations("api", null);
        apiNs.Classes.Add(Cls("operators"));
        apiNs.Classes.Add(Cls("Holder", [Fn("operators", "int"), Fn("operator+", "int", new CppParameter("o", "int"))]));
        apiNs.Classes.Add(Cls("Cased", [Fn("Operators", "int")], [new CppField("operators", "int", CppAccessibility.Public, false, false, null, null)]));
        apiNs.Classes.Add(Cls("Outer", [Fn("operator-", "int", new CppParameter("o", "int"))], null, [Cls("operators")]));
        apiNs.FreeFunctions.Add(Fn("operator<<", "int", new CppParameter("w", "int")));
        nsDecls["api"] = apiNs;

        // A namespace whose free function is named like the namespace operators page
        var otherNs = new CppEmitter.NamespaceDeclarations("other", null);
        otherNs.FreeFunctions.Add(Fn("operators", "int"));
        otherNs.FreeFunctions.Add(Fn("operator<<", "int", new CppParameter("w", "int")));
        nsDecls["other"] = otherNs;

        // Generic, odd-namespace, and reserved-device types that link back to each other from member pages
        var generic = Cls(
            "Foo<int>",
            [Fn("Self", "a::b::Foo<int>"), Fn("MakeInner", "Inner"), Fn("Use", "int", new CppParameter("a", "a::b::Aux"), new CppParameter("c", "a::b::CON"))],
            null,
            [Cls("Inner")]);
        var oddNs = new CppEmitter.NamespaceDeclarations("a::b", null);
        oddNs.Classes.Add(generic);
        oddNs.Classes.Add(Cls("Aux"));
        oddNs.Enums.Add(new CppEnum("CON", [], false, null, null));
        oddNs.Classes.Add(Cls("Sibling", [Fn("Back", "a::b::Foo<int>"), Fn("Other", "a::b::Aux")]));
        nsDecls["a::b"] = oddNs;

        var resolver = new CppTypeLinkResolver(CppNames.Build(nsDecls).BuildKnownTypes(nsDecls));

        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Emits the reserved-page data set.</summary>
    private static InMemoryMarkdownWriterFactory EmitReservedPages()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildReservedPageData();
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Gets every link target found in the table cells and paragraphs of a page.</summary>
    private static IEnumerable<string> LinkTargets(InMemoryMarkdownWriter writer)
    {
        var linkPattern = LinkPattern();
        var texts = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r)
            .Concat(writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text));
        return texts.SelectMany(t => linkPattern.Matches(t).Select(m => m.Groups[1].Value));
    }

    /// <summary>Validates that a member named like the reserved operators page is moved aside and never overwrites it.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MemberNamedOperators_DoesNotOverwriteOperatorsPage()
    {
        // Arrange / Act
        var factory = EmitReservedPages();

        // Assert: the operators page keeps its operator content, and the member page is moved aside
        var operatorsPage = factory.GetWriter("api-2/Holder", "operators");
        Assert.Contains(operatorsPage.Operations.OfType<HeadingOperation>(), h => h.Level == 2 && h.Text.StartsWith("operator+", StringComparison.Ordinal));
        Assert.True(factory.HasWriter("api-2/Holder", "operators-2"));
        Assert.Contains(
            factory.GetWriter("api-2", "Holder").Operations.OfType<TableOperation>().SelectMany(t => t.Rows),
            r => r[0].Contains("(Holder/operators-2.md)", StringComparison.Ordinal));

        // A case twin of the reserved name is moved aside too
        Assert.True(factory.HasWriter("api-2/Cased", "Operators-2"));
        Assert.False(factory.HasWriter("api-2/Cased", "operators"));
        Assert.False(factory.HasWriter("api-2/Cased", "Operators"));
    }

    /// <summary>Validates that declarations and namespaces named like reserved pages are moved aside consistently.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_DeclarationsNamedLikeReservedPages_AreMovedAside()
    {
        // Arrange / Act
        var factory = EmitReservedPages();

        // Assert: class, nested class, and free function named operators; namespace named api
        Assert.True(factory.HasWriter("api-2", "operators-2"));
        Assert.True(factory.HasWriter("api-2", "operators"));
        Assert.Contains(
            factory.GetWriter("api-2", "operators").Operations.OfType<HeadingOperation>(),
            h => h.Level == 2 && h.Text.StartsWith(@"operator\<\<", StringComparison.Ordinal));
        Assert.True(factory.HasWriter("api-2/Outer", "operators-2"));
        Assert.True(factory.HasWriter("api-2/Outer", "operators"));
        Assert.True(factory.HasWriter("other", "operators-2"));
        Assert.True(factory.HasWriter("other", "operators"));
        Assert.True(factory.HasWriter("", "api-2"));
        Assert.True(factory.HasWriter("", "api"));
        Assert.Contains(
            factory.GetWriter("", "api").Operations.OfType<TableOperation>().SelectMany(t => t.Rows),
            r => r[0].Contains("(api-2.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that links from member pages of generic and odd-named types use plain relative paths to written pages.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_GenericAndOddNames_MemberPageLinksUseApprovedPaths()
    {
        // Arrange / Act
        var factory = EmitReservedPages();
        const string oddFolder = "a__b";
        const string genericFolder = "a__b/Foo{int}";

        // Assert: from the generic member page, the owning type and nested type resolve without detours
        var self = factory.GetWriter(genericFolder, "Self").Operations.OfType<ParagraphOperation>().Select(p => p.Text);
        Assert.Contains(self, t => t.Contains("(../Foo{int}.md)", StringComparison.Ordinal));
        var inner = factory.GetWriter(genericFolder, "MakeInner").Operations.OfType<ParagraphOperation>().Select(p => p.Text);
        Assert.Contains(inner, t => t.Contains("(Inner.md)", StringComparison.Ordinal));

        // Assert: from sibling and reserved-name pages, the sibling, reserved class, and enum resolve directly
        var sibling = factory.GetWriter(oddFolder, "Sibling").Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r.Length > 1 ? r[1] : string.Empty);
        Assert.Contains(sibling, c => c.Contains("(Foo{int}.md)", StringComparison.Ordinal));
        Assert.Contains(sibling, c => c.Contains("(Aux_.md)", StringComparison.Ordinal));
        var use = factory.GetWriter(genericFolder, "Use").Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[1]);
        Assert.Contains(use, c => c.Contains("(../Aux_.md)", StringComparison.Ordinal));
        Assert.Contains(use, c => c.Contains("(../CON_.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that every link in every table cell and paragraph resolves to a page the emitter wrote.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ReservedAndGenericNames_AllLinksResolveToWrittenPages()
    {
        // Arrange / Act
        var factory = EmitReservedPages();

        // Assert
        var checkedLinks = 0;
        foreach (var (key, writer) in factory.Writers)
        {
            var slash = key.LastIndexOf('/');
            var folder = slash < 0 ? string.Empty : key[..slash];
            foreach (var link in LinkTargets(writer))
            {
                var target = Path.GetRelativePath(".", Path.Join(folder, link)).Replace('\\', '/');
                target = target[..^".md".Length];
                Assert.True(factory.Writers.ContainsKey(target), $"Link '{link}' on '{key}' resolves to missing page '{target}'");
                checkedLinks++;
            }
        }

        Assert.True(checkedLinks > 10);
    }

    /// <summary>Validates that a configured title replaces the default index page heading text.</summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_CustomTitle_IndexUsesTitle()
    {
        // Arrange: a custom title
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildRichData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig { Title = "Probe Reference" }, new InMemoryContext());

        // Assert: the index page heading is the custom title at H1
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(new HeadingOperation(1, "Probe Reference"), headings[0]);
    }
    /// <summary>
    ///     Validates that the gradual-disclosure emitter completes every page it opens, including the
    ///     pages that end early (an empty api index and a class without members), so that each page
    ///     is published.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_RichAndEmptyData_CompletesEveryPage()
    {
        foreach (var (emitter, nsDecls, resolver) in new[] { BuildRichData(), BuildEmptyData() })
        {
            // Arrange
            var factory = new InMemoryMarkdownWriterFactory();

            // Act
            new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert
            Assert.NotEmpty(factory.Writers);
            Assert.All(factory.Writers, pair => Assert.True(pair.Value.IsCompleted, $"Page '{pair.Key}' was not completed."));
        }
    }

    /// <summary>
    ///     Validates that gradual-disclosure headings, link texts, and table cells escape the
    ///     Markdown-significant characters of C++ names and types, while a pipe is left for the table writer
    ///     and a using-declaration is written as a code span.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_MarkdownSignificantNames_EscapesHeadingsLinkTextAndCells()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildMarkdownSignificantModel();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: page headings render the names literally; the pipe operator is unchanged
        var operations = factory.Writers.Values.SelectMany(w => w.Operations).ToList();
        Assert.Contains(new HeadingOperation(1, @"Box\<int\>"), operations);
        Assert.Contains(new HeadingOperation(2, "operator|(Flags, Flags)"), operations);
        Assert.Contains(new HeadingOperation(2, @"operator\*(int \*)"), operations);
        Assert.Contains(new ParagraphOperation(@"int \*"), operations);

        // Assert: link texts and cells are escaped, and the using-declaration is a code span with a longer fence
        var cells = operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(cells, c => c.StartsWith(@"[Box\<int\>](", StringComparison.Ordinal));
        Assert.Contains(@"Box\<int\> \*", cells);
        Assert.Contains(@"int \*", cells);
        Assert.Contains(@"\_None", cells);
        Assert.Contains("``using Base<T>::`odd`;``", cells);
    }

    /// <summary>
    ///     Validates that the Inherits paragraph of a class page shows a template base with its angle
    ///     brackets, which would otherwise be read as an HTML tag and disappear.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_TemplateBase_InheritsShowsAngleBrackets()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildMarkdownSignificantModel();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the class template's own heading and its base are escaped
        var operations = factory.Writers.Values.SelectMany(w => w.Operations).ToList();
        Assert.Contains(new HeadingOperation(1, @"Derived\<T\>"), operations);
        Assert.Contains(new ParagraphOperation(@"**Inherits**: Base\<T\>"), operations);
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

    /// <summary>A doc comment with a labeled section, an exception, a return value, and a see-also reference.</summary>
    /// <param name="summary">The summary.</param>
    /// <returns>The doc comment.</returns>
    private static CppDocComment TaggedDoc(string summary) => new(summary, "Details.", [new CppParamDoc("size", "The size.")], "The result.")
    {
        Exceptions = [new CppParamDoc("testlib::Widget", "When it fails.")],
        ReturnValues = [new CppParamDoc("0", "Nothing done.")],
        SeeAlso = ["other"],
        Sections = [new CppDocSection("Note", $"{summary} note.")],
    };

    /// <summary>
    ///     Builds a model whose every declaration kind (namespace, class, method, field, free function, enum,
    ///     alias, concept, variable) carries a <see cref="TaggedDoc"/> comment.
    /// </summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildTaggedData()
    {
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var widget = new CppClass(
            "Widget",
            [],
            [],
            [new CppFunction("Resize", "int", [new CppParameter("size", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, TaggedDoc("Resize"))],
            [new CppField("Size", "int", CppAccessibility.Public, false, false, null, TaggedDoc("Size"))],
            [],
            [],
            false,
            false,
            null,
            TaggedDoc("Widget"));
        var ns = new CppEmitter.NamespaceDeclarations("testlib", TaggedDoc("Library"));
        ns.Classes.Add(widget);
        ns.FreeFunctions.Add(new CppFunction("Make", "int", [new CppParameter("size", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, TaggedDoc("Make")));
        ns.Enums.Add(new CppEnum("Color", [], false, null, TaggedDoc("Color")));
        ns.TypeAliases.Add(new CppTypeAlias("id_t", "int", false, null, TaggedDoc("Alias")));
        ns.Concepts.Add(new CppConcept("Small", [new CppTemplateParam("T")], "template <typename T>", "sizeof(T) < 4", false, null, TaggedDoc("Concept")));
        ns.Variables.Add(new CppVariable("limit", "int", [], false, false, null, null, false, null, TaggedDoc("Variable")));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["testlib"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal) { { "testlib::Widget", "testlib/Widget" } });
        return (new CppEmitter(options, nsDecls, resolver), nsDecls, resolver);
    }

    /// <summary>Returns the text of every operation of a page, one string per paragraph, heading, and table cell.</summary>
    /// <param name="factory">The factory that holds the page.</param>
    /// <param name="folder">The page folder.</param>
    /// <param name="name">The page name.</param>
    /// <returns>The texts, in write order.</returns>
    private static List<string> PageTexts(InMemoryMarkdownWriterFactory factory, string folder, string name) =>
        factory.GetWriter(folder, name).Operations.SelectMany(op => op switch
        {
            HeadingOperation h => [$"# {h.Text}"],
            ParagraphOperation p => [p.Text],
            TableOperation t => t.Rows.SelectMany(r => r),
            _ => Enumerable.Empty<string>(),
        }).ToList();

    /// <summary>
    ///     Validates that a function page writes the exceptions (types linked), return values, see-also
    ///     references, and labeled blocks of its doc comment under their own headings, after the returns.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_FunctionWithDocSections_WritesExceptionsReturnValuesSeeAlsoAndLabeledBlocks()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildTaggedData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var texts = PageTexts(factory, "testlib", "Make")
            .Select(t => t.Contains("[Widget](Widget.md)", StringComparison.Ordinal) ? "<linked Widget>" : t)
            .ToList();
        var expectedOrder = new[] { "Make", "Details.", "> **Note:** Make note.", "# Parameters", "# Returns", "The result.", "# Return Values", "0", "# Exceptions", "<linked Widget>", "When it fails.", "# See Also", "- `other`" };
        Assert.Equal(expectedOrder, texts.Where(expectedOrder.Contains));
    }

    /// <summary>
    ///     Validates that the class, method, field, enum, alias, concept, and variable pages all write the labeled
    ///     blocks and exceptions of their doc comments through the shared writer.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_ClassFieldEnumAliasConceptVariableDocSections_Written()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildTaggedData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        foreach (var (folder, name, label) in new[]
        {
            ("testlib", "Widget", "Widget"),
            ("testlib/Widget", "Resize", "Resize"),
            ("testlib/Widget", "Size", "Size"),
            ("testlib", "Color", "Color"),
            ("testlib", "id_t", "Alias"),
            ("testlib", "Small", "Concept"),
            ("testlib", "limit", "Variable"),
        })
        {
            var texts = PageTexts(factory, folder, name);
            Assert.Contains($"> **Note:** {label} note.", texts);
            Assert.Contains("# Exceptions", texts);
            Assert.Contains("- `other`", texts);
        }
    }

    /// <summary>
    ///     Validates that a namespace's doc comment is the description in api.md and is written in full (summary,
    ///     details, and sections) under the heading of the namespace page.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NamespaceWithDoc_WritesDocOnNamespacePageAndApiIndex()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildTaggedData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Equal("Library", factory.GetWriter("", "api").Operations.OfType<TableOperation>().First().Rows[0][2]);
        var texts = PageTexts(factory, "", "testlib");
        Assert.Equal(["# testlib Namespace", "Library", "Details.", "> **Note:** Library note."], texts.Take(4));
    }

    /// <summary>
    ///     Validates that a namespace without a doc comment gets no description placeholder on its page.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NamespaceWithoutDoc_WritesNoPlaceholderUnderHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var ns = new CppEmitter.NamespaceDeclarations("bare");
        ns.FreeFunctions.Add(new CppFunction("f", "void", [], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["bare"] = ns };
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));

        // Act
        new CppEmitterGradualDisclosure(new CppEmitter(options, nsDecls, resolver), nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "bare").Operations;
        Assert.IsType<HeadingOperation>(operations[0]);
        Assert.Equal(new HeadingOperation(2, "Functions"), operations[1]);
    }

    /// <summary>
    ///     Builds a model with the global namespace (key <c>global-namespace</c>, no qualifier) holding a class and a
    ///     function that takes it, next to a real namespace named <c>global</c> holding a class of the same name and a
    ///     function that takes and returns it unqualified.
    /// </summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildGlobalData()
    {
        var options = new CppGeneratorOptions { LibraryName = "TestLib", PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()] };
        var globalNs = new CppEmitter.NamespaceDeclarations(CppEmitter.GlobalNamespaceDisplayName, null, string.Empty);
        globalNs.Classes.Add(new CppClass("Widget", [], [], [new CppFunction("size", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, null)], [], [], [], false, false, null, null));
        globalNs.FreeFunctions.Add(new CppFunction("c_api", "int", [new CppParameter("w", "Widget")], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        var named = new CppEmitter.NamespaceDeclarations("global");
        named.FreeFunctions.Add(new CppFunction("in_global", "void", [], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        named.Classes.Add(new CppClass("Widget", [], [], [], [], [], [], false, false, null, null));
        named.FreeFunctions.Add(new CppFunction("f", "Widget *", [new CppParameter("w", "Widget *")], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal)
        {
            [CppEmitter.GlobalNamespaceKey] = globalNs,
            ["global"] = named,
        };
        var names = CppNames.Build(nsDecls);
        var resolver = new CppTypeLinkResolver(names.BuildKnownTypes(nsDecls));
        return (new CppEmitter(options, nsDecls, resolver, names), nsDecls, resolver);
    }

    /// <summary>
    ///     Validates that the global namespace gets the page <c>global-namespace.md</c> headed
    ///     <c>(global namespace)</c>, that its declarations are written unqualified (signature comments and type
    ///     links), and that api.md lists it by its display name.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_GlobalNamespace_WritesGlobalNamespacePageWithUnqualifiedSignatures()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildGlobalData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Equal("(global namespace)", factory.GetWriter("", "global-namespace").Operations.OfType<HeadingOperation>().First().Text);
        Assert.StartsWith("// c_api\n", Assert.Single(factory.GetWriter("global-namespace", "c_api").Operations.OfType<SignatureOperation>()).Code, StringComparison.Ordinal);
        Assert.StartsWith("// Widget::size\n", Assert.Single(factory.GetWriter("global-namespace/Widget", "size").Operations.OfType<SignatureOperation>()).Code, StringComparison.Ordinal);
        var parameterRow = factory.GetWriter("global-namespace", "c_api").Operations.OfType<TableOperation>().First().Rows[0];
        Assert.Equal("[Widget](Widget.md)", parameterRow[1]);
        var rows = factory.GetWriter("", "api").Operations.OfType<TableOperation>().First().Rows;
        Assert.Contains(rows, r => r[0] == "[(global namespace)](global-namespace.md)");
        Assert.DoesNotContain(factory.Writers.Values.SelectMany(w => w.Operations.OfType<SignatureOperation>()), s => s.Code.Contains("global-namespace::", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a real namespace named <c>global</c> keeps its own page, heading, and qualifier, separate from
    ///     the global namespace.
    /// </summary>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_GlobalNamespaceAndNamespaceNamedGlobal_DoNotCollide()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildGlobalData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Equal("global Namespace", factory.GetWriter("", "global").Operations.OfType<HeadingOperation>().First().Text);
        Assert.StartsWith("// global::in_global\n", Assert.Single(factory.GetWriter("global", "in_global").Operations.OfType<SignatureOperation>()).Code, StringComparison.Ordinal);
        Assert.True(factory.HasWriter("", "global-namespace"));
    }

    /// <summary>
    ///     Validates that an unqualified type written in the namespace named <c>global</c> links the type of that
    ///     namespace on the function page and in the namespace page's Functions table, while the same name written in
    ///     the global namespace still links the global type.
    /// </summary>
    /// <remarks>
    ///     Regression test: the global type, known by its plain name, won over C++ name lookup, so <c>Widget *</c> in
    ///     <c>global::f</c> linked <c>../global-namespace/Widget.md</c>.
    /// </remarks>
    [Fact]
    public void CppEmitterGradualDisclosure_Emit_NamespaceNamedGlobal_UnqualifiedTypeLinksEnclosingNamespaceType()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, nsDecls, resolver) = BuildGlobalData();

        // Act
        new CppEmitterGradualDisclosure(emitter, nsDecls, resolver).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var parameterRow = factory.GetWriter("global", "f").Operations.OfType<TableOperation>().First().Rows[0];
        Assert.Equal(@"[Widget](Widget.md) \*", parameterRow[1]);
        var functionRow = factory.GetWriter("", "global").Operations.OfType<TableOperation>()
            .SelectMany(t => t.Rows)
            .Single(r => r[0].StartsWith("[f]", StringComparison.Ordinal));
        Assert.Equal(@"[Widget](global/Widget.md) \*", functionRow[1]);
        var globalParameterRow = factory.GetWriter("global-namespace", "c_api").Operations.OfType<TableOperation>().First().Rows[0];
        Assert.Equal("[Widget](Widget.md)", globalParameterRow[1]);
    }
}
