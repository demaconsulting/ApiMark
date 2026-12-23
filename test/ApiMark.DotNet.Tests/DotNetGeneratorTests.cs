using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Integration tests for <see cref="DotNetGenerator"/>.</summary>
public partial class DotNetGeneratorTests
{
    private static readonly string[] NamespaceTableHeaders = ["Namespace", "Types", "Key Types", "Description"];

    /// <summary>Matches a Markdown link to a page, with an optional anchor.</summary>
    [GeneratedRegex(@"\]\(([^)]+\.md)(#[^)]*)?\)")]
    private static partial Regex PageLinkPattern();

    /// <summary>Expected headers for the Constructors table — Member and Description only (no Returns column).</summary>
    private static readonly string[] ConstructorTableHeaders = ["Member", "Description"];

    /// <summary>Expected headers for the Properties table — Member, Type, and Description.</summary>
    private static readonly string[] PropertyTableHeaders = ["Member", "Type", "Description"];

    /// <summary>Expected headers for the Methods table — Member, Returns, and Description.</summary>
    private static readonly string[] MethodTableHeaders = ["Member", "Returns", "Description"];

    /// <summary>The nested types declared (directly or deeper) in the <c>NestedFilterOuter</c> fixture, as page paths.</summary>
    private static readonly string[] NestedFilterPages = ["Inner", "Inner/Deeper", "NestedRef", "OldNested", "OldNestedRef"];

    /// <summary>Flattens every piece of text a recorded Markdown operation would write, for content scans.</summary>
    /// <param name="operation">The recorded operation.</param>
    /// <returns>All text carried by the operation, newline-joined.</returns>
    private static string OperationText(MarkdownOperation operation) => operation switch
    {
        HeadingOperation h => h.Text,
        SignatureOperation s => s.Code,
        ParagraphOperation p => p.Text,
        TableOperation t => string.Join('\n', t.Headers.Concat(t.Rows.SelectMany(r => r))),
        CodeBlockOperation c => c.Code,
        LinkOperation l => $"{l.Text}\n{l.RelativePath}",
        _ => string.Empty,
    };

