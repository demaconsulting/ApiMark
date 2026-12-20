using ApiMark.DotNet;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="DocumentationCoverageChecker"/>.</summary>
public class DocumentationCoverageCheckerTests
{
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
    ///     Loads the fixture assembly used by every test in this class, with debug symbols enabled
    ///     so that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> can distinguish the
    ///     fixtures' compiler-synthesized implicit default constructors from explicit ones,
    ///     matching how <c>DotNetGenerator.Parse</c> loads assemblies in production.
    /// </summary>
    /// <returns>A freshly-read <see cref="AssemblyDefinition"/> for the fixture DLL.</returns>
    private static AssemblyDefinition LoadFixtureAssembly() =>
        AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll(), new ReaderParameters
        {
            ReadSymbols = true,
            SymbolReaderProvider = new DefaultSymbolReaderProvider(false),
        });


    /// <summary>
    ///     Builds exclude patterns that remove every top-level type in <paramref name="assembly"/>
    ///     except those named in <paramref name="keepFullNames"/>, scoping a scan down to a small,
    ///     deterministic subset of the fixture assembly without modifying the shared fixtures project.
    /// </summary>
    /// <param name="assembly">The fixture assembly to scope.</param>
    /// <param name="keepFullNames">Fully-qualified type names to keep visible to the scan.</param>
    /// <returns>Exact-match exclude patterns for every other top-level type.</returns>
    private static List<string> ExcludeAllExcept(AssemblyDefinition assembly, params string[] keepFullNames) =>
        assembly.MainModule.Types
            .Where(t => !t.IsNested)
            .Select(t => t.FullName.Replace('/', '.'))
            .Where(fullName => !keepFullNames.Contains(fullName))
            .ToList();

    /// <summary>Validates that an unresolved bare inheritdoc counts as documented (issue 9).</summary>
    [Fact]
    public void Check_UnresolvedInheritDoc_CountsAsDocumented()
    {
        // Arrange — the type is documented and its only method carries a bare inheritdoc that no
        // reference XML can resolve; a missing summary here must not be reported as a violation
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass">
              <summary>A class.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Compute(System.Int32)">
              <inheritdoc/>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.Contains("Compute", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a fully-documented, narrowly-scoped subset of the assembly reports zero violations.</summary>
    [Fact]
    public void Check_FullyDocumentedScope_ReportsZeroViolations()
    {
        // Arrange — hand-written XML doc documents the type and its property; its implicit
        // default constructor is excluded from enforcement entirely (see
        // DotNetEmitter.IsImplicitDefaultConstructor) so no entry is needed for it
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ExcludedSample.ExcludedSampleClass">
              <summary>A class in an isolated namespace.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ExcludedSample.ExcludedSampleClass.Value">
              <summary>Gets or sets a value.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ExcludedSample.ExcludedSampleClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + Value property; the implicit constructor is not checked
            Assert.Equal(2, result.CheckedCount);
            Assert.Equal(0, result.UndocumentedCount);
            Assert.False(result.HasViolations);
            Assert.Empty(result.UndocumentedItems);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a method missing a summary in the real compiled fixture XML doc is reported.</summary>
    [Fact]
    public void Check_RealFixtureDoc_ReportsUndocumentedMethod()
    {
        // Arrange — SampleClass.Refresh is an intentionally undocumented public method in the
        // real, compiler-generated fixture XML doc (see SampleClass.cs); SampleClass's implicit
        // parameterless constructor is excluded from enforcement entirely and is not reported
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.SampleClass");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

        // Assert — type + Name, Title, DefaultName, MaxCount, IsDefaultEnabled, NulSeparator,
        // NameChanged, GetGreeting, Reset, Refresh (the implicit constructor is excluded from the count)
        Assert.Equal(11, result.CheckedCount);
        Assert.Equal(1, result.UndocumentedCount);
        Assert.Contains(result.UndocumentedItems, i => i is { Kind: "Method", DisplayName: "ApiMark.DotNet.Fixtures.SampleClass.Refresh()" });
    }

    /// <summary>
    ///     Validates that a class with no explicit constructor and multiple property initializers —
    ///     the shape reported in the original bug (e.g. an options/settings class) — is not flagged
    ///     for its implicit constructor, even though the initializers contribute their own debug
    ///     sequence points inside the constructor's IL.
    /// </summary>
    [Fact]
    public void Check_ImplicitConstructorWithPropertyInitializers_IsNotFlagged()
    {
        // Arrange — hand-written XML doc documents the type and both properties but has no entry
        // at all for the implicit constructor
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass">
              <summary>A class with no explicit constructor.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass.Host">
              <summary>Gets or sets the host URL.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass.Port">
              <summary>Gets or sets the port.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + Host + Port; the implicit constructor is never checked
            Assert.Equal(3, result.CheckedCount);
            Assert.Equal(0, result.UndocumentedCount);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that an undocumented hand-written parameterless constructor is still reported,
    ///     even though its IL matches a compiler-generated one: only the debug symbols tell the two
    ///     apart, and they identify it as written in source.
    /// </summary>
    [Fact]
    public void Check_ExplicitParameterlessConstructorWithoutSummary_IsFlagged()
    {
        // Arrange — the type is documented but its explicit empty constructor has no entry
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ExplicitEmptyConstructorClass">
              <summary>A class with an explicit constructor.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ExplicitEmptyConstructorClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + constructor are checked, and the constructor is reported
            Assert.Equal(2, result.CheckedCount);
            var item = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Method", item.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.ExplicitEmptyConstructorClass.ExplicitEmptyConstructorClass()", item.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that, without debug symbols, a compiler-generated parameterless constructor is
    ///     checked like any other constructor and reported when undocumented: the IL alone cannot
    ///     prove it was not written in source, and reporting is the safe direction for a quality gate.
    /// </summary>
    [Fact]
    public void Check_ImplicitConstructorWithoutSymbols_IsFlagged()
    {
        // Arrange — load the fixture without symbols; the XML documents the type and properties only
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass">
              <summary>A class with no explicit constructor.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass.Host">
              <summary>Gets or sets the host URL.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass.Port">
              <summary>Gets or sets the port.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + Host + Port + constructor; only the constructor is reported
            Assert.False(assembly.MainModule.HasSymbols);
            Assert.Equal(4, result.CheckedCount);
            var item = Assert.Single(result.UndocumentedItems);
            Assert.Equal("ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorClass.ImplicitDefaultConstructorClass()", item.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a class with no explicit constructor whose initializers use <c>switch</c>
    ///     expressions (the shape reported in review of PR #145) is not flagged for its implicit
    ///     constructor, even though every switch arm adds a sequence point inside the constructor.
    /// </summary>
    [Fact]
    public void Check_ImplicitConstructorWithSwitchInitializers_IsNotFlagged()
    {
        // Arrange — the XML documents the type, the field, and the property, but not the constructor
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorSwitchClass">
              <summary>A class with switch initializers.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorSwitchClass.Retries">
              <summary>The retry count.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorSwitchClass.Mode">
              <summary>Gets the processing mode.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ImplicitDefaultConstructorSwitchClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + Retries + Mode; the implicit constructor is never checked
            Assert.Equal(3, result.CheckedCount);
            Assert.Equal(0, result.UndocumentedCount);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that an undocumented parameterless constructor of a struct is reported: C# never
    ///     generates one, so it was written in source, even when its only sequence point covers a
    ///     single field store.
    /// </summary>
    [Fact]
    public void Check_StructParameterlessConstructorWithoutSummary_IsFlagged()
    {
        // Arrange — the XML documents the struct and both fields, but not the constructor
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ExpressionBodiedConstructorStruct">
              <summary>A struct with an explicit constructor.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.ExpressionBodiedConstructorStruct.Initial">
              <summary>The initial value.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.ExpressionBodiedConstructorStruct.Value">
              <summary>The value.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ExpressionBodiedConstructorStruct");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + Initial + Value + constructor; only the constructor is reported
            Assert.Equal(4, result.CheckedCount);
            var item = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Method", item.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.ExpressionBodiedConstructorStruct.ExpressionBodiedConstructorStruct()", item.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a sealed record's compiler-synthesized <c>EqualityContract</c> property
    ///     (declared <see langword="private"/> by the compiler) is not reported as undocumented
    ///     even at the <see cref="ApiVisibility.All"/> enforcement tier, where it would otherwise
    ///     be the only visibility tier it appears at.
    /// </summary>
    [Fact]
    public void Check_SealedRecordAtAllVisibility_DoesNotReportEqualityContract()
    {
        // Arrange — no XML doc at all; only EqualityContract's absence (not the record's other
        // genuinely undocumented members) is asserted on
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.SealedRecordClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert
            Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.EndsWith(".EqualityContract", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a delegate type's compiler-synthesized members (constructor, Invoke,
    ///     BeginInvoke, EndInvoke) are never reported as undocumented, while the delegate type
    ///     itself is still checked.
    /// </summary>
    [Fact]
    public void Check_DelegateAtAllVisibility_DoesNotReportSynthesizedMembers()
    {
        // Arrange — no XML doc at all
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ServiceEvent");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert — only the type itself is checked and reported
            Assert.Equal(1, result.CheckedCount);
            Assert.Single(result.UndocumentedItems);
            Assert.Equal("Type", result.UndocumentedItems[0].Kind);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a generic delegate's compiler-synthesized members are not reported while the
    ///     generic delegate type itself is still checked.
    /// </summary>
    [Fact]
    public void Check_GenericDelegateAtAllVisibility_DoesNotReportSynthesizedMembers()
    {
        // Arrange — no XML doc at all
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.SampleTransform`2");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert — only the generic delegate type is checked and reported
            Assert.Equal(1, result.CheckedCount);
            Assert.Single(result.UndocumentedItems);
            Assert.Equal("Type", result.UndocumentedItems[0].Kind);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a delegate at the <see cref="ApiVisibility.Public"/> tier has only its type
    ///     checked, with no synthesized member reported.
    /// </summary>
    [Fact]
    public void Check_DelegateAtPublicVisibility_DoesNotReportSynthesizedMembers()
    {
        // Arrange — no XML doc at all
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ServiceEvent");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(1, result.CheckedCount);
            Assert.Single(result.UndocumentedItems);
            Assert.Equal("Type", result.UndocumentedItems[0].Kind);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a documented delegate (generic and non-generic) reports zero violations.</summary>
    [Fact]
    public void Check_DocumentedDelegates_ReportsZeroViolations()
    {
        // Arrange — summaries for both delegate types, none for their synthesized members
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ServiceEvent">
              <summary>A documented delegate.</summary>
            </member>
            <member name="T:ApiMark.DotNet.Fixtures.SampleTransform`2">
              <summary>A documented generic delegate.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(
                assembly,
                "ApiMark.DotNet.Fixtures.ServiceEvent",
                "ApiMark.DotNet.Fixtures.SampleTransform`2");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert — two types checked, nothing reported
            Assert.Equal(2, result.CheckedCount);
            Assert.Empty(result.UndocumentedItems);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a non-sealed public record's compiler-synthesized <c>EqualityContract</c>
    ///     property (declared <see langword="protected virtual"/> by the compiler) is not reported
    ///     as undocumented at the <see cref="ApiVisibility.PublicAndProtected"/> enforcement tier,
    ///     where its protected accessibility would otherwise make it visible.
    /// </summary>
    [Fact]
    public void Check_NonSealedPublicRecordAtPublicAndProtected_DoesNotReportEqualityContract()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.BaseRecordClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.PublicAndProtected, includeObsolete: false, excludePatterns);

            // Assert
            Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.EndsWith(".EqualityContract", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a derived record's compiler-synthesized <c>EqualityContract</c> property
    ///     override (declared <see langword="protected override"/> by the compiler) is not reported
    ///     as undocumented at the <see cref="ApiVisibility.All"/> enforcement tier.
    /// </summary>
    [Fact]
    public void Check_DerivedRecordAtAllVisibility_DoesNotReportEqualityContract()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.DerivedRecordClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert
            Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.EndsWith(".EqualityContract", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that the <c>EqualityContract</c> exemption is scoped to compiler-generated
    ///     members: a hand-written, non-compiler-generated property that happens to be named
    ///     <c>EqualityContract</c> is still reported as undocumented.
    /// </summary>
    [Fact]
    public void Check_HandWrittenEqualityContractProperty_IsStillReported()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.HandWrittenEqualityContractClass">
              <summary>A hand-written class.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.HandWrittenEqualityContractClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Contains(result.UndocumentedItems, i =>
                i.Kind == "Property" && i.DisplayName.EndsWith(".EqualityContract", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that a field-like event's compiler-generated backing field — which shares the
    ///     event's exact name and is only distinguishable via <c>CompilerGeneratedAttribute</c> —
    ///     is not reported as undocumented when the event itself is documented.
    /// </summary>
    [Fact]
    public void Check_DocumentedFieldLikeEvent_DoesNotReportBackingField()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.FieldLikeEventClass">
              <summary>A class.</summary>
            </member>
            <member name="E:ApiMark.DotNet.Fixtures.FieldLikeEventClass.Updated">
              <summary>A documented field-like event.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.FieldLikeEventClass.RaiseUpdated">
              <summary>Raises the event.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.FieldLikeEventClass");

            // Act
            // ApiVisibility.All is required so the private backing field is in scope for
            // enumeration in the first place — otherwise IsMemberVisible would filter it out
            // before IsCompilerGeneratedField is ever consulted, and this test would pass even
            // without the fix under test.
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert — zero violations; the backing field is not separately checked/reported
            Assert.Equal(0, result.UndocumentedCount);
            Assert.DoesNotContain(result.UndocumentedItems, i =>
                i.Kind == "Field" && i.DisplayName.EndsWith(".Updated", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

#if !NETSTANDARD2_0
    /// <summary>
    ///     Validates that a <c>[GeneratedRegex]</c> partial method carrying only a
    ///     <c>&lt;remarks&gt;</c> (as the regex source generator attaches, replacing the
    ///     hand-written <c>&lt;summary&gt;</c> in the compiled XML doc) is not reported as
    ///     undocumented, because the method carries <c>GeneratedCodeAttribute</c>.
    /// </summary>
    [Fact]
    public void Check_GeneratedRegexMethodWithOnlyRemarks_IsNotReported()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.GeneratedRegexClass">
              <summary>A class.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.GeneratedRegexClass.DigitsRegex">
              <remarks>Compiled regex pattern remarks generated by the source generator.</remarks>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.GeneratedRegexClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(0, result.UndocumentedCount);
            Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.EndsWith(".DigitsRegex()", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that the <c>&lt;remarks&gt;</c> fallback is scoped to
    ///     <c>GeneratedCodeAttribute</c>-carrying members: a hand-written method with only a
    ///     <c>&lt;remarks&gt;</c> and no <c>GeneratedCodeAttribute</c> is still reported undocumented.
    /// </summary>
    [Fact]
    public void Check_HandWrittenMethodWithOnlyRemarks_IsStillReported()
    {
        // Arrange — SampleClass.Refresh has no GeneratedCodeAttribute, so give it a <remarks>-only entry
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.SampleClass">
              <summary>A class.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.Refresh">
              <remarks>Some remarks, but no summary.</remarks>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.SampleClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Contains(result.UndocumentedItems, i => i.DisplayName.EndsWith(".Refresh()", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(docPath);
        }
    }
#endif

    /// <summary>Validates that a type missing a summary is reported as an <see cref=""Type""/> violation.</summary>
    [Fact]
    public void Check_TypeMissingSummary_ReportsTypeViolation()
    {
        // Arrange — hand-written XML doc documents both members but omits the type summary; the
        // implicit constructor needs no entry since it is excluded from enforcement
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="P:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Value">
              <summary>Gets or sets a value.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Compute(System.Int32)">
              <summary>Computes a result from the given input.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — type + Value + Compute (the implicit constructor is not checked)
            Assert.Equal(3, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Type", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a method missing a summary is reported as an <see cref=""Method""/> violation.</summary>
    [Fact]
    public void Check_MethodMissingSummary_ReportsMethodViolation()
    {
        // Arrange — hand-written XML doc documents the type and property but omits the method;
        // the implicit constructor needs no entry since it is excluded from enforcement
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass">
              <summary>A class in a child namespace used to verify hierarchical namespace output.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Value">
              <summary>Gets or sets a value.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(3, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Method", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Compute(int)", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a property missing a summary is reported as an <see cref=""Property""/> violation.</summary>
    [Fact]
    public void Check_PropertyMissingSummary_ReportsPropertyViolation()
    {
        // Arrange — hand-written XML doc documents the type and method but omits the property;
        // the implicit constructor needs no entry since it is excluded from enforcement
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass">
              <summary>A class in a child namespace used to verify hierarchical namespace output.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Compute(System.Int32)">
              <summary>Computes a result from the given input.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(3, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Property", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.Inner.InnerNamespaceClass.Value", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a field missing a summary is reported as an <see cref=""Field""/> violation.</summary>
    [Fact]
    public void Check_FieldMissingSummary_ReportsFieldViolation()
    {
        // Arrange — hand-written XML doc documents everything on SampleClass (its implicit
        // constructor is excluded from enforcement and needs no doc) except the DefaultName
        // constant field
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.SampleClass">
              <summary>A sample class for testing the API generator.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.SampleClass.Name">
              <summary>Gets or sets the name.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.SampleClass.Title">
              <summary>Gets or sets the title.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.MaxCount">
              <summary>Gets the maximum allowed count.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.IsDefaultEnabled">
              <summary>Gets a value indicating whether the instance is enabled by default.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.NulSeparator">
              <summary>Gets the NUL separator character constant.</summary>
            </member>
            <member name="E:ApiMark.DotNet.Fixtures.SampleClass.NameChanged">
              <summary>Occurs when the name changes.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.GetGreeting(System.String)">
              <summary>Gets a greeting for the specified name.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.Reset">
              <summary>Resets this instance to its default state.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.Refresh">
              <summary>Refreshes this instance.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.SampleClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(11, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Field", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.SampleClass.DefaultName", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that an event missing a summary is reported as an <see cref=""Event""/> violation.</summary>
    [Fact]
    public void Check_EventMissingSummary_ReportsEventViolation()
    {
        // Arrange — hand-written XML doc documents everything on SampleClass (its implicit
        // constructor is excluded from enforcement and needs no doc) except the NameChanged event
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.SampleClass">
              <summary>A sample class for testing the API generator.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.SampleClass.Name">
              <summary>Gets or sets the name.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.SampleClass.Title">
              <summary>Gets or sets the title.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.DefaultName">
              <summary>Gets the default name constant.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.MaxCount">
              <summary>Gets the maximum allowed count.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.IsDefaultEnabled">
              <summary>Gets a value indicating whether the instance is enabled by default.</summary>
            </member>
            <member name="F:ApiMark.DotNet.Fixtures.SampleClass.NulSeparator">
              <summary>Gets the NUL separator character constant.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.GetGreeting(System.String)">
              <summary>Gets a greeting for the specified name.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.Reset">
              <summary>Resets this instance to its default state.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.SampleClass.Refresh">
              <summary>Refreshes this instance.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.SampleClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(11, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Event", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.SampleClass.NameChanged", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that nested types are recursed into and checked using the same enforcement tier.</summary>
    [Fact]
    public void Check_NestedTypeFullyDocumented_ChecksBothLevelsWithZeroViolations()
    {
        // Arrange — real compiled fixture XML doc fully documents OuterClass and its nested Inner
        // type, both of which declare explicit (fully documented) constructors
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.OuterClass");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

        // Assert — OuterClass (type + Value + ctor) and Inner (type + InnerValue + ctor)
        Assert.Equal(6, result.CheckedCount);
        Assert.Equal(0, result.UndocumentedCount);
    }

    /// <summary>Validates that a missing summary on a nested type's member is still reported during recursion.</summary>
    [Fact]
    public void Check_NestedTypeMemberMissingSummary_ReportsViolationOnNestedType()
    {
        // Arrange — hand-written XML doc documents everything except the nested Inner constructor
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.OuterClass">
              <summary>An outer class containing a public nested type for testing nested type page generation.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.OuterClass.Value">
              <summary>Gets the outer value.</summary>
            </member>
            <member name="M:ApiMark.DotNet.Fixtures.OuterClass.#ctor(System.Int32)">
              <summary>Initializes a new instance with the specified value.</summary>
            </member>
            <member name="T:ApiMark.DotNet.Fixtures.OuterClass.Inner">
              <summary>A public nested class inside OuterClass.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.OuterClass.Inner.InnerValue">
              <summary>Gets the inner value.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.OuterClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert
            Assert.Equal(6, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Method", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.OuterClass.Inner.Inner(int)", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that an exclude pattern matching a nested type's fully-qualified name is
    ///     re-applied during nested-type recursion, so the excluded nested type (and its members)
    ///     are skipped entirely rather than being counted or reported.
    /// </summary>
    [Fact]
    public void Check_ExcludePatternMatchesNestedType_SkipsNestedTypeDuringRecursion()
    {
        // Arrange — real compiled fixture XML doc fully documents OuterClass and its nested
        // Inner type; explicitly exclude the nested Inner type in addition to every other
        // top-level type, leaving only OuterClass itself in scope
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.OuterClass")
            .Append("ApiMark.DotNet.Fixtures.OuterClass.Inner")
            .ToList();

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

        // Assert — only OuterClass itself (type + Value + ctor) is checked; the nested Inner
        // type and its members are excluded and must not appear in the checked count or results
        Assert.Equal(3, result.CheckedCount);
        Assert.Equal(0, result.UndocumentedCount);
        Assert.DoesNotContain(result.UndocumentedItems, item => item.DisplayName.Contains("Inner"));
    }

    /// <summary>Validates that the enforcement visibility tier is independent of any emission visibility tier.</summary>
    [Fact]
    public void Check_PublicAndProtectedTier_IncludesProtectedMembersNotSeenAtPublicTier()
    {
        // Arrange — hand-written XML doc documents the type and public property only (the
        // implicit constructor is excluded from enforcement and needs no doc), leaving the
        // protected property and method undocumented
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ProtectedMembersClass">
              <summary>A class for testing protected member visibility filtering.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.ProtectedMembersClass.PublicProp">
              <summary>Gets or sets the public property.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ProtectedMembersClass");

            // Act
            var publicResult = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);
            var publicAndProtectedResult = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.PublicAndProtected, includeObsolete: false, excludePatterns);

            // Assert — Public tier only sees the type and PublicProp, both documented
            Assert.Equal(2, publicResult.CheckedCount);
            Assert.Equal(0, publicResult.UndocumentedCount);

            // PublicAndProtected tier additionally sees ProtectedProp and ProtectedMethod, both undocumented
            Assert.Equal(4, publicAndProtectedResult.CheckedCount);
            Assert.Equal(2, publicAndProtectedResult.UndocumentedCount);
            Assert.Contains(publicAndProtectedResult.UndocumentedItems, i => i is { Kind: "Property", DisplayName: "ApiMark.DotNet.Fixtures.ProtectedMembersClass.ProtectedProp" });
            Assert.Contains(publicAndProtectedResult.UndocumentedItems, i => i is { Kind: "Method", DisplayName: "ApiMark.DotNet.Fixtures.ProtectedMembersClass.ProtectedMethod(int)" });
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that exclude patterns suppress a type entirely from the scan, regardless of documentation state.</summary>
    [Fact]
    public void Check_ExcludePatternMatchesType_TypeIsNotChecked()
    {
        // Arrange — exclude every top-level type in the assembly
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly);

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: true, excludePatterns);

        // Assert
        Assert.Equal(0, result.CheckedCount);
        Assert.Equal(0, result.UndocumentedCount);
    }

    /// <summary>Validates that obsolete types are skipped from the scan by default.</summary>
    [Fact]
    public void Check_IncludeObsoleteFalse_SkipsObsoleteType()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ObsoleteClass");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

        // Assert
        Assert.Equal(0, result.CheckedCount);
        Assert.Equal(0, result.UndocumentedCount);
    }

    /// <summary>
    ///     Validates that the obsolete and exclude-pattern filters apply to nested types at every level: an obsolete
    ///     nested class and a nested ref struct the source marks obsolete are skipped by default, a nested ref struct
    ///     that only the compiler marks obsolete is checked, and an excluded nested type is skipped with the type
    ///     nested in it.
    /// </summary>
    /// <param name="includeObsolete">Whether obsolete APIs are checked.</param>
    /// <param name="excludeInner">Whether the nested type <c>Inner</c> is excluded by a pattern.</param>
    /// <param name="expectedTypes">The nested types expected to be reported, relative to <c>NestedFilterOuter</c>.</param>
    [Theory]
    [InlineData(false, false, new[] { "Inner", "Inner.Deeper", "NestedRef" })]
    [InlineData(true, false, new[] { "Inner", "Inner.Deeper", "NestedRef", "OldNested", "OldNestedRef" })]
    [InlineData(false, true, new[] { "NestedRef" })]
    public void Check_NestedObsoleteAndExcludedTypes_FollowFilters(bool includeObsolete, bool excludeInner, string[] expectedTypes)
    {
        // Arrange — the XML documents nothing, so every checked type is reported
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.NestedFilterOuter");
            if (excludeInner)
            {
                excludePatterns.Add("ApiMark.DotNet.Fixtures.NestedFilterOuter.Inner");
            }

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete, excludePatterns);

            // Assert — exactly the expected nested types are checked
            const string prefix = "ApiMark.DotNet.Fixtures.NestedFilterOuter.";
            var reported = result.UndocumentedItems
                .Where(i => i.Kind == "Type" && i.DisplayName.StartsWith(prefix, StringComparison.Ordinal))
                .Select(i => i.DisplayName[prefix.Length..])
                .Order(StringComparer.Ordinal);
            Assert.Equal(expectedTypes, reported);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that obsolete types are scanned (and can be reported as violations) when opted in.</summary>
    [Fact]
    public void Check_IncludeObsoleteTrue_ScansObsoleteTypeAndReportsMissingSummary()
    {
        // Arrange — hand-written XML doc documents the obsolete type (the implicit constructor
        // is excluded from enforcement and needs no doc) but omits the OldMethod summary
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ObsoleteClass">
              <summary>An obsolete class for testing obsolete member filtering.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ObsoleteClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: true, excludePatterns);

            // Assert — type + OldMethod
            Assert.Equal(2, result.CheckedCount);
            var violation = Assert.Single(result.UndocumentedItems);
            Assert.Equal("Method", violation.Kind);
            Assert.Equal("ApiMark.DotNet.Fixtures.ObsoleteClass.OldMethod()", violation.DisplayName);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that undocumented ref structs — which the compiler marks with its own <c>[Obsolete]</c>
    ///     — are checked and reported, while a ref struct the source marks <c>[Obsolete]</c> is still
    ///     skipped.
    /// </summary>
    [Fact]
    public void Check_UndocumentedRefStructs_ReportsViolations()
    {
        // Arrange — the XML documents none of the ref structs
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc(string.Empty);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(
                assembly,
                "ApiMark.DotNet.Fixtures.RefStructSample",
                "ApiMark.DotNet.Fixtures.ReadOnlyRefStructSample",
                "ApiMark.DotNet.Fixtures.ObsoleteRefStructSample");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — both compiler-marked ref structs and their Length members are reported; the
            // source-obsolete ObsoleteRefStructSample is not checked
            var reported = result.UndocumentedItems.Select(i => i.DisplayName).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(
                [
                    "ApiMark.DotNet.Fixtures.ReadOnlyRefStructSample",
                    "ApiMark.DotNet.Fixtures.ReadOnlyRefStructSample.Length",
                    "ApiMark.DotNet.Fixtures.RefStructSample",
                    "ApiMark.DotNet.Fixtures.RefStructSample.Length",
                ],
                reported);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Validates that a NamespaceDoc carrier type is never checked, even under the broadest visibility tier.</summary>
    [Fact]
    public void Check_NamespaceDocCarrier_IsNeverChecked()
    {
        // Arrange — the RemarksOnly namespace contains an internal NamespaceDoc carrier type
        // alongside an ordinary public class; scan at the broadest (All) tier so visibility
        // alone would not otherwise exclude the internal carrier type
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(
            assembly,
            "ApiMark.DotNet.Fixtures.Inner.RemarksOnly.NamespaceDoc",
            "ApiMark.DotNet.Fixtures.Inner.RemarksOnly.RemarksOnlyNamespaceClass");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: true, excludePatterns);

        // Assert — only RemarksOnlyNamespaceClass (type + Value property) is checked; the
        // NamespaceDoc carrier is always excluded regardless of visibility tier, and the
        // compiler-synthesized implicit parameterless constructor is excluded from enforcement
        // entirely since it has no source line to document (see
        // DotNetEmitter.IsImplicitDefaultConstructor). Both remaining items are documented, so
        // zero violations are expected.
        Assert.Equal(2, result.CheckedCount);
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that documented checked operators, including a checked explicit conversion whose
    ///     XML documentation ID carries a <c>~TargetType</c> suffix, are all counted as documented.
    /// </summary>
    [Fact]
    public void Check_DocumentedCheckedOperators_ReportsZeroViolations()
    {
        // Arrange — scope the scan to the checked-operators fixture and its real XML documentation
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.CheckedOperatorsStruct");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: true, excludePatterns);

        // Assert — the type, Value, the constructor, and all 13 operators are checked and documented
        Assert.Equal(16, result.CheckedCount);
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that documented members of generic types nested in generic types — including
    ///     conversion operators, an indexer, and methods taking constructed nested types, whose XML
    ///     documentation IDs attach each type's own arguments to its own name — are all counted as
    ///     documented.
    /// </summary>
    [Fact]
    public void Check_DocumentedNestedGenericMembers_ReportsZeroViolations()
    {
        // Arrange — scope the scan to the nested generic host and its real XML documentation
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.CrefNestedHost`1");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: true, excludePatterns);

        // Assert — the five types (host, Tag, Slot, Cell, Rack) and the eleven members of Slot, Cell,
        // and Rack (Put, Map, CopyFrom, Attach, the indexer, both Slot conversions, Fill, the Cell
        // conversion, and Rack's Store of an array and Swap of a reference of the nested type) are
        // checked and documented; the implicit constructors are not checked
        Assert.Equal(16, result.CheckedCount);
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that an explicit constructor of a type with <c>required</c> members — which the
    ///     compiler marks with its own <c>[Obsolete]</c> — is checked and reported when undocumented,
    ///     while the constructor the source marks <c>[Obsolete]</c> is still skipped.
    /// </summary>
    [Fact]
    public void Check_UndocumentedRequiredMembersConstructor_ReportsViolation()
    {
        // Arrange — the XML documents the type and its members but none of its constructors
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.RequiredConstructorsClass">
              <summary>A class.</summary>
            </member>
            <member name="P:ApiMark.DotNet.Fixtures.RequiredConstructorsClass.Name">
              <summary>Gets or sets the name.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.RequiredConstructorsClass");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

            // Assert — the parameterless and [SetsRequiredMembers] constructors are reported; the
            // source-obsolete RequiredConstructorsClass(int) is not checked
            var constructors = result.UndocumentedItems.Select(i => i.DisplayName).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(
                [
                    "ApiMark.DotNet.Fixtures.RequiredConstructorsClass.RequiredConstructorsClass()",
                    "ApiMark.DotNet.Fixtures.RequiredConstructorsClass.RequiredConstructorsClass(string)",
                ],
                constructors);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that documented explicit interface implementations — of nested generic, closed
    ///     generic, and own-type-parameter interfaces, including explicit operators and a conversion —
    ///     are found by the compiler's member IDs and not reported, even at the All tier.
    /// </summary>
    [Fact]
    public void Check_DocumentedExplicitInterfaceMembers_ReportsNoViolation()
    {
        // Arrange — scope the scan to the explicit-implementation fixtures and their real XML documentation
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(
            assembly,
            "ApiMark.DotNet.Fixtures.ExplicitNestedImpl",
            "ApiMark.DotNet.Fixtures.ExplicitShapeImpl",
            "ApiMark.DotNet.Fixtures.ExplicitGenericHost`1",
            "ApiMark.DotNet.Fixtures.ExplicitValueImpl",
            "ApiMark.DotNet.Fixtures.GenericMathVector",
            "ApiMark.DotNet.Fixtures.ConvertibleShape");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

        // Assert
        Assert.True(result.CheckedCount > 20, $"Expected the explicit members to be checked, got {result.CheckedCount}");
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that at the Public tier an explicit interface implementation is checked exactly
    ///     when the interface member it implements is public (here: of a public nested interface, of a
    ///     public generic interface over a public type argument, and the public member of an interface
    ///     with non-public members), and that a <c>&lt;summary&gt;</c> or an <c>&lt;inheritdoc/&gt;</c>
    ///     satisfies the check.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_ExplicitImplementationsAtPublicTier_CheckedWhenInterfaceVisible()
    {
        // Arrange — scope the scan to the explicit-visibility fixtures and their real XML documentation
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(
            assembly,
            "ApiMark.DotNet.Fixtures.ExplicitVisibilityHost",
            "ApiMark.DotNet.Fixtures.ContractImplementer",
            "ApiMark.DotNet.Fixtures.MixedAccessImplementer");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

        // Assert — ExplicitVisibilityHost (1), IPublicHook with Hook and Level (3), Implementer with
        // IPublicHook.Hook and IPublicHook.Level (3), ContractImplementer with the inheritdoc
        // IGenericContract<string>.Run (2), and MixedAccessImplementer with IMixedAccessContract.Run (2);
        // implicit constructors are never checked, and the undocumented IProtectedHook.Hook is not public
        Assert.Equal(11, result.CheckedCount);
        Assert.Empty(result.UndocumentedItems);
    }

    /// <summary>
    ///     Validates that at the PublicAndProtected tier an undocumented explicit implementation of a
    ///     protected nested interface is checked and reported under its C# name.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_UndocumentedExplicitImplementationAtPublicAndProtected_Reported()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ExplicitVisibilityHost");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.PublicAndProtected, includeObsolete: false, excludePatterns);

        // Assert — the protected and protected internal interfaces and their implementations are
        // checked; only the implementation without documentation is reported
        var item = Assert.Single(result.UndocumentedItems);
        Assert.Equal("Method", item.Kind);
        Assert.Equal("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost.Implementer.IProtectedHook.Hook()", item.DisplayName);
    }

    /// <summary>
    ///     Validates that the members of C# 14 extension blocks are checked and an undocumented one is
    ///     reported under the compiler's name (<c>Type.extension(Receiver).Member()</c>), while the blocks
    ///     and the compiler-generated implementation methods are not checked.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_ExtensionBlockMembers_ReportsUndocumentedMemberByCompilerName()
    {
        // Arrange — scope the scan to the extension-block fixture and its real XML documentation
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.Public, includeObsolete: false, excludePatterns);

        // Assert — the type (1), its two classic extension methods (2), and the 23 public extension
        // members (the internal Hidden is not public) are checked; the 25 implementation methods and
        // the 8 blocks are not, and only the undocumented extension member is reported
        Assert.Equal(26, result.CheckedCount);
        var item = Assert.Single(result.UndocumentedItems);
        Assert.Equal("Method", item.Kind);
        Assert.Equal("ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes.extension(ExtensionReceiver).Undocumented()", item.DisplayName);
    }

    /// <summary>
    ///     Validates that an internal extension member is checked at the All tier, and that an extension
    ///     property without documentation is reported as a property with its receiver.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_ExtensionBlockMembersAtAllTier_ChecksInternalMembersAndProperties()
    {
        // Arrange — the XML documents the static class but none of its extension members
        using var assembly = LoadFixtureAssembly();
        var docPath = WriteXmlDoc("""
            <member name="T:ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes">
              <summary>Extensions.</summary>
            </member>
            """);
        try
        {
            var xmlDocs = new XmlDocReader(docPath);
            var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes");

            // Act
            var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

            // Assert — the type, two classic methods, and all 24 extension members are checked
            Assert.Equal(27, result.CheckedCount);
            Assert.Equal(26, result.UndocumentedItems.Count);
            Assert.Contains(result.UndocumentedItems, i => i.Kind == "Method" && i.DisplayName == "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes.extension(ExtensionReceiver).Hidden()");
            Assert.Contains(result.UndocumentedItems, i => i.Kind == "Property" && i.DisplayName == "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes.extension(string?).IsBlank");
            Assert.Contains(result.UndocumentedItems, i => i.Kind == "Property" && i.DisplayName == "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes.extension(string?).Size");
            Assert.Contains(result.UndocumentedItems, i => i.Kind == "Property" && i.DisplayName == "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes.extension(ref int).Size");
            Assert.DoesNotContain(result.UndocumentedItems, i => i.DisplayName.Contains("get_", StringComparison.Ordinal) || i.DisplayName.Contains('$'));
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>
    ///     Validates that at the <see cref="ApiVisibility.All"/> tier an undocumented static constructor
    ///     written in source is reported, named <c>Type.static Type()</c>.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_UndocumentedStaticConstructorAtAllTier_IsReported()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(assembly, "ApiMark.DotNet.Fixtures.DocElements.DocUndocumentedStatic");

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

        // Assert
        Assert.Single(result.UndocumentedItems);
        Assert.Contains(result.UndocumentedItems, i => i is
        {
            Kind: "Method",
            DisplayName: "ApiMark.DotNet.Fixtures.DocElements.DocUndocumentedStatic.static DocUndocumentedStatic()",
        });
    }

    /// <summary>
    ///     Validates that a static constructor is not checked below the <see cref="ApiVisibility.All"/>
    ///     tier (it is always private), and that the static constructor the compiler synthesizes for a
    ///     static field initializer is never checked.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_StaticConstructorBelowAllTierOrSynthesized_IsNotChecked()
    {
        // Arrange
        using var assembly = LoadFixtureAssembly();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var excludePatterns = ExcludeAllExcept(
            assembly,
            "ApiMark.DotNet.Fixtures.DocElements.DocUndocumentedStatic",
            "ApiMark.DotNet.Fixtures.DocElements.DocImplicitStatic");

        // Act
        var publicResult = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.PublicAndProtected, includeObsolete: false, excludePatterns);
        var allResult = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: false, excludePatterns);

        // Assert
        Assert.Empty(publicResult.UndocumentedItems);
        Assert.DoesNotContain(allResult.UndocumentedItems, i => i.DisplayName.Contains("DocImplicitStatic", StringComparison.Ordinal));
    }
}
