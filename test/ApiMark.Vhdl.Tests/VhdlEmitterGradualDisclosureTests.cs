using System.Linq;
using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Vhdl.VhdlAst;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="VhdlEmitterGradualDisclosure"/>.</summary>
public partial class VhdlEmitterGradualDisclosureTests
{
    /// <summary>Matches a Markdown link destination.</summary>
    [GeneratedRegex(@"\]\(([^)]+)\)")]
    private static partial Regex LinkPattern();

    /// <summary>Validates that entities and packages named like Windows reserved device names get legal, linked pages.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ReservedDeviceNames_ProducesLegalLinkedPages()
    {
        // Arrange
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("aux", [], [], new VhdlDocComment("A reserved-name entity.", null, []));
        var fileModels = new List<VhdlFileModel> { new("test.vhd", [entity], [], []) };
        var emitter = new VhdlEmitter(options, fileModels);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.All(factory.Writers.Keys, k => Assert.All(k.Split('/'), s => Assert.True(FileNameRules.IsLegalSegment(s), k)));
        Assert.True(factory.HasWriter("", "aux_"), "Expected the aux entity page to be named aux_");
        var rows = factory.GetWriter("", "api").Operations.OfType<TableOperation>().SelectMany(t => t.Rows);
        Assert.Contains(rows, r => r[0].Contains("(aux_.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that an entity or package named like the reserved api index page never overwrites it.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntityAndPackageNamedApi_DoNotOverwriteApiIndexPage()
    {
        // Arrange
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("Api", [], [], new VhdlDocComment("An entity named like the index.", null, []));
        var package = new VhdlPackageDecl("API", new VhdlDocComment("A package named like the index.", null, []), [], [], [], []);
        var fileModels = new List<VhdlFileModel> { new("test.vhd", [entity], [], [package]) };
        var emitter = new VhdlEmitter(options, fileModels);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the index keeps its page, the declarations are moved aside, and the index links to them
        var apiHeadings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>();
        Assert.Contains(apiHeadings, h => h.Level == 1 && h.Text.Contains("API Reference", StringComparison.Ordinal));
        Assert.True(factory.HasWriter("", "Api-2"));
        Assert.True(factory.HasWriter("", "API-3"));
        var rows = factory.GetWriter("", "api").Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(rows, r => r[0].Contains("(Api-2.md)", StringComparison.Ordinal));
        Assert.Contains(rows, r => r[0].Contains("(API-3.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that packages with reserved names keep page, folder, and every link consistent.</summary>
    [Theory]
    [InlineData("Api", "Api-2")]
    [InlineData("Aux", "Aux_")]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithReservedName_AllLinksResolve(string pkgName, string page)
    {
        // Arrange
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var sub = new VhdlSubprogramDecl("Do_It", VhdlSubprogramKind.Function, "function Do_It return integer", [], "integer", null);
        var package = new VhdlPackageDecl(pkgName, null, [], [], [], [sub]);
        var fileModels = new List<VhdlFileModel> { new("test.vhd", [], [], [package]) };
        var emitter = new VhdlEmitter(options, fileModels);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: package page, subprogram page in the matching folder, and every link resolves
        Assert.True(factory.HasWriter("", page));
        Assert.True(factory.HasWriter(page, "Do_It"));
        foreach (var (key, writer) in factory.Writers)
        {
            var dir = key.Contains('/') ? key[..key.LastIndexOf('/')] : "";
            var texts = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text)
                .Concat(writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r));
            foreach (var target in texts.SelectMany(t => LinkPattern().Matches(t).Select(x => x.Groups[1].Value))
                .Select(m => dir.Length == 0 ? m : dir + "/" + m))
            {
                Assert.True(factory.Writers.ContainsKey(target[..^3]), $"{key} links to missing {target}");
            }
        }
    }

    /// <summary>Builds minimal data for testing without parsing real VHDL files.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildMinimalData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl(
            "MyEntity",
            [],
            [],
            new VhdlDocComment("A test entity.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity], [], []);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Validates that the gradual-disclosure emitter creates the api index page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_MinimalData_CreatesApiIndexPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"), "Expected api index page to be created");
    }

    /// <summary>
    ///     Validates that the headings of a Markdown landing text move below the api index title with
    ///     their relative levels kept, before the Entities section.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_LandingTextWithHeadings_DemotedBelowTitle()
    {
        // Arrange: a landing text starting at # with a quoted heading, which stays text
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();
        emitter.Options.Description = "# Cores\n\n> # Note\n\n## Clocking";

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: title, ## Cores, the escaped quote, ### Clocking, then ## Entities
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new HeadingOperation(1, "TestLib API Reference"), operations[0]);
        Assert.Equal(new HeadingOperation(2, "Cores"), operations[1]);
        Assert.Equal(new ParagraphOperation("> \\# Note"), operations[2]);
        Assert.Equal(new HeadingOperation(3, "Clocking"), operations[3]);
        Assert.Equal(new HeadingOperation(2, "Entities"), operations[4]);
    }

    /// <summary>Validates that the gradual-disclosure emitter creates an entity page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_MinimalData_CreatesEntityPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(
            factory.Writers.Keys.Any(k => k.Contains("MyEntity", StringComparison.Ordinal)),
            "Expected a page containing 'MyEntity'");
    }

    /// <summary>Validates that the api index page heading contains the library name.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_MinimalData_ApiIndexContainsLibraryNameHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("TestLib", StringComparison.Ordinal));
    }

    /// <summary>Builds data with an entity and architecture pair for architecture-related tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildDataWithArchitecture()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl(
            "MyEntity",
            [],
            [],
            new VhdlDocComment("A test entity.", null, []));
        var arch = new VhdlArchitectureDecl(
            "behavioral",
            "MyEntity",
            new VhdlDocComment("Behavioral implementation.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity], [arch], []);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Builds data with a package that has members.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildDataWithPackageMembers()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var typeDecl = new VhdlTypeDecl("my_type", "STD_LOGIC_VECTOR(7 DOWNTO 0)", new VhdlDocComment("An 8-bit type.", null, []));
        var constDecl = new VhdlConstantDecl("MY_CONST", "INTEGER", "42", new VhdlDocComment("A constant.", null, []));
        var compDecl = new VhdlComponentDecl("my_comp", new VhdlDocComment("A component.", null, []));
        var subprogramDecl = new VhdlSubprogramDecl("my_func", VhdlSubprogramKind.Function, "FUNCTION my_func RETURN INTEGER", [], "INTEGER", new VhdlDocComment("A function.", null, []));
        var pkg = new VhdlPackageDecl(
            "my_pkg",
            new VhdlDocComment("A test package.", null, []),
            [typeDecl],
            [constDecl],
            [compDecl],
            [subprogramDecl]);
        var fileModel = new VhdlFileModel("test.vhd", [], [], [pkg]);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Validates that api.md does NOT contain a standalone Architectures section heading.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_WithArchitecture_ApiIndexHasNoArchitecturesSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithArchitecture();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Equals("Architectures", StringComparison.Ordinal));
    }

    /// <summary>Validates that no standalone arch page files are created.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_WithArchitecture_NoStandaloneArchPageCreated()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithArchitecture();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("_arch", StringComparison.Ordinal));
    }

    /// <summary>Validates that entity page still has inline Architectures section.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_WithArchitecture_EntityPageHasInlineArchitecturesSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithArchitecture();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var entityWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("MyEntity", StringComparison.Ordinal)));
        Assert.NotNull(entityWriter);
        var headings = entityWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Architectures", StringComparison.Ordinal));
    }

    /// <summary>Validates that the architecture paragraph on an entity page includes the source filename.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_WithArchitecture_ArchitectureParagraphContainsFilename()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithArchitecture();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: an architecture paragraph must contain both the bold architecture name and the source filename,
        // distinguishing it from the entity attribution paragraph which also contains the filename
        var entityWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("MyEntity", StringComparison.Ordinal)));
        Assert.NotNull(entityWriter);
        var paragraphs = entityWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p =>
            p.Text.Contains("**behavioral**", StringComparison.Ordinal) &&
            p.Text.Contains("`test.vhd`", StringComparison.Ordinal));
    }

    /// <summary>Builds data with a single entity that declares the given generics and ports.</summary>
    /// <param name="generics">Generics declared by the entity.</param>
    /// <param name="ports">Ports declared by the entity.</param>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildEntityData(
        IReadOnlyList<VhdlGenericDoc> generics,
        IReadOnlyList<VhdlPortDoc> ports)
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("MyEntity", generics, ports, new VhdlDocComment("A test entity.", null, []));
        var fileModels = new List<VhdlFileModel> { new("test.vhd", [entity], [], []) };
        return (new VhdlEmitter(options, fileModels), fileModels);
    }

    /// <summary>Validates that an entity with no generics omits the Generics section from its page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntityWithNoGenerics_OmitsGenericsSection()
    {
        // Arrange: an entity with a port but no generics
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData([], [new VhdlPortDoc("clk", "in", "std_logic", null)]);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: no Generics heading and no empty-section placeholder, while the Ports section is still emitted
        var entityWriter = factory.GetWriter("", "MyEntity");
        var headings = entityWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Equals("Generics", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Text.Equals("Ports", StringComparison.Ordinal));
        var paragraphs = entityWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.DoesNotContain(paragraphs, p => p.Text.Equals("*None.*", StringComparison.Ordinal));
    }

    /// <summary>Validates that an entity with no ports omits the Ports section from its page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntityWithNoPorts_OmitsPortsSection()
    {
        // Arrange: an entity with a generic but no ports
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData([new VhdlGenericDoc("WIDTH", "natural", "8", null)], []);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: no Ports heading, while the Generics section is still emitted
        var headings = factory.GetWriter("", "MyEntity").Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Equals("Ports", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Text.Equals("Generics", StringComparison.Ordinal));
    }

    /// <summary>Validates that an entity with generics emits a Generics heading followed by the generics table on its page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntityWithGenerics_EmitsGenericsTable()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData(
            [new VhdlGenericDoc("WIDTH", "natural", "8", new VhdlDocComment("Bus width.", null, []))],
            []);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the operation after the Generics heading is a table holding the generic row
        var operations = factory.GetWriter("", "MyEntity").Operations.ToList();
        var headingIndex = operations.FindIndex(o => o is HeadingOperation h && h.Text.Equals("Generics", StringComparison.Ordinal));
        Assert.True(headingIndex >= 0, "Expected a Generics heading");
        var table = Assert.IsType<TableOperation>(operations[headingIndex + 1]);
        var row = Assert.Single(table.Rows);
        Assert.Equal(new[] { "WIDTH", "natural", "8", "Bus width." }, row);
    }

    /// <summary>Builds data with an entity and a package subprogram whose doc comments carry the given @test descriptions.</summary>
    /// <param name="tests">Test descriptions for the entity, the package, and the subprogram.</param>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildDataWithTests(IReadOnlyList<string> tests)
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl(
            "MyEntity",
            [],
            [new VhdlPortDoc("clk", "IN", "std_logic", null)],
            new VhdlDocComment("A test entity.", "Entity details.", []) { Tests = tests });
        var subprogram = new VhdlSubprogramDecl(
            "my_proc",
            VhdlSubprogramKind.Procedure,
            "PROCEDURE my_proc(v : IN INTEGER)",
            [new VhdlParamDecl("v", "IN", "INTEGER")],
            null,
            new VhdlDocComment("A procedure.", null, []) { Tests = tests });
        var pkg = new VhdlPackageDecl(
            "my_pkg",
            new VhdlDocComment("A test package.", null, []) { Tests = tests },
            [],
            [],
            [],
            [subprogram]);
        var fileModels = new List<VhdlFileModel> { new("test.vhd", [entity], [], [pkg]) };
        return (new VhdlEmitter(options, fileModels), fileModels);
    }

    /// <summary>Validates that an entity page with @test descriptions gets an H2 Tests heading and bulleted list after the details.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntityWithTests_EmitsTestsList()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests(["Output is low.", "Output is high."]);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Tests follows the details and comes before the Ports section
        var operations = factory.GetWriter("", "MyEntity").Operations.ToList();
        var testsIndex = operations.FindIndex(o => o is HeadingOperation { Text: "Tests" });
        Assert.True(testsIndex >= 0, "Expected a Tests heading on the entity page");
        Assert.Equal(new HeadingOperation(2, "Tests"), operations[testsIndex]);
        Assert.Equal(new ParagraphOperation("Entity details."), operations[testsIndex - 1]);
        Assert.Equal(new ParagraphOperation("- Output is low.\n- Output is high."), operations[testsIndex + 1]);
        Assert.Equal(new HeadingOperation(2, "Ports"), operations[testsIndex + 2]);
    }

    /// <summary>Validates that the package page and the subprogram detail page with @test descriptions each get an H2 Tests list.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_SubprogramWithTests_DetailPageEmitsTestsList()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests(["Clears the vector."]);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the package page lists the tests before its Subprograms section
        var pkgOperations = factory.GetWriter("", "my_pkg").Operations.ToList();
        var pkgTestsIndex = pkgOperations.FindIndex(o => o is HeadingOperation { Text: "Tests" });
        Assert.True(pkgTestsIndex >= 0, "Expected a Tests heading on the package page");
        Assert.Equal(new HeadingOperation(2, "Tests"), pkgOperations[pkgTestsIndex]);
        Assert.Equal(new ParagraphOperation("- Clears the vector."), pkgOperations[pkgTestsIndex + 1]);
        Assert.Equal(new HeadingOperation(2, "Subprograms"), pkgOperations[pkgTestsIndex + 2]);

        // Assert: the subprogram detail page lists the tests before its Parameters section
        var subOperations = factory.GetWriter("my_pkg", "my_proc").Operations.ToList();
        var subTestsIndex = subOperations.FindIndex(o => o is HeadingOperation { Text: "Tests" });
        Assert.True(subTestsIndex >= 0, "Expected a Tests heading on the subprogram detail page");
        Assert.Equal(new HeadingOperation(2, "Tests"), subOperations[subTestsIndex]);
        Assert.Equal(new ParagraphOperation("- Clears the vector."), subOperations[subTestsIndex + 1]);
        Assert.Equal(new HeadingOperation(2, "Parameters"), subOperations[subTestsIndex + 2]);
    }

    /// <summary>Validates that no page gets a Tests heading when no doc comment has @test descriptions.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntityWithoutTests_OmitsTestsHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests([]);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.All(factory.Writers.Values, w =>
            Assert.DoesNotContain(w.Operations.OfType<HeadingOperation>(), h => h.Text.Equals("Tests", StringComparison.Ordinal)));
    }

    /// <summary>Validates that the entity page includes an attribution paragraph naming the source file.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_Entity_PageContainsEntityAttributionParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: attribution paragraph must identify kind and source filename
        var entityWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("MyEntity", StringComparison.Ordinal)));
        Assert.NotNull(entityWriter);
        var paragraphs = entityWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p =>
            p.Text.Contains("Entity", StringComparison.Ordinal) &&
            p.Text.Contains("`test.vhd`", StringComparison.Ordinal));
    }

    /// <summary>Validates that the package page includes an attribution paragraph naming the source file.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_Package_PageContainsPackageAttributionParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: attribution paragraph must identify kind and source filename
        var pkgWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("my_pkg", StringComparison.Ordinal)));
        Assert.NotNull(pkgWriter);
        var paragraphs = pkgWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p =>
            p.Text.Contains("Package", StringComparison.Ordinal) &&
            p.Text.Contains("`test.vhd`", StringComparison.Ordinal));
    }

    /// <summary>Validates that package with members emits Types section on its detail page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithTypes_EmitsTypesSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var pkgWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("my_pkg", StringComparison.Ordinal)));
        Assert.NotNull(pkgWriter);
        var headings = pkgWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Types", StringComparison.Ordinal));

        // Verify paragraph-per-type format: type name appears in a paragraph (not a table)
        var paragraphs = pkgWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("my_type", StringComparison.Ordinal));
    }

    /// <summary>Validates that package with members emits Constants section on its detail page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithConstants_EmitsConstantsSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var pkgWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("my_pkg", StringComparison.Ordinal)));
        Assert.NotNull(pkgWriter);
        var headings = pkgWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Constants", StringComparison.Ordinal));

        // Verify paragraph-per-constant format: constant name appears in a paragraph (not a table)
        var paragraphs = pkgWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("MY_CONST", StringComparison.Ordinal));
    }

    /// <summary>Validates that package with members emits Components section on its detail page.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithComponents_EmitsComponentsSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var pkgWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("my_pkg", StringComparison.Ordinal)));
        Assert.NotNull(pkgWriter);
        var headings = pkgWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Components", StringComparison.Ordinal));

        // Verify paragraph-per-component format: component name appears in a paragraph (not a table)
        var paragraphs = pkgWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("my_comp", StringComparison.Ordinal));
    }

    /// <summary>Validates that package with members emits Subprograms section on its detail page in paragraph-link format.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_EmitsSubprogramsSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var pkgWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("my_pkg", StringComparison.Ordinal)));
        Assert.NotNull(pkgWriter);
        var headings = pkgWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Subprograms", StringComparison.Ordinal));

        // Verify paragraph-link format: subprogram name appears in a paragraph (not a table)
        var paragraphs = pkgWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("my_func", StringComparison.Ordinal));
    }

    /// <summary>Validates that a subprogram detail file is created for each subprogram in a package.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_CreatesSubprogramDetailFile()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: detail file placed in per-package subfolder {pkg}/{subprogram} must exist
        Assert.True(factory.HasWriter("my_pkg", "my_func"), "Expected subprogram detail file 'my_pkg/my_func' to be created");
    }

    /// <summary>Validates that the subprogram detail file contains a Signature heading.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_SubprogramDetailFileHasSignatureHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Signature heading must appear in the subprogram detail file
        var subWriter = factory.GetWriter("my_pkg", "my_func");
        var headings = subWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Signature", StringComparison.Ordinal));
    }

    /// <summary>Builds data with a subprogram that has formal parameters for Parameters-section tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildDataWithParameterizedSubprogram()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var paramDoc = new VhdlParamDoc("v", "The input vector.");
        var param = new VhdlParamDecl("v", "", "STD_LOGIC_VECTOR");
        var subprogramDecl = new VhdlSubprogramDecl(
            "to_natural",
            VhdlSubprogramKind.Function,
            "FUNCTION to_natural(v : STD_LOGIC_VECTOR) RETURN NATURAL",
            [param],
            "NATURAL",
            new VhdlDocComment("Converts a vector.", null, [paramDoc], "The natural value."));
        var pkg = new VhdlPackageDecl(
            "my_pkg",
            new VhdlDocComment("A test package.", null, []),
            [],
            [],
            [],
            [subprogramDecl]);
        var fileModel = new VhdlFileModel("test.vhd", [], [], [pkg]);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Validates that the subprogram detail file contains a Parameters heading when formal parameters are present.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_SubprogramWithParameters_DetailFileHasParametersHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithParameterizedSubprogram();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Parameters heading must appear in the subprogram detail file
        var subWriter = factory.GetWriter("my_pkg", "to_natural");
        var headings = subWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Parameters", StringComparison.Ordinal));
    }

    /// <summary>Validates that the subprogram detail file contains a Returns heading for functions.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_FunctionSubprogram_DetailFileHasReturnsHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithParameterizedSubprogram();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Returns heading must appear in the subprogram detail file because ReturnType is set
        var subWriter = factory.GetWriter("my_pkg", "to_natural");
        var headings = subWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Returns", StringComparison.Ordinal));
    }

    /// <summary>Validates that the Parameters table headers are Name, Type, Description (no Mode column).</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_SubprogramWithParameters_ParametersTableHasCorrectHeaders()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithParameterizedSubprogram();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Parameters table headers must be Name | Type | Description (no Mode column)
        var subWriter = factory.GetWriter("my_pkg", "to_natural");
        var table = subWriter.Operations.OfType<TableOperation>().First();
        Assert.Equal(["Name", "Type", "Description"], table.Headers);
    }

    /// <summary>Validates that a parameter with no direction shows the bare type name in the Type cell.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_SubprogramWithPlainParameter_TypeCellIsBareTypeName()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithParameterizedSubprogram();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: parameter with empty Mode emits bare type name without direction prefix
        var subWriter = factory.GetWriter("my_pkg", "to_natural");
        var table = subWriter.Operations.OfType<TableOperation>().First();
        var row = Assert.Single(table.Rows);
        Assert.Equal("v", row[0]);
        Assert.Equal("STD_LOGIC_VECTOR", row[1]);
        Assert.Equal("The input vector.", row[2]);
    }

    /// <summary>Validates that a parameter with a direction and class keyword shows direction-prefixed type, class stripped.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_SubprogramWithDirectedParameter_TypeCellPrefixedWithDirection()
    {
        // Arrange — procedure parameter with SIGNAL class and OUT direction
        var factory = new InMemoryMarkdownWriterFactory();
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var paramDoc = new VhdlParamDoc("v", "The output vector.");
        var param = new VhdlParamDecl("v", "SIGNAL OUT", "STD_LOGIC_VECTOR");
        var subprogramDecl = new VhdlSubprogramDecl(
            "clear_vec",
            VhdlSubprogramKind.Procedure,
            "PROCEDURE clear_vec(SIGNAL v : OUT STD_LOGIC_VECTOR)",
            [param],
            null,
            new VhdlDocComment("Clears a vector.", null, [paramDoc]));
        var pkg = new VhdlPackageDecl("my_pkg", new VhdlDocComment("Pkg.", null, []), [], [], [], [subprogramDecl]);
        var fileModels = new List<VhdlFileModel> { new VhdlFileModel("test.vhd", [], [], [pkg]) };
        var emitter = new VhdlEmitter(options, fileModels);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SIGNAL is stripped, OUT is prefixed to the type name
        var subWriter = factory.GetWriter("my_pkg", "clear_vec");
        var table = subWriter.Operations.OfType<TableOperation>().First();
        var row = Assert.Single(table.Rows);
        Assert.Equal("OUT STD_LOGIC_VECTOR", row[1]);
    }

    /// <summary>Validates that the package page link for a subprogram uses the subfolder path format.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_PackagePageLinkUsesSubfolderPath()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithPackageMembers();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the package page paragraph linking to the subprogram must use the subfolder path
        var pkgWriter = factory.Writers.Values.FirstOrDefault(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h.Text.Equals("my_pkg", StringComparison.Ordinal)));
        Assert.NotNull(pkgWriter);
        var paragraphs = pkgWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("my_pkg/my_func.md", StringComparison.Ordinal));
    }

    /// <summary>Validates that a configured title replaces the default index page heading text.</summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_CustomTitle_IndexUsesTitle()
    {
        // Arrange: a custom title
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig { Title = "Counter Reference" }, new InMemoryContext());

        // Assert: the index page heading is the custom title at H1
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(new HeadingOperation(1, "Counter Reference"), headings[0]);
    }

    /// <summary>
    ///     Builds data with an entity, an architecture with documented and undocumented internals, a package,
    ///     and file-level documentation on the file that declares them.
    /// </summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildDataWithInternalsAndFileDoc()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl(
            "seq",
            [],
            [new VhdlPortDoc("clk", "IN", "std_logic", null)],
            new VhdlDocComment("A sequencer.", "Entity details.", []) { Tests = ["Runs."] });
        var arch = new VhdlArchitectureDecl("rtl", "seq", new VhdlDocComment("RTL.", null, []))
        {
            Types =
            [
                new VhdlTypeDecl("state_t", "(idle,\n    running)", new VhdlDocComment("States.", null, [])),
                new VhdlTypeDecl("hidden_t", "(a, b)", null),
            ],
            Constants = [new VhdlConstantDecl("K", "natural", "0", new VhdlDocComment("A constant.", null, []))],
            Signals =
            [
                new VhdlSignalDecl("state", "state_t", null, new VhdlDocComment("Current state.", null, [])),
                new VhdlSignalDecl("scratch", "bit", "'0'", null),
                new VhdlSignalDecl("flag", "bit", "'1'", new VhdlDocComment("A flag.", null, [])),
            ],
            Processes =
            [
                new VhdlProcessDecl("advance", new VhdlDocComment("Advances.", null, [])),
                new VhdlProcessDecl("hidden_proc", new VhdlDocComment(null, null, [])),
            ],
        };
        var pkg = new VhdlPackageDecl("seq_pkg", new VhdlDocComment("A package.", null, []), [], [], [], []);
        var fileDoc = new VhdlDocComment("The file.", "File details.", []);
        var fileModels = new List<VhdlFileModel> { new("seq.vhd", [entity], [arch], [pkg]) { FileDoc = fileDoc } };
        return (new VhdlEmitter(options, fileModels), fileModels);
    }

    /// <summary>Gets the expected list of the documented internals of the architecture built by <see cref="BuildDataWithInternalsAndFileDoc"/>.</summary>
    /// <returns>The expected Markdown list.</returns>
    private static string ExpectedInternals() =>
        "- **state_t** (type `(idle, running)`): States.\n" +
        "- **K** (constant `natural` = `0`): A constant.\n" +
        "- **state** (signal `state_t`): Current state.\n" +
        "- **flag** (signal `bit` = `'1'`): A flag.\n" +
        "- **advance** (process): Advances.";

    /// <summary>
    ///     Validates that the documented internals of an architecture are listed after its paragraph on the
    ///     entity page, and that undocumented internals are left out.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ArchitectureWithInternals_ListsDocumentedOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithInternalsAndFileDoc();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var entityWriter = factory.Writers.Values.Single(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h is { Level: 1, Text: "seq" }));
        var operations = entityWriter.Operations.ToList();
        var archIndex = operations.IndexOf(new ParagraphOperation("**rtl** (`seq.vhd`): RTL."));
        Assert.True(archIndex >= 0, "Expected the architecture paragraph");
        Assert.Equal(new ParagraphOperation(ExpectedInternals()), operations[archIndex + 1]);
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.DoesNotContain(paragraphs, p => p.Contains("scratch", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("hidden_proc", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the file-level description is shown after the details on the entity page and on the
    ///     package page, before the Tests heading.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_FileDoc_ShownOnEntityPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithInternalsAndFileDoc();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var fileParagraph = new ParagraphOperation("File `seq.vhd`: The file.");
        var entityOperations = factory.Writers.Values.Single(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h is { Level: 1, Text: "seq" })).Operations.ToList();
        var entityFileIndex = entityOperations.IndexOf(fileParagraph);
        Assert.Equal(new ParagraphOperation("Entity details."), entityOperations[entityFileIndex - 1]);
        Assert.Equal(new ParagraphOperation("File details."), entityOperations[entityFileIndex + 1]);
        Assert.Equal(new HeadingOperation(2, "Tests"), entityOperations[entityFileIndex + 2]);
        var packageOperations = factory.Writers.Values.Single(w =>
            w.Operations.OfType<HeadingOperation>().Any(h => h is { Level: 1, Text: "seq_pkg" })).Operations.ToList();
        var pkgFileIndex = packageOperations.IndexOf(fileParagraph);
        Assert.Equal(new ParagraphOperation("A package."), packageOperations[pkgFileIndex - 1]);
        Assert.Equal(new ParagraphOperation("File details."), packageOperations[pkgFileIndex + 1]);
        var apiParagraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>();
        Assert.DoesNotContain(apiParagraphs, p => p.Equals(fileParagraph));
    }
    /// <summary>
    ///     Validates that the gradual-disclosure emitter completes every page it opens (index,
    ///     entity, package, and subprogram pages), so that each page is published.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_EntitiesAndPackages_CompletesEveryPage()
    {
        foreach (var (emitter, fileModels) in new[] { BuildDataWithArchitecture(), BuildDataWithPackageMembers(), BuildDataWithParameterizedSubprogram() })
        {
            // Arrange
            var factory = new InMemoryMarkdownWriterFactory();

            // Act
            new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert
            Assert.True(factory.Writers.Count > 1, "Each model must produce more than the index page.");
            Assert.All(factory.Writers, pair => Assert.True(pair.Value.IsCompleted, $"Page '{pair.Key}' was not completed."));
        }
    }

    /// <summary>
    ///     Validates that extended identifiers render literally on gradual-disclosure pages: headings,
    ///     link texts, bold entries, and table cells escape their backslashes and asterisks, a pipe is left
    ///     for the table writer, and the package of a subprogram is named in a code span.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ExtendedIdentifiers_EscapesHeadingsLinkTextAndCells()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildExtendedIdentifierData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: page headings
        var operations = factory.Writers.Values.SelectMany(w => w.Operations).ToList();
        Assert.Contains(new HeadingOperation(1, @"\\my\*name\\"), operations);
        Assert.Contains(new HeadingOperation(1, @"\\my|pkg\\"), operations);
        Assert.Contains(new HeadingOperation(1, @"\\my\*func\\"), operations);

        // Assert: index link texts and table cells
        var cells = operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(cells, c => c.StartsWith(@"[\\my\*name\\](", StringComparison.Ordinal));
        Assert.Contains(cells, c => c.StartsWith(@"[\\my|pkg\\](", StringComparison.Ordinal));
        Assert.Contains(@"\\w|d\\", cells);
        Assert.Contains(@"\\a|b\\", cells);
        Assert.Contains(@"\\x\*\\", cells);

        // Assert: bold entries, the subprogram link, and the code span naming the package
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(@"**\\rtl\*\\** (`ext.vhd`): Documented.", paragraphs);
        Assert.Contains(@"**\\t\*\\** — `(a, b)`", paragraphs);
        Assert.Contains(paragraphs, p => p.StartsWith(@"**[\\my\*func\\](", StringComparison.Ordinal));
        Assert.Contains(@"*Function in `\my|pkg\`*", paragraphs);
    }

    /// <summary>
    ///     Validates that a generic whose type and default value span several source lines is written as
    ///     one table row, each cell on one line.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_MultiLineGenericType_WritesOneLineCell()
    {
        // Arrange: the type and default as the parser slices them from the source
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var generic = new VhdlGenericDoc("INIT", "std_logic_vector(\n        7 downto 0)", "(others =>\r\n        '0')", null);
        var fileModels = new List<VhdlFileModel> { new("reg.vhd", [new VhdlEntityDecl("reg", [generic], [], null)], [], []) };
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new VhdlEmitterGradualDisclosure(new VhdlEmitter(options, fileModels), fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: each line break and its indentation became one space
        var row = Assert.Single(
            factory.Writers.Values.SelectMany(w => w.Operations).OfType<TableOperation>().SelectMany(t => t.Rows),
            r => r[0] == "INIT");
        Assert.Equal("std_logic_vector( 7 downto 0)", row[1]);
        Assert.Equal(@"(others =\> '0')", row[2]);
    }

    /// <summary>
    ///     Validates that the pages of two extended-identifier entities that differ only in case each list
    ///     only their own architecture, because extended identifiers are case-sensitive.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ExtendedEntitiesDifferingInCase_ListOwnArchitecturesOnly()
    {
        // Arrange: \Bus\ and \bus\, each with one architecture
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var doc = new VhdlDocComment("Documented.", null, []);
        var fileModels = new List<VhdlFileModel>
        {
            new(
                "bus.vhd",
                [new VhdlEntityDecl(@"\Bus\", [], [], doc), new VhdlEntityDecl(@"\bus\", [], [], doc)],
                [new VhdlArchitectureDecl("upper_rtl", @"\Bus\", doc), new VhdlArchitectureDecl("lower_rtl", @"\bus\", doc)],
                []),
        };
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new VhdlEmitterGradualDisclosure(new VhdlEmitter(options, fileModels), fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: each entity page lists only its own architecture
        List<string> PageParagraphs(string heading) => factory.Writers.Values
            .Single(w => w.Operations.FirstOrDefault() is HeadingOperation { Level: 1 } h && h.Text == heading)
            .Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        var upper = PageParagraphs(@"\\Bus\\");
        var lower = PageParagraphs(@"\\bus\\");
        Assert.Contains(upper, p => p.StartsWith("**upper_rtl**", StringComparison.Ordinal));
        Assert.DoesNotContain(upper, p => p.StartsWith("**lower_rtl**", StringComparison.Ordinal));
        Assert.Contains(lower, p => p.StartsWith("**lower_rtl**", StringComparison.Ordinal));
        Assert.DoesNotContain(lower, p => p.StartsWith("**upper_rtl**", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that two extended-identifier parameters that differ only in case each show their own
    ///     <c>@param</c> description on the subprogram page, because extended identifiers are case-sensitive.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ExtendedParametersDifferingInCase_DescribeOwnParameters()
    {
        // Arrange: a procedure with parameters \Bus\ and \bus\, each with its own description
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildSubprogramWithParameters(
            [new VhdlParamDecl(@"\Bus\", "IN", "std_logic"), new VhdlParamDecl(@"\bus\", "IN", "std_logic")],
            [new VhdlParamDoc(@"\Bus\", "Upper bus."), new VhdlParamDoc(@"\bus\", "Lower bus.")]);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: each row carries the description written for that exact identifier
        var table = Assert.Single(factory.GetWriter("my_pkg", "p").Operations.OfType<TableOperation>());
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal((@"\\Bus\\", "Upper bus."), (table.Rows[0][0], table.Rows[0][2]));
        Assert.Equal((@"\\bus\\", "Lower bus."), (table.Rows[1][0], table.Rows[1][2]));
    }

    /// <summary>
    ///     Validates that a basic-identifier parameter still finds its <c>@param</c> description when the
    ///     description names it in a different case, because basic identifiers are case-insensitive.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_BasicParameterDifferingInCase_ShowsDescription()
    {
        // Arrange: parameter Count documented as COUNT
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildSubprogramWithParameters(
            [new VhdlParamDecl("Count", "IN", "natural")],
            [new VhdlParamDoc("COUNT", "The count.")]);

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the description is matched regardless of case
        var table = Assert.Single(factory.GetWriter("my_pkg", "p").Operations.OfType<TableOperation>());
        var row = Assert.Single(table.Rows);
        Assert.Equal("The count.", row[2]);
    }

    /// <summary>
    ///     Builds a package holding one procedure <c>p</c> with the given formal parameters and
    ///     <c>@param</c> descriptions.
    /// </summary>
    /// <param name="parameters">The formal parameters of the procedure.</param>
    /// <param name="paramDocs">The <c>@param</c> descriptions of the procedure.</param>
    /// <returns>The emitter and the file models.</returns>
    private static (VhdlEmitter Emitter, IReadOnlyList<VhdlFileModel> FileModels) BuildSubprogramWithParameters(
        IReadOnlyList<VhdlParamDecl> parameters,
        IReadOnlyList<VhdlParamDoc> paramDocs)
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var subprogram = new VhdlSubprogramDecl(
            "p",
            VhdlSubprogramKind.Procedure,
            "PROCEDURE p",
            parameters,
            null,
            new VhdlDocComment("Documented.", null, paramDocs));
        var pkg = new VhdlPackageDecl("my_pkg", new VhdlDocComment("Pkg.", null, []), [], [], [], [subprogram]);
        var fileModels = new List<VhdlFileModel> { new("test.vhd", [], [], [pkg]) };
        return (new VhdlEmitter(options, fileModels), fileModels);
    }

    /// <summary>
    ///     Builds a file model whose names are VHDL extended identifiers with Markdown-significant
    ///     characters: the entity <c>\my*name\</c> with the generic <c>\w|d\</c> and the port <c>\a|b\</c>,
    ///     its architecture <c>\rtl*\</c>, and the package <c>\my|pkg\</c> with the type <c>\t*\</c>, the
    ///     constant <c>\k\</c>, the component <c>\comp*\</c>, and the function <c>\my*func\</c> whose
    ///     parameter is <c>\x*\</c>.
    /// </summary>
    /// <returns>The emitter and the file models.</returns>
    private static (VhdlEmitter Emitter, IReadOnlyList<VhdlFileModel> FileModels) BuildExtendedIdentifierData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var doc = new VhdlDocComment("Documented.", null, []);
        var entity = new VhdlEntityDecl(
            @"\my*name\",
            [new VhdlGenericDoc(@"\w|d\", "natural", "8", doc)],
            [new VhdlPortDoc(@"\a|b\", "IN", "std_logic", doc)],
            doc);
        var arch = new VhdlArchitectureDecl(@"\rtl*\", @"\my*name\", doc);
        var function = new VhdlSubprogramDecl(
            @"\my*func\",
            VhdlSubprogramKind.Function,
            @"function \my*func\ (\x*\ : natural) return natural",
            [new VhdlParamDecl(@"\x*\", "IN", "natural")],
            "natural",
            doc);
        var pkg = new VhdlPackageDecl(
            @"\my|pkg\",
            doc,
            [new VhdlTypeDecl(@"\t*\", "(a, b)", doc)],
            [new VhdlConstantDecl(@"\k\", "natural", "0", doc)],
            [new VhdlComponentDecl(@"\comp*\", doc)],
            [function]);
        var fileModels = new List<VhdlFileModel> { new("ext.vhd", [entity], [arch], [pkg]) };
        return (new VhdlEmitter(options, fileModels), fileModels);
    }

    /// <summary>
    ///     Validates that the methods of a protected type are listed in its Types entry after a Methods label as
    ///     linked labels with their kind and summary, each linking to a detail page in the folder of the type
    ///     inside the package folder; overloads are labeled with their type profile and keep numbered pages.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ProtectedType_ListsLinkedMethods()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = VhdlEmitterSingleFileTests.BuildProtectedTypeData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the type entry lists every method as a linked entry, in source order
        var operations = factory.GetWriter("", "counter_pkg").Operations.ToList();
        var typeIndex = operations.IndexOf(new ParagraphOperation("**counter_t** — `protected`"));
        Assert.True(typeIndex >= 0, "Expected the protected type entry");
        Assert.Equal(
            [
                new ParagraphOperation("A shared counter."),
                new ParagraphOperation("**Methods:**"),
                new ParagraphOperation("**[increment](counter_pkg/counter_t/increment.md)** — *Procedure*"),
                new ParagraphOperation("Adds n."),
                new ParagraphOperation("**[get](counter_pkg/counter_t/get.md)** — *Function*"),
                new ParagraphOperation("Returns the count."),
                new ParagraphOperation("**[set(string)](counter_pkg/counter_t/set.md)** — *Procedure*"),
                new ParagraphOperation("Sets from text."),
                new ParagraphOperation("**[set(natural)](counter_pkg/counter_t/set-2.md)** — *Procedure*"),
                new ParagraphOperation("Sets the count."),
            ],
            operations.Skip(typeIndex + 1).Take(10));

        // Every method has its detail page, and every link of the package page resolves
        Assert.True(factory.HasWriter("counter_pkg/counter_t", "increment"));
        Assert.True(factory.HasWriter("counter_pkg/counter_t", "get"));
        Assert.True(factory.HasWriter("counter_pkg/counter_t", "set"));
        Assert.True(factory.HasWriter("counter_pkg/counter_t", "set-2"));
        foreach (var target in operations.OfType<ParagraphOperation>().SelectMany(p => LinkPattern().Matches(p.Text).Select(m => m.Groups[1].Value)))
        {
            Assert.True(factory.Writers.ContainsKey(target[..^".md".Length]), $"counter_pkg links to missing {target}");
        }
    }

    /// <summary>
    ///     Validates that a method detail page is headed by the method's label and attributes the method to its
    ///     protected type and package, followed by the subprogram detail layout.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_ProtectedTypeMethod_DetailPageAttributedToType()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = VhdlEmitterSingleFileTests.BuildProtectedTypeData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("counter_pkg/counter_t", "set-2").Operations;
        Assert.Equal(new HeadingOperation(1, "set(natural)"), operations[0]);
        Assert.Equal(new ParagraphOperation("*Procedure of protected type `counter_t` in `counter_pkg`*"), operations[1]);
        Assert.Equal(new ParagraphOperation("Sets the count."), operations[2]);
        Assert.Equal(new HeadingOperation(2, "Parameters"), operations[3]);
        Assert.Contains(new SignatureOperation("vhdl", "procedure set(v : natural)"), operations);
        var get = factory.GetWriter("counter_pkg/counter_t", "get").Operations;
        Assert.Equal(new HeadingOperation(1, "get"), get[0]);
        Assert.Contains(new ParagraphOperation("The current count."), get);
    }

    /// <summary>
    ///     Validates that overloaded package subprograms are listed and headed with their type profile, so the
    ///     overloads are told apart, while their numbered page names are unchanged.
    /// </summary>
    [Fact]
    public void VhdlEmitterGradualDisclosure_Emit_OverloadedSubprograms_LabeledWithTypeProfile()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = VhdlEmitterSingleFileTests.BuildProtectedTypeData();

        // Act
        new VhdlEmitterGradualDisclosure(emitter, fileModels).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the Subprograms section labels each overload, linking to the same page names as before
        var paragraphs = factory.GetWriter("", "counter_pkg").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("**[log(string)](counter_pkg/log.md)** — *Procedure*", paragraphs);
        Assert.Contains("**[log(string, natural)](counter_pkg/log-2.md)** — *Procedure*", paragraphs);
        Assert.Equal(new HeadingOperation(1, "log(string)"), factory.GetWriter("counter_pkg", "log").Operations[0]);
        Assert.Equal(new HeadingOperation(1, "log(string, natural)"), factory.GetWriter("counter_pkg", "log-2").Operations[0]);
        Assert.Equal(
            new ParagraphOperation("*Procedure in `counter_pkg`*"),
            factory.GetWriter("counter_pkg", "log-2").Operations[1]);
    }
}
