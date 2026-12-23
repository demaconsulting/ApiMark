using System.Linq;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Vhdl.VhdlAst;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="VhdlEmitterSingleFile"/>.</summary>
public class VhdlEmitterSingleFileTests
{
    /// <summary>Builds minimal data for testing.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildMinimalData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("MyEntity", [], [], new VhdlDocComment("A test entity.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity], [], []);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Validates that the single-file emitter creates exactly one writer.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_MinimalData_CreatesExactlyOneWriter()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.Single(factory.Writers);
    }

    /// <summary>Validates that the single-file emitter creates only the api file.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_MinimalData_CreatesApiFileOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"), "Expected api writer to be created");
    }

    /// <summary>
    ///     Validates that the headings of a Markdown landing text start at the level of the Entities
    ///     section, below the title, with their relative levels kept.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_LandingTextWithHeadings_AtSectionLevel()
    {
        // Arrange: a setext and an ATX heading
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();
        emitter.Options.Description = "Overview\n========\n\nIntro.\n\n## Wiring";

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the setext H1 at H2 and the ## at H3, then the H2 Entities section
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var overview = operations.IndexOf(new HeadingOperation(2, "Overview"));
        Assert.True(overview > 0);
        Assert.Equal(new ParagraphOperation("Intro."), operations[overview + 1]);
        Assert.Equal(new HeadingOperation(3, "Wiring"), operations[overview + 2]);
        Assert.Equal(new HeadingOperation(2, "Entities"), operations[overview + 3]);
    }

    /// <summary>Builds data with two entities for multi-entity tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildTwoEntityData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity1 = new VhdlEntityDecl("EntityOne", [], [], new VhdlDocComment("First entity.", null, []));
        var entity2 = new VhdlEntityDecl("EntityTwo", [], [], new VhdlDocComment("Second entity.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity1, entity2], [], []);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Builds data with a package that has types for single-file tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildPackageWithTypesData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var typeDecl = new VhdlTypeDecl("my_type", "STD_LOGIC_VECTOR(7 DOWNTO 0)", new VhdlDocComment("An 8-bit type.", null, []));
        var pkg = new VhdlPackageDecl(
            "my_pkg",
            new VhdlDocComment("A test package.", null, []),
            [typeDecl],
            [],
            [],
            []);
        var fileModel = new VhdlFileModel("test.vhd", [], [], [pkg]);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Builds data with entity and architecture for architecture section tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildEntityWithArchData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("MyEntity", [], [], new VhdlDocComment("A test entity.", null, []));
        var arch = new VhdlArchitectureDecl("behavioral", "MyEntity", new VhdlDocComment("Behavioral arch.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity], [arch], []);
        var fileModels = new List<VhdlFileModel> { fileModel };
        var emitter = new VhdlEmitter(options, fileModels);
        return (emitter, fileModels);
    }

    /// <summary>Validates that two entities appear in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_TwoEntities_BothAppearInOutput()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildTwoEntityData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("EntityOne", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Text.Equals("EntityTwo", StringComparison.Ordinal));
    }

    /// <summary>Validates that package with members renders Types section in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_PackageWithTypes_EmitsTypesSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithTypesData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: Types heading still present (paragraph format, not table)
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Types", StringComparison.Ordinal));

        // Verify paragraph-per-type format: type name appears in a paragraph (not a table)
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("my_type", StringComparison.Ordinal));
    }

    /// <summary>Builds data with a package containing a function subprogram for subprogram rendering tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildPackageWithSubprogramsData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var subprogramDecl = new VhdlSubprogramDecl(
            "my_func",
            VhdlSubprogramKind.Function,
            "FUNCTION my_func RETURN INTEGER",
            [],
            "INTEGER",
            new VhdlDocComment("A function.", null, []));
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

    /// <summary>Validates that subprogram sections do NOT contain a standalone italic kind paragraph in single-file output.</summary>
    /// <remarks>
    ///     The kind is already visible in the Signature line (FUNCTION/PROCEDURE keyword),
    ///     so the redundant italic attribution paragraph was removed.
    /// </remarks>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_PackageWithSubprograms_NoKindAttributionParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithSubprogramsData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: no standalone italic kind paragraph (*Function* or *Procedure*) should appear
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.DoesNotContain(paragraphs, p =>
            p.Text.Equals("*Function*", StringComparison.Ordinal) ||
            p.Text.Equals("*Procedure*", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a subprogram section starts with its signature as a fenced vhdl code block
    ///     directly after the subprogram heading, like a C++ or .NET member, with no Signature heading.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_PackageWithSubprograms_SubprogramSectionStartsWithSignatureBlock()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithSubprogramsData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the operation after the subprogram heading is the signature, and no Signature heading exists
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(4, "my_func"));
        Assert.True(headingIndex >= 0, "Expected the subprogram heading at H4");
        Assert.Equal(new SignatureOperation("vhdl", "FUNCTION my_func RETURN INTEGER"), operations[headingIndex + 1]);
        Assert.DoesNotContain(operations.OfType<HeadingOperation>(), h => h.Text.Equals("Signature", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Regression test: with <c>--depth 3</c>, a package with subprograms must keep every heading at
    ///     H6 or above, so the subprogram is the deepest heading (depth+3), as for C++ and .NET members.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_Depth3WithSubprogram_NoHeadingAboveH6()
    {
        // Arrange: the deepest depth the CLI allows by default, and a function with a parameter
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 3 };

        // Act: writing an H7 would throw, as the file writer does
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the subprogram is the deepest heading, at H6
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(6, headings.Max(h => h.Level));
        Assert.Contains(new HeadingOperation(6, "to_natural"), headings);
    }

    /// <summary>Validates that architecture sections appear inside entity sections in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithArchitecture_ArchitectureSectionAppearsInOutput()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityWithArchData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Equals("Architectures", StringComparison.Ordinal));
    }

    /// <summary>Validates that the architecture paragraph in single-file output includes the source filename.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithArchitecture_ArchitectureParagraphContainsFilename()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityWithArchData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: an architecture paragraph must contain both the bold architecture name and the source filename,
        // distinguishing it from the entity attribution paragraph which also contains the filename
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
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

    /// <summary>Validates that an entity with no generics omits the Generics section in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithNoGenerics_OmitsGenericsSection()
    {
        // Arrange: an entity with a port but no generics
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData([], [new VhdlPortDoc("clk", "in", "std_logic", null)]);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: no Generics heading and no empty-section placeholder, while the Ports section is still emitted
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Equals("Generics", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Text.Equals("Ports", StringComparison.Ordinal));
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.DoesNotContain(paragraphs, p => p.Text.Equals("*None.*", StringComparison.Ordinal));
    }

    /// <summary>Validates that an entity with no ports omits the Ports section in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithNoPorts_OmitsPortsSection()
    {
        // Arrange: an entity with a generic but no ports
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData([new VhdlGenericDoc("WIDTH", "natural", "8", null)], []);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: no Ports heading, while the Generics section is still emitted
        var apiWriter = factory.GetWriter("", "api");
        var headings = apiWriter.Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Equals("Ports", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Text.Equals("Generics", StringComparison.Ordinal));
    }

    /// <summary>Validates that an entity with generics emits a Generics heading followed by the generics table in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithGenerics_EmitsGenericsTable()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData(
            [new VhdlGenericDoc("WIDTH", "natural", "8", new VhdlDocComment("Bus width.", null, []))],
            []);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the operation after the Generics heading is a table holding the generic row
        var operations = factory.GetWriter("", "api").Operations.ToList();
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

    /// <summary>Validates that an entity with @test descriptions gets a Tests heading and bulleted list after its details in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithTests_EmitsTestsList()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests(["Output is low.", "Output is high."]);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 1 }, new InMemoryContext());

        // Assert: the entity's Tests heading (depth+3) follows the details and is followed by the list, then Ports
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var entityIndex = operations.FindIndex(o => o is HeadingOperation { Text: "MyEntity" });
        var testsIndex = operations.FindIndex(entityIndex, o => o is HeadingOperation { Text: "Tests" });
        Assert.True(testsIndex > entityIndex, "Expected a Tests heading in the entity section");
        Assert.Equal(4, ((HeadingOperation)operations[testsIndex]).Level);
        Assert.Equal(new ParagraphOperation("Entity details."), operations[testsIndex - 1]);
        Assert.Equal(new ParagraphOperation("- Output is low.\n- Output is high."), operations[testsIndex + 1]);
        Assert.Equal(new HeadingOperation(4, "Ports"), operations[testsIndex + 2]);
    }

    /// <summary>
    ///     Validates that a package with @test descriptions gets a Tests heading in its section and that a
    ///     subprogram, whose heading is the deepest heading, gets a bold Tests label and list instead in
    ///     single-file output.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_SubprogramWithTests_EmitsTestsList()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests(["Clears the vector."]);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 1 }, new InMemoryContext());

        // Assert: the package Tests heading is at depth+3
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var pkgIndex = operations.FindIndex(o => o is HeadingOperation { Text: "my_pkg" });
        var pkgTestsIndex = operations.FindIndex(pkgIndex, o => o is HeadingOperation { Text: "Tests" });
        Assert.Equal(new HeadingOperation(4, "Tests"), operations[pkgTestsIndex]);
        Assert.Equal(new ParagraphOperation("- Clears the vector."), operations[pkgTestsIndex + 1]);

        // Assert: the subprogram has no Tests heading; a bold label and the list follow its summary, then the parameters table
        var subIndex = operations.FindIndex(o => o is HeadingOperation { Text: "my_proc" });
        Assert.True(subIndex > pkgTestsIndex, "Expected the subprogram section after the package Tests section");
        Assert.DoesNotContain(operations.Skip(subIndex), o => o is HeadingOperation { Text: "Tests" });
        var subTestsIndex = operations.FindIndex(subIndex, o => o is ParagraphOperation { Text: "**Tests:**" });
        Assert.True(subTestsIndex > subIndex, "Expected a bold Tests label in the subprogram section");
        Assert.Equal(new ParagraphOperation("A procedure."), operations[subTestsIndex - 1]);
        Assert.Equal(new ParagraphOperation("- Clears the vector."), operations[subTestsIndex + 1]);
        Assert.IsType<TableOperation>(operations[subTestsIndex + 2]);
    }

    /// <summary>
    ///     Validates that at the deepest depth the CLI allows by default, a package and a subprogram with
    ///     @test descriptions keep every heading within H6 in single-file output.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_Depth3WithTests_NoHeadingAboveH6()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests(["Clears the vector."]);
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = 3 };

        // Act: writing an H7 would throw, as the file writer does
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the entity and package Tests headings and the subprogram heading are at H6, nothing deeper
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(6, headings.Max(h => h.Level));
        Assert.Equal(2, headings.Count(h => h == new HeadingOperation(6, "Tests")));
        Assert.Contains(new HeadingOperation(6, "my_proc"), headings);
    }

    /// <summary>
    ///     Validates that with compact members the entity and package Tests headings become anchored bold
    ///     entries while the subprogram keeps its bold Tests label and list in single-file output.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_CompactMembersWithTests_TestsAreAnchoredEntries()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests(["Clears the vector."]);
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: no Tests heading, two anchored Tests entries, the subprogram label, and three lists
        var operations = factory.GetWriter("", "api").Operations.ToList();
        Assert.DoesNotContain(operations, o => o is HeadingOperation { Text: "Tests" });
        Assert.Equal(3, operations.OfType<HeadingOperation>().Max(h => h.Level));
        Assert.Equal(2, operations.OfType<ParagraphOperation>().Count(p =>
            p.Text.StartsWith("<a id=", StringComparison.Ordinal) && p.Text.EndsWith("></a>**Tests**", StringComparison.Ordinal)));
        Assert.Single(operations, o => o is ParagraphOperation { Text: "**Tests:**" });
        Assert.Equal(3, operations.Count(o => o is ParagraphOperation { Text: "- Clears the vector." }));
    }

    /// <summary>Validates that no Tests heading is written when no doc comment has @test descriptions in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_EntityWithoutTests_OmitsTestsHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithTests([]);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Equals("Tests", StringComparison.Ordinal));
    }

    /// <summary>Validates that an entity section includes an attribution paragraph naming the source file in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_Entity_SectionContainsEntityAttributionParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: attribution paragraph must identify kind and source filename
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p =>
            p.Text.Contains("Entity", StringComparison.Ordinal) &&
            p.Text.Contains("`test.vhd`", StringComparison.Ordinal));
    }

    /// <summary>Validates that a package section includes an attribution paragraph naming the source file in single-file output.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_Package_SectionContainsPackageAttributionParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithTypesData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: attribution paragraph must identify kind and source filename
        var apiWriter = factory.GetWriter("", "api");
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p =>
            p.Text.Contains("Package", StringComparison.Ordinal) &&
            p.Text.Contains("`test.vhd`", StringComparison.Ordinal));
    }

    /// <summary>Builds data with a subprogram that has formal parameters for Parameters-section tests.</summary>
    private static (VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels) BuildPackageWithParameterizedSubprogramData()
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

    /// <summary>
    ///     Validates that a subprogram with formal parameters emits its parameters table with no
    ///     Parameters heading in single-file output.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_SubprogramWithParameters_EmitsParametersTableWithoutHeading()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the parameters table is written and no Parameters heading exists
        var apiWriter = factory.GetWriter("", "api");
        Assert.Contains(apiWriter.Operations.OfType<TableOperation>(), t => t.Headers.SequenceEqual(["Name", "Type", "Description"]));
        Assert.DoesNotContain(apiWriter.Operations.OfType<HeadingOperation>(), h => h.Text.Equals("Parameters", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a function subprogram emits a bold Returns paragraph, as C++ and .NET members
    ///     do, with no Returns heading in single-file output.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_FunctionSubprogram_EmitsReturnsParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the returns text is a bold-labeled paragraph because ReturnType is set; no Returns heading
        var apiWriter = factory.GetWriter("", "api");
        Assert.Contains(new ParagraphOperation("**Returns:** The natural value."), apiWriter.Operations);
        Assert.DoesNotContain(apiWriter.Operations.OfType<HeadingOperation>(), h => h.Text.Equals("Returns", StringComparison.Ordinal));
    }

    /// <summary>Validates that the Parameters table headers are Name, Type, Description (no Mode column).</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_SubprogramWithParameters_ParametersTableHasCorrectHeaders()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: Parameters table headers must be Name | Type | Description (no Mode column)
        var apiWriter = factory.GetWriter("", "api");
        var table = apiWriter.Operations.OfType<TableOperation>()
            .First(t => t.Headers.Length == 3 && t.Headers[0] == "Name" && t.Headers[1] == "Type");
        Assert.Equal(["Name", "Type", "Description"], table.Headers);
    }

    /// <summary>Validates that a parameter with no direction shows the bare type name in the Type cell.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_SubprogramWithPlainParameter_TypeCellIsBareTypeName()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: parameter with empty Mode emits bare type name without direction prefix
        var apiWriter = factory.GetWriter("", "api");
        var table = apiWriter.Operations.OfType<TableOperation>()
            .First(t => t.Headers.Length == 3 && t.Headers[0] == "Name" && t.Headers[1] == "Type");
        var row = Assert.Single(table.Rows);
        Assert.Equal("v", row[0]);
        Assert.Equal("STD_LOGIC_VECTOR", row[1]);
        Assert.Equal("The input vector.", row[2]);
    }

    /// <summary>Validates that a parameter with a direction and class keyword shows direction-prefixed type, class stripped.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_SubprogramWithDirectedParameter_TypeCellPrefixedWithDirection()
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
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: SIGNAL is stripped, OUT is prefixed to the type name
        var apiWriter = factory.GetWriter("", "api");
        var table = apiWriter.Operations.OfType<TableOperation>()
            .First(t => t.Headers.Length == 3 && t.Headers[0] == "Name" && t.Headers[1] == "Type");
        var row = Assert.Single(table.Rows);
        Assert.Equal("OUT STD_LOGIC_VECTOR", row[1]);
    }

    /// <summary>Validates that a configured title replaces the default top heading text.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_CustomTitle_UsesTitleHeading()
    {
        // Arrange: a custom title at the default depth
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildMinimalData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, Title = "Counter Reference" };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the first heading is the custom title at H1 and the default text is gone
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.Equal(new HeadingOperation(1, "Counter Reference"), headings[0]);
        Assert.DoesNotContain(headings, h => h.Text.Contains("API Reference", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that omitting the title leaves out the top heading and puts the Entities
    ///     group heading, and every heading below it, one level higher at the configured depth.
    /// </summary>
    /// <param name="depth">The configured heading depth.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void VhdlEmitterSingleFile_Emit_OmitTitle_FirstHeadingIsGroupAtDepth(int depth)
    {
        // Arrange: omit the title at the given depth, for an entity with a generic so it has a Generics section
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildEntityData([new VhdlGenericDoc("WIDTH", "natural", "8", null)], []);
        var config = new EmitConfig { Format = OutputFormat.SingleFile, HeadingDepth = depth, OmitTitle = true };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: no title, Entities first at the depth, the entity one level below, its sections two below
        var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().ToList();
        Assert.DoesNotContain(headings, h => h.Text.Contains("API Reference", StringComparison.Ordinal));
        Assert.Equal(new HeadingOperation(depth, "Entities"), headings[0]);
        Assert.Contains(new HeadingOperation(depth + 1, "MyEntity"), headings);
        Assert.Contains(new HeadingOperation(depth + 2, "Generics"), headings);
    }

    /// <summary>
    ///     Validates that with compact members the entity and package stay headings and their sections
    ///     and subprograms become anchored bold entries, so no heading is deeper than the declaration level.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_CompactMembers_SectionsAreAnchoredEntries()
    {
        // Arrange: a package with one function
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the package is H3, nothing is deeper, and the subprogram is an anchored entry
        var operations = factory.GetWriter("", "api").Operations;
        var headings = operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(new HeadingOperation(3, "my_pkg"), headings);
        Assert.Equal(3, headings.Max(h => h.Level));
        Assert.Contains(new ParagraphOperation(@"<a id=""to_natural""></a>**to\_natural**"), operations);
    }

    /// <summary>
    ///     Validates that with compact members a section whose title has the slug of a later package
    ///     heading gets an anchor numbered past that heading, so every heading and anchor id on the page
    ///     is unique.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_CompactSectionNamedLikeLaterPackage_AllIdsUnique()
    {
        // Arrange: an entity with a Ports section, then a package named ports
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var doc = new VhdlDocComment("Documented.", null, []);
        var entity = new VhdlEntityDecl("counter", [], [new VhdlPortDoc("clk", "IN", "std_logic", null)], doc);
        var pkg = new VhdlPackageDecl("ports", doc, [], [], [], []);
        var fileModels = new List<VhdlFileModel> { new("counter.vhd", [entity], [], [pkg]) };
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new VhdlEmitterSingleFile(new VhdlEmitter(options, fileModels), fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the package heading keeps the id ports, so the earlier Ports entry takes ports-1
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, "ports"), operations);
        Assert.Contains(new ParagraphOperation("<a id=\"ports-1\"></a>**Ports**"), operations);
    }

    /// <summary>
    ///     Validates that with compact members and a declaration level deeper than H6 the emitter
    ///     throws before creating the <c>api.md</c> writer, so no writer is opened and left undisposed.
    /// </summary>
    /// <param name="headingDepth">The configured heading depth.</param>
    /// <param name="omitTitle">Whether the title is omitted, which moves every heading up one level.</param>
    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void VhdlEmitterSingleFile_Emit_CompactMembersMemberLevelAboveH6_ThrowsWithoutOpeningWriter(int headingDepth, bool omitTitle)
    {
        // Arrange: a configuration whose entity/package level (depth+2) is H7
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();
        var config = new EmitConfig
        {
            Format = OutputFormat.SingleFile,
            HeadingDepth = headingDepth,
            OmitTitle = omitTitle,
            CompactMembers = true,
        };

        // Act / Assert: the level is rejected and no writer was created
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext()));
        Assert.Empty(factory.Writers);
    }

    /// <summary>Validates that the default configuration writes no explicit anchors, keeping the output unchanged.</summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_DefaultConfig_NoAnchorsEmitted()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithParameterizedSubprogramData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the subprogram is an H4 heading and no paragraph carries an anchor
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(4, "to_natural"), operations);
        Assert.DoesNotContain(operations.OfType<ParagraphOperation>(), p => p.Text.Contains("<a id=", StringComparison.Ordinal));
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
    ///     Validates that the documented internals of an architecture are listed after its paragraph in
    ///     single-file output, and that undocumented internals are left out.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_ArchitectureWithInternals_ListsDocumentedOnly()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithInternalsAndFileDoc();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var archIndex = operations.IndexOf(new ParagraphOperation("**rtl** (`seq.vhd`): RTL."));
        Assert.True(archIndex >= 0, "Expected the architecture paragraph");
        Assert.Equal(new ParagraphOperation(ExpectedInternals()), operations[archIndex + 1]);
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.DoesNotContain(paragraphs, p => p.Contains("hidden_t", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("scratch", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("hidden_proc", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the file-level description is shown after the details of every entity and package
    ///     declared in the file, before the Tests heading, in single-file output.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_FileDoc_ShownWithEntityAndPackage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildDataWithInternalsAndFileDoc();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var fileParagraph = new ParagraphOperation("File `seq.vhd`: The file.");
        var entityFileIndex = operations.IndexOf(fileParagraph);
        Assert.Equal(new ParagraphOperation("Entity details."), operations[entityFileIndex - 1]);
        Assert.Equal(new ParagraphOperation("File details."), operations[entityFileIndex + 1]);
        Assert.Equal("Tests", Assert.IsType<HeadingOperation>(operations[entityFileIndex + 2]).Text);
        var pkgIndex = operations.FindIndex(o => o is HeadingOperation { Text: "seq_pkg" });
        var pkgFileIndex = operations.FindIndex(pkgIndex, o => o.Equals(fileParagraph));
        Assert.Equal(new ParagraphOperation("A package."), operations[pkgFileIndex - 1]);
        Assert.Equal(new ParagraphOperation("File details."), operations[pkgFileIndex + 1]);
    }
    /// <summary>
    ///     Validates that the single-file emitter completes its <c>api.md</c> page, with and without
    ///     compact members, so that the page is published.
    /// </summary>
    /// <param name="compactMembers">Whether member headings are written as compact entries.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VhdlEmitterSingleFile_Emit_PackageWithSubprograms_CompletesPage(bool compactMembers)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithSubprogramsData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = compactMembers }, new InMemoryContext());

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
    public void VhdlEmitterSingleFile_Emit_PackageWithSubprograms_StartsWithDuplicateHeadingsDirective(bool compactMembers, bool omitTitle)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildPackageWithSubprogramsData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = compactMembers, OmitTitle = omitTitle, HeadingDepth = 2 };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the first block of api.md is the directive, and it appears once
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Equal(new ParagraphOperation("<!-- markdownlint-disable MD024 -->"), operations[0]);
        Assert.Single(operations, op => op is ParagraphOperation { Text: "<!-- markdownlint-disable MD024 -->" });
    }

    /// <summary>
    ///     Validates that extended identifiers render literally in single-file output: their backslashes
    ///     and asterisks are escaped in headings, bold entries, and table cells, while a pipe is left for
    ///     the table writer.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_ExtendedIdentifiers_EscapesHeadingsEntriesAndCells()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildExtendedIdentifierData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: headings
        var operations = factory.GetWriter("", "api").Operations;
        Assert.Contains(new HeadingOperation(3, @"\\my\*name\\"), operations);
        Assert.Contains(new HeadingOperation(3, @"\\my|pkg\\"), operations);
        Assert.Contains(new HeadingOperation(4, @"\\my\*func\\"), operations);

        // Assert: bold entries of the architecture, type, constant, and component
        Assert.Contains(new ParagraphOperation(@"**\\rtl\*\\** (`ext.vhd`): Documented."), operations);
        Assert.Contains(new ParagraphOperation(@"**\\t\*\\** — `(a, b)`"), operations);
        Assert.Contains(new ParagraphOperation(@"**\\k\\** : `natural` = `0`"), operations);
        Assert.Contains(new ParagraphOperation(@"**\\comp\*\\** — Documented."), operations);

        // Assert: table cells
        var cells = operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(@"\\w|d\\", cells);
        Assert.Contains(@"\\a|b\\", cells);
        Assert.Contains(@"\\x\*\\", cells);
    }

    /// <summary>
    ///     Validates that with compact members the anchor of an extended identifier is the GitHub slug of
    ///     the identifier: the backslashes and punctuation are dropped, and the escapes of the rendered
    ///     text do not change it.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_ExtendedIdentifiers_AnchorsAreSlugOfIdentifier()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildExtendedIdentifierData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: the subprogram entry is escaped once and anchored with the slug of the raw identifier
        var anchor = PageAnchorAllocator.Slug(@"\my*func\");
        Assert.Equal("my" + "func", anchor);
        Assert.Contains(
            new ParagraphOperation($@"<a id=""{anchor}""></a>**\\my\*func\\**"),
            factory.GetWriter("", "api").Operations);
    }

    /// <summary>
    ///     Validates that two extended-identifier entities that differ only in case each list only their
    ///     own architecture, because extended identifiers are case-sensitive.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_ExtendedEntitiesDifferingInCase_ListOwnArchitecturesOnly()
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
        new VhdlEmitterSingleFile(new VhdlEmitter(options, fileModels), fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: each entity section holds only its own architecture
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var upper = operations.IndexOf(new HeadingOperation(3, @"\\Bus\\"));
        var lower = operations.IndexOf(new HeadingOperation(3, @"\\bus\\"));
        Assert.True(upper >= 0 && lower > upper);
        var upperSection = operations.Skip(upper).Take(lower - upper).OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        var lowerSection = operations.Skip(lower).OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(upperSection, p => p.StartsWith("**upper_rtl**", StringComparison.Ordinal));
        Assert.DoesNotContain(upperSection, p => p.StartsWith("**lower_rtl**", StringComparison.Ordinal));
        Assert.Contains(lowerSection, p => p.StartsWith("**lower_rtl**", StringComparison.Ordinal));
        Assert.DoesNotContain(lowerSection, p => p.StartsWith("**upper_rtl**", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that two extended-identifier parameters that differ only in case each show their own
    ///     <c>@param</c> description, because extended identifiers are case-sensitive.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_ExtendedParametersDifferingInCase_DescribeOwnParameters()
    {
        // Arrange: a procedure with parameters \Bus\ and \bus\, each with its own description
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildSubprogramWithParameters(
            [new VhdlParamDecl(@"\Bus\", "IN", "std_logic"), new VhdlParamDecl(@"\bus\", "IN", "std_logic")],
            [new VhdlParamDoc(@"\Bus\", "Upper bus."), new VhdlParamDoc(@"\bus\", "Lower bus.")]);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: each row carries the description written for that exact identifier
        var table = factory.GetWriter("", "api").Operations.OfType<TableOperation>()
            .Single(t => t.Headers.SequenceEqual(["Name", "Type", "Description"]));
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal((@"\\Bus\\", "Upper bus."), (table.Rows[0][0], table.Rows[0][2]));
        Assert.Equal((@"\\bus\\", "Lower bus."), (table.Rows[1][0], table.Rows[1][2]));
    }

    /// <summary>
    ///     Validates that a basic-identifier parameter still finds its <c>@param</c> description when the
    ///     description names it in a different case, because basic identifiers are case-insensitive.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_BasicParameterDifferingInCase_ShowsDescription()
    {
        // Arrange: parameter Count documented as COUNT
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildSubprogramWithParameters(
            [new VhdlParamDecl("Count", "IN", "natural")],
            [new VhdlParamDoc("COUNT", "The count.")]);

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the description is matched regardless of case
        var table = factory.GetWriter("", "api").Operations.OfType<TableOperation>()
            .Single(t => t.Headers.SequenceEqual(["Name", "Type", "Description"]));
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
    ///     Builds a package <c>counter_pkg</c> with a documented protected type <c>counter_t</c> whose methods are
    ///     <c>increment(natural)</c>, the function <c>get</c>, and the overloads <c>set(string)</c> and
    ///     <c>set(natural)</c>, and with the overloaded package procedures <c>log(string)</c> and
    ///     <c>log(string, natural)</c>.
    /// </summary>
    /// <returns>The emitter and the file models.</returns>
    internal static (VhdlEmitter Emitter, IReadOnlyList<VhdlFileModel> FileModels) BuildProtectedTypeData()
    {
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        static VhdlSubprogramDecl Procedure(string name, string summary, params (string Name, string Type)[] parameters) =>
            new(
                name,
                VhdlSubprogramKind.Procedure,
                $"procedure {name}({string.Join("; ", parameters.Select(p => $"{p.Name} : {p.Type}"))})",
                parameters.Select(p => new VhdlParamDecl(p.Name, string.Empty, p.Type)).ToList(),
                null,
                new VhdlDocComment(summary, null, []))
            {
                ParameterTypes = parameters.Select(p => p.Type).ToList(),
            };
        var get = new VhdlSubprogramDecl(
            "get",
            VhdlSubprogramKind.Function,
            "impure function get return natural",
            [],
            "natural",
            new VhdlDocComment("Returns the count.", null, [], "The current count."));
        var counter = new VhdlTypeDecl("counter_t", "protected\nend protected counter_t", new VhdlDocComment("A shared counter.", null, []))
        {
            IsProtected = true,
            Methods =
            [
                Procedure("increment", "Adds n.", ("n", "natural")),
                get,
                Procedure("set", "Sets from text.", ("s", "string")),
                Procedure("set", "Sets the count.", ("v", "natural")),
            ],
        };
        var pkg = new VhdlPackageDecl(
            "counter_pkg",
            new VhdlDocComment("Counters.", null, []),
            [counter],
            [],
            [],
            [Procedure("log", "Logs.", ("msg", "string")), Procedure("log", "Logs at a level.", ("msg", "string"), ("level", "natural"))]);
        var fileModels = new List<VhdlFileModel> { new("counter_pkg.vhd", [], [], [pkg]) };
        return (new VhdlEmitter(options, fileModels), fileModels);
    }

    /// <summary>
    ///     Validates that the methods of a protected type are written in its Types entry after a Methods label,
    ///     each as a bold label and kind followed by the subprogram layout (signature, summary, parameters table,
    ///     and Returns paragraph), with overloaded methods labeled by their type profile.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_ProtectedType_WritesMethodsInTypeEntry()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildProtectedTypeData();

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: the type entry names its kind and lists its methods below the Methods label
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var typeIndex = operations.IndexOf(new ParagraphOperation("**counter_t** — `protected`"));
        Assert.True(typeIndex >= 0, "Expected the protected type entry");
        Assert.Equal(new ParagraphOperation("A shared counter."), operations[typeIndex + 1]);
        Assert.Equal(new ParagraphOperation("**Methods:**"), operations[typeIndex + 2]);
        Assert.Equal(new ParagraphOperation("**increment** — *Procedure*"), operations[typeIndex + 3]);
        Assert.Equal(new SignatureOperation("vhdl", "procedure increment(n : natural)"), operations[typeIndex + 4]);
        Assert.Equal(new ParagraphOperation("Adds n."), operations[typeIndex + 5]);
        Assert.Equal(["n", "natural", VhdlEmitter.NoDescriptionPlaceholder], Assert.IsType<TableOperation>(operations[typeIndex + 6]).Rows[0]);
        Assert.Equal(new ParagraphOperation("**get** — *Function*"), operations[typeIndex + 7]);
        Assert.Equal(new SignatureOperation("vhdl", "impure function get return natural"), operations[typeIndex + 8]);
        Assert.Equal(new ParagraphOperation("Returns the count."), operations[typeIndex + 9]);
        Assert.Equal(new ParagraphOperation("**Returns:** The current count."), operations[typeIndex + 10]);
        Assert.Equal(new ParagraphOperation("**set(string)** — *Procedure*"), operations[typeIndex + 11]);
        Assert.Contains(new ParagraphOperation("**set(natural)** — *Procedure*"), operations);

        // No method gets a heading: the subprogram headings are the deepest headings
        Assert.Equal(["log(string)", "log(string, natural)"], operations.OfType<HeadingOperation>().Where(h => h.Level == 4 && h.Text.StartsWith("log", StringComparison.Ordinal)).Select(h => h.Text));
        Assert.DoesNotContain(operations.OfType<HeadingOperation>(), h => h.Text.StartsWith("set", StringComparison.Ordinal) || h.Text == "get");
    }

    /// <summary>
    ///     Validates that overloaded package subprograms get distinct headings and anchors labeled with their
    ///     type profile, while a subprogram that is not overloaded keeps its plain name.
    /// </summary>
    [Fact]
    public void VhdlEmitterSingleFile_Emit_OverloadedSubprograms_HeadingsAndAnchorsDistinct()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, fileModels) = BuildProtectedTypeData();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act
        new VhdlEmitterSingleFile(emitter, fileModels).Emit(factory, config, new InMemoryContext());

        // Assert: each overload is an entry with its own anchor, the slug of its label
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains($@"<a id=""{PageAnchorAllocator.Slug("log(string)")}""></a>**log(string)**", paragraphs);
        Assert.Contains($@"<a id=""{PageAnchorAllocator.Slug("log(string, natural)")}""></a>**log(string, natural)**", paragraphs);
        Assert.NotEqual(PageAnchorAllocator.Slug("log(string)"), PageAnchorAllocator.Slug("log(string, natural)"));
    }
}
