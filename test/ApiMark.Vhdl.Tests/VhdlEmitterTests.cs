using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Vhdl.VhdlAst;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="VhdlEmitter"/>.</summary>
public class VhdlEmitterTests
{
    /// <summary>Validates that VhdlEmitter implements the IApiEmitter interface.</summary>
    [Fact]
    public void VhdlEmitter_ImplementsIApiEmitter()
    {
        // Arrange: create a minimal emitter
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var emitter = new VhdlEmitter(options, []);

        // Assert: VhdlEmitter must be assignable to IApiEmitter
        Assert.IsType<IApiEmitter>(emitter, exactMatch: false);
    }

    /// <summary>Validates that passing null factory to Emit throws ArgumentNullException.</summary>
    [Fact]
    public void VhdlEmitter_Emit_NullFactory_ThrowsArgumentNullException()
    {
        // Arrange: build an emitter with no file models
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var emitter = new VhdlEmitter(options, []);

        // Act / Assert: null factory must be rejected immediately
        Assert.Throws<ArgumentNullException>(() =>
            emitter.Emit(null!, new EmitConfig(), new InMemoryContext()));
    }

    /// <summary>Validates that GradualDisclosure format produces more than one output writer (api.md plus at least one entity page).</summary>
    [Fact]
    public void VhdlEmitter_Emit_GradualDisclosureFormat_ProducesMultipleOutputFiles()
    {
        // Arrange: build an emitter with one entity so GD format writes api.md and an entity page
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("MyEntity", [], [], new VhdlDocComment("A test entity.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity], [], []);
        var emitter = new VhdlEmitter(options, [fileModel]);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act: emit with the default (GradualDisclosure) format
        emitter.Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: api.md plus at least one entity page means more than one writer
        Assert.True(factory.Writers.Count > 1, "Expected more than one output writer for GradualDisclosure format");
    }

    /// <summary>Validates that SingleFile format produces exactly one writer keyed "api".</summary>
    [Fact]
    public void VhdlEmitter_Emit_SingleFileFormat_ProducesSingleOutputFile()
    {
        // Arrange: build an emitter with one entity
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var entity = new VhdlEntityDecl("MyEntity", [], [], new VhdlDocComment("A test entity.", null, []));
        var fileModel = new VhdlFileModel("test.vhd", [entity], [], []);
        var emitter = new VhdlEmitter(options, [fileModel]);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act: emit with SingleFile format
        emitter.Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert: exactly one writer keyed "api"
        Assert.Single(factory.Writers);
        Assert.True(factory.HasWriter("", "api"), "Expected the single writer to be keyed 'api'");
    }

    /// <summary>Validates that when no file models exist, Emit produces no writers.</summary>
    [Fact]
    public void VhdlEmitter_Emit_EmptyFileModels_ProducesNoOutput()
    {
        // Arrange: build an emitter with an empty file models list
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib" };
        var emitter = new VhdlEmitter(options, []);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act: emit — empty models should return early with no output
        emitter.Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: no writers created
        Assert.Empty(factory.Writers);
    }

    /// <summary>
    ///     Validates that the names of architecture internals are escaped and their code texts are code
    ///     spans, so extended identifiers render literally in the list.
    /// </summary>
    [Fact]
    public void VhdlEmitter_FormatArchitectureInternals_ExtendedIdentifiers_EscapesNamesAndFencesCode()
    {
        // Arrange
        var doc = new VhdlDocComment("Documented.", null, []);
        var arch = new VhdlArchitectureDecl("rtl", "e", doc)
        {
            Types = [new VhdlTypeDecl(@"\st*\", "(idle,\n    run)", doc)],
            Constants = [new VhdlConstantDecl(@"\k|v\", "natural", "0", doc)],
            Signals = [new VhdlSignalDecl(@"\s_\", "bit", "'1'", doc)],
            Processes = [new VhdlProcessDecl(@"\p*\", doc)],
        };

        // Act
        var internals = VhdlEmitter.FormatArchitectureInternals(arch);

        // Assert
        Assert.Equal(
            @"- **\\st\*\\** (type `(idle, run)`): Documented." + "\n" +
            @"- **\\k|v\\** (constant `natural` = `0`): Documented." + "\n" +
            @"- **\\s\_\\** (signal `bit` = `'1'`): Documented." + "\n" +
            @"- **\\p\*\\** (process): Documented.",
            internals);
    }

    /// <summary>
    ///     Validates the VHDL case rules for identifiers: basic identifiers match ignoring case, extended
    ///     identifiers match only exactly, and an extended identifier never matches a basic one.
    /// </summary>
    [Fact]
    public void VhdlEmitter_IdentifiersEqual_ExtendedAndBasic_FollowVhdlCaseRules()
    {
        // Act / Assert
        Assert.True(VhdlEmitter.IdentifiersEqual("Counter", "COUNTER"));
        Assert.True(VhdlEmitter.IdentifiersEqual(@"\Bus\", @"\Bus\"));
        Assert.False(VhdlEmitter.IdentifiersEqual(@"\Bus\", @"\bus\"));
        Assert.False(VhdlEmitter.IdentifiersEqual(@"\bus\", "bus"));
        Assert.False(VhdlEmitter.IdentifiersEqual("bus", @"\bus\"));
    }

    /// <summary>
    ///     Validates that the ports table shows the LINKAGE direction and adds a Default column, with an empty
    ///     cell for a port without a default value, when at least one port has a default value.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WritePortsTable_PortWithDefault_AddsDefaultColumn()
    {
        // Arrange
        using var writer = new InMemoryMarkdownWriter();
        VhdlPortDoc[] ports =
        [
            new("lk", "LINKAGE", "std_logic", new VhdlDocComment("Linkage.", null, [])),
            new("d", "IN", "std_logic_vector(7 downto 0)", null) { DefaultValue = "(others => '0')" },
        ];

        // Act
        VhdlEmitter.WritePortsTable(writer, ports);

        // Assert
        var table = Assert.IsType<TableOperation>(Assert.Single(writer.Operations));
        Assert.Equal(["Name", "Direction", "Type", "Default", "Description"], table.Headers);
        Assert.Equal(["lk", "LINKAGE", "std_logic", string.Empty, "Linkage."], table.Rows[0]);
        Assert.Equal("(others =\\> '0')", table.Rows[1][3]);
    }

    /// <summary>Validates that the ports table has no Default column when no port has a default value.</summary>
    [Fact]
    public void VhdlEmitter_WritePortsTable_NoDefaults_OmitsDefaultColumn()
    {
        // Arrange
        using var writer = new InMemoryMarkdownWriter();

        // Act
        VhdlEmitter.WritePortsTable(writer, [new VhdlPortDoc("clk", "IN", "bit", null)]);

        // Assert
        var table = Assert.IsType<TableOperation>(Assert.Single(writer.Operations));
        Assert.Equal(["Name", "Direction", "Type", "Description"], table.Headers);
    }

    /// <summary>
    ///     Validates that the parameters table adds a Default column when a parameter has a default value, and
    ///     leaves it out otherwise.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WriteParametersTable_ParameterWithDefault_AddsDefaultColumn()
    {
        // Arrange
        using var withDefaults = new InMemoryMarkdownWriter();
        using var withoutDefaults = new InMemoryMarkdownWriter();
        var doc = new VhdlDocComment("Proc.", null, [new VhdlParamDoc("c", "The bit.")]);
        var procedure = new VhdlSubprogramDecl(
            "p",
            VhdlSubprogramKind.Procedure,
            "procedure p (a : out integer; c : in bit := '0')",
            [new VhdlParamDecl("a", "OUT", "integer"), new VhdlParamDecl("c", "IN", "bit") { DefaultValue = "'0'" }],
            null,
            doc);
        var plain = procedure with { Parameters = [new VhdlParamDecl("a", "OUT", "integer")] };

        // Act
        VhdlEmitter.WriteParametersTable(withDefaults, procedure);
        VhdlEmitter.WriteParametersTable(withoutDefaults, plain);

        // Assert
        var table = Assert.IsType<TableOperation>(Assert.Single(withDefaults.Operations));
        Assert.Equal(["Name", "Type", "Default", "Description"], table.Headers);
        Assert.Equal(["a", "OUT integer", string.Empty, VhdlEmitter.NoDescriptionPlaceholder], table.Rows[0]);
        Assert.Equal(["c", "IN bit", "'0'", "The bit."], table.Rows[1]);
        var plainTable = Assert.IsType<TableOperation>(Assert.Single(withoutDefaults.Operations));
        Assert.Equal(["Name", "Type", "Description"], plainTable.Headers);
    }

    /// <summary>
    ///     Validates that a record type is shown as <c>record</c> followed by a fields table with each field's
    ///     escaped name, type, and inline description.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WritePackageMembers_RecordType_WritesFieldsTable()
    {
        // Arrange
        using var writer = new InMemoryMarkdownWriter();
        var record = new VhdlTypeDecl("rec_t", "record\n  a : std_logic;\nend record", new VhdlDocComment("R", null, []))
        {
            Fields =
            [
                new VhdlRecordFieldDoc(@"\f*\", "std_logic", new VhdlDocComment("F1", null, [])),
                new VhdlRecordFieldDoc("b", "unsigned(7 downto 0)", null),
            ],
        };
        var pkg = new VhdlPackageDecl("p", null, [record], [], [], []);

        // Act
        VhdlEmitter.WritePackageMembers(writer, pkg, 2);

        // Assert
        Assert.Equal(
            [
                new HeadingOperation(2, "Types"),
                new ParagraphOperation("**rec_t** — `record`"),
                new ParagraphOperation("R"),
            ],
            writer.Operations.Take(3));
        var table = Assert.IsType<TableOperation>(writer.Operations[3]);
        Assert.Equal(["Name", "Type", "Description"], table.Headers);
        Assert.Equal([@"\\f\*\\", "std_logic", "F1"], table.Rows[0]);
        Assert.Equal(["b", "unsigned(7 downto 0)", VhdlEmitter.NoDescriptionPlaceholder], table.Rows[1]);
    }

    /// <summary>
    ///     Validates that a component is written with its summary and its generics and ports tables, each after
    ///     a bold label.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WritePackageMembers_ComponentWithGenericsAndPorts_WritesLabeledTables()
    {
        // Arrange
        using var writer = new InMemoryMarkdownWriter();
        var component = new VhdlComponentDecl("comp", new VhdlDocComment("C", null, []))
        {
            Generics = [new VhdlGenericDoc("G", "integer", "1", new VhdlDocComment("D1", null, []))],
            Ports = [new VhdlPortDoc("i", "IN", "std_logic", new VhdlDocComment("D2", null, []))],
        };
        var pkg = new VhdlPackageDecl("p", null, [], [], [component], []);

        // Act
        VhdlEmitter.WritePackageMembers(writer, pkg, 3);

        // Assert
        var operations = writer.Operations;
        Assert.Equal(new HeadingOperation(3, "Components"), operations[0]);
        Assert.Equal(new ParagraphOperation("**comp** — C"), operations[1]);
        Assert.Equal(new ParagraphOperation("**Generics:**"), operations[2]);
        Assert.Equal(["G", "integer", "1", "D1"], Assert.IsType<TableOperation>(operations[3]).Rows[0]);
        Assert.Equal(new ParagraphOperation("**Ports:**"), operations[4]);
        Assert.Equal(["i", "IN", "std_logic", "D2"], Assert.IsType<TableOperation>(operations[5]).Rows[0]);
    }

    /// <summary>
    ///     Validates that a package instantiation is written as an Instantiates paragraph with the package name
    ///     and generic map, and that the generics of a generic package get a Generics section.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WritePackageMembers_InstantiationAndGenerics_Written()
    {
        // Arrange
        using var instanceWriter = new InMemoryMarkdownWriter();
        using var genericWriter = new InMemoryMarkdownWriter();
        var instance = new VhdlPackageDecl("inst_pkg", null, [], [], [], [])
        {
            Instantiation = new VhdlPackageInstantiation("work.gen_pkg", "generic map (\n  N => 8)"),
        };
        var generic = new VhdlPackageDecl("gen_pkg", null, [], [], [], [])
        {
            Generics = [new VhdlGenericDoc("N", "natural", "4", new VhdlDocComment("D", null, []))],
        };

        // Act
        VhdlEmitter.WritePackageMembers(instanceWriter, instance, 2);
        VhdlEmitter.WritePackageMembers(genericWriter, generic, 2);

        // Assert
        Assert.Equal(
            [new ParagraphOperation("Instantiates `work.gen_pkg` with `generic map ( N => 8)`.")],
            instanceWriter.Operations);
        Assert.Equal(new HeadingOperation(2, "Generics"), genericWriter.Operations[0]);
        var table = Assert.IsType<TableOperation>(genericWriter.Operations[1]);
        Assert.Equal(["N", "natural", "4", "D"], table.Rows[0]);
    }

    /// <summary>
    ///     Validates that only the documented signals, shared variables, aliases, and attributes of a package are
    ///     listed, with their kinds, types, and values, and with names escaped.
    /// </summary>
    [Fact]
    public void VhdlEmitter_FormatOtherDeclarations_DocumentedOnly_ListedWithKinds()
    {
        // Arrange
        var doc = new VhdlDocComment("Documented.", null, []);
        var pkg = new VhdlPackageDecl("p", null, [], [], [], [])
        {
            OtherDeclarations =
            [
                new VhdlOtherDecl(@"\s*\", VhdlOtherDeclKind.Signal, "std_logic", "'0'", doc),
                new VhdlOtherDecl("hidden", VhdlOtherDeclKind.Signal, "bit", null, null),
                new VhdlOtherDecl("shv", VhdlOtherDeclKind.SharedVariable, "integer", null, doc),
                new VhdlOtherDecl("w", VhdlOtherDeclKind.Alias, null, "WIDTH", doc),
                new VhdlOtherDecl("n", VhdlOtherDeclKind.Alias, "natural", "WIDTH", doc),
                new VhdlOtherDecl("keep", VhdlOtherDeclKind.Attribute, "boolean", null, doc),
            ],
        };

        // Act
        var text = VhdlEmitter.FormatOtherDeclarations(pkg);

        // Assert
        Assert.Equal(
            @"- **\\s\*\\** (signal `std_logic` = `'0'`): Documented." + "\n" +
            "- **shv** (shared variable `integer`): Documented.\n" +
            "- **w** (alias of `WIDTH`): Documented.\n" +
            "- **n** (alias `natural` of `WIDTH`): Documented.\n" +
            "- **keep** (attribute `boolean`): Documented.",
            text);
    }

    /// <summary>
    ///     Validates that a package whose signals, shared variables, aliases, and attributes are all undocumented
    ///     gets no Other Declarations section.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WritePackageMembers_UndocumentedOtherDeclarations_NoSection()
    {
        // Arrange
        using var writer = new InMemoryMarkdownWriter();
        var pkg = new VhdlPackageDecl("p", null, [], [], [], [])
        {
            OtherDeclarations = [new VhdlOtherDecl("s", VhdlOtherDeclKind.Signal, "bit", null, null)],
        };

        // Act
        VhdlEmitter.WritePackageMembers(writer, pkg, 2);

        // Assert
        Assert.Null(VhdlEmitter.FormatOtherDeclarations(pkg));
        Assert.Empty(writer.Operations);
    }

    /// <summary>Builds an undocumented procedure with the given parameter types.</summary>
    /// <param name="name">The procedure name.</param>
    /// <param name="types">The parameter types, one parameter per type.</param>
    /// <returns>The procedure declaration.</returns>
    private static VhdlSubprogramDecl Procedure(string name, params string[] types) =>
        new(name, VhdlSubprogramKind.Procedure, $"procedure {name}", types.Select((t, i) => new VhdlParamDecl($"p{i}", string.Empty, t)).ToList(), null, null)
        {
            ParameterTypes = types,
        };

    /// <summary>
    ///     Validates that the overload label lists the parameter types (including file parameters, which have no
    ///     parameter row), collapses whitespace, adds the return type of a function, and falls back to the
    ///     parameters of a model without a parameter type profile.
    /// </summary>
    [Fact]
    public void VhdlEmitter_BuildOverloadLabel_ProcedureAndFunction_ListsTypeProfile()
    {
        // Arrange
        var procedure = Procedure("dump", "text", "string") with { Parameters = [new VhdlParamDecl("prefix", "IN", "string")] };
        var function = new VhdlSubprogramDecl("to_slv", VhdlSubprogramKind.Function, "function to_slv", [], "std_logic_vector(7\n  downto 0)", null)
        {
            ParameterTypes = ["integer"],
        };
        var parameterless = new VhdlSubprogramDecl("get", VhdlSubprogramKind.Function, "impure function get return natural", [], "natural", null);
        var handBuilt = new VhdlSubprogramDecl("p", VhdlSubprogramKind.Procedure, "procedure p", [new VhdlParamDecl("a", "OUT", "bit")], null, null);

        // Act / Assert
        Assert.Equal("dump(text, string)", VhdlEmitter.BuildOverloadLabel(procedure));
        Assert.Equal("to_slv(integer) return std_logic_vector(7 downto 0)", VhdlEmitter.BuildOverloadLabel(function));
        Assert.Equal("get() return natural", VhdlEmitter.BuildOverloadLabel(parameterless));
        Assert.Equal("p(bit)", VhdlEmitter.BuildOverloadLabel(handBuilt));
    }

    /// <summary>
    ///     Validates that only subprograms whose name is overloaded in the list (by the VHDL identifier rules)
    ///     are labeled with their type profile, while the others keep their plain name.
    /// </summary>
    [Fact]
    public void VhdlEmitter_BuildSubprogramLabels_OverloadedNames_LabeledWithTypeProfile()
    {
        // Arrange
        VhdlSubprogramDecl[] subprograms =
        [
            Procedure("log", "string"),
            Procedure("Log", "string", "natural"),
            Procedure("run"),
            Procedure(@"\Run\"),
        ];

        // Act
        var labels = VhdlEmitter.BuildSubprogramLabels(subprograms);

        // Assert
        Assert.Equal(["log(string)", "Log(string, natural)", "run", @"\Run\"], labels);
    }

    /// <summary>
    ///     Validates that a protected type is shown as <c>protected</c>, followed by its generics table and,
    ///     after a bold Methods label, the methods written by the caller; a protected type without methods gets
    ///     no Methods label.
    /// </summary>
    [Fact]
    public void VhdlEmitter_WritePackageMembers_ProtectedType_WritesGenericsAndMethods()
    {
        // Arrange
        using var writer = new InMemoryMarkdownWriter();
        var counter = new VhdlTypeDecl("counter_t", "protected\n  procedure inc;\nend protected", new VhdlDocComment("C", null, []))
        {
            IsProtected = true,
            Generics = [new VhdlGenericDoc("depth", "natural", "4", null)],
            Methods = [Procedure("inc")],
        };
        var empty = new VhdlTypeDecl("empty_t", "protected\nend protected", null) { IsProtected = true };
        var pkg = new VhdlPackageDecl("p", null, [counter, empty], [], [], []);
        var written = new List<string>();

        // Act
        VhdlEmitter.WritePackageMembers(writer, pkg, 2, type => written.Add(type.Name));

        // Assert
        var operations = writer.Operations;
        Assert.Equal(new HeadingOperation(2, "Types"), operations[0]);
        Assert.Equal(new ParagraphOperation("**counter_t** — `protected`"), operations[1]);
        Assert.Equal(new ParagraphOperation("C"), operations[2]);
        Assert.Equal(new ParagraphOperation("**Generics:**"), operations[3]);
        Assert.Equal(["depth", "natural", "4", VhdlEmitter.NoDescriptionPlaceholder], Assert.IsType<TableOperation>(operations[4]).Rows[0]);
        Assert.Equal(new ParagraphOperation("**Methods:**"), operations[5]);
        Assert.Equal(new ParagraphOperation("**empty_t** — `protected`"), operations[6]);
        Assert.Equal(new ParagraphOperation(VhdlEmitter.NoDescriptionPlaceholder), operations[7]);
        Assert.Equal(8, operations.Count);
        Assert.Equal(["counter_t"], written);
    }

    /// <summary>
    ///     Validates that a protected type among architecture internals is shown as <c>protected</c> and followed
    ///     by a nested item for each documented method, overloads labeled with their type profile.
    /// </summary>
    [Fact]
    public void VhdlEmitter_FormatArchitectureInternals_ProtectedType_ListsDocumentedMethods()
    {
        // Arrange
        var doc = new VhdlDocComment("Documented.", null, []);
        var arch = new VhdlArchitectureDecl("rtl", "e", doc)
        {
            Types =
            [
                new VhdlTypeDecl("counter_t", "protected\n  procedure inc;\nend protected", doc)
                {
                    IsProtected = true,
                    Methods =
                    [
                        Procedure("inc") with { Doc = doc },
                        Procedure("inc", "natural") with { Doc = doc },
                        Procedure("reset"),
                        new VhdlSubprogramDecl("get", VhdlSubprogramKind.Function, "impure function get return natural", [], "natural", doc),
                    ],
                },
            ],
        };

        // Act
        var internals = VhdlEmitter.FormatArchitectureInternals(arch);

        // Assert
        Assert.Equal(
            "- **counter_t** (type `protected`): Documented.\n" +
            "  - **inc()** (procedure): Documented.\n" +
            "  - **inc(natural)** (procedure): Documented.\n" +
            "  - **get** (function): Documented.",
            internals);
    }
}
