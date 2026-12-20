// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore itemint itemstring listedpoint

using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Tests for the members the listings show: the public API the compiler synthesizes for records, the
///     <c>[Obsolete]</c> line of included obsolete types and members, and the distinct names and anchors of
///     indexer overloads and every other member of a shared page (fixture <c>MemberListingShapes.cs</c>).
/// </summary>
public class DotNetEmitterMemberListingTests
{
    /// <summary>The fixture namespace.</summary>
    private const string Namespace = "ApiMark.DotNet.Fixtures.Listing";

    /// <summary>The page folder of the fixture namespace.</summary>
    private const string Folder = "ApiMark.DotNet.Fixtures/Listing";

    /// <summary>The gradual-disclosure output with obsolete APIs included, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> Gradual = new(() => Emit(OutputFormat.GradualDisclosure, includeObsolete: true));

    /// <summary>The gradual-disclosure output without obsolete APIs, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> GradualCurrent = new(() => Emit(OutputFormat.GradualDisclosure, includeObsolete: false));

    /// <summary>The single-file output with obsolete APIs included, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> SingleFile = new(() => Emit(OutputFormat.SingleFile, includeObsolete: true));

    /// <summary>Emits the fixture assembly at the <see cref="ApiVisibility.All"/> tier.</summary>
    /// <param name="format">The output format.</param>
    /// <param name="includeObsolete">Whether obsolete types and members are documented.</param>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory Emit(OutputFormat format, bool includeObsolete)
    {
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
            Visibility = ApiVisibility.All,
            IncludeObsolete = includeObsolete,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(options).Parse(new InMemoryContext()).Emit(factory, new EmitConfig { Format = format }, new InMemoryContext());
        return factory;
    }

    /// <summary>Returns the gradual-disclosure page (obsolete APIs included) with the given key below the fixture folder.</summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The page writer.</returns>
    private static InMemoryMarkdownWriter Page(string key)
    {
        var page = Gradual.Value.Writers.TryGetValue($"{Folder}/{key}", out var writer) ? writer : null;
        Assert.True(page != null, $"Missing page '{key}'");
        return page!;
    }

    /// <summary>Returns the heading texts of a gradual-disclosure page, in page order.</summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The heading texts.</returns>
    private static List<string> Headings(string key) =>
        Page(key).Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();

    /// <summary>Returns the signatures of a gradual-disclosure page, each on one line.</summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The signatures in page order.</returns>
    private static List<string> Signatures(string key) =>
        Page(key).Operations.OfType<SignatureOperation>().Select(s => Flatten(s.Code)).ToList();

    /// <summary>Joins the lines of a signature with <c>" | "</c>.</summary>
    /// <param name="code">The signature code.</param>
    /// <returns>The one-line signature.</returns>
    private static string Flatten(string code) => code.Replace("\r\n", "\n").Replace("\n", " | ");

    /// <summary>Returns every table row of a gradual-disclosure page.</summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The rows of every table, in page order.</returns>
    private static List<string[]> Rows(string key) =>
        Page(key).Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();

    /// <summary>Returns the ids GitHub gives the headings of a recorded page, in page order.</summary>
    /// <param name="writer">The recorded page.</param>
    /// <returns>The heading ids.</returns>
    private static List<string> HeadingIds(InMemoryMarkdownWriter writer)
    {
        var allocator = new PageAnchorAllocator();
        return writer.Operations.OfType<HeadingOperation>().Select(h => allocator.AddHeading(h.Text)).ToList();
    }

