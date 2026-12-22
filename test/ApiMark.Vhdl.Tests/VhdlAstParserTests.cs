using System.Linq;
using ApiMark.Vhdl.VhdlAst;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="VhdlAstParser"/>.</summary>
public class VhdlAstParserTests
{
    /// <summary>
    ///     Reads a VHDL file and parses its text, as <see cref="VhdlGenerator"/> does after reading the file
    ///     through its source scope.
    /// </summary>
    /// <param name="path">The path of the file to parse.</param>
    /// <returns>The parsed file model.</returns>
    private static VhdlFileModel ParseFile(string path) => VhdlAstParser.Parse(path, File.ReadAllText(path));

    /// <summary>Validates that inline Doxygen emphasis commands are converted to Markdown in doc comments.</summary>
    [Fact]
    public void VhdlAstParser_Parse_InlineEmphasisCommands_ConvertedToMarkdown()
    {
        // Arrange: entity with emphasis in brief, details (including a code span and fence) and a port comment
        var path = Path.Join(Path.GetTempPath(), $"emphasis-{Guid.NewGuid():N}.vhd");
        File.WriteAllText(path, string.Join(
            "\n",
            "--! @brief Does @b bold, then \\em soft. and `@b kept` mail a@b x.",
            "--!",
            "--! Details with @c code and @a word;",
            "--! ```",
            "--! @b fenced",
            "--! ```",
            "ENTITY emphasized IS",
            "    PORT (",
            "        clk : IN BIT --! Clock @e input",
            "    );",
            "END ENTITY emphasized;"));
        try
        {
            // Act
            var model = ParseFile(path);

            // Assert
            var entity = Assert.Single(model.Entities);
            Assert.NotNull(entity.Doc);
            Assert.Equal("Does **bold**, then *soft*. and `@b kept` mail a@b x.", entity.Doc.Summary);
            Assert.NotNull(entity.Doc.Details);
            Assert.Contains("Details with `code` and *word*;", entity.Doc.Details);
            Assert.Contains("@b fenced", entity.Doc.Details);
            var port = Assert.Single(entity.Ports);
            Assert.NotNull(port.Doc);
            Assert.Equal("Clock *input*", port.Doc.Summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that VHDL code blocks get a language hint, defaulting to vhdl.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CodeBlocks_FencedWithLanguage()
    {
        // Arrange
        var path = Path.Join(Path.GetTempPath(), $"code-fence-{Guid.NewGuid():N}.vhd");
        File.WriteAllText(path, string.Join(
            "\n",
            "--! @brief Summary.",
            "--!",
            "--! @code",
            "--! a <= b;",
            "--! @endcode",
            "--! @code{.py}",
            "--! print(1)",
            "--! @endcode",
            "--! ```",
            "--! c <= d;",
            "--! ```",
            "ENTITY fence IS",
            "END ENTITY fence;"));
        try
        {
            // Act
            var entity = Assert.Single(ParseFile(path).Entities);

            // Assert
            Assert.NotNull(entity.Doc?.Details);
            Assert.Contains("```vhdl\na <= b;\n```", entity.Doc.Details);
            Assert.Contains("```py\nprint(1)\n```", entity.Doc.Details);
            Assert.Contains("```vhdl\nc <= d;\n```", entity.Doc.Details);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a doc comment starting with @code and lacking @brief still produces a fenced block.</summary>
    [Fact]
    public void VhdlAstParser_Parse_LeadingCodeWithoutBrief_FencedAndNotSummary()
    {
        // Arrange
        var path = Path.Join(Path.GetTempPath(), $"code-lead-{Guid.NewGuid():N}.vhd");
        File.WriteAllText(path, string.Join(
            "\n",
            "--! @code",
            "--! a <= b;",
            "--! @endcode",
            "ENTITY lead IS",
            "END ENTITY lead;"));
        try
        {
            // Act
            var entity = Assert.Single(ParseFile(path).Entities);

            // Assert
            Assert.NotNull(entity.Doc);
            Assert.True(string.IsNullOrEmpty(entity.Doc.Summary));
            Assert.Equal("```vhdl\na <= b;\n```", entity.Doc.Details);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that @test tags are collected in source order and removed from the details text.</summary>
    [Fact]
    public void VhdlAstParser_Parse_TestTags_CollectedAndRemovedFromDetails()
    {
        // Arrange: the inverter_tb fixture has a Test Abstract paragraph followed by two @test lines
        var path = FixturePaths.InverterTbVhd;

        // Act
        var entity = Assert.Single(ParseFile(path).Entities);

        // Assert: the tests are collected in order and the abstract stays as its own details paragraph
        Assert.NotNull(entity.Doc);
        Assert.Equal("Simple inverter.", entity.Doc.Summary);
        Assert.Equal(
            new[] { "Output is low when input is high.", "Output is high when input is low." },
            entity.Doc.Tests);
        Assert.Equal("**Test Abstract**\n\nDrives the input high and low and checks the output.", entity.Doc.Details);
    }

    /// <summary>
    ///     Validates that a line holding only a bold or emphasis label becomes its own paragraph, separated by blank
    ///     lines from the text before and after it.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_LabelLineFollowedByText_SeparateParagraph()
    {
        // Act: label forms with and without a colon, labels directly after text, a label already followed by a
        // blank line, a label at the end, and a label inside a fenced block
        var model = ParseText(
            "--! @brief Summary.",
            "--! **Test Abstract**",
            "--! Drives the input.",
            "--! __Inputs:__",
            "--! Clock and reset.",
            "--! *Note*:",
            "--! Synchronous.",
            "--! @b Outputs",
            "--! Count value.",
            "--! **Already separated**",
            "--!",
            "--! Text.",
            "--! ```",
            "--! **fenced**",
            "--! a <= b;",
            "--! ```",
            "--! **Trailing**",
            "ENTITY labeled IS",
            "END ENTITY labeled;");

        // Assert
        var entity = Assert.Single(model.Entities);
        Assert.NotNull(entity.Doc);
        Assert.Equal(
            string.Join(
                "\n",
                "**Test Abstract**",
                "",
                "Drives the input.",
                "",
                "__Inputs:__",
                "",
                "Clock and reset.",
                "",
                "*Note*:",
                "",
                "Synchronous.",
                "",
                "**Outputs**",
                "",
                "Count value.",
                "",
                "**Already separated**",
                "",
                "Text.",
                "```vhdl",
                "**fenced**",
                "a <= b;",
                "```",
                "",
                "**Trailing**"),
            entity.Doc.Details);
    }

    /// <summary>Validates that ordinary wrapped prose, including inline emphasis, keeps its single line breaks.</summary>
    [Fact]
    public void VhdlAstParser_Parse_WrappedProse_SoftBreaksUnchanged()
    {
        // Act: wrapped prose lines, one starting and one ending with emphasis but not solely a label
        var model = ParseText(
            "--! @brief Summary.",
            "--! Counts clock edges and",
            "--! **wraps** at the limit,",
            "--! then sets **done**",
            "--! **a** and **b**",
            "--! until reset.",
            "ENTITY wrapped IS",
            "END ENTITY wrapped;");

        // Assert
        var entity = Assert.Single(model.Entities);
        Assert.NotNull(entity.Doc);
        Assert.Equal(
            "Counts clock edges and\n**wraps** at the limit,\nthen sets **done**\n**a** and **b**\nuntil reset.",
            entity.Doc.Details);
    }

    /// <summary>Validates that inline commands in @test text are converted and that a @test tag without text is dropped.</summary>
    [Fact]
    public void VhdlAstParser_Parse_TestTagWithInlineCommand_Converted()
    {
        // Act: a @test with an inline command, a bare @test, and a @testing word that is not a tag
        var model = ParseText(
            "--! @brief Summary.",
            "--! @test Checks @c q after reset.",
            "--! @test",
            "--! @testing is ordinary text.",
            "ENTITY tagged IS",
            "END ENTITY tagged;");

        // Assert
        var entity = Assert.Single(model.Entities);
        Assert.NotNull(entity.Doc);
        Assert.Equal(new[] { "Checks `q` after reset." }, entity.Doc.Tests);
        Assert.Equal("@testing is ordinary text.", entity.Doc.Details);
    }

    /// <summary>Validates that a doc comment without @test tags has an empty Tests list.</summary>
    [Fact]
    public void VhdlAstParser_Parse_DocCommentWithoutTestTags_TestsEmpty()
    {
        // Arrange: counter.vhd documents its entity without any @test tag
        var path = FixturePaths.CounterVhd;

        // Act
        var entity = Assert.Single(ParseFile(path).Entities);

        // Assert
        Assert.NotNull(entity.Doc);
        Assert.Empty(entity.Doc.Tests);
    }

    /// <summary>Validates that the parser returns a non-null entity from the fixture file.</summary>
    [Fact]
    public void VhdlAstParser_Parse_FixtureFile_ReturnsEntity()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.GetFixtureFilePath("counter.vhd");

        // Act: invoke parser on the fixture
        var model = ParseFile(path);

        // Assert: result must contain at least one entity
        Assert.NotEmpty(model.Entities);
    }

    /// <summary>Validates that the entity has at least one generic.</summary>
    [Fact]
    public void VhdlAstParser_Parse_FixtureFile_EntityHasGenerics()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.GetFixtureFilePath("counter.vhd");

        // Act: invoke parser on the fixture
        var model = ParseFile(path);

        // Assert: single entity must have at least one generic
        var entity = Assert.Single(model.Entities);
        Assert.NotEmpty(entity.Generics);
    }

    /// <summary>Validates that the entity has at least one port.</summary>
    [Fact]
    public void VhdlAstParser_Parse_FixtureFile_EntityHasPorts()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.GetFixtureFilePath("counter.vhd");

        // Act: invoke parser on the fixture
        var model = ParseFile(path);

        // Assert: single entity must have at least one port
        var entity = Assert.Single(model.Entities);
        Assert.NotEmpty(entity.Ports);
    }

    /// <summary>Validates that the entity doc comment summary is not null or empty.</summary>
    [Fact]
    public void VhdlAstParser_Parse_FixtureFile_EntityDocCommentParsed()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.GetFixtureFilePath("counter.vhd");

        // Act: invoke parser on the fixture
        var model = ParseFile(path);

        // Assert: entity doc comment Summary field must be populated
        var entity = Assert.Single(model.Entities);
        Assert.NotNull(entity.Doc);
        Assert.False(string.IsNullOrEmpty(entity.Doc.Summary));
    }

    /// <summary>Validates that at least one port has an inline doc comment.</summary>
    [Fact]
    public void VhdlAstParser_Parse_FixtureFile_PortsHaveInlineDocComments()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.GetFixtureFilePath("counter.vhd");

        // Act: invoke parser on the fixture
        var model = ParseFile(path);

        // Assert: at least one port must have an inline --! trailing comment
        var entity = Assert.Single(model.Entities);
        Assert.Contains(entity.Ports, p => p.Doc != null);
    }

    /// <summary>Validates that mux.vhd parses two architectures.</summary>
    [Fact]
    public void VhdlAstParser_Parse_MuxFixture_ParsesTwoArchitectures()
    {
        // Arrange: resolve path to mux.vhd fixture file
        var path = FixturePaths.MuxVhd;

        // Act: invoke parser on the mux fixture
        var model = ParseFile(path);

        // Assert: mux.vhd contains two architecture bodies
        Assert.Equal(2, model.Architectures.Count);
    }

    /// <summary>Validates that mux.vhd has one entity named mux.</summary>
    [Fact]
    public void VhdlAstParser_Parse_MuxFixture_HasMuxEntity()
    {
        // Arrange: resolve path to mux.vhd fixture file
        var path = FixturePaths.MuxVhd;

        // Act: invoke parser on the mux fixture
        var model = ParseFile(path);

        // Assert: single entity name must be "mux"
        var entity = Assert.Single(model.Entities);
        Assert.Equal("mux", entity.Name);
    }

    /// <summary>Validates that common_types.vhd parses a package.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ReturnsPackage()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: at least one package must be present
        Assert.NotEmpty(model.Packages);
    }

    /// <summary>Validates that common_types.vhd package has 2 types.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_PackageHasTwoTypes()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: single package must have exactly two type declarations
        var pkg = Assert.Single(model.Packages);
        Assert.Equal(2, pkg.Types.Count);
    }

