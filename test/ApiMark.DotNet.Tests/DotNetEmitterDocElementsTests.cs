// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Tests for the doc comment elements the listings show (issue #161): a delegate's parameters, return
///     value, and exceptions; static constructors at the <see cref="ApiVisibility.All"/> tier;
///     <c>&lt;seealso&gt;</c> and web links; <c>&lt;value&gt;</c>; and the primary constructor of a derived
///     positional record (fixture <c>DocElementShapes.cs</c>).
/// </summary>
public class DotNetEmitterDocElementsTests
{
    /// <summary>The fixture namespace.</summary>
    private const string Namespace = "ApiMark.DotNet.Fixtures.DocElements";

    /// <summary>The page folder of the fixture namespace.</summary>
    private const string Folder = "ApiMark.DotNet.Fixtures/DocElements";

    /// <summary>The gradual-disclosure output at the All tier, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> Gradual = new(() => Emit(OutputFormat.GradualDisclosure, ApiVisibility.All));

    /// <summary>The gradual-disclosure output at the default tier, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> GradualDefault = new(() => Emit(OutputFormat.GradualDisclosure, ApiVisibility.PublicAndProtected));

    /// <summary>The single-file output at the All tier, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> SingleFile = new(() => Emit(OutputFormat.SingleFile, ApiVisibility.All));

    /// <summary>Emits the fixture assembly.</summary>
    /// <param name="format">The output format.</param>
    /// <param name="visibility">The visibility tier.</param>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory Emit(OutputFormat format, ApiVisibility visibility)
    {
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
            Visibility = visibility,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(options).Parse(new InMemoryContext()).Emit(factory, new EmitConfig { Format = format }, new InMemoryContext());
        return factory;
    }

    /// <summary>Returns a page of an output below the fixture folder.</summary>
    /// <param name="factory">The output.</param>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The page writer.</returns>
    private static InMemoryMarkdownWriter Page(InMemoryMarkdownWriterFactory factory, string key)
    {
        var page = factory.Writers.TryGetValue($"{Folder}/{key}", out var writer) ? writer : null;
        Assert.True(page != null, $"Missing page '{key}'");
        return page!;
    }

    /// <summary>Returns the heading texts of a gradual-disclosure page (All tier), in page order.</summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The heading texts.</returns>
    private static List<string> Headings(string key) =>
        Page(Gradual.Value, key).Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();

    /// <summary>Returns the paragraph texts of a gradual-disclosure page (All tier), in page order.</summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <returns>The paragraph texts.</returns>
    private static List<string> Paragraphs(string key) =>
        Page(Gradual.Value, key).Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();

    /// <summary>Returns every table row of a page.</summary>
    /// <param name="writer">The page.</param>
    /// <returns>The rows of every table, in page order.</returns>
    private static List<string[]> Rows(InMemoryMarkdownWriter writer) =>
        writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();

    /// <summary>Returns the operations of the single-file output (All tier).</summary>
    /// <returns>The operations of <c>api.md</c>.</returns>
    private static IReadOnlyList<object> SingleFileOperations() =>
        SingleFile.Value.GetWriter("", "api").Operations.Cast<object>().ToList();

    /// <summary>
    ///     Returns the single-file operations of one type's section: from its heading to the next heading
    ///     at the same level.
    /// </summary>
    /// <param name="typeHeading">The type's heading text.</param>
    /// <returns>The operations of the section, heading included.</returns>
    private static List<object> SingleFileSection(string typeHeading)
    {
        var operations = SingleFileOperations();
        var start = operations.ToList().FindIndex(o => o is HeadingOperation h && h.Text == typeHeading);
        Assert.True(start >= 0, $"Missing single-file section '{typeHeading}'");
        var level = ((HeadingOperation)operations[start]).Level;
        var section = new List<object> { operations[start] };
        section.AddRange(operations.Skip(start + 1).TakeWhile(o => o is not HeadingOperation h || h.Level > level));
        return section;
    }