    /// <summary>
    ///     Builds a <see cref="DotNetGeneratorOptions"/> pointing at the fixture assembly
    ///     with the specified visibility and obsolete settings.
    /// </summary>
    /// <param name="visibility">Which members to include in generated output.</param>
    /// <param name="includeObsolete">Whether to include obsolete members.</param>
    /// <param name="excludePatterns">Wildcard patterns for namespaces/types to exclude.</param>
    /// <returns>A fully configured <see cref="DotNetGeneratorOptions"/>.</returns>
    private static DotNetGeneratorOptions BuildOptions(
        ApiVisibility visibility = ApiVisibility.Public,
        bool includeObsolete = false,
        IReadOnlyList<string>? excludePatterns = null)
    {
        return new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
            Visibility = visibility,
            IncludeObsolete = includeObsolete,
            ExcludePatterns = excludePatterns ?? [],
        };
    }

    /// <summary>Validates that <see cref="DotNetGenerator.Parse"/> throws <see cref="FileNotFoundException"/> when the XML doc file is missing.</summary>
    [Fact]
    public void DotNetGenerator_Generate_XmlDocMissing_ThrowsFileNotFoundException()
    {
        // Arrange
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = "/nonexistent/path.xml",
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act / Assert
        Assert.Throws<FileNotFoundException>(() => generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext()));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.Parse"/> succeeds instead of throwing
    ///     <c>Mono.Cecil.Cil.SymbolsNotMatchingException</c> when a PDB file is present next to the
    ///     assembly but does not correspond to it (e.g. a stale PDB left over from an incremental
    ///     build) — the implicit-default-constructor detection this enables must degrade gracefully
    ///     for mismatched symbols, the same way it already does for missing symbols.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_MismatchedPdb_DoesNotThrowAndStillProducesOutput()
    {
        // Arrange — copy the fixture DLL/XML into an isolated directory, then place a PDB next to
        // the DLL that belongs to a different assembly (same file name, non-matching content), so
        // Mono.Cecil detects a mismatch rather than an absence of symbols.
        var tempDir = Directory.CreateTempSubdirectory("ApiMarkMismatchedPdbTest");
        try
        {
            var dllPath = Path.Join(tempDir.FullName, "Fixture.dll");
            var xmlPath = Path.Join(tempDir.FullName, "Fixture.xml");
            var pdbPath = Path.Join(tempDir.FullName, "Fixture.pdb");
            File.Copy(FixturePaths.GetFixtureDll(), dllPath);
            File.Copy(FixturePaths.GetFixtureXmlDoc(), xmlPath);
            File.Copy(
                Path.ChangeExtension(FixturePaths.GetExternalFixtureDll(), ".pdb"),
                pdbPath);

            var options = new DotNetGeneratorOptions { AssemblyPath = dllPath, XmlDocPath = xmlPath };
            var factory = new InMemoryMarkdownWriterFactory();
            var generator = new DotNetGenerator(options);

            // Act
            generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert — parsing/emission completed normally despite the mismatched PDB.
            Assert.True(factory.Writers.ContainsKey("api"), "Expected api.md to be created");
        }
        finally
        {
            Directory.Delete(tempDir.FullName, recursive: true);
        }
    }

    /// <summary>Validates that a valid assembly produces an <c>api</c> entrypoint Markdown page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ValidAssembly_CreatesApiMarkdownPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.ContainsKey("api"), "Expected api.md to be created");
    }

    /// <summary>Validates that a valid assembly produces a namespace summary Markdown page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ValidAssembly_CreatesNamespacePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: root namespace page sits at root level (not inside a subfolder)
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures"),
            "Expected root-level namespace page for ApiMark.DotNet.Fixtures");
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace that also has a <c>NamespaceDoc</c> class
    ///     fails the parse with an error naming the namespace, before any page is written.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_NamespaceDocAndCarrier_ThrowsNamingNamespace()
    {
        // Arrange: ApiMark.DotNet.Fixtures has a NamespaceDoc class
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string> { ["ApiMark.DotNet.Fixtures"] = "Text." };
        var generator = new DotNetGenerator(options);

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => generator.Parse(new InMemoryContext()));

        // Assert
        Assert.Contains("'ApiMark.DotNet.Fixtures'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("NamespaceDoc class", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace that is not in the assembly, or whose
    ///     types are all excluded, gives warning <c>APIMARK002</c> and is ignored without failing.
    /// </summary>
    /// <param name="namespaceName">The namespace the file is mapped to.</param>
    /// <param name="exclude">An exclude pattern, or an empty string for none.</param>
    [Theory]
    [InlineData("No.Such.Namespace", "")]
    [InlineData("ApiMark.DotNet.Fixtures.Inner", "ApiMark.DotNet.Fixtures.Inner")]
    public void DotNetGenerator_Parse_NamespaceDocForUndocumentedNamespace_WarnsApimark002(string namespaceName, string exclude)
    {
        // Arrange
        var options = BuildOptions(excludePatterns: exclude.Length == 0 ? [] : [exclude]);
        options.NamespaceDocs = new Dictionary<string, string> { [namespaceName] = "# Text\n\nMore." };
        var context = new InMemoryContext();

        // Act
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(context);

        // Assert: one coded warning naming the namespace; no text reaches the model
        var warning = Assert.Single(context.Lines, l => l.StartsWith("Warning APIMARK002: ", StringComparison.Ordinal));
        Assert.Contains($"'{namespaceName}'", warning, StringComparison.Ordinal);
        Assert.Empty(emitter.Model.NamespaceFiles);
        Assert.Empty(context.Errors);
    }

    /// <summary>
    ///     Validates that a namespace doc text reaches the model for a documented namespace without a
    ///     <c>NamespaceDoc</c> class, and that a blank text counts as no text, even for a namespace that
    ///     has a <c>NamespaceDoc</c> class.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_NamespaceDocs_ValidTextInModelBlankIgnored()
    {
        // Arrange
        var options = BuildOptions();
        options.NamespaceDocs = new Dictionary<string, string>
        {
            ["ApiMark.DotNet.Fixtures.Inner"] = "Inner text.",
            ["ApiMark.DotNet.Fixtures"] = " \n\t",
        };
        var context = new InMemoryContext();

        // Act
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(context);

        // Assert
        var file = Assert.Single(emitter.Model.NamespaceFiles);
        Assert.Equal("ApiMark.DotNet.Fixtures.Inner", file.Key);
        Assert.Equal("Inner text.", file.Value.Summary);
        Assert.DoesNotContain(context.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal));
    }

    /// <summary>Validates that a valid assembly produces a type page for <c>SampleClass</c>.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ValidAssembly_CreatesTypePageForSampleClass()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass"),
            "Expected type page for SampleClass");
    }

    /// <summary>
    ///     Validates that members with function pointer types find their XML documentation (the
    ///     compiler writes a function pointer as nothing in the member ID) and show the types in C#
    ///     syntax rather than the metadata name <c>method</c>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_FunctionPointerMembers_ShowDocumentationAndCSharpTypes()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the type page and the overload page carry the summaries and the C# types
        var typeText = string.Join('\n', factory.Writers["ApiMark.DotNet.Fixtures/FunctionPointerShapes"].Operations.Select(OperationText));
        var invokeWriter = factory.Writers["ApiMark.DotNet.Fixtures/FunctionPointerShapes/Invoke"];
        var invokeText = string.Join('\n', invokeWriter.Operations.Select(OperationText));
        Assert.DoesNotContain("method ", typeText, StringComparison.Ordinal);
        Assert.DoesNotContain(DotNetEmitter.NoDescriptionPlaceholder, typeText, StringComparison.Ordinal);
        Assert.Contains("Invokes nothing; takes three function pointers.", invokeText, StringComparison.Ordinal);
        Assert.Contains("Stores nothing; takes function pointers as an array, by reference, and as a pointer.", typeText, StringComparison.Ordinal);
        Assert.Contains("Converts a value to its callback.", string.Join('\n', factory.Writers["ApiMark.DotNet.Fixtures/FunctionPointerShapes/operators"].Operations.Select(OperationText)), StringComparison.Ordinal);
        Assert.Equal(
            @"Invoke(delegate\*\<int, void\>, delegate\* unmanaged[Cdecl]\<int, int\>, delegate\*\<ref int, out string?, in int, void\>)",
            invokeWriter.Operations.OfType<HeadingOperation>().First().Text);
    }

    /// <summary>
    ///     Validates that at the default tier (PublicAndProtected) explicit implementations of public,
    ///     protected, and protected internal interfaces get rows and pages and can be linked from a cref,
    ///     while those of private, private protected, and internal interfaces get none.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_DefaultTier_DocumentsExplicitImplementationsOfVisibleInterfaces()
    {
        // Arrange: the default options leave the visibility at its default tier
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
        });

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: pages exist exactly for the visible interfaces
        const string implementer = "ApiMark.DotNet.Fixtures/ExplicitVisibilityHost/Implementer";
        Assert.True(factory.Writers.ContainsKey($"{implementer}/IPublicHook.Hook"), "Expected the public hook page");
        Assert.True(factory.Writers.ContainsKey($"{implementer}/IPublicHook.Level"), "Expected the public level page");
        Assert.True(factory.Writers.ContainsKey($"{implementer}/IProtectedHook.Hook"), "Expected the protected hook page");
        Assert.True(factory.Writers.ContainsKey($"{implementer}/IProtectedInternalHook.Hook"), "Expected the protected internal hook page");
        Assert.False(factory.Writers.ContainsKey($"{implementer}/IPrivateProtectedHook.Hook"), "Unexpected private protected hook page");
        Assert.False(factory.Writers.ContainsKey($"{implementer}/IPrivateHook.Hook"), "Unexpected private hook page");
        Assert.False(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ContractImplementer/IInternalContract.Run"), "Unexpected internal contract page");

        // The cref in the remarks of Implementer links to the explicit member's page
        var typeText = string.Join('\n', factory.Writers[implementer].Operations.Select(OperationText));
        Assert.Contains("](Implementer/IPublicHook.Hook.md)", typeText, StringComparison.Ordinal);
    }

    /// <summary>Validates that obsolete types are excluded when <see cref="DotNetGeneratorOptions.IncludeObsolete"/> is false.</summary>
    [Fact]
    public void DotNetGenerator_Generate_IncludeObsoleteFalse_ExcludesObsoleteClass()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(includeObsolete: false));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ObsoleteClass"),
            "ObsoleteClass should be excluded by default");
    }

    /// <summary>Validates that obsolete types are included when <see cref="DotNetGeneratorOptions.IncludeObsolete"/> is true.</summary>
    [Fact]
    public void DotNetGenerator_Generate_IncludeObsoleteTrue_IncludesObsoleteClass()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(includeObsolete: true));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ObsoleteClass"),
            "ObsoleteClass should be included when IncludeObsolete=true");
    }

    /// <summary>Validates that an exact-name exclude pattern removes only the matching type page while sibling types remain present.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExactExcludePattern_RemovesOnlyMatchingType()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(excludePatterns: ["ApiMark.DotNet.Fixtures.SampleClass"]));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass"),
            "SampleClass should be excluded by an exact-name pattern");
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ISampleInterface"),
            "ISampleInterface should remain present when only SampleClass is excluded");
    }

    /// <summary>Validates that a wildcard pattern matching a namespace removes the entire namespace, and it disappears from indexes.</summary>
    [Fact]
    public void DotNetGenerator_Generate_WildcardExcludePattern_RemovesEntireNamespaceFromIndex()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(excludePatterns: ["ApiMark.DotNet.Fixtures.ExcludedSample*"]));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the type page, the namespace page, and any reference to the namespace in the
        // entrypoint index must all be absent because the namespace has zero surviving types.
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ExcludedSample/ExcludedSampleClass"),
            "ExcludedSampleClass should be excluded by the wildcard pattern");
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ExcludedSample"),
            "The ExcludedSample namespace page should not exist once fully excluded");
        var apiIndexLinks = factory.Writers["api"].Operations.OfType<LinkOperation>();
        Assert.DoesNotContain(apiIndexLinks, link => link.RelativePath.Contains("ExcludedSample"));
    }

    /// <summary>Validates that a non-matching exclude pattern leaves all other output unaffected (regression guard).</summary>
    [Fact]
    public void DotNetGenerator_Generate_NonMatchingExcludePattern_LeavesOutputUnaffected()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(excludePatterns: ["Some.Nonexistent.Namespace.*"]));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass"));
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ISampleInterface"));
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ExcludedSample/ExcludedSampleClass"));
    }

    /// <summary>Validates that protected members are excluded when <see cref="ApiVisibility.Public"/> is selected.</summary>
    [Fact]
    public void DotNetGenerator_Generate_PublicVisibility_ExcludesProtectedMethod()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(ApiVisibility.Public));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: ProtectedMembersClass type page should exist (it is public)
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass"));

        // Protected method should not get its own page under Public visibility
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/ProtectedMethod"),
            "Protected method should not appear with Public visibility");
    }

    /// <summary>Validates that protected members are included when <see cref="ApiVisibility.PublicAndProtected"/> is selected.</summary>
    [Fact]
    public void DotNetGenerator_Generate_PublicAndProtectedVisibility_IncludesProtectedMethod()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(ApiVisibility.PublicAndProtected));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: ProtectedMethod has a parameter so it gets its own page
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/ProtectedMethod"),
            "Protected method should appear with PublicAndProtected visibility");
    }

    /// <summary>Validates that <see cref="ApiVisibility.All"/> includes private members that have parameters.</summary>
    [Fact]
    public void DotNetGenerator_Generate_AllVisibility_IncludesPrivateMembers()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(ApiVisibility.All));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: PrivateMethod has a parameter so it gets its own page under All visibility
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/PrivateMethod"),
            "Private method should appear with ApiVisibility.All");
    }

    /// <summary>Validates that a method with parameters receives its own Markdown member page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_MethodWithParameters_CreatesMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: GetGreeting(string name) has a parameter so it gets its own page
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass/GetGreeting"),
            "Expected member page for SampleClass.GetGreeting");
    }

    /// <summary>Validates that a method with documented exceptions receives its own Markdown member page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_MethodWithDocumentedExceptions_CreatesMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Connect(string host) has documented exceptions -> own page
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ExceptionDocClass/Connect"),
            "Expected member page for ExceptionDocClass.Connect");
    }

    /// <summary>Validates that a method with multi-line remarks receives its own Markdown member page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_MethodWithMultiLineRemarks_CreatesMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Compute() has multi-line remarks -> own page
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/RemarksDocClass/Compute"),
            "Expected member page for RemarksDocClass.Compute");
    }

    /// <summary>Validates that XML summary text for a type appears as a paragraph in the type's Markdown page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithXmlSummary_WritesSummaryToParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("sample class"));
    }

    /// <summary>Validates that the <see cref="DotNetGenerator"/> constructor accepts valid options without throwing.</summary>
    [Fact]
    public void DotNetGenerator_Constructor_AcceptsAssemblyAndXmlPaths()
    {
        // Arrange / Act: constructor should not throw when given valid options
        var options = BuildOptions();
        var generator = new DotNetGenerator(options);

        // Assert: generator was created without exception and can produce output
        var factory = new InMemoryMarkdownWriterFactory();
        var exception = Record.Exception(() => generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext()));
        Assert.Null(exception);
    }

    /// <summary>Validates that Mono.Cecil assembly reading returns the expected types and members from the fixture assembly.</summary>
    [Fact]
    public void DotNetGenerator_ReadAssembly_WithMonoCecil_ReturnsTypesAndMembers()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: type pages exist for all expected fixture types
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass"));
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ISampleInterface"));
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleStatus"));
    }

    /// <summary>Validates that XML summary and remarks text appear in the generated Markdown output.</summary>
    [Fact]
    public void DotNetGenerator_ReadXmlComments_SummaryAndRemarks_AppearInMarkdown()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass type page contains the XML summary text
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("sample class"));

        // Assert: RemarksDocClass type page exists and remarks member page has remarks text
        Assert.True(factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/RemarksDocClass/Compute", out var computeWriter));
        var computeParagraphs = computeWriter!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(computeParagraphs, p => p.Contains("iterative"));
    }

    /// <summary>Validates that Public and PublicAndProtected visibility levels filter members as expected.</summary>
    [Fact]
    public void DotNetGenerator_Visibility_PublicPublicAndProtectedAll_FilterExpectedApis()
    {
        // Arrange: Public visibility — protected method should be absent
        var publicFactory = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(BuildOptions(ApiVisibility.Public)).Parse(new InMemoryContext()).Emit(publicFactory, new EmitConfig(), new InMemoryContext());

        // Arrange: PublicAndProtected visibility — protected method should be present
        var protectedFactory = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(BuildOptions(ApiVisibility.PublicAndProtected)).Parse(new InMemoryContext()).Emit(protectedFactory, new EmitConfig(), new InMemoryContext());

        // Assert: with Public visibility, protected method page does not exist
        Assert.False(publicFactory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/ProtectedMethod"));

        // Assert: with PublicAndProtected visibility, protected method page exists
        Assert.True(protectedFactory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/ProtectedMethod"));
    }

    /// <summary>Validates that toggling <see cref="DotNetGeneratorOptions.IncludeObsolete"/> controls whether obsolete APIs appear in output.</summary>
    [Fact]
    public void DotNetGenerator_IncludeObsolete_Toggle_ControlsObsoleteOutput()
    {
        // Arrange: IncludeObsolete=false
        var withoutObsolete = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(BuildOptions(includeObsolete: false)).Parse(new InMemoryContext()).Emit(withoutObsolete, new EmitConfig(), new InMemoryContext());

        // Arrange: IncludeObsolete=true
        var withObsolete = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(BuildOptions(includeObsolete: true)).Parse(new InMemoryContext()).Emit(withObsolete, new EmitConfig(), new InMemoryContext());

        // Assert: obsolete type excluded when false
        Assert.False(withoutObsolete.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ObsoleteClass"));

        // Assert: obsolete type included when true
        Assert.True(withObsolete.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ObsoleteClass"));
    }

    /// <summary>Validates that all members — regardless of parameters or docs — each receive separate Markdown files.</summary>
    [Fact]
    public void DotNetGenerator_AllMembers_GetSeparateFiles()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: method with parameters gets own page
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass/GetGreeting"));

        // Assert: method with exception docs gets own page
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ExceptionDocClass/Connect"));

        // Assert: method with multi-line remarks gets own page
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/RemarksDocClass/Compute"));
    }

    /// <summary>Validates that generated output files follow the established naming convention.</summary>
    [Fact]
    public void DotNetGenerator_OutputFiles_FollowNamingConvention()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: root entrypoint is "api"
        Assert.True(factory.Writers.ContainsKey("api"));

        // Assert: root namespace file key is "{namespace}" (root level, not in a subfolder)
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures"));

        // Assert: type file key is "{namespace}/{typeName}"
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass"));

        // Assert: member file key is "{namespace}/{typeName}/{memberName}"
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass/GetGreeting"));
    }

    /// <summary>Validates end-to-end that a valid assembly and XML doc file produce Markdown output.</summary>
    [Fact]
    public void ApiMarkDotNet_Generate_ValidAssemblyAndXml_ProducesMarkdown()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the generator produces at least the api, namespace, and type pages
        Assert.True(factory.Writers.ContainsKey("api"));
        Assert.True(factory.Writers.Count > 3);
    }

    /// <summary>Validates that common .NET type names are rendered in a readable C# form in the generated output.</summary>
    [Fact]
    public void ApiMarkDotNet_TypeNames_CommonSignatures_RenderReadably()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: GetGreeting member page shows "string" (not "System.String") in the parameter table
        var greetingWriter = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass/GetGreeting"];
        var tables = greetingWriter.Operations.OfType<TableOperation>().ToList();
        var paramTable = tables.FirstOrDefault(t => t.Headers.Contains("Parameter"));
        Assert.NotNull(paramTable);
        var nameRow = paramTable!.Rows.FirstOrDefault(r => r[0] == "name");
        Assert.NotNull(nameRow);
        Assert.Equal("string", nameRow![1]); // type column shows "string" not "System.String"
    }

    /// <summary>Validates that inline XML documentation references preserve symbol names in generated Markdown.</summary>
    [Fact]
    public void DotNetGenerator_Generate_InlineReferences_PreserveSymbolNamesInMarkdown()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleStatus is an intra-assembly enum emitted in gradual-disclosure
        // mode, so its cref now renders as a real relative Markdown link (still
        // code-span-wrapped), per the cref-cross-reference-linking feature.
        var typeWriter = factory.Writers["ApiMark.DotNet.Fixtures/SampleStatusExtensions"];
        var typeParagraphs = typeWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("Extensions for the [`SampleStatus`](SampleStatus.md) enum.", typeParagraphs);

        var memberWriters = factory.Writers
            .Where(kvp => kvp.Key.StartsWith("ApiMark.DotNet.Fixtures/SampleStatusExtensions/IsPassed", StringComparison.Ordinal))
            .Select(kvp => kvp.Value)
            .ToList();
        Assert.Contains(
            memberWriters,
            writer => writer.Operations.OfType<ParagraphOperation>()
                .Any(p => p.Text == "Returns `true` when `status` is [`SampleStatus.Active`](../SampleStatus/Active.md) or [`SampleStatus.Pending`](../SampleStatus/Pending.md)."));
    }

    /// <summary>Validates that static types render a <c>static class</c> signature.</summary>
    [Fact]
    public void DotNetGenerator_Generate_StaticTypeSignature_RendersStaticClass()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/ExceptionDocClass"];
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code == "public static class ExceptionDocClass");
    }

    /// <summary>Validates that extension method signatures include both <c>static</c> and <c>this</c>.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExtensionMethodSignature_RendersStaticAndThis()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var memberWriters = factory.Writers
            .Where(kvp => kvp.Key.StartsWith("ApiMark.DotNet.Fixtures/SampleStatusExtensions/IsPassed", StringComparison.Ordinal))
            .Select(kvp => kvp.Value)
            .ToList();
        Assert.Contains(
            memberWriters,
            writer => writer.Operations.OfType<SignatureOperation>()
                .Any(s => s.Code == "public static bool IsPassed(this SampleStatus status)"));
    }

    /// <summary>Validates that exception tables include both exception type and description text.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExceptionDocumentation_RendersExceptionTypeAndDescription()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/ExceptionDocClass/Connect"];
        var exceptionTable = writer.Operations
            .OfType<TableOperation>()
            .Single(t => t.Headers.Length == 2 && t.Headers[0] == "Exception" && t.Headers[1] == "Description");
        Assert.Contains(
            exceptionTable.Rows,
            row => row[0] == "InvalidOperationException" && row[1] == "Already connected.");
    }

    /// <summary>Validates that overloaded complex methods share a single Markdown file.</summary>
    [Fact]
    public void DotNetGenerator_Generate_OverloadedMethods_CreateSharedMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Equal(
            1,
            factory.Writers.Keys.Count(k =>
                k.StartsWith("ApiMark.DotNet.Fixtures/SampleStatusExtensions/IsPassed", StringComparison.Ordinal)));
    }

    /// <summary>Validates that overloads differing only in <c>int</c> vs <c>int[]</c> share one Markdown file.</summary>
    [Fact]
    public void DotNetGenerator_Generate_IntVsIntArray_CreateSharedMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/IntVsIntArrayClass/Process"),
            "Expected a single Process member page");
        Assert.False(
            factory.Writers.Keys.Any(k =>
                k.StartsWith("ApiMark.DotNet.Fixtures/IntVsIntArrayClass/Process-", StringComparison.Ordinal)),
            "Did not expect parameter-type suffixed overload pages");
    }

    /// <summary>Validates that <c>api.md</c> contains a file naming and path convention section.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ApiMd_ContainsNamingConventionSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: api.md has a heading for the naming convention section
        var apiWriter = factory.Writers["api"];
        var headings = apiWriter.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains(headings, h => h.Contains("File Naming") || h.Contains("Convention"));

        // Assert: a convention table is present in api.md; after FIX 6 the convention table is last
        // (namespace table comes first so consumers reach the namespace listing without scrolling)
        var tables = apiWriter.Operations.OfType<TableOperation>().ToList();
        Assert.True(tables.Count >= 2, "Expected at least a namespace table and a convention table in api.md");
        Assert.DoesNotContain(tables.Last().Rows, row => row[1].Contains("ParamTypes", StringComparison.Ordinal));
        Assert.Contains(tables.Last().Rows, row => row[1].Contains("{MemberName}.md", StringComparison.Ordinal));
    }

    /// <summary>Validates that <c>api.md</c> lists all namespaces (root and child) with a type count column.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ApiMd_ListsAllNamespacesWithTypeCount()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: namespace table is first in api.md and contains both root and child namespaces
        var apiWriter = factory.Writers["api"];
        var tables = apiWriter.Operations.OfType<TableOperation>().ToList();
        var nsTable = tables.First();
        Assert.Contains(nsTable.Rows, row => row[0].Contains("ApiMark.DotNet.Fixtures"));
        Assert.Contains(nsTable.Rows, row => row[0].Contains("ApiMark.DotNet.Fixtures.Inner"));

        // Assert: each row has four columns — Namespace, Types, Key Types, Description
        Assert.Equal(NamespaceTableHeaders, nsTable.Headers);
        Assert.All(nsTable.Rows, row => Assert.Equal(4, row.Length));
    }

    /// <summary>Validates that the root namespace page lists its immediate child namespace.</summary>
    [Fact]
    public void DotNetGenerator_Generate_RootNamespacePage_ListsChildNamespace()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the root namespace page exists at root level
        Assert.True(factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures", out var rootNsWriter),
            "Root namespace page must be at root level");
        var tables = rootNsWriter.Operations.OfType<TableOperation>().ToList();
        Assert.True(tables.Count > 0, "Root namespace page must have at least one table");
        Assert.Contains(tables, t => t.Rows.Any(row => row[0].Contains("Inner")));
    }

    /// <summary>Validates that a type in a child namespace gets a page in the correct hierarchical path.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ChildNamespaceType_CreatesPageInCorrectPath()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: InnerNamespaceClass is in ApiMark.DotNet.Fixtures.Inner namespace
        // Its page should be at ApiMark.DotNet.Fixtures/Inner/InnerNamespaceClass
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/Inner/InnerNamespaceClass"),
            "Expected type page for InnerNamespaceClass at ApiMark.DotNet.Fixtures/Inner/InnerNamespaceClass");
    }

    /// <summary>Validates that a complex member in a child namespace type gets a page in the correct hierarchical path.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ChildNamespaceMember_CreatesPageInCorrectPath()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Compute(int input) in InnerNamespaceClass has a parameter → gets its own page
        // Page must be at ApiMark.DotNet.Fixtures/Inner/InnerNamespaceClass/Compute
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/Inner/InnerNamespaceClass/Compute"),
            "Expected member page for InnerNamespaceClass.Compute at the correct hierarchical path");
    }

    /// <summary>Validates that a sealed class produces a type page with <c>sealed</c> in the signature.</summary>
    [Fact]
    public void DotNetGenerator_Generate_SealedClass_SignatureContainsSealedModifier()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: type page exists
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/SealedClass", out var writer),
            "Expected a type page for SealedClass");
        var signature = writer.Operations.OfType<SignatureOperation>().FirstOrDefault();
        Assert.NotNull(signature);
        Assert.Contains("sealed", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>Validates that overloaded methods on <see cref="IntVsIntArrayClass"/> are documented together.</summary>
    [Fact]
    public void DotNetGenerator_Generate_OverloadedMethods_ShareOneMemberPageWithAllSignatures()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        var writer = factory.Writers["ApiMark.DotNet.Fixtures/IntVsIntArrayClass/Process"];
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        Assert.Contains("public static void Process(int value)", signatures);
        Assert.Contains("public static void Process(int[] values)", signatures);
    }

    /// <summary>Validates that the type page lists overloaded methods once and notes the overload count.</summary>
    [Fact]
    public void DotNetGenerator_Generate_TypePage_ListsOverloadedMethodOnceWithCount()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: after FIX 11, methods appear under a "Methods" sub-table with "Returns" header;
        // SampleStatusExtensions is a static class with only methods so there is exactly one table
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleStatusExtensions"];
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        var memberTable = tables.Single(t => t.Headers.Contains("Returns"));
        var isPassedRows = memberTable.Rows.Where(row => row[0].Contains("IsPassed", StringComparison.Ordinal)).ToList();

        Assert.Single(isPassedRows);
        Assert.Contains("(2 overloads)", isPassedRows[0][0], StringComparison.Ordinal);
        Assert.Contains("(SampleStatusExtensions/IsPassed.md)", isPassedRows[0][0], StringComparison.Ordinal);
    }

    /// <summary>Validates that the child namespace page is placed inside the root namespace folder.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ChildNamespacePage_PlacedInRootNamespaceFolder()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: child namespace page is at {rootNs}/{childShortName}, not at {childFullName}/{childFullName}
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/Inner"),
            "Child namespace page must be at ApiMark.DotNet.Fixtures/Inner");
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures.Inner/ApiMark.DotNet.Fixtures.Inner"),
            "Child namespace page must NOT be at the old flat path");
    }

    /// <summary>Validates that a parameterless method is displayed with <c>()</c> in the Methods sub-table.</summary>
    [Fact]
    public void DotNetGenerator_MethodsTable_ParameterlessMethod_DisplaysMemberWithParentheses()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find the Methods section on the SampleClass type page
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on SampleClass page");
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();

        // Reset() is parameterless — the Member cell must still show the "()" suffix (as a link now all members get pages)
        Assert.Contains(methodsTable.Rows, row => row[0].Contains("Reset()"));
    }

    /// <summary>Validates that the compiler-generated parameterless constructor is displayed with <c>()</c> in the Constructors sub-table.</summary>
    [Fact]
    public void DotNetGenerator_ConstructorsTable_ParameterlessConstructor_DisplaysMemberWithParentheses()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find the Constructors section on the SampleClass type page
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var ctorIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Constructors");
        Assert.True(ctorIndex >= 0, "Expected 'Constructors' heading on SampleClass page");
        var ctorTable = operations.Skip(ctorIndex + 1).OfType<TableOperation>().First();

        // Compiler-generated SampleClass() must appear with the "()" suffix (as a link now all members get pages)
        Assert.Contains(ctorTable.Rows, row => row[0].Contains("SampleClass()"));
    }

    /// <summary>Validates that a method with parameters shows parameter types — indicated by a <c>(</c> character — in the Methods sub-table Member cell.</summary>
    [Fact]
    public void DotNetGenerator_MethodsTable_MethodWithParameters_IncludesParameterTypesInMemberCell()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find the Methods section on the SampleClass type page
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on SampleClass page");
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();

        // GetGreeting(string name) must show a "(" in the Member cell, confirming parameter types are emitted
        Assert.Contains(
            methodsTable.Rows,
            row => row[0].Contains("GetGreeting", StringComparison.Ordinal) &&
                   row[0].Contains('('));
    }

    /// <summary>Validates that the SampleClass type page has a Constructors sub-section whose table headers are <c>Member</c> and <c>Description</c> (no Returns column).</summary>
    [Fact]
    public void DotNetGenerator_TypePage_SampleClass_HasConstructorsSectionWithCorrectHeaders()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Constructors heading is present
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var ctorIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Constructors");
        Assert.True(ctorIndex >= 0, "Expected 'Constructors' heading on SampleClass page");

        // Assert: the table immediately following uses Member + Description (constructors have no Returns column)
        var ctorTable = operations.Skip(ctorIndex + 1).OfType<TableOperation>().First();
        Assert.Equal(ConstructorTableHeaders, ctorTable.Headers);
    }

    /// <summary>Validates that the SampleClass type page has a Properties sub-section whose table headers are <c>Member</c>, <c>Type</c>, and <c>Description</c>.</summary>
    [Fact]
    public void DotNetGenerator_TypePage_SampleClass_HasPropertiesSectionWithCorrectHeaders()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Properties heading is present
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var propIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Properties");
        Assert.True(propIndex >= 0, "Expected 'Properties' heading on SampleClass page");

        // Assert: the table immediately following uses Member + Type + Description
        var propTable = operations.Skip(propIndex + 1).OfType<TableOperation>().First();
        Assert.Equal(PropertyTableHeaders, propTable.Headers);
    }

    /// <summary>Validates that the SampleClass type page has a Methods sub-section whose table uses <c>Returns</c> (not <c>Type</c>) as the second header.</summary>
    [Fact]
    public void DotNetGenerator_TypePage_SampleClass_HasMethodsSectionWithReturnsHeader()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Methods heading is present
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on SampleClass page");

        // Assert: the table immediately following uses Member + Returns + Description ("Returns" not "Type")
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();
        Assert.Equal(MethodTableHeaders, methodsTable.Headers);
    }

    /// <summary>Validates that no cell in the Constructors sub-table equals <c>"void"</c>.</summary>
    [Fact]
    public void DotNetGenerator_ConstructorsTable_SampleClass_ContainsNoVoidCells()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find the Constructors table on the SampleClass type page
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var ctorIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Constructors");
        Assert.True(ctorIndex >= 0, "Expected 'Constructors' heading on SampleClass page");
        var ctorTable = operations.Skip(ctorIndex + 1).OfType<TableOperation>().First();

        // Constructors have no return type — "void" must never appear in any cell
        Assert.DoesNotContain(ctorTable.Rows, row => row.Any(cell => cell == "void"));
    }

    /// <summary>Validates that the compiler-generated <c>value__</c> enum backing field is absent from the SampleStatus enum type page.</summary>
    [Fact]
    public void DotNetGenerator_EnumPage_ValueUnderscoreBackingField_IsAbsent()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: no table on the SampleStatus page lists "value__" as a member
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleStatus"];
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        Assert.DoesNotContain(tables, t => t.Rows.Any(row => row[0] == "value__"));
    }

    /// <summary>Validates that a type whose XML <c>&lt;summary&gt;</c> spans multiple lines is stored as a single-line description in the namespace type table.</summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_MultiLineSummary_CollapsesToSingleLine()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find the type table on the ApiMark.DotNet.Fixtures namespace page
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var typeTable = nsWriter.Operations
            .OfType<TableOperation>()
            .First(t => t.Headers[0] == "Type");

        // MultiLineSummaryClass has a multi-line XML summary — it must appear as a single line (no \n)
        var row = typeTable.Rows.FirstOrDefault(r => r[0].Contains("MultiLineSummaryClass", StringComparison.Ordinal));
        Assert.NotNull(row);
        Assert.DoesNotContain("\n", row[1], StringComparison.Ordinal);
    }

    /// <summary>Validates that a pipe character in an XML summary is faithfully captured in the namespace type table description cell.</summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_PipeInSummary_PreservedInTableCell()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find PipeSummaryClass in the namespace type table
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var typeTable = nsWriter.Operations
            .OfType<TableOperation>()
            .First(t => t.Headers[0] == "Type");
        var row = typeTable.Rows.FirstOrDefault(r => r[0].Contains("PipeSummaryClass", StringComparison.Ordinal));
        Assert.NotNull(row);

        // The in-memory writer stores raw cell values; FileMarkdownWriter handles pipe-escaping for the file.
        // This test verifies the pipe character from the XML summary is preserved in the captured description.
        Assert.Contains("|", row[1], StringComparison.Ordinal);
    }

    /// <summary>Validates that <c>api.md</c> has an H1 heading whose text ends with <c>API Reference</c>.</summary>
    [Fact]
    public void DotNetGenerator_ApiMd_H1Heading_EndsWithApiReference()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: api.md contains exactly one H1 heading that ends with "API Reference"
        var apiWriter = factory.Writers["api"];
        var h1 = apiWriter.Operations.OfType<HeadingOperation>().FirstOrDefault(h => h.Level == 1);
        Assert.NotNull(h1);
        Assert.EndsWith("API Reference", h1.Text, StringComparison.Ordinal);
    }

    /// <summary>Validates that the fixture assembly description is emitted as a paragraph in <c>api.md</c>.</summary>
    [Fact]
    public void DotNetGenerator_ApiMd_AssemblyDescription_EmittedAsParagraph()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: api.md contains a paragraph matching the <Description> set in the fixture .csproj
        var apiWriter = factory.Writers["api"];
        var paragraphs = apiWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("Test fixture assemblies", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Validates that the file naming and path convention table is the last table in <c>api.md</c>.</summary>
    [Fact]
    public void DotNetGenerator_ApiMd_ConventionTable_IsLastTable()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: api.md has at least a namespace table and the convention appendix table
        var apiWriter = factory.Writers["api"];
        var tables = apiWriter.Operations.OfType<TableOperation>().ToList();
        Assert.True(tables.Count >= 2, "Expected at least a namespace table and a convention table in api.md");

        // The last table must be the path-convention appendix, identifiable by {Namespace}.md rows
        var lastTable = tables.Last();
        Assert.Contains(
            lastTable.Rows,
            row => row[1].Contains("{Namespace}.md", StringComparison.Ordinal));
    }

    /// <summary>Validates that a member with no XML doc comment shows <c>*No description provided.*</c> in its parent table.</summary>
    [Fact]
    public void DotNetGenerator_TypePage_UndocumentedMember_ShowsNoDescriptionPlaceholder()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: find the Methods table on the SampleClass type page
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/SampleClass"];
        var operations = writer.Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on SampleClass page");
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();

        // Refresh() has no XML doc comment — the Description cell must use the standard no-description placeholder.
        // All members now get their own pages, so the Member cell is a Markdown link containing "Refresh()".
        var refreshRow = methodsTable.Rows.FirstOrDefault(row => row[0].Contains("Refresh()"));
        Assert.NotNull(refreshRow);
        Assert.Equal("*No description provided.*", refreshRow[2]);
    }

    /// <summary>Validates that an <c>internal static class NamespaceDoc</c> is excluded from the namespace type table and its summary is emitted as a paragraph.</summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_NamespaceDocClass_ExcludedFromTypeListing()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the namespace type table must not contain NamespaceDoc as a listed type
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var operations = nsWriter.Operations.ToList();
        var typeTable = operations.OfType<TableOperation>().FirstOrDefault(t => t.Headers[0] == "Type");
        if (typeTable != null)
        {
            Assert.DoesNotContain(
                typeTable.Rows,
                row => row[0].Contains("NamespaceDoc", StringComparison.Ordinal));
        }

        // Assert: the NamespaceDoc <summary> must appear as a paragraph on the namespace page
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("Contains types for testing", StringComparison.Ordinal));
    }

    /// <summary>Validates that the NamespaceDoc XML summary appears as a paragraph on the namespace page.</summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_NamespaceDocSummary_AppearsAsNamespaceDescription()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the NamespaceDoc <summary> must appear as a paragraph on the namespace page
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var paragraphs = nsWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("Contains types for testing", StringComparison.Ordinal));
    }

    /// <summary>Validates that the NamespaceDoc XML remarks appear as a paragraph on the namespace page.</summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_NamespaceDocRemarks_AppearsOnNamespacePage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the NamespaceDoc <remarks> must appear as a paragraph on the namespace page
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var paragraphs = nsWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("Namespace-level remarks for verification", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a <c>&lt;see cref&gt;</c> inside a NamespaceDoc carrier's
    ///     <c>&lt;remarks&gt;</c> renders as a cross-reference link on the namespace page, the
    ///     same way it would inside a type's own remarks.
    /// </summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_NamespaceDocRemarksSeeCref_RendersAsLink()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the <see cref="SampleClass"/> in the NamespaceDoc <remarks> must render as a
        // Markdown link to SampleClass's own page, not plain code-span text
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var paragraphs = nsWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("[`SampleClass`](ApiMark.DotNet.Fixtures/SampleClass.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that the NamespaceDoc XML example is emitted as a code block on the namespace page.</summary>
    [Fact]
    public void DotNetGenerator_NamespacePage_NamespaceDocExample_EmitsCodeBlock()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the NamespaceDoc <example><code> must be emitted as a code block on the namespace page
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var codeBlocks = nsWriter.Operations.OfType<CodeBlockOperation>().Select(c => c.Code).ToList();
        Assert.Contains(
            codeBlocks,
            c => c.Contains("var x = 1", StringComparison.Ordinal));
    }

    /// <summary>Validates that a type's <c>&lt;remarks&gt;</c> bullet list is rendered as Markdown dash items on the type page.</summary>
    [Fact]
    public void DotNetGenerator_Generate_RemarksWithBulletList_RendersListInMarkdown()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the BulletListDocClass type page must contain the rendered bullet items
        var typeWriter = factory.Writers["ApiMark.DotNet.Fixtures/BulletListDocClass"];
        var paragraphs = typeWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("- Parse the input source.", StringComparison.Ordinal) &&
                 p.Contains("- Emit the Markdown output.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that two members whose names differ only in case get separate pages: the
    ///     first in ordinal order keeps its plain name and the other receives the <c>-2</c> collision suffix.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CaseCollisionClass_CreatesSeparatePages()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: each member has its own page; the case twin takes the last-resort suffix
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/CaseCollisionClass/Name"));
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/CaseCollisionClass/name-2"));
    }

    /// <summary>
    ///     Validates that no page is written whose name differs from an existing page only in case.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CaseCollisionClass_NoPagesDifferOnlyInCase()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: page names are unique when compared case-insensitively
        var names = factory.Writers.Keys.Where(k => k.StartsWith("ApiMark.DotNet.Fixtures/CaseCollisionClass/", StringComparison.Ordinal)).ToList();
        Assert.Equal(names.Count, names.Select(n => n.ToLowerInvariant()).Distinct().Count());
    }

    /// <summary>
    ///     Validates that the field <c>name</c> and the property <c>Name</c> each have their own page.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CaseCollisionClass_EachMemberHasOwnPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: both members have a page, with H1 headings naming the member
        Assert.True(factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/CaseCollisionClass/Name", out var upper));
        Assert.True(factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/CaseCollisionClass/name-2", out var lower));
        Assert.Contains(upper.Operations.OfType<HeadingOperation>(), h => h.Level == 1 && h.Text.Contains("Name", StringComparison.Ordinal));
        Assert.Contains(lower.Operations.OfType<HeadingOperation>(), h => h.Level == 1 && h.Text.Contains("name", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a class implementing an interface shows the interface name in its
    ///     type signature code block so readers can see the inheritance relationship at a
    ///     glance without opening the source file.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_SampleImplementation_TypeSignatureShowsInterface()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleImplementation type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/SampleImplementation", out var writer),
            "Expected type page for SampleImplementation");
        var signature = writer.Operations.OfType<SignatureOperation>().FirstOrDefault();
        Assert.NotNull(signature);
        Assert.Contains(": ISampleInterface", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the <c>SampleImplementation.Name</c> property detail page contains the
    ///     summary text inherited from <c>ISampleInterface.Name</c> via a bare <c>&lt;inheritdoc /&gt;</c>
    ///     tag, proving the full pipeline from Mono.Cecil inheritance mapping through XmlDocReader
    ///     resolution to emitted Markdown.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_SampleImplementationNameMemberPage_UsesInheritedSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleImplementation.Name member detail page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/SampleImplementation/Name", out var writer),
            "Expected member detail page for SampleImplementation.Name");
        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Gets the name."));
    }

    /// <summary>
    ///     Validates that the <c>SampleImplementation.Execute</c> method detail page contains both
    ///     the summary text and the <c>input</c> parameter description inherited from
    ///     <c>ISampleInterface.Execute</c> via a bare <c>&lt;inheritdoc /&gt;</c> tag.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_SampleImplementationExecuteMemberPage_UsesInheritedSummaryAndParamDescription()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleImplementation.Execute member detail page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/SampleImplementation/Execute", out var writer),
            "Expected member detail page for SampleImplementation.Execute");

        // Assert: inherited summary paragraph is present
        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Executes the specified input."));

        // Assert: inherited parameter description appears in the parameter table
        var paramTable = writer.Operations
            .OfType<TableOperation>()
            .FirstOrDefault(t => t.Headers.Contains("Parameter", StringComparer.Ordinal));
        Assert.NotNull(paramTable);
        Assert.Contains(
            paramTable!.Rows,
            row => row[0] == "input" && row[2].Contains("The input to execute."));
    }

    /// <summary>
    ///     Validates that an enum type signature does not include a base class (such as
    ///     <c>System.Enum</c>) so that well-known implicit bases are suppressed and the
    ///     signature remains clean and readable.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_EnumTypeSignature_HasNoBaseClass()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleStatus enum type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/SampleStatus", out var writer),
            "Expected type page for SampleStatus");
        var signature = writer.Operations.OfType<SignatureOperation>().FirstOrDefault();
        Assert.NotNull(signature);
        Assert.DoesNotContain("System.Enum", signature.Code, StringComparison.Ordinal);
        Assert.DoesNotContain(" : ", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a method returning an intra-assembly type emits a Markdown link in
    ///     the Returns column of the type page's Methods table.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_IntraAssemblyReturnType_EmitsMarkdownLinkInReturnsCell()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: TypeLinkFixture type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/TypeLinkFixture", out var writer),
            "Expected type page for TypeLinkFixture");
        var operations = writer.Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on TypeLinkFixture page");
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();

        // Returns column (index 1) for GetSampleClass() must contain a Markdown link, not plain text
        var row = methodsTable.Rows.FirstOrDefault(r => r[0].Contains("GetSampleClass", StringComparison.Ordinal));
        Assert.NotNull(row);
        Assert.Contains("[SampleClass]", row[1], StringComparison.Ordinal);
        Assert.Contains("SampleClass.md", row[1], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a method accepting an external non-System type causes an "External Types"
    ///     section to appear at the bottom of the member's detail page.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalNonSystemParameterType_EmitsExternalTypesSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Log member page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/TypeLinkFixture/Log", out var writer),
            "Expected member page for TypeLinkFixture.Log");
        var headings = writer.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains("External Types", headings, StringComparer.Ordinal);

        // Assert: the External Types table must list ILogger with the Microsoft.Extensions.Logging namespace
        var externalTable = writer.Operations
            .OfType<TableOperation>()
            .FirstOrDefault(t => t.Headers.Length == 2 && t.Headers[0] == "Type" && t.Headers[1] == "Namespace");
        Assert.NotNull(externalTable);
        Assert.Contains(
            externalTable!.Rows,
            row => row[0].Contains("ILogger", StringComparison.Ordinal) &&
                   row[1].Contains("Microsoft.Extensions.Logging", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a mapped external assembly produces a relative link to its API pages and is
    ///     omitted from the External Types table, while an unmapped assembly keeps the table fallback.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksMapped_LinksTypeAndSkipsExternalTypesTable()
    {
        // Arrange
        var loggerAssembly = typeof(Microsoft.Extensions.Logging.ILogger).Assembly;
        var options = BuildOptions();
        options.ReferencePaths = [loggerAssembly.Location];
        options.ExternalLinks = new Dictionary<string, string>
        {
            [loggerAssembly.GetName().Name!] = "../OtherLib/api",
        };
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(options).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the parameter type is a link into the mapped API root and no External Types section exists
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/TypeLinkFixture/Log"];
        var rows = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(
            rows,
            row => row.Any(cell => cell.Contains("[ILogger](../../../OtherLib/api/Microsoft.Extensions.Logging/ILogger{1}.md)", StringComparison.Ordinal)));
        Assert.DoesNotContain(
            writer.Operations.OfType<HeadingOperation>(),
            h => h.Text == "External Types");
    }

    /// <summary>
    ///     Validates that a mapping whose assembly DLL cannot be found is ignored with a warning and the type
    ///     stays in the External Types table.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksWithoutReferenceDll_FallsBackToExternalTypesTable()
    {
        // Arrange
        var options = BuildOptions();
        options.ExternalLinks = new Dictionary<string, string>
        {
            ["Microsoft.Extensions.Logging.Abstractions"] = "../OtherLib/api",
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new DotNetGenerator(options).Parse(context).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        var writer = factory.Writers["ApiMark.DotNet.Fixtures/TypeLinkFixture/Log"];
        Assert.Contains(
            writer.Operations.OfType<HeadingOperation>(),
            h => h.Text == "External Types");
        Assert.Contains(context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal) && l.Contains("was not found", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Runs generation with the logging-abstractions assembly mapped and returns the Log member page plus the parse context.
    /// </summary>
    /// <param name="mappings">The ExternalLinks mapping.</param>
    /// <param name="referencePaths">The reference paths.</param>
    /// <returns>The Log member page writer and the context used for Parse.</returns>
    private static (InMemoryMarkdownWriter Writer, InMemoryContext Context) GenerateLogPage(
        IReadOnlyDictionary<string, string> mappings,
        IReadOnlyList<string> referencePaths)
    {
        var options = BuildOptions();
        options.ReferencePaths = referencePaths;
        options.ExternalLinks = mappings;
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();
        new DotNetGenerator(options).Parse(context).Emit(factory, new EmitConfig(), new InMemoryContext());
        return (factory.Writers["ApiMark.DotNet.Fixtures/TypeLinkFixture/Log"], context);
    }

    /// <summary>Validates that an absolute http(s) mapping value produces an absolute link.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksHttpsUrl_EmitsAbsoluteLink()
    {
        // Arrange
        var loggerAssembly = typeof(Microsoft.Extensions.Logging.ILogger).Assembly;

        // Act
        var (writer, _) = GenerateLogPage(
            new Dictionary<string, string> { [loggerAssembly.GetName().Name!] = "https://docs.example.com/other/api/" },
            [loggerAssembly.Location]);

        // Assert
        var rows = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(
            rows,
            row => row.Any(cell => cell.Contains("[ILogger](https://docs.example.com/other/api/Microsoft.Extensions.Logging/ILogger{1}.md)", StringComparison.Ordinal)));
    }

    /// <summary>Validates that the mapping key is matched case-insensitively.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksKeyDifferentCase_StillLinks()
    {
        // Arrange
        var loggerAssembly = typeof(Microsoft.Extensions.Logging.ILogger).Assembly;

        // Act
        var (writer, _) = GenerateLogPage(
            new Dictionary<string, string> { [loggerAssembly.GetName().Name!.ToUpperInvariant()] = "../OtherLib/api" },
            [loggerAssembly.Location]);

        // Assert
        Assert.DoesNotContain(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
    }

    /// <summary>Validates that a reference path naming a directory that holds the DLL is searched.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksDirectoryReferencePath_FindsAssembly()
    {
        // Arrange
        var loggerAssembly = typeof(Microsoft.Extensions.Logging.ILogger).Assembly;
        var directory = Path.GetDirectoryName(loggerAssembly.Location)!;

        // Act
        var (writer, context) = GenerateLogPage(
            new Dictionary<string, string> { [loggerAssembly.GetName().Name!] = "../OtherLib/api" },
            [directory]);

        // Assert
        Assert.DoesNotContain(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
        Assert.DoesNotContain(context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
    }

    /// <summary>Validates that a corrupt mapped DLL produces a warning and the table fallback instead of aborting Parse.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksCorruptDll_WarnsAndFallsBack()
    {
        // Arrange
        var tempDir = Directory.CreateTempSubdirectory("ApiMarkCorruptDllTest");
        try
        {
            var corrupt = Path.Join(tempDir.FullName, "Microsoft.Extensions.Logging.Abstractions.dll");
            File.WriteAllText(corrupt, "this is not a .NET assembly");

            // Act
            var (writer, context) = GenerateLogPage(
                new Dictionary<string, string> { ["Microsoft.Extensions.Logging.Abstractions"] = "../OtherLib/api" },
                [corrupt]);

            // Assert
            Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
            Assert.Contains(context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal) && l.Contains("could not be read", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(tempDir.FullName, recursive: true);
        }
    }

    /// <summary>Validates that one unusable mapping does not prevent another mapping from linking.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExternalLinksMultipleMappings_HonorsUsableOnes()
    {
        // Arrange
        var loggerAssembly = typeof(Microsoft.Extensions.Logging.ILogger).Assembly;

        // Act
        var (writer, context) = GenerateLogPage(
            new Dictionary<string, string>
            {
                ["Missing.Library"] = "../Missing/api",
                [loggerAssembly.GetName().Name!] = "../OtherLib/api",
            },
            [loggerAssembly.Location]);

        // Assert
        Assert.DoesNotContain(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
        Assert.Contains(context.Lines, l => l.Contains("'Missing.Library'", StringComparison.Ordinal));
    }

    /// <summary>Validates that values other than a relative path or http(s) URL are rejected with a warning.</summary>
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/docs")]
    [InlineData("/rooted/api")]
    [InlineData("")]
    public void DotNetGenerator_Generate_ExternalLinksInvalidValue_WarnsAndFallsBack(string value)
    {
        // Arrange
        var loggerAssembly = typeof(Microsoft.Extensions.Logging.ILogger).Assembly;

        // Act
        var (writer, context) = GenerateLogPage(
            new Dictionary<string, string> { [loggerAssembly.GetName().Name!] = value },
            [loggerAssembly.Location]);

        // Assert
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
        Assert.Contains(context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal) && l.Contains("relative path or an http(s) URL", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end to end that default options (no explicit Visibility) emit protected members.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_DefaultVisibility_EmitsProtectedMembersButNotPrivate()
    {
        // Arrange: do not set Visibility
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
        };
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(options).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/ProtectedMethod"));
        Assert.False(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ProtectedMembersClass/PrivateMethod"));
    }

    /// <summary>
    ///     Validates that a delegate type produces a page with a <c>public delegate</c>
    ///     signature rather than <c>public sealed class</c>, using the parameter list
    ///     from the compiler-injected <c>Invoke</c> method.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_DelegateType_EmitsDelegateSignature()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ServiceEvent", out var writer),
            "Expected type page for ServiceEvent delegate");

        var signature = writer.Operations.OfType<SignatureOperation>().FirstOrDefault();
        Assert.NotNull(signature);

        // Must use the delegate keyword, not sealed class
        Assert.Contains("public delegate", signature.Code, StringComparison.Ordinal);
        Assert.DoesNotContain("sealed class", signature.Code, StringComparison.Ordinal);

        // Must include the return type and each parameter
        Assert.Contains("void", signature.Code, StringComparison.Ordinal);
        Assert.Contains("DateTime timestamp", signature.Code, StringComparison.Ordinal);
        Assert.Contains("string service", signature.Code, StringComparison.Ordinal);
        Assert.Contains("object[] arguments", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a delegate type page contains no member tables — the
    ///     compiler-injected <c>Invoke</c>, <c>BeginInvoke</c>, <c>EndInvoke</c>, and
    ///     synthetic constructor must not appear in the output.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_DelegateType_HasNoMemberTables()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ServiceEvent", out var writer),
            "Expected type page for ServiceEvent delegate");

        // No table rows must mention compiler-injected member names
        var allTableText = writer.Operations
            .OfType<TableOperation>()
            .SelectMany(t => t.Rows)
            .SelectMany(r => r)
            .ToList();

        Assert.DoesNotContain(allTableText, cell =>
            cell.Contains("Invoke", StringComparison.Ordinal) ||
            cell.Contains("BeginInvoke", StringComparison.Ordinal) ||
            cell.Contains("EndInvoke", StringComparison.Ordinal));

        // No member detail pages must be created for delegate synthetic members
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ServiceEvent/Invoke"),
            "Delegate Invoke method must not produce a detail page");
    }

    /// <summary>
    ///     Validates that a generic delegate type signature includes the type parameter list,
    ///     e.g. <c>public delegate TResult SampleTransform&lt;TInput, TResult&gt;(TInput input)</c>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_GenericDelegateType_IncludesTypeParameters()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: type page must exist (arity flattened: SampleTransform`2 → SampleTransform{2})
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/SampleTransform{2}", out var writer),
            "Expected type page for SampleTransform generic delegate");
        var signature = writer.Operations.OfType<SignatureOperation>().FirstOrDefault();
        Assert.NotNull(signature);

        Assert.Contains("public delegate", signature.Code, StringComparison.Ordinal);
        Assert.Contains("TResult", signature.Code, StringComparison.Ordinal);
        Assert.Contains("TInput", signature.Code, StringComparison.Ordinal);
        Assert.Contains("TInput input", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a method returning <c>string[]?</c> (a nullable array reference)
    ///     renders the return type as <c>string[]?</c> — not <c>string[]</c> — in both the
    ///     type page's Methods table and the member's detail page signature.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_NullableArrayReturnType_RendersWithQuestionMark()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: ArrayAndNullableClass type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ArrayAndNullableClass", out var typePage),
            "Expected type page for ArrayAndNullableClass");
        var methodsTable = typePage.Operations
            .OfType<TableOperation>()
            .FirstOrDefault(t => t.Headers.Contains("Returns", StringComparer.Ordinal));
        Assert.NotNull(methodsTable);
        var nullableRow = methodsTable.Rows.FirstOrDefault(
            r => r[0].Contains("GetNullableNames", StringComparison.Ordinal));
        Assert.NotNull(nullableRow);
        Assert.Contains("string[]?", nullableRow[1], StringComparison.Ordinal);

        // Assert: the member detail page signature also shows string[]?
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ArrayAndNullableClass/GetNullableNames", out var detailPage),
            "Expected detail page for GetNullableNames");
        var signature = detailPage.Operations.OfType<SignatureOperation>().FirstOrDefault();
        Assert.NotNull(signature);
        Assert.Contains("string[]?", signature.Code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a constructor's XML <c>&lt;summary&gt;</c> text appears as a paragraph
    ///     on the constructor's member detail page.
    ///     Regression test for the <c>.ctor</c> → <c>#ctor</c> XML doc ID mismatch that caused
    ///     constructor summaries to be silently discarded.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ConstructorWithXmlSummary_WritesSummaryToMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: OperatorsStruct has a documented constructor; its detail page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/OperatorsStruct/OperatorsStruct", out var writer),
            "Expected member page for OperatorsStruct constructor");
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Initializes a new instance"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that XML <c>&lt;param&gt;</c> descriptions for constructor parameters appear
    ///     in the parameter table on the constructor's member detail page.
    ///     Regression test for the same <c>.ctor</c> → <c>#ctor</c> XML doc ID mismatch.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ConstructorWithXmlParams_WritesParamDescriptionsToMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the constructor detail page has a Parameter table whose description column
        // contains the XML-authored text for the 'value' parameter
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/OperatorsStruct/OperatorsStruct", out var writer));
        var paramTable = writer!.Operations
            .OfType<TableOperation>()
            .FirstOrDefault(t => t.Headers.Contains("Parameter", StringComparer.Ordinal));
        Assert.NotNull(paramTable);
        Assert.Contains(
            paramTable!.Rows,
            row => row[0] == "value" && row[2].Contains("scalar value"));
    }

    /// <summary>
    ///     Validates that a type with operator overloads produces a dedicated
    ///     <c>operators.md</c> page rather than individual per-operator pages.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithOperators_CreatesOperatorsPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: shared operators page must exist
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/OperatorsStruct/operators"),
            "Expected operators.md page for OperatorsStruct");

        // Assert: no individual per-operator pages must be created
        Assert.False(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/OperatorsStruct/op_Addition"),
            "Individual operator pages must not be created; all operators share operators.md");
    }

    /// <summary>
    ///     Validates that the type page for a type with operators includes an Operators section
    ///     with a single row linking to <c>operators.md</c>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithOperators_TypePageHasOperatorsSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Operators heading is present on the type page
        var typeWriter = factory.Writers["ApiMark.DotNet.Fixtures/OperatorsStruct"];
        var operations = typeWriter.Operations.ToList();
        var opsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Operators");
        Assert.True(opsIndex >= 0, "Expected 'Operators' heading on OperatorsStruct type page");

        // Assert: the table immediately following links to operators.md
        var opsTable = operations.Skip(opsIndex + 1).OfType<TableOperation>().First();
        Assert.Single(opsTable.Rows);
        Assert.Contains("operators.md", opsTable.Rows[0][0], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the <c>operators.md</c> page contains the XML summary text for each
    ///     documented operator overload.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithOperators_OperatorsPageContainsSummaries()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the operators page exists and its summaries come from the XML doc
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/OperatorsStruct/operators", out var writer));
        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Adds two instances"));
        Assert.Contains(paragraphs, p => p.Contains("Subtracts one instance"));
    }

    /// <summary>
    ///     Validates that the <c>operators.md</c> page uses C# operator symbols (e.g. <c>operator +</c>)
    ///     as H2 headings rather than the raw IL names (e.g. <c>op_Addition</c>).
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithOperators_OperatorsPageUsesSymbolHeadings()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/OperatorsStruct/operators", out var writer));
        var h2Headings = writer!.Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 2)
            .Select(h => h.Text)
            .ToList();

        // Headings must use C# symbols, not IL names
        Assert.Contains(h2Headings, h => h.Contains("operator +"));
        Assert.Contains(h2Headings, h => h.Contains("operator -"));
        Assert.DoesNotContain(h2Headings, h => h.Contains("op_Addition"));
        Assert.DoesNotContain(h2Headings, h => h.Contains("op_Subtraction"));
    }

    /// <summary>
    ///     Validates that XML documentation summaries authored on <c>implicit</c> and
    ///     <c>explicit</c> conversion operators are resolved via the <c>~ReturnType</c>
    ///     XML doc ID suffix and appear on the <c>operators.md</c> page.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithConversionOperators_OperatorsPageContainsSummaries()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: conversion operator summaries must appear on the operators page
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/OperatorsStruct/operators", out var writer));
        var paragraphs = writer!.Operations
            .OfType<ParagraphOperation>()
            .Select(p => p.Text)
            .ToList();

        Assert.Contains(paragraphs, p => p.Contains("Implicitly converts an instance"));
        Assert.Contains(paragraphs, p => p.Contains("Explicitly converts an instance"));
    }

    /// <summary>
    ///     Validates that conversion operator headings on <c>operators.md</c> use C# syntax
    ///     (<c>implicit operator T</c> / <c>explicit operator T</c>) rather than the raw IL
    ///     method names (<c>op_Implicit</c> / <c>op_Explicit</c>).
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithConversionOperators_OperatorsPageUsesConversionSyntax()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/OperatorsStruct/operators", out var writer));
        var h2Headings = writer!.Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 2)
            .Select(h => h.Text)
            .ToList();

        Assert.Contains(h2Headings, h => h.Contains("implicit operator"));
        Assert.Contains(h2Headings, h => h.Contains("explicit operator"));
        Assert.DoesNotContain(h2Headings, h => h.Contains("op_Implicit"));
        Assert.DoesNotContain(h2Headings, h => h.Contains("op_Explicit"));
    }

    /// <summary>
    ///     Validates that the <c>operators.md</c> page names C# 11 checked operators with the
    ///     <c>checked</c> keyword (<c>operator checked +</c>, <c>explicit operator checked byte</c>)
    ///     and the unsigned right shift operator as <c>operator &gt;&gt;&gt;</c>, never by their
    ///     metadata names, and that every checked heading has an anchor of its own that differs from
    ///     its unchecked counterpart's.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithCheckedOperators_OperatorsPageUsesCheckedSyntax()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the exact set of operator headings, in C# syntax
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/CheckedOperatorsStruct/operators", out var writer));
        var h2Headings = writer!.Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 2)
            .Select(h => h.Text)
            .ToList();
        string[] expected =
        [
            "operator +(CheckedOperatorsStruct, CheckedOperatorsStruct)",
            "operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)",
            "operator -(CheckedOperatorsStruct, CheckedOperatorsStruct)",
            "operator checked -(CheckedOperatorsStruct, CheckedOperatorsStruct)",
            "operator -(CheckedOperatorsStruct)",
            "operator checked -(CheckedOperatorsStruct)",
            "operator ++(CheckedOperatorsStruct)",
            "operator checked ++(CheckedOperatorsStruct)",
            "operator --(CheckedOperatorsStruct)",
            "operator checked --(CheckedOperatorsStruct)",
            "explicit operator byte(CheckedOperatorsStruct)",
            "explicit operator checked byte(CheckedOperatorsStruct)",
            "operator \\>\\>\\>(CheckedOperatorsStruct, int)",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), h2Headings.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(h2Headings, h => h.Contains("op_", StringComparison.Ordinal));

        // Assert: every heading has its own anchor, so a checked operator and its unchecked
        // counterpart are linked separately
        var anchors = h2Headings.Select(PageAnchorAllocator.Slug).ToList();
        Assert.Equal(anchors.Count, anchors.Distinct(StringComparer.Ordinal).Count());
        Assert.NotEqual(
            PageAnchorAllocator.Slug("operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)"),
            PageAnchorAllocator.Slug("operator +(CheckedOperatorsStruct, CheckedOperatorsStruct)"));
    }

    /// <summary>
    ///     Validates that the XML documentation summary of a checked explicit conversion is found
    ///     through its <c>~TargetType</c> member ID suffix and appears on the <c>operators.md</c> page.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TypeWithCheckedConversion_OperatorsPageContainsSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the checked conversion's section carries its own summary
        Assert.True(factory.Writers.TryGetValue(
            "ApiMark.DotNet.Fixtures/CheckedOperatorsStruct/operators", out var writer));
        var operations = writer!.Operations.ToList();
        var start = operations.FindIndex(op =>
            op is HeadingOperation { Level: 2 } h && h.Text == "explicit operator checked byte(CheckedOperatorsStruct)");
        Assert.True(start >= 0, "Expected the checked explicit conversion heading");
        var paragraphs = operations.Skip(start + 1)
            .TakeWhile(op => op is not HeadingOperation { Level: <= 2 })
            .OfType<ParagraphOperation>()
            .Select(p => p.Text)
            .ToList();
        Assert.Contains("Narrows an instance to a byte with overflow checking.", paragraphs);
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a public nested class inside an outer type receives a dedicated page
    ///     at <c>{NamespacePath}/{OuterTypeName}/{NestedTypeName}</c> in the writer factory.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_NestedClass_CreatesNestedClassPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the nested type page must exist at the hierarchical key
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/OuterClass/Inner"),
            "Expected a dedicated page for OuterClass.Inner at ApiMark.DotNet.Fixtures/OuterClass/Inner");
    }

    /// <summary>
    ///     Validates that the outer type page includes a "Nested Types" H2 section with a
    ///     table row for each visible nested type so readers can navigate to them.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_NestedClass_ListedOnOuterClassPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: outer type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/OuterClass", out var outerWriter),
            "Expected a type page for OuterClass");
        var operations = outerWriter.Operations.ToList();

        // Assert: a "Nested Types" heading must be present
        var nestedIndex = operations.FindIndex(op => op is HeadingOperation h && h.Level == 2 && h.Text == "Nested Types");
        Assert.True(nestedIndex >= 0, "Expected 'Nested Types' H2 heading on OuterClass page");

        // Assert: the table immediately following must contain a row for Inner
        var nestedTable = operations.Skip(nestedIndex + 1).OfType<TableOperation>().First();
        Assert.Contains(nestedTable.Rows, row => row[0].Contains("Inner", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the dedicated page for a public nested class contains the XML
    ///     summary authored on that nested type.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_NestedClass_PageContainsSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the nested type page must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/OuterClass/Inner", out var nestedWriter),
            "Expected a dedicated page for OuterClass.Inner");
        var paragraphs = nestedWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("A public nested class inside OuterClass", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a conversion operator whose return type is a nested type resolves its
    ///     XML documentation correctly, confirming that the <c>~ReturnType</c> suffix in the XML
    ///     doc member ID uses <c>.</c> as the separator (matching the XML doc format) rather than
    ///     the <c>/</c> separator used by Cecil's <c>FullName</c>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ConversionOperatorReturningNestedType_OperatorsPageContainsSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the operators page for OperatorsStruct must exist
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/OperatorsStruct/operators", out var opsWriter),
            "Expected operators page for OperatorsStruct");
        var paragraphs = opsWriter.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Wraps this instance as a Wrapped value", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that single-file output writes all API surface into a single <c>api</c>
    ///     writer with H1 assembly title, H2 namespace, H3 type, and H4 member headings,
    ///     no group headings (Constructors/Methods/Properties), and a compact bullet-list
    ///     paragraph summarizing each type's members.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_SingleFileOutput_WritesSingleApiMarkdown()
    {
        // Arrange: configure with SingleFile format so all output goes into one api.md file
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(
            factory,
            new EmitConfig { Format = OutputFormat.SingleFile },
            new InMemoryContext());

        // Assert: exactly one writer, keyed "api"
        Assert.Single(factory.Writers);
        Assert.True(factory.Writers.TryGetValue("api", out var writer), "Expected a single api writer for single-file output");
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();

        // Assert: H1 is the assembly-level title ending with "API Reference"
        Assert.Contains(headings, h => h.Level == 1 && h.Text.EndsWith("API Reference", StringComparison.Ordinal));

        // Assert: H2 is the namespace heading
        Assert.Contains(
            headings,
            h => h.Level == 2 && h.Text.Contains("ApiMark.DotNet.Fixtures", StringComparison.Ordinal));

        // Assert: H3 is a type heading — SampleClass is always present in the fixture assembly
        Assert.Contains(headings, h => h.Level == 3 && h.Text == "SampleClass");

        // Assert: H4 is a member heading — constructor or method contains parentheses
        Assert.Contains(
            headings,
            h => h.Level == 4 && h.Text.Contains('('));

        // Assert: no group headings — single-file format emits members directly without section labels
        Assert.DoesNotContain(headings, h => h.Text == "Constructors");
        Assert.DoesNotContain(headings, h => h.Text == "Methods");
        Assert.DoesNotContain(headings, h => h.Text == "Properties");

        // Assert: at least one compact bullet-list paragraph summarizing members is emitted
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("- **", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a method with an <c>&lt;example&gt;&lt;code&gt;</c> block emits
    ///     a <see cref="CodeBlockOperation"/> on its member detail page (gradual-disclosure).
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_MethodWithExample_EmitsCodeBlockOnMemberPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: GetGreeting has a parameter so it gets its own member page
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExampleDocClass/GetGreeting", out var writer),
            "Expected member page for ExampleDocClass.GetGreeting");
        var codeBlocks = writer.Operations.OfType<CodeBlockOperation>().ToList();

        // Assert: at least one csharp code block is emitted from the <example><code> content
        Assert.Contains(codeBlocks, cb => cb.Language == "csharp" && cb.Code.Contains("GetGreeting", StringComparison.Ordinal));
    }

    /// <summary>Validates that a <c>lang</c> attribute on an example code block flows to the emitted code fence in both output formats.</summary>
    [Fact]
    public void DotNetGenerator_Generate_ExampleWithLangAttribute_EmitsMatchingCodeFenceLanguage()
    {
        // Arrange
        var gradual = new InMemoryMarkdownWriterFactory();
        var single = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(gradual, new EmitConfig(), new InMemoryContext());
        generator.Parse(new InMemoryContext()).Emit(single, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        var memberBlocks = gradual.Writers["ApiMark.DotNet.Fixtures/LangExampleClass/Configure"].Operations.OfType<CodeBlockOperation>().ToList();
        var singleBlocks = single.GetWriter("", "api").Operations.OfType<CodeBlockOperation>().ToList();
        foreach (var blocks in new[] { memberBlocks, singleBlocks })
        {
            Assert.Contains(blocks, b => b.Language == "xml" && b.Code.Contains("setting", StringComparison.Ordinal));
            Assert.Contains(blocks, b => b.Language == "powershell" && b.Code.Contains("Get-Item", StringComparison.Ordinal));
            Assert.Contains(blocks, b => b.Language == "csharp" && b.Code.Contains("plain", StringComparison.Ordinal));
            Assert.Contains(blocks, b => b.Language == "csharp" && b.Code.Contains("var x = 1", StringComparison.Ordinal));
        }
    }

    /// <summary>Validates that the Visibility option defaults to <c>PublicAndProtected</c> and is independent of EnforceDocsVisibility.</summary>
    [Fact]
    public void DotNetGeneratorOptions_Defaults_VisibilityIsPublicAndProtectedWithNoEnforcement()
    {
        // Act
        var options = new DotNetGeneratorOptions();

        // Assert
        Assert.Equal(ApiVisibility.PublicAndProtected, options.Visibility);
        Assert.Null(options.EnforceDocsVisibility);
    }

    /// <summary>
    ///     Validates that a method with an <c>&lt;example&gt;&lt;code&gt;</c> block emits
    ///     a <see cref="CodeBlockOperation"/> in the single-file output.
    /// </summary>
    [Fact]
    public void DotNetGenerator_SingleFile_MethodWithExample_EmitsCodeBlock()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());
        var config = new EmitConfig { Format = OutputFormat.SingleFile };

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, config, new InMemoryContext());

        // Assert: single-file writes exactly one "api" file
        Assert.True(factory.Writers.TryGetValue("api", out var writer), "Expected single-file api writer");
        var codeBlocks = writer.Operations.OfType<CodeBlockOperation>().ToList();

        // Assert: at least one csharp code block from the ExampleDocClass.GetGreeting example
        Assert.Contains(codeBlocks, cb => cb.Language == "csharp" && cb.Code.Contains("GetGreeting", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Regression test: methods whose parameter types include generic instantiations
    ///     (e.g. <c>IEnumerable&lt;string&gt;</c>, <c>IReadOnlyDictionary&lt;string,object&gt;</c>,
    ///     <c>Action&lt;string&gt;</c>) must resolve their XML documentation and render the
    ///     authored <c>&lt;summary&gt;</c> text on the member detail page rather than
    ///     <c>No description provided.</c>
    ///     Root cause: Cecil's <c>TypeReference.FullName</c> encodes generics as
    ///     <c>TypeName`N&lt;Arg1,Arg2&gt;</c> but XML doc IDs require <c>TypeName{Arg1,Arg2}</c>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_MethodWithGenericParameterTypes_RendersXmlDocSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: GenericParameterClass.Process has parameters with generic types → gets its own page
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/GenericParameterClass/Process", out var processWriter),
            "Expected member page for GenericParameterClass.Process");

        var processParagraphs = processWriter!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(processParagraphs, p => p.Contains("Processes a sequence of names"));
        Assert.DoesNotContain(processParagraphs, p => p.Contains("No description provided"));

        // Assert: GenericParameterClass.Configure has an Action<string> parameter → gets its own page
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/GenericParameterClass/Configure", out var configureWriter),
            "Expected member page for GenericParameterClass.Configure");

        var configureParagraphs = configureWriter!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(configureParagraphs, p => p.Contains("Applies an action to a configured value"));
        Assert.DoesNotContain(configureParagraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that bare <c>&lt;inheritdoc /&gt;</c> on a method whose parameters are
    ///     generic types (<c>IEnumerable&lt;string&gt;</c>) resolves the inherited summary
    ///     from the interface. This exercises the intersection of inheritdoc chain resolution
    ///     and the generic-type XML doc ID encoding fix.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_BareInheritdoc_GenericParamMethod_SingleGeneric_ResolvesSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: GenericParamImplementation.Process has a generic param → gets its own page
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/GenericParamImplementation/Process", out var writer),
            "Expected member page for GenericParamImplementation.Process");

        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Processes a sequence of items"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that bare <c>&lt;inheritdoc /&gt;</c> on a method whose parameters are
    ///     multiple generic types (<c>IReadOnlyDictionary&lt;string,object&gt;</c> and
    ///     <c>Action&lt;string&gt;</c>) resolves the inherited summary from the interface.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_BareInheritdoc_GenericParamMethod_MultipleGenerics_ResolvesSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Transform has IReadOnlyDictionary<string,object> and Action<string> params → gets its own page
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/GenericParamImplementation/Transform", out var writer),
            "Expected member page for GenericParamImplementation.Transform");

        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Transforms data using the provided callback"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that <c>&lt;inheritdoc cref="..." /&gt;</c> using the short C# alias form
    ///     (e.g. <c>IEnumerable{string}</c>) resolves the summary from the referenced method.
    ///     The C# compiler normalizes the alias to the fully-qualified CLR form in the
    ///     compiled XML, so both alias and fully-qualified styles must work identically.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CrefInheritdoc_GenericParamMethod_ShortAliasForm_ResolvesSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: RunProcessShortForm has an IEnumerable<string> param → gets its own page
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/CrefGenericDocClass/RunProcessShortForm", out var writer),
            "Expected member page for CrefGenericDocClass.RunProcessShortForm");

        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Processes a sequence of items"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that <c>&lt;inheritdoc cref="..." /&gt;</c> using the fully-qualified CLR
    ///     form (e.g. <c>System.Collections.Generic.IEnumerable{System.String}</c>) resolves
    ///     the summary from the referenced method.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CrefInheritdoc_GenericParamMethod_FullyQualifiedForm_ResolvesSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: RunProcessFullyQualified uses fully-qualified cref → same resolution
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/CrefGenericDocClass/RunProcessFullyQualified", out var writer),
            "Expected member page for CrefGenericDocClass.RunProcessFullyQualified");

        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Processes a sequence of items"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that <c>&lt;inheritdoc cref="..." /&gt;</c> using the short alias form
    ///     resolves the summary for a method with multiple generic parameter types.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CrefInheritdoc_MultipleGenericParams_ShortAliasForm_ResolvesSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: RunTransformShortForm inherits from Transform via short-form cref
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/CrefGenericDocClass/RunTransformShortForm", out var writer),
            "Expected member page for CrefGenericDocClass.RunTransformShortForm");

        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Transforms data using the provided callback"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>
    ///     Validates that <c>&lt;inheritdoc cref="..." /&gt;</c> using the fully-qualified CLR
    ///     form resolves the summary for a method with multiple generic parameter types.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CrefInheritdoc_MultipleGenericParams_FullyQualifiedForm_ResolvesSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: RunTransformFullyQualified inherits from Transform via fully-qualified cref
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/CrefGenericDocClass/RunTransformFullyQualified", out var writer),
            "Expected member page for CrefGenericDocClass.RunTransformFullyQualified");

        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Transforms data using the provided callback"));
        Assert.DoesNotContain(paragraphs, p => p.Contains("No description provided"));
    }

    /// <summary>Validates that constructing <see cref="DotNetGenerator"/> with a null options argument throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void DotNetGenerator_Constructor_NullOptions_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new DotNetGenerator(null!));
    }

    /// <summary>Validates that <see cref="DotNetGenerator.Parse"/> throws <see cref="FileNotFoundException"/> when the assembly path does not exist.</summary>
    [Fact]
    public void DotNetGenerator_Parse_MissingAssemblyPath_ThrowsFileNotFoundException()
    {
        // Arrange
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = "/nonexistent/path/assembly.dll",
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
        };
        var generator = new DotNetGenerator(options);

        // Act / Assert
        Assert.Throws<FileNotFoundException>(() => generator.Parse(new InMemoryContext()));
    }

    /// <summary>Validates that an internal static NamespaceDoc class is excluded from the generated type listing.</summary>
    [Fact]
    public void DotNetGenerator_Generate_NamespaceDocClass_ExcludedFromTypeListing()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the namespace type table must not contain a row for NamespaceDoc
        var nsWriter = factory.Writers["ApiMark.DotNet.Fixtures"];
        var typeTable = nsWriter.Operations.OfType<TableOperation>().FirstOrDefault(t => t.Headers[0] == "Type");
        if (typeTable != null)
        {
            Assert.DoesNotContain(
                typeTable.Rows,
                row => row[0].Contains("NamespaceDoc", StringComparison.Ordinal));
        }
    }

    /// <summary>Validates that <see cref="DotNetGenerator.Parse"/> throws <see cref="ArgumentNullException"/> when context is null.</summary>
    [Fact]
    public void DotNetGenerator_Parse_NullContext_ThrowsArgumentNullException()
    {
        // Arrange
        var generator = new DotNetGenerator(BuildOptions());

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => generator.Parse(null!));
    }

    /// <summary>Validates that <see cref="DotNetGenerator.CheckDocumentationCoverage"/> throws when called before <see cref="DotNetGenerator.Parse"/>.</summary>
    [Fact]
    public void DotNetGenerator_CheckDocumentationCoverage_BeforeParse_ThrowsInvalidOperationException()
    {
        // Arrange
        var options = BuildOptions();
        options.EnforceDocsVisibility = ApiVisibility.Public;
        var generator = new DotNetGenerator(options);

        // Act / Assert
        var ex = Assert.Throws<InvalidOperationException>(() => generator.CheckDocumentationCoverage(null));
        Assert.Contains(nameof(DotNetGenerator.Parse), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.CheckDocumentationCoverage"/> throws when
    ///     <see cref="DotNetGeneratorOptions.EnforceDocsVisibility"/> was never configured.
    /// </summary>
    [Fact]
    public void DotNetGenerator_CheckDocumentationCoverage_EnforceDocsVisibilityNotSet_ThrowsInvalidOperationException()
    {
        // Arrange — EnforceDocsVisibility deliberately left null (disabled)
        var generator = new DotNetGenerator(BuildOptions());
        generator.Parse(new InMemoryContext());

        // Act / Assert
        var ex = Assert.Throws<InvalidOperationException>(() => generator.CheckDocumentationCoverage(null));
        Assert.Contains(nameof(DotNetGeneratorOptions.EnforceDocsVisibility), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.CheckDocumentationCoverage"/> can be called
    ///     between <see cref="DotNetGenerator.Parse"/> and <see cref="IApiEmitter.Emit"/>, and
    ///     returns a result consistent with <see cref="DocumentationCoverageChecker"/> directly.
    /// </summary>
    [Fact]
    public void DotNetGenerator_CheckDocumentationCoverage_AfterParse_ReturnsViolationsAndAllowsSubsequentEmit()
    {
        // Arrange
        var options = BuildOptions();
        options.EnforceDocsVisibility = ApiVisibility.Public;
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        var emitter = generator.Parse(new InMemoryContext());
        var result = generator.CheckDocumentationCoverage(null);

        // Assert — SampleClass.Refresh is intentionally undocumented in the real fixture XML doc
        Assert.True(result.HasViolations);
        Assert.Contains(result.UndocumentedItems, i => i.DisplayName.Contains("Refresh", StringComparison.Ordinal));

        // Assert — Emit can still be invoked normally after the coverage check runs
        emitter.Emit(factory, new EmitConfig(), new InMemoryContext());
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/SampleClass"));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.Parse"/> resolves cross-assembly bare
    ///     <c>&lt;inheritdoc /&gt;</c> content when <see cref="DotNetGeneratorOptions.ReferencePaths"/>
    ///     is configured to point at the external "base library" fixture's output — proving the
    ///     full pipeline: Mono.Cecil assembly-resolver seeding, external base-type/interface
    ///     resolution while building the inheritance chain, and <see cref="ExternalXmlDocResolver"/>
    ///     fallback in <see cref="XmlDocReader"/>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_ExternalBaseWithReferencePaths_ResolvesInheritedDocumentation()
    {
        // Arrange
        var options = BuildOptions();
        options.ReferencePaths = [FixturePaths.GetExternalFixtureDll()];
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the interface method page carries purely-inherited content resolved from the
        // external assembly's interface member.
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExternalInheritDocClass/ExternalInterfaceMethod", out var interfaceWriter),
            "Expected member detail page for ExternalInheritDocClass.ExternalInterfaceMethod");
        var interfaceParagraphs = interfaceWriter!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(interfaceParagraphs, p => p.Contains("Performs the external interface method's action."));

        // Assert: the overridden method page also resolves its bare inheritdoc against the
        // external BASE CLASS member (as opposed to the external interface above), proving both
        // external base-class and external-interface resolution work end-to-end in the same run.
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExternalInheritDocClass/DescribeBase", out var baseWriter),
            "Expected member detail page for ExternalInheritDocClass.DescribeBase");
        var baseParagraphs = baseWriter!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(baseParagraphs, p => p.Contains("Describes the base implementation."));
    }

    /// <summary>
    ///     Regression test proving that blank (empty/whitespace-only) entries in
    ///     <see cref="DotNetGeneratorOptions.ReferencePaths"/> are silently skipped before seeding
    ///     the Mono.Cecil assembly resolver's search directories, rather than resolving to the
    ///     current working directory and causing a spurious search directory or a resolution
    ///     error. The real fixture reference path is still resolved correctly alongside the blank
    ///     entries.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_ReferencePathsContainsBlankEntries_SkipsBlanksAndResolvesRealPath()
    {
        // Arrange: blank/whitespace entries interspersed with the one real reference path
        var options = BuildOptions();
        options.ReferencePaths = ["", "   ", FixturePaths.GetExternalFixtureDll()];
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act: Parse/Emit must complete without throwing despite the blank entries
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the real reference path still resolves inherited documentation normally,
        // proving the blank entries were skipped rather than causing an error or masking the
        // real path's search directory
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExternalInheritDocClass/ExternalInterfaceMethod", out var interfaceWriter),
            "Expected member detail page for ExternalInheritDocClass.ExternalInterfaceMethod");
        var interfaceParagraphs = interfaceWriter!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(interfaceParagraphs, p => p.Contains("Performs the external interface method's action."));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.Parse"/> resolves a bare
    ///     <c>&lt;inheritdoc /&gt;</c> across <em>two</em> external hops: the locally-defined
    ///     override's immediate external base member (<c>ExternalMidBaseClass.DescribeGrand</c>)
    ///     is itself an undocumented bare <c>&lt;inheritdoc /&gt;</c> override, so resolution must
    ///     continue up to <c>ExternalGrandBaseClass.DescribeGrand</c> to find real documentation
    ///     text. This proves the inheritance chain now recurses into resolvable external base
    ///     types rather than stopping at the first external candidate.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_ExternalBaseTwoHops_ResolvesInheritedDocumentationAcrossBothHops()
    {
        // Arrange
        var options = BuildOptions();
        options.ReferencePaths = [FixturePaths.GetExternalFixtureDll()];
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the second-hop grandparent's summary text is found, not the mid-tier's
        // undocumented bare inheritdoc override
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExternalTwoHopInheritDocClass/DescribeGrand", out var writer),
            "Expected member detail page for ExternalTwoHopInheritDocClass.DescribeGrand");
        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("Describes the grandparent implementation."));
    }

    /// <summary>
    ///     Regression test proving that <see cref="DotNetGenerator.Parse"/> resolves cross-assembly
    ///     bare <c>&lt;inheritdoc /&gt;</c> content even when a <see cref="DotNetGeneratorOptions.ReferencePaths"/>
    ///     entry names an existing directory with different casing than its real on-disk spelling
    ///     — proving that the reference-directory pipeline normalizes each path to its actual
    ///     casing (<see cref="ApiMark.Core.PathHelpers.NormalizeCase"/>) <em>before</em> filtering
    ///     by <see cref="Directory.Exists(string)"/>, rather than discarding a differently-cased
    ///     directory before normalization gets a chance to resolve it. This mirrors the pattern
    ///     used by <c>PathHelpers</c>'s own case-normalization tests of comparing against real,
    ///     enumerated directory entries, so the test does not require a case-sensitive host to
    ///     run — however, it only proves the fix is actually exercised (rather than trivially
    ///     passing regardless of the fix) on a case-sensitive file system such as the CI matrix's
    ///     <c>ubuntu-latest</c> runner; on a case-insensitive host the OS itself resolves the
    ///     differently-cased path, so this test cannot by itself distinguish fixed from unfixed
    ///     behavior there.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_ReferencePathHasDifferentCasingThanOnDisk_StillResolvesInheritedDocumentation()
    {
        // Arrange: copy the external fixture DLL/XML doc into a fresh temp directory with a
        // known, specific mixed-case spelling, then reference it with a differently-cased
        // directory segment.
        var tempRoot = Path.Join(Path.GetTempPath(), "ApiMarkDotNetGeneratorTests_" + Guid.NewGuid().ToString("N"));
        var actualSubDir = Path.Join(tempRoot, "MyLib");
        Directory.CreateDirectory(actualSubDir);
        try
        {
            var actualDllPath = Path.Join(actualSubDir, Path.GetFileName(FixturePaths.GetExternalFixtureDll()));
            var actualXmlPath = Path.Join(actualSubDir, Path.GetFileName(FixturePaths.GetExternalFixtureXmlDoc()));
            File.Copy(FixturePaths.GetExternalFixtureDll(), actualDllPath);
            File.Copy(FixturePaths.GetExternalFixtureXmlDoc(), actualXmlPath);

            // A differently-cased spelling of the same directory (upper-cased last segment).
            var differentlyCasedDir = Path.Join(tempRoot, "MYLIB");
            var differentlyCasedDllPath = Path.Join(differentlyCasedDir, Path.GetFileName(actualDllPath));

            var options = BuildOptions();
            options.ReferencePaths = [differentlyCasedDllPath];
            var factory = new InMemoryMarkdownWriterFactory();
            var generator = new DotNetGenerator(options);

            // Act
            generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert: the interface method page carries the externally-inherited content,
            // proving the differently-cased search directory was still added to the Mono.Cecil
            // assembly resolver and resolved documentation successfully.
            Assert.True(
                factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExternalInheritDocClass/ExternalInterfaceMethod", out var writer),
                "Expected member detail page for ExternalInheritDocClass.ExternalInterfaceMethod");
            var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
            Assert.Contains(paragraphs, p => p.Contains("Performs the external interface method's action."));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.Parse"/> and the subsequent
    ///     <see cref="IApiEmitter.Emit"/> complete without throwing, and leave cross-assembly
    ///     <c>&lt;inheritdoc /&gt;</c> content unresolved (absent), when
    ///     <see cref="DotNetGeneratorOptions.ReferencePaths"/> is left at its default empty list —
    ///     confirming the prior/unchanged behavior and that the defensive
    ///     <c>AssemblyResolutionException</c> catch in the inheritance-chain builder still holds.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_ExternalBaseWithoutReferencePaths_LeavesInheritDocUnresolved()
    {
        // Arrange: ReferencePaths intentionally left at its default empty list
        var options = BuildOptions();
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: Parse/Emit completed without throwing, and the member page exists but does not
        // carry the externally-inherited summary text
        Assert.True(
            factory.Writers.TryGetValue("ApiMark.DotNet.Fixtures/ExternalInheritDocClass/ExternalInterfaceMethod", out var writer),
            "Expected member detail page for ExternalInheritDocClass.ExternalInterfaceMethod");
        var paragraphs = writer!.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.DoesNotContain(paragraphs, p => p.Contains("Performs the external interface method's action."));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.ResolveReferenceSearchDirectory"/> resolves a
    ///     bare file name with no directory component (e.g. as produced by
    ///     <c>--reference-paths External.dll</c>) to the current working directory, rather than
    ///     an empty string that would be silently filtered out before reaching the Mono.Cecil
    ///     assembly resolver.
    /// </summary>
    [Fact]
    public void DotNetGenerator_ResolveReferenceSearchDirectory_BareFileNameWithNoDirectory_ResolvesToCurrentDirectory()
    {
        // Arrange: a reference path with no directory separator at all
        const string bareFileName = "External.dll";
        var expectedDirectory = Directory.GetCurrentDirectory();

        // Act
        var resolvedDirectory = DotNetGenerator.ResolveReferenceSearchDirectory(bareFileName);

        // Assert: Path.GetFullPath is applied before Path.GetDirectoryName, so the bare file name
        // expands against the current working directory first and yields a non-empty directory
        // equal to it, instead of GetDirectoryName("External.dll") == "" being filtered out.
        Assert.False(string.IsNullOrEmpty(resolvedDirectory));
        Assert.Equal(expectedDirectory, resolvedDirectory);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.Parse"/> propagates the configured
    ///     <see cref="DotNetGeneratorOptions.LibraryDescription"/> unchanged into the resulting
    ///     model's <see cref="DotNetAstModel.Options"/>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_WithLibraryDescription_PropagatesToModelOptions()
    {
        // Arrange
        var options = BuildOptions();
        options.LibraryDescription = "A fast geometry library.";
        var generator = new DotNetGenerator(options);

        // Act
        var emitter = (DotNetEmitter)generator.Parse(new InMemoryContext());

        // Assert: the option is threaded through unchanged into the parsed model
        Assert.Equal("A fast geometry library.", emitter.Model.Options.LibraryDescription);
    }

    /// <summary>
    ///     Regression guard for Issue 1 (broken links to nested types): walks every generated
    ///     Markdown page from the gradual-disclosure emitter, extracts every intra-doc link of the
    ///     form <c>[Text](relative/path.md)</c>, resolves it relative to the page that contains it,
    ///     and asserts the resolved target page actually exists. This exercises every nested-type
    ///     link (including the two-levels-deep <c>TwoLevelNestedClass.Middle.Inner</c> and the
    ///     cross-type references from <c>NestedTypeConsumerClass</c>) end-to-end rather than
    ///     spot-checking individual cases.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_GradualDisclosure_EveryGeneratedLinkResolvesToExistingPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: every [Text](path.md) link found in every page's paragraphs and tables must
        // resolve — relative to its containing page's folder — to a page that was actually created
        var linkPattern = PageLinkPattern();
        var brokenLinks = new List<string>();

        foreach (var (pageKey, writer) in factory.Writers)
        {
            var sourceFolder = pageKey.Contains('/', StringComparison.Ordinal)
                ? pageKey[..pageKey.LastIndexOf('/')]
                : string.Empty;

            var texts = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text)
                .Concat(writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows.SelectMany(r => r)))
                .Concat(writer.Operations.OfType<LinkOperation>().Select(l => $"[{l.Text}]({l.RelativePath})"));

            foreach (var text in texts)
            {
                foreach (var relativePath in linkPattern.Matches(text).Select(m => m.Groups[1].Value))
                {
                    var targetKey = ResolveRelativeLink(sourceFolder, relativePath);
                    if (!factory.Writers.ContainsKey(targetKey))
                    {
                        brokenLinks.Add($"{pageKey} -> {relativePath} (resolved: {targetKey})");
                    }
                }
            }
        }

        Assert.True(brokenLinks.Count == 0, $"Broken links found:\n{string.Join('\n', brokenLinks)}");
    }

    /// <summary>
    ///     Regression guard for the cref-link-index/page-emission mismatch flagged in PR review:
    ///     a type with no own members or operators (a pure container for a nested type, such as
    ///     <c>TwoLevelNestedClass</c>, whose only content is the nested <c>Middle</c> class) must
    ///     still get its nested-type page(s) written. Before the fix, <c>WriteTypePage</c> returned
    ///     before reaching <c>WriteNestedTypesSection</c> whenever the containing type itself had
    ///     no members/operators, so <c>Middle.md</c> and <c>Middle/Inner.md</c> were silently never
    ///     created even though <c>DotNetGenerator.CollectTypeCrefLinkIndex</c> unconditionally
    ///     recursed into them and marked them as valid cref-link targets — a cref resolving to
    ///     either page would have linked to a file that did not exist.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_GradualDisclosure_MemberlessContainerType_WritesNestedTypePages()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: TwoLevelNestedClass itself has no own members, but its nested Middle (also
        // memberless) and Middle's nested Inner must still each get a written page
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/TwoLevelNestedClass"),
            "Expected TwoLevelNestedClass.md to be created");
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/TwoLevelNestedClass/Middle"),
            "Expected TwoLevelNestedClass/Middle.md to be created even though TwoLevelNestedClass has no own members");
        Assert.True(
            factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/TwoLevelNestedClass/Middle/Inner"),
            "Expected TwoLevelNestedClass/Middle/Inner.md to be created even though Middle has no own members");
    }

    /// <summary>
    ///     Resolves a Markdown-relative link path against the folder of the page containing it,
    ///     collapsing <c>.</c> and <c>..</c> segments, and strips the trailing <c>.md</c> extension
    ///     so the result can be compared against <see cref="InMemoryMarkdownWriterFactory"/> page keys.
    /// </summary>
    /// <param name="sourceFolder">Folder of the page containing the link (may be empty for root).</param>
    /// <param name="relativePath">The raw relative path captured from the Markdown link target.</param>
    /// <returns>The normalized page key the link should resolve to.</returns>
    private static string ResolveRelativeLink(string sourceFolder, string relativePath)
    {
        var withoutExtension = relativePath.EndsWith(".md", StringComparison.Ordinal)
            ? relativePath[..^3]
            : relativePath;
        var combined = sourceFolder.Length > 0 ? $"{sourceFolder}/{withoutExtension}" : withoutExtension;

        var stack = new List<string>();
        foreach (var segment in combined.Split('/'))
        {
            switch (segment)
            {
                case "" or ".":
                    continue;
                case "..":
                    if (stack.Count > 0)
                    {
                        stack.RemoveAt(stack.Count - 1);
                    }

                    break;
                default:
                    stack.Add(segment);
                    break;
            }
        }

        return string.Join('/', stack);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.MapAccessorReferenceToPropertyId"/> maps an
    ///     explicit indexer getter override reference to the interface property's XML doc ID,
    ///     including the index parameter type list.
    /// </summary>
    [Fact]
    public void DotNetGenerator_MapAccessorReferenceToPropertyId_ExplicitIndexerGetterOverride_IncludesIndexParameter()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var implType = assembly.MainModule.Types.First(t => t.Name == "ExplicitIndexerClass");
        var property = implType.Properties.Single();
        var overrideRef = property.GetMethod!.Overrides.Single();

        // Act
        var propertyId = DotNetGenerator.MapAccessorReferenceToPropertyId(overrideRef, "get_");

        // Assert
        Assert.Equal("P:ApiMark.DotNet.Fixtures.IIndexerSource.Item(System.Int32)", propertyId);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.MapAccessorReferenceToPropertyId"/> maps an
    ///     explicit indexer setter override reference to the interface property's XML doc ID,
    ///     including the index parameter type list but excluding the trailing <c>value</c> parameter.
    /// </summary>
    [Fact]
    public void DotNetGenerator_MapAccessorReferenceToPropertyId_ExplicitIndexerSetterOverride_ExcludesValueParameter()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var implType = assembly.MainModule.Types.First(t => t.Name == "ExplicitIndexerClass");
        var property = implType.Properties.Single();
        var overrideRef = property.SetMethod!.Overrides.Single();

        // Act
        var propertyId = DotNetGenerator.MapAccessorReferenceToPropertyId(overrideRef, "set_");

        // Assert: the trailing "value" parameter is excluded; only the index parameter remains
        Assert.Equal("P:ApiMark.DotNet.Fixtures.IIndexerSource.Item(System.Int32)", propertyId);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.BuildMethodIdFromReference"/> (used to resolve
    ///     explicit-interface-override targets) produces the same <c>``N</c> generic-arity suffix
    ///     as <see cref="DotNetEmitter.BuildMemberId"/> (used to build the interface method's own
    ///     ID), so an explicit override of a generic interface method correctly links to it.
    /// </summary>
    [Fact]
    public void DotNetGenerator_BuildMethodIdFromReference_ExplicitGenericInterfaceOverride_MatchesInterfaceMethodId()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var implType = assembly.MainModule.Types.First(t => t.Name == "GenericOverrideClass");
        var ifaceType = assembly.MainModule.Types.First(t => t.Name == "IGenericOverrideSource");
        var overrideMethod = implType.Methods.First(m => m.Overrides.Count > 0);
        var overrideRef = overrideMethod.Overrides.Single();
        var ifaceMethod = ifaceType.Methods.Single(m => m.Name == "Wrap");

        // Act
        var targetIdFromOverrideReference = DotNetGenerator.BuildMethodIdFromReference(overrideRef);
        var ifaceMethodId = DotNetEmitter.BuildMemberId(ifaceMethod);

        // Assert: both builders must produce the identical ID, including the ``1 arity suffix,
        // for the explicit override to resolve against the interface method's documentation
        Assert.Equal(ifaceMethodId, targetIdFromOverrideReference);
        Assert.Contains("``1", targetIdFromOverrideReference);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.BuildMethodIdFromReference"/> gives a checked
    ///     explicit conversion the same <c>~TargetType</c> suffix as
    ///     <see cref="DotNetEmitter.BuildMemberId"/>, so an inheritdoc or explicit-override chain
    ///     through it finds its documentation.
    /// </summary>
    [Fact]
    public void DotNetGenerator_BuildMethodIdFromReference_CheckedExplicitConversion_MatchesMemberId()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = assembly.MainModule.Types.Single(t => t.Name == "CheckedOperatorsStruct").Methods
            .Single(m => m.Name == "op_CheckedExplicit");

        // Act
        var referenceId = DotNetGenerator.BuildMethodIdFromReference(method);

        // Assert
        Assert.Equal(DotNetEmitter.BuildMemberId(method), referenceId);
        Assert.EndsWith("~System.Byte", referenceId, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.BuildMethodIdFromReference"/> gives a conversion
    ///     operator of a generic type nested in a generic type the member ID the compiler writes,
    ///     with the constructed nested source type's arguments attached to each type's own name, so
    ///     an inheritdoc or explicit-override chain through it finds its documentation.
    /// </summary>
    [Fact]
    public void DotNetGenerator_BuildMethodIdFromReference_NestedGenericConversion_MatchesCompilerXmlDocId()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = assembly.MainModule.GetTypes()
            .Single(t => t.FullName == "ApiMark.DotNet.Fixtures.CrefNestedHost`1/Slot`1")
            .Methods.Single(m => m.Name == "op_Implicit");

        // Act
        var referenceId = DotNetGenerator.BuildMethodIdFromReference(method);

        // Assert: the literal ID from the fixture's compiler-written XML documentation file
        Assert.Equal(
            "M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.op_Implicit(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1})~`1",
            referenceId);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetGenerator.BuildMethodIdFromReference"/> names a static
    ///     constructor <c>#cctor</c>, as the compiler does, rather than its metadata name
    ///     <c>.cctor</c>, so the ID is the one <see cref="DotNetEmitter.BuildMemberId"/> builds and the
    ///     constructor's authored summary is found under it.
    /// </summary>
    [Fact]
    public void DotNetGenerator_BuildMethodIdFromReference_StaticConstructor_MatchesCompilerXmlDocId()
    {
        // Arrange: the fixture's documented static constructor and its compiler-written XML docs
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var staticConstructor = assembly.MainModule.Types.Single(t => t.Name == "StaticFixtureClass").Methods
            .Single(m => m.Name == DotNetEmitter.StaticConstructorMethodName);
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());

        // Act
        var referenceId = DotNetGenerator.BuildMethodIdFromReference(staticConstructor);

        // Assert: the compiler's ID, shared with BuildMemberId, under which the summary is found
        Assert.Equal("M:ApiMark.DotNet.Fixtures.StaticFixtureClass.#cctor", referenceId);
        Assert.Equal(DotNetEmitter.BuildMemberId(staticConstructor), referenceId);
        Assert.Equal("Initializes the fixture label.", xmlDocs.GetSummary(referenceId));
    }

    /// <summary>
    ///     Verifies that <see cref="DotNetGenerator.ComputeRootNamespaces"/> treats the global
    ///     namespace (empty string) as a sibling root that neither hides nor is hidden by others.
    /// </summary>
    [Fact]
    public void DotNetGenerator_ComputeRootNamespaces_GlobalNamespaceAmongNamespaces_TreatedAsSiblingRoot()
    {
        // Act
        var roots = DotNetGenerator.ComputeRootNamespaces(["", "A", "A.B", "C"]);

        // Assert
        Assert.Equal(["", "A", "C"], roots);
    }

    /// <summary>
    ///     Verifies that <see cref="DotNetGenerator.ComputeRootNamespaces"/> sorts the roots by ordinal value
    ///     under a culture whose comparison orders them differently (<c>Beta</c> before <c>alpha</c>).
    /// </summary>
    [Fact]
    public void DotNetGenerator_ComputeRootNamespaces_MixedCaseUnderSwedishCulture_UsesOrdinalOrder()
    {
        // Act
        var roots = CultureScope.Run("sv-SE", () => DotNetGenerator.ComputeRootNamespaces(["alpha", "Beta", "Beta.Inner", "_Gamma"]));

        // Assert
        Assert.Equal(["Beta", "_Gamma", "alpha"], roots);
    }

    /// <summary>
    ///     Verifies that the parsed model lists namespaces and each namespace's types in ordinal order
    ///     under a culture whose comparison orders the mixed-case fixture names differently.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_MixedCaseNamesUnderSwedishCulture_ListsNamespacesAndTypesInOrdinalOrder()
    {
        // Act
        var model = CultureScope.Run("sv-SE", () => ((DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext())).Model);

        // Assert: the upper-case child namespace and type names come first, as ordinal order puts them
        const string parent = "ApiMark.DotNet.Fixtures.OrdinalSort";
        Assert.Equal(
            [$"{parent}.Beta", $"{parent}.alpha"],
            model.AllNamespaces.Where(n => n.StartsWith(parent + ".", StringComparison.Ordinal)));
        Assert.Equal(["SortedMembers", "Zulu", "alphaShape"], model.ByNamespace[parent].Select(t => t.Name));
        Assert.Equal(model.AllNamespaces.OrderBy(n => n, StringComparer.Ordinal), model.AllNamespaces);
    }

    /// <summary>
    ///     Validates that a virtual method with an <c>in</c> parameter is listed on its type page with the
    ///     <c>in</c> keyword (never the raw <c>modreq(InAttribute)</c> IL text) and with the summary from
    ///     its XML doc comment, whose member ID uses the standard <c>@</c> by-reference marker
    ///     (regression for issue #98).
    /// </summary>
    [Fact]
    public void DotNetGenerator_TypePage_VirtualInParameter_RendersInKeywordAndXmlSummary()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the BeginContent row carries the in keyword and its documented summary
        var operations = factory.Writers["ApiMark.DotNet.Fixtures/InParameterDevice"].Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on InParameterDevice page");
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();
        var row = methodsTable.Rows.Single(r => r[0].Contains("BeginContent", StringComparison.Ordinal));
        Assert.Contains("BeginContent(in InParameterEvent e)", row[0], StringComparison.Ordinal);
        Assert.Equal("Called when a content scope begins.", row[2]);

        // Assert: no custom-modifier text leaks into any page name or any emitted operation
        Assert.DoesNotContain(factory.Writers.Keys, key => key.Contains("modreq", StringComparison.Ordinal));
        Assert.DoesNotContain(operations, op => OperationText(op).Contains("modreq", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the member page of a virtual method with an <c>in</c> parameter shows the
    ///     parameter description from its XML doc comment rather than the no-description placeholder.
    /// </summary>
    [Fact]
    public void DotNetGenerator_MemberPage_VirtualInParameter_ShowsParameterDescription()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: a table row (the parameters table) carries the documented description of "e"
        var operations = factory.Writers["ApiMark.DotNet.Fixtures/InParameterDevice/BeginContent"].Operations.ToList();
        var parameterRows = operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(parameterRows, r => r.Contains("The scope event."));
        Assert.DoesNotContain(operations, op => OperationText(op).Contains("modreq", StringComparison.Ordinal));
        Assert.DoesNotContain(operations, op => OperationText(op).Contains(DotNetEmitter.NoDescriptionPlaceholder, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a public type carrying <c>CompilerGeneratedAttribute</c> is skipped by default,
    ///     with no type page and no listing on its namespace page.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_CompilerGeneratedAttributeType_IsExcluded()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(ApiVisibility.All));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.DoesNotContain(factory.Writers.Keys, key => key.Contains("CompilerGeneratedMarkedClass", StringComparison.Ordinal));
        Assert.DoesNotContain(
            factory.Writers["ApiMark.DotNet.Fixtures"].Operations,
            op => OperationText(op).Contains("CompilerGeneratedMarkedClass", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the Test SDK's generated <c>AutoGeneratedProgram</c> entry point of a test
    ///     assembly is skipped by default even at <see cref="ApiVisibility.All"/>, so the global namespace
    ///     section (which it would be the only member of) disappears from single-file output, while
    ///     ordinary user types are still documented (regression for issue #113).
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_TestSdkEntryPoint_OmitsAutoGeneratedProgramAndGlobalNamespace()
    {
        // Arrange: write a synthesized test-style executable and its XML documentation to a temp folder
        var tempDir = Directory.CreateTempSubdirectory("ApiMarkEntryPointTest");
        try
        {
            var dllPath = Path.Join(tempDir.FullName, "EntryPointFixture.dll");
            var xmlPath = Path.Join(tempDir.FullName, "EntryPointFixture.xml");
            using (var module = EntryPointModuleBuilder.Create(string.Empty, "AutoGeneratedProgram"))
            {
                module.Write(dllPath);
            }

            File.WriteAllText(
                xmlPath,
                """
                <?xml version="1.0"?>
                <doc>
                    <assembly><name>EntryPointFixture</name></assembly>
                    <members>
                        <member name="T:Sample.App.Widget"><summary>A sample widget.</summary></member>
                    </members>
                </doc>
                """);

            var options = new DotNetGeneratorOptions
            {
                AssemblyPath = dllPath,
                XmlDocPath = xmlPath,
                Visibility = ApiVisibility.All,
            };
            var factory = new InMemoryMarkdownWriterFactory();
            var generator = new DotNetGenerator(options);

            // Act
            generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

            // Assert: neither the generated program nor the global namespace appears; Widget does
            var headings = factory.GetWriter("", "api").Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
            Assert.DoesNotContain(headings, h => h.Contains("AutoGeneratedProgram", StringComparison.Ordinal));
            Assert.DoesNotContain(headings, h => h.Contains("global namespace", StringComparison.Ordinal));
            Assert.Contains(headings, h => h.Contains(EntryPointModuleBuilder.WidgetName, StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(tempDir.FullName, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the constructors of types with <c>required</c> members — which the compiler
    ///     marks with its own <c>[Obsolete]</c> — are documented, while a constructor the source marks
    ///     <c>[Obsolete]</c> stays hidden unless obsolete members are included.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_RequiredMembersTypes_DocumentConstructors()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var obsoleteFactory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());
        new DotNetGenerator(BuildOptions(includeObsolete: true)).Parse(new InMemoryContext()).Emit(obsoleteFactory, new EmitConfig(), new InMemoryContext());

        // Assert: every type lists its compiler-marked constructor
        Assert.Contains(ConstructorRows(factory, "RequiredExportOptions"), row => row.Contains("RequiredExportOptions()", StringComparison.Ordinal));
        Assert.Contains(ConstructorRows(factory, "RequiredDerivedClass"), row => row.Contains("RequiredDerivedClass()", StringComparison.Ordinal));
        Assert.Contains(ConstructorRows(factory, "RequiredRecord"), row => row.Contains("RequiredRecord(int Id)", StringComparison.Ordinal));
        var rows = ConstructorRows(factory, "RequiredConstructorsClass");
        Assert.Contains(rows, row => row.Contains("RequiredConstructorsClass (2 overloads)", StringComparison.Ordinal));

        // Assert: the source-level [Obsolete] constructor is hidden by default and shown on request
        Assert.Contains(ConstructorRows(obsoleteFactory, "RequiredConstructorsClass"), row => row.Contains("RequiredConstructorsClass (3 overloads)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that ref structs — which the compiler marks with its own <c>[Obsolete]</c> — are
    ///     documented by default, while a ref struct the source marks <c>[Obsolete]</c> stays hidden
    ///     unless obsolete members are included.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_RefStructTypes_DocumentedByDefault()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var obsoleteFactory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());
        new DotNetGenerator(BuildOptions(includeObsolete: true)).Parse(new InMemoryContext()).Emit(obsoleteFactory, new EmitConfig(), new InMemoryContext());

        // Assert: the compiler-marked ref structs have pages and namespace rows by default
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/RefStructSample"), "RefStructSample should be documented");
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ReadOnlyRefStructSample"), "ReadOnlyRefStructSample should be documented");
        Assert.True(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/RefFieldShapes"), "RefFieldShapes should be documented");
        var namespaceRows = factory.Writers["ApiMark.DotNet.Fixtures"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(namespaceRows, cell => cell.StartsWith("[RefStructSample]", StringComparison.Ordinal));
        Assert.Contains(namespaceRows, cell => cell.StartsWith("[ReadOnlyRefStructSample]", StringComparison.Ordinal));
        Assert.Contains(namespaceRows, cell => cell.StartsWith("[RefFieldShapes]", StringComparison.Ordinal));

        // Assert: the source-level [Obsolete] ref struct is hidden by default and shown on request
        Assert.False(factory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ObsoleteRefStructSample"), "ObsoleteRefStructSample should be excluded by default");
        Assert.True(obsoleteFactory.Writers.ContainsKey("ApiMark.DotNet.Fixtures/ObsoleteRefStructSample"), "ObsoleteRefStructSample should be included on request");
    }

    /// <summary>
    ///     Validates that a member table names a type of the documented assembly that gets no page (obsolete
    ///     while obsolete APIs are not included, or matched by an exclude pattern) without a link, and links
    ///     it once it has a page.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_MemberTypeWithoutPage_NotLinked()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var obsoleteFactory = new InMemoryMarkdownWriterFactory();
        var excludeFactory = new InMemoryMarkdownWriterFactory();
        var excludeOptions = BuildOptions(
            includeObsolete: true,
            excludePatterns: ["ApiMark.DotNet.Fixtures.ObsoleteClass", "ApiMark.DotNet.Fixtures.SampleClass"]);

        // Act
        new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());
        new DotNetGenerator(BuildOptions(includeObsolete: true)).Parse(new InMemoryContext()).Emit(obsoleteFactory, new EmitConfig(), new InMemoryContext());
        new DotNetGenerator(excludeOptions).Parse(new InMemoryContext()).Emit(excludeFactory, new EmitConfig(), new InMemoryContext());

        // Assert: the obsolete types have no page by default, so they are named, not linked
        Assert.Equal(
            ["ObsoleteClass?", "ObsoleteGenericClass\\<[SampleClass](SampleClass.md)\\>", "[SampleClass](SampleClass.md)"],
            ReturnsCells(factory, "ObsoleteTypeConsumer"));

        // Assert: with obsolete APIs included, every type has a page and is linked
        Assert.Equal(
            ["[ObsoleteClass](ObsoleteClass.md)?", "[ObsoleteGenericClass](ObsoleteGenericClass{1}.md)\\<[SampleClass](SampleClass.md)\\>", "[SampleClass](SampleClass.md)"],
            ReturnsCells(obsoleteFactory, "ObsoleteTypeConsumer"));

        // Assert: excluded types have no page, so they are named, not linked
        Assert.Equal(
            ["ObsoleteClass?", "[ObsoleteGenericClass](ObsoleteGenericClass{1}.md)\\<SampleClass\\>", "SampleClass"],
            ReturnsCells(excludeFactory, "ObsoleteTypeConsumer"));
    }

    /// <summary>Returns the Returns cells of the Methods table on a fixture type page, in row order.</summary>
    /// <param name="factory">The factory that recorded the emitted pages.</param>
    /// <param name="typeName">The fixture type name (page name).</param>
    /// <returns>The Returns cell of every method row.</returns>
    private static List<string> ReturnsCells(InMemoryMarkdownWriterFactory factory, string typeName) =>
        factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}"].Operations
            .OfType<TableOperation>()
            .Single(t => t.Headers.SequenceEqual(MethodTableHeaders))
            .Rows.Select(r => r[1])
            .ToList();

    /// <summary>
    ///     Validates that nested types follow the obsolete filter: an obsolete nested class and a nested ref struct
    ///     the source marks obsolete get no page and no Nested Types row unless obsolete APIs are included, while a
    ///     nested ref struct, which only the compiler marks obsolete, is always documented.
    /// </summary>
    /// <param name="includeObsolete">Whether obsolete APIs are included.</param>
    /// <param name="expectedPages">The nested pages expected under <c>NestedFilterOuter</c>.</param>
    [Theory]
    [InlineData(false, new[] { "Inner", "Inner/Deeper", "NestedRef" })]
    [InlineData(true, new[] { "Inner", "Inner/Deeper", "NestedRef", "OldNested", "OldNestedRef" })]
    public void DotNetGenerator_Generate_ObsoleteNestedTypes_FollowObsoleteFilter(bool includeObsolete, string[] expectedPages)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(BuildOptions(includeObsolete: includeObsolete)).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: exactly the expected nested pages exist, and the Nested Types rows match the direct ones
        Assert.Equal(expectedPages, NestedFilterPages.Where(p => factory.Writers.ContainsKey($"ApiMark.DotNet.Fixtures/NestedFilterOuter/{p}")));
        Assert.Equal(expectedPages.Where(p => !p.Contains('/')), NestedTypeRowNames(factory, "NestedFilterOuter"));
    }

    /// <summary>
    ///     Validates that an exclude pattern naming a nested type removes its page, its Nested Types row, and
    ///     every type nested in it, while a pattern naming a type nested two levels deep removes only that type.
    /// </summary>
    /// <param name="pattern">The exclude pattern.</param>
    /// <param name="expectedPages">The nested pages expected under <c>NestedFilterOuter</c>.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.NestedFilterOuter.Inner", new[] { "NestedRef" })]
    [InlineData("ApiMark.DotNet.Fixtures.NestedFilterOuter.Inner.Deeper", new[] { "Inner", "NestedRef" })]
    public void DotNetGenerator_Generate_ExcludedNestedType_RemovedFromOutput(string pattern, string[] expectedPages)
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(BuildOptions(excludePatterns: [pattern])).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the excluded type and everything nested in it is gone, from pages and from Nested Types rows
        Assert.Equal(expectedPages, NestedFilterPages.Where(p => factory.Writers.ContainsKey($"ApiMark.DotNet.Fixtures/NestedFilterOuter/{p}")));
        Assert.Equal(expectedPages.Where(p => !p.Contains('/')), NestedTypeRowNames(factory, "NestedFilterOuter"));
        if (expectedPages.Contains("Inner"))
        {
            Assert.Empty(NestedTypeRowNames(factory, "NestedFilterOuter/Inner"));
        }
    }

    /// <summary>
    ///     Validates that single-file output applies the same nested-type filters: obsolete nested types are left out
    ///     by default (the nested ref struct stays), and an excluded nested type is left out with its own nested types.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_SingleFile_NestedTypesFollowObsoleteAndExcludeFilters()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var excludeFactory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile };

        // Act
        new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext()).Emit(factory, config, new InMemoryContext());
        new DotNetGenerator(BuildOptions(excludePatterns: ["ApiMark.DotNet.Fixtures.NestedFilterOuter.Inner"]))
            .Parse(new InMemoryContext()).Emit(excludeFactory, config, new InMemoryContext());

        // Assert: by default the obsolete nested types have no heading, and the rest do
        Assert.Equal(["NestedFilterOuter", "Inner", "Deeper", "NestedRef"], NestedFilterSingleFileHeadings(factory));

        // Assert: excluding Inner also removes the type nested in it
        Assert.Equal(["NestedFilterOuter", "NestedRef"], NestedFilterSingleFileHeadings(excludeFactory));
    }

    /// <summary>
    ///     Validates that a link to an obsolete nested type, which has no page by default, is never written: the
    ///     Returns cell names the type unlinked and a <c>cref</c> to it stays a code span.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ObsoleteNestedType_NotLinked()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();

        // Act
        new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: neither the Returns cell nor the description links to the missing page
        var row = factory.Writers["ApiMark.DotNet.Fixtures/NestedFilterOuter"].Operations
            .OfType<TableOperation>()
            .Single(t => t.Headers.SequenceEqual(MethodTableHeaders))
            .Rows.Single();
        Assert.Equal("OldNested?", row[1]);
        Assert.Contains("`OldNested`", row[2], StringComparison.Ordinal);
        Assert.DoesNotContain("OldNested.md", row[2], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the documentation coverage check and the generated output agree on nested types: every
    ///     nested type the check covers has a page, and every nested type left out of the output (obsolete, or
    ///     excluded with its own nested types) is skipped by the check.
    /// </summary>
    /// <param name="extraPattern">An additional exclude pattern, or an empty string for none.</param>
    [Theory]
    [InlineData("")]
    [InlineData("ApiMark.DotNet.Fixtures.NestedFilterOuter.Inner")]
    public void DotNetGenerator_CheckDocumentationCoverage_NestedTypes_MatchGeneratedPages(string extraPattern)
    {
        // Arrange: an empty XML documentation file, so every checked type is reported, scoped to NestedFilterOuter
        var docPath = Path.GetTempFileName();
        File.WriteAllText(docPath, "<?xml version=\"1.0\"?><doc><assembly><name>X</name></assembly><members /></doc>");
        try
        {
            List<string> patterns;
            using (var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll()))
            {
                patterns = assembly.MainModule.Types
                    .Where(t => !t.IsNested && t.FullName != "ApiMark.DotNet.Fixtures.NestedFilterOuter")
                    .Select(t => t.FullName)
                    .ToList();
            }

            if (extraPattern.Length > 0)
            {
                patterns.Add(extraPattern);
            }

            var options = BuildOptions(excludePatterns: patterns);
            options.XmlDocPath = docPath;
            var generator = new DotNetGenerator(options);
            var factory = new InMemoryMarkdownWriterFactory();

            // Act
            var emitter = generator.Parse(new InMemoryContext());
            var coverage = generator.CheckDocumentationCoverage("Public");
            emitter.Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert: the nested types the check reports are exactly the nested types with a page
            var checkedNested = coverage.UndocumentedItems
                .Where(i => i.Kind == "Type" && i.DisplayName.StartsWith("ApiMark.DotNet.Fixtures.NestedFilterOuter.", StringComparison.Ordinal))
                .Select(i => i.DisplayName["ApiMark.DotNet.Fixtures.NestedFilterOuter.".Length..].Replace('.', '/'))
                .Order(StringComparer.Ordinal);
            var emittedNested = NestedFilterPages.Where(p => factory.Writers.ContainsKey($"ApiMark.DotNet.Fixtures/NestedFilterOuter/{p}"));
            Assert.Equal(emittedNested, checkedNested);
            Assert.DoesNotContain("OldNested", emittedNested);
        }
        finally
        {
            File.Delete(docPath);
        }
    }

    /// <summary>Returns the type names of the Nested Types table on a fixture type page, or none when it has no such table.</summary>
    /// <param name="factory">The factory that recorded the emitted pages.</param>
    /// <param name="typePath">The fixture type page path under the namespace folder.</param>
    /// <returns>The link text of every Nested Types row, without the declaring type prefix.</returns>
    private static List<string> NestedTypeRowNames(InMemoryMarkdownWriterFactory factory, string typePath)
    {
        var operations = factory.Writers[$"ApiMark.DotNet.Fixtures/{typePath}"].Operations.ToList();
        var index = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Nested Types");
        return index < 0
            ? []
            : operations.Skip(index + 1).OfType<TableOperation>().First().Rows
                .Select(r => Regex.Match(r[0], @"^\[(?:[^\]]*\.)?([^\].]+)\]").Groups[1].Value)
                .ToList();
    }

    /// <summary>
    ///     Returns the type headings of the <c>NestedFilterOuter</c> section of the single-file output: the level-3
    ///     headings from the outer type up to the first level-3 heading that is not one of its nested types.
    /// </summary>
    /// <param name="factory">The factory that recorded the single-file output.</param>
    /// <returns>The type heading texts, outer type first.</returns>
    private static List<string> NestedFilterSingleFileHeadings(InMemoryMarkdownWriterFactory factory)
    {
        string[] nestedNames = ["Inner", "Deeper", "NestedRef", "OldNested", "OldNestedRef"];
        var typeHeadings = factory.Writers["api"].Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 3)
            .Select(h => h.Text)
            .SkipWhile(text => text != "NestedFilterOuter")
            .ToList();
        return typeHeadings.Take(1).Concat(typeHeadings.Skip(1).TakeWhile(nestedNames.Contains)).ToList();
    }

    /// <summary>Returns the Member cells of the Constructors table on a fixture type page, or none when the page has no such table.</summary>
    /// <param name="factory">The factory that recorded the emitted pages.</param>
    /// <param name="typeName">The fixture type name (page name).</param>
    /// <returns>The Member cell of every constructor row.</returns>
    private static List<string> ConstructorRows(InMemoryMarkdownWriterFactory factory, string typeName)
    {
        var operations = factory.Writers[$"ApiMark.DotNet.Fixtures/{typeName}"].Operations.ToList();
        var ctorIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Constructors");
        return ctorIndex < 0
            ? []
            : operations.Skip(ctorIndex + 1).OfType<TableOperation>().First().Rows.Select(r => r[0]).ToList();
    }

    /// <summary>
    ///     Validates that the inheritance target of every explicit implementation of a closed or own-parameter
    ///     generic interface member — method, generic method, property, indexer, and event — equals the
    ///     interface member's own ID, which names the open interface type.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.LegalNames.ExplicitGenericImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitNestedImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitShapeImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitGenericHost`1")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitValueImpl")]
    public void DotNetGenerator_BuildMethodIdFromReference_ClosedGenericInterfaceOverride_MatchesInterfaceMemberId(string typeFullName)
    {
        // Arrange: every explicit method, property accessor, and event accessor override
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.GetType(typeFullName);
        var methods = type.Methods.Where(m => !m.IsSpecialName && m.HasOverrides).SelectMany(m => m.Overrides).ToList();
        var properties = type.Properties.Select(p => (p.GetMethod ?? p.SetMethod!).Overrides.Single()).ToList();
        var events = type.Events.Select(e => e.AddMethod.Overrides.Single()).ToList();
        Assert.NotEmpty(methods);

        // Act
        var methodPairs = methods.Select(o => (Actual: (string?)DotNetGenerator.BuildMethodIdFromReference(o), Expected: DotNetEmitter.BuildMemberId(o.Resolve()))).ToList();
        var propertyPairs = properties.Select(o => (
            Actual: DotNetGenerator.MapAccessorReferenceToPropertyId(o, "get_") ?? DotNetGenerator.MapAccessorReferenceToPropertyId(o, "set_"),
            Expected: DotNetEmitter.BuildMemberId(o.Resolve().DeclaringType.Properties.Single(p => p.GetMethod == o.Resolve() || p.SetMethod == o.Resolve())))).ToList();
        var eventPairs = events.Select(o => (
            Actual: DotNetGenerator.MapAccessorReferenceToEventId(o, "add_"),
            Expected: DotNetEmitter.BuildMemberId(o.Resolve().DeclaringType.Events.Single(e => e.AddMethod == o.Resolve())))).ToList();

        // Assert: each target names the open interface type, like the interface member's own ID
        Assert.All(methodPairs.Concat(propertyPairs).Concat(eventPairs), pair => Assert.Equal(pair.Expected, pair.Actual));
        Assert.All(methodPairs, pair => Assert.DoesNotContain("<", pair.Actual!, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that explicit interface members are documented from their own XML documentation or,
    ///     for a bare <c>&lt;inheritdoc/&gt;</c>, from the closed generic interface member they implement,
    ///     instead of the no-description placeholder.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ExplicitInterfaceMembers_ShowDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(ApiVisibility.All));

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: own documentation of an explicit member of a nested generic interface
        Assert.Contains(PageText(factory, "ExplicitNestedImpl/", ".Combine"), t => t.Contains("Combines a name and a count into a total.", StringComparison.Ordinal));

        // Assert: inherited documentation of explicit members of a closed generic interface
        Assert.Contains(PageText(factory, "ExplicitGenericImpl/", "IGenericSource{int}.GetItem"), t => t.Contains("Gets an item.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "ExplicitGenericImpl/", "IGenericSource{int}.Current"), t => t.Contains("Gets or sets the current value.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "ExplicitGenericImpl/", "IGenericSource{int}.Changed"), t => t.Contains("Raised when the source changes.", StringComparison.Ordinal));
        Assert.DoesNotContain(PageText(factory, "ExplicitGenericImpl/", "IGenericSource{int}.GetItem"), t => t.Contains(DotNetEmitter.NoDescriptionPlaceholder, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that an implicitly implemented interface indexer with a bare <c>&lt;inheritdoc/&gt;</c>
    ///     inherits the interface indexer's documentation, whose ID carries the index parameter list.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ImplicitIndexerImplementation_InheritsDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(
            PageText(factory, "ImplicitIndexerClass/", "Item"),
            t => t.Contains("An indexer whose explicit-interface-implementation override ID must carry the index parameter.", StringComparison.Ordinal));
    }

    /// <summary>Returns the paragraph texts of the single page whose key contains <paramref name="folder"/> and ends with <paramref name="suffix"/>.</summary>
    /// <param name="factory">The factory that recorded the emitted pages.</param>
    /// <param name="folder">A key fragment naming the type folder, for example <c>Widget/</c>.</param>
    /// <param name="suffix">The end of the page key.</param>
    /// <returns>The texts of every paragraph on the page.</returns>
    private static List<string> PageText(InMemoryMarkdownWriterFactory factory, string folder, string suffix) =>
        factory.Writers
            .Single(w => w.Key.Contains(folder, StringComparison.Ordinal) && w.Key.EndsWith(suffix, StringComparison.Ordinal))
            .Value.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();

    /// <summary>
    ///     Validates that at the All tier explicitly implemented generic-math operators are documented on
    ///     the operators page with C# headings, signatures, and their summaries, get no member pages of
    ///     their own, and that explicit members appear in overview rows without <c>private</c>.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_GenericMathExplicitOperators_RenderOnOperatorsPageInCSharp()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions(ApiVisibility.All));
        const string vector = "GenericMathVector";
        const string self = "GenericMathVector, GenericMathVector, GenericMathVector";

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the operators page names the explicit operators in C# syntax
        var operators = factory.Writers[$"ApiMark.DotNet.Fixtures/{vector}/operators"].Operations;
        var headings = operators.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains($"IAdditionOperators\\<{self}\\>.operator checked +({vector}, {vector})", headings);
        Assert.Contains($"IEqualityOperators\\<{vector}, {vector}, bool\\>.operator ==({vector}, {vector})", headings);
        Assert.Contains($"operator +({vector}, {vector})", headings);
        Assert.DoesNotContain(headings, h => h.Contains("op_", StringComparison.Ordinal));
        var signatures = operators.OfType<SignatureOperation>().Select(o => o.Code).ToList();
        Assert.Contains($"static {vector} IAdditionOperators<{self}>.operator checked +({vector} left, {vector} right)", signatures);
        Assert.Contains(operators.OfType<ParagraphOperation>(), o => o.Text == "Adds two vectors with overflow checking.");

        // Assert: no member page for an explicit operator, and rows carry no private keyword
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains($"{vector}/", StringComparison.Ordinal) && k.Contains(".op_", StringComparison.Ordinal));
        var rows = factory.Writers["ApiMark.DotNet.Fixtures/LegalNames/ExplicitGenericImpl"].Operations.OfType<TableOperation>()
            .SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(rows, r => r.StartsWith("[IGenericSource\\<int\\>.GetItem()]", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, r => r.Contains("private", StringComparison.Ordinal));
    }

    // =========================================================================
    // Inheritance chain: base chain, generic substitution, loaded-assembly docs (issue #161, N18)
    // =========================================================================

    /// <summary>
    ///     Validates that a bare <c>&lt;inheritdoc/&gt;</c> on an override of a method that the immediate
    ///     base class only inherits resolves to the declaring base class two levels up.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_OverrideOfGrandBaseMethod_InheritsDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocChainLeaf/", "Describe"), t => t.Contains("Describes the chain root.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "DocChainLeaf/", "Describe"), t => t.Contains("The description of the chain root.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a bare <c>&lt;inheritdoc/&gt;</c> on an overriding property or event resolves
    ///     to the base-class property or event it overrides, also when that base class is two levels up.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_OverrideOfGrandBaseProperty_InheritsDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocChainLeaf/", "Name"), t => t.Contains("Gets the name of the chain root.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "DocChainLeaf/", "Changed"), t => t.Contains("Raised when the chain changes.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "InheritedAbstractLeaf/", "Name"), t => t.Contains("Gets the name.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a bare <c>&lt;inheritdoc/&gt;</c> on an override of a member of a constructed
    ///     generic base class (<c>DocGenericBase&lt;string&gt;.Accept(T)</c>) resolves after the type
    ///     argument is substituted.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_OverrideOfGenericBaseMethod_InheritsDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocStringAcceptor/", "Accept"), t => t.Contains("Accepts an item of the generic base.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a bare <c>&lt;inheritdoc/&gt;</c> on an implicit implementation of a constructed
    ///     generic interface of the same assembly (<c>IDocComparer&lt;string&gt;</c>) resolves to the open
    ///     interface member.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ImplicitGenericInterfaceImplementation_InheritsDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocStringComparer/", "CompareItems"), t => t.Contains("Compares two items of the documented comparer.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a bare <c>&lt;inheritdoc/&gt;</c> on an implicit implementation of a method,
    ///     property, and event of a generic interface reached only through another interface
    ///     (<c>DocHierarchyImplementation : IDocHierarchyDerived&lt;string&gt;</c>, with
    ///     <c>IDocHierarchyDerived&lt;T&gt; : IDocHierarchyBase&lt;T&gt;</c>) resolves to the root
    ///     interface's open member.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Generate_ImplementationOfInheritedGenericInterface_InheritsDocumentation()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(BuildOptions());

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocHierarchyImplementation/", "HandleValue"), t => t.Contains("Handles a value of the hierarchy root interface.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "DocHierarchyImplementation/", "LatestValue"), t => t.Contains("Gets the latest value of the hierarchy root interface.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "DocHierarchyImplementation/", "ValueReceived"), t => t.Contains("Occurs when the hierarchy root interface receives a value.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the interface search follows an interface's own inherited interfaces when the
    ///     implementing type's metadata lists only the derived interface (not flattened by a compiler),
    ///     composing the substitutions so the root interface's parameter maps to the implementing type's
    ///     type argument.
    /// </summary>
    [Fact]
    public void DotNetGenerator_ResolveInterfaces_UnflattenedInterfaceHierarchy_ComposesSubstitutions()
    {
        // Arrange: a synthetic type implementing only IDocHierarchyDerived<string>
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var module = assembly.MainModule;
        var derived = new GenericInstanceType(module.GetType("ApiMark.DotNet.Fixtures.DocElements.IDocHierarchyDerived`1"));
        derived.GenericArguments.Add(module.TypeSystem.String);
        var type = new TypeDefinition("Synthetic", "Unflattened", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        type.Interfaces.Add(new InterfaceImplementation(derived));

        // Act
        var interfaces = DotNetGenerator.ResolveInterfaces(type).ToList();

        // Assert: the derived interface, then its root reached through it, with T mapped to string
        Assert.Equal(["IDocHierarchyDerived`1", "IDocHierarchyBase`1"], interfaces.Select(i => i.Interface.Name));
        Assert.All(interfaces, i => Assert.Equal("System.String", i.Substitution(i.Interface.GenericParameters[0])));
    }

    /// <summary>
    ///     Validates that an interface the compiler lists both directly (flattened) and through a derived
    ///     interface is visited once.
    /// </summary>
    [Fact]
    public void DotNetGenerator_ResolveInterfaces_FlattenedInterfaceHierarchy_VisitsEachInterfaceOnce()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.DocElements.DocHierarchyImplementation");

        // Act
        var names = DotNetGenerator.ResolveInterfaces(type).Select(i => i.Interface.Name).ToList();

        // Assert
        Assert.Equal(2, names.Count);
        Assert.Contains("IDocHierarchyDerived`1", names);
        Assert.Contains("IDocHierarchyBase`1", names);
    }

    /// <summary>
    ///     Validates that a bare <c>&lt;inheritdoc/&gt;</c> on an implicit implementation of a constructed
    ///     generic interface of a referenced assembly (<c>IExternalGenericInterface&lt;int&gt;</c>) resolves
    ///     from that assembly's XML documentation.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_ExternalGenericInterfaceImplementation_ResolvesWithReferencePaths()
    {
        // Arrange
        var options = BuildOptions();
        options.ReferencePaths = [FixturePaths.GetExternalFixtureDll()];
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocStringComparer/", "Transform"), t => t.Contains("Transforms a value of the external generic interface.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a base member declared in an assembly that is not itself a configured reference
    ///     path, but is loaded from a configured path's folder, resolves from the XML documentation beside
    ///     the loaded assembly file.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_DeclaringAssemblyInReferencePathFolder_ResolvesFromLoadedAssemblyXml()
    {
        // Arrange: the configured path is another assembly of the folder that holds the external fixture
        var options = BuildOptions();
        options.ReferencePaths = [FixturePaths.GetGlobalFixtureDll()];
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(
            PageText(factory, "ExternalInheritDocClass/", "ExternalInterfaceMethod"),
            t => t.Contains("Performs the external interface method's action.", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates end to end that framework members resolve from the targeting pack's XML
    ///     documentation when its <c>System.Runtime.dll</c> is passed as a reference path: an override of
    ///     <c>Object.ToString</c> reached through two base classes, and an implicit implementation of
    ///     <c>IComparer&lt;string&gt;.Compare</c>. Skipped when the SDK ships no targeting-pack XML.
    /// </summary>
    [Fact]
    public void DotNetGenerator_Parse_FrameworkInheritDoc_ResolvesFromTargetingPackXml()
    {
        // Arrange
        var systemRuntime = FindTargetingPackSystemRuntime();
        if (systemRuntime == null)
        {
            Assert.Skip("No Microsoft.NETCore.App.Ref targeting pack with XML documentation was found.");
        }

        var options = BuildOptions();
        options.ReferencePaths = [systemRuntime];
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new DotNetGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert
        Assert.Contains(PageText(factory, "DocChainLeaf/", "ToString"), t => t.Contains("Returns a string that represents the current object.", StringComparison.Ordinal));
        Assert.Contains(PageText(factory, "DocStringComparer/", "/Compare"), t => t.Contains("Compares two objects", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Returns the <c>System.Runtime.dll</c> reference assembly of the targeting pack that matches the
    ///     running runtime's major version and ships its XML documentation, or <see langword="null"/>.
    /// </summary>
    /// <returns>The reference assembly path, or <see langword="null"/>.</returns>
    private static string? FindTargetingPackSystemRuntime()
    {
        // The shared runtime lives in <dotnet>/shared/Microsoft.NETCore.App/<version>/
        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        if (runtimeDirectory == null)
        {
            return null;
        }

        var packRoot = Path.GetFullPath(Path.Join(runtimeDirectory, "..", "..", "..", "packs", "Microsoft.NETCore.App.Ref"));
        if (!Directory.Exists(packRoot))
        {
            return null;
        }

        var targetFramework = $"net{Environment.Version.Major}.0";
        return Directory.EnumerateDirectories(packRoot)
            .Select(version => Path.Join(version, "ref", targetFramework, "System.Runtime.dll"))
            .Where(path => File.Exists(path) && File.Exists(Path.ChangeExtension(path, ".xml")))
            .OrderBy(path => path, StringComparer.Ordinal)
            .LastOrDefault();
    }
}