    /// <summary>Validates that common_types.vhd package has 2 constants.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_PackageHasTwoConstants()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: single package must have exactly two constant declarations
        var pkg = Assert.Single(model.Packages);
        Assert.Equal(2, pkg.Constants.Count);
    }

    /// <summary>Validates that package constants have their preceding doc comments parsed.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ConstantsHaveDocComments()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: DATA_WIDTH constant must have a non-empty Summary in its doc comment
        var pkg = Assert.Single(model.Packages);
        var dataWidth = pkg.Constants.FirstOrDefault(c => c.Name == "DATA_WIDTH");
        Assert.NotNull(dataWidth);
        Assert.NotNull(dataWidth.Doc);
        Assert.False(string.IsNullOrEmpty(dataWidth.Doc.Summary));
    }

    /// <summary>Validates that common_types.vhd package has 1 component.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_PackageHasOneComponent()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: single package must have exactly one component declaration
        var pkg = Assert.Single(model.Packages);
        Assert.Single(pkg.Components);
    }

    /// <summary>Validates that common_types.vhd package has 2 subprograms.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_PackageHasTwoSubprograms()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: single package must have exactly two subprogram declarations
        var pkg = Assert.Single(model.Packages);
        Assert.Equal(2, pkg.Subprograms.Count);
    }

    /// <summary>Validates that to_natural is a Function.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ToNaturalIsFunction()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: to_natural subprogram kind must be Function
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "to_natural");
        Assert.NotNull(subprogram);
        Assert.Equal(VhdlSubprogramKind.Function, subprogram.Kind);
    }

    /// <summary>Validates that clear_vector is a Procedure.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ClearVectorIsProcedure()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: clear_vector subprogram kind must be Procedure
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "clear_vector");
        Assert.NotNull(subprogram);
        Assert.Equal(VhdlSubprogramKind.Procedure, subprogram.Kind);
    }

    /// <summary>Validates that to_natural has exactly one formal parameter named v of type STD_LOGIC_VECTOR.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ToNaturalHasOneParameter()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: to_natural must have one parameter named "v" of type STD_LOGIC_VECTOR with empty mode
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "to_natural");
        Assert.NotNull(subprogram);
        var param = Assert.Single(subprogram.Parameters);
        Assert.Equal("v", param.Name);
        Assert.Equal("STD_LOGIC_VECTOR", param.TypeName);

        // Mode is empty because no class keyword or direction is written for a plain function parameter
        Assert.Equal(string.Empty, param.Mode);
    }

    /// <summary>Validates that to_natural has a return type of NATURAL.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ToNaturalHasReturnTypeNatural()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: to_natural return type must be "NATURAL"
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "to_natural");
        Assert.NotNull(subprogram);
        Assert.Equal("NATURAL", subprogram.ReturnType);
    }

    /// <summary>Validates that clear_vector has exactly one formal parameter named v of type STD_LOGIC_VECTOR.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ClearVectorHasOneParameter()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: clear_vector must have one parameter with combined SIGNAL OUT mode
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "clear_vector");
        Assert.NotNull(subprogram);
        var param = Assert.Single(subprogram.Parameters);
        Assert.Equal("v", param.Name);
        Assert.Equal("STD_LOGIC_VECTOR", param.TypeName);

        // Mode must contain both SIGNAL (class keyword) and OUT (direction) from `SIGNAL v : OUT STD_LOGIC_VECTOR`
        Assert.True(
            param.Mode.Contains("SIGNAL", StringComparison.Ordinal) &&
            param.Mode.Contains("OUT", StringComparison.Ordinal),
            $"Expected mode to contain both 'SIGNAL' and 'OUT', got '{param.Mode}'");
    }

    /// <summary>Validates that clear_vector has a null return type because it is a procedure.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ClearVectorHasNullReturnType()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: procedure must have a null ReturnType
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "clear_vector");
        Assert.NotNull(subprogram);
        Assert.Null(subprogram.ReturnType);
    }

    /// <summary>Validates that to_natural doc comment has a @param entry for parameter v.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ToNaturalDocHasParamEntry()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: to_natural doc must contain a @param entry for "v"
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "to_natural");
        Assert.NotNull(subprogram);
        Assert.NotNull(subprogram.Doc);
        Assert.Contains(subprogram.Doc.Params, p => p.Name == "v");
    }

    /// <summary>Validates that to_natural doc comment has a @return entry.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CommonTypesFixture_ToNaturalDocHasReturnEntry()
    {
        // Arrange: resolve path to common_types.vhd fixture file
        var path = FixturePaths.CommonTypesVhd;

        // Act: invoke parser on the common types fixture
        var model = ParseFile(path);

        // Assert: to_natural doc must have a non-empty Returns field from @return tag
        var pkg = Assert.Single(model.Packages);
        var subprogram = pkg.Subprograms.FirstOrDefault(s => s.Name == "to_natural");
        Assert.NotNull(subprogram);
        Assert.NotNull(subprogram.Doc);
        Assert.False(string.IsNullOrEmpty(subprogram.Doc.Returns));
    }

    /// <summary>Validates that a file with invalid VHDL syntax throws InvalidOperationException.</summary>
    [Fact]
    public void VhdlAstParser_Parse_InvalidVhdl_ThrowsInvalidOperationException()
    {
        // Arrange: write deliberately invalid VHDL content to a temp file
        var tempFile = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".vhd");
        try
        {
            File.WriteAllText(tempFile, "this is not valid vhdl syntax!!!");

            // Act / Assert: parsing invalid VHDL must throw InvalidOperationException
            Assert.Throws<InvalidOperationException>(() => ParseFile(tempFile));
        }
        finally
        {
            // Clean up temp file regardless of outcome
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    /// <summary>Validates that the entity name from the counter fixture is "counter".</summary>
    [Fact]
    public void VhdlAstParser_Parse_CounterFixture_EntityNameIsCounter()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.CounterVhd;

        // Act: invoke parser on the counter fixture
        var model = ParseFile(path);

        // Assert: the single entity must be named "counter"
        var entity = Assert.Single(model.Entities);
        Assert.Equal("counter", entity.Name);
    }

    /// <summary>Validates that generics in the counter fixture have inline --! doc comments.</summary>
    [Fact]
    public void VhdlAstParser_Parse_CounterFixture_GenericsHaveInlineDocComments()
    {
        // Arrange: resolve path to counter.vhd fixture file
        var path = FixturePaths.CounterVhd;

        // Act: invoke parser on the counter fixture
        var model = ParseFile(path);

        // Assert: at least one generic must have a non-empty inline doc comment
        var entity = Assert.Single(model.Entities);
        Assert.True(
            entity.Generics.Any(g => g.Doc != null && !string.IsNullOrEmpty(g.Doc.Summary)),
            "Expected at least one generic to have an inline --! doc comment");
    }

    /// <summary>Writes VHDL text to a temporary file, parses it, and deletes the file.</summary>
    /// <param name="lines">The lines of the VHDL file.</param>
    /// <returns>The parsed model.</returns>
    private static VhdlFileModel ParseText(params string[] lines)
    {
        var path = Path.Join(Path.GetTempPath(), $"parser-{Guid.NewGuid():N}.vhd");
        File.WriteAllText(path, string.Join("\n", lines));
        try
        {
            return ParseFile(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Asserts that parsing VHDL text throws and returns the exception message.</summary>
    /// <param name="lines">The lines of the VHDL file.</param>
    /// <returns>The exception message.</returns>
    private static string ParseTextError(params string[] lines) =>
        Assert.Throws<InvalidOperationException>(() => ParseText(lines)).Message;

    /// <summary>Validates that type and value texts keep their case, inner spacing and line breaks.</summary>
    [Fact]
    public void VhdlAstParser_Parse_TypeAndValueText_PreservedVerbatim()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  generic (W : Integer   range 0 to 15 := 2 ** 3);",
            "end;",
            "package p is",
            "  constant K : STD_LOGIC_VECTOR (7 downto 0) := X\"0F\" &",
            "    x\"F\";",
            "end package;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var generic = Assert.Single(Assert.Single(model.Entities).Generics);
        Assert.Equal("Integer   range 0 to 15", generic.TypeName);
        Assert.Equal("2 ** 3", generic.DefaultValue);
        var constant = Assert.Single(Assert.Single(model.Packages).Constants);
        Assert.Equal("STD_LOGIC_VECTOR (7 downto 0)", constant.TypeName);
        Assert.Equal("X\"0F\" &\n    x\"F\"", constant.Value);
    }

    /// <summary>Validates that a port identifier list gives one port per identifier sharing type and inline doc.</summary>
    [Fact]
    public void VhdlAstParser_Parse_IdentifierListPorts_OneRecordPerIdentifier()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  port (a, b, c : out bit_vector(1 downto 0) --! Outputs",
            "  );",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var ports = Assert.Single(model.Entities).Ports;
        Assert.Equal(["a", "b", "c"], ports.Select(p => p.Name));
        Assert.All(ports, p =>
        {
            Assert.Equal("OUT", p.Direction);
            Assert.Equal("bit_vector(1 downto 0)", p.TypeName);
            Assert.Equal("Outputs", p.Doc?.Summary);
        });
    }

    /// <summary>Validates the port direction for every mode, class and bus form, and that a default value is kept.</summary>
    [Fact]
    public void VhdlAstParser_Parse_PortModes_DirectionMapped()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  port (",
            "    p_none : bit;",
            "    p_in : in bit;",
            "    p_link : linkage bit;",
            "    p_out : out bit;",
            "    p_inout : inout bit;",
            "    p_buf : buffer bit;",
            "    signal p_sig : out bit;",
            "    p_bus : out bit bus;",
            "    p_def : in bit := '1';",
            "    constant p_const : in bit;",
            "    variable p_var : inout bit",
            "  );",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert: the variable port is not a valid port and is skipped
        var ports = Assert.Single(model.Entities).Ports;
        Assert.Equal(
            [
                ("p_none", "IN"), ("p_in", "IN"), ("p_link", "LINKAGE"), ("p_out", "OUT"), ("p_inout", "INOUT"),
                ("p_buf", "BUFFER"), ("p_sig", "OUT"), ("p_bus", "OUT"), ("p_def", "IN"), ("p_const", "IN"),
            ],
            ports.Select(p => (p.Name, p.Direction)));
        Assert.Equal("bit", ports.Single(p => p.Name == "p_bus").TypeName);
        Assert.Equal("'1'", ports.Single(p => p.Name == "p_def").DefaultValue);
        Assert.Null(ports.Single(p => p.Name == "p_in").DefaultValue);
    }

    /// <summary>Validates that VHDL-2008 type, subprogram and package generics and signal generics are not reported.</summary>
    [Fact]
    public void VhdlAstParser_Parse_NonConstantGenerics_NotReported()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  generic (",
            "    type T;",
            "    function F (x : T) return T is <>;",
            "    procedure P is work.pkg.p;",
            "    package Q is new work.gen generic map (<>);",
            "    signal S : bit;",
            "    constant N : natural := 1;",
            "    M : in integer",
            "  );",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var generics = Assert.Single(model.Entities).Generics;
        Assert.Equal(["N", "M"], generics.Select(g => g.Name));
        Assert.Null(generics[1].DefaultValue);
    }

    /// <summary>
    ///     Validates that VHDL-2019 formal generic type definitions are accepted in entity, generic package, and
    ///     generic subprogram generic lists and not reported, while the constant generics around them are still
    ///     extracted with their types and default values.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_FormalGenericTypeDefinitions_AcceptedNotReported()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  generic (",
            "    constant A : natural := 1;",
            "    type T is (<>);",
            "    type U is range <>;",
            "    B : integer := f(2, 3);",
            "    type R is range <> . <>;",
            "    type V is array (natural range <>) of type is private;",
            "    type W is access type is private;",
            "    type P is private;",
            "    C : bit",
            "  );",
            "  port (x : in bit);",
            "end entity e;",
            "package g is",
            "  generic (type E is (<>); D : positive := 8);",
            "  procedure q generic (type M is mod <>) parameter (v : in M);",
            "end package g;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var entity = Assert.Single(model.Entities);
        Assert.Equal(
            [("A", "natural", "1"), ("B", "integer", "f(2, 3)"), ("C", "bit", null)],
            entity.Generics.Select(g => (g.Name, g.TypeName, g.DefaultValue)));
        Assert.Equal("x", Assert.Single(entity.Ports).Name);
        var package = Assert.Single(model.Packages);
        Assert.Equal("v", Assert.Single(Assert.Single(package.Subprograms).Parameters).Name);
    }

    /// <summary>
    ///     Validates that a formal generic type definition does not swallow the end of its generic clause: a
    ///     missing closing parenthesis is still reported.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_FormalGenericTypeWithoutClosingParenthesis_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  generic (type T is (<>);",
            "  port (x : in bit);",
            "end entity e;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
    }

    /// <summary>Validates the parameter mode strings for every class and direction combination, and that a default value is kept.</summary>
    [Fact]
    public void VhdlAstParser_Parse_ParameterModes_CombineClassAndDirection()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  procedure q (signal a : in bit; variable b : out bit; constant c : integer;",
            "               constant d : in integer; e : in bit; f : bit; signal g : linkage bit;",
            "               file h : text; i : inout bit; j : buffer bit := '0');",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert: the file parameter is not reported
        var parameters = Assert.Single(Assert.Single(model.Packages).Subprograms).Parameters;
        Assert.Equal(
            [
                ("a", "SIGNAL IN"), ("b", "VARIABLE OUT"), ("c", "CONSTANT"), ("d", "CONSTANT IN"), ("e", "IN"),
                ("f", string.Empty), ("g", "SIGNAL"), ("i", "INOUT"), ("j", "BUFFER"),
            ],
            parameters.Select(p => (p.Name, p.Mode)));
        Assert.Equal("bit", parameters[^1].TypeName);
        Assert.Equal("'0'", parameters[^1].DefaultValue);
        Assert.Null(parameters[0].DefaultValue);
    }

    /// <summary>
    ///     Validates that the parameter type profile of a package subprogram lists the subtype of every parameter
    ///     as written, one per name of an identifier list, including a file parameter, without modes, classes,
    ///     or default values, and is empty for a subprogram without parameters.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_OverloadedSubprograms_ParameterTypesReported()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  procedure check(signal a, b : in std_logic_vector(7 downto 0); file f : text; m : string := \"x\");",
            "  procedure check(v : boolean);",
            "  impure function check return boolean;",
            "end;",
        ];

        // Act
        var subprograms = Assert.Single(ParseText(source).Packages).Subprograms;

        // Assert
        Assert.Equal(
            ["std_logic_vector(7 downto 0)", "std_logic_vector(7 downto 0)", "text", "string"],
            subprograms[0].ParameterTypes);
        Assert.Equal(["boolean"], subprograms[1].ParameterTypes);
        Assert.Empty(subprograms[2].ParameterTypes);
    }

    /// <summary>Validates that an operator function keeps the quotes of its designator.</summary>
    [Fact]
    public void VhdlAstParser_Parse_OperatorDesignator_NameKeepsQuotes()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  function \"+\" (l, r : t) return t;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var subprogram = Assert.Single(Assert.Single(model.Packages).Subprograms);
        Assert.Equal("\"+\"", subprogram.Name);
        Assert.Equal(["l", "r"], subprogram.Parameters.Select(p => p.Name));
    }

    /// <summary>Validates that the signature includes pure or impure and is copied verbatim.</summary>
    [Fact]
    public void VhdlAstParser_Parse_PureImpureFunction_SignatureIncludesPurity()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  pure function f return integer;",
            "  impure function g (x : integer)",
            "    return   integer;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var subprograms = Assert.Single(model.Packages).Subprograms;
        Assert.Equal("pure function f return integer", subprograms[0].Signature);
        Assert.Equal("impure function g (x : integer)\n    return   integer", subprograms[1].Signature);
    }

    /// <summary>Validates that a selected return type is copied as written, including its whitespace.</summary>
    [Fact]
    public void VhdlAstParser_Parse_SelectedReturnType_CopiedVerbatim()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  function f return ieee . std_logic_1164.std_logic;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var subprogram = Assert.Single(Assert.Single(model.Packages).Subprograms);
        Assert.Equal("ieee . std_logic_1164.std_logic", subprogram.ReturnType);
        Assert.Equal("function f return ieee . std_logic_1164.std_logic", subprogram.Signature);
    }

    /// <summary>
    ///     Validates that a function return subtype with a constraint or a resolution indication is accepted and
    ///     reported as written, in the return type and in the signature.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ConstrainedReturnSubtype_ReturnTypeIsSourceText()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  function f1 return std_logic_vector(7 downto 0);",
            "  function f2 (x : integer) return integer range 0 to 7;",
            "  function f3 return resolved bit;",
            "  function f4 return (resolved) bit_matrix(0 to 3);",
            "  function \"+\" (l, r : bit_vector) return bit_vector(0 to 1);",
            "  impure function f5 (a : integer)",
            "    return std_logic_vector(",
            "      7 downto 0);",
            "  procedure q;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var subprograms = Assert.Single(model.Packages).Subprograms;
        Assert.Equal(
            [
                ("f1", "std_logic_vector(7 downto 0)"),
                ("f2", "integer range 0 to 7"),
                ("f3", "resolved bit"),
                ("f4", "(resolved) bit_matrix(0 to 3)"),
                ("\"+\"", "bit_vector(0 to 1)"),
                ("f5", "std_logic_vector(\n      7 downto 0)"),
                ("q", null),
            ],
            subprograms.Select(s => (s.Name, s.ReturnType)));
        Assert.Equal("function f1 return std_logic_vector(7 downto 0)", subprograms[0].Signature);
        Assert.Equal("function f2 (x : integer) return integer range 0 to 7", subprograms[1].Signature);
        Assert.Equal(["x"], subprograms[1].Parameters.Select(p => p.Name));
        Assert.Equal(
            "impure function f5 (a : integer)\n    return std_logic_vector(\n      7 downto 0)",
            subprograms[5].Signature);
    }

    /// <summary>
    ///     Validates that a generic subprogram with a constrained return subtype and an 'is' default is accepted
    ///     in an entity generic clause, and that the following constant generic is still reported.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_GenericSubprogramConstrainedReturn_Accepted()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  generic (",
            "    function gf (x : integer) return bit_vector(1 downto 0) is <>;",
            "    function gg return integer range 0 to 3;",
            "    N : natural := 2",
            "  );",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var generic = Assert.Single(Assert.Single(model.Entities).Generics);
        Assert.Equal("N", generic.Name);
        Assert.Equal("2", generic.DefaultValue);
    }

    /// <summary>Validates that a deferred constant has a null value and one record per identifier.</summary>
    [Fact]
    public void VhdlAstParser_Parse_DeferredConstant_ValueIsNull()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  --! Deferred.",
            "  constant A, B : integer;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var constants = Assert.Single(model.Packages).Constants;
        Assert.Equal(["A", "B"], constants.Select(c => c.Name));
        Assert.All(constants, c =>
        {
            Assert.Null(c.Value);
            Assert.Equal("Deferred.", c.Doc?.Summary);
        });
    }

    /// <summary>Validates that an incomplete type declaration is not reported.</summary>
    [Fact]
    public void VhdlAstParser_Parse_IncompleteType_NotReported()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  type node;",
            "  type node_ptr is access node;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var type = Assert.Single(Assert.Single(model.Packages).Types);
        Assert.Equal("node_ptr", type.Name);
        Assert.Equal("access node", type.Definition);
    }

    /// <summary>Validates that protected, record, physical and enumeration type definitions are copied verbatim.</summary>
    [Fact]
    public void VhdlAstParser_Parse_ProtectedRecordPhysicalTypes_DefinitionIsRawText()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  type counter is protected",
            "    procedure inc;",
            "  end protected counter;",
            "  type pair is record",
            "    a, b : integer;",
            "  end record;",
            "  type dist is range 0 to 1000 units",
            "    mm;",
            "    cm = 10 mm;",
            "  end units dist;",
            "  type state is (IDLE, 'x', RUN);",
            "  subtype small is integer range 0 to 7;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var types = Assert.Single(model.Packages).Types;
        Assert.Equal(
            [
                ("counter", "protected\n    procedure inc;\n  end protected counter"),
                ("pair", "record\n    a, b : integer;\n  end record"),
                ("dist", "range 0 to 1000 units\n    mm;\n    cm = 10 mm;\n  end units dist"),
                ("state", "(IDLE, 'x', RUN)"),
                ("small", "integer range 0 to 7"),
            ],
            types.Select(t => (t.Name, t.Definition)));
    }

    /// <summary>
    ///     Validates that generic packages and package and subprogram instantiations are accepted, that the
    ///     generics of a generic package and its signal, shared variable, alias, and attribute declarations are
    ///     reported, that a package instantiation design unit is reported as a package, and that nested packages
    ///     and instantiations are not reported.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_PackageGenericsAndInstantiations_Accepted()
    {
        // Arrange
        string[] source =
        [
            "package gen is",
            "  generic (type t; n : natural := 1);",
            "  generic map (t => integer, n => 2);",
            "  constant K : natural := n;",
            "  package inner is",
            "    constant hidden : natural := 0;",
            "  end package inner;",
            "  package inst is new work.other generic map (w => 8);",
            "  function f2 is new work.f generic map (t => bit);",
            "  alias a is K;",
            "  attribute att : string;",
            "  signal s : bit;",
            "  shared variable v : counter;",
            "end package gen;",
            "package top_inst is new work.gen generic map (t => bit);",
        ];

        // Act
        var model = ParseText(source);

        // Assert: the generic package and the top-level instantiation are reported, the nested ones are not
        Assert.Equal(2, model.Packages.Count);
        var package = model.Packages[0];
        Assert.Equal("gen", package.Name);
        Assert.Null(package.Instantiation);
        Assert.Equal([("n", "natural", "1")], package.Generics.Select(g => (g.Name, g.TypeName, g.DefaultValue)));
        Assert.Equal("K", Assert.Single(package.Constants).Name);
        Assert.Empty(package.Subprograms);
        Assert.Equal(
            [
                ("a", VhdlOtherDeclKind.Alias, null, "K"),
                ("att", VhdlOtherDeclKind.Attribute, "string", null),
                ("s", VhdlOtherDeclKind.Signal, "bit", null),
                ("v", VhdlOtherDeclKind.SharedVariable, "counter", null),
            ],
            package.OtherDeclarations.Select(d => (d.Name, d.Kind, d.TypeName, d.Value)));
        var instance = model.Packages[1];
        Assert.Equal("top_inst", instance.Name);
        Assert.Equal(new VhdlPackageInstantiation("work.gen", "generic map (t => bit)"), instance.Instantiation);
    }

    /// <summary>Validates that a VHDL-2008 generic subprogram with the 'parameter' keyword reports its parameters.</summary>
    [Fact]
    public void VhdlAstParser_Parse_SubprogramGenericAndParameterKeyword_ParametersExtracted()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  function f generic (type t) parameter (x : t; y : in t) return t;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var subprogram = Assert.Single(Assert.Single(model.Packages).Subprograms);
        Assert.Equal(["x", "y"], subprogram.Parameters.Select(p => p.Name));
        Assert.Equal("t", subprogram.ReturnType);
        Assert.Equal("function f generic (type t) parameter (x : t; y : in t) return t", subprogram.Signature);
    }

    /// <summary>Validates that extended identifiers keep their backslashes in names.</summary>
    [Fact]
    public void VhdlAstParser_Parse_ExtendedIdentifierEntity_NameKeepsBackslashes()
    {
        // Arrange
        string[] source =
        [
            "entity \\my entity\\ is",
            "  port (\\in\\ : in bit);",
            "end;",
            "architecture \\a b\\ of \\my entity\\ is begin end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var entity = Assert.Single(model.Entities);
        Assert.Equal("\\my entity\\", entity.Name);
        Assert.Equal("\\in\\", Assert.Single(entity.Ports).Name);
        Assert.Equal("\\my entity\\", Assert.Single(model.Architectures).EntityName);
    }

    /// <summary>
    ///     Validates that an <c>@param</c> tag naming an extended identifier keeps the whole identifier as
    ///     the name, including spaces and doubled (escaped) backslashes, so the description matches the
    ///     parameter.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ExtendedParamTagWithSpace_NameEndsAtClosingBackslash()
    {
        // Arrange: parameters \my name\ and \a\\b\, documented with @param
        string[] source =
        [
            "package p is",
            "  --! @brief Does it.",
            "  --! @param \\my name\\ The value.",
            "  --! @param \\a\\\\b\\ The escaped one.",
            "  --! @param \\only name\\",
            "  procedure q(\\my name\\ : in bit; \\a\\\\b\\ : in bit; \\only name\\ : in bit);",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert: each @param name is the identifier as written, and the description is the rest
        var subprogram = Assert.Single(Assert.Single(model.Packages).Subprograms);
        Assert.Equal(["\\my name\\", "\\a\\\\b\\", "\\only name\\"], subprogram.Parameters.Select(p => p.Name));
        Assert.NotNull(subprogram.Doc);
        Assert.Equal(
            [
                new VhdlParamDoc("\\my name\\", "The value."),
                new VhdlParamDoc("\\a\\\\b\\", "The escaped one."),
                new VhdlParamDoc("\\only name\\", string.Empty),
            ],
            subprogram.Doc.Params);
    }

    /// <summary>Validates that bit-string literals, block comments and tool directives are accepted.</summary>
    [Fact]
    public void VhdlAstParser_Parse_BitStringBlockCommentToolDirective_Accepted()
    {
        // Arrange
        string[] source =
        [
            "`protect begin",
            "/* block",
            "   comment */",
            "package p is",
            "  constant K : std_logic_vector := 12UX\"F_F\"; /* trailing */",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal("12UX\"F_F\"", Assert.Single(Assert.Single(model.Packages).Constants).Value);
    }

    /// <summary>Validates that the inline doc of a multi-line generic comes from the line of its last token.</summary>
    [Fact]
    public void VhdlAstParser_Parse_MultiLineGenericInlineDoc_TakenFromLastLine()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  generic (W : integer --! Not this",
            "    := 8 --! Width",
            "  );",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var generic = Assert.Single(Assert.Single(model.Entities).Generics);
        Assert.Equal("Width", generic.Doc?.Summary);
    }

    /// <summary>Validates that an architecture with VHDL-2008 generate statements is parsed.</summary>
    [Fact]
    public void VhdlAstParser_Parse_ArchitectureWith2008Generates_Parsed()
    {
        // Arrange
        string[] source =
        [
            "entity e is end;",
            "--! The architecture.",
            "architecture rtl of e is",
            "begin",
            "  g : if a1 : c generate",
            "  end a1;",
            "  elsif a2 : d generate",
            "  end;",
            "  else generate",
            "  end;",
            "  end generate;",
            "end architecture;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var architecture = Assert.Single(model.Architectures);
        Assert.Equal("rtl", architecture.Name);
        Assert.Equal("e", architecture.EntityName);
        Assert.Equal("The architecture.", architecture.Doc?.Summary);
    }

    /// <summary>Validates that a package declared inside a package body is not reported as a package.</summary>
    [Fact]
    public void VhdlAstParser_Parse_NestedPackageInPackageBody_NotReported()
    {
        // Arrange
        string[] source =
        [
            "package p is end;",
            "package body p is",
            "  package local is",
            "    constant k : integer := 1;",
            "  end package;",
            "end package body;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal("p", Assert.Single(model.Packages).Name);
    }

    /// <summary>Validates that a statement-level syntax error inside a body is not reported.</summary>
    [Fact]
    public void VhdlAstParser_Parse_StatementErrorInBody_Accepted()
    {
        // Arrange
        string[] source =
        [
            "entity e is end;",
            "architecture a of e is",
            "begin",
            "  y <= ;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Single(model.Architectures);
    }

    /// <summary>Validates that an architecture without its end clause throws.</summary>
    [Fact]
    public void VhdlAstParser_Parse_UnclosedArchitecture_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "entity e is end;",
            "architecture a of e is",
            "begin",
            "  process begin wait; end process;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.Contains("line 2:0 design unit 'architecture a' is not closed before end of file", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an architecture end clause without its semicolon throws, instead of the body swallowing
    ///     the entity that follows.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_EndClauseWithoutSemicolon_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "entity e is end;",
            "architecture a of e is",
            "begin",
            "end architecture",
            "entity b is end;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.Contains("line 4:0 end clause is not terminated by ';' (found 'entity')", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that end clauses with closing words, labels, operator symbols and extended identifiers are
    ///     accepted and the design units after them are documented.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_EndClauseForms_Accepted()
    {
        // Arrange
        string[] source =
        [
            "package p is end package p;",
            "package body p is",
            "  type t is protected body end protected body t;",
            "  function \"+\" (l, r : t) return t is begin return l; end \"+\";",
            "end package body p;",
            "entity \\e x\\ is end entity \\e x\\;",
            "architecture a of \\e x\\ is",
            "begin",
            "  p1 : postponed process begin wait; end postponed process p1;",
            "  g : if a1 : c generate end a1; else generate end; end generate g;",
            "end architecture a;",
            "entity last is end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal("p", Assert.Single(model.Packages).Name);
        Assert.Equal(["\\e x\\", "last"], model.Entities.Select(e => e.Name));
        Assert.Equal("a", Assert.Single(model.Architectures).Name);
    }

    /// <summary>
    ///     Validates that a stray closing parenthesis in a body does not hide the constructs after it, so a process
    ///     left open is still reported when the architecture ends.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_StrayClosingParenthesisThenOpenProcess_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "entity e is end;",
            "architecture a of e is",
            "begin",
            "  y <= );",
            "  process begin wait;",
            "end architecture;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.Contains(
            "line 6:0 'end architecture' closes design unit 'architecture a' while 'process' opened at line 5 is still open",
            message,
            StringComparison.Ordinal);
    }

    /// <summary>Validates that an invalid character inside a body throws.</summary>
    [Fact]
    public void VhdlAstParser_Parse_InvalidCharacterInBody_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "entity e is end;",
            "architecture a of e is",
            "begin",
            "  y <= $x;",
            "end;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.Contains("line 4:7 unexpected character '$'", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an invalid character outside a body (in a package constant, an entity generic default
    ///     or port type, or the opening quote of an unterminated string) throws instead of being documented.
    /// </summary>
    /// <param name="first">The first line of the file.</param>
    /// <param name="second">The second line of the file, which holds the invalid character.</param>
    /// <param name="third">The third line of the file.</param>
    /// <param name="expected">The expected error.</param>
    [Theory]
    [InlineData("package p is", "  constant c : integer := 1 $ 2;", "end package p;", "line 2:28 unexpected character '$'")]
    [InlineData("entity e is", "  generic (g : integer := 1 $ 2);", "end entity e;", "line 2:28 unexpected character '$'")]
    [InlineData("entity e is", "  port (a : in bit$);", "end entity e;", "line 2:18 unexpected character '$'")]
    [InlineData("package p is", "  constant s : string := \"abc;", "end package p;", "line 2:25 unexpected character '\"'")]
    public void VhdlAstParser_Parse_InvalidCharacterOutsideBody_ThrowsInvalidOperationException(
        string first,
        string second,
        string third,
        string expected)
    {
        // Arrange: inputs from InlineData

        // Act
        var message = ParseTextError(first, second, third);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the error message lists at most <see cref="VhdlAstParser.MaxReportedErrors"/> errors,
    ///     in the order found, and then the number of errors not listed.
    /// </summary>
    /// <param name="count">The number of invalid characters in the file.</param>
    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    [InlineData(1000)]
    public void VhdlAstParser_Parse_ManyErrors_ListsAtMostMaxReportedErrors(int count)
    {
        // Arrange
        var value = string.Join(" ", Enumerable.Repeat("$", count));

        // Act
        var message = ParseTextError("package p is", $"  constant c : integer := 1 {value} 2;", "end package p;");

        // Assert
        const string error = "unexpected character '$'";
        var listed = message.Split(error).Length - 1;
        var omitted = count - VhdlAstParser.MaxReportedErrors;
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains($"': line 2:28 {error}", message, StringComparison.Ordinal);
        Assert.Equal(Math.Min(count, VhdlAstParser.MaxReportedErrors), listed);
        if (omitted > 0)
        {
            var noun = omitted == 1 ? "error" : "errors";
            Assert.EndsWith($"; ... and {omitted} more {noun}", message, StringComparison.Ordinal);
        }
        else
        {
            Assert.DoesNotContain("more error", message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Validates that a file with 20,000 invalid characters lists the first
    ///     <see cref="VhdlAstParser.MaxReportedErrors"/> errors and counts all the others.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ExcessiveInvalidCharacters_ListsFirstErrorsAndCountsRest()
    {
        // Arrange
        const int count = 20_000;
        var value = new string('$', count);

        // Act
        var message = ParseTextError("package p is", $"  constant c : integer := 1 {value} 2;", "end package p;");

        // Assert
        const string error = "unexpected character '$'";
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains($"': line 2:28 {error}", message, StringComparison.Ordinal);
        Assert.Equal(VhdlAstParser.MaxReportedErrors, message.Split(error).Length - 1);
        Assert.EndsWith($"; ... and {count - VhdlAstParser.MaxReportedErrors} more errors", message, StringComparison.Ordinal);
    }

    /// <summary>Validates that a block comment that is not closed before the end of the file throws.</summary>
    [Fact]
    public void VhdlAstParser_Parse_UnterminatedBlockComment_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  /* open",
            "  constant c : integer := 1;",
            "end package p;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains("line 2:2 unterminated block comment", message, StringComparison.Ordinal);
    }

    /// <summary>Validates that a syntax error in a port clause throws with the standard message prefix.</summary>
    [Fact]
    public void VhdlAstParser_Parse_SyntaxErrorInPortClause_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source =
        [
            "entity e is",
            "  port (a : in bit;);",
            "end;",
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains("line 2:19", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a malformed generic or port clause in an entity header (reserved word not followed by
    ///     <c>(</c>, clause repeated or out of order, missing semicolon, unbalanced parentheses) throws instead of
    ///     being accepted as part of the entity body.
    /// </summary>
    /// <param name="source">The VHDL text.</param>
    /// <param name="expected">The expected error position and message.</param>
    [Theory]
    [InlineData(
        "entity e is port a : bit; end;",
        "line 1:12 'port' clause in the header of design unit 'entity e' is not followed by '('")]
    [InlineData(
        "entity e is generic g : integer; port (a : bit); end;",
        "line 1:12 'generic' clause in the header of design unit 'entity e' is not followed by '('")]
    [InlineData(
        "entity e is port (a : bit); generic (g : integer); end;",
        "line 1:28 'generic' clause in the header of design unit 'entity e' is repeated or follows the port clause")]
    [InlineData(
        "entity e is port (a : bit); port (b : bit); end;",
        "line 1:28 'port' clause in the header of design unit 'entity e' is repeated")]
    [InlineData("entity e is port (a : bit) end;", "line 1:27 missing ';' at '<design unit body>'")]
    [InlineData("entity e is port (a : bit; end;", "line 1:0 design unit 'entity e' is not closed before end of file")]
    public void VhdlAstParser_Parse_MalformedEntityHeaderClause_ThrowsInvalidOperationException(
        string source,
        string expected)
    {
        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a malformed generic, port, parameter or generic map clause, or subprogram signature, in a
    ///     component declaration, a package header, a package or subprogram instantiation, a subprogram
    ///     declaration, a protected type declaration or an interface package, or a malformed package signal
    ///     declaration, throws.
    /// </summary>
    /// <param name="source">The VHDL text.</param>
    /// <param name="expected">The expected error position and message.</param>
    [Theory]
    [InlineData("package p is component c port a : bit; end component; end package;", "line 1:30 missing '(' at 'a'")]
    [InlineData(
        "package p is component c is generic g : integer; end component c; end package;",
        "line 1:36 missing '(' at 'g'")]
    [InlineData("package p is generic g : integer; end package;", "line 1:21 missing '(' at 'g'")]
    [InlineData(
        "package p is generic (g : integer); generic map a => 1; end package;",
        "line 1:48 missing '(' at 'a'")]
    [InlineData("package p is new work.q generic map a => 1;", "line 1:36 missing '(' at 'a'")]
    [InlineData("package p is new work.q generic map (a => 1) junk;", "line 1:45 extraneous input 'junk' expecting ';'")]
    [InlineData("package p is new work.q generic (a => 1);", "line 1:32 missing 'map' at '('")]
    [InlineData(
        "package p is function f is new work.g generic map a => 1; end package;",
        "line 1:50 missing '(' at 'a'")]
    [InlineData(
        "package p is function f is new work.g [integer return]; end package;",
        "line 1:53 missing {IDENTIFIER, EXTENDED_IDENTIFIER} at ']'")]
    [InlineData(
        "package p is function f generic g : integer return bit; end package;",
        "line 1:32 missing '(' at 'g'")]
    [InlineData("package p is procedure q parameter a : bit; end package;", "line 1:35 missing '(' at 'a'")]
    [InlineData(
        "package p is type t is protected procedure q parameter a : bit; end protected; end package;",
        "line 1:55 missing '(' at 'a'")]
    [InlineData(
        "package p is type t is protected generic n : integer; procedure q; end protected; end package;",
        "line 1:41 missing '(' at 'n'")]
    [InlineData(
        "entity e is generic (package p is new work.q generic map a => 1); end;",
        "line 1:57 missing '(' at 'a'")]
    [InlineData("package p is signal s bit; end package;", "line 1:22 missing ':' at 'bit'")]
    public void VhdlAstParser_Parse_MalformedDeclarationClause_ThrowsInvalidOperationException(
        string source,
        string expected)
    {
        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that well-formed package and subprogram instantiations (with and without a signature and a
    ///     generic map) and protected type items (a VHDL-2019 generic header, subprogram declarations and
    ///     instantiations, attribute specifications, use clauses, and private variable and alias declarations)
    ///     are accepted, the protected type definition is reported verbatim and the instantiations inside the
    ///     package are not reported.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_InstantiationsAndProtectedTypeItems_Accepted()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  type t is protected",
            "    generic (n : integer);",
            "    generic map (n => 1);",
            "    impure function f (x : integer) return integer;",
            "    procedure q parameter (a : bit);",
            "    function g is new work.h [integer return bit] generic map (w => 2);",
            "    attribute att of q [bit] : procedure is 1;",
            "    use work.x.all;",
            "    private variable v : integer;",
            "    alias w is v;",
            "  end protected t;",
            "  package i1 is new work.q;",
            "  package i2 is new lib.q generic map (a => 1);",
            "  function \"+\" is new work.pkg.\"+\" [integer, integer return integer];",
            "  procedure r is new s;",
            "end package;",
            "package top is new work.q generic map (a => 1);",
        ];

        // Act
        var model = ParseText(source);

        // Assert: the top-level instantiation is reported as a second package
        Assert.Equal(2, model.Packages.Count);
        var package = model.Packages[0];
        Assert.Equal("top", model.Packages[1].Name);
        var type = Assert.Single(package.Types);
        Assert.Equal("t", type.Name);
        Assert.StartsWith("protected\n    generic (n : integer);", type.Definition, StringComparison.Ordinal);
        Assert.EndsWith("alias w is v;\n  end protected t", type.Definition, StringComparison.Ordinal);
        Assert.Empty(package.Subprograms);
    }

    /// <summary>
    ///     Validates that the methods of a protected type are parsed like package subprograms, with their kind,
    ///     signature, parameters, return type, parameter type profile, and preceding <c>--!</c> block, while the
    ///     type keeps its verbatim definition; comments and strings that hold <c>end protected</c> do not end it.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ProtectedTypeMethods_ParsedWithDocs()
    {
        // Arrange
        string[] source =
        [
            "package counter_pkg is",
            "  --! A shared counter.",
            "  type counter_t is protected",
            "    --! Adds n to the count.",
            "    --! @param n Amount to add.",
            "    procedure increment(n : natural := 1);",
            "    -- end protected counter_t; is only a comment",
            "    --! Returns the count.",
            "    --! @return The current count.",
            "    impure function get return natural;",
            "    --! Doubles a value.",
            "    pure function twice(x : integer) return integer;",
            "    --! Sets the count from text.",
            "    procedure set(s : string := \"end protected;\");",
            "    procedure set(v : natural);",
            "  end protected counter_t;",
            "  --! Logs a message.",
            "  procedure log(msg : string);",
            "end package counter_pkg;",
        ];

        // Act
        var model = ParseText(source);

        // Assert: the type keeps its doc and verbatim definition and lists every method in source order
        var package = Assert.Single(model.Packages);
        var type = Assert.Single(package.Types);
        Assert.True(type.IsProtected);
        Assert.Equal("A shared counter.", type.Doc?.Summary);
        Assert.StartsWith("protected\n", type.Definition, StringComparison.Ordinal);
        Assert.EndsWith("end protected counter_t", type.Definition, StringComparison.Ordinal);
        Assert.Equal(
            [
                ("increment", VhdlSubprogramKind.Procedure, "procedure increment(n : natural := 1)", "Adds n to the count."),
                ("get", VhdlSubprogramKind.Function, "impure function get return natural", "Returns the count."),
                ("twice", VhdlSubprogramKind.Function, "pure function twice(x : integer) return integer", "Doubles a value."),
                ("set", VhdlSubprogramKind.Procedure, "procedure set(s : string := \"end protected;\")", "Sets the count from text."),
                ("set", VhdlSubprogramKind.Procedure, "procedure set(v : natural)", null),
            ],
            type.Methods.Select(m => (m.Name, m.Kind, m.Signature, m.Doc?.Summary)));

        // The parameters, return type, and @param and @return tags are parsed as for a package subprogram
        var increment = type.Methods[0];
        var parameter = Assert.Single(increment.Parameters);
        Assert.Equal(("n", "natural", "1"), (parameter.Name, parameter.TypeName, parameter.DefaultValue));
        Assert.Equal("Amount to add.", Assert.Single(increment.Doc!.Params).Description);
        Assert.Equal(["natural"], increment.ParameterTypes);
        Assert.Equal("natural", type.Methods[1].ReturnType);
        Assert.Equal("The current count.", type.Methods[1].Doc?.Returns);
        Assert.Empty(type.Methods[1].ParameterTypes);

        // The package subprogram after the type is still a package subprogram
        Assert.Equal("log", Assert.Single(package.Subprograms).Name);
    }

    /// <summary>
    ///     Validates that a protected type without methods, closed with or without its name, is reported as a
    ///     protected type with no methods and no generics.
    /// </summary>
    /// <param name="endClause">The end clause of the protected type.</param>
    [Theory]
    [InlineData("end protected;")]
    [InlineData("end protected empty_t;")]
    public void VhdlAstParser_Parse_ProtectedTypeWithoutMethods_HasNoMethods(string endClause)
    {
        // Act
        var model = ParseText("package p is", "  type empty_t is protected", $"  {endClause}", "end package;");

        // Assert
        var type = Assert.Single(Assert.Single(model.Packages).Types);
        Assert.True(type.IsProtected);
        Assert.Empty(type.Methods);
        Assert.Empty(type.Generics);
    }

    /// <summary>
    ///     Validates that a method is documented only by the <c>--!</c> block directly above it: a trailing
    ///     <c>--!</c> comment does not document the next method, and a method that starts on the line of the type
    ///     header or of the previous item does not take the block above that line.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ProtectedTypeMethodDocs_OnlyOwnPrecedingBlock()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  --! The first type.",
            "  type one_t is protected procedure a; end protected;",
            "  type two_t is protected",
            "    --! Documents b.",
            "    procedure b; procedure c;",
            "    procedure d; --! Trailing comment on d.",
            "    procedure e;",
            "  end protected two_t;",
            "end package;",
        ];

        // Act
        var types = Assert.Single(ParseText(source).Packages).Types;

        // Assert
        Assert.Equal("The first type.", types[0].Doc?.Summary);
        Assert.Null(Assert.Single(types[0].Methods).Doc);
        Assert.Equal(
            [("b", "Documents b."), ("c", null), ("d", null), ("e", null)],
            types[1].Methods.Select(m => (m.Name, m.Doc?.Summary)));
    }

    /// <summary>
    ///     Validates that the constant generics of a VHDL-2019 protected type are reported, that a generic method
    ///     and a method with a file parameter are reported (the file parameter only in the parameter type
    ///     profile), and that a subprogram instantiation inside the protected type is not reported.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ProtectedTypeGenericsAndGenericMethods_Reported()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  type t is protected",
            "    generic (depth : natural := 4);  --! Queue depth",
            "    generic map (depth => 8);",
            "    procedure push generic (type e) parameter (x : e);",
            "    procedure dump(file f : text; prefix : string);",
            "    function g is new work.h [integer return bit] generic map (w => 2);",
            "  end protected t;",
            "end package;",
        ];

        // Act
        var type = Assert.Single(Assert.Single(ParseText(source).Packages).Types);

        // Assert
        var generic = Assert.Single(type.Generics);
        Assert.Equal(("depth", "natural", "4", "Queue depth"), (generic.Name, generic.TypeName, generic.DefaultValue, generic.Doc?.Summary));
        Assert.Equal(["push", "dump"], type.Methods.Select(m => m.Name));
        Assert.Equal(["e"], type.Methods[0].ParameterTypes);
        Assert.Equal(["prefix"], type.Methods[1].Parameters.Select(x => x.Name));
        Assert.Equal(["text", "string"], type.Methods[1].ParameterTypes);
    }

    /// <summary>
    ///     Validates that a protected type declared in an architecture's declarative part is reported with its
    ///     methods and their docs, while its protected type body is left out.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ArchitectureProtectedType_MethodsReported()
    {
        // Arrange
        string[] source =
        [
            "entity e is end entity;",
            "architecture rtl of e is",
            "  --! A local counter.",
            "  type counter_t is protected",
            "    --! Adds one.",
            "    procedure inc;",
            "  end protected;",
            "  type counter_t is protected body",
            "    variable count : natural := 0;",
            "    procedure inc is begin count := count + 1; end procedure;",
            "  end protected body;",
            "begin",
            "end architecture;",
        ];

        // Act
        var architecture = Assert.Single(ParseText(source).Architectures);

        // Assert
        var type = Assert.Single(architecture.Types);
        Assert.True(type.IsProtected);
        Assert.Equal("A local counter.", type.Doc?.Summary);
        var method = Assert.Single(type.Methods);
        Assert.Equal(("inc", "Adds one."), (method.Name, method.Doc?.Summary));
    }

    /// <summary>
    ///     Validates that a function declaration missing its semicolon before the next declaration or the end of
    ///     the package throws at the reserved word, instead of joining it to the return subtype.
    /// </summary>
    /// <param name="rest">The lines that follow the function declaration.</param>
    /// <param name="expected">The expected error position and message.</param>
    [Theory]
    [InlineData("  function g return bit;\nend;", "line 3:2 missing ';' at 'function'")]
    [InlineData("  constant c : bit := '0';\nend;", "line 3:2 missing ';' at 'constant'")]
    [InlineData("end package p;", "line 3:0 missing ';' at 'end'")]
    public void VhdlAstParser_Parse_ReturnSubtypeMissingSemicolon_ThrowsInvalidOperationException(
        string rest,
        string expected)
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  function f return bit_vector(1 downto 0)",
            rest,
        ];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    /// <summary>Validates that an empty file throws because a design file needs at least one design unit.</summary>
    [Fact]
    public void VhdlAstParser_Parse_EmptyFile_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source = ["-- only a comment", string.Empty];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.Contains("<EOF>", message, StringComparison.Ordinal);
    }

    /// <summary>Validates that configurations, contexts and package bodies are accepted but not reported.</summary>
    [Fact]
    public void VhdlAstParser_Parse_ConfigurationAndContext_AcceptedNotReported()
    {
        // Arrange
        string[] source =
        [
            "context ctx is",
            "  library ieee;",
            "end context;",
            "library work;",
            "context work.ctx;",
            "configuration cfg of e is",
            "  for rtl",
            "  end for;",
            "end configuration;",
            "package body p is end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Empty(model.Entities);
        Assert.Empty(model.Architectures);
        Assert.Empty(model.Packages);
    }

    /// <summary>
    ///     Validates that a component declaration reports its name, doc, and its generics and ports with their
    ///     inline doc comments, like an entity.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ComponentWithGenericsAndPorts_GenericsAndPortsReported()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  --! A component.",
            "  component c is",
            "    generic (n : natural := 2);  --! Width",
            "    port (a : in bit;  --! Input",
            "          b : linkage bit := '0');",
            "  end component c;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var component = Assert.Single(Assert.Single(model.Packages).Components);
        Assert.Equal("c", component.Name);
        Assert.Equal("A component.", component.Doc?.Summary);
        var generic = Assert.Single(component.Generics);
        Assert.Equal(("n", "natural", "2", "Width"), (generic.Name, generic.TypeName, generic.DefaultValue, generic.Doc?.Summary));
        Assert.Equal(
            [("a", "IN", null, "Input"), ("b", "LINKAGE", "'0'", null)],
            component.Ports.Select(port => (port.Name, port.Direction, port.DefaultValue, port.Doc?.Summary)));
    }

    /// <summary>
    ///     Validates that the elements of a record type are reported one per name with their types and the
    ///     inline doc comments at the end of their lines, and that comments are removed from the definition.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_RecordType_FieldsReportedWithInlineDocs()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  --! A record.",
            "  type rec_t is record",
            "    a : std_logic;  --! Field a",
            "    b, c : unsigned(7 downto 0);  -- not a doc comment",
            "  end record;",
            "  --! An enumeration.",
            "  type state_t is (IDLE,  --! idle",
            "                   RUN);",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var types = Assert.Single(model.Packages).Types;
        Assert.Equal(
            [("a", "std_logic", "Field a"), ("b", "unsigned(7 downto 0)", null), ("c", "unsigned(7 downto 0)", null)],
            types[0].Fields.Select(f => (f.Name, f.TypeName, f.Doc?.Summary)));
        Assert.Equal("record\n    a : std_logic;  \n    b, c : unsigned(7 downto 0);  \n  end record", types[0].Definition);
        Assert.Empty(types[1].Fields);
        Assert.Equal("(IDLE,  \n                   RUN)", types[1].Definition);
    }

    /// <summary>
    ///     Validates that alias declarations with and without a subtype and with a signature, documented package
    ///     signals and shared variables with default values, and attribute declarations are reported with their
    ///     doc comments, while attribute specifications are accepted and not reported.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_PackageOtherDeclarations_Reported()
    {
        // Arrange
        string[] source =
        [
            "package p is",
            "  --! A signal.",
            "  signal glob_s, glob_t : std_logic := '0';",
            "  --! A shared variable.",
            "  shared variable shv : integer;",
            "  --! An alias.",
            "  alias w : natural is WIDTH;",
            "  alias \"+\" is work.q.\"+\" [integer, integer return integer];",
            "  --! An attribute.",
            "  attribute keep : boolean;",
            "  attribute keep of glob_s : signal is true;",
            "end;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var others = Assert.Single(model.Packages).OtherDeclarations;
        Assert.Equal(
            [
                ("glob_s", VhdlOtherDeclKind.Signal, "std_logic", "'0'", "A signal."),
                ("glob_t", VhdlOtherDeclKind.Signal, "std_logic", "'0'", "A signal."),
                ("shv", VhdlOtherDeclKind.SharedVariable, "integer", null, "A shared variable."),
                ("w", VhdlOtherDeclKind.Alias, "natural", "WIDTH", "An alias."),
                ("\"+\"", VhdlOtherDeclKind.Alias, null, "work.q.\"+\" [integer, integer return integer]", null),
                ("keep", VhdlOtherDeclKind.Attribute, "boolean", null, "An attribute."),
            ],
            others.Select(d => (d.Name, d.Kind, d.TypeName, d.Value, d.Doc?.Summary)));
    }

    /// <summary>
    ///     Validates that a package instantiation design unit is reported as a package with its doc comment, the
    ///     name of the generic package, and its generic map, or a null generic map when it has none.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_PackageInstantiation_ReportedAsPackage()
    {
        // Arrange
        string[] source =
        [
            "--! @brief Instance.",
            "package inst_pkg is new work.gen_pkg generic map (N => 8);",
            "package plain is new lib.gen;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal(2, model.Packages.Count);
        var instance = model.Packages[0];
        Assert.Equal("inst_pkg", instance.Name);
        Assert.Equal("Instance.", instance.Doc?.Summary);
        Assert.Equal(new VhdlPackageInstantiation("work.gen_pkg", "generic map (N => 8)"), instance.Instantiation);
        Assert.Empty(instance.Types);
        Assert.Equal(new VhdlPackageInstantiation("lib.gen", null), model.Packages[1].Instantiation);
    }

    /// <summary>
    ///     Validates that 10,000 nested parentheses in any region the parser reads are reported as an error
    ///     instead of overflowing the call stack.
    /// </summary>
    /// <param name="template">VHDL text in which <c>NESTED</c> is replaced by the nested parentheses.</param>
    [Theory]
    [InlineData("package p is constant k : integer := NESTED; end package;")]
    [InlineData("entity e is generic (g : integer := NESTED); end;")]
    [InlineData("entity e is port (a : in bit_vector(NESTED downto 0)); end;")]
    [InlineData("architecture a of NESTED is begin end;")]
    public void VhdlAstParser_Parse_ExcessiveParenthesisNesting_ThrowsInvalidOperationException(string template)
    {
        // Arrange
        const int depth = 10_000;
        var nested = new string('(', depth) + "1" + new string(')', depth);
        string[] source = [template.Replace("NESTED", nested, StringComparison.Ordinal)];

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains("parentheses are nested deeper than 256 levels", message, StringComparison.Ordinal);
    }

    /// <summary>Validates that parentheses nested exactly at the limit are parsed and reported verbatim.</summary>
    [Fact]
    public void VhdlAstParser_Parse_ParenthesisNestingAtLimit_Parsed()
    {
        // Arrange
        const int depth = 256;
        var nested = new string('(', depth) + "1" + new string(')', depth);
        string[] source = [$"package p is constant k : integer := {nested}; end package;"];

        // Act
        var model = ParseText(source);

        // Assert
        var constant = Assert.Single(Assert.Single(model.Packages).Constants);
        Assert.Equal("k", constant.Name);
        Assert.Equal(nested, constant.Value);
    }

    /// <summary>
    ///     Validates that 10,000 nested package declarations are reported as an error by the parser's
    ///     rule-depth guard instead of overflowing the call stack.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ExcessiveDeclarationNesting_ThrowsInvalidOperationException()
    {
        // Arrange
        string[] source = NestedPackages(10_000);

        // Act
        var message = ParseTextError(source);

        // Assert
        Assert.StartsWith("VHDL syntax errors in '", message, StringComparison.Ordinal);
        Assert.Contains("declarations are nested too deeply", message, StringComparison.Ordinal);
    }

    /// <summary>Validates that 300 nested package declarations stay below the parser's limit and are parsed.</summary>
    [Fact]
    public void VhdlAstParser_Parse_NestedPackagesBelowLimit_Parsed()
    {
        // Arrange
        string[] source = NestedPackages(300);

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal("p0", Assert.Single(model.Packages).Name);
    }

    /// <summary>Builds the lines of a file with the specified number of nested package declarations.</summary>
    /// <param name="count">Number of packages, the outermost named <c>p0</c>.</param>
    /// <returns>The lines of the VHDL file.</returns>
    private static string[] NestedPackages(int count) =>
    [
        .. Enumerable.Range(0, count).Select(i => $"package p{i} is"),
        .. Enumerable.Repeat("end package;", count),
    ];

    /// <summary>
    ///     Validates that the sequencer fixture's architecture internals are parsed with their doc comments:
    ///     the enum and record types, the constant, the documented and undocumented signals and the labeled
    ///     processes, but not the unlabeled process or the items nested in the function body or the generate.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ArchitectureInternals_ParsedWithDocComments()
    {
        // Arrange
        var path = FixturePaths.SequencerVhd;

        // Act
        var model = ParseFile(path);

        // Assert
        var arch = Assert.Single(model.Architectures);
        Assert.Equal(new[] { "state_t", "status_t" }, arch.Types.Select(t => t.Name));
        Assert.Equal("(idle, running)", arch.Types[0].Definition);
        Assert.Equal("State machine states.", arch.Types[0].Doc?.Summary);
        Assert.StartsWith("RECORD", arch.Types[1].Definition, StringComparison.Ordinal);
        Assert.Equal("Status record of the sequencer.", arch.Types[1].Doc?.Summary);
        var constant = Assert.Single(arch.Constants);
        Assert.Equal(("RESET_VALUE", "NATURAL", "0"), (constant.Name, constant.TypeName, constant.Value));
        Assert.Equal("Reset value of the counter.", constant.Doc?.Summary);
        Assert.Equal(new[] { "state", "scratch" }, arch.Signals.Select(s => s.Name));
        Assert.Equal(("state_t", "idle"), (arch.Signals[0].TypeName, arch.Signals[0].DefaultValue));
        Assert.Equal("Current state.", arch.Signals[0].Doc?.Summary);
        Assert.Null(arch.Signals[1].Doc);
        Assert.Equal(new[] { "advance", "undocumented_proc" }, arch.Processes.Select(p => p.Label));
        Assert.Equal("Advances the state on each clock edge.", arch.Processes[0].Doc?.Summary);
        Assert.Null(arch.Processes[1].Doc);
    }

    /// <summary>
    ///     Validates that an architecture item the declaration grammar does not accept (a protected type body,
    ///     a malformed signal) is left out without an error while the other items are still parsed.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ArchitectureInternalNotMatchingGrammar_SkippedWithoutError()
    {
        // Arrange
        string[] source =
        [
            "entity e is end entity e;",
            "architecture rtl of e is",
            "  type counter_t is protected body",
            "    variable count : natural := 0;",
            "    impure function next_value return natural is begin count := count + 1; return count; end function;",
            "  end protected body counter_t;",
            "  signal broken : ;",
            "  --! A good signal.",
            "  signal good : bit;",
            "begin",
            "end architecture rtl;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var arch = Assert.Single(model.Architectures);
        Assert.Empty(arch.Types);
        var signal = Assert.Single(arch.Signals);
        Assert.Equal("good", signal.Name);
        Assert.Equal("A good signal.", signal.Doc?.Summary);
    }

    /// <summary>
    ///     Validates that documented architecture signals with the signal kind <c>register</c> or <c>bus</c> are
    ///     parsed, with the signal kind excluded from the type name and the default value kept.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_ArchitectureSignalWithSignalKind_Parsed()
    {
        // Arrange
        string[] source =
        [
            "entity e is end entity e;",
            "architecture rtl of e is",
            "  --! Guarded state register.",
            "  signal state : bit register := '0';",
            "  --! Guarded shared bus.",
            "  signal data_bus : resolved_bit bus;",
            "begin",
            "end architecture rtl;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var arch = Assert.Single(model.Architectures);
        Assert.Equal(new[] { "state", "data_bus" }, arch.Signals.Select(s => s.Name));
        Assert.Equal(("bit", "'0'"), (arch.Signals[0].TypeName, arch.Signals[0].DefaultValue));
        Assert.Equal("Guarded state register.", arch.Signals[0].Doc?.Summary);
        Assert.Equal("resolved_bit", arch.Signals[1].TypeName);
        Assert.Null(arch.Signals[1].DefaultValue);
        Assert.Equal("Guarded shared bus.", arch.Signals[1].Doc?.Summary);
    }

    /// <summary>
    ///     Validates that the first --! block with an @file tag is captured as the file's documentation, with the
    ///     @file line removed, and that a blank line separates it from the entity's own doc comment.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_FileBlock_CapturedAsFileDoc()
    {
        // Arrange
        var path = FixturePaths.SequencerVhd;

        // Act
        var model = ParseFile(path);

        // Assert
        Assert.NotNull(model.FileDoc);
        Assert.Equal("File-level description of the sequencer unit.", model.FileDoc.Summary);
        Assert.Equal("The file holds the sequencer entity and its register-transfer architecture.", model.FileDoc.Details);
        Assert.DoesNotContain("@file", model.FileDoc.Details, StringComparison.Ordinal);
        Assert.Equal("Two-state sequencer entity.", Assert.Single(model.Entities).Doc?.Summary);
    }

    /// <summary>
    ///     Validates that an @file block written directly above an entity documents the file and is not
    ///     attached to the entity, and that a file without an @file block has no file documentation.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_FileBlockAdjacentToEntity_NotEntityDoc()
    {
        // Arrange
        string[] withFileBlock =
        [
            "--! @file adjacent.vhd",
            "--! @brief The file.",
            "entity adjacent is end entity adjacent;",
        ];
        string[] withoutFileBlock =
        [
            "--! @brief The entity.",
            "entity plain is end entity plain;",
        ];

        // Act
        var adjacent = ParseText(withFileBlock);
        var plain = ParseText(withoutFileBlock);

        // Assert
        Assert.Equal("The file.", adjacent.FileDoc?.Summary);
        Assert.Null(Assert.Single(adjacent.Entities).Doc);
        Assert.Null(plain.FileDoc);
        Assert.Equal("The entity.", Assert.Single(plain.Entities).Doc?.Summary);
    }

    /// <summary>
    ///     Validates that bullet, nested and ordered lists in the details get a blank line before them when they
    ///     directly follow text, keep one item per line and keep the nested item's relative indentation.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_DetailsWithLists_BlankLineBeforeListAndNestingKept()
    {
        // Arrange
        var path = FixturePaths.ModeSelectVhd;

        // Act
        var model = ParseFile(path);

        // Assert
        var entity = Assert.Single(model.Entities);
        Assert.Equal("Inverter with selectable modes.", entity.Doc?.Summary);
        Assert.Equal(
            "The inverter supports these modes:\n\n- normal\n- inverted\n  - inverted with hold\n\n"
            + "The modes are selected in this order:\n\n1. reset\n2. configure",
            entity.Doc?.Details);
    }

    /// <summary>Validates that a bullet list directly after a text line is separated from it by a blank line.</summary>
    [Fact]
    public void VhdlAstParser_Parse_BulletListAfterText_BlankLineInserted()
    {
        // Arrange: the issue example
        string[] source =
        [
            "--! @brief Inverter.",
            "--! The inverter supports these modes:",
            "--! - normal",
            "--! * inverted",
            "--! + held",
            "entity inv is end entity inv;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal(
            "The inverter supports these modes:\n\n- normal\n* inverted\n+ held",
            Assert.Single(model.Entities).Doc?.Details);
    }

    /// <summary>Validates that ordered lists with <c>N.</c> and <c>N)</c> markers directly after text get a blank line.</summary>
    [Fact]
    public void VhdlAstParser_Parse_OrderedListAfterText_BlankLineInserted()
    {
        // Arrange
        string[] source =
        [
            "--! @brief Sequence.",
            "--! Steps:",
            "--! 1. reset",
            "--! 2) run",
            "entity seq is end entity seq;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal("Steps:\n\n1. reset\n2) run", Assert.Single(model.Entities).Doc?.Details);
    }

    /// <summary>Validates that nested list items keep their indentation relative to the enclosing item.</summary>
    [Fact]
    public void VhdlAstParser_Parse_NestedListItems_IndentationKept()
    {
        // Arrange
        string[] source =
        [
            "--! @brief Nested.",
            "--! Options:",
            "--! - outer",
            "--!   - inner",
            "--!     1. deepest",
            "--! - second outer",
            "entity nest is end entity nest;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal(
            "Options:\n\n- outer\n  - inner\n    1. deepest\n- second outer",
            Assert.Single(model.Entities).Doc?.Details);
    }

    /// <summary>Validates that a list already preceded by a blank line is left unchanged (no second blank line).</summary>
    [Fact]
    public void VhdlAstParser_Parse_ListAfterBlankLine_Unchanged()
    {
        // Arrange
        string[] source =
        [
            "--! @brief Modes.",
            "--! The modes are:",
            "--!",
            "--! - normal",
            "--! - inverted",
            "entity modes is end entity modes;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        Assert.Equal("The modes are:\n\n- normal\n- inverted", Assert.Single(model.Entities).Doc?.Details);
    }

    /// <summary>
    ///     Validates that a comment indented uniformly after <c>--!</c> is dedented as a block, so it does not turn
    ///     into an indented code block, and that lines inside a list are not split by extra blank lines.
    /// </summary>
    [Fact]
    public void VhdlAstParser_Parse_UniformlyIndentedComment_DedentedNotCode()
    {
        // Arrange
        string[] source =
        [
            "--!     @brief Indented.",
            "--!     Detail text:",
            "--!     - item one",
            "--!       continued item text",
            "--!     - item two",
            "entity indented is end entity indented;",
        ];

        // Act
        var model = ParseText(source);

        // Assert
        var doc = Assert.Single(model.Entities).Doc;
        Assert.Equal("Indented.", doc?.Summary);
        Assert.Equal("Detail text:\n\n- item one\n  continued item text\n- item two", doc?.Details);
    }
}