    /// <summary>Loads the fixture assembly.</summary>
    /// <returns>The assembly definition; the caller disposes it.</returns>
    private static AssemblyDefinition LoadFixture() => AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());

    /// <summary>Returns a fixture type of the doc-elements namespace.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="name">The metadata name of the type.</param>
    /// <returns>The type definition.</returns>
    private static TypeDefinition FixtureType(AssemblyDefinition assembly, string name) =>
        assembly.MainModule.GetType($"{Namespace}.{name}");

    // =========================================================================
    // Delegates (N1)
    // =========================================================================

    /// <summary>
    ///     Validates that a delegate page documents the delegate's parameters, return value, and
    ///     exceptions in Parameters, Returns, and Exceptions sections after its Type Parameters.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DelegatePage_ListsParametersReturnsAndExceptions()
    {
        // Arrange
        var page = Page(Gradual.Value, "DocHandler{1}");

        // Act
        var headings = Headings("DocHandler{1}");
        var rows = Rows(page);
        var paragraphs = Paragraphs("DocHandler{1}");

        // Assert
        Assert.Equal(["DocHandler\\<T\\>", "Type Parameters", "Parameters", "Returns", "Exceptions"], headings);
        Assert.Contains(rows, r => r.SequenceEqual(["value", "T", "The value to handle."]));
        Assert.Contains("`true` when the value was handled.", paragraphs);
        Assert.Contains(rows, r => r[0] == "ArgumentNullException" && r[1] == "Thrown when `value` is null.");
    }

    /// <summary>
    ///     Validates that a delegate's <c>ref</c> and <c>params</c> parameters are listed with their
    ///     keywords and descriptions, and its by-reference return value is documented.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_RefDelegate_ListsRefAndParamsParameters()
    {
        // Arrange
        var page = Page(Gradual.Value, "DocRefDelegate");

        // Act
        var rows = Rows(page);

        // Assert
        Assert.Equal(["DocRefDelegate", "Parameters", "Returns"], Headings("DocRefDelegate"));
        Assert.Contains(rows, r => r.SequenceEqual(["slot", "ref int", "The slot to read."]));
        Assert.Contains(rows, r => r.SequenceEqual(["rest", "params object?[]", "Additional arguments."]));
        Assert.Contains("A reference to the slot.", Paragraphs("DocRefDelegate"));
    }

    /// <summary>
    ///     Validates that a delegate page whose parameter type comes from another assembly lists it in
    ///     an External Types section, as a member page does.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DelegateWithExternalParameterType_ListsExternalTypes()
    {
        // Arrange
        var page = Page(Gradual.Value, "DocExternalCallback");

        // Act
        var headings = Headings("DocExternalCallback");
        var rows = Rows(page);

        // Assert
        Assert.Equal(["DocExternalCallback", "Parameters", "External Types"], headings);
        Assert.Contains(rows, r => r[0] == "source" && r[2] == "The external source.");
        Assert.Contains(rows, r => r[0].Contains("ExternalBaseClass", StringComparison.Ordinal) && r[1].Contains("ApiMark.DotNet.Fixtures.External", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the single-file section of a delegate documents its parameters, return value,
    ///     and exceptions like a member section: a Parameters table, a <c>**Returns:**</c> line, and an
    ///     Exceptions table, without headings of their own.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_Delegate_ListsParametersReturnsAndExceptions()
    {
        // Arrange
        var section = SingleFileSection("DocHandler\\<T\\>");

        // Act
        var rows = section.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        var paragraphs = section.OfType<ParagraphOperation>().Select(p => p.Text).ToList();

        // Assert
        Assert.Single(section.OfType<HeadingOperation>());
        Assert.Contains(rows, r => r.SequenceEqual(["value", "T", "The value to handle."]));
        Assert.Contains("**Returns:** `true` when the value was handled.", paragraphs);
        Assert.Contains(rows, r => r[0] == "ArgumentNullException" && r[1] == "Thrown when `value` is null.");
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.GetDocumentedParameters"/> returns a delegate's
    ///     <c>Invoke</c> parameters with <c>Invoke</c> as the nullable-context owner, and nothing for a
    ///     type that is not a delegate.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetDocumentedParameters_Delegate_ReturnsInvokeParameters()
    {
        // Arrange
        using var assembly = LoadFixture();
        var handler = FixtureType(assembly, "DocRefDelegate");
        var widget = FixtureType(assembly, "DocWidget");

        // Act
        var (parameters, owner) = DotNetEmitter.GetDocumentedParameters(handler);
        var (widgetParameters, widgetOwner) = DotNetEmitter.GetDocumentedParameters(widget);

        // Assert
        Assert.Equal(["slot", "rest"], parameters.Select(p => p.Name));
        Assert.Equal("Invoke", ((MethodDefinition)owner).Name);
        Assert.Empty(widgetParameters);
        Assert.Same(widget, widgetOwner);
    }

    // =========================================================================
    // Static constructors (N10)
    // =========================================================================

    /// <summary>
    ///     Validates that at the All tier a documented static constructor is listed after the instance
    ///     constructor on the constructors' shared page, headed and declared <c>static Type()</c>, with
    ///     its summary.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_StaticConstructorAtAllTier_ListedWithConstructors()
    {
        // Arrange
        var typePage = Page(Gradual.Value, "DocWidget");
        var ctorPage = Page(Gradual.Value, "DocWidget/DocWidget");

        // Act
        var typeRows = Rows(typePage);
        var signatures = ctorPage.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains(typeRows, r => r[0] == "[DocWidget (2 overloads)](DocWidget/DocWidget.md)");
        Assert.Equal(["DocWidget", "DocWidget()", "static DocWidget()"], Headings("DocWidget/DocWidget"));
        Assert.Equal(["public DocWidget()", "static DocWidget()"], signatures);
        Assert.Contains("Initializes the shared state of the widget type.", Paragraphs("DocWidget/DocWidget"));
    }

    /// <summary>
    ///     Validates that an undocumented static constructor is listed at the All tier with the
    ///     no-description placeholder, while the static constructor the compiler synthesizes for a static
    ///     field initializer is never listed.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_UndocumentedAndSynthesizedStaticConstructors_ListedOnlyWhenDeclared()
    {
        // Arrange
        var undocumented = Page(Gradual.Value, "DocUndocumentedStatic");
        var implicitStatic = Page(Gradual.Value, "DocImplicitStatic");

        // Act
        var undocumentedRows = Rows(undocumented);
        var implicitRows = Rows(implicitStatic);

        // Assert
        Assert.Contains(undocumentedRows, r => r[0] == "[DocUndocumentedStatic (2 overloads)](DocUndocumentedStatic/DocUndocumentedStatic.md)");
        Assert.Equal(["DocUndocumentedStatic", "DocUndocumentedStatic()", "static DocUndocumentedStatic()"], Headings("DocUndocumentedStatic/DocUndocumentedStatic"));
        Assert.Equal(DotNetEmitter.NoDescriptionPlaceholder, Paragraphs("DocUndocumentedStatic/DocUndocumentedStatic")[^1]);
        Assert.DoesNotContain(implicitRows, r => r[0].Contains("static DocImplicitStatic", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that below the All tier a static constructor, which is always private, is not
    ///     listed.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_StaticConstructorBelowAllTier_NotListed()
    {
        // Arrange
        var typePage = Page(GradualDefault.Value, "DocWidget");

        // Act
        var rows = Rows(typePage);

        // Assert
        Assert.Contains(rows, r => r[0] == "[DocWidget()](DocWidget/DocWidget.md)");
        Assert.DoesNotContain(rows, r => r[0].Contains("static DocWidget", StringComparison.Ordinal));
        Assert.DoesNotContain(Rows(Page(GradualDefault.Value, "DocUndocumentedStatic")), r => r[0].Contains("static DocUndocumentedStatic", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the single-file output at the All tier lists a static constructor after the
    ///     instance constructor, with its heading, signature, and summary.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_StaticConstructorAtAllTier_Listed()
    {
        // Arrange
        var section = SingleFileSection("DocWidget");

        // Act
        var headings = section.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        var signatures = section.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.True(headings.IndexOf("DocWidget()") < headings.IndexOf("static DocWidget()"));
        Assert.Contains("static DocWidget()", signatures);
        Assert.Contains(section.OfType<ParagraphOperation>(), p => p.Text.Contains("- **static DocWidget()**: Initializes the shared state of the widget type.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a static constructor is declared, named, and labeled <c>static Type()</c>, without
    ///     the <c>private</c> its metadata carries, and is a candidate member only when written in source.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_StaticConstructor_ReadsStaticTypeName()
    {
        // Arrange
        using var assembly = LoadFixture();
        var widget = FixtureType(assembly, "DocWidget");
        var implicitStatic = FixtureType(assembly, "DocImplicitStatic");
        var cctor = widget.Methods.Single(m => m.Name == DotNetEmitter.StaticConstructorMethodName);
        var synthesized = implicitStatic.Methods.Single(m => m.Name == DotNetEmitter.StaticConstructorMethodName);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(cctor, Namespace);
        var displayName = DotNetEmitter.GetMemberDisplayName(cctor);
        var rowName = DotNetEmitter.GetMemberRowName(cctor);

        // Assert
        Assert.Equal("static DocWidget()", signature);
        Assert.Equal("static DocWidget()", displayName);
        Assert.Equal("static DocWidget()", rowName);
        Assert.True(DotNetEmitter.IsDeclaredStaticConstructor(cctor));
        Assert.False(DotNetEmitter.IsDeclaredStaticConstructor(synthesized));
        Assert.Contains(cctor, DotNetEmitter.GetCandidateMembers(widget));
        Assert.DoesNotContain(synthesized, DotNetEmitter.GetCandidateMembers(implicitStatic));
    }

    // =========================================================================
    // See also and web links (N11)
    // =========================================================================

    /// <summary>
    ///     Validates that a type page closes its description with a <c>**See also:**</c> line listing the
    ///     type's <c>&lt;seealso&gt;</c> references in order: a linked cref, a titled web link, and a web
    ///     link labeled with its URL whose parentheses and space are percent-encoded.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SeeAlso_LinksCrefAndHref()
    {
        // Arrange
        var paragraphs = Paragraphs("DocWidget");

        // Act
        var seeAlso = paragraphs.Single(p => p.StartsWith("**See also:**", StringComparison.Ordinal));

        // Assert
        Assert.Equal(
            "**See also:** [`DocHandler<T>`](DocHandler{1}.md), [Online docs](https://example.com/docs), [https://example.com/a(b) c](https://example.com/a%28b%29%20c)",
            seeAlso);
        Assert.Equal("**See also:** [`DocWidget`](DocWidget.md)", Paragraphs("DocHandler{1}").Single(p => p.StartsWith("**See also:**", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Validates that a member page ends with its <c>**See also:**</c> line, after the summary, and that
    ///     an HTML anchor in the summary becomes a Markdown link.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_MemberSeeAlsoAndAnchor_RenderLinks()
    {
        // Arrange
        var paragraphs = Paragraphs("DocWidget/Run");

        // Act
        var summary = paragraphs[1];
        var last = paragraphs[^1];

        // Assert
        Assert.Equal("Runs the widget; see [the run guide](https://example.com/run).", summary);
        Assert.StartsWith("**See also:** [`DocWidget.Count`](", last, StringComparison.Ordinal);
        Assert.EndsWith(", [https://example.com/run](https://example.com/run)", last, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the single-file output writes the same <c>**See also:**</c> lines, with the cref
    ///     as a plain code span and the web links kept.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_SeeAlso_CodeSpanAndHref()
    {
        // Arrange
        var section = SingleFileSection("DocWidget");

        // Act
        var seeAlso = section.OfType<ParagraphOperation>().Select(p => p.Text).Where(p => p.StartsWith("**See also:**", StringComparison.Ordinal)).ToList();

        // Assert
        Assert.Contains("**See also:** `DocHandler<T>`, [Online docs](https://example.com/docs), [https://example.com/a(b) c](https://example.com/a%28b%29%20c)", seeAlso);
        Assert.Contains("**See also:** `DocWidget.Count`, [https://example.com/run](https://example.com/run)", seeAlso);
    }

    // =========================================================================
    // Value (N12)
    // =========================================================================

    /// <summary>
    ///     Validates that a property page and an indexer section document the <c>&lt;value&gt;</c> text in
    ///     a <c>**Value:**</c> line, with a web link in it kept.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_PropertyValue_RendersValueLine()
    {
        // Arrange
        var count = Paragraphs("DocWidget/Count");
        var item = Paragraphs("DocWidget/Item");

        // Act
        var countValue = count.Single(p => p.StartsWith("**Value:**", StringComparison.Ordinal));
        var itemValue = item.Single(p => p.StartsWith("**Value:**", StringComparison.Ordinal));

        // Assert
        Assert.Equal("**Value:** The number of items; see [the count docs](https://example.com/count).", countValue);
        Assert.Equal("**Value:** The item at `index`.", itemValue);
    }

    /// <summary>Validates that the single-file output writes the <c>**Value:**</c> lines too.</summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_PropertyValue_RendersValueLine()
    {
        // Arrange
        var section = SingleFileSection("DocWidget");

        // Act
        var paragraphs = section.OfType<ParagraphOperation>().Select(p => p.Text).ToList();

        // Assert
        Assert.Contains("**Value:** The number of items; see [the count docs](https://example.com/count).", paragraphs);
        Assert.Contains("**Value:** The item at `index`.", paragraphs);
    }

    // =========================================================================
    // Derived record primary constructors (N19)
    // =========================================================================

    /// <summary>
    ///     Validates that the primary constructor of a derived positional record, whose inherited
    ///     positional parameters map to its base record's properties, is described with the standard
    ///     sentence instead of the copied type summary.
    /// </summary>
    /// <param name="typeName">The full metadata name of the derived record.</param>
    /// <param name="displayName">The record's display name.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.DocElements.DocPoint3", "DocPoint3")]
    [InlineData("ApiMark.DotNet.Fixtures.Listing.ListedPoint3", "ListedPoint3")]
    public void DotNetEmitter_GetMemberSummary_DerivedRecordPrimaryConstructor_UsesStandardSummary(string typeName, string displayName)
    {
        // Arrange
        using var assembly = LoadFixture();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var ctor = assembly.MainModule.GetType(typeName).Methods.Single(m => m.Name == DotNetEmitter.ConstructorMethodName && m.Parameters.Count == 3);

        // Act
        var isPrimary = DotNetEmitter.IsRecordPrimaryConstructor(ctor);
        var summary = DotNetEmitter.GetMemberSummary(ctor, xmlDocs, null, multiLine: false);

        // Assert
        Assert.True(isPrimary);
        Assert.Equal($"Initializes a new instance of the `{displayName}` record.", summary);
    }

    /// <summary>
    ///     Validates end to end that the gradual page and the single-file section of a derived record's
    ///     primary constructor show the standard sentence.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DerivedRecordPrimaryConstructor_UsesStandardSummary()
    {
        // Arrange
        const string Expected = "Initializes a new instance of the `DocPoint3` record.";

        // Act
        var gradual = Paragraphs("DocPoint3/DocPoint3");
        var single = SingleFileSection("DocPoint3").OfType<ParagraphOperation>().Select(p => p.Text).ToList();

        // Assert
        Assert.Equal(Expected, gradual[1]);
        Assert.Contains(Expected, single);
        Assert.DoesNotContain("A three-dimensional point.", gradual);
    }

    /// <summary>
    ///     Validates the signal <see cref="DotNetEmitter.IsRecordPrimaryConstructor"/> relies on: the compiler
    ///     marks the <c>Deconstruct</c> it synthesizes for a positional record — base and derived record
    ///     classes, generic records, and readonly and mutable record structs — with
    ///     <c>CompilerGeneratedAttribute</c>, its <c>out</c> parameters match the primary constructor's, and the
    ///     constructor is recognized as primary.
    /// </summary>
    /// <param name="typeName">The full metadata name of the positional record.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.DocElements.DocPoint")]
    [InlineData("ApiMark.DotNet.Fixtures.DocElements.DocPoint3")]
    [InlineData("ApiMark.DotNet.Fixtures.Listing.ListedPoint")]
    [InlineData("ApiMark.DotNet.Fixtures.Listing.ListedPoint3")]
    [InlineData("ApiMark.DotNet.Fixtures.Listing.ListedPair`1")]
    [InlineData("ApiMark.DotNet.Fixtures.Listing.ListedValue")]
    [InlineData("ApiMark.DotNet.Fixtures.Listing.ListedMutable")]
    [InlineData("ApiMark.DotNet.Fixtures.RecordConstructors.Base")]
    public void DotNetEmitter_IsRecordPrimaryConstructor_PositionalRecord_MatchesCompilerGeneratedDeconstruct(string typeName)
    {
        // Arrange
        using var assembly = LoadFixture();
        var type = assembly.MainModule.GetType(typeName);
        var deconstruct = type.Methods.Single(m => m.Name == "Deconstruct");
        var ctor = type.Methods.Single(m =>
            m.Name == DotNetEmitter.ConstructorMethodName && !m.IsStatic &&
            m.Parameters.Select(p => p.Name).SequenceEqual(deconstruct.Parameters.Select(p => p.Name)));

        // Act
        var isPrimary = DotNetEmitter.IsRecordPrimaryConstructor(ctor);

        // Assert
        Assert.True(DotNetEmitter.IsCompilerGenerated(deconstruct));
        Assert.All(deconstruct.Parameters, p => Assert.True(p.IsOut));
        Assert.True(isPrimary);
    }

    /// <summary>
    ///     Validates that a hand-written <c>Deconstruct</c> carries no <c>CompilerGeneratedAttribute</c> and so
    ///     never marks a constructor as primary, while the record's synthesized one still does.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsRecordPrimaryConstructor_HandWrittenDeconstruct_IsNotCompilerGenerated()
    {
        // Arrange
        using var assembly = LoadFixture();
        var type = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.Listing.HandWrittenRecord");
        var handWritten = type.Methods.Single(m => m.Name == "Deconstruct" && m.Parameters.Count == 2);
        var synthesized = type.Methods.Single(m => m.Name == "Deconstruct" && m.Parameters.Count == 1);
        var ctor = type.Methods.Single(m =>
            m.Name == DotNetEmitter.ConstructorMethodName && m.Parameters.Count == 1 &&
            m.Parameters[0].ParameterType.FullName == "System.Int32");

        // Act
        var isPrimary = DotNetEmitter.IsRecordPrimaryConstructor(ctor);

        // Assert
        Assert.False(DotNetEmitter.IsCompilerGenerated(handWritten));
        Assert.True(DotNetEmitter.IsCompilerGenerated(synthesized));
        Assert.True(isPrimary);
    }

    /// <summary>
    ///     Validates that the hand-written constructor of a non-positional record derived from a positional
    ///     one is not a primary constructor, although its parameter names match inherited properties and an
    ///     inherited synthesized <c>Deconstruct</c> matches it, and keeps its own summary even when that text
    ///     equals the type summary; the other non-primary constructors of records are not recognized either.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetMemberSummary_NonPositionalDerivedRecordConstructor_KeepsOwnSummary()
    {
        // Arrange
        using var assembly = LoadFixture();
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var derived = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.RecordConstructors.Derived");
        var ctor = derived.Methods.Single(m => m.Name == DotNetEmitter.ConstructorMethodName && m.Parameters.Count == 1 &&
                                               m.Parameters[0].Name == "X");
        var explicitCtor = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.RecordWithExplicitConstructor").Methods
            .Single(m => m.Name == DotNetEmitter.ConstructorMethodName && m.Parameters.Count == 1 && m.Parameters[0].Name == "value");
        var extraCtor = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.RecordWithExtraConstructor").Methods
            .Single(m => m.Name == DotNetEmitter.ConstructorMethodName && m.Parameters.Count == 1 && m.Parameters[0].Name == "id");

        // Act
        var isPrimary = DotNetEmitter.IsRecordPrimaryConstructor(ctor);
        var summary = DotNetEmitter.GetMemberSummary(ctor, xmlDocs, null, multiLine: false);
        var gradual = Gradual.Value.Writers["ApiMark.DotNet.Fixtures/RecordConstructors/Derived/Derived"].Operations
            .OfType<ParagraphOperation>().Select(p => p.Text).ToList();

        // Assert
        Assert.DoesNotContain(derived.Methods, m => m.Name == "Deconstruct");
        Assert.False(isPrimary);
        Assert.Equal("Own summary.", summary);
        Assert.Contains("Own summary.", gradual);
        Assert.DoesNotContain("Initializes a new instance of the `Derived` record.", gradual);
        Assert.False(DotNetEmitter.IsRecordPrimaryConstructor(explicitCtor));
        Assert.False(DotNetEmitter.IsRecordPrimaryConstructor(extraCtor));
    }
}
