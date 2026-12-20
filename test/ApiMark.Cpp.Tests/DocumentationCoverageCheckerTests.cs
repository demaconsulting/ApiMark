using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Unit tests for <see cref="DocumentationCoverageChecker"/> and <see cref="CppGenerator.CheckDocumentationCoverage"/>.</summary>
/// <remarks>
///     Uses the shared fixture headers under <c>ApiMark.Cpp.Fixtures/include/fixtures</c> —
///     notably <c>SampleClass.h</c>, whose public <c>Refresh()</c> method is intentionally
///     undocumented (mirroring <c>ApiMark.DotNet.Tests.DocumentationCoverageCheckerTests</c>'s
///     use of the equivalent .NET fixture), and <c>ProtectedMembersClass.h</c>/
///     <c>DeprecatedClass.h</c>, which are fully documented and used for tier/deprecated-filter
///     assertions. Each test invokes <see cref="CppGenerator.Parse"/> directly (real clang), so
///     this class shares the <c>"ClangEnvironment"</c> collection with <c>ClangAstParserTests</c>
///     and <c>CppGeneratorTests</c> — without it, a test there mutating the process-wide
///     <c>APIMARK_CLANG_TIMEOUT_MS</c> environment variable could run concurrently and poison a
///     real clang invocation here.
/// </remarks>
[Collection("ClangEnvironment")]
public class DocumentationCoverageCheckerTests
{
    /// <summary>
    ///     Builds a <see cref="CppGeneratorOptions"/> pointing at the fixture include directory,
    ///     scoped to a single header via an explicit <c>ApiHeaderPatterns</c> entry so each test
    ///     only invokes clang against a small, deterministic file set.
    /// </summary>
    /// <param name="headerFileName">The single header file name (under <c>include/fixtures/</c>) to scope the parse to.</param>
    /// <param name="includeDeprecated">Whether deprecated declarations are included in the emission-level filter.</param>
    /// <returns>A configured <see cref="CppGeneratorOptions"/> for the named fixture header.</returns>
    private static CppGeneratorOptions BuildOptions(string headerFileName, bool includeDeprecated = false)
    {
        return new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = [Path.Join(FixturePaths.GetFixtureNamespaceDir(), headerFileName).Replace('\\', '/')],
            IncludeDeprecated = includeDeprecated,
        };
    }

    /// <summary>Validates that a fully-documented header reports zero violations.</summary>
    [Fact]
    public void Check_FullyDocumentedHeader_ReportsZeroViolations()
    {
        // Arrange — ProtectedMembersClass.h is fully documented at every visibility tier
        var generator = new CppGenerator(BuildOptions("ProtectedMembersClass.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("All");

        // Assert
        Assert.False(result.HasViolations);
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that a using-declaration of a documented member of a class template base
    ///     (<c>using DocTagBase&lt;DocTagDerived&gt;::impl;</c>) is not reported, because the member's own comment applies.
    /// </summary>
    /// <remarks>Regression test: <c>--enforce-docs All</c> reported such members as undocumented.</remarks>
    [Fact]
    public void Check_UsingDeclarationOfTemplateBase_NotReported()
    {
        // Arrange
        var generator = new CppGenerator(BuildOptions("DocTagFixtures.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("All");

        // Assert
        Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.StartsWith("fixtures::doc_tags::DocTagDerived::", StringComparison.Ordinal));
    }

    /// <summary>Validates that the real fixture header's intentionally undocumented method is reported.</summary>
    [Fact]
    public void Check_RealFixtureHeader_ReportsUndocumentedFunction()
    {
        // Arrange — SampleClass.Refresh() is intentionally undocumented in SampleClass.h
        var generator = new CppGenerator(BuildOptions("SampleClass.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.True(result.HasViolations);
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Function", DisplayName: "fixtures::SampleClass::Refresh()" });
    }

    /// <summary>
    ///     Validates that each declaration kind (class, function, field, enum, enum value, and
    ///     type alias) is reported with its correct <c>Kind</c> label, using a fixture header
    ///     purpose-built with one undocumented declaration of every kind.
    /// </summary>
    [Fact]
    public void Check_VariousDeclarationKinds_ReportsExpectedKindLabels()
    {
        // Arrange — UndocumentedKindsFixture.h has one undocumented declaration of every kind
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — every kind label the checker can produce for class-scoped and
        // namespace-scoped declarations is actually observed
        var kinds = result.UndocumentedItems.Select(i => i.Kind).ToHashSet();
        Assert.Contains("Class", kinds);
        Assert.Contains("Function", kinds);
        Assert.Contains("Field", kinds);
        Assert.Contains("Enum", kinds);
        Assert.Contains("EnumValue", kinds);
        Assert.Contains("TypeAlias", kinds);
        Assert.Contains("Variable", kinds);
    }

    /// <summary>Validates that an undocumented nested enum is reported as an <c>Enum</c> with its class-qualified name.</summary>
    [Fact]
    public void Check_UndocumentedNestedEnum_ReportsEnumKind()
    {
        // Arrange — UndocumentedKindsClass declares an undocumented public nested enum
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Enum", DisplayName: "fixtures::UndocumentedKindsClass::UndocumentedNestedEnum" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "EnumValue", DisplayName: "fixtures::UndocumentedKindsClass::UndocumentedNestedEnum::Value" });
    }

    /// <summary>Validates that an undocumented <c>typedef</c> is reported as a <c>TypeAlias</c> with its qualified name.</summary>
    [Fact]
    public void Check_UndocumentedTypedef_ReportsTypeAliasKind()
    {
        // Arrange — UndocumentedKindsFixture.h declares an undocumented typedef
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "TypeAlias", DisplayName: "fixtures::undocumented_typedef_t" });
    }

    /// <summary>Validates that an undocumented namespace-scope variable is reported with its qualified name.</summary>
    [Fact]
    public void Check_UndocumentedVariable_ReportsVariableKind()
    {
        // Arrange — UndocumentedKindsFixture.h declares an undocumented extern variable
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Variable", DisplayName: "fixtures::undocumented_variable" });
    }

    /// <summary>
    ///     Validates that an undocumented C++20 concept is reported with the <c>Concept</c> kind,
    ///     while documented concepts are not reported.
    /// </summary>
    [Fact]
    public void Check_UndocumentedConcept_ReportsConceptKind()
    {
        // Arrange — ConceptFixtures.h (C++20 root) has three documented concepts and one undocumented one
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures20",
            PublicIncludeRoots = [FixturePaths.GetCpp20FixtureIncludeDir()],
            ApiHeaderPatterns = [Path.Join(FixturePaths.GetCpp20FixtureNamespaceDir(), "ConceptFixtures.h").Replace('\\', '/')],
            CppStandard = "c++20",
        };
        var generator = new CppGenerator(options);
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — only the undocumented concept is reported, with the Concept kind
        var item = Assert.Single(result.UndocumentedItems);
        Assert.Equal("Concept", item.Kind);
        Assert.Equal("fixtures::UndocumentedConcept", item.DisplayName);
    }

    /// <summary>
    ///     Validates that undocumented overloaded constructors are each reported with a distinct,
    ///     unambiguous <c>DisplayName</c> that includes the parameter signature, so overloads of
    ///     the same name do not collapse into a single indistinguishable violation.
    /// </summary>
    [Fact]
    public void Check_OverloadedUndocumentedConstructor_ReportsDistinctParameterSignature()
    {
        // Arrange — UndocumentedKindsClass has a documented default constructor and an
        // undocumented single-string-argument constructor overload
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — the undocumented constructor overload is reported with its parameter
        // signature appended, distinguishing it from the (documented, unreported)
        // no-argument overload
        Assert.Contains(
            result.UndocumentedItems,
            i => i.Kind == "Function"
                && i.DisplayName.StartsWith("fixtures::UndocumentedKindsClass::UndocumentedKindsClass(", StringComparison.Ordinal));
        Assert.DoesNotContain(
            result.UndocumentedItems,
            i => i.DisplayName == "fixtures::UndocumentedKindsClass::UndocumentedKindsClass");
    }

    /// <summary>
    ///     Validates that undocumented overloaded methods are each reported with a distinct,
    ///     unambiguous <c>DisplayName</c> that includes the parameter signature.
    /// </summary>
    [Fact]
    public void Check_OverloadedUndocumentedMethod_ReportsDistinctParameterSignature()
    {
        // Arrange — UndocumentedKindsClass has a documented DoWork() and an undocumented
        // DoWork(int) overload
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — the undocumented DoWork(int) overload carries its parameter type in the
        // reported DisplayName, distinguishing it from the documented DoWork() overload,
        // which is never reported
        Assert.Contains(
            result.UndocumentedItems,
            i => i.Kind == "Function" && i.DisplayName == "fixtures::UndocumentedKindsClass::DoWork(int)");
        Assert.DoesNotContain(
            result.UndocumentedItems,
            i => i.DisplayName == "fixtures::UndocumentedKindsClass::DoWork()");
    }

    /// <summary>
    ///     Validates that undocumented overloaded free functions are each reported with a
    ///     distinct, unambiguous <c>DisplayName</c> that includes the parameter signature.
    /// </summary>
    [Fact]
    public void Check_OverloadedUndocumentedFreeFunction_ReportsDistinctParameterSignature()
    {
        // Arrange — both UndocumentedFreeFunction() and UndocumentedFreeFunction(int) are
        // undocumented overloads of the same free function name
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — both overloads are reported, each with a distinct parameter-signature suffix
        Assert.Contains(
            result.UndocumentedItems,
            i => i.Kind == "Function" && i.DisplayName == "fixtures::UndocumentedFreeFunction()");
        Assert.Contains(
            result.UndocumentedItems,
            i => i.Kind == "Function" && i.DisplayName == "fixtures::UndocumentedFreeFunction(int)");
    }

    /// <summary>
    ///     Validates that an undocumented C-style variadic free function and method are reported with a
    ///     display name whose parameter signature ends with <c>...</c>, so they differ from a non-variadic overload.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_UndocumentedVariadicFunction_DisplayNameEndsWithEllipsis()
    {
        // Arrange — synthetic declarations: an undocumented variadic free function and method
        var ns = new CppEmitter.NamespaceDeclarations("probe", null);
        ns.FreeFunctions.Add(new CppFunction(
            "log", "void", [new CppParameter("fmt", "const char *")], CppAccessibility.Public, false, false, false, true, false, false, null, null));
        ns.Classes.Add(new CppClass(
            "Logger",
            [],
            [],
            [new CppFunction("Log", "void", [], CppAccessibility.Public, false, false, false, true, false, false, null, null)],
            [],
            [],
            [],
            false,
            false,
            null,
            new CppDocComment("A logger.", null, [], null)));
        var namespaceDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal) { ["probe"] = ns };

        // Act
        var result = DocumentationCoverageChecker.Check(namespaceDecls, ApiVisibility.Public, includeDeprecated: false);

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Function", DisplayName: "probe::log(const char *, ...)" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Function", DisplayName: "probe::Logger::Log(...)" });
    }

    /// <summary>Validates that <see cref="ApiVisibility.PublicAndProtected"/> surfaces protected members not visible at <see cref="ApiVisibility.Public"/>.</summary>
    [Fact]
    public void Check_PublicAndProtectedTier_SurfacesProtectedMembersNotSeenAtPublic()
    {
        // Arrange — ProtectedMembersClass.h is fully documented, so re-purpose SampleClass.h,
        // whose protected OnNameChanged() member IS documented — assert instead that the
        // checked count increases when moving from Public to PublicAndProtected, proving the
        // protected member enters the scan (rather than asserting a specific violation).
        var generator = new CppGenerator(BuildOptions("SampleClass.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var publicResult = generator.CheckDocumentationCoverage("Public");
        var publicAndProtectedResult = generator.CheckDocumentationCoverage("PublicAndProtected");

        // Assert
        Assert.True(publicAndProtectedResult.CheckedCount > publicResult.CheckedCount);
    }

    /// <summary>Validates that deprecated declarations are skipped by default and included when requested.</summary>
    [Fact]
    public void Check_DeprecatedClass_FilteredByIncludeDeprecatedOption()
    {
        // Arrange — DeprecatedClass.h's class and method are both [[deprecated]] but fully documented
        var excluding = new CppGenerator(BuildOptions("DeprecatedClass.h", includeDeprecated: false));
        excluding.Parse(new InMemoryContext());
        var including = new CppGenerator(BuildOptions("DeprecatedClass.h", includeDeprecated: true));
        including.Parse(new InMemoryContext());

        // Act
        var excludingResult = excluding.CheckDocumentationCoverage("Public");
        var includingResult = including.CheckDocumentationCoverage("Public");

        // Assert — deprecated declarations excluded entirely from the scan when IncludeDeprecated is false
        Assert.Equal(0, excludingResult.CheckedCount);
        Assert.True(includingResult.CheckedCount > 0);
    }

    /// <summary>Validates that <see cref="CppGenerator.CheckDocumentationCoverage"/> throws when called before <see cref="CppGenerator.Parse"/>.</summary>
    [Fact]
    public void CppGenerator_CheckDocumentationCoverage_BeforeParse_ThrowsInvalidOperationException()
    {
        // Arrange
        var generator = new CppGenerator(BuildOptions("SampleClass.h"));

        // Act / Assert
        var ex = Assert.Throws<InvalidOperationException>(() => generator.CheckDocumentationCoverage("Public"));
        Assert.Contains(nameof(CppGenerator.Parse), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Validates that an invalid <c>--enforce-docs</c> value throws <see cref="ArgumentException"/>.</summary>
    [Fact]
    public void CppGenerator_CheckDocumentationCoverage_InvalidEnforceTier_ThrowsArgumentException()
    {
        // Arrange
        var generator = new CppGenerator(BuildOptions("SampleClass.h"));
        generator.Parse(new InMemoryContext());

        // Act / Assert
        Assert.Throws<ArgumentException>(() => generator.CheckDocumentationCoverage("NotAVisibilityTier"));
    }

    /// <summary>Validates that <see cref="CppGeneratorOptions.EnforceDocsVisibility"/> is used when the method parameter is null or empty.</summary>
    [Fact]
    public void CppGenerator_CheckDocumentationCoverage_NullEnforceTier_FallsBackToOptionsValue()
    {
        // Arrange
        var options = BuildOptions("SampleClass.h");
        options.EnforceDocsVisibility = ApiVisibility.Public;
        var generator = new CppGenerator(options);
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage(null);

        // Assert
        Assert.True(result.HasViolations);
    }

    /// <summary>
    ///     Validates that an empty-string <c>enforceTier</c> (as opposed to <see langword="null"/>)
    ///     falls back to <see cref="CppGeneratorOptions.EnforceDocsVisibility"/> identically,
    ///     confirming the <c>string.IsNullOrEmpty</c> boundary treats both the same way.
    /// </summary>
    [Fact]
    public void CppGenerator_CheckDocumentationCoverage_EmptyStringEnforceTier_FallsBackToOptionsValue()
    {
        // Arrange
        var options = BuildOptions("SampleClass.h");
        options.EnforceDocsVisibility = ApiVisibility.Public;
        var generator = new CppGenerator(options);
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage(string.Empty);

        // Assert
        Assert.True(result.HasViolations);
    }

    /// <summary>Validates that calling without a tier from either source throws <see cref="InvalidOperationException"/>.</summary>
    [Fact]
    public void CppGenerator_CheckDocumentationCoverage_NoTierConfigured_ThrowsInvalidOperationException()
    {
        // Arrange — EnforceDocsVisibility deliberately left null (disabled)
        var generator = new CppGenerator(BuildOptions("SampleClass.h"));
        generator.Parse(new InMemoryContext());

        // Act / Assert
        var ex = Assert.Throws<InvalidOperationException>(() => generator.CheckDocumentationCoverage(null));
        Assert.Contains(nameof(CppGeneratorOptions.EnforceDocsVisibility), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that, for a header declaring unit tests with test-framework macros, names
    ///     reserved for the implementation and the special members a macro generates are not
    ///     counted, that macro-produced fields, free functions, enums, and type aliases documented
    ///     by the comment above the macro use count as documented, and that the undocumented test
    ///     method and the macro-produced declarations without a comment are reported.
    /// </summary>
    [Fact]
    public void Check_MacroTestFixture_ExcludesReservedAndGeneratedMembers()
    {
        // Arrange — MacroTestFixtures.h documents everything except UndocumentedTestMethod and the
        // macro uses named Undocumented
        var options = new CppGeneratorOptions
        {
            LibraryName = "Macros",
            PublicIncludeRoots = [FixturePaths.GetMacroFixtureIncludeDir()],
            SystemIncludePaths = [FixturePaths.GetMacroFrameworkIncludeDir()],
        };
        var generator = new CppGenerator(options);
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert — exactly the undocumented declarations: the reserved helper, the generated special
        // members, the framework's own declarations, and the macro-produced declarations documented
        // above their macro use are not reported
        var reported = result.UndocumentedItems
            .Select(item => $"{item.Kind} {item.DisplayName}")
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            [
                "Enum fixtures::UndocumentedKind",
                "Field fixtures::MacroCounters::undocumentedCount",
                "Function fixtures::MacroTestClass::UndocumentedTestMethod()",
                "Function fixtures::RegisterUndocumented()",
                "TypeAlias fixtures::UndocumentedHandle",
            ],
            reported);
    }

    /// <summary>Validates that an undocumented member function template is reported as a <c>Function</c> with its parameter signature.</summary>
    [Fact]
    public void Check_UndocumentedMemberFunctionTemplate_ReportsFunctionKind()
    {
        // Arrange — UndocumentedKindsClass declares an undocumented member function template
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Function", DisplayName: "fixtures::UndocumentedKindsClass::UndocumentedTemplate(T)" });
    }

    /// <summary>
    ///     Validates that documented templates whose function parameters lack <c>@param</c> text and whose template
    ///     parameters lack <c>@tparam</c> text are not reported: a missing <c>@tparam</c> is treated exactly like a
    ///     missing <c>@param</c>, and a summary alone makes a declaration documented.
    /// </summary>
    [Fact]
    public void Check_DocumentedTemplateWithoutParamOrTparam_ReportsNoViolation()
    {
        // Arrange — MemberTemplateFixtures.h gives every declaration a summary, but convert_value has no @param
        // or @tparam text, and make's N has no @tparam text
        var generator = new CppGenerator(BuildOptions("MemberTemplateFixtures.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("All");

        // Assert — the templates are checked, yet none is reported
        Assert.True(result.CheckedCount > 0, "Expected the documented templates to be checked");
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that an undocumented unnamed record named by <c>typedef</c> is reported as a <c>Class</c> under the
    ///     typedef name, and its undocumented field as a <c>Field</c>.
    /// </summary>
    [Fact]
    public void Check_UndocumentedTypedefNamedRecord_ReportsClassAndFieldKinds()
    {
        // Arrange — UndocumentedKindsFixture.h declares an undocumented typedef struct { int x; }
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Class", DisplayName: "fixtures::undocumented_record_t" });
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Field", DisplayName: "fixtures::undocumented_record_t::x" });
    }

    /// <summary>
    ///     Validates that an undocumented dependent using-declaration is reported as a <c>UsingDeclaration</c> named after
    ///     the class and the name it brings in.
    /// </summary>
    [Fact]
    public void Check_UndocumentedDependentUsingDeclaration_ReportsUsingDeclarationKind()
    {
        // Arrange — UndocumentedKindsFixture.h declares an undocumented using UndocumentedDependentBase<T>::step;
        var generator = new CppGenerator(BuildOptions("UndocumentedKindsFixture.h"));
        generator.Parse(new InMemoryContext());

        // Act
        var result = generator.CheckDocumentationCoverage("Public");

        // Assert
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "UsingDeclaration", DisplayName: "fixtures::UndocumentedDependentDerived::step" });
    }

    /// <summary>
    ///     Validates that undocumented declarations of the global namespace are reported with unqualified names, as
    ///     C++ names them, while a namespace named <c>global</c> qualifies its own.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_GlobalNamespaceFunction_ReportsUnqualifiedName()
    {
        // Arrange
        var globalNs = new CppEmitter.NamespaceDeclarations(CppEmitter.GlobalNamespaceDisplayName, null, string.Empty);
        globalNs.FreeFunctions.Add(new CppFunction("c_api", "int", [new CppParameter("x", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        globalNs.Classes.Add(new CppClass("Widget", [], [], [], [], [], [], false, false, null, null));
        var named = new CppEmitter.NamespaceDeclarations("global");
        named.FreeFunctions.Add(new CppFunction("in_global", "void", [], CppAccessibility.Public, false, false, false, false, false, false, null, null));
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal)
        {
            [CppEmitter.GlobalNamespaceKey] = globalNs,
            ["global"] = named,
        };

        // Act
        var result = DocumentationCoverageChecker.Check(nsDecls, ApiVisibility.Public, includeDeprecated: false);

        // Assert
        var names = result.UndocumentedItems.Select(i => i.DisplayName).ToList();
        Assert.Contains("c_api(int)", names);
        Assert.Contains("Widget", names);
        Assert.Contains("global::in_global()", names);
    }
}