    /// <summary>Loads the fixture assembly.</summary>
    /// <returns>The assembly definition; the caller disposes it.</returns>
    private static AssemblyDefinition LoadFixture() => AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());

    /// <summary>Returns a fixture type of the listing namespace.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="name">The metadata name of the type.</param>
    /// <returns>The type definition.</returns>
    private static TypeDefinition FixtureType(AssemblyDefinition assembly, string name) =>
        assembly.MainModule.GetType($"{Namespace}.{name}");

    // =========================================================================
    // Records (N16)
    // =========================================================================

    /// <summary>
    ///     Validates that a record's members are its declared members plus the synthesized
    ///     <c>Deconstruct</c>, <c>Equals(T)</c>, <c>==</c>, and <c>!=</c>, and never the synthesized
    ///     <c>&lt;Clone&gt;$</c>, copy constructor, <c>EqualityContract</c>, <c>PrintMembers</c>,
    ///     <c>ToString</c>, <c>GetHashCode</c>, <c>Equals(object)</c>, or a derived record's <c>Equals(Base)</c>.
    /// </summary>
    /// <param name="typeName">The metadata name of the record.</param>
    /// <param name="expected">The display names of every candidate member, in metadata order, joined by <c>"; "</c>.</param>
    [Theory]
    [InlineData("ListedPoint", "ListedPoint(int, int); Deconstruct(out int, out int); Equals(ListedPoint?); operator !=(ListedPoint?, ListedPoint?); operator ==(ListedPoint?, ListedPoint?); X; Y")]
    [InlineData("ListedPoint3", "ListedPoint3(int, int, int); Deconstruct(out int, out int, out int); Equals(ListedPoint3?); operator !=(ListedPoint3?, ListedPoint3?); operator ==(ListedPoint3?, ListedPoint3?); Z")]
    [InlineData("ListedPair`1", "ListedPair(T, T); Deconstruct(out T, out T); Equals(ListedPair<T>?); operator !=(ListedPair<T>?, ListedPair<T>?); operator ==(ListedPair<T>?, ListedPair<T>?); First; Second")]
    [InlineData("ListedValue", "ListedValue(int); Deconstruct(out int); Equals(ListedValue); operator !=(ListedValue, ListedValue); operator ==(ListedValue, ListedValue); A")]
    [InlineData("ListedMutable", "ListedMutable(int); Deconstruct(out int); Equals(ListedMutable); operator !=(ListedMutable, ListedMutable); operator ==(ListedMutable, ListedMutable); B")]
    public void DotNetEmitter_GetCandidateMembers_Records_ListPublicSynthesizedMembersOnly(string typeName, string expected)
    {
        // Arrange
        using var assembly = LoadFixture();
        var type = FixtureType(assembly, typeName);

        // Act
        var members = DotNetEmitter.GetCandidateMembers(type).Select(DotNetEmitter.GetMemberDisplayName).OrderBy(n => n, StringComparer.Ordinal);

        // Assert
        Assert.Equal(expected.Split("; ").OrderBy(n => n, StringComparer.Ordinal), members);
    }

    /// <summary>
    ///     Validates that a record's user-declared <c>Deconstruct</c> overload, <c>PrintMembers</c>, and
    ///     <c>EqualityContract</c> are listed like any other member, next to the synthesized
    ///     <c>Deconstruct</c>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetCandidateMembers_UserDeclaredRecordMembers_Listed()
    {
        // Arrange
        using var assembly = LoadFixture();
        var type = FixtureType(assembly, "HandWrittenRecord");

        // Act
        var members = DotNetEmitter.GetCandidateMembers(type).Select(DotNetEmitter.GetMemberDisplayName).ToList();

        // Assert
        Assert.Contains("Deconstruct(out int, out int)", members);
        Assert.Contains("Deconstruct(out int)", members);
        Assert.Contains("PrintMembers(StringBuilder)", members);
        Assert.Contains("EqualityContract", members);
        Assert.DoesNotContain(members, m => m.StartsWith("ToString", StringComparison.Ordinal) || m.StartsWith("GetHashCode", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates the standard one-sentence summaries of the listed synthesized record members, with the
    ///     <c>record</c> or <c>record struct</c> keyword and the type's display name.
    /// </summary>
    /// <param name="typeName">The metadata name of the record.</param>
    /// <param name="memberName">The metadata name of the member.</param>
    /// <param name="expected">The exact expected summary.</param>
    [Theory]
    [InlineData("ListedPoint", "Deconstruct", "Deconstructs the `ListedPoint` record into its positional parameters.")]
    [InlineData("ListedPoint", "Equals", "Returns whether this `ListedPoint` record and `other` have equal values.")]
    [InlineData("ListedPoint", "op_Equality", "Returns whether two `ListedPoint` records have equal values.")]
    [InlineData("ListedPoint", "op_Inequality", "Returns whether two `ListedPoint` records have different values.")]
    [InlineData("ListedPair`1", "Deconstruct", "Deconstructs the `ListedPair<T>` record into its positional parameters.")]
    [InlineData("ListedValue", "Equals", "Returns whether this `ListedValue` record struct and `other` have equal values.")]
    [InlineData("ListedMutable", "op_Inequality", "Returns whether two `ListedMutable` record structs have different values.")]
    public void DotNetEmitter_GetMemberSummary_RecordSynthesizedMembers_StandardSummaries(string typeName, string memberName, string expected)
    {
        // Arrange
        using var assembly = LoadFixture();
        var member = DotNetEmitter.GetCandidateMembers(FixtureType(assembly, typeName)).Single(m => m.Name == memberName);
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());

        // Act
        var tableSummary = DotNetEmitter.GetMemberSummary(member, xmlDocs, null, multiLine: false);
        var pageSummary = DotNetEmitter.GetMemberSummary(member, xmlDocs, null, multiLine: true);

        // Assert
        Assert.Equal(expected, tableSummary);
        Assert.Equal(expected, pageSummary);
    }

    /// <summary>
    ///     Validates that a record's type page lists the synthesized <c>Deconstruct</c> and <c>Equals</c> with
    ///     their standard summaries, documents <c>==</c> and <c>!=</c> on the operators page, and writes no page
    ///     for a hidden synthesized member.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_Record_ListsSynthesizedMembers()
    {
        // Arrange / Act
        var rows = Rows("ListedPoint");

        // Assert: the rows link to the members' pages and carry the standard summaries
        Assert.Contains(rows, r => r[0] == "[Deconstruct(out int X, out int Y)](ListedPoint/Deconstruct.md)" && r[^1] == "Deconstructs the `ListedPoint` record into its positional parameters.");
        Assert.Contains(rows, r => r[0] == "[Equals(ListedPoint? other)](ListedPoint/Equals.md)" && r[^1] == "Returns whether this `ListedPoint` record and `other` have equal values.");
        Assert.Contains(rows, r => r[0] == "[Operators](ListedPoint/operators.md)");

        // Assert: the member pages show the synthesized declarations, the operators with their summaries
        Assert.Equal(["public void Deconstruct(out int X, out int Y)"], Signatures("ListedPoint/Deconstruct"));
        Assert.Equal(["public virtual bool Equals(ListedPoint? other)"], Signatures("ListedPoint/Equals"));
        Assert.Equal(
            ["public static bool operator ==(ListedPoint? left, ListedPoint? right)", "public static bool operator !=(ListedPoint? left, ListedPoint? right)"],
            Signatures("ListedPoint/operators"));
        var operatorParagraphs = Page("ListedPoint/operators").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("Returns whether two `ListedPoint` records have equal values.", operatorParagraphs);
        Assert.Contains("Returns whether two `ListedPoint` records have different values.", operatorParagraphs);

        // Assert: no hidden synthesized member has a page or a row
        var pages = Gradual.Value.Writers.Keys.Where(k => k.StartsWith($"{Folder}/ListedPoint/", StringComparison.Ordinal)).ToList();
        Assert.Equal(
            new[] { "Deconstruct", "Equals", "ListedPoint", "X", "Y", "operators" }.Select(p => $"{Folder}/ListedPoint/{p}").Order(StringComparer.Ordinal),
            pages.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(rows, r => r[0].Contains("ToString", StringComparison.Ordinal) || r[0].Contains("PrintMembers", StringComparison.Ordinal) || r[0].Contains("Clone", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a derived record lists only its own <c>Equals(T)</c> (never the hidden
    ///     <c>Equals(Base)</c> override) and lists its base record's <c>Deconstruct</c> as inherited.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DerivedRecord_InheritsBaseDeconstruct()
    {
        // Arrange / Act
        var rows = Rows("ListedPoint3");

        // Assert: the derived record's own Equals is the only Equals page section
        Assert.Equal(["Equals(ListedPoint3?)"], Headings("ListedPoint3/Equals"));

        // Assert: the base record's Deconstruct is listed as an inherited method
        Assert.Contains(rows, r => r.Length == 2 && r[0] == "Deconstruct" && r[1] == "Method");
        Assert.DoesNotContain(rows, r => r.Length == 2 && r[0] is "Equals" or "ToString" or "GetHashCode" or "PrintMembers");
    }

    /// <summary>
    ///     Validates that a record's user-declared overloads of the record pattern's member names are listed
    ///     like any other member, next to the listed synthesized members, while the synthesized
    ///     <c>ToString()</c>, <c>PrintMembers(StringBuilder)</c>, <c>GetHashCode()</c>, and
    ///     <c>Equals(object)</c> stay hidden.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetCandidateMembers_RecordWithUserDeclaredOverloads_ListsOverloads()
    {
        // Arrange
        using var assembly = LoadFixture();
        var type = FixtureType(assembly, "OverloadingBaseRecord");

        // Act
        var members = DotNetEmitter.GetCandidateMembers(type).Select(DotNetEmitter.GetMemberDisplayName).OrderBy(n => n, StringComparer.Ordinal);

        // Assert
        string[] expected =
        [
            "OverloadingBaseRecord(int)",
            "Value",
            "Deconstruct(out int)",
            "Equals(OverloadingBaseRecord?)",
            "operator !=(OverloadingBaseRecord?, OverloadingBaseRecord?)",
            "operator ==(OverloadingBaseRecord?, OverloadingBaseRecord?)",
            "Equals(string?)",
            "PrintMembers(StringBuilder, int)",
            "Deconstruct(out int, out string)",
            "ToString(string)",
            "GetHashCode(int)",
        ];
        Assert.Equal(expected.OrderBy(n => n, StringComparer.Ordinal), members);
    }

    /// <summary>
    ///     Validates that a derived record lists its base record's user-declared overloads of the record
    ///     pattern's member names (and a base's <c>sealed override ToString()</c>, which the derived record
    ///     does not synthesize) as inherited, while the synthesized <c>EqualityContract</c> stays hidden.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DerivedRecord_InheritsUserDeclaredOverloads()
    {
        // Arrange / Act
        var baseRows = Rows("OverloadingBaseRecord");
        var derivedRows = Rows("OverloadingDerivedRecord");
        var sealedRows = Rows("SealedToStringDerivedRecord");

        // Assert: the base record's own page links the overloads
        Assert.Contains(baseRows, r => r[0] == "[Equals (2 overloads)](OverloadingBaseRecord/Equals.md)");
        Assert.Contains(baseRows, r => r[0] == "[Deconstruct (2 overloads)](OverloadingBaseRecord/Deconstruct.md)");
        Assert.Contains(baseRows, r => r[0] == "[protected PrintMembers(StringBuilder builder, int indent)](OverloadingBaseRecord/PrintMembers.md)");
        Assert.Contains(baseRows, r => r[0] == "[ToString(string format)](OverloadingBaseRecord/ToString.md)");
        Assert.Contains(baseRows, r => r[0] == "[GetHashCode(int seed)](OverloadingBaseRecord/GetHashCode.md)");

        // Assert: the derived record lists the overloads as inherited methods
        foreach (var name in new[] { "Deconstruct", "Equals", "GetHashCode", "PrintMembers", "ToString" })
        {
            Assert.Contains(derivedRows, r => r.Length == 2 && r[0] == name && r[1] == "Method");
        }

        Assert.Contains(derivedRows, r => r.Length == 2 && r[0] == "Value" && r[1] == "Property");
        Assert.DoesNotContain(derivedRows, r => r.Length == 2 && r[0] == "EqualityContract");

        // Assert: a base's sealed ToString override is inherited, because the derived record synthesizes none
        Assert.Contains(sealedRows, r => r.Length == 2 && r[0] == "ToString" && r[1] == "Method");
    }

    /// <summary>
    ///     Validates that a record derived from a constructed generic record lists the base's
    ///     <c>Deconstruct</c> and positional properties as inherited, but not the base's synthesized
    ///     <c>Equals(Base)</c>, which the derived record's <c>Equals(Base&lt;int&gt;)</c> overrides under a
    ///     different metadata signature.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DerivedFromGenericRecord_HidesSynthesizedEquals()
    {
        // Arrange / Act
        var rows = Rows("ListedIntPair");

        // Assert: the base's Deconstruct and positional properties are inherited
        Assert.Contains(rows, r => r.Length == 2 && r[0] == "Deconstruct" && r[1] == "Method");
        Assert.Contains(rows, r => r.Length == 2 && r[0] == "First" && r[1] == "Property");
        Assert.Contains(rows, r => r.Length == 2 && r[0] == "Second" && r[1] == "Property");

        // Assert: no synthesized equality or printing member of the base is inherited
        Assert.DoesNotContain(rows, r => r.Length == 2 && r[0] is "Equals" or "ToString" or "GetHashCode" or "PrintMembers" or "EqualityContract");
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs</c> never reports a listed synthesized record member, which C#
    ///     offers no place to document.
    /// </summary>
    [Fact]
    public void DocumentationCoverageChecker_Check_RecordSynthesizedMembers_NotReported()
    {
        // Arrange: only the records of the listing fixture are scanned
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var records = new[] { "ListedPoint", "ListedPoint3", "ListedPair`1", "ListedValue", "ListedMutable", "HandWrittenRecord", "FieldBackedRecord" }
            .Select(n => $"{Namespace}.{n}")
            .ToHashSet(StringComparer.Ordinal);
        var excludePatterns = assembly.MainModule.Types
            .Where(t => !t.IsNested)
            .Select(t => t.FullName.Replace('/', '.'))
            .Where(n => !records.Contains(n))
            .ToList();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());

        // Act
        var result = DocumentationCoverageChecker.Check(assembly, xmlDocs, ApiVisibility.All, includeObsolete: true, excludePatterns);

        // Assert
        Assert.DoesNotContain(
            result.UndocumentedItems,
            i => i.DisplayName.Contains("Deconstruct", StringComparison.Ordinal) ||
                 i.DisplayName.Contains("Equals", StringComparison.Ordinal) ||
                 i.DisplayName.Contains("operator", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates the standard one-sentence descriptions of the parameters of the listed synthesized record
    ///     members: each <c>Deconstruct</c> <c>out</c> parameter names its backing property (inherited or
    ///     declared) or field, and the <c>Equals(T)</c> and operator parameters name the record.
    /// </summary>
    /// <param name="typeName">The metadata name of the record.</param>
    /// <param name="memberName">The metadata name of the member.</param>
    /// <param name="parameterName">The name of the parameter.</param>
    /// <param name="expected">The exact expected description.</param>
    [Theory]
    [InlineData("ListedPoint", "Deconstruct", "X", "When this method returns, contains the value of the `X` property.")]
    [InlineData("ListedPoint", "Deconstruct", "Y", "When this method returns, contains the value of the `Y` property.")]
    [InlineData("ListedPoint3", "Deconstruct", "X", "When this method returns, contains the value of the `X` property.")]
    [InlineData("ListedPoint3", "Deconstruct", "Z", "When this method returns, contains the value of the `Z` property.")]
    [InlineData("ListedPair`1", "Deconstruct", "First", "When this method returns, contains the value of the `First` property.")]
    [InlineData("ListedValue", "Deconstruct", "A", "When this method returns, contains the value of the `A` property.")]
    [InlineData("ListedMutable", "Deconstruct", "B", "When this method returns, contains the value of the `B` property.")]
    [InlineData("FieldBackedRecord", "Deconstruct", "Value", "When this method returns, contains the value of the `Value` field.")]
    [InlineData("ListedPoint", "Equals", "other", "The `ListedPoint` record to compare with this record.")]
    [InlineData("ListedPair`1", "Equals", "other", "The `ListedPair<T>` record to compare with this record.")]
    [InlineData("ListedValue", "Equals", "other", "The `ListedValue` record struct to compare with this record struct.")]
    [InlineData("ListedPoint", "op_Equality", "left", "The first `ListedPoint` record to compare.")]
    [InlineData("ListedPoint", "op_Equality", "right", "The second `ListedPoint` record to compare.")]
    [InlineData("ListedMutable", "op_Inequality", "right", "The second `ListedMutable` record struct to compare.")]
    public void DotNetEmitter_GetParameterDescription_RecordSynthesizedParameters_StandardDescriptions(
        string typeName, string memberName, string parameterName, string expected)
    {
        // Arrange
        using var assembly = LoadFixture();
        var member = (MethodDefinition)DotNetEmitter.GetCandidateMembers(FixtureType(assembly, typeName)).Single(m => m.Name == memberName);
        var parameter = member.Parameters.Single(p => p.Name == parameterName);
        var paramDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc()).GetParams(DotNetEmitter.BuildMemberId(member));

        // Act
        var description = DotNetEmitter.GetParameterDescription(member, parameter, paramDocs);

        // Assert
        Assert.Equal(expected, description);
    }

    /// <summary>
    ///     Validates that a parameter's own <c>&lt;param&gt;</c> text wins, shown here for a record's
    ///     user-declared <c>Deconstruct</c> overload.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetParameterDescription_DocumentedParameter_UsesDocumentation()
    {
        // Arrange
        using var assembly = LoadFixture();
        var member = FixtureType(assembly, "HandWrittenRecord").Methods.Single(m => m.Name == "Deconstruct" && m.Parameters.Count == 2);
        var paramDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc()).GetParams(DotNetEmitter.BuildMemberId(member));

        // Act
        var description = DotNetEmitter.GetParameterDescription(member, member.Parameters[0], paramDocs);

        // Assert
        Assert.Equal("Receives the value.", description);
    }

    /// <summary>
    ///     Validates that an undocumented parameter of an ordinary (not synthesized) member keeps the
    ///     no-description placeholder.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetParameterDescription_UndocumentedOrdinaryParameter_Placeholder()
    {
        // Arrange: the user-declared Deconstruct overload, with its <param> entries withheld
        using var assembly = LoadFixture();
        var member = FixtureType(assembly, "HandWrittenRecord").Methods.Single(m => m.Name == "Deconstruct" && m.Parameters.Count == 2);

        // Act
        var description = DotNetEmitter.GetParameterDescription(member, member.Parameters[0], []);

        // Assert
        Assert.Equal(DotNetEmitter.NoDescriptionPlaceholder, description);
    }

    /// <summary>
    ///     Validates that gradual-disclosure Parameters tables describe the synthesized record members'
    ///     parameters with the standard sentences, on a single member page and on an overload page next to a
    ///     documented overload, and that no parameter of a record's member pages shows the placeholder.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_RecordDeconstruct_DescribesOutParameters()
    {
        // Arrange / Act
        var deconstructRows = Rows("ListedPoint/Deconstruct");
        var overloadRows = Rows("HandWrittenRecord/Deconstruct");
        var recordPageRows = Gradual.Value.Writers
            .Where(w => w.Key.StartsWith($"{Folder}/ListedPoint/", StringComparison.Ordinal))
            .SelectMany(w => w.Value.Operations.OfType<TableOperation>().SelectMany(t => t.Rows))
            .ToList();

        // Assert: the synthesized Deconstruct describes each out parameter
        Assert.Contains(deconstructRows, r => r[0] == "X" && r[^1] == "When this method returns, contains the value of the `X` property.");
        Assert.Contains(deconstructRows, r => r[0] == "Y" && r[^1] == "When this method returns, contains the value of the `Y` property.");

        // Assert: on the overload page the synthesized overload gets the sentence, the documented one its <param>
        Assert.Contains(overloadRows, r => r[0] == "Value" && r[^1] == "When this method returns, contains the value of the `Value` property.");
        Assert.Contains(overloadRows, r => r[0] == "value" && r[^1] == "Receives the value.");

        // Assert: no table cell of the record's member pages shows the placeholder
        Assert.DoesNotContain(recordPageRows, r => r.Contains(DotNetEmitter.NoDescriptionPlaceholder));
    }

    /// <summary>
    ///     Validates that single-file Parameters tables describe the synthesized record members' parameters
    ///     with the standard sentences.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_RecordDeconstruct_DescribesOutParameters()
    {
        // Arrange / Act
        var rows = SingleFile.Value.GetWriter("", "api").Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();

        // Assert
        Assert.Contains(rows, r => r[0] == "X" && r[^1] == "When this method returns, contains the value of the `X` property.");
        Assert.Contains(rows, r => r[0] == "Value" && r[^1] == "When this method returns, contains the value of the `Value` field.");
        Assert.Contains(rows, r => r[0] == "left" && r[^1] == "The first `ListedPoint` record to compare.");
    }

    /// <summary>
    ///     Validates that the single-file Inherited Members table of a derived record lists its base record's
    ///     user-declared overloads of the record pattern's member names.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_DerivedRecord_InheritsUserDeclaredOverloads()
    {
        // Arrange
        var operations = SingleFile.Value.GetWriter("", "api").Operations;
        var start = operations
            .Select((o, i) => (Operation: o, Index: i))
            .Where(e => e.Operation is ParagraphOperation p &&
                        p.Text.StartsWith("**Inherited from ", StringComparison.Ordinal) &&
                        p.Text.Contains("OverloadingBaseRecord", StringComparison.Ordinal))
            .Select(e => e.Index)
            .DefaultIfEmpty(-1)
            .First();
        Assert.True(start >= 0, "Missing the Inherited Members group of OverloadingDerivedRecord");

        // Act
        var rows = operations.Skip(start).OfType<TableOperation>().First().Rows;

        // Assert
        foreach (var name in new[] { "Deconstruct", "Equals", "GetHashCode", "PrintMembers", "ToString" })
        {
            Assert.Contains(rows, r => r.Length == 2 && r[0] == name && r[1] == "Method");
        }

        Assert.DoesNotContain(rows, r => r.Length == 2 && r[0] == "EqualityContract");
    }

    // =========================================================================
    // [Obsolete] markers (N17)
    // =========================================================================

    /// <summary>
    ///     Validates that every obsolete type and member, documented with <c>--include-obsolete</c>, shows the
    ///     source <c>[Obsolete]</c> attribute with its arguments on the first line of its signature, before
    ///     any other line and inside an extension block.
    /// </summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <param name="expected">The exact expected signature, lines joined by <c>" | "</c>.</param>
    [Theory]
    [InlineData("GoneType", "[Obsolete(\"gone\", true)] | public class GoneType")]
    [InlineData("OldCallback", "[Obsolete(\"Use Action.\")] | public delegate void OldCallback()")]
    [InlineData("ListedStatus/Legacy", "[Obsolete(\"Use Current.\")] | public const ListedStatus Legacy = 1")]
    [InlineData("ObsoleteMembers/OldField", "[Obsolete(\"field\")] | public int OldField")]
    [InlineData("ObsoleteMembers/OldStuff", "[Obsolete(\"old\")] | public void OldStuff()")]
    [InlineData("ObsoleteMembers/Bare", "[Obsolete] | public int Bare { get; set; }")]
    [InlineData("ObsoleteMembers/Escaped", "[Obsolete(\"Use \\\"Next\\\" \\\\ later.\\nSee the guide.\")] | public event EventHandler? Escaped")]
    [InlineData("ObsoleteMembers/Diagnosed", "[Obsolete(\"Use Next.\", DiagnosticId = \"AM0001\", UrlFormat = \"https://example.com/{0}\")] | public void Diagnosed()")]
    [InlineData("ObsoleteMembers/Current", "public void Current()")]
    [InlineData("ObsoleteExtensions/Doubled", "extension(ListingReceiver receiver) | { |     [Obsolete(\"Use Twice.\")] |     public int Doubled { get; } | }")]
    [InlineData("ObsoleteExtensions/Reset", "extension(ListingReceiver receiver) | { |     [Obsolete] |     public void Reset() | }")]
    public void DotNetEmitterGradualDisclosure_Emit_IncludeObsolete_SignaturesShowObsoleteAttribute(string key, string expected)
    {
        // Arrange / Act
        var signatures = Signatures(key);

        // Assert
        Assert.Equal(expected, signatures[0]);
    }

    /// <summary>
    ///     Validates that the compiler's protection markers (on a <c>required</c>-members constructor and on a
    ///     <c>ref struct</c>) are never shown as <c>[Obsolete]</c>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildSignatures_CompilerObsoleteMarkers_NotRendered()
    {
        // Arrange
        using var assembly = LoadFixture();
        var holder = FixtureType(assembly, "RequiredHolder");
        var constructor = holder.Methods.Single(m => m.IsConstructor && !m.IsStatic);
        var spanHolder = FixtureType(assembly, "ListedSpanHolder");

        // Act
        var constructorSignature = DotNetEmitter.BuildMemberSignature(constructor, Namespace);
        var spanSignature = DotNetEmitter.BuildTypeSignature(spanHolder, Namespace);

        // Assert: the markers exist in metadata, yet neither signature shows them
        Assert.Contains(constructor.CustomAttributes, a => a.AttributeType.Name == "ObsoleteAttribute");
        Assert.Contains(spanHolder.CustomAttributes, a => a.AttributeType.Name == "ObsoleteAttribute");
        Assert.Equal("public RequiredHolder()", constructorSignature);
        Assert.Equal("public ref struct ListedSpanHolder", spanSignature);
    }

    /// <summary>
    ///     Validates that without <c>--include-obsolete</c> no obsolete type or member is documented, so no
    ///     signature of the fixture namespace shows an <c>[Obsolete]</c> line.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExcludeObsolete_NoObsoleteMarkers()
    {
        // Arrange / Act
        var pages = GradualCurrent.Value.Writers.Where(w => w.Key.StartsWith(Folder + "/", StringComparison.Ordinal)).ToList();

        // Assert
        Assert.DoesNotContain(pages, p => p.Key == $"{Folder}/GoneType");
        Assert.Contains(pages, p => p.Key == $"{Folder}/ObsoleteMembers/Current");
        Assert.DoesNotContain(
            pages.SelectMany(p => p.Value.Operations.OfType<SignatureOperation>()),
            s => s.Code.Contains("[Obsolete", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that single-file output with <c>--include-obsolete</c> shows the <c>[Obsolete]</c> line of
    ///     obsolete types and members too.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_IncludeObsolete_SignaturesShowObsoleteAttribute()
    {
        // Arrange / Act
        var signatures = SingleFile.Value.GetWriter("", "api").Operations.OfType<SignatureOperation>().Select(s => Flatten(s.Code)).ToList();

        // Assert
        Assert.Contains("[Obsolete(\"gone\", true)] | public class GoneType", signatures);
        Assert.Contains("[Obsolete(\"old\")] | public void OldStuff()", signatures);
        Assert.Contains("extension(ListingReceiver receiver) | { |     [Obsolete] |     public void Reset() | }", signatures);
        Assert.Contains("public RequiredHolder()", signatures);
    }

    // =========================================================================
    // Indexer overloads and shared-page anchors (N21)
    // =========================================================================

    /// <summary>
    ///     Validates that each indexer overload has its own display name listing its parameter types, and an
    ///     explicit implementation keeps its interface.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetMemberDisplayName_Indexers_ListParameterTypes()
    {
        // Arrange
        using var assembly = LoadFixture();
        var overloads = FixtureType(assembly, "IndexerOverloads").Properties;
        var single = FixtureType(assembly, "SingleIndexer").Properties.Single();

        // Act
        var names = overloads.Select(DotNetEmitter.GetMemberDisplayName).ToList();

        // Assert
        Assert.Equal(["Item[int]", "Item[int[]]", "Item[string, int]"], names);
        Assert.Equal("Item[string?]", DotNetEmitter.GetMemberDisplayName(single));
    }

    /// <summary>
    ///     Validates that indexer overloads share one page with a distinct heading per overload, that each
    ///     type page row links to its own section, and that a single indexer's page is headed with its
    ///     parameter types.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_IndexerOverloads_DistinctHeadingsAndAnchors()
    {
        // Arrange / Act
        var page = Page("IndexerOverloads/Item");
        var rows = Rows("IndexerOverloads");

        // Assert: one H2 per overload, with ids numbered as the renderer numbers them
        Assert.Equal(["Item", "Item[int] (Property)", "Item[int[]] (Property)", "Item[string, int] (Property)"], Headings("IndexerOverloads/Item"));
        Assert.Equal(["item", "itemint-property", "itemint-property-1", "itemstring-int-property"], HeadingIds(page));

        // Assert: each row links to its own section
        Assert.Contains(rows, r => r[0] == "[Item[int]](IndexerOverloads/Item.md#itemint-property)");
        Assert.Contains(rows, r => r[0] == "[Item[int[]]](IndexerOverloads/Item.md#itemint-property-1)");
        Assert.Contains(rows, r => r[0] == "[Item[string, int]](IndexerOverloads/Item.md#itemstring-int-property)");

        // Assert: a single indexer has its own page, headed with its parameter types
        Assert.Equal("Item[string?]", Headings("SingleIndexer/Item")[0]);
    }

    /// <summary>
    ///     Validates that the cref-link index maps every indexer overload, which share one page, to a section
    ///     anchor that is the id of a heading of the written page, and that no two overloads share an anchor.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildMemberPageIndex_IndexerOverloads_LinkToSectionAnchors()
    {
        // Arrange
        using var assembly = LoadFixture();
        var type = FixtureType(assembly, "IndexerOverloads");

        // Act
        var index = DotNetEmitterGradualDisclosure.BuildMemberPageIndex(type, Folder, _ => true);

        // Assert: every overload links to a distinct section of the shared page, by a heading id of that page
        var ids = HeadingIds(Page("IndexerOverloads/Item"));
        var targets = type.Properties.Select(p => index[DotNetEmitter.BuildMemberId(p)]).ToList();
        Assert.Equal(
            ["itemint-property", "itemint-property-1", "itemstring-int-property"],
            targets.Select(t => t[(t.IndexOf('#') + 1)..]));
        Assert.All(targets, t => Assert.StartsWith($"{Folder}/IndexerOverloads/Item#", t, StringComparison.Ordinal));
        Assert.All(targets, t => Assert.Contains(t[(t.IndexOf('#') + 1)..], ids));
    }

    /// <summary>
    ///     Validates that crefs to indexer overloads are labeled like their headings and link to their own
    ///     sections, and that crefs to synthesized record members link to their pages.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SharedPageCrefs_LinkToOwnSections()
    {
        // Arrange / Act
        var summary = Flatten(Page("ListingCrefHost").Operations.OfType<ParagraphOperation>().ElementAt(1).Text);

        // Assert
        Assert.Contains("[`IndexerOverloads.Item[int]`](IndexerOverloads/Item.md#itemint-property)", summary, StringComparison.Ordinal);
        Assert.Contains("[`IndexerOverloads.Item[int[]]`](IndexerOverloads/Item.md#itemint-property-1)", summary, StringComparison.Ordinal);
        Assert.Contains("[`IndexerOverloads.Item[string, int]`](IndexerOverloads/Item.md#itemstring-int-property)", summary, StringComparison.Ordinal);
        Assert.Contains("[`SingleIndexer.Item[string?]`](SingleIndexer/Item.md)", summary, StringComparison.Ordinal);
        Assert.Contains("[`ListedPoint.Deconstruct(out int, out int)`](ListedPoint/Deconstruct.md)", summary, StringComparison.Ordinal);
        Assert.Contains("[`ListedPoint.operator ==(ListedPoint?, ListedPoint?)`](ListedPoint/operators.md#operator-equals-listedpoint-listedpoint)", summary, StringComparison.Ordinal);
    }

    /// <summary>Validates that single-file output gives each indexer overload its own heading.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_IndexerOverloads_DistinctHeadings()
    {
        // Arrange / Act
        var headings = SingleFile.Value.GetWriter("", "api").Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();

        // Assert
        Assert.Contains("Item[int]", headings);
        Assert.Contains("Item[int[]]", headings);
        Assert.Contains("Item[string, int]", headings);
        Assert.Contains("Item[string?]", headings);
    }
}
