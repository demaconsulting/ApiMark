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
}
