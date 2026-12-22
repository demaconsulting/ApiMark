using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Vhdl.VhdlAst;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="DocumentationCoverageChecker"/> and <see cref="VhdlGenerator.CheckDocumentationCoverage"/>.</summary>
/// <remarks>
///     Uses <c>mux.vhd</c>/<c>counter.vhd</c>/<c>common_types.vhd</c> (all fully documented) for
///     the zero-violation and tier-parity scenarios, and the dedicated
///     <c>undocumented.vhd</c> fixture (entity/generic/port/package/type/constant/component/
///     subprogram each intentionally missing a doc comment, plus an architecture with an
///     intentionally undocumented internal signal) and <c>sequencer.vhd</c> (undocumented
///     architecture internals) for violation-kind and scope-boundary
///     scenarios.
/// </remarks>
public class DocumentationCoverageCheckerTests
{
    /// <summary>Builds a <see cref="VhdlGeneratorOptions"/> scoped to a single named fixture file.</summary>
    /// <param name="fileName">The fixture file name under <see cref="FixturePaths.FixturesDirectory"/>.</param>
    /// <returns>A configured <see cref="VhdlGeneratorOptions"/>.</returns>
    private static VhdlGeneratorOptions BuildOptions(string fileName)
    {
        return new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = [fileName],
        };
    }

    /// <summary>Validates that fully-documented entities and packages report zero violations.</summary>
    [Fact]
    public void Check_FullyDocumentedFiles_ReportsZeroViolations()
    {
        // Arrange
        var generator = new VhdlGenerator(BuildOptions("counter.vhd"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.False(result.HasViolations);
        Assert.Empty(result.UndocumentedItems);
        Assert.True(result.CheckedCount > 0);
    }

    /// <summary>
    ///     Validates that an undocumented entity, its generic, and its port each report a
    ///     violation with the expected kind label.
    /// </summary>
    [Fact]
    public void Check_UndocumentedEntity_ReportsEntityGenericAndPortViolations()
    {
        // Arrange
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Entity", DisplayName: "undocumented_entity" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Generic", DisplayName: "undocumented_entity.WIDTH" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Port", DisplayName: "undocumented_entity.clk" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Port", DisplayName: "undocumented_entity.y" });
    }

    /// <summary>
    ///     Validates that an undocumented package, its type, constant, component, and
    ///     subprogram each report a violation with the expected kind label.
    /// </summary>
    [Fact]
    public void Check_UndocumentedPackage_ReportsPackageAndMemberViolations()
    {
        // Arrange
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Package", DisplayName: "undocumented_package" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Type", DisplayName: "undocumented_package.undocumented_type_t" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Constant", DisplayName: "undocumented_package.UNDOCUMENTED_CONSTANT" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Component", DisplayName: "undocumented_package.undocumented_component" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Subprogram", DisplayName: "undocumented_package.undocumented_function" });
    }

    /// <summary>
    ///     Validates the public-interface-only scope boundary: an undocumented
    ///     architecture-internal signal is never flagged. The signal is parsed into the AST model,
    ///     but architecture internals are an implementation detail that the checker deliberately
    ///     does not check (see the design documentation and <see cref="DocumentationCoverageChecker"/> remarks).
    /// </summary>
    [Fact]
    public void Check_ArchitectureInternalSignal_IsNeverFlagged()
    {
        // Arrange — undocumented.vhd's architecture declares an intentionally undocumented
        // internal signal ("internal_undocumented_signal"), which VhdlAstParser parses
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — no violation kind or display name references the internal signal at all;
        // only the architecture's own (documented) summary is checked, not its internals
        Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.Contains("internal_undocumented_signal", StringComparison.Ordinal));
        Assert.DoesNotContain(result.UndocumentedItems, i => i.Kind == "Signal");
    }

    /// <summary>
    ///     Validates that undocumented architecture internals (a signal and a labeled process in the
    ///     sequencer fixture) are not flagged or counted even at the <c>All</c> tier.
    /// </summary>
    [Fact]
    public void Check_ArchitectureInternalsAtTierAll_NeverFlagged()
    {
        // Arrange — sequencer.vhd has a documented entity, ports and architecture, and an
        // architecture with the undocumented internals "scratch" and "undocumented_proc"
        var generator = new VhdlGenerator(BuildOptions("sequencer.vhd"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("All");

        // Assert — only the entity, its three ports and the architecture are checked
        Assert.False(result.HasViolations);
        Assert.Empty(result.UndocumentedItems);
        Assert.Equal(5, result.CheckedCount);
    }

    /// <summary>
    ///     Validates that <c>Public</c>, <c>PublicAndProtected</c>, and <c>All</c> all produce an
    ///     identical result for VHDL, since it has no visibility/accessibility concept.
    /// </summary>
    [Fact]
    public void Check_AllThreeEnforceTiers_ProduceIdenticalResults()
    {
        // Arrange
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));
        generator.Parse(new InMemoryContext());

        // Act
        var publicResult = generator.CheckDocumentationCoverage("Public");
        var publicAndProtectedResult = generator.CheckDocumentationCoverage("PublicAndProtected");
        var allResult = generator.CheckDocumentationCoverage("All");

        // Assert
        Assert.Equal(publicResult.CheckedCount, publicAndProtectedResult.CheckedCount);
        Assert.Equal(publicResult.CheckedCount, allResult.CheckedCount);
        Assert.Equal(publicResult.UndocumentedCount, publicAndProtectedResult.UndocumentedCount);
        Assert.Equal(publicResult.UndocumentedCount, allResult.UndocumentedCount);
    }

    /// <summary>Validates that <see cref="VhdlGenerator.CheckDocumentationCoverage"/> throws when called before <see cref="VhdlGenerator.Parse"/>.</summary>
    [Fact]
    public void VhdlGenerator_CheckDocumentationCoverage_BeforeParse_ThrowsInvalidOperationException()
    {
        // Arrange
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));

        // Act / Assert
        var ex = Assert.Throws<InvalidOperationException>(() => generator.CheckDocumentationCoverage("Public"));
        Assert.Contains(nameof(VhdlGenerator.Parse), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Validates that an invalid <c>--enforce-docs</c> value throws <see cref="ArgumentException"/>.</summary>
    [Fact]
    public void VhdlGenerator_CheckDocumentationCoverage_InvalidEnforceTier_ThrowsArgumentException()
    {
        // Arrange
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));
        generator.Parse(new InMemoryContext());

        // Act / Assert
        Assert.Throws<ArgumentException>(() => generator.CheckDocumentationCoverage("NotAVisibilityTier"));
    }

    /// <summary>Validates that <see cref="VhdlGeneratorOptions.EnforceDocsVisibility"/> is used when the method parameter is null or empty.</summary>
    [Fact]
    public void VhdlGenerator_CheckDocumentationCoverage_NullEnforceTier_FallsBackToOptionsValue()
    {
        // Arrange
        var options = BuildOptions("undocumented.vhd");
        options.EnforceDocsVisibility = "Public";
        var generator = new VhdlGenerator(options);
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage(null);

        // Assert
        Assert.True(result.HasViolations);
    }

    /// <summary>Validates that calling without a tier from either source throws <see cref="InvalidOperationException"/>.</summary>
    [Fact]
    public void VhdlGenerator_CheckDocumentationCoverage_NoTierConfigured_ThrowsInvalidOperationException()
    {
        // Arrange — EnforceDocsVisibility deliberately left null (disabled)
        var generator = new VhdlGenerator(BuildOptions("undocumented.vhd"));
        generator.Parse(new InMemoryContext());

        // Act / Assert
        var ex = Assert.Throws<InvalidOperationException>(() => generator.CheckDocumentationCoverage(null));
        Assert.Contains(nameof(VhdlGeneratorOptions.EnforceDocsVisibility), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the generics of a generic package, the fields of a record type, and the generics and
    ///     ports of a component are checked, while undocumented package signals, shared variables, aliases, and
    ///     attributes (listed only when documented) are not.
    /// </summary>
    [Fact]
    public void Check_PackageGenericsFieldsAndComponentInterface_ReportsViolations()
    {
        // Arrange
        var doc = new VhdlDocComment("Documented.", null, []);
        var package = new VhdlPackageDecl(
            "pkg",
            doc,
            [new VhdlTypeDecl("rec_t", "record", doc) { Fields = [new VhdlRecordFieldDoc("a", "bit", null)] }],
            [],
            [
                new VhdlComponentDecl("comp", doc)
                {
                    Generics = [new VhdlGenericDoc("G", "integer", "1", null)],
                    Ports = [new VhdlPortDoc("i", "IN", "bit", null)],
                },
            ],
            [])
        {
            Generics = [new VhdlGenericDoc("N", "natural", "4", null)],
            OtherDeclarations = [new VhdlOtherDecl("s", VhdlOtherDeclKind.Signal, "bit", null, null)],
        };

        // Act
        var result = DocumentationCoverageChecker.Check([new VhdlFileModel("pkg.vhd", [], [], [package])]);

        // Assert: package, type, field, component, package generic, component generic and port are checked
        Assert.Equal(
            [("Generic", "pkg.N"), ("Field", "pkg.rec_t.a"), ("Generic", "pkg.comp.G"), ("Port", "pkg.comp.i")],
            result.UndocumentedItems.Select(i => (i.Kind, i.DisplayName)));
        Assert.Equal(7, result.CheckedCount);
    }

    /// <summary>
    ///     Validates that the generics and methods of a protected type are checked like record fields, while the
    ///     protected types and methods of an architecture (internals) are not.
    /// </summary>
    [Fact]
    public void Check_ProtectedTypeGenericsAndMethods_ReportsViolations()
    {
        // Arrange
        var doc = new VhdlDocComment("Documented.", null, []);
        VhdlSubprogramDecl Method(string name, VhdlDocComment? methodDoc) =>
            new(name, VhdlSubprogramKind.Procedure, $"procedure {name}", [], null, methodDoc);
        var counter = new VhdlTypeDecl("counter_t", "protected end protected", doc)
        {
            IsProtected = true,
            Generics = [new VhdlGenericDoc("depth", "natural", "4", null)],
            Methods = [Method("inc", doc), Method("reset", null)],
        };
        var package = new VhdlPackageDecl("pkg", doc, [counter], [], [], []);
        var architecture = new VhdlArchitectureDecl("rtl", "e", doc)
        {
            Types = [counter with { Doc = null }],
        };

        // Act
        var result = DocumentationCoverageChecker.Check([new VhdlFileModel("pkg.vhd", [], [architecture], [package])]);

        // Assert: architecture, package, type, generic and both methods are checked
        Assert.Equal(
            [("Generic", "pkg.counter_t.depth"), ("Method", "pkg.counter_t.reset")],
            result.UndocumentedItems.Select(i => (i.Kind, i.DisplayName)));
        Assert.Equal(6, result.CheckedCount);
    }

    /// <summary>
    ///     Validates that undocumented overloads of a protected type method and of a package subprogram are
    ///     reported under the labels the emitters show (name with parameter types, and the return type of a
    ///     function), so each overload that needs documentation can be told apart, while a subprogram that is not
    ///     overloaded keeps its plain name.
    /// </summary>
    [Fact]
    public void Check_UndocumentedOverloads_ReportedWithTypeProfiles()
    {
        // Arrange
        var doc = new VhdlDocComment("Documented.", null, []);
        VhdlSubprogramDecl Procedure(string name, VhdlDocComment? procedureDoc, params string[] types) =>
            new(name, VhdlSubprogramKind.Procedure, $"procedure {name}", [], null, procedureDoc) { ParameterTypes = types };
        var counter = new VhdlTypeDecl("counter_t", "protected end protected", doc)
        {
            IsProtected = true,
            Methods =
            [
                Procedure("set", null, "string"),
                Procedure("set", null, "natural"),
                new VhdlSubprogramDecl("get", VhdlSubprogramKind.Function, "impure function get return natural", [], "natural", null),
            ],
        };
        var package = new VhdlPackageDecl(
            "pkg",
            doc,
            [counter],
            [],
            [],
            [Procedure("log", null, "string"), Procedure("log", doc, "string", "natural"), Procedure("run", null)]);

        // Act
        var result = DocumentationCoverageChecker.Check([new VhdlFileModel("pkg.vhd", [], [], [package])]);

        // Assert
        Assert.Equal(
            [
                ("Method", "pkg.counter_t.set(string)"),
                ("Method", "pkg.counter_t.set(natural)"),
                ("Method", "pkg.counter_t.get"),
                ("Subprogram", "pkg.log(string)"),
                ("Subprogram", "pkg.run"),
            ],
            result.UndocumentedItems.Select(i => (i.Kind, i.DisplayName)));
        Assert.Equal(8, result.CheckedCount);
    }
}
