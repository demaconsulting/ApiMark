// cspell:ignore deletedmembersclass docd
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>
///     Integration tests for <see cref="CppGenerator"/> using a shared <see cref="CppGeneratorFixture"/>
///     to avoid invoking clang more than five times per test run.
/// </summary>
/// <remarks>
///     Shares the <c>"ClangEnvironment"</c> xUnit collection (see <see cref="ClangEnvironmentCollection"/>)
///     with <see cref="ClangAstParserTests"/> so that this class's real clang invocations (made
///     during <see cref="CppGeneratorFixture"/> construction) cannot race against tests there that
///     mutate the process-wide <c>APIMARK_CLANG_TIMEOUT_MS</c> environment variable.
/// </remarks>
[Collection("ClangEnvironment")]
public class CppGeneratorTests : IClassFixture<CppGeneratorFixture>
{
    /// <summary>The shared fixture providing pre-generated factories for common option configurations.</summary>
    private readonly CppGeneratorFixture _fixture;

    /// <summary>
    ///     Initializes the test class with the shared <see cref="CppGeneratorFixture"/>.
    /// </summary>
    /// <param name="fixture">
    ///     The fixture providing pre-generated factories for each standard option combination.
    ///     Must not be null.
    /// </param>
    public CppGeneratorTests(CppGeneratorFixture fixture)
    {
        // Store the shared fixture so every test can read from the pre-generated factories
        _fixture = fixture;
    }

    /// <summary>
    ///     Builds a <see cref="CppGeneratorOptions"/> pointing at the fixture include directory
    ///     with the specified visibility and deprecated settings.
    /// </summary>
    /// <param name="visibility">Which members to include in generated output.</param>
    /// <param name="includeDeprecated">Whether to include deprecated declarations.</param>
    /// <returns>A fully configured <see cref="CppGeneratorOptions"/>.</returns>
    private static CppGeneratorOptions BuildOptions(
        ApiVisibility visibility = ApiVisibility.Public,
        bool includeDeprecated = false)
    {
        return new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            Visibility = visibility,
            IncludeDeprecated = includeDeprecated,
        };
    }

    /// <summary>Validates that passing null options to the constructor throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void CppGenerator_Constructor_NullOptions_ThrowsArgumentNullException()
    {
        // Act / Assert: null options must be rejected immediately at construction time
        Assert.Throws<ArgumentNullException>(() => new CppGenerator(null!));
    }

    /// <summary>Validates that passing null to <see cref="CppGenerator.Parse"/> throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void CppGenerator_Parse_NullContext_ThrowsArgumentNullException()
    {
        // Arrange: valid generator with minimal options
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLibrary",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var generator = new CppGenerator(options);

        // Act / Assert: null context must be rejected before any file I/O is attempted
        Assert.Throws<ArgumentNullException>(() => generator.Parse(null!));
    }

    /// <summary>
    ///     Validates that passing options with an empty <see cref="CppGeneratorOptions.LibraryName"/>
    ///     to the constructor throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void CppGenerator_Constructor_EmptyLibraryName_ThrowsArgumentException()
    {
        // Arrange: options with an empty library name — required to be non-empty
        var options = new CppGeneratorOptions
        {
            LibraryName = "",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };

        // Act / Assert: empty LibraryName must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new CppGenerator(options));
    }

    /// <summary>
    ///     Validates that passing options with empty <see cref="CppGeneratorOptions.PublicIncludeRoots"/>
    ///     to the constructor throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void CppGenerator_Constructor_EmptyPublicIncludeRoots_ThrowsArgumentException()
    {
        // Arrange: options with no include roots — at least one is required
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLibrary",
            PublicIncludeRoots = [],
        };

        // Act / Assert: empty PublicIncludeRoots must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new CppGenerator(options));
    }

    /// <summary>Validates that passing a null factory to <see cref="CppGenerator.Parse"/> throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void CppGenerator_Generate_NullFactory_ThrowsArgumentNullException()
    {
        // Arrange
        var generator = new CppGenerator(BuildOptions());

        // Act / Assert: null factory must be rejected before any I/O is attempted
        Assert.Throws<ArgumentNullException>(() => generator.Parse(new InMemoryContext()).Emit(null!, new EmitConfig(), new InMemoryContext()));
    }

    /// <summary>Validates that a nonexistent public include root throws <see cref="DirectoryNotFoundException"/>.</summary>
    [Fact]
    public void CppGenerator_Generate_NonexistentIncludeRoot_ThrowsDirectoryNotFoundException()
    {
        // Arrange
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = ["/nonexistent/include/path"],
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act / Assert: a missing root must fail early rather than silently producing empty output
        Assert.Throws<DirectoryNotFoundException>(() => generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext()));
    }

    /// <summary>
    ///     Regression test proving that <see cref="CppGenerator.Parse"/> resolves a
    ///     <see cref="CppGeneratorOptions.PublicIncludeRoots"/> entry that names an existing
    ///     directory with different casing than its real on-disk spelling — proving the root is
    ///     normalized to its actual on-disk casing (<see cref="ApiMark.Core.PathHelpers.NormalizeCase"/>)
    ///     once, before header discovery's <see cref="Directory.Exists(string)"/> check and
    ///     before the same value is passed to clang as a <c>-I</c> flag, rather than being
    ///     rejected (or silently unusable by clang) before normalization gets a chance to resolve
    ///     it. Uses a real, on-disk copy of the fixture headers (rather than relying on the host
    ///     file system's own case sensitivity), so the test does not need a case-sensitive host
    ///     to run — however, it only proves the fix is exercised (rather than trivially passing
    ///     regardless of the fix) on a case-sensitive file system such as the CI matrix's
    ///     <c>ubuntu-latest</c> runner; on a case-insensitive host (e.g. Windows, macOS's default
    ///     APFS) the OS itself resolves the differently-cased path, so this test cannot by itself
    ///     distinguish fixed from unfixed behavior there.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_IncludeRootHasDifferentCasingThanOnDisk_StillGeneratesDocumentation()
    {
        // Arrange: copy the fixture include tree into a fresh temp directory with a known,
        // specific mixed-case spelling, then reference it with a differently-cased directory
        // segment.
        var tempParent = Path.Join(Path.GetTempPath(), "ApiMarkCppGeneratorTests_" + Guid.NewGuid().ToString("N"));
        var actualIncludeDir = Path.Join(tempParent, "MyLib");
        CopyDirectoryRecursive(FixturePaths.GetFixtureIncludeDir(), actualIncludeDir);
        try
        {
            var differentlyCasedIncludeDir = Path.Join(tempParent, "MYLIB");
            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [differentlyCasedIncludeDir],
            };
            var factory = new InMemoryMarkdownWriterFactory();
            var generator = new CppGenerator(options);

            // Act
            generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert: the api entrypoint page was produced, proving the differently-cased root
            // was both accepted by header discovery and successfully resolved by clang.
            Assert.True(factory.Writers.ContainsKey("api"), "Expected api.md to be created");
        }
        finally
        {
            Directory.Delete(tempParent, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that an include folder holding a link back to itself is searched once, without
    ///     hanging or documenting a header twice, and that the link is named in a warning.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_IncludeFolderWithLinkLoop_DocumentsEachHeaderOnce()
    {
        // Arrange: include/loop points back at include
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var include = scratch.CreateFolder("include");
        scratch.WriteText("include/loopy/widget.h", "#pragma once\nnamespace loopy {\n/// A widget.\nclass Widget {};\n}\n");
        CreateFolderLink(scratch, "include/loop", "include");
        var options = new CppGeneratorOptions { LibraryName = "Loopy", PublicIncludeRoots = [include] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new CppGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one page for the class, and a warning naming the link
        Assert.Single(factory.Writers.Keys, k => k.EndsWith("Widget", StringComparison.Ordinal));
        Assert.Contains(context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal) && l.Contains("loop", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a header pattern ending in <c>**</c> selects only the header files below the
    ///     folder, so a text file there is not given to clang.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TrailingDoubleStarPattern_IgnoresNonHeaderFiles()
    {
        // Arrange: a header and a text file that is not C++ below include
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var include = scratch.CreateFolder("include");
        scratch.WriteText("include/starry/widget.h", "#pragma once\nnamespace starry {\n/// A widget.\nclass Widget {};\n}\n");
        scratch.WriteText("include/notes.txt", "These are notes, not C++ { at all.\n");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Starry",
            PublicIncludeRoots = [include],
            ApiHeaderPatterns = ["include/**"],
            WorkingDirectory = scratch.Path,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new CppGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: the header is documented
        Assert.Contains(factory.Writers.Keys, k => k.EndsWith("Widget", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Writes a header with a documented namespace (<c>docd</c>) and an undocumented nested
    ///     namespace (<c>plain::inner</c>) into <paramref name="scratch"/> and returns its include folder.
    /// </summary>
    /// <param name="scratch">The scratch folder.</param>
    /// <returns>The include folder.</returns>
    private static string WriteNamespaceDocHeader(ScratchDirectory scratch)
    {
        var include = scratch.CreateFolder("include");
        scratch.WriteText(
            "include/ns/widgets.h",
            "#pragma once\n/// The documented namespace.\nnamespace docd {\n/// A widget.\nclass Widget {};\n}\n" +
            "namespace plain::inner {\n/// A gadget.\nclass Gadget {};\n}\n");
        return include;
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace without a doc comment is written on its
    ///     page with its headings demoted, and its first paragraph is the description in <c>api.md</c>.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NamespaceDoc_WrittenOnPageAndInIndex()
    {
        // Arrange
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Ns",
            PublicIncludeRoots = [WriteNamespaceDocHeader(scratch)],
            NamespaceDocs = new Dictionary<string, string> { ["plain::inner"] = "# Inner\n\nThe gadgets.\n\n## Use\n\nCall them." },
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new CppGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: the text below the page heading, and the summary in the index row
        var page = factory.Writers.Single(w => w.Key.EndsWith("plain.inner", StringComparison.Ordinal)).Value.Operations;
        Assert.Contains(new HeadingOperation(2, "Inner"), page);
        Assert.Contains(new ParagraphOperation("The gadgets."), page);
        Assert.Contains(new HeadingOperation(3, "Use"), page);
        var row = factory.GetWriter("", "api").Operations.OfType<TableOperation>().First().Rows
            .Single(r => r[0].Contains("plain::inner", StringComparison.Ordinal));
        Assert.Equal("The gadgets.", row[^1]);
        Assert.DoesNotContain(context.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace that has a Doxygen doc comment fails the
    ///     parse with an error naming the namespace.
    /// </summary>
    [Fact]
    public void CppGenerator_Parse_NamespaceDocAndDocComment_ThrowsNamingNamespace()
    {
        // Arrange
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Ns",
            PublicIncludeRoots = [WriteNamespaceDocHeader(scratch)],
            NamespaceDocs = new Dictionary<string, string> { ["docd"] = "Text." },
        };

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => new CppGenerator(options).Parse(new InMemoryContext()));

        // Assert
        Assert.Contains("'docd'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("doc comment", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a namespace doc file for a namespace with no page, including the .NET-style
    ///     spelling of a C++ namespace, gives warning <c>APIMARK002</c> and is ignored.
    /// </summary>
    [Fact]
    public void CppGenerator_Parse_NamespaceDocForUndocumentedNamespace_WarnsApimark002()
    {
        // Arrange: plain has no declarations of its own, and plain.inner is not a C++ qualified name
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Ns",
            PublicIncludeRoots = [WriteNamespaceDocHeader(scratch)],
            NamespaceDocs = new Dictionary<string, string> { ["plain"] = "Text.", ["plain.inner"] = "Text." },
        };
        var context = new InMemoryContext();

        // Act
        new CppGenerator(options).Parse(context);

        // Assert: one coded warning per name
        var warnings = context.Lines.Where(l => l.StartsWith("Warning APIMARK002: ", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("'plain'", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("'plain.inner'", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a header pattern without wildcards that names a missing file stops the parse with
    ///     <see cref="FileNotFoundException"/> naming it, before clang runs.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_MissingNamedHeader_ThrowsFileNotFoundException()
    {
        // Arrange: include/w.h exists, include/typo.h does not
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var include = scratch.CreateFolder("include");
        scratch.WriteText("include/w.h", "#pragma once\nnamespace typo {\n/// A widget.\nclass Widget {};\n}\n");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Typo",
            PublicIncludeRoots = [include],
            ApiHeaderPatterns = ["include/w.h", "include/typo.h"],
            WorkingDirectory = scratch.Path,
        };
        var context = new InMemoryContext();

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() => new CppGenerator(options).Parse(context));

        // Assert: the missing header is named
        Assert.Contains("include/typo.h", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a header pattern without wildcards that names a folder stops the parse with
    ///     <see cref="FileNotFoundException"/> naming it and the pattern that selects its headers, before
    ///     clang runs.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_NamedFolder_ThrowsFileNotFoundException()
    {
        // Arrange: include/detail/w.h exists, and include/detail is named without wildcards
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var include = scratch.CreateFolder("include");
        scratch.WriteText("include/detail/w.h", "#pragma once\nnamespace typo {\n/// A widget.\nclass Widget {};\n}\n");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Typo",
            PublicIncludeRoots = [include],
            ApiHeaderPatterns = ["include/detail"],
            WorkingDirectory = scratch.Path,
        };
        var context = new InMemoryContext();

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() => new CppGenerator(options).Parse(context));

        // Assert: the folder and the pattern for its headers are named
        Assert.Contains("'include/detail'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("use 'include/detail/**'", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a header below an include folder and below a link to that folder, both given as
    ///     include folders, is given to clang once, so a header without an include guard is documented
    ///     without a redefinition error.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_IncludeFolderAndLinkToIt_DocumentsEachHeaderOnce()
    {
        // Arrange: a header without an include guard, and include_alias pointing at include
        using var scratch = ScratchDirectory.Create("ApiMarkCppGeneratorTests_");
        var include = scratch.CreateFolder("include");
        scratch.WriteText("include/dup/widget.h", "namespace dup {\n/// A widget.\nclass Widget {};\n}\n");
        CreateFolderLink(scratch, "include_alias", "include");
        var options = new CppGeneratorOptions
        {
            LibraryName = "Dup",
            PublicIncludeRoots = [include, scratch.PathOf("include_alias")],
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new CppGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one page for the class
        Assert.Single(factory.Writers.Keys, k => k.EndsWith("Widget", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Creates a link to a folder below a scratch folder: a junction on Windows, which needs no
    ///     privilege, and a symbolic link elsewhere. Skips the test when the machine cannot create it
    ///     (and fails it when the run requires links with <c>FILESCOPE_REQUIRE_LINKS=1</c>).
    /// </summary>
    /// <param name="scratch">The scratch folder.</param>
    /// <param name="linkRelative">The link, relative to the scratch folder.</param>
    /// <param name="targetRelative">The existing target folder, relative to the scratch folder.</param>
    private static void CreateFolderLink(ScratchDirectory scratch, string linkRelative, string targetRelative)
    {
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        try
        {
            scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        Assert.True(scratch.TryCreateLink(kind, linkRelative, targetRelative, out _, out var reason), reason);
    }

    /// <summary>Recursively copies every file and subdirectory from <paramref name="sourceDir"/> to <paramref name="destDir"/>.</summary>
    /// <param name="sourceDir">The source directory to copy from. Must exist.</param>
    /// <param name="destDir">The destination directory to copy to. Created if it does not already exist.</param>
    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Join(destDir, Path.GetFileName(file)));
        }

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(dir, Path.Join(destDir, Path.GetFileName(dir)));
        }
    }

    /// <summary>Validates that generating from valid headers creates the <c>api</c> entrypoint page.</summary>
    [Fact]
    public void CppGenerator_Generate_ValidHeaders_CreatesApiEntrypoint()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.True(factory.Writers.ContainsKey("api"), "Expected api.md to be created");
    }

    /// <summary>Validates that generating from valid headers creates a namespace summary page for the fixtures namespace.</summary>
    [Fact]
    public void CppGenerator_Generate_ValidHeaders_CreatesNamespacePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the fixtures namespace maps to key "fixtures" at the root level
        Assert.True(
            factory.Writers.ContainsKey("fixtures"),
            "Expected namespace summary page keyed 'fixtures'");
    }

    /// <summary>Validates that <c>api.md</c> lists namespaces with a declaration count column.</summary>
    [Fact]
    public void CppGenerator_Generate_ApiMd_ListsNamespacesWithTypeCount()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: namespace table is first in api.md and contains the fixtures namespace
        var apiWriter = factory.Writers["api"];
        var tables = apiWriter.Operations.OfType<TableOperation>().ToList();
        var nsTable = tables.First();
        Assert.Contains(nsTable.Rows, row => row[0].Contains("fixtures"));

        // Assert: each row has three columns — Namespace, Declarations, Description
        Assert.All(nsTable.Rows, row => Assert.Equal(3, row.Length));
    }

    /// <summary>Validates that generating from valid headers creates a type page for <c>SampleClass</c>.</summary>
    [Fact]
    public void CppGenerator_Generate_ValidHeaders_CreatesTypePageForSampleClass()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: type page key is "{namespace}/{typeName}"
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected type page for SampleClass at 'fixtures/SampleClass'");
    }

    /// <summary>Validates that a deprecated class is excluded when <see cref="CppGeneratorOptions.IncludeDeprecated"/> is false.</summary>
    [Fact]
    public void CppGenerator_Generate_IncludeDeprecatedFalse_ExcludesDeprecatedClass()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.False(
            factory.Writers.ContainsKey("fixtures/DeprecatedClass"),
            "DeprecatedClass should be excluded when IncludeDeprecated=false");
    }

    /// <summary>Validates that a deprecated class is included when <see cref="CppGeneratorOptions.IncludeDeprecated"/> is true.</summary>
    [Fact]
    public void CppGenerator_Generate_IncludeDeprecatedTrue_IncludesDeprecatedClass()
    {
        // Arrange
        var factory = _fixture.WithDeprecatedFactory;

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("fixtures/DeprecatedClass"),
            "DeprecatedClass should be included when IncludeDeprecated=true");
    }

    /// <summary>Validates that protected members are excluded under <see cref="ApiVisibility.Public"/>.</summary>
    [Fact]
    public void CppGenerator_Generate_PublicVisibility_ExcludesProtectedMethod()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the type page itself must exist (the class is public)
        Assert.True(factory.Writers.ContainsKey("fixtures/ProtectedMembersClass"));

        // Assert: the protected method must not receive its own page under Public visibility
        Assert.False(
            factory.Writers.ContainsKey("fixtures/ProtectedMembersClass/ProtectedMethod"),
            "Protected method should not appear with Public visibility");
    }

    /// <summary>Validates that protected members are included under <see cref="ApiVisibility.PublicAndProtected"/>.</summary>
    [Fact]
    public void CppGenerator_Generate_PublicAndProtectedVisibility_IncludesProtectedMethod()
    {
        // Arrange
        var factory = _fixture.PublicAndProtectedFactory;

        // Assert: ProtectedMethod has a parameter, so it gets its own page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/ProtectedMembersClass/ProtectedMethod"),
            "Protected method should appear with PublicAndProtected visibility");
    }

    /// <summary>Validates that private members are included under <see cref="ApiVisibility.All"/>.</summary>
    [Fact]
    public void CppGenerator_Generate_AllVisibility_IncludesPrivateMethod()
    {
        // Arrange
        var factory = _fixture.AllFactory;

        // Assert: PrivateMethod has a parameter so it gets its own page under All visibility
        Assert.True(
            factory.Writers.ContainsKey("fixtures/ProtectedMembersClass/PrivateMethod"),
            "Private method should appear with ApiVisibility.All");
    }

    /// <summary>
    ///     Validates that union members without an access specifier are documented under
    ///     <see cref="ApiVisibility.Public"/>, like struct members.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_PublicVisibility_IncludesUnionMembers()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the union's field and method receive member pages under Public visibility
        Assert.True(
            factory.Writers.ContainsKey("fixtures/NumericValue/AsInt"),
            "Union field AsInt should appear with Public visibility");
        Assert.True(
            factory.Writers.ContainsKey("fixtures/NumericValue/Reset"),
            "Union method Reset should appear with Public visibility");

        // Assert: the union type page lists the public members
        var tableCells = factory.Writers["fixtures/NumericValue"].Operations
            .OfType<TableOperation>()
            .SelectMany(t => t.Rows)
            .SelectMany(row => row)
            .ToList();
        Assert.Contains(tableCells, cell => cell.Contains("AsInt", StringComparison.Ordinal));
        Assert.Contains(tableCells, cell => cell.Contains("Reset", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a union member declared after <c>private:</c> is excluded under
    ///     <see cref="ApiVisibility.Public"/> and included under <see cref="ApiVisibility.All"/>.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_PublicVisibility_ExcludesPrivateUnionMember()
    {
        // Arrange
        var publicFactory = _fixture.PublicFactory;
        var allFactory = _fixture.AllFactory;

        // Assert: the private union field only appears when all members are documented
        Assert.False(
            publicFactory.Writers.ContainsKey("fixtures/NumericValue/Reserved"),
            "Private union field should not appear with Public visibility");
        Assert.True(
            allFactory.Writers.ContainsKey("fixtures/NumericValue/Reserved"),
            "Private union field should appear with All visibility");
    }

    /// <summary>Validates that each public concept receives its own page in gradual-disclosure output.</summary>
    [Fact]
    public void CppGenerator_Generate_Concept_CreatesConceptPage()
    {
        // Arrange
        var factory = _fixture.Cpp20PublicFactory;

        // Assert: concept pages sit in the namespace folder, like type aliases
        Assert.True(factory.Writers.ContainsKey("fixtures/Hashable"), "Expected concept page for Hashable");
        Assert.True(factory.Writers.ContainsKey("fixtures/SmallerThan"), "Expected concept page for SmallerThan");
        Assert.True(factory.Writers.ContainsKey("fixtures/Small"), "Expected concept page for Small");
    }

    /// <summary>Validates that a concept page shows the template parameters, the constraint, and the summary.</summary>
    [Fact]
    public void CppGenerator_Generate_ConceptPage_ContainsDeclarationAndSummary()
    {
        // Arrange
        var writer = _fixture.Cpp20PublicFactory.Writers["fixtures/SmallerThan"];

        // Assert: the signature block holds the full concept declaration
        var signature = Assert.Single(writer.Operations.OfType<SignatureOperation>());
        Assert.Contains("// fixtures::SmallerThan", signature.Code, StringComparison.Ordinal);
        Assert.Contains(
            "template <class T, int MaxBytes>\nconcept SmallerThan = sizeof(T) <= MaxBytes;",
            signature.Code,
            StringComparison.Ordinal);

        // Assert: the Doxygen summary is rendered as a paragraph
        Assert.Contains(
            writer.Operations.OfType<ParagraphOperation>(),
            p => p.Text.Contains("no larger than the given number of bytes", StringComparison.Ordinal));
    }

    /// <summary>Validates that the namespace summary page lists concepts in a Concepts table.</summary>
    [Fact]
    public void CppGenerator_Generate_NamespacePage_ListsConcepts()
    {
        // Arrange
        var writer = _fixture.Cpp20PublicFactory.Writers["fixtures"];

        // Assert: a Concepts heading is followed by a table linking each concept page
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "Concepts");
        var cells = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(cells, cell => cell.Contains("[Hashable](fixtures/Hashable.md)", StringComparison.Ordinal));
        Assert.Contains(cells, cell => cell.Contains("[Small](fixtures/Small.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that a deprecated concept is excluded when <see cref="CppGeneratorOptions.IncludeDeprecated"/> is false.</summary>
    [Fact]
    public void CppGenerator_Generate_IncludeDeprecatedFalse_ExcludesDeprecatedConcept()
    {
        // Arrange
        var factory = _fixture.Cpp20PublicFactory;

        // Assert: the deprecated concept has no page and is not listed on the namespace page
        Assert.False(
            factory.Writers.ContainsKey("fixtures/RetiredSmall"),
            "RetiredSmall should be excluded when IncludeDeprecated=false");
        var cells = factory.Writers["fixtures"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]);
        Assert.DoesNotContain(cells, cell => cell.Contains("RetiredSmall", StringComparison.Ordinal));
    }

    /// <summary>Validates that a deprecated concept is included when <see cref="CppGeneratorOptions.IncludeDeprecated"/> is true.</summary>
    [Fact]
    public void CppGenerator_Generate_IncludeDeprecatedTrue_IncludesDeprecatedConcept()
    {
        // Arrange
        var factory = _fixture.Cpp20WithDeprecatedFactory;

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("fixtures/RetiredSmall"),
            "RetiredSmall should be included when IncludeDeprecated=true");
    }

    /// <summary>Validates that a public concept appears as a section in single-file output.</summary>
    [Fact]
    public void CppGenerator_SingleFile_Concept_AppearsInOutput()
    {
        // Arrange
        var writer = _fixture.Cpp20SingleFileFactory.Writers["api"];

        // Assert: the concept has its own heading and its declaration keeps the macro invocation
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "Small");
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("concept Small = FIXTURES_IS_SMALL(T);", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that additional compiler arguments reach clang: with <c>--target=arm-none-eabi</c>
    ///     a header that calls an ARM builtin is documented.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_AdditionalCompilerArguments_DocumentsTargetSpecificHeader()
    {
        // Skip when clang, or its ARM target, is not available
        if (!ClangAstParserTests.IsArmTargetAvailable())
        {
            Assert.Skip("clang with an ARM target is not available on this system.");
        }

        // Arrange
        var options = BuildArmOptions(ClangAstParserTests.ArmTargetArgument);
        var factory = new InMemoryMarkdownWriterFactory();

        // Act: generate with the ARM target selected
        new CppGenerator(options)
            .Parse(new InMemoryContext())
            .Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: the free function page is written
        Assert.True(factory.Writers.ContainsKey("fixtures/barrier"), "Expected a page for fixtures::barrier");
    }

    /// <summary>
    ///     Validates that, with the <c>--target=x86_64-unknown-linux-gnu</c> compiler argument, a header
    ///     that calls an ARM builtin stops generation with clang's errors for the public header. The
    ///     x86-64 target is passed explicitly so the result does not depend on clang's default target.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TargetSpecificHeaderWithX86TargetArgument_ThrowsClangErrors()
    {
        // Skip when clang, or its x86-64 target, is not available
        if (!ClangAstParserTests.IsX86TargetAvailable())
        {
            Assert.Skip("clang with an x86-64 target is not available on this system.");
        }

        // Arrange: the ARM fixture root compiled for an x86-64 target
        var generator = new CppGenerator(BuildArmOptions(ClangAstParserTests.X86TargetArgument));

        // Act
        var ex = Assert.Throws<InvalidOperationException>(() => generator.Parse(new InMemoryContext()));

        // Assert: clang's errors in the public header are reported
        Assert.Contains("clang reported errors in public headers", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Builds generator options for the ARM fixture root with the given extra clang arguments.</summary>
    /// <param name="clangArgs">The additional compiler arguments to pass to clang.</param>
    /// <returns>Options that document the ARM fixture root.</returns>
    private static CppGeneratorOptions BuildArmOptions(params string[] clangArgs) => new()
    {
        LibraryName = "Arm",
        PublicIncludeRoots = [FixturePaths.GetArmFixtureIncludeDir()],
        AdditionalCompilerArguments = clangArgs,
    };

    /// <summary>Validates that a method with parameters receives its own member page.</summary>
    [Fact]
    public void CppGenerator_Generate_MethodWithParameters_CreatesMemberPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: GetGreeting has a parameter so it gets its own page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass/GetGreeting"),
            "Expected member page for SampleClass::GetGreeting");
    }

    /// <summary>
    ///     Validates that the type page for <c>SampleClass</c> lists the parameter type in
    ///     the <c>GetGreeting</c> method row link text so readers can distinguish overloads.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_SampleClass_TypePage_MethodRowShowsParameterType()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the SampleClass type page must include a method row whose link cell
        // starts with "[GetGreeting(" followed by a non-empty parameter type, confirming
        // the parentheses are not empty as they were before the fix
        var writer = factory.Writers["fixtures/SampleClass"];
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        var allCells = tables.SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(
            allCells,
            c => c.StartsWith("[GetGreeting(", StringComparison.Ordinal)
                 && !c.StartsWith("[GetGreeting()", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that an individual method member page uses an H1 heading, consistent
    ///     with the page-as-standalone-document convention.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MemberPage_UsesH1Heading()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the GetGreeting member page must open with an H1 heading containing the
        // class and method name so every generated page starts at H1
        var writer = factory.Writers["fixtures/SampleClass/GetGreeting"];
        var firstHeading = writer.Operations.OfType<HeadingOperation>().First();
        Assert.Equal(1, firstHeading.Level);
        Assert.Contains("GetGreeting", firstHeading.Text, StringComparison.Ordinal);
    }

    /// <summary>Validates that parameterless methods and free functions all receive separate pages.</summary>
    [Fact]
    public void CppGenerator_AllMembers_GetSeparateFiles()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: parameterless method in SampleClass gets own page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass/Reset"),
            "Expected member page for SampleClass::Reset");

        // Assert: parameterless method in RemarksClass gets own page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/RemarksClass/Compute"),
            "Expected member page for RemarksClass::Compute");

        // Assert: free function in fixtures namespace gets own page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Add"),
            "Expected member page for free function fixtures::Add");
    }

    /// <summary>Validates that generated output files follow the established naming convention.</summary>
    [Fact]
    public void CppGenerator_OutputFiles_FollowNamingConvention()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: root entrypoint is "api"
        Assert.True(factory.Writers.ContainsKey("api"));

        // Assert: namespace file key is "{namespace}" (root level, not in a subfolder)
        Assert.True(factory.Writers.ContainsKey("fixtures"));

        // Assert: type file key is "{namespace}/{typeName}"
        Assert.True(factory.Writers.ContainsKey("fixtures/SampleClass"));

        // Assert: member file key is "{namespace}/{typeName}/{memberName}"
        Assert.True(factory.Writers.ContainsKey("fixtures/SampleClass/Reset"));
    }

    /// <summary>Validates that a type with a doc comment writes the summary text as a paragraph.</summary>
    [Fact]
    public void CppGenerator_Generate_TypeWithDocComment_WritesSummaryToParagraph()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the SampleClass page must contain the key summary words from the @brief tag
        var writer = factory.Writers["fixtures/SampleClass"];
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("sample class", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Validates that a method with a doc comment writes the summary text as a paragraph.</summary>
    [Fact]
    public void CppGenerator_Generate_MethodWithDocComment_WritesSummaryToParagraph()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the GetGreeting page must contain the key summary word from the @brief tag
        var writer = factory.Writers["fixtures/SampleClass/GetGreeting"];
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(paragraphs, p => p.Contains("greeting", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Validates that a member with no doc comment writes the no-description placeholder.</summary>
    [Fact]
    public void CppGenerator_Generate_MissingDocComment_WritesPlaceholder()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Refresh() has no Doxygen comment — the generator must emit the placeholder
        var writer = factory.Writers["fixtures/SampleClass/Refresh"];
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("*No description provided.*", paragraphs);
    }

    /// <summary>Validates that free functions receive their own top-level pages under the namespace key.</summary>
    [Fact]
    public void CppGenerator_Generate_FreeFunctions_GetOwnPages()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: free functions in the fixtures namespace get pages at "{namespace}/{functionName}"
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Add"),
            "Expected page for free function fixtures::Add at 'fixtures/Add'");
    }

    /// <summary>Validates that generating from valid fixture headers creates a page for <c>SampleStatus</c> enum.</summary>
    [Fact]
    public void CppGenerator_Generate_ValidHeaders_CreatesEnumPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: enum page key follows the same "{namespace}/{typeName}" pattern as classes
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected enum page for SampleStatus at 'fixtures/SampleStatus'");
    }

    /// <summary>Validates that the <c>SampleStatus</c> enum page contains all declared enum value names.</summary>
    [Fact]
    public void CppGenerator_Generate_EnumPage_ContainsValues()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the enum values table must contain every declared SampleStatus value
        var writer = factory.Writers["fixtures/SampleStatus"];
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        var allCells = tables.SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(allCells, c => c.Contains("Active", StringComparison.Ordinal));
        Assert.Contains(allCells, c => c.Contains("Pending", StringComparison.Ordinal));
        Assert.Contains(allCells, c => c.Contains("Failed", StringComparison.Ordinal));
    }

    /// <summary>Validates that the template class <c>Stack</c> receives its own type page.</summary>
    [Fact]
    public void CppGenerator_Generate_TemplateClass_CreatesTypePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Stack is a template class and must receive its own documentation page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Stack"),
            "Expected type page for template class Stack at 'fixtures/Stack'");
    }

    /// <summary>Validates that the <c>Circle</c> inheritance class receives its own type page.</summary>
    [Fact]
    public void CppGenerator_Generate_InheritanceClass_CreatesTypePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Circle inherits from Shape and must receive its own documentation page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Circle"),
            "Expected type page for Circle at 'fixtures/Circle'");
    }

    /// <summary>
    ///     Validates that the type page for a class with a base class includes the base class
    ///     name in the signature block so that the inheritance relationship is visible without
    ///     opening the header file.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_InheritanceClass_EmitsBaseClassInSignature()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the Circle type page must exist
        Assert.True(factory.Writers.TryGetValue("fixtures/Circle", out var writer), "Expected type page for Circle");
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains(": public Shape", StringComparison.Ordinal));
    }

    /// <summary>Validates that the <c>Circle</c> constructor receives its own member detail page.</summary>
    [Fact]
    public void CppGenerator_Generate_Constructor_CreatesConstructorPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Circle has an explicit constructor that must receive its own page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Circle/Circle"),
            "Expected constructor page for Circle::Circle at 'fixtures/Circle/Circle'");
    }

    /// <summary>Validates that a type page contains the fully-qualified C++ name in its signature block.</summary>
    [Fact]
    public void CppGenerator_Generate_TypePage_ContainsQualifiedName()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the SampleClass type page must include "fixtures::SampleClass" in its signature
        // comment so an AI reader knows the exact qualified name to use in code
        var writer = factory.Writers["fixtures/SampleClass"];
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("fixtures::SampleClass", StringComparison.Ordinal));
    }

    /// <summary>Validates that a member page contains the fully-qualified C++ name in its signature block.</summary>
    [Fact]
    public void CppGenerator_Generate_MemberPage_ContainsQualifiedName()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the GetGreeting member page must include the fully-qualified name so that
        // an AI reader can call "fixtures::SampleClass::GetGreeting" without guessing the namespace
        var writer = factory.Writers["fixtures/SampleClass/GetGreeting"];
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("fixtures::SampleClass::GetGreeting", StringComparison.Ordinal));
    }

    /// <summary>Validates that the variadic free function <c>Format</c> receives its own page.</summary>
    [Fact]
    public void CppGenerator_Generate_VariadicFunction_CreatesPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Format is a variadic free function and must receive its own documentation page
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Format"),
            "Expected page for variadic free function fixtures::Format at 'fixtures/Format'");
    }

    /// <summary>
    ///     Validates that the member whose name is first in ordinal order keeps the plain page
    ///     name when two members differ only in case.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_CaseCollisionClass_FirstCaseTwinKeepsPlainName()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("fixtures/CaseCollisionClass/Name"),
            "Expected the page 'Name' for the first case twin");
    }

    /// <summary>
    ///     Validates that the other case twin gets its own numbered page instead of sharing
    ///     a page or overwriting the first one.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_CaseCollisionClass_SecondCaseTwinGetsNumberedPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("fixtures/CaseCollisionClass/name-2"),
            "Expected the page 'name-2' for the second case twin");
        Assert.False(
            factory.Writers.ContainsKey("fixtures/CaseCollisionClass/name"),
            "Expected no page named 'name' that differs from 'Name' only by case");
    }

    /// <summary>
    ///     Validates that each case twin page documents only its own member: the method
    ///     <c>Name()</c> on <c>Name</c> and the field <c>name</c> on <c>name-2</c>.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_CaseCollisionClass_EachPageDocumentsOneMember()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        Assert.True(factory.Writers.TryGetValue("fixtures/CaseCollisionClass/Name", out var methodWriter));
        Assert.True(factory.Writers.TryGetValue("fixtures/CaseCollisionClass/name-2", out var fieldWriter));

        // Act
        var methodHeadings = methodWriter.Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 1)
            .Select(h => h.Text)
            .ToList();
        var fieldHeadings = fieldWriter.Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 1)
            .Select(h => h.Text)
            .ToList();

        // Assert
        Assert.Equal(["CaseCollisionClass.Name"], methodHeadings);
        Assert.Equal(["CaseCollisionClass.name"], fieldHeadings);
    }

    /// <summary>
    ///     Validates that a method with a <c>@details</c> Doxygen block emits the extended
    ///     details text as a second paragraph after the brief summary paragraph.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MethodWithDetails_WritesDetailsParagraph()
    {
        // Arrange: RemarksClass::Compute carries a @details block in its Doxygen comment
        var factory = _fixture.PublicFactory;

        // Assert: the Compute member page must contain a paragraph with the @details text
        var writer = factory.Writers["fixtures/RemarksClass/Compute"];
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("iterative algorithm", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that the namespace description in <c>api.md</c> falls back to the
    ///     no-description placeholder when no namespace-level doc comment is present, rather
    ///     than incorrectly using a class summary.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NamespaceWithoutDocComment_UsesPlaceholderDescription()
    {
        // Arrange: no fixture namespace carries a namespace-level Doxygen comment
        var factory = _fixture.PublicFactory;

        // Assert: the namespace table in api.md must list the placeholder for the fixtures namespace,
        // confirming the description is taken from the namespace object (none present) and not
        // misattributed from a class summary
        var apiWriter = factory.Writers["api"];
        var nsTable = apiWriter.Operations.OfType<TableOperation>().First();
        var fixturesRow = nsTable.Rows.First(r => r[0].Contains("fixtures", StringComparison.Ordinal));
        Assert.Equal("*No description provided.*", fixturesRow[2]);
    }

    /// <summary>
    ///     Validates that an enum page contains the <c>#include</c> directive for the header
    ///     that declares the enum.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_EnumPage_ContainsIncludeDirective()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the SampleStatus enum page must contain an #include directive in its signature
        // block so readers can copy-paste the include path without consulting the header tree
        var writer = factory.Writers["fixtures/SampleStatus"];
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("#include", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a free-function page contains the <c>#include</c> directive for the
    ///     header that declares the function.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FreeFunctionPage_ContainsIncludeDirective()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the Add free-function page must contain an #include directive in its signature
        // block so readers can include the correct header without browsing the source tree
        var writer = factory.Writers["fixtures/Add"];
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("#include", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that when no <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> are set,
    ///     all headers under the include roots with recognized C++ extensions are documented.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NoApiHeaderPatterns_DocumentsAllHeaders()
    {
        // Arrange: options with no ApiHeaderPatterns — the default glob should apply
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            // ApiHeaderPatterns intentionally left empty to exercise the default behavior
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: pages from multiple fixture headers must all be present, confirming the
        // default glob includes every recognized header under the include root
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected SampleClass page when no ApiHeaderPatterns are set");
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected SampleStatus page when no ApiHeaderPatterns are set");
        Assert.True(
            factory.Writers.ContainsKey("fixtures/FinalClass"),
            "Expected FinalClass page when no ApiHeaderPatterns are set");
    }

    /// <summary>
    ///     Validates that <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> with a specific
    ///     include pattern restricts header enumeration to files matching that pattern.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_IncludePattern_OnlyMatchingFilesDocumented()
    {
        // Arrange: include only SampleClass.h to isolate a single type
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = ["**/SampleClass.h"],
            WorkingDirectory = FixturePaths.GetFixtureIncludeDir(),
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass page must exist because its header matched the include pattern
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected SampleClass page when included by pattern");

        // Assert: SampleStatus page must not exist because SampleEnum.h was not included
        Assert.False(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected SampleStatus to be absent when not matched by include pattern");
    }

    /// <summary>
    ///     Validates that a <c>!</c>-prefixed exclusion pattern in
    ///     <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> excludes matching headers while
    ///     leaving all other headers documented.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_ExcludePattern_ExcludesMatchingFiles()
    {
        // Arrange: catch-all followed by an exclusion pattern for SampleClass.h
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = ["**/*", "!**/SampleClass.h"],
            WorkingDirectory = FixturePaths.GetFixtureIncludeDir(),
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass page must not exist because its header was excluded by the exclusion pattern
        Assert.False(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected SampleClass to be absent when its header is excluded by exclusion pattern");

        // Assert: SampleStatus page must still exist because SampleEnum.h was not excluded
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected SampleStatus to be present when only SampleClass.h is excluded");
    }

    /// <summary>
    ///     Validates gitignore-style re-include semantics: a header that is first excluded by
    ///     an exclusion pattern and then re-included by a later positive pattern is documented.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_ReInclude_GitignoreSemantics_IncludesReIncludedHeader()
    {
        // Arrange: catch-all, exclude DeprecatedClass.h, then re-include it;
        // IncludeDeprecated=true so the class appears in output even when its header is parsed
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = ["**/*", "!**/DeprecatedClass.h", "**/DeprecatedClass.h"],
            IncludeDeprecated = true,
            WorkingDirectory = FixturePaths.GetFixtureIncludeDir(),
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: DeprecatedClass must be documented because the re-include pattern wins
        Assert.True(
            factory.Writers.ContainsKey("fixtures/DeprecatedClass"),
            "Expected DeprecatedClass page when re-included after exclusion");
    }

    /// <summary>
    ///     Validates that an exclusion pattern without a subsequent re-include permanently
    ///     removes a header from documentation, confirming last-match-wins semantics.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_ExcludeWithoutReInclude_ExcludesHeader()
    {
        // Arrange: catch-all followed by exclusion pattern for DeprecatedClass.h (no re-include);
        // IncludeDeprecated=true so the class would appear if the header were parsed
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = ["**/*", "!**/DeprecatedClass.h"],
            IncludeDeprecated = true,
            WorkingDirectory = FixturePaths.GetFixtureIncludeDir(),
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: DeprecatedClass must not be documented because the exclusion pattern is final
        Assert.False(
            factory.Writers.ContainsKey("fixtures/DeprecatedClass"),
            "Expected DeprecatedClass to be absent when excluded without re-include");
    }

    /// <summary>
    ///     Validates that symbols from a transitively-included header that is under a configured
    ///     PublicIncludeRoot but was NOT selected by ApiHeaderPatterns are excluded from output.
    ///     This confirms that api-headers filtering controls symbol ownership, not just which
    ///     files are passed to clang.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_TransitiveInclude_ExcludesNonSelectedSymbols()
    {
        // Arrange: select only TypeLinkClass.h; InheritanceClass.h is transitively included by it
        // but must NOT be treated as an owned source file
        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = ["**/TypeLinkClass.h"],
            WorkingDirectory = FixturePaths.GetFixtureIncludeDir(),
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: TypeLinkClass page must exist — its header was selected
        Assert.True(
            factory.Writers.ContainsKey("fixtures/TypeLinkClass"),
            "Expected TypeLinkClass page when its header is selected");

        // Assert: Shape and Circle must be absent — they are defined in InheritanceClass.h which
        // was not selected by --api-headers, even though it is under PublicIncludeRoot
        Assert.False(
            factory.Writers.ContainsKey("fixtures/Shape"),
            "Expected Shape to be absent: InheritanceClass.h was not selected by --api-headers");
        Assert.False(
            factory.Writers.ContainsKey("fixtures/Circle"),
            "Expected Circle to be absent: InheritanceClass.h was not selected by --api-headers");
    }

    /// <summary>
    ///     Validates that a relative <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> entry
    ///     selects only the file it names when resolved from <see cref="CppGeneratorOptions.WorkingDirectory"/>,
    ///     confirming that relative patterns are resolved from <c>WorkingDirectory</c> and not from
    ///     each include root.
    /// </summary>
    /// <remarks>
    ///     <c>WorkingDirectory</c> is set to the <em>parent</em> of the include root so that the
    ///     relative pattern contains an <c>include/</c> prefix (e.g. <c>include/fixtures/SampleClass.h</c>).
    ///     Under the old include-root expansion bug, the pattern would have been joined onto the include
    ///     root, producing a doubled path (<c>include/include/fixtures/SampleClass.h</c>) that matches
    ///     nothing — so the test would fail with the old code and pass only with the correct implementation.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_CwdRelativePattern_OnlyMatchingFilesDocumented()
    {
        // Arrange: WorkingDirectory is the parent of include/, not include/ itself.
        // The relative pattern therefore starts with "include/", which under the old
        // include-root expansion would have produced "include/include/..." — matching nothing.
        var workingDirectory = Path.GetDirectoryName(FixturePaths.GetFixtureIncludeDir())!;
        var absoluteSampleClassPath = Path.Join(FixturePaths.GetFixtureNamespaceDir(), "SampleClass.h");
        var relativePattern = Path.GetRelativePath(workingDirectory, absoluteSampleClassPath);

        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = [relativePattern],
            WorkingDirectory = workingDirectory,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass page must exist because its header was selected by the relative pattern
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected SampleClass page when selected by a WorkingDirectory-relative pattern");

        // Assert: SampleStatus page must not exist because SampleEnum.h was not selected
        Assert.False(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected SampleStatus to be absent when not matched by the WorkingDirectory-relative include pattern");
    }

    /// <summary>
    ///     Validates that a relative exclusion pattern removes the named file from the documented
    ///     header set while leaving all other headers present, confirming that
    ///     <see cref="CppGeneratorOptions.WorkingDirectory"/>-relative resolution applies to both
    ///     inclusion and exclusion patterns.
    /// </summary>
    /// <remarks>
    ///     <c>WorkingDirectory</c> is set to the <em>parent</em> of the include root so that both
    ///     the catch-all inclusion (<c>include/**/*</c>) and the exclusion contain an <c>include/</c>
    ///     prefix. Under the old include-root expansion bug, both would have been joined onto the
    ///     include root, producing doubled paths that match nothing — so the test validates the
    ///     correct CWD-relative behavior rather than accidentally passing with the old code.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_CwdRelativeExclusionPattern_ExcludesMatchingFiles()
    {
        // Arrange: WorkingDirectory is the parent of include/, not include/ itself.
        // Both the catch-all and the exclusion use "include/..." prefixes.
        // Under the old bug, joining onto the include root would double the prefix to
        // "include/include/..." — matching nothing and causing the test to fail.
        var workingDirectory = Path.GetDirectoryName(FixturePaths.GetFixtureIncludeDir())!;
        var absoluteSampleClassPath = Path.Join(FixturePaths.GetFixtureNamespaceDir(), "SampleClass.h");
        var relativeExclusion = "!" + Path.GetRelativePath(workingDirectory, absoluteSampleClassPath);

        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = ["include/**/*", relativeExclusion],
            WorkingDirectory = workingDirectory,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass page must not exist because its header was excluded by the relative exclusion pattern
        Assert.False(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected SampleClass to be absent when its header is excluded by a WorkingDirectory-relative exclusion pattern");

        // Assert: SampleStatus page must still exist because SampleEnum.h was not excluded
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected SampleStatus to be present when only SampleClass.h is excluded by WorkingDirectory-relative pattern");
    }

    /// <summary>
    ///     Validates that a relative <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> entry is
    ///     resolved against the process's current working directory when
    ///     <see cref="CppGeneratorOptions.WorkingDirectory"/> is left null, confirming the documented
    ///     fallback behavior rather than throwing or silently matching nothing.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_NullWorkingDirectory_FallsBackToCurrentDirectory()
    {
        // Arrange: WorkingDirectory is intentionally left null so the generator must fall back to
        // Directory.GetCurrentDirectory(). Temporarily change the process CWD to the parent of the
        // include root so the relative pattern below resolves the same way the WorkingDirectory-set
        // tests above do.
        var workingDirectory = Path.GetDirectoryName(FixturePaths.GetFixtureIncludeDir())!;
        var absoluteSampleClassPath = Path.Join(FixturePaths.GetFixtureNamespaceDir(), "SampleClass.h");
        var relativePattern = Path.GetRelativePath(workingDirectory, absoluteSampleClassPath);
        var originalCurrentDirectory = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);

            var options = new CppGeneratorOptions
            {
                LibraryName = "Fixtures",
                PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
                ApiHeaderPatterns = [relativePattern],
                WorkingDirectory = null,
            };
            var factory = new InMemoryMarkdownWriterFactory();
            var generator = new CppGenerator(options);

            // Act
            generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

            // Assert: SampleClass page must exist because its header was selected by the relative
            // pattern resolved from the process current directory fallback
            Assert.True(
                factory.Writers.ContainsKey("fixtures/SampleClass"),
                "Expected SampleClass page when WorkingDirectory is null and the pattern falls back to the current directory");
        }
        finally
        {
            // Restore the process CWD so other tests are not affected
            Directory.SetCurrentDirectory(originalCurrentDirectory);
        }
    }

    /// <summary>
    ///     Validates that the type page for a <c>final</c> class contains the <c>final</c>
    ///     keyword in its signature block so that AI readers immediately know the class
    ///     cannot be used as a base class.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FinalClass_EmitsFinalKeywordInSignature()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the FinalClass type page must exist
        Assert.True(factory.Writers.TryGetValue("fixtures/FinalClass", out var writer), "Expected type page for FinalClass");
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("final", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the type page for a non-<c>final</c> class does not emit the
    ///     <c>final</c> keyword in its signature block, confirming that the <c>final</c>
    ///     annotation is only applied when the class is explicitly declared <c>final</c>.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NonFinalClass_DoesNotEmitFinalKeyword()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the SampleClass type page must exist and must not contain "final"
        // because SampleClass is not declared final
        Assert.True(factory.Writers.TryGetValue("fixtures/SampleClass", out var writer), "Expected type page for SampleClass");
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.DoesNotContain(
            signatures,
            s => s.Contains("final", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a class with operator overloads produces a shared <c>operators.md</c>
    ///     page at the expected key, rather than individual colliding pages for each operator.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassWithOperators_CreatesOperatorsPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: a single shared operators page is written for OperatorClass instead of
        // individual pages that would collide because operator+, operator-, etc. all
        // sanitize to the same file name
        Assert.True(
            factory.Writers.ContainsKey("fixtures/OperatorClass/operators"),
            "Expected a shared operators page at 'fixtures/OperatorClass/operators'");
    }

    /// <summary>
    ///     Validates that the operators page for a class with operator overloads contains
    ///     an entry for each declared operator, confirming all overloads are documented.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassWithOperators_OperatorsPageContainsOperatorEntry()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the operators page must exist
        Assert.True(factory.Writers.TryGetValue("fixtures/OperatorClass/operators", out var writer));

        // Assert: operator+ must appear as a heading on the operators page so readers
        // can navigate directly to the addition overload
        var headings = writer.Operations
            .OfType<HeadingOperation>()
            .Select(h => h.Text)
            .ToList();
        Assert.Contains(headings, h => h.Contains("operator+", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the type page for a class with operator overloads contains a link
    ///     to the shared <c>operators.md</c> page rather than to individual operator pages.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassWithOperators_TypePageLinksToOperatorsPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the OperatorClass type page must exist
        Assert.True(factory.Writers.TryGetValue("fixtures/OperatorClass", out var writer));

        // Assert: at least one table on the type page must contain a cell referencing
        // operators.md so that readers can navigate from the type page to the operators page
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        Assert.Contains(
            tables,
            t => t.Rows.Any(row => row.Any(cell => cell.Contains("operators.md", StringComparison.Ordinal))));
    }

    /// <summary>
    ///     Validates that namespace-level operator free functions are grouped onto a single
    ///     <c>operators.md</c> page at the namespace level, rather than producing individual
    ///     colliding pages for each operator overload.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NamespaceFreeOperator_CreatesNamespaceOperatorsPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: a shared namespace operators page is written under the fixtures namespace
        // for the free operator<< declared in OperatorClass.h
        Assert.True(
            factory.Writers.ContainsKey("fixtures/operators"),
            "Expected a shared namespace operators page at 'fixtures/operators'");
    }

    /// <summary>
    ///     Validates that a clang diagnostic whose source path does not belong to any
    ///     public header file is routed to <see cref="InMemoryContext.Lines"/> rather
    ///     than causing an <see cref="InvalidOperationException"/>.
    /// </summary>
    [Fact]
    public void CppGenerator_CheckForErrors_SystemHeaderDiagnostic_RoutesToContextLines()
    {
        // Arrange: a compilation result that contains one error from a path that does
        // not match any public header — simulating a clang diagnostic from a system
        // or third-party header included transitively by the public headers
        const string systemError = "/usr/include/stdio.h:42:5: error: unknown builtin";
        var result = new CppCompilationResult([], [systemError]);
        var context = new InMemoryContext();

        // Act: invoke CheckForErrors with an empty public-header list so no error
        // is classified as a user error; the method must not throw
        CppGenerator.CheckForErrors(result, [], context);

        // Assert: the system-header diagnostic is forwarded to context.Lines with
        // the "[CppGenerator] clang:" prefix so callers can identify its origin
        Assert.Contains(
            context.Lines,
            line => line.Contains("[CppGenerator] clang:", StringComparison.Ordinal)
                    && line.Contains(systemError, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a method returning an intra-library type emits a Markdown link in
    ///     the Returns column of the type page's Methods table.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_IntraLibraryReturnType_EmitsMarkdownLinkInReturnsCell()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: TypeLinkClass type page must exist
        Assert.True(
            factory.Writers.TryGetValue("fixtures/TypeLinkClass", out var writer),
            "Expected type page for TypeLinkClass");
        var operations = writer.Operations.ToList();
        var methodsIndex = operations.FindIndex(op => op is HeadingOperation h && h.Text == "Methods");
        Assert.True(methodsIndex >= 0, "Expected 'Methods' heading on TypeLinkClass page");
        var methodsTable = operations.Skip(methodsIndex + 1).OfType<TableOperation>().First();

        // Returns column (index 1) for CreateShape must contain a Markdown link, not plain text
        var row = methodsTable.Rows.FirstOrDefault(r => r[0].Contains("CreateShape", StringComparison.Ordinal));
        Assert.NotNull(row);
        Assert.Contains("[Shape]", row![1], StringComparison.Ordinal);
        Assert.Contains("Shape.md", row[1], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that when an ExternalTypeFixture class has a method whose return type
    ///     belongs to a non-library, non-std namespace, the generated type page contains an
    ///     External Types section listing those types.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ExternalTypeReference_EmitsExternalTypesSection()
    {
        // Arrange: ExternalTypeFixture.h declares a class whose GetLogger method returns
        // external::ns::Logger* — a type outside both the fixtures namespace and std::
        var factory = _fixture.PublicFactory;

        // Assert: type page for ExternalTypeFixture must exist
        Assert.True(
            factory.Writers.TryGetValue("fixtures/ExternalTypeFixture", out var writer),
            "Expected type page for ExternalTypeFixture");

        // Assert: the type page must contain an External Types section because GetLogger
        // returns a non-library, non-std type that is tracked by CppTypeLinkResolver
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(
            headings,
            h => h.Level == 2 && h.Text.Contains("External Types", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a deleted copy constructor is still documented and that its
    ///     signature contains <c>= delete</c> so that readers know copying is explicitly
    ///     forbidden without needing to open the header file.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DeletedCopyConstructor_EmitsDeleteSuffix()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the type page must exist
        Assert.True(
            factory.Writers.ContainsKey("fixtures/DeletedMembersClass"),
            "Expected type page for DeletedMembersClass");

        // Assert: both constructors share the same base name, so they share a single page
        // named after the class
        Assert.True(
            factory.Writers.TryGetValue("fixtures/DeletedMembersClass/DeletedMembersClass", out var writer),
            "Expected combined constructor page for DeletedMembersClass");

        // Assert: the combined constructor page must contain "= delete" for the deleted overload
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("= delete", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a deleted copy-assignment operator is still documented and that its
    ///     signature contains <c>= delete</c> so that readers know assignment is explicitly
    ///     forbidden without needing to open the header file.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DeletedCopyAssignmentOperator_EmitsDeleteSuffix()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the operators page for DeletedMembersClass must contain "= delete"
        Assert.True(
            factory.Writers.TryGetValue("fixtures/DeletedMembersClass/operators", out var writer),
            "Expected operators page for DeletedMembersClass");
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("= delete", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that generating from valid fixture headers creates individual pages
    ///     for each <c>using</c> type alias declared in the <c>TypeAliasFixtures.h</c> header.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypeAlias_CreatesAliasPages()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: each alias gets its own page under the namespace folder
        Assert.True(
            factory.Writers.ContainsKey("fixtures/item_id_t"),
            "Expected type alias page for item_id_t at 'fixtures/item_id_t'");
        Assert.True(
            factory.Writers.ContainsKey("fixtures/label_t"),
            "Expected type alias page for label_t at 'fixtures/label_t'");
    }

    /// <summary>
    ///     Validates that the type alias page for <c>item_id_t</c> contains the correct
    ///     <c>using</c> declaration and the doc-comment summary.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypeAliasPage_ContainsDeclarationAndSummary()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        var writer = factory.Writers["fixtures/item_id_t"];

        // Assert: the signature block must include the using declaration
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("using item_id_t = int32_t", StringComparison.Ordinal));

        // Assert: the summary paragraph must be present
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains(
            paragraphs,
            p => p.Contains("32-bit signed integer identifier", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the <c>fixtures</c> namespace summary page lists each type alias
    ///     in a "Type Aliases" section so readers can discover them without opening individual pages.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NamespacePage_ListsTypeAliases()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        var writer = factory.Writers["fixtures"];

        // Assert: the namespace page must contain a "Type Aliases" heading
        var headings = writer.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains(headings, h => h.Contains("Type Aliases", StringComparison.Ordinal));

        // Assert: the namespace page table must contain links to both alias pages
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        var allCells = tables.SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(allCells, c => c.Contains("item_id_t", StringComparison.Ordinal));
        Assert.Contains(allCells, c => c.Contains("label_t", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the type alias page for <c>label_t</c> shows a simplified underlying
    ///     type (<c>std::string</c> rather than the verbose clang form
    ///     <c>std::basic_string&lt;char, ...&gt;</c>), and that the namespace summary table
    ///     also uses the simplified form.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypeAliasPage_SimplifiesUnderlyingType()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the alias page declaration must use the simplified form (not the verbose clang form)
        var aliasWriter = factory.Writers["fixtures/label_t"];
        var signatures = aliasWriter.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("using label_t = std::string", StringComparison.Ordinal));
        Assert.DoesNotContain(
            signatures,
            s => s.Contains("basic_string", StringComparison.Ordinal));

        // Assert: the namespace summary table must also show the simplified underlying type
        var nsWriter = factory.Writers["fixtures"];
        var allCells = nsWriter.Operations.OfType<TableOperation>()
            .SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        var underlyingCell = allCells
            .SkipWhile(c => !c.Contains("label_t", StringComparison.Ordinal))
            .Skip(1)
            .FirstOrDefault();
        Assert.NotNull(underlyingCell);
        Assert.DoesNotContain("basic_string", underlyingCell, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a free function with a default parameter value includes the default
    ///     in its signature block (e.g. <c>uint32_t seed = 0</c>).
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DefaultParameter_SignatureContainsDefault()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: crc32 page must show the default value in its signature
        Assert.True(factory.Writers.TryGetValue("fixtures/crc32", out var writer));
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("seed = 0", StringComparison.Ordinal));
    }

    /// <summary>Validates that a boolean default argument is rendered as <c>false</c> in the function signature.</summary>
    [Fact]
    public void CppGenerator_Generate_BoolDefaultParameter_SignatureContainsFalse()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: configure page must show the bool default in its signature
        Assert.True(factory.Writers.TryGetValue("fixtures/configure", out var writer));
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("initial = false", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a negative integer default argument (e.g. <c>int max = -1</c>)
    ///     is rendered correctly in the function signature.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NegativeIntDefaultParameter_SignatureContainsNegativeValue()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: count_capped page must show the negative default in its signature
        Assert.True(factory.Writers.TryGetValue("fixtures/count_capped", out var writer));
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("max = -1", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a floating-point default argument (e.g. <c>float factor = 1.5f</c>)
    ///     is rendered in the function signature as written, with its type suffix.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FloatDefaultParameter_SignatureContainsValue()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: scale page must show the float default in its signature
        Assert.True(factory.Writers.TryGetValue("fixtures/scale", out var writer));
        var signatures = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        Assert.Contains(
            signatures,
            s => s.Contains("factor = 1.5f", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a nested class declared inside a public outer class receives its
    ///     own type page under the outer class's folder.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NestedClass_CreatesNestedClassPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Inner is a public nested class of Outer; its page must be under Outer's folder
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Outer/Inner"),
            "Expected nested class page at 'fixtures/Outer/Inner'");
    }

    /// <summary>
    ///     Validates that the outer class's type page lists the nested class in a
    ///     "Nested Classes" section so readers can discover inner types without opening the header.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NestedClass_ListedOnOuterClassPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the Outer type page must exist
        Assert.True(factory.Writers.TryGetValue("fixtures/Outer", out var writer), "Expected type page for Outer");

        // Assert: the page must include a "Nested Classes" heading
        var headings = writer.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains(headings, h => h.Contains("Nested Classes", StringComparison.Ordinal));

        // Assert: the "Nested Classes" table must contain "Inner" in a link cell
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        var allCells = tables.SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(allCells, c => c.Contains("Inner", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a <c>using</c> type alias declared inside a public class body receives
    ///     its own page under the class's folder so readers can navigate to it directly.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassScopedTypeAlias_CreatesAliasPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Outer::size_type must receive its own page under the Outer class folder
        Assert.True(
            factory.Writers.ContainsKey("fixtures/Outer/size_type"),
            "Expected class-scoped alias page at 'fixtures/Outer/size_type'");
    }

    /// <summary>
    ///     Validates that the outer class's type page lists its class-scoped type alias in a
    ///     "Type Aliases" section so readers can see the alias without navigating to a sub-page.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassScopedTypeAlias_ListedOnClassPage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the Outer type page must exist
        Assert.True(factory.Writers.TryGetValue("fixtures/Outer", out var writer), "Expected type page for Outer");

        // Assert: the page must include a "Type Aliases" heading
        var headings = writer.Operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        Assert.Contains(headings, h => h.Contains("Type Aliases", StringComparison.Ordinal));

        // Assert: the "Type Aliases" table must contain "size_type"
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        var allCells = tables.SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(allCells, c => c.Contains("size_type", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that two classes declaring the same alias name (<c>size_type</c>) each
    ///     produce a distinct page keyed by their fully-qualified class scope, confirming that
    ///     the <c>knownTypes</c> map does not collide across different owning classes.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassScopedTypeAlias_DoesNotCollideAcrossClasses()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: Outer::size_type and Other::size_type must each get their own distinct page;
        // a collision would cause only one of them to exist
        Assert.True(
            factory.Writers.TryGetValue("fixtures/Outer/size_type", out var outerSizeTypeWriter),
            "Expected alias page for Outer::size_type at 'fixtures/Outer/size_type'");
        Assert.True(
            factory.Writers.TryGetValue("fixtures/Other/size_type", out var otherSizeTypeWriter),
            "Expected alias page for Other::size_type at 'fixtures/Other/size_type'");

        // Assert: the two pages must be distinct writer instances so they contain different content
        Assert.NotSame(outerSizeTypeWriter, otherSizeTypeWriter);
    }

    /// <summary>
    ///     Validates that single-file output writes all API surface into a single <c>api</c>
    ///     writer with H1 library name, H2 namespace, H3 class, and H4 member headings,
    ///     no group headings (Constructors/Methods), and a compact bullet-list paragraph
    ///     summarizing each class's members.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_SingleFileOutput_WritesSingleApiMarkdown()
    {
        // Arrange: use the pre-generated single-file fixture factory — it emits with
        // OutputFormat.SingleFile over the same fixture headers as all other tests
        var factory = _fixture.PublicSingleFileFactory;

        // Assert: exactly one writer, keyed "api"
        Assert.Single(_fixture.PublicSingleFileFactory.Writers);
        Assert.True(factory.Writers.TryGetValue("api", out var writer), "Expected a single api writer for single-file output");
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();

        // Assert: H1 is the library-level title containing the library name
        Assert.Contains(
            headings,
            h => h.Level == 1 && h.Text.Contains("Fixtures", StringComparison.Ordinal));

        // Assert: H2 is the namespace heading
        Assert.Contains(
            headings,
            h => h.Level == 2 && h.Text.Contains("fixtures", StringComparison.Ordinal));

        // Assert: H3 is a class heading — SampleClass is always present in the fixture headers
        Assert.Contains(headings, h => h.Level == 3 && h.Text == "SampleClass");

        // Assert: H4 is a member heading — methods contain parentheses
        Assert.Contains(
            headings,
            h => h.Level == 4 && h.Text.Contains('('));

        // Assert: no group headings — single-file format emits members directly without section labels
        Assert.DoesNotContain(headings, h => h.Text == "Constructors");
        Assert.DoesNotContain(headings, h => h.Text == "Methods");

        // Assert: at least one compact bullet-list paragraph summarizing members is emitted
        var paragraphs = writer.Operations.OfType<ParagraphOperation>().ToList();
        Assert.Contains(paragraphs, p => p.Text.Contains("- **", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a method with a Doxygen <c>@code</c>/<c>@endcode</c> example block
    ///     produces a fenced <c>cpp</c> code block on its gradual-disclosure member page.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MethodWithCodeExample_EmitsCodeBlockOnMemberPage()
    {
        // Act: locate the member page for ExampleDocClass::GetGreeting
        var memberPage = _fixture.PublicFactory.Writers["fixtures/ExampleDocClass/GetGreeting"];

        // Assert: a fenced cpp code block was written
        var codeBlocks = memberPage.Operations.OfType<CodeBlockOperation>().ToList();
        Assert.Contains(codeBlocks, cb =>
            string.Equals(cb.Language, "cpp", StringComparison.Ordinal) &&
            cb.Code.Contains("GetGreeting", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a method with a Doxygen <c>@code</c>/<c>@endcode</c> example block
    ///     produces a fenced <c>cpp</c> code block in single-file output.
    /// </summary>
    [Fact]
    public void CppGenerator_SingleFile_MethodWithCodeExample_EmitsCodeBlock()
    {
        // Act: locate the single api.md writer and find the code blocks
        var writer = _fixture.PublicSingleFileFactory.Writers["api"];

        // Assert: a fenced cpp code block containing the example content was written
        var codeBlocks = writer.Operations.OfType<CodeBlockOperation>().ToList();
        Assert.Contains(codeBlocks, cb =>
            string.Equals(cb.Language, "cpp", StringComparison.Ordinal) &&
            cb.Code.Contains("GetGreeting", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that namespace-level <c>using</c> type alias declarations appear as headings
    ///     in the single-file <c>api.md</c> output, confirming the single-file emitter emits
    ///     type alias sections alongside class and enum sections.
    /// </summary>
    [Fact]
    public void CppGenerator_SingleFile_TypeAlias_AppearsInOutput()
    {
        // Act: locate the single api.md writer and find all headings
        var writer = _fixture.PublicSingleFileFactory.Writers["api"];
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();

        // Assert: the namespace-level alias item_id_t appears as a heading in the output
        Assert.Contains(headings, h => h.Text.Contains("item_id_t", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that an absolute <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> entry
    ///     selects the file it names via its absolute path, confirming that absolute patterns are
    ///     forwarded directly to the file collector without <c>WorkingDirectory</c> resolution.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ApiHeaderPatterns_AbsolutePattern_DocumentsMatchingFile()
    {
        // Arrange: build an absolute path to SampleClass.h and pass it as the only pattern
        var absoluteHeaderPath = Path.GetFullPath(
            Path.Join(FixturePaths.GetFixtureNamespaceDir(), "SampleClass.h"));

        var options = new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            ApiHeaderPatterns = [absoluteHeaderPath],
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var generator = new CppGenerator(options);

        // Act
        generator.Parse(new InMemoryContext()).Emit(factory, new EmitConfig(), new InMemoryContext());

        // Assert: SampleClass page must exist because the absolute pattern matched its header
        Assert.True(
            factory.Writers.ContainsKey("fixtures/SampleClass"),
            "Expected SampleClass page when its absolute header path was used as a pattern");

        // Assert: SampleStatus page must not exist because SampleEnum.h was not matched
        Assert.False(
            factory.Writers.ContainsKey("fixtures/SampleStatus"),
            "Expected SampleStatus to be absent when not matched by the absolute header pattern");
    }

    /// <summary>
    ///     Validates that a class declared with a test-class macro receives a type page under the
    ///     header that uses the macro, listing its test methods.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroTestClass_CreatesTypePage()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert: the type page exists and lists the test method
        Assert.True(
            factory.Writers.TryGetValue("fixtures/MacroTestClass", out var writer),
            "Expected type page for MacroTestClass");
        var cells = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r);
        Assert.Contains(cells, c => c.Contains("DocumentedTestMethod", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the class a GoogleTest-style test macro generates receives a type page
    ///     under its generated name.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroTestCase_CreatesTypePage()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("fixtures/MacroSuite_MacroCase_Test"),
            "Expected type page for MacroSuite_MacroCase_Test");
    }

    /// <summary>Validates that a plain class declared after a macro use still receives a type page.</summary>
    [Fact]
    public void CppGenerator_Generate_ClassAfterMacroUse_CreatesTypePage()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert
        Assert.True(
            factory.Writers.ContainsKey("fixtures/PlainAfterMacro"),
            "Expected type page for PlainAfterMacro");
    }

    /// <summary>
    ///     Validates that the hidden helper a test-method macro declares, whose name is reserved for
    ///     the implementation, has no page and is not listed anywhere.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroTestClass_OmitsReservedHelperMethod()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert: no page key and no listing mentions the helper
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("__GetTestMethodInfo_", StringComparison.Ordinal));
        var cells = factory.Writers.Values
            .SelectMany(w => w.Operations.OfType<TableOperation>())
            .SelectMany(t => t.Rows)
            .SelectMany(r => r);
        Assert.DoesNotContain(cells, c => c.Contains("__GetTestMethodInfo_", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the defaulted and deleted constructors and assignment operators a test
    ///     macro generates receive no pages.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroTestCase_OmitsGeneratedSpecialMembers()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert: neither a constructor page nor an operators page is written
        Assert.False(
            factory.Writers.ContainsKey("fixtures/MacroSuite_MacroCase_Test/MacroSuite_MacroCase_Test"),
            "Generated constructors should not be documented");
        Assert.False(
            factory.Writers.ContainsKey("fixtures/MacroSuite_MacroCase_Test/operators"),
            "Generated assignment operators should not be documented");
    }

    /// <summary>
    ///     Validates that a deleted copy constructor written directly in a header after a macro use
    ///     is still documented with its <c>= delete</c> suffix.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassAfterMacroUse_KeepsUserDeletedCopyConstructor()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert
        Assert.True(
            factory.Writers.TryGetValue("fixtures/PlainAfterMacro/PlainAfterMacro", out var writer),
            "Expected constructor page for PlainAfterMacro");
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("= delete", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that hand-written defaulted and deleted constructors whose name alone is
    ///     spelled through a macro are still documented.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_HandWrittenSpecialMembersWithMacroSpelledName_KeepsConstructorPage()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert: the constructor page lists both the defaulted and the deleted constructor
        Assert.True(
            factory.Writers.TryGetValue("fixtures/RenamedByMacro/RenamedByMacro", out var writer),
            "Expected constructor page for RenamedByMacro");
        var signatures = writer.Operations.OfType<SignatureOperation>().ToList();
        Assert.Contains(signatures, s => !s.Code.Contains("= delete", StringComparison.Ordinal));
        Assert.Contains(signatures, s => s.Code.Contains("= delete", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the page of a method produced by a test-method macro renders the comment
    ///     written above the macro use.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroTestMethod_RendersCommentAboveMacroUse()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert
        Assert.True(
            factory.Writers.TryGetValue("fixtures/MacroTestClass/DocumentedTestMethod", out var writer),
            "Expected member page for MacroTestClass::DocumentedTestMethod");
        Assert.Contains(
            writer.Operations.OfType<ParagraphOperation>(),
            p => p.Text.Contains("Verifies that a macro-produced method takes its comment.", StringComparison.Ordinal));
    }

    /// <summary>Returns the single signature code block written on a page of <paramref name="factory"/>.</summary>
    /// <param name="factory">The factory holding the page.</param>
    /// <param name="page">The page key.</param>
    /// <returns>The code of the page's signature block.</returns>
    private static string GetSignature(InMemoryMarkdownWriterFactory factory, string page)
    {
        Assert.True(factory.Writers.TryGetValue(page, out var writer), $"Expected page '{page}'");
        return Assert.Single(writer.Operations.OfType<SignatureOperation>()).Code;
    }

    /// <summary>Validates that the namespace page lists namespace-scope variables in a Variables table.</summary>
    [Fact]
    public void CppGenerator_Generate_NamespacePage_ListsVariables()
    {
        // Arrange
        var writer = _fixture.PublicFactory.Writers["fixtures"];

        // Assert: a Variables heading is followed by a table linking each variable page
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "Variables");
        var cells = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(cells, cell => cell.Contains("[MaxWidgets](fixtures/MaxWidgets.md)", StringComparison.Ordinal));
        Assert.Contains(cells, cell => cell.Contains("[Pi](fixtures/Pi.md)", StringComparison.Ordinal));
    }

    /// <summary>Validates that a variable page shows the declaration with its qualifiers and value, and the summary.</summary>
    [Fact]
    public void CppGenerator_Generate_VariablePage_ContainsDeclarationAndSummary()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Act
        var signature = GetSignature(factory, "fixtures/MaxWidgets");

        // Assert
        Assert.Contains("// fixtures::MaxWidgets", signature, StringComparison.Ordinal);
        Assert.Contains("inline constexpr int MaxWidgets = 16;", signature, StringComparison.Ordinal);
        Assert.Contains(
            factory.Writers["fixtures/MaxWidgets"].Operations.OfType<ParagraphOperation>(),
            p => p.Text == "The largest number of widgets a panel can hold.");
    }

    /// <summary>
    ///     Validates that variable declarations read as written: a constexpr pointer keeps the const of
    ///     the characters it points to, an extern variable shows its storage class, and a computed value is not shown.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_VariablePages_ShowDeclarationsAsWritten()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.Contains(
            "inline constexpr const char *DefaultWidgetName = \"widget\";",
            GetSignature(factory, "fixtures/DefaultWidgetName"),
            StringComparison.Ordinal);
        Assert.Contains("extern int WidgetCounter;", GetSignature(factory, "fixtures/WidgetCounter"), StringComparison.Ordinal);
        Assert.Contains("constexpr int ComputedWidgets;", GetSignature(factory, "fixtures/ComputedWidgets"), StringComparison.Ordinal);
    }

    /// <summary>Validates that a variable template page shows the template header before the declaration.</summary>
    [Fact]
    public void CppGenerator_Generate_VariableTemplatePage_ContainsTemplateHeader()
    {
        // Act
        var signature = GetSignature(_fixture.PublicFactory, "fixtures/Pi");

        // Assert
        Assert.Contains("template <typename T>\ninline constexpr T Pi;", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a deprecated variable is excluded by default and documented when deprecated
    ///     declarations are included.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DeprecatedVariable_ExcludedByDefault()
    {
        // Assert
        Assert.False(_fixture.PublicFactory.Writers.ContainsKey("fixtures/OldMaxWidgets"));
        Assert.True(_fixture.WithDeprecatedFactory.Writers.ContainsKey("fixtures/OldMaxWidgets"));
    }

    /// <summary>Validates that single-file output contains a section for each namespace-scope variable.</summary>
    [Fact]
    public void CppGenerator_SingleFile_Variable_AppearsInOutput()
    {
        // Arrange
        var writer = _fixture.PublicSingleFileFactory.Writers["api"];

        // Assert
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "MaxWidgets");
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("// fixtures::MaxWidgets\ninline constexpr int MaxWidgets = 16;", StringComparison.Ordinal));
    }

    /// <summary>Validates that a <c>typedef</c> gets an alias page that shows it in <c>using</c> form.</summary>
    [Fact]
    public void CppGenerator_Generate_TypedefPage_RendersUsingForm()
    {
        // Act
        var signature = GetSignature(_fixture.PublicFactory, "fixtures/callback_t");

        // Assert
        Assert.Contains("// fixtures::callback_t", signature, StringComparison.Ordinal);
        Assert.Contains("using callback_t = void (*)(int)", signature, StringComparison.Ordinal);
    }

    /// <summary>Validates that an alias template page shows the template header before the <c>using</c> line.</summary>
    [Fact]
    public void CppGenerator_Generate_AliasTemplatePage_ContainsTemplateHeader()
    {
        // Act
        var signature = GetSignature(_fixture.PublicFactory, "fixtures/vec_t");

        // Assert
        Assert.Contains("template <typename T>\nusing vec_t = std::vector<T>", signature, StringComparison.Ordinal);
    }

    /// <summary>Validates that single-file output shows an alias template with its template header.</summary>
    [Fact]
    public void CppGenerator_SingleFile_AliasTemplate_AppearsWithTemplateHeader()
    {
        // Arrange
        var writer = _fixture.PublicSingleFileFactory.Writers["api"];

        // Assert
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("// fixtures::vec_t\ntemplate <typename T>\nusing vec_t = std::vector<T>;", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a function declared in a global <c>extern "C"</c> block is listed on the
    ///     global namespace page and gets its own page, and that a record in an <c>extern "C"</c>
    ///     block inside a namespace gets a type page in that namespace.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ExternCDeclarations_DocumentedInEnclosingNamespace()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.True(factory.Writers.TryGetValue("global-namespace", out var globalPage), "Expected the global namespace page");
        var cells = globalPage.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains(cells, cell => cell.Contains("[device_init](global-namespace/device_init.md)", StringComparison.Ordinal));
        Assert.StartsWith("// device_init\n", GetSignature(factory, "global-namespace/device_init"), StringComparison.Ordinal);
        Assert.True(factory.Writers.ContainsKey("fixtures/CLinkageRecord"), "Expected the CLinkageRecord page");
    }

    /// <summary>
    ///     Validates that a type page lists public nested enums in an Enums table linking a page in the
    ///     class folder, and lists class-scope typedefs with the using aliases.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NestedEnumAndTypedef_ListedOnTypePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        var writer = factory.Writers["fixtures/ScopedValue"];

        // Assert
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Text == "Enums");
        var cells = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains("[Kind](ScopedValue/Kind.md)", cells);
        Assert.Contains("[int_type](ScopedValue/int_type.md)", cells);
        Assert.DoesNotContain(cells, cell => cell.Contains("Hidden", StringComparison.Ordinal));
        Assert.True(factory.Writers.ContainsKey("fixtures/ScopedValue/Kind"), "Expected the nested enum page");
        Assert.Contains("// fixtures::ScopedValue::Kind", GetSignature(factory, "fixtures/ScopedValue/Kind"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the members of an anonymous union are documented as fields of the enclosing
    ///     type, and that the members of a private anonymous struct appear only at the All tier.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_AnonymousMembers_DocumentedAsFields()
    {
        // Assert
        Assert.True(_fixture.PublicFactory.Writers.ContainsKey("fixtures/ScopedValue/i"), "Expected the field page for i");
        Assert.True(_fixture.PublicFactory.Writers.ContainsKey("fixtures/ScopedValue/d"), "Expected the field page for d");
        Assert.False(_fixture.PublicFactory.Writers.ContainsKey("fixtures/ScopedValue/hidden"));
        Assert.True(_fixture.AllFactory.Writers.ContainsKey("fixtures/ScopedValue/hidden"), "Expected the private field page at All");
    }

    /// <summary>Validates that single-file output shows a public nested enum below its class.</summary>
    [Fact]
    public void CppGenerator_SingleFile_NestedEnum_AppearsInOutput()
    {
        // Arrange
        var writer = _fixture.PublicSingleFileFactory.Writers["api"];

        // Assert
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Level == 4 && h.Text == "Kind");
        Assert.Contains(writer.Operations.OfType<TableOperation>(), t => t.Rows.Any(r => r[0] == "Integer"));
    }

    /// <summary>
    ///     Validates that single-file output shows a class-scoped alias template with its template header
    ///     and a Template Parameters table, as a namespace-scope alias template has.
    /// </summary>
    [Fact]
    public void CppGenerator_SingleFile_ClassAliasTemplate_ShowsTemplateParameters()
    {
        // Arrange
        var writer = _fixture.PublicSingleFileFactory.Writers["api"];

        // Assert
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("// fixtures::ScopedValue::pair_type\ntemplate <typename T>\nusing pair_type", StringComparison.Ordinal));
        Assert.Contains(
            writer.Operations.OfType<TableOperation>(),
            t => t.Headers[0] == "Template Parameter" && t.Rows.Any(r => r[0] == "T" && r[1] == "The type of both pair elements."));
    }

    /// <summary>
    ///     Validates that class template specializations get their own pages named with their template
    ///     arguments, show their template header, and are listed right after the primary template.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ClassTemplateSpecializations_DocumentedAlongsidePrimary()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: pages and template headers
        Assert.Contains("template <>", GetSignature(factory, "fixtures/traits{int}"), StringComparison.Ordinal);
        Assert.Contains("template <typename T>", GetSignature(factory, "fixtures/traits{T_}"), StringComparison.Ordinal);
        Assert.True(factory.Writers.ContainsKey("fixtures/traits{traits{int}}"), "Expected the nested-argument specialization page");
        Assert.False(factory.Writers.ContainsKey("fixtures/traits{long}"));
        Assert.Equal(
            @"traits\<int\>",
            factory.Writers["fixtures/traits{int}"].Operations.OfType<HeadingOperation>().First().Text);

        // Assert: the namespace Types table lists the specializations right after the primary
        var names = factory.Writers["fixtures"].Operations.OfType<TableOperation>().First().Rows
            .Select(r => r[0])
            .Where(cell => cell.StartsWith("[traits", StringComparison.Ordinal))
            .ToList();
        Assert.Equal("[traits](fixtures/traits.md)", names[0]);
        Assert.Contains(@"[traits\<int\>](fixtures/traits{int}.md)", names);
    }

    /// <summary>Validates that a derived class page lists base members brought in by using-declarations.</summary>
    [Fact]
    public void CppGenerator_Generate_UsingDeclarations_ListedOnDerivedTypePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.True(factory.Writers.ContainsKey("fixtures/UsingDerived/run"), "Expected the run page on the derived type");
        Assert.True(factory.Writers.ContainsKey("fixtures/UsingDerived/value"), "Expected the value page on the derived type");
    }

    /// <summary>
    ///     Validates that a class template page shows its template header as declared and a Template
    ///     Parameters table with the <c>@tparam</c> descriptions.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TemplateClassPage_ShowsParametersAsDeclared()
    {
        // Arrange
        var factory = _fixture.Cpp20PublicFactory;

        // Act
        var signature = GetSignature(factory, "fixtures/Buffer");
        var writer = factory.Writers["fixtures/Buffer"];

        // Assert
        Assert.Contains(
            "template <class T, unsigned long N = 4, Integral I = int, template <typename> class C = Box, typename... Ts>",
            signature,
            StringComparison.Ordinal);
        Assert.Equal(@"Buffer\<T, N, I, C, Ts...\>", writer.Operations.OfType<HeadingOperation>().First().Text);
        Assert.Contains(writer.Operations.OfType<HeadingOperation>(), h => h.Level == 2 && h.Text == "Template Parameters");
        var rows = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(rows, r => r[0] == "N" && r[1] == "The capacity.");
        Assert.Contains(rows, r => r[0] == "Ts" && r[1] == "*No description provided.*");
    }

    /// <summary>Validates that the Stack page shows <c>template &lt;typename T&gt;</c> and its <c>@tparam</c> description.</summary>
    [Fact]
    public void CppGenerator_Generate_StackPage_ShowsTemplateParameterDoc()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.Contains("template <typename T>", GetSignature(factory, "fixtures/Stack"), StringComparison.Ordinal);
        Assert.Contains(
            factory.Writers["fixtures/Stack"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows),
            r => r[0] == "T" && r[1] == "The element type.");
    }

    /// <summary>
    ///     Validates that function, alias, variable, and concept templates show their template header
    ///     and a Template Parameters table, and that unnamed parameters keep the header complete.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_OtherTemplatePages_ShowTemplateParameters()
    {
        // Arrange
        var factory = _fixture.Cpp20PublicFactory;

        // Assert: headers
        Assert.Contains("template <typename T>\nT larger(T a, T b)", GetSignature(factory, "fixtures/larger"), StringComparison.Ordinal);
        Assert.Contains("template <unsigned long Capacity>\nusing IntBuffer", GetSignature(factory, "fixtures/IntBuffer"), StringComparison.Ordinal);
        Assert.Contains("template <typename, int = 0>", GetSignature(factory, "fixtures/UnnamedTag"), StringComparison.Ordinal);

        // Assert: Template Parameters rows from @tparam
        foreach (var (page, name, description) in new[]
        {
            ("fixtures/larger", "T", "The value type."),
            ("fixtures/IntBuffer", "Capacity", "The capacity."),
            ("fixtures/zero_of", "T", "The type."),
            ("fixtures/Integral", "T", "The type to check."),
        })
        {
            Assert.Contains(
                factory.Writers[page].Operations.OfType<TableOperation>().SelectMany(t => t.Rows),
                r => r[0] == name && r[1] == description);
        }
    }

    /// <summary>Validates that single-file output shows a function template header and its template parameter table.</summary>
    [Fact]
    public void CppGenerator_SingleFile_FunctionTemplate_ShowsTemplateParameters()
    {
        // Arrange
        var writer = _fixture.Cpp20SingleFileFactory.Writers["api"];

        // Assert
        Assert.Contains(
            writer.Operations.OfType<SignatureOperation>(),
            s => s.Code.Contains("template <typename T>\nT fixtures::larger(T a, T b)", StringComparison.Ordinal));
        Assert.Contains(
            writer.Operations.OfType<TableOperation>(),
            t => t.Headers[0] == "Template Parameter" && t.Rows.Any(r => r[0] == "T" && r[1] == "The value type."));
    }

    /// <summary>
    ///     Validates that no page of the macro fixture output mentions the fixed-name guards a test
    ///     framework's initialize macros declare, while the user's methods get pages.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroFrameworkGuards_DoNotAppear()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert
        foreach (var (key, writer) in factory.Writers)
        {
            Assert.DoesNotContain("_ONLY_ONE_", key, StringComparison.Ordinal);
            var texts = writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r)
                .Concat(writer.Operations.OfType<SignatureOperation>().Select(s => s.Code))
                .Concat(writer.Operations.OfType<HeadingOperation>().Select(h => h.Text));
            Assert.DoesNotContain(texts, text => text.Contains("_ONLY_ONE_", StringComparison.Ordinal));
        }

        Assert.True(factory.Writers.ContainsKey("fixtures/MacroTestClass/Setup"), "Expected the Setup page");
        Assert.True(factory.Writers.ContainsKey("fixtures/ModuleSetup"), "Expected the ModuleSetup page");
    }

    /// <summary>
    ///     Validates end to end that a list in a <c>@details</c> block reaches the generated page as a Markdown
    ///     list (blank line before the first item, one item per line) in both output formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DetailsWithList_EmitsMarkdownList()
    {
        // Arrange: the issue example in a header of its own
        var includeDir = Path.Join(Path.GetTempPath(), "ApiMarkCppDetailsList_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(includeDir);
        try
        {
            File.WriteAllText(
                Path.Join(includeDir, "parser.h"),
                """
                #pragma once
                /// @brief Parses input.
                /// @details Supported formats:
                /// - plain text
                /// - JSON
                bool parse(const char* text);
                """);
            var options = new CppGeneratorOptions { LibraryName = "Lists", PublicIncludeRoots = [includeDir] };
            var generator = new CppGenerator(options);
            var parsed = generator.Parse(new InMemoryContext());
            var gradual = new InMemoryMarkdownWriterFactory();
            var single = new InMemoryMarkdownWriterFactory();

            // Act
            parsed.Emit(gradual, new EmitConfig(), new InMemoryContext());
            parsed.Emit(single, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

            // Assert
            var paragraphsPerFormat = new[] { gradual, single }.Select(factory => factory.Writers.Values
                .SelectMany(w => w.Operations.OfType<ParagraphOperation>())
                .Select(p => p.Text)
                .ToList());
            Assert.All(paragraphsPerFormat, paragraphs => Assert.Contains("Supported formats:\n\n- plain text\n- JSON", paragraphs));
        }
        finally
        {
            Directory.Delete(includeDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates end to end that C++ names and types with Markdown-significant characters (a pipe operator, a
    ///     pointer operator, and a template specialization used through a pointer) render literally in gradual,
    ///     single-file, and compact single-file output: asterisks and angle brackets are escaped in headings, link
    ///     texts, and cells, a pipe is left for the table writer, and a compact entry's anchor is the slug of the
    ///     raw signature.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MarkdownSignificantSignatures_RenderLiterally()
    {
        // Arrange: legal C++ that every supported clang version parses (an operator needs a class or enum operand)
        var includeDir = Path.Join(Path.GetTempPath(), "ApiMarkCppMarks_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(includeDir);
        try
        {
            File.WriteAllText(
                Path.Join(includeDir, "marks.h"),
                """
                #pragma once
                namespace marks {
                /// @brief Flag set.
                enum class Flags { None = 0, Read = 1 };
                /// @brief Combines flags.
                bool operator|(Flags a, Flags b);
                /// @brief Pointer helpers.
                struct Ptrs {
                    /// @brief Multiplies a pointer.
                    int* operator*(int* b) const;
                };
                /// @brief A box.
                template <class T> struct Box {};
                /// @brief Takes a box.
                void take(Box<int>* p);
                }
                """);
            var options = new CppGeneratorOptions { LibraryName = "Marks", PublicIncludeRoots = [includeDir] };
            var parsed = new CppGenerator(options).Parse(new InMemoryContext());
            var gradual = new InMemoryMarkdownWriterFactory();
            var single = new InMemoryMarkdownWriterFactory();
            var compact = new InMemoryMarkdownWriterFactory();

            // Act
            parsed.Emit(gradual, new EmitConfig(), new InMemoryContext());
            parsed.Emit(single, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
            parsed.Emit(compact, new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true }, new InMemoryContext());

            // Assert: in every format the pointer operator is escaped and the pipe operator is unchanged
            static List<MarkdownOperation> All(InMemoryMarkdownWriterFactory factory) =>
                factory.Writers.Values.SelectMany(w => w.Operations).ToList();
            static List<string> Cells(InMemoryMarkdownWriterFactory factory) =>
                All(factory).OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r).ToList();
            Assert.Contains(All(gradual).OfType<HeadingOperation>(), h => h.Text == @"operator\*(int \*) const");
            Assert.Contains(All(single).OfType<HeadingOperation>(), h => h.Text == @"operator\*(int \*) const");
            Assert.Contains(All(gradual).OfType<HeadingOperation>(), h => h.Text.StartsWith("operator|(", StringComparison.Ordinal));
            Assert.Contains(All(single).OfType<HeadingOperation>(), h => h.Text.StartsWith("operator|(", StringComparison.Ordinal));

            // Assert: the template parameter type keeps its angle brackets and asterisk in every format
            Assert.Contains(Cells(gradual), c => c.EndsWith(@"\<int\> \*", StringComparison.Ordinal));
            Assert.Contains(Cells(single), c => c.EndsWith(@"Box\<int\> \*", StringComparison.Ordinal));
            Assert.Contains(Cells(compact), c => c.EndsWith(@"Box\<int\> \*", StringComparison.Ordinal));

            // Assert: the compact entry renders literally and is anchored with the slug of the raw signature
            var anchor = PageAnchorAllocator.Slug("operator*(int *) const");
            Assert.Contains(
                new ParagraphOperation($@"<a id=""{anchor}""></a>**operator\*(int \*) const**"),
                All(compact));
        }
        finally
        {
            Directory.Delete(includeDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the field pages of a class show each field name inside its declarator: a
    ///     function pointer, an array, a member-function pointer, a data-member pointer, a pointer to an
    ///     array, a pointer array, an array of function pointers, a constexpr function pointer, which drops its implied const,
    ///     and template arguments that hold a function pointer or an array pointer, which stay inside the type; a
    ///     namespace variable of such a type also shows its name after the type.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FieldDeclarators_NameInsideDeclarator()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: older clang versions qualify the member-pointer class, so only the tail is compared
        Assert.EndsWith("\nvoid (*callback)(int);", GetSignature(factory, "fixtures/DeclaratorHolder/callback"), StringComparison.Ordinal);
        Assert.EndsWith("\nint values[4];", GetSignature(factory, "fixtures/DeclaratorHolder/values"), StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorTarget::*method)(int);", GetSignature(factory, "fixtures/DeclaratorHolder/method"), StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorTarget::*member;", GetSignature(factory, "fixtures/DeclaratorHolder/member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint (*table)[3];", GetSignature(factory, "fixtures/DeclaratorHolder/table"), StringComparison.Ordinal);
        Assert.EndsWith("\nconst char *names[2];", GetSignature(factory, "fixtures/DeclaratorHolder/names"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid (*handlers[4])(int);", GetSignature(factory, "fixtures/DeclaratorHolder/handlers"), StringComparison.Ordinal);
        Assert.EndsWith("\nstatic constexpr void (*noop)(int);", GetSignature(factory, "fixtures/DeclaratorHolder/noop"), StringComparison.Ordinal);
        Assert.EndsWith("\nstatic constexpr int sizes[2];", GetSignature(factory, "fixtures/DeclaratorHolder/sizes"), StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorBox<void (*)(int)> callbacks;", GetSignature(factory, "fixtures/DeclaratorHolder/callbacks"), StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorBox<int, int (*)(char *)> cleanup;", GetSignature(factory, "fixtures/DeclaratorHolder/cleanup"), StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorBox<int (*)[3]> rows;", GetSignature(factory, "fixtures/DeclaratorHolder/rows"), StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorBox<void (*)(int)> g_declarator_callbacks;", GetSignature(factory, "fixtures/g_declarator_callbacks"), StringComparison.Ordinal);
    }

    /// <summary>Validates that single-file output shows class fields with their names inside their declarators.</summary>
    [Fact]
    public void CppGenerator_SingleFile_FieldDeclarators_NameInsideDeclarator()
    {
        // Arrange
        var signatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains("// fixtures::DeclaratorHolder::callback\nvoid (*callback)(int);", signatures);
        Assert.Contains("// fixtures::DeclaratorHolder::values\nint values[4];", signatures);
        Assert.Contains(signatures, s => s.StartsWith("// fixtures::DeclaratorHolder::method\nvoid (", StringComparison.Ordinal) &&
                                         s.EndsWith("DeclaratorTarget::*method)(int);", StringComparison.Ordinal));
        Assert.Contains(signatures, s => s.StartsWith("// fixtures::DeclaratorHolder::callbacks\n", StringComparison.Ordinal) &&
                                         s.EndsWith("DeclaratorBox<void (*)(int)> callbacks;", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that function and method pages show each parameter name inside its declarator: a function
    ///     pointer, a pointer to an array, a reference to an array, and a member-function pointer; an array
    ///     parameter as the pointer clang adjusts it to; and a parameter whose template arguments hold a function
    ///     pointer with its name after the type. The Parameters table shows each type alone.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ParameterDeclarators_NameInsideDeclarator()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: older clang versions qualify class names, so only the pieces around them are compared
        var change = GetSignature(factory, "fixtures/on_declarator_change");
        Assert.Contains("\nvoid on_declarator_change(void (*cb)(int), int (*rows)[3], int *legacy, ", change, StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorBox<void (*)(int)> callbacks)", change, StringComparison.Ordinal);
        var apply = GetSignature(factory, "fixtures/DeclaratorTarget/apply");
        Assert.Contains("\nvoid apply(int (&values)[3], void (", apply, StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorTarget::*handler)(int))", apply, StringComparison.Ordinal);
        Assert.Contains(
            factory.Writers["fixtures/on_declarator_change"].Operations.OfType<TableOperation>(),
            t => t.Rows.Any(r => r[0] == "cb" && r[1] == @"void (\*)(int)"));
    }

    /// <summary>Validates that single-file output shows function and method parameters with their names inside their declarators.</summary>
    [Fact]
    public void CppGenerator_SingleFile_ParameterDeclarators_NameInsideDeclarator()
    {
        // Arrange
        var signatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert: older clang versions qualify class names, so only the pieces around them are compared
        Assert.Contains(signatures, s => s.StartsWith("void fixtures::on_declarator_change(void (*cb)(int), int (*rows)[3], int *legacy, ", StringComparison.Ordinal) &&
                                         s.EndsWith("DeclaratorBox<void (*)(int)> callbacks)", StringComparison.Ordinal));
        Assert.Contains(signatures, s => s.StartsWith("// fixtures::DeclaratorTarget::apply\nvoid apply(int (&values)[3], void (", StringComparison.Ordinal) &&
                                         s.EndsWith("DeclaratorTarget::*handler)(int))", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that functions, methods, and function-pointer types declared with a calling convention
    ///     are shown with their return type and without the convention.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_CallingConventionFunctions_ShowSignatureWithoutConvention()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the signatures read as callers write them
        Assert.EndsWith("\nint cc_start()", GetSignature(factory, "fixtures/cc_start"), StringComparison.Ordinal);
        Assert.EndsWith("\nconst char * cc_name(int id)", GetSignature(factory, "fixtures/cc_name"), StringComparison.Ordinal);
        Assert.EndsWith("\nint * cc_pointer()", GetSignature(factory, "fixtures/cc_pointer"), StringComparison.Ordinal);
        Assert.EndsWith("\nusing cc_callback_t = void (*)(int)", GetSignature(factory, "fixtures/cc_callback_t"), StringComparison.Ordinal);
        Assert.EndsWith("\nextern void (*cc_handler)(int);", GetSignature(factory, "fixtures/cc_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nint Get() const", GetSignature(factory, "fixtures/CallingConventionWidget/Get"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid (*on_change)(int);", GetSignature(factory, "fixtures/CallingConventionWidget/on_change"), StringComparison.Ordinal);

        // Assert: no page of the fixture shows a calling-convention attribute
        foreach (var (key, writer) in factory.Writers.Where(w => w.Key.Contains("cc_", StringComparison.Ordinal) || w.Key.Contains("CallingConvention", StringComparison.Ordinal)))
        {
            var texts = writer.Operations.OfType<SignatureOperation>().Select(s => s.Code)
                .Concat(writer.Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r));
            Assert.DoesNotContain(texts, text => text.Contains("__attribute__", StringComparison.Ordinal));
        }
    }

    /// <summary>Validates that single-file output shows a function declared with a calling convention with its return type.</summary>
    [Fact]
    public void CppGenerator_SingleFile_CallingConventionFunction_ShowsReturnType()
    {
        // Arrange
        var signatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains("long fixtures::cc_fast(int a, int b)", signatures);
        Assert.DoesNotContain(signatures, s => s.Contains("cc_", StringComparison.Ordinal) && s.Contains("__attribute__", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a function page shows default arguments holding commas, parentheses, braces, string
    ///     literals, a lambda, and macros as written, a too-long default as <c>/* ... */</c>, and a constructor
    ///     default and C-style variadic ellipsis.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DefaultArguments_ShownAsWritten()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.EndsWith(
            "\nvoid defaults_as_written(std::map<int, int> table = std::map<int, int>{}, const char *close = \")\", " +
            "const char *raw = R\"(a)b)\", int area = default_area(2, 3), int (*fn)(int) = [](int x) { return x; }, " +
            "int bytes = sizeof(int) * 4, int spread = 2 + 3)",
            GetSignature(factory, "fixtures/defaults_as_written"),
            StringComparison.Ordinal);
        Assert.EndsWith(
            "\nvoid defaults_from_macros(int level = FIXTURE_DEFAULT_LEVEL, int scaled = FIXTURE_SCALE(2))",
            GetSignature(factory, "fixtures/defaults_from_macros"),
            StringComparison.Ordinal);
        Assert.EndsWith("\nvoid default_from_macro_equals(int value = 5)", GetSignature(factory, "fixtures/default_from_macro_equals"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid long_default(const char *text = /* ... */)", GetSignature(factory, "fixtures/long_default"), StringComparison.Ordinal);
        Assert.EndsWith("\nVariadicLogger(int level = 0, ...)", GetSignature(factory, "fixtures/VariadicLogger/VariadicLogger"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that single-file free-function sections show default arguments as written and the C-style
    ///     variadic ellipsis, with headings that end their parameter-type lists with <c>...</c>, and that parameter
    ///     packs keep their declarators.
    /// </summary>
    [Fact]
    public void CppGenerator_SingleFile_DefaultArgumentsAndVariadic_ShownInSignature()
    {
        // Arrange
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations;
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();

        // Assert: defaults and the variadic ellipsis
        Assert.Contains("uint32_t fixtures::crc32(const uint8_t *data, uint32_t length, uint32_t seed = 0U)", signatures);
        Assert.Contains("float fixtures::scale(float value, float factor = 1.5f)", signatures);
        Assert.Contains("void fixtures::defaults_from_macros(int level = FIXTURE_DEFAULT_LEVEL, int scaled = FIXTURE_SCALE(2))", signatures);
        Assert.Contains("int fixtures::Format(const char *format, ...)", signatures);
        Assert.Contains("// fixtures::VariadicLogger::Log\nvoid Log(const char *format, ...) const", signatures);
        Assert.Contains(@"Format(const char \*, ...)", headings);

        // Assert: parameter packs
        Assert.Contains("template <typename... Args>\nint fixtures::FormatArgs(const char *format, Args &&... args)", signatures);
        Assert.Contains("template <typename... Ts>\nvoid fixtures::ForEachCallback(Ts (*...callbacks)(int))", signatures);
    }

    /// <summary>
    ///     Validates that the pages of functions returning a function pointer, member-function pointer, array
    ///     reference, or pointer to a function returning a function pointer show the name and parameters inside the
    ///     return declarator, a trailing-return function in the trailing form, and the namespace page the return
    ///     types without a garbled External Types entry.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FunctionDeclaratorReturns_NameInsideReturnDeclarator()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: older clang versions qualify class names, so only the pieces around them are compared
        Assert.EndsWith("\nvoid (*declarator_handler(int id))(int)", GetSignature(factory, "fixtures/declarator_handler"), StringComparison.Ordinal);
        var method = GetSignature(factory, "fixtures/declarator_method");
        Assert.Contains("\nvoid (", method, StringComparison.Ordinal);
        Assert.EndsWith("DeclaratorReturnTarget::*declarator_method())(int)", method, StringComparison.Ordinal);
        Assert.EndsWith("\nint (&declarator_row())[3]", GetSignature(factory, "fixtures/declarator_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid (*(*declarator_factory(int kind))(double))(char)", GetSignature(factory, "fixtures/declarator_factory"), StringComparison.Ordinal);
        Assert.EndsWith("\nauto declarator_trailing(int id) -> void (*)(int)", GetSignature(factory, "fixtures/declarator_trailing"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid (*operator()(int id))(int)", factory.Writers["fixtures/DeclaratorReturnWidget/operators"].Operations.OfType<SignatureOperation>()
            .Single(s => s.Code.Contains("operator()", StringComparison.Ordinal)).Code, StringComparison.Ordinal);

        // Assert: the namespace page shows the return types, and the member-pointer return no longer splits
        // into a garbled External Types row ("*)(int)" in the Type cell)
        var rows = factory.Writers["fixtures"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(rows, r => r[0].Contains("[declarator_handler]", StringComparison.Ordinal) && r[1] == @"void (\*)(int)");
        Assert.Contains(rows, r => r[0].Contains("[declarator_row]", StringComparison.Ordinal) && r[1] == @"int (&)\[3\]");
        Assert.DoesNotContain(rows, r => r[0] == "*)(int)");
    }

    /// <summary>
    ///     Validates that single-file free-function sections of functions returning function pointers, member-function
    ///     pointers, and array references show the qualified name and parameters inside the return declarator.
    /// </summary>
    [Fact]
    public void CppGenerator_SingleFile_FunctionDeclaratorReturns_NameInsideReturnDeclarator()
    {
        // Arrange
        var signatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert: older clang versions qualify class names, so only the pieces around them are compared
        Assert.Contains("void (*fixtures::declarator_handler(int id))(int)", signatures);
        Assert.Contains("int (&fixtures::declarator_row())[3]", signatures);
        Assert.Contains("void (*(*fixtures::declarator_factory(int kind))(double))(char)", signatures);
        Assert.Contains("auto fixtures::declarator_trailing(int id) -> void (*)(int)", signatures);
        Assert.Contains(signatures, s => s.StartsWith("void (", StringComparison.Ordinal) &&
                                         s.EndsWith("DeclaratorReturnTarget::*fixtures::declarator_method())(int)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that function, field, variable, conversion, and specialization pages show declarations whose
    ///     template arguments, <c>decltype</c> operands, exception specifications, and default arguments hold
    ///     character and string literals with parentheses, angle brackets, and commas as declared, and that the
    ///     namespace page shows such declarator return types without links.
    /// </summary>
    /// <remarks>
    ///     Regression test: a parenthesis or bracket inside a literal was taken for a real one, which garbled the
    ///     signatures (<c>void) literal_take_row(...)</c>), named the conversions <c>operator LiteralBox</c> and the
    ///     specializations <c>LiteralBox&lt;'&gt;</c>, and linked declarator return types.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_LiteralTemplateArguments_ShownAsDeclared()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: functions
        Assert.EndsWith("\nLiteralBox<'('> (*literal_open_handler(int id))(double)", GetSignature(factory, "fixtures/literal_open_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nLiteralBox<')'> (*literal_close_handler(int id))(double)", GetSignature(factory, "fixtures/literal_close_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nLiteralBox<'<'> (*literal_less_handler(int id))(double)", GetSignature(factory, "fixtures/literal_less_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nUtf32LiteralBox<U')'> (*literal_utf32_handler(int id))(double)", GetSignature(factory, "fixtures/literal_utf32_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid literal_take_open(LiteralBox<'('> (*callback)(int))", GetSignature(factory, "fixtures/literal_take_open"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid literal_take_row(LiteralBox<')'> (&row)[3])", GetSignature(factory, "fixtures/literal_take_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid literal_take_char(decltype(')') c)", GetSignature(factory, "fixtures/literal_take_char"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid literal_take_text(decltype(\"a)b\") text)", GetSignature(factory, "fixtures/literal_take_text"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid literal_flush() noexcept(sizeof(LiteralBox<')'>) > 0)", GetSignature(factory, "fixtures/literal_flush"), StringComparison.Ordinal);
        Assert.EndsWith("\nauto literal_trailing(int id) -> LiteralBox<'('> (*)(int)", GetSignature(factory, "fixtures/literal_trailing"), StringComparison.Ordinal);
        Assert.EndsWith(
            "\nvoid literal_defaults(LiteralBox<'('> box = LiteralBox<'('>{}, LiteralBox<'>'> greater = LiteralBox<'>'>{}, " +
            "const char *text = \"a)b\", char open = '(', char close = ')', char less = '<', char more = '>', " +
            "const char *comma = \",\", const char *raw = R\"x(q)\")x\")",
            GetSignature(factory, "fixtures/literal_defaults"),
            StringComparison.Ordinal);

        // Assert: fields, a method, and a variable
        Assert.EndsWith("\nLiteralBox<'('> (*open_field)(int);", GetSignature(factory, "fixtures/LiteralWidget/open_field"), StringComparison.Ordinal);
        Assert.EndsWith("\nLiteralBox<')'> (*rows)[2];", GetSignature(factory, "fixtures/LiteralWidget/rows"), StringComparison.Ordinal);
        Assert.EndsWith("\nLiteralBox<')'> (*handler(int id) const noexcept)(int)", GetSignature(factory, "fixtures/LiteralWidget/handler"), StringComparison.Ordinal);
        Assert.Contains("\ninline LiteralBox<')'> (*literal_callback)(int)", GetSignature(factory, "fixtures/literal_callback"), StringComparison.Ordinal);

        // Assert: conversions
        var operators = factory.Writers["fixtures/LiteralWidget/operators"].Operations;
        Assert.Contains(operators.OfType<HeadingOperation>(), h => h.Text == @"operator LiteralBox\<'('\>() const");
        Assert.Contains(operators.OfType<HeadingOperation>(), h => h.Text == @"operator LiteralBox\<'\<'\>() const");
        Assert.Contains(operators.OfType<SignatureOperation>(), s => s.Code.EndsWith("\nexplicit operator LiteralBox<'('>() const", StringComparison.Ordinal));
        Assert.Contains(operators.OfType<SignatureOperation>(), s => s.Code.EndsWith("\noperator LiteralBox<'<'>() const", StringComparison.Ordinal));

        // Assert: specializations
        Assert.Equal(@"LiteralBox\<'\>'\>", factory.Writers["fixtures/LiteralBox{'}'}"].Operations.OfType<HeadingOperation>().First().Text);
        Assert.Equal(@"LiteralBox\<')'\>", factory.Writers["fixtures/LiteralBox{'_'}"].Operations.OfType<HeadingOperation>().First().Text);

        // Assert: the namespace page shows declarator return types as written, without links
        var rows = factory.Writers["fixtures"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        Assert.Contains(rows, r => r[0].Contains("[literal_trailing]", StringComparison.Ordinal) && r[1] == @"LiteralBox\<'('\> (\*)(int)");
        Assert.Contains(rows, r => r[0].Contains("[literal_open_handler]", StringComparison.Ordinal) && r[1] == @"LiteralBox\<'('\> (\*)(double)");
        Assert.Contains(rows, r => r[0].Contains("[literal_callback]", StringComparison.Ordinal) && r[1] == @"LiteralBox\<')'\> (\*)(int)");
    }

    /// <summary>
    ///     Validates that single-file output shows declarations whose template arguments, <c>decltype</c> operands,
    ///     exception specifications, and default arguments hold character and string literals with parentheses, angle
    ///     brackets, and commas as declared, with qualified names inside the declarators.
    /// </summary>
    /// <remarks>Regression test: a parenthesis or bracket inside a literal was taken for a real one.</remarks>
    [Fact]
    public void CppGenerator_SingleFile_LiteralTemplateArguments_ShownAsDeclared()
    {
        // Arrange
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations;
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();

        // Assert: signatures
        Assert.Contains("LiteralBox<'('> (*fixtures::literal_open_handler(int id))(double)", signatures);
        Assert.Contains("LiteralBox<'>'> (*fixtures::literal_greater_handler(int id))(double)", signatures);
        Assert.Contains("void fixtures::literal_take_row(LiteralBox<')'> (&row)[3])", signatures);
        Assert.Contains("void fixtures::literal_flush() noexcept(sizeof(LiteralBox<')'>) > 0)", signatures);
        Assert.Contains("// fixtures::LiteralWidget::open_field\nLiteralBox<'('> (*open_field)(int);", signatures);
        Assert.Contains("// fixtures::LiteralWidget::operator LiteralBox<'('>\nexplicit operator LiteralBox<'('>() const", signatures);
        Assert.Contains(signatures, s => s.StartsWith(
            "void fixtures::literal_defaults(LiteralBox<'('> box = LiteralBox<'('>{}, LiteralBox<'>'> greater = LiteralBox<'>'>{}, const char *text = \"a)b\"",
            StringComparison.Ordinal));

        // Assert: headings
        Assert.Contains("literal_take_char(decltype(')'))", headings);
        Assert.Contains(@"LiteralBox\<'\>'\>", headings);
        Assert.Contains(@"LiteralBox\<')'\>", headings);
        Assert.Contains(@"operator LiteralBox\<'\<'\>() const", headings);
    }

    /// <summary>
    ///     Validates that field, variable, method, and specialization pages show declarations whose template arguments
    ///     hold comparisons and shifts, parenthesized or not, inside array bounds or braces, or nested, as declared:
    ///     arrays with the name before the bounds, function and member pointers with the name inside the group, and
    ///     specializations named as written; and that the parameter table shows such a declarator type unlinked.
    /// </summary>
    /// <remarks>
    ///     Regression test: one depth counter for angle brackets and parentheses put the name after array bounds
    ///     (<c>ComparisonBox&lt;(1 &gt; 2)&gt;[2] greater_row;</c>), and a bracket or an unparenthesized <c>&lt;</c>
    ///     kept template arguments open, which hid declarator groups, linked declarator types, and cut
    ///     specialization names.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_ComparisonTemplateArguments_ShownAsDeclared()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        string Signature(string page) => GetSignature(factory, $"fixtures/{page}");

        // Assert: array fields and a variable, with the name before the bounds
        Assert.EndsWith("\nComparisonBox<(1 > 2)> greater_row[2];", Signature("ComparisonHolder/greater_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonBox<(1 < 2)> less_row[2];", Signature("ComparisonHolder/less_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonNumberBox<(comparison_shift >> 1)> shift_row[2];", Signature("ComparisonHolder/shift_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonPairBox<int, (3 > 2)> pair_row[2];", Signature("ComparisonHolder/pair_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonTypeBox<ComparisonBox<(1 > 2)>> nested_row[2];", Signature("ComparisonHolder/nested_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonBox<1 < 2> unparenthesized_row[2];", Signature("ComparisonHolder/unparenthesized_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonNumberBox<1 << 2> shifted_row[2];", Signature("ComparisonHolder/shifted_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonBox<comparison_low <= comparison_high> less_equal_row[2];", Signature("ComparisonHolder/less_equal_row"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonTypeBox<int[N > 1 ? 1 : 2]> greater_row[2];", Signature("ComparisonBounds/greater_row"), StringComparison.Ordinal);
        Assert.EndsWith("\ninline ComparisonBox<(1 > 2)> comparison_values[2];", Signature("comparison_values"), StringComparison.Ordinal);

        // Assert: function pointers, a member pointer, and functions with comparisons in their types and defaults
        Assert.EndsWith("\nComparisonBox<(1 > 2)> (*greater_callback)(int);", Signature("ComparisonHolder/greater_callback"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonTypeBox<int[N < 2 ? 1 : 2]> (*less_callback)(int);", Signature("ComparisonBounds/less_callback"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid take_less(ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*callback)(int))", Signature("ComparisonBounds/take_less"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonBox<N < 2> (*less_handler(int id))(double)", Signature("ComparisonBounds/less_handler"), StringComparison.Ordinal);
        Assert.EndsWith("ComparisonTypeBox<int[N > 1 ? 1 : 2]>::*greater_method())(int)", Signature("ComparisonBounds/greater_method"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid take_unparenthesized(ComparisonBox<1 < 2> (*callback)(int))", Signature("ComparisonHolder/take_unparenthesized"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonBox<1 < 2> (*comparison_unparenthesized_handler(int id))(double)", Signature("comparison_unparenthesized_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nComparisonBox<(1 > 2)> (&comparison_row())[2]", Signature("comparison_row"), StringComparison.Ordinal);
        Assert.EndsWith(
            "\nvoid configure(bool less = (comparison_low < comparison_high), bool greater = (comparison_low > comparison_high))",
            Signature("ComparisonHolder/configure"),
            StringComparison.Ordinal);
        Assert.EndsWith(
            "\nvoid comparison_take(ComparisonBox<(1 > 2)> (*callback)(int), int count = (comparison_low < comparison_high) ? 1 : 2)",
            Signature("comparison_take"),
            StringComparison.Ordinal);

        // Assert: specializations named as written
        var headings = factory.Writers.Values.Select(w => w.Operations.OfType<HeadingOperation>().FirstOrDefault()?.Text).ToList();
        Assert.Contains(@"ComparisonSelector\<ComparisonTypeBox\<int\[2 \> 1\]\>\>", headings);
        Assert.Contains(@"ComparisonSelector\<ComparisonBox\<bool{2 \> 1}\>\>", headings);
        Assert.Contains(@"ComparisonSelector\<ComparisonBox\<(1 \> 2)\>\>", headings);
        Assert.Contains(@"ComparisonSelector\<ComparisonNumberBox\<1 \<\< 2\>\>", headings);

        // Assert: the parameter table shows a declarator type as written, without links
        var cells = factory.Writers["fixtures/ComparisonBounds/take_less"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(@"ComparisonTypeBox\<int\[N \< 2 ? 1 : 2\]\> (\*)(int)", cells);
        Assert.DoesNotContain(cells, c => c.Contains("[ComparisonTypeBox]", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that single-file output shows declarations whose template arguments hold comparisons and shifts,
    ///     parenthesized or not or inside array bounds, as declared, with qualified names inside the declarators, and
    ///     specializations named as written.
    /// </summary>
    /// <remarks>Regression test: one depth counter for angle brackets and parentheses misplaced the names.</remarks>
    [Fact]
    public void CppGenerator_SingleFile_ComparisonTemplateArguments_ShownAsDeclared()
    {
        // Arrange
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations;
        var signatures = operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();

        // Assert: signatures
        Assert.Contains("// fixtures::ComparisonHolder::greater_row\nComparisonBox<(1 > 2)> greater_row[2];", signatures);
        Assert.Contains("// fixtures::ComparisonHolder::unparenthesized_row\nComparisonBox<1 < 2> unparenthesized_row[2];", signatures);
        Assert.Contains("// fixtures::ComparisonBounds::less_callback\nComparisonTypeBox<int[N < 2 ? 1 : 2]> (*less_callback)(int);", signatures);
        Assert.Contains(signatures, s => s.EndsWith("\ninline ComparisonBox<(1 > 2)> comparison_values[2];", StringComparison.Ordinal));
        Assert.Contains("ComparisonBox<1 < 2> (*fixtures::comparison_unparenthesized_handler(int id))(double)", signatures);
        Assert.Contains("ComparisonBox<(1 > 2)> (&fixtures::comparison_row())[2]", signatures);
        Assert.Contains(
            "void fixtures::comparison_take(ComparisonBox<(1 > 2)> (*callback)(int), int count = (comparison_low < comparison_high) ? 1 : 2)",
            signatures);
        Assert.Contains(signatures, s => s.EndsWith("\nComparisonBox<N < 2> (*less_handler(int id))(double)", StringComparison.Ordinal));
        Assert.Contains(signatures, s => s.EndsWith("ComparisonTypeBox<int[N > 1 ? 1 : 2]>::*greater_method())(int)", StringComparison.Ordinal));

        // Assert: headings
        Assert.Contains(@"ComparisonSelector\<ComparisonTypeBox\<int\[2 \> 1\]\>\>", headings);
        Assert.Contains(@"ComparisonSelector\<ComparisonBox\<bool{2 \> 1}\>\>", headings);
        Assert.Contains(@"ComparisonSelector\<ComparisonNumberBox\<1 \<\< 2\>\>", headings);
    }

    /// <summary>
    ///     Validates that the C++20 function pages show declarations whose class-type template arguments are string
    ///     literals holding a parenthesis, an escaped quote, or a comma, or whose argument is a UTF-8 character
    ///     literal, as declared, including default arguments that hold such specializations.
    /// </summary>
    /// <remarks>Regression test: a parenthesis inside a string literal was taken for a real one.</remarks>
    [Fact]
    public void CppGenerator_Generate_StringTemplateArguments_ShownAsDeclared()
    {
        // Arrange
        var factory = _fixture.Cpp20PublicFactory;

        // Assert
        Assert.EndsWith("\nTextBox<\"a)b\"> (*text_close_handler(int id))(double)", GetSignature(factory, "fixtures/text_close_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nTextBox<\"x\\\"(y\"> (*text_escaped_handler(int id))(double)", GetSignature(factory, "fixtures/text_escaped_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nTextBox<\",\"> (*text_comma_handler(int id))(double)", GetSignature(factory, "fixtures/text_comma_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nUtf8LiteralBox<u8'('> (*utf8_open_handler(int id))(double)", GetSignature(factory, "fixtures/utf8_open_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid text_take(TextBox<\"a)b\"> (*callback)(int))", GetSignature(factory, "fixtures/text_take"), StringComparison.Ordinal);
        Assert.EndsWith(
            "\nvoid text_defaults(TextBox<\"a)b\"> box = TextBox<\"a)b\">{}, TextBox<\",\"> comma = TextBox<\",\">{})",
            GetSignature(factory, "fixtures/text_defaults"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that member pages show cv, ref, and exception-specification qualifiers after the parameter list,
    ///     <c>static</c> and <c>virtual</c> first, and <c>override</c>, <c>final</c>, <c>= 0</c>, and <c>= delete</c>
    ///     after the declarator, as the members are declared.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FunctionQualifiersAndSpecifiers_ShownAsDeclared()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        Assert.EndsWith("\nvoid (*handler(int id) const noexcept)(int)", GetSignature(factory, "fixtures/DeclaratorReturnWidget/handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nvirtual void (*virtual_handler(int id) const)(int) = 0", GetSignature(factory, "fixtures/DeclaratorReturnWidget/virtual_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nvirtual int value() const", GetSignature(factory, "fixtures/DeclaratorReturnWidget/value"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid (*deleted_handler(int id))(int) = delete", GetSignature(factory, "fixtures/DeclaratorReturnWidget/deleted_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nauto trailing_handler(int id) const -> void (*)(int)", GetSignature(factory, "fixtures/DeclaratorReturnWidget/trailing_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nint (&row() &&)[3]", GetSignature(factory, "fixtures/DeclaratorReturnWidget/row"), StringComparison.Ordinal);
        Assert.EndsWith("\nstatic void (*static_handler(int id = 4))(int)", GetSignature(factory, "fixtures/DeclaratorReturnWidget/static_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid flush() noexcept(sizeof(int) == 4)", GetSignature(factory, "fixtures/DeclaratorReturnWidget/flush"), StringComparison.Ordinal);
        Assert.EndsWith("\nvoid (*virtual_handler(int id) const)(int) override", GetSignature(factory, "fixtures/DeclaratorReturnDerived/virtual_handler"), StringComparison.Ordinal);
        Assert.EndsWith("\nint value() const final", GetSignature(factory, "fixtures/DeclaratorReturnDerived/value"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a conversion function declared in a class is documented on the class's operators page with
    ///     a signature written without a return type, and is not listed as a method.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ConversionFunctions_DocumentedWithOperators()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        var operators = factory.Writers["fixtures/DeclaratorReturnWidget/operators"].Operations;
        Assert.Contains(operators.OfType<HeadingOperation>(), h => h.Text == "operator bool() const");
        Assert.Contains(operators.OfType<SignatureOperation>(), s => s.Code == "// fixtures::DeclaratorReturnWidget::operator bool\noperator bool() const noexcept");
        var methodCells = factory.Writers["fixtures/DeclaratorReturnWidget"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]);
        Assert.DoesNotContain(methodCells, cell => cell.Contains("operator bool", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the constructor and operators pages show <c>explicit</c> first in the signature of each
    ///     explicit constructor, constructor template, conversion function, conversion template, and inherited
    ///     constructor, and not on implicit ones.
    /// </summary>
    /// <remarks>Regression test: the explicit specifier was never shown.</remarks>
    [Fact]
    public void CppGenerator_Generate_ExplicitSpecifiers_ShownOnConstructorsAndConversions()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        List<string> Signatures(string page) => factory.Writers[page].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert: constructors
        var constructors = Signatures("fixtures/ExplicitWidget/ExplicitWidget");
        Assert.Contains(constructors, s => s.EndsWith("\nexplicit ExplicitWidget(int value)", StringComparison.Ordinal));
        Assert.Contains(constructors, s => s.EndsWith("\nexplicit ExplicitWidget(short s)", StringComparison.Ordinal));
        Assert.Contains(constructors, s => s.EndsWith("\ntemplate <typename T>\nexplicit ExplicitWidget(T *pointer)", StringComparison.Ordinal));
        Assert.Contains(constructors, s => s.EndsWith("\nExplicitWidget(double value)", StringComparison.Ordinal));

        // Assert: conversions
        var operators = Signatures("fixtures/ExplicitWidget/operators");
        Assert.Contains(operators, s => s.EndsWith("\n[[nodiscard]] explicit operator bool() const", StringComparison.Ordinal));
        Assert.Contains(operators, s => s.EndsWith("\nvirtual explicit operator long() const", StringComparison.Ordinal));
        Assert.Contains(operators, s => s.EndsWith("\ntemplate <typename T>\nexplicit operator T *() const", StringComparison.Ordinal));
        Assert.Contains(operators, s => s.EndsWith("\noperator int() const", StringComparison.Ordinal));

        // Assert: inherited constructors
        var inherited = Signatures("fixtures/ExplicitDerived/ExplicitDerived");
        Assert.Contains(inherited, s => s.EndsWith("\nexplicit ExplicitDerived(int value)", StringComparison.Ordinal));
        Assert.Contains(inherited, s => s.EndsWith("\nExplicitDerived(double value)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that single-file output shows <c>explicit</c> first in the signature of explicit constructors and
    ///     conversion functions, and not on implicit ones.
    /// </summary>
    /// <remarks>Regression test: the explicit specifier was never shown.</remarks>
    [Fact]
    public void CppGenerator_SingleFile_ExplicitSpecifiers_ShownOnConstructorsAndConversions()
    {
        // Arrange
        var signatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains("// fixtures::ExplicitWidget::ExplicitWidget\nexplicit ExplicitWidget(int value)", signatures);
        Assert.Contains("// fixtures::ExplicitWidget::ExplicitWidget\nExplicitWidget(double value)", signatures);
        Assert.Contains("// fixtures::ExplicitWidget::operator bool\n[[nodiscard]] explicit operator bool() const", signatures);
        Assert.Contains("// fixtures::ExplicitWidget::operator T *\ntemplate <typename T>\nexplicit operator T *() const", signatures);
        Assert.Contains("// fixtures::ExplicitDerived::ExplicitDerived\nexplicit ExplicitDerived(int value)", signatures);
    }

    /// <summary>
    ///     Validates that a C++20 conditional explicit specifier is shown with its condition as written, on a
    ///     constructor and on a conversion function.
    /// </summary>
    /// <remarks>Regression test: the explicit specifier was never shown.</remarks>
    [Fact]
    public void CppGenerator_Generate_ConditionalExplicit_ShownAsWritten()
    {
        // Arrange
        var factory = _fixture.Cpp20PublicFactory;
        List<string> Signatures(string page) => factory.Writers[page].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

        // Assert
        Assert.Contains(
            Signatures("fixtures/ConditionalBox/ConditionalBox"),
            s => s.Contains("\nexplicit(sizeof(T) > 4) ConditionalBox", StringComparison.Ordinal) && s.EndsWith("(T value)", StringComparison.Ordinal));
        Assert.Contains(
            Signatures("fixtures/ConditionalBox/operators"),
            s => s.EndsWith("\nexplicit(sizeof(T) == 4) operator bool() const", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the operators pages show conversion functions and conversion templates with their
    ///     conversion type as declared, in headings and signatures.
    /// </summary>
    /// <remarks>Regression test: they were shown with clang's canonical spelling, such as <c>operator type-parameter-0-0 *</c>.</remarks>
    [Fact]
    public void CppGenerator_Generate_ConversionTemplates_ShowDeclaredTypeNames()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        var widget = factory.Writers["fixtures/ConversionWidget/operators"].Operations;
        var box = factory.Writers["fixtures/ConversionBox/operators"].Operations;

        // Assert: headings
        Assert.Contains(widget.OfType<HeadingOperation>(), h => h.Text == @"operator T \*() const");
        Assert.Contains(widget.OfType<HeadingOperation>(), h => h.Text == "operator size_type() const");
        Assert.Contains(box.OfType<HeadingOperation>(), h => h.Text == @"operator U \*() const");
        Assert.Contains(box.OfType<HeadingOperation>(), h => h.Text == @"operator ConversionPair\<T, U\>() const");

        // Assert: signatures
        Assert.Contains(
            widget.OfType<SignatureOperation>(),
            s => s.Code == "// fixtures::ConversionWidget::operator T *\ntemplate <typename T>\noperator T *() const");
        Assert.Contains(
            box.OfType<SignatureOperation>(),
            s => s.Code.EndsWith("\noperator pointer() const", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that single-file output shows conversion templates with their conversion type as declared, in
    ///     headings and signatures.
    /// </summary>
    /// <remarks>Regression test: they were shown with clang's canonical spelling, such as <c>operator type-parameter-0-0 *</c>.</remarks>
    [Fact]
    public void CppGenerator_SingleFile_ConversionTemplates_ShowDeclaredTypeNames()
    {
        // Arrange
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations;

        // Assert
        Assert.Contains(operations.OfType<HeadingOperation>(), h => h.Text == @"operator T \*() const");
        Assert.Contains(operations.OfType<HeadingOperation>(), h => h.Text == @"operator ConversionPair\<T, U\>() const");
        Assert.Contains(
            operations.OfType<SignatureOperation>(),
            s => s.Code == "// fixtures::ConversionWidget::operator T *\ntemplate <typename T>\noperator T *() const");
    }

    /// <summary>
    ///     Validates that no heading, signature, paragraph, code block, link, or table cell of either output format
    ///     holds clang's canonical spelling of a template parameter (<c>type-parameter-D-I</c>).
    /// </summary>
    /// <remarks>Regression test: conversion functions of templates were named with the canonical spelling.</remarks>
    [Fact]
    public void CppGenerator_Generate_AllOutput_NoCanonicalTemplateParameterNames()
    {
        // Arrange
        static IEnumerable<string> Texts(MarkdownOperation operation) => operation switch
        {
            HeadingOperation heading => [heading.Text],
            SignatureOperation signature => [signature.Code],
            ParagraphOperation paragraph => [paragraph.Text],
            CodeBlockOperation codeBlock => [codeBlock.Code],
            LinkOperation link => [link.Text, link.RelativePath],
            TableOperation table => table.Headers.Concat(table.Rows.SelectMany(r => r)),
            _ => [],
        };
        var factories = new[] { _fixture.PublicFactory, _fixture.PublicSingleFileFactory, _fixture.Cpp20PublicFactory };

        // Act
        var leaks = factories
            .SelectMany(f => f.Writers)
            .SelectMany(w => w.Value.Operations.SelectMany(Texts).Select(text => (Page: w.Key, Text: text)))
            .Where(entry => entry.Page.Contains("type-parameter-", StringComparison.Ordinal) || entry.Text.Contains("type-parameter-", StringComparison.Ordinal))
            .Select(entry => $"{entry.Page}: {entry.Text}")
            .ToList();

        // Assert
        Assert.Empty(leaks);
    }

    /// <summary>
    ///     Validates that a function a module-cleanup macro declares twice (a prototype and the definition
    ///     head, as CppUnitTest.h's <c>TEST_MODULE_CLEANUP</c> does) is listed once on the namespace page and
    ///     gets one page with one <c>void</c> signature.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MacroModuleCleanup_DocumentedOnce()
    {
        // Arrange
        var factory = _fixture.MacroPublicFactory;

        // Assert: one row in the namespace tables
        var cells = factory.Writers["fixtures"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]);
        Assert.Single(cells, cell => cell.Contains("[ModuleCleanup]", StringComparison.Ordinal));

        // Assert: one page with one signature and no per-overload sections
        Assert.EndsWith("\nvoid ModuleCleanup()", GetSignature(factory, "fixtures/ModuleCleanup"), StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Writers["fixtures/ModuleCleanup"].Operations.OfType<HeadingOperation>(), h => h.Level == 2);
    }

    /// <summary>Validates that single-file output shows a function declared and then defined in one section.</summary>
    [Fact]
    public void CppGenerator_SingleFile_RedeclaredFunction_AppearsOnce()
    {
        // Arrange
        var headings = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<HeadingOperation>();

        // Assert
        Assert.Single(headings, h => h.Text == "redeclared_sum(int, int)");
    }

    /// <summary>
    ///     Validates that a variable declared <c>extern</c> and then defined <c>inline</c> in the header is shown
    ///     with the definition's qualifiers, not as defined elsewhere, in both output formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_ExternThenInlineVariable_ShowsDefinition()
    {
        // Arrange
        var singleFileSignatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code);

        // Assert
        Assert.EndsWith("\ninline int redeclared_counter;", GetSignature(_fixture.PublicFactory, "fixtures/redeclared_counter"), StringComparison.Ordinal);
        Assert.Contains(singleFileSignatures, s => s.EndsWith("\ninline int redeclared_counter;", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that member function templates and a constructor template are listed on the type page and
    ///     get pages with their template header and Template Parameters table, that a using-declaration brings a
    ///     base member template onto the derived page, and that a protected member template stays hidden at the
    ///     Public tier.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MemberFunctionTemplates_DocumentedOnTypePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the type page lists the template and the template's page shows its header and parameters
        var cells = factory.Writers["fixtures/TemplateMemberWidget"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0]).ToList();
        Assert.Contains("[as() const](TemplateMemberWidget/as.md)", cells);
        Assert.EndsWith("\ntemplate <typename T>\nT as() const", GetSignature(factory, "fixtures/TemplateMemberWidget/as"), StringComparison.Ordinal);
        Assert.Contains(
            factory.Writers["fixtures/TemplateMemberWidget/as"].Operations.OfType<TableOperation>(),
            t => t.Rows.Any(r => r[0] == "T" && r[1] == "The target type."));
        Assert.EndsWith(
            "\ntemplate <typename U>\nexplicit TemplateMemberWidget(U value)",
            GetSignature(factory, "fixtures/TemplateMemberWidget/TemplateMemberWidget"),
            StringComparison.Ordinal);
        Assert.True(factory.Writers.ContainsKey("fixtures/TemplateMemberDerived/as"), "Expected the as page on the derived type");
        Assert.False(factory.Writers.ContainsKey("fixtures/TemplateMemberWidget/protected_as"));
    }

    /// <summary>
    ///     Validates that single-file output shows a static member function template with its template header and a
    ///     Template Parameter table, with the placeholder for a parameter without <c>@tparam</c>.
    /// </summary>
    [Fact]
    public void CppGenerator_SingleFile_MemberFunctionTemplate_ShowsTemplateParameters()
    {
        // Arrange
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations;

        // Assert
        Assert.Contains(
            operations.OfType<SignatureOperation>(),
            s => s.Code == "// fixtures::TemplateMemberWidget::make\ntemplate <typename T, int N = 2>\nstatic T make(T seed)");
        Assert.Contains(
            operations.OfType<TableOperation>(),
            t => t.Headers[0] == "Template Parameter" &&
                 t.Rows.Any(r => r[0] == "T" && r[1] == "The value type.") &&
                 t.Rows.Any(r => r[0] == "N" && r[1] == "*No description provided.*"));
    }

    /// <summary>
    ///     Validates that unnamed records and an unnamed enum named by <c>typedef</c> get class and enum pages under
    ///     the typedef name, with field pages, that a class-scope one is a nested class of its host, and that a
    ///     pointer typedef declared with them stays an alias.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypedefNamedRecords_DocumentedAsClasses()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the class page lists the fields, each with its page
        Assert.Contains(factory.Writers["fixtures/point_t"].Operations.OfType<HeadingOperation>(), h => h.Text == "Fields");
        Assert.EndsWith("\nint x;", GetSignature(factory, "fixtures/point_t/x"), StringComparison.Ordinal);
        Assert.True(factory.Writers.ContainsKey("fixtures/number_t/f"), "Expected the union field page");
        Assert.True(factory.Writers.ContainsKey("fixtures/TypedefRecordHost/cell_t/a"), "Expected the nested record field page");

        // Assert: the enum page lists its values, and the pointer typedef is an alias
        Assert.Contains(factory.Writers["fixtures/power_mode_t"].Operations.OfType<TableOperation>(), t => t.Rows.Any(r => r[0] == "power_on"));
        Assert.EndsWith("\nusing multi_ptr_t = struct multi_t *", GetSignature(factory, "fixtures/multi_ptr_t"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that explicit and partial specializations of a member class template get nested class pages named
    ///     with their template arguments, show their template header, and are listed right after the primary.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MemberClassTemplateSpecializations_DocumentedAsNestedClasses()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: pages and template headers
        Assert.Contains("template <>", GetSignature(factory, "fixtures/SpecializationHost/inner{int}"), StringComparison.Ordinal);
        Assert.Contains("template <typename T>", GetSignature(factory, "fixtures/SpecializationHost/inner{T_}"), StringComparison.Ordinal);
        Assert.True(factory.Writers.ContainsKey("fixtures/SpecializationHost/inner{int}/number"), "Expected the specialization's field page");

        // Assert: the Nested Classes table lists the specializations right after the primary
        var cells = factory.Writers["fixtures/SpecializationHost"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0])
            .Where(cell => cell.StartsWith("[inner", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(["[inner](SpecializationHost/inner.md)", @"[inner\<T\*\>](SpecializationHost/inner{T_}.md)", @"[inner\<int\>](SpecializationHost/inner{int}.md)"], cells);
    }

    /// <summary>
    ///     Validates that explicit and partial variable template specializations get pages with their template header and
    ///     value, are listed right after the primary template, and that instantiations get no page.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_VariableTemplateSpecializations_DocumentedAfterPrimary()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: pages and declarations
        Assert.EndsWith("\ntemplate <>\nconstexpr int spec_size_v<int> = 4;", GetSignature(factory, "fixtures/spec_size_v{int}"), StringComparison.Ordinal);
        Assert.EndsWith("\ntemplate <typename T>\nconstexpr int spec_size_v<T*> = 8;", GetSignature(factory, "fixtures/spec_size_v{T_}"), StringComparison.Ordinal);
        Assert.False(factory.Writers.ContainsKey("fixtures/spec_size_v{long}"));
        Assert.False(factory.Writers.ContainsKey("fixtures/spec_size_v{char}"));

        // Assert: the Variables table lists the specializations right after the primary
        var cells = factory.Writers["fixtures"].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).Select(r => r[0])
            .Where(cell => cell.StartsWith("[spec_size_v", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(["[spec_size_v](fixtures/spec_size_v.md)", @"[spec_size_v\<T\*\>](fixtures/spec_size_v{T_}.md)", @"[spec_size_v\<int\>](fixtures/spec_size_v{int}.md)"], cells);
    }

    /// <summary>Validates that single-file output shows a variable template specialization with its template header.</summary>
    [Fact]
    public void CppGenerator_SingleFile_VariableTemplateSpecialization_AppearsInOutput()
    {
        // Arrange
        var signatures = _fixture.PublicSingleFileFactory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code);

        // Assert
        Assert.Contains("// fixtures::spec_size_v<int>\ntemplate <>\nconstexpr int spec_size_v<int> = 4;", signatures);
    }

    /// <summary>
    ///     Validates that using-declarations naming base types are listed in the Type Aliases table of the derived
    ///     type page and get alias pages that alias the name as written.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypeUsingDeclarations_ListedAsTypeAliases()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the Type Aliases table lists each type brought in from the base
        var operations = factory.Writers["fixtures/UsingTypeDerived"].Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(2, "Type Aliases"));
        Assert.True(headingIndex >= 0, "Expected a Type Aliases table");
        var table = Assert.IsType<TableOperation>(operations[headingIndex + 1]);
        Assert.Equal(4, table.Rows.Count);
        Assert.Contains(table.Rows, r => r[0].Contains("value_type", StringComparison.Ordinal) && r[^1] == "The value type, exposed from the base class.");

        // Assert: the alias page aliases the name as written
        Assert.EndsWith("\nusing value_type = UsingTypeBase::value_type", GetSignature(factory, "fixtures/UsingTypeDerived/value_type"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that inherited constructors are listed on the derived type page under the derived class name,
    ///     with the base constructor's parameters.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_InheritedConstructors_ListedOnDerivedTypePage()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert: the Constructors table lists the inherited constructors under the derived class name
        var operations = factory.Writers["fixtures/UsingTypeDerived"].Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(2, "Constructors"));
        Assert.True(headingIndex >= 0, "Expected a Constructors table");
        var cells = Assert.IsType<TableOperation>(operations[headingIndex + 1]).Rows.Select(r => r[0]).ToList();
        Assert.Contains(cells, c => c.Contains("UsingTypeDerived(int", StringComparison.Ordinal));
        Assert.Contains(cells, c => c.Contains("UsingTypeDerived(T", StringComparison.Ordinal));
        Assert.DoesNotContain(cells, c => c.Contains("UsingTypeBase", StringComparison.Ordinal));
    }

    /// <summary>Validates that dependent using-declarations are listed as written on the class template's type page.</summary>
    [Fact]
    public void CppGenerator_Generate_DependentUsingDeclarations_ShownAsWritten()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Assert
        var operations = factory.Writers["fixtures/DependentDerived"].Operations.ToList();
        var headingIndex = operations.IndexOf(new HeadingOperation(2, "Using Declarations"));
        Assert.True(headingIndex >= 0, "Expected a Using Declarations table");
        Assert.Equal(
            ["`using DependentBase<T>::run;`", "`using typename DependentBase<T>::value_type;`", "`using DependentBase<T>::DependentBase;`"],
            Assert.IsType<TableOperation>(operations[headingIndex + 1]).Rows.Select(r => r[0]));
    }

    /// <summary>Validates that single-file output lists dependent using-declarations as written.</summary>
    [Fact]
    public void CppGenerator_SingleFile_DependentUsingDeclarations_ShownAsWritten()
    {
        // Arrange
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations.ToList();

        // Assert: the DependentDerived section has a Using Declarations table listing the declarations as written
        var classIndex = operations.FindIndex(o => o is HeadingOperation { Text: "DependentDerived" });
        Assert.True(classIndex >= 0, "Expected the DependentDerived section");
        var headingIndex = operations.FindIndex(classIndex, o => o is HeadingOperation { Text: "Using Declarations" });
        Assert.True(headingIndex >= 0, "Expected a Using Declarations table");
        Assert.Contains(
            "`using DependentBase<T>::run;`",
            Assert.IsType<TableOperation>(operations[headingIndex + 1]).Rows.Select(r => r[0]));
    }

    /// <summary>Returns every paragraph text and table cell written to a page, in write order.</summary>
    /// <param name="factory">The factory holding the page.</param>
    /// <param name="page">The page key.</param>
    /// <returns>The texts.</returns>
    private static List<string> GetPageTexts(InMemoryMarkdownWriterFactory factory, string page)
    {
        Assert.True(factory.Writers.TryGetValue(page, out var writer), $"Expected page '{page}'");
        return writer.Operations.SelectMany(op => op switch
        {
            ParagraphOperation p => [p.Text],
            TableOperation t => t.Rows.SelectMany(r => r),
            _ => Enumerable.Empty<string>(),
        }).ToList();
    }

    /// <summary>
    ///     Validates that every supported Doxygen command and inline markup of the doc-tag fixture is rendered with
    ///     the same text on the gradual-disclosure page and in the single-file section of the function.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DocTags_GradualAndSingleFileRenderSameText()
    {
        // Arrange
        var expected = new[]
        {
            "Parses a value `x^2` and keeps the text after the formula.",
            "The detailed description starts here.\n\n- first item\n- second item\n\n" +
                "Text with `TT`, `CC`, [the docs](https://example.com/doc), `documented_tags`, and the widget (`DocTagWidget`).",
            "> **Warning:** Not thread-safe.",
            "> **Precondition:** The value is initialized.",
            "> **Postcondition:** The value is unchanged.",
            "> **Deprecated:** Use DocTagWidget instead.",
            "> **Since:** 2.0",
            "> **Performance:** Linear in the input size.",
            "The value to parse.",
            "Parsing failed.",
            "Parsing succeeded.",
            "When the value is out of range.",
            "When memory runs out.",
        };

        // Act
        var gradual = GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/documented_tags");
        var singleFile = GetPageTexts(_fixture.PublicSingleFileFactory, "api");

        // Assert
        foreach (var text in expected)
        {
            Assert.Contains(text, gradual);
            Assert.Contains(text, singleFile);
        }

        Assert.Contains("The parsed value.", gradual);
        Assert.Contains("**Returns:** The parsed value.", singleFile);
        Assert.Contains("- `DocTagWidget`\n- `documented_tags`", gradual);
        Assert.Contains("**See also:** `DocTagWidget`, `documented_tags`", singleFile);
    }

    /// <summary>Validates that the single-file section of a free function writes its <c>@return</c> text.</summary>
    [Fact]
    public void CppGenerator_Generate_FreeFunctionReturn_SingleFileWritesReturns()
    {
        // Act
        var singleFile = GetPageTexts(_fixture.PublicSingleFileFactory, "api");

        // Assert
        Assert.Contains("**Returns:** The ratio of the two values.", singleFile);
    }

    /// <summary>
    ///     Validates that a see-also list naming a template and operators (<c>std::map&lt;int, char&gt;</c>,
    ///     <c>operator&lt;&lt;</c>, <c>operator()</c>) is written as code spans, split only at the commas between the
    ///     names, on the gradual-disclosure page and in the single-file section.
    /// </summary>
    /// <remarks>
    ///     Regression test: clang splits the text at <c>&lt;</c>, so the list read <c>std::map &lt;int, char&gt;,
    ///     operator &lt; &lt;, operator()</c> and was written as prose.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_SeeAlsoTemplateAndOperatorNames_RenderedAsCodeSpans()
    {
        // Act
        var gradual = GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/free_ratio");
        var singleFile = GetPageTexts(_fixture.PublicSingleFileFactory, "api");

        // Assert
        Assert.Contains("- `std::map<int, char>`, `operator<<`, `operator()`", gradual);
        Assert.Contains("**See also:** `std::map<int, char>`, `operator<<`, `operator()`", singleFile);
    }

    /// <summary>
    ///     Returns the operations of the single-file section of a free function: from its heading up to the next heading
    ///     at the same or a higher level.
    /// </summary>
    /// <param name="functionName">The function name; the heading is the name followed by its parameter list.</param>
    /// <returns>The operations of the section, starting with its heading.</returns>
    private List<MarkdownOperation> GetSingleFileFunctionSection(string functionName)
    {
        var operations = _fixture.PublicSingleFileFactory.Writers["api"].Operations.ToList();
        var start = operations.FindIndex(op =>
            op is HeadingOperation h && h.Text.Replace("\\", string.Empty, StringComparison.Ordinal).StartsWith(functionName + "(", StringComparison.Ordinal));
        Assert.True(start >= 0, $"Expected the single-file section of '{functionName}'");
        var level = ((HeadingOperation)operations[start]).Level;
        var end = operations.FindIndex(start + 1, op => op is HeadingOperation h && h.Level <= level);
        return operations[start..(end < 0 ? operations.Count : end)];
    }

    /// <summary>Returns every paragraph text and table cell of a list of operations, in write order.</summary>
    /// <param name="operations">The operations.</param>
    /// <returns>The texts.</returns>
    private static List<string> GetTexts(IEnumerable<MarkdownOperation> operations) =>
        operations.SelectMany(op => op switch
        {
            ParagraphOperation p => [p.Text],
            TableOperation t => t.Rows.SelectMany(r => r),
            _ => Enumerable.Empty<string>(),
        }).ToList();

    /// <summary>
    ///     Validates that a declaration preceded only by plain comments (a separator banner around a section comment and
    ///     a TODO note) shows the missing-comment placeholder and none of the comment text, in both formats.
    /// </summary>
    /// <remarks>Regression test (#187): plain comments were published as the description.</remarks>
    [Fact]
    public void CppGenerator_Generate_PlainComments_WritePlaceholder()
    {
        // Act
        var gradual = GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/plain_commented");
        var singleFile = GetTexts(GetSingleFileFunctionSection("plain_commented"));

        // Assert
        Assert.Contains("*No description provided.*", gradual);
        Assert.Contains("*No description provided.*", singleFile);
        Assert.DoesNotContain(
            gradual.Concat(singleFile),
            t => t.Contains("TODO", StringComparison.Ordinal) || t.Contains("Section", StringComparison.Ordinal) ||
                 t.Contains("//", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the Markdown fenced and indented code blocks of a comment are written as code blocks, in
    ///     source order, with the prose around them as paragraphs without fences, in both formats.
    /// </summary>
    /// <remarks>Regression test (#187): the code blocks were flattened into one line of prose.</remarks>
    [Fact]
    public void CppGenerator_Generate_MarkdownCodeBlocks_RenderedAsCodeBlocks()
    {
        // Arrange
        string[] expected = ["cpp: int total = markdown_examples();", "cpp: #include <fixtures/DocTagFixtures.h>"];
        static List<string> Blocks(IEnumerable<MarkdownOperation> operations) =>
            operations.OfType<CodeBlockOperation>().Select(c => $"{c.Language}: {c.Code}").ToList();

        // Act
        var gradualOperations = _fixture.PublicFactory.Writers["fixtures.doc_tags/markdown_examples"].Operations;
        var singleFileOperations = GetSingleFileFunctionSection("markdown_examples");

        // Assert: both blocks are written, in source order
        Assert.Equal(expected, Blocks(gradualOperations));
        Assert.Equal(expected, Blocks(singleFileOperations));
        // Assert: the prose stays, without the fences
        foreach (var texts in new[] { GetTexts(gradualOperations), GetTexts(singleFileOperations) })
        {
            Assert.Contains("Call it like this:\n\nOr include the header first:", texts);
            Assert.DoesNotContain(texts, t => t.Contains("```", StringComparison.Ordinal) || t.Contains("#include", StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     Validates that C++ text in the form of a Markdown link (<c>operator[](3)</c>) is written as it reads, that a
    ///     link to a Doxygen <c>.html</c> page is written as its text, that the Doxygen <c>%</c> prefix is removed while
    ///     <c>50%</c> is kept, and that a see-also name with brackets is a code span, in both formats.
    /// </summary>
    /// <remarks>Regression test (#187): such text was written as broken links and with the <c>%</c> prefix.</remarks>
    [Fact]
    public void CppGenerator_Generate_CppProseAndPercentPrefix_RenderedLiterally()
    {
        // Arrange
        string[] expected = ["Equivalent to operator\\[](3).", "Read the guide first. The Matrix class is 50% faster."];

        // Act
        var gradual = GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/prose_literal");
        var singleFile = GetTexts(GetSingleFileFunctionSection("prose_literal"));

        // Assert
        Assert.All(expected, text => Assert.Contains(text, gradual));
        Assert.All(expected, text => Assert.Contains(text, singleFile));
        Assert.Contains("- `operator[](int)`", gradual);
        Assert.Contains("**See also:** `operator[](int)`", singleFile);
    }

    /// <summary>
    ///     Validates that the doc comment of a nested namespace definition (<c>namespace fixtures::doc_tags</c>) is
    ///     the description of that namespace in api.md and is written on its namespace page and in the single file,
    ///     while the outer namespace keeps no description.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NamespaceDoc_ShownInApiIndexAndNamespacePage()
    {
        // Arrange
        const string summary = "Declarations that show every supported Doxygen command.";

        // Act
        var rows = _fixture.PublicFactory.Writers["api"].Operations.OfType<TableOperation>().First().Rows;

        // Assert
        Assert.Contains(rows, r => r[0].StartsWith("[fixtures::doc_tags]", StringComparison.Ordinal) && r[2] == summary);
        Assert.Contains(rows, r => r[0].StartsWith("[fixtures]", StringComparison.Ordinal) && r[2] == "*No description provided.*");
        Assert.Contains(summary, GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags"));
        Assert.Contains(summary, GetPageTexts(_fixture.PublicSingleFileFactory, "api"));
    }

    /// <summary>
    ///     Validates that a using-declaration that names a method or field of a class template base
    ///     (<c>using DocTagBase&lt;DocTagDerived&gt;::impl;</c>) documents the member with the base member's comment.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_UsingDeclarationOfTemplateBase_TakesBaseMemberDoc()
    {
        // Act / Assert
        Assert.Contains("Implements the operation for the derived class.", GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/DocTagDerived/impl"));
        Assert.Contains("The shared count.", GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/DocTagDerived/count"));
    }

    /// <summary>
    ///     Validates that the doc comment of an anonymous union is shown with each of its fields in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_AnonymousUnionDoc_ShownWithEachField()
    {
        // Arrange
        const string section = "> **Anonymous union:** The value storage, one member at a time.";

        // Act / Assert
        Assert.Contains(section, GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/DocTagWidget/i"));
        Assert.Contains(section, GetPageTexts(_fixture.PublicFactory, "fixtures.doc_tags/DocTagWidget/f"));
        Assert.Equal(2, GetPageTexts(_fixture.PublicSingleFileFactory, "api").Count(t => t == section));
    }

    /// <summary>
    ///     Validates that no page of either output format holds the path of the fixture headers or a clang source
    ///     location, and that variables holding a lambda are declared <c>auto</c> with the lambda as written.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_LambdaVariable_NoHostPathInAnyPage()
    {
        // Arrange
        var includeDir = FixturePaths.GetFixtureIncludeDir().TrimEnd('/', '\\');
        var forwardIncludeDir = includeDir.Replace('\\', '/');

        // Act
        var texts = new[] { _fixture.PublicFactory, _fixture.PublicSingleFileFactory }
            .SelectMany(f => f.Writers.Values)
            .SelectMany(w => w.Operations)
            .SelectMany(op => op switch
            {
                HeadingOperation h => [h.Text],
                ParagraphOperation p => [p.Text],
                SignatureOperation sig => [sig.Code],
                TableOperation t => t.Rows.SelectMany(r => r),
                _ => Enumerable.Empty<string>(),
            })
            .ToList();

        // Assert
        Assert.DoesNotContain(texts, t => t.Contains(includeDir, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(texts, t => t.Contains(forwardIncludeDir, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(texts, t => t.Contains("lambda at", StringComparison.Ordinal));
        Assert.Contains("inline auto on_event = [](int x) { return x; };", GetSignature(_fixture.PublicFactory, "fixtures.spelling/on_event"), StringComparison.Ordinal);
        Assert.Contains("constexpr auto square = [](int x) { return x * x; };", GetSignature(_fixture.PublicFactory, "fixtures.spelling/square"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the member-pointer types of the type-spelling fixture are written relative to their
    ///     enclosing scope, also when written with a global qualifier (<c>::fixtures::spelling::Statics::*</c>), the
    ///     same with every clang version.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MemberPointerTypes_WrittenRelativeToScope()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Act / Assert
        Assert.EndsWith("\nint Statics::*self_member;", GetSignature(factory, "fixtures.spelling/Statics/self_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint Statics::*qualified_member;", GetSignature(factory, "fixtures.spelling/Statics/qualified_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint Statics::*rooted_member;", GetSignature(factory, "fixtures.spelling/Statics/rooted_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint Thing::*thing_member;", GetSignature(factory, "fixtures.spelling/Statics/thing_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint Inner::*inner_member;", GetSignature(factory, "fixtures.spelling/Statics/Inner/inner_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nT Box<T>::*box_member;", GetSignature(factory, "fixtures.spelling/Box/box_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint Versioned::*versioned_member;", GetSignature(factory, "fixtures.spelling.v1/Versioned/versioned_member"), StringComparison.Ordinal);
        Assert.EndsWith("\nint apply(int Statics::*member)", GetSignature(factory, "fixtures.spelling/apply"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the gradual pages of the type-spelling fixture link the class of each member-pointer type
    ///     (also one written with a global qualifier, inside a member-function pointer alias, and in a parameter) and
    ///     write no External Types section, and
    ///     that the single file writes the member-pointer type as escaped text.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_MemberPointerTypes_LinkClassWithoutExternalTypes()
    {
        // Arrange
        var factory = _fixture.PublicFactory;
        string[] pages =
        [
            "fixtures.spelling/Statics",
            "fixtures.spelling/Statics/Inner",
            "fixtures.spelling/Box",
            "fixtures.spelling/apply",
            "fixtures.spelling.v1/Versioned",
        ];

        // Act
        List<string[]> Rows(string page) =>
            factory.Writers[page].Operations.OfType<TableOperation>().SelectMany(t => t.Rows).ToList();
        var singleFileRows = _fixture.PublicSingleFileFactory.Writers["api"].Operations
            .OfType<TableOperation>()
            .SelectMany(t => t.Rows)
            .ToList();

        // Assert
        Assert.Contains(Rows("fixtures.spelling/Statics"), r => r[0].StartsWith("[self_member]", StringComparison.Ordinal) && r[1] == @"int [Statics](Statics.md)::\*");
        Assert.Contains(Rows("fixtures.spelling/Statics"), r => r[0].StartsWith("[rooted_member]", StringComparison.Ordinal) && r[1] == @"int [Statics](Statics.md)::\*");
        Assert.Contains(Rows("fixtures.spelling/Statics"), r => r[0].StartsWith("[thing_member]", StringComparison.Ordinal) && r[1] == @"int [Thing](Thing.md)::\*");
        Assert.Contains(Rows("fixtures.spelling/Statics"), r => r[0].StartsWith("[Method]", StringComparison.Ordinal) && r[1] == @"void ([Statics](Statics.md)::\*)() const");
        Assert.Contains(Rows("fixtures.spelling/Statics/Inner"), r => r[0].StartsWith("[inner_member]", StringComparison.Ordinal) && r[1] == @"int [Inner](Inner.md)::\*");
        Assert.Contains(Rows("fixtures.spelling/Box"), r => r[0].StartsWith("[box_member]", StringComparison.Ordinal) && r[1] == @"T [Box](Box.md)\<T\>::\*");
        Assert.Contains(Rows("fixtures.spelling/apply"), r => r[0] == "member" && r[1] == @"int [Statics](Statics.md)::\*");
        Assert.Contains(Rows("fixtures.spelling.v1/Versioned"), r => r[0].StartsWith("[versioned_member]", StringComparison.Ordinal) && r[1] == @"int [Versioned](Versioned.md)::\*");
        foreach (var page in pages)
        {
            Assert.DoesNotContain(factory.Writers[page].Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
        }

        Assert.Contains(singleFileRows, r => r[0] == "member" && r[1] == @"int Statics::\*");
    }

    /// <summary>
    ///     Validates that the global namespace and a namespace named <c>global</c> get separate pages and api.md rows,
    ///     with the global namespace's declarations unqualified.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NamespaceNamedGlobal_SeparateFromGlobalNamespace()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Act
        var rows = factory.Writers["api"].Operations.OfType<TableOperation>().First().Rows;

        // Assert
        Assert.Contains(rows, r => r[0] == "[(global namespace)](global-namespace.md)");
        Assert.Contains(rows, r => r[0] == "[global](global.md)");
        Assert.Equal("(global namespace)", factory.Writers["global-namespace"].Operations.OfType<HeadingOperation>().First().Text);
        Assert.Equal("global Namespace", factory.Writers["global"].Operations.OfType<HeadingOperation>().First().Text);
        Assert.StartsWith("// spelling_c_api\n", GetSignature(factory, "global-namespace/spelling_c_api"), StringComparison.Ordinal);
        Assert.StartsWith("// global::in_namespace_global\n", GetSignature(factory, "global/in_namespace_global"), StringComparison.Ordinal);
        Assert.Contains(
            factory.Writers.Values.SelectMany(w => w.Operations.OfType<SignatureOperation>()),
            s => s.Code.Contains("int spelling_c_api(int x)", StringComparison.Ordinal));
        Assert.DoesNotContain(
            factory.Writers.Values.SelectMany(w => w.Operations.OfType<SignatureOperation>()),
            s => s.Code.Contains("global::spelling", StringComparison.Ordinal) || s.Code.Contains("global::device_init", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that <c>void f(Widget* widget)</c> in the namespace named <c>global</c> links the parameter type
    ///     to <c>global::Widget</c>, the class C++ finds from that namespace, not to the global <c>Widget</c>, and
    ///     writes no External Types section.
    /// </summary>
    /// <remarks>
    ///     Regression test: clang writes the type unqualified (<c>Widget *</c>), and the global class, known by its
    ///     plain name, won over C++ name lookup, so the cell linked <c>../global-namespace/Widget.md</c>.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_NamespaceNamedGlobal_UnqualifiedTypeLinksEnclosingNamespaceType()
    {
        // Arrange
        var factory = _fixture.PublicFactory;

        // Act
        var parameterRows = factory.Writers["global/f"].Operations.OfType<TableOperation>().First().Rows;

        // Assert
        Assert.Contains(parameterRows, r => r[0] == "widget" && r[1] == @"[Widget](Widget.md) \*");
        Assert.DoesNotContain(factory.Writers["global/f"].Operations.OfType<HeadingOperation>(), h => h.Text == "External Types");
        Assert.True(factory.Writers.ContainsKey("global/Widget"), "Expected the page of global::Widget");
        Assert.True(factory.Writers.ContainsKey("global-namespace/Widget"), "Expected the page of the global Widget");
    }

    /// <summary>Returns the code of every signature block of the single-file output.</summary>
    /// <param name="factory">The single-file factory.</param>
    /// <returns>The signature code blocks of <c>api.md</c>, in order.</returns>
    private static List<string> GetSingleFileSignatures(InMemoryMarkdownWriterFactory factory) =>
        factory.Writers["api"].Operations.OfType<SignatureOperation>().Select(s => s.Code).ToList();

    /// <summary>
    ///     Validates that every class of the declaration fixture shows its declaration line, as declared (class key,
    ///     template header after the <c>#include</c>, <c>final</c>, and the bases as written), the same in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypeDeclarations_ShownInBothFormats()
    {
        // Arrange
        const string include = "#include \"fixtures/DeclarationFixtures.h\"\n";
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Point"] = "// fixtures::declarations::Point\n" + include + "struct Point",
            ["Value"] = "// fixtures::declarations::Value\n" + include + "union Value",
            ["Array"] = "// fixtures::declarations::Array<T, N>\n" + include + "template <typename T, std::size_t N = 4>\nclass Array",
            ["Derived"] = "// fixtures::declarations::Derived\n" + include + "class Derived final : public Widget",
            ["Crtp"] = "// fixtures::declarations::Crtp\n" + include + "struct Crtp : Base<Crtp>",
            ["Mixed"] = "// fixtures::declarations::Mixed\n" + include + "struct Mixed : private Point, protected virtual Widget",
            ["Pack"] = "// fixtures::declarations::Pack<Bs...>\n" + include + "template <typename... Bs>\nstruct Pack : Bs...",
        };

        // Act
        var singleFile = GetSingleFileSignatures(_fixture.PublicSingleFileFactory);

        // Assert
        foreach (var (type, signature) in expected)
        {
            Assert.Equal(signature, GetSignature(_fixture.PublicFactory, $"fixtures.declarations/{type}"));
            Assert.Contains(signature, singleFile);
        }
    }

    /// <summary>
    ///     Validates that a typedef-named record and enumeration show the typedef form as their declaration line in
    ///     both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_TypedefNamedTags_ShowTypedefDeclaration()
    {
        // Act
        var singleFile = GetSingleFileSignatures(_fixture.PublicSingleFileFactory);

        // Assert
        Assert.EndsWith("\ntypedef struct { ... } point_t;", GetSignature(_fixture.PublicFactory, "fixtures/point_t"), StringComparison.Ordinal);
        Assert.EndsWith("\ntypedef enum { ... } power_mode_t;", GetSignature(_fixture.PublicFactory, "fixtures/power_mode_t"), StringComparison.Ordinal);
        Assert.Contains(singleFile, s => s.EndsWith("\ntypedef union { ... } number_t;", StringComparison.Ordinal));
        Assert.Contains(singleFile, s => s.EndsWith("\ntypedef enum { ... } power_mode_t;", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that every enumeration of the declaration fixture shows its declaration line (scoped keyword and
    ///     underlying type as written) and each enumerator with its initializer as written, the same in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_EnumDeclarationsAndValues_ShownInBothFormats()
    {
        // Arrange
        const string include = "#include \"fixtures/DeclarationFixtures.h\"\n";
        var expected = new Dictionary<string, (string Signature, string[] Values)>(StringComparer.Ordinal)
        {
            ["Mode"] = ("// fixtures::declarations::Mode\n" + include + "enum class Mode : unsigned char", ["Off", "On = 0x10"]),
            ["Flags"] = ("// fixtures::declarations::Flags\n" + include + "enum Flags : unsigned", [@"F1 = 1u \<\< 0", @"F2 = 1u \<\< 1"]),
            ["Color"] = ("// fixtures::declarations::Color\n" + include + "enum Color", ["Red = 1", "Green"]),
            ["Level"] = ("// fixtures::declarations::Level\n" + include + "enum struct Level : short", ["Low = -1"]),
            ["Phase"] = ("// fixtures::declarations::Phase\n" + include + "enum class Phase", ["Start"]),
            ["Widget/Kind"] = ("// fixtures::declarations::Widget::Kind\n" + include + "enum class Kind : char", ["First = 'a'", "Second"]),
        };

        // Act
        var singleFile = _fixture.PublicSingleFileFactory.Writers["api"].Operations;
        var singleFileSignatures = GetSingleFileSignatures(_fixture.PublicSingleFileFactory);
        var singleFileTables = singleFile.OfType<TableOperation>().Select(t => t.Rows.Select(r => r[0]).ToList()).ToList();

        // Assert
        foreach (var (page, (signature, values)) in expected)
        {
            var writer = _fixture.PublicFactory.Writers[$"fixtures.declarations/{page}"];
            Assert.Equal(signature, Assert.Single(writer.Operations.OfType<SignatureOperation>()).Code);
            Assert.Equal(values, writer.Operations.OfType<TableOperation>().Single().Rows.Select(r => r[0]));
            Assert.Contains(signature, singleFileSignatures);
            Assert.Contains(singleFileTables, rows => rows.SequenceEqual(values));
        }
    }

    /// <summary>
    ///     Validates that the single file qualifies nested types, and their members, with their enclosing classes, as
    ///     the gradual pages do.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_NestedTypeNames_QualifiedInSingleFile()
    {
        // Arrange
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Widget/Inner"] = "// fixtures::declarations::Widget::Inner\n",
            ["Outer/In{int}"] = "// fixtures::declarations::Outer::In<int>\n",
            ["Array/Node"] = "// fixtures::declarations::Array::Node<K>\n",
        };

        // Act
        var singleFile = GetSingleFileSignatures(_fixture.PublicSingleFileFactory);

        // Assert
        foreach (var (page, comment) in expected)
        {
            Assert.StartsWith(comment, GetSignature(_fixture.PublicFactory, $"fixtures.declarations/{page}"), StringComparison.Ordinal);
            Assert.Contains(singleFile, s => s.StartsWith(comment, StringComparison.Ordinal));
        }

        Assert.Contains(singleFile, s => s.StartsWith("// fixtures::declarations::Widget::Inner::z\n", StringComparison.Ordinal));
        Assert.DoesNotContain(singleFile, s => s.StartsWith("// fixtures::declarations::Inner", StringComparison.Ordinal));
        Assert.DoesNotContain(singleFile, s => s.StartsWith("// fixtures::declarations::In<int>", StringComparison.Ordinal));
    }

    /// <summary>Validates that an inline namespace is marked as inline under its heading in both formats.</summary>
    [Fact]
    public void CppGenerator_Generate_InlineNamespace_MarkedInline()
    {
        // Arrange
        const string note = "Inline namespace: its declarations are also members of `fixtures::declarations`.";
        var singleFile = _fixture.PublicSingleFileFactory.Writers["api"].Operations.ToList();

        // Act
        var heading = singleFile.FindIndex(op => op is HeadingOperation { Text: "fixtures::declarations::v1" });

        // Assert
        Assert.Equal(note, _fixture.PublicFactory.Writers["fixtures.declarations.v1"].Operations.OfType<ParagraphOperation>().First().Text);
        Assert.True(heading >= 0, "Expected the heading of the inline namespace");
        Assert.Equal(note, Assert.IsType<ParagraphOperation>(singleFile[heading + 1]).Text);
        Assert.DoesNotContain(_fixture.PublicFactory.Writers["fixtures.declarations"].Operations.OfType<ParagraphOperation>(), p => p.Text.StartsWith("Inline namespace", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Asserts that a declaration ends a signature block of a gradual page and of the single file.
    /// </summary>
    /// <param name="gradual">The gradual-disclosure factory.</param>
    /// <param name="page">The page key of the gradual page.</param>
    /// <param name="singleFile">The single-file factory.</param>
    /// <param name="declaration">The declaration the gradual signature block ends with (after the comment and include lines).</param>
    /// <param name="singleFileDeclaration">
    ///     The declaration in the single file, where free functions are namespace-qualified, or <see langword="null"/> when
    ///     it is the same as <paramref name="declaration"/>.
    /// </param>
    private static void AssertDeclarationInBothFormats(
        InMemoryMarkdownWriterFactory gradual,
        string page,
        InMemoryMarkdownWriterFactory singleFile,
        string declaration,
        string? singleFileDeclaration = null)
    {
        Assert.True(gradual.Writers.TryGetValue(page, out var writer), $"Expected page '{page}'");
        Assert.Contains(writer.Operations.OfType<SignatureOperation>(), s => s.Code.EndsWith("\n" + declaration, StringComparison.Ordinal));
        var expected = singleFileDeclaration ?? declaration;
        Assert.Contains(GetSingleFileSignatures(singleFile), s => s == expected || s.EndsWith("\n" + expected, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the requires-clauses of function, class, alias, and variable templates are shown on the
    ///     template header line, and trailing requires-clauses after the declarator, as written, in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_RequiresClauses_ShownAsWritten()
    {
        // Arrange
        var gradual = _fixture.Cpp20PublicFactory;
        var single = _fixture.Cpp20SingleFileFactory;
        const string Ns = "fixtures::declarations::";

        // Act / Assert: leading requires-clauses
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/copy", single, "template <typename T> requires Sized<T>\nT copy(const T &v)", $"template <typename T> requires Sized<T>\nT {Ns}copy(const T &v)");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/same_size", single, "template <typename T, typename U> requires Sized<T> && Sized<U>\nbool same_size(const T &a, const U &b)", $"template <typename T, typename U> requires Sized<T> && Sized<U>\nbool {Ns}same_size(const T &a, const U &b)");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Box", single, "template <typename T> requires Sized<T>\nstruct Box");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/BoxOf", single, "template <typename T> requires Sized<T>\nusing BoxOf = Box<T>", "template <typename T> requires Sized<T>\nusing BoxOf = Box<T>;");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/is_boxable", single, "template <typename T> requires Sized<T>\nconstexpr bool is_boxable = true;");

        // Act / Assert: trailing requires-clauses
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/sink", single, "template <typename T>\nvoid sink(T value) requires (sizeof(T) > 1)", $"template <typename T>\nvoid {Ns}sink(T value) requires (sizeof(T) > 1)");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Box/put", single, "template <typename U>\nvoid put(U value) requires (sizeof(U) > 1)");
    }

    /// <summary>
    ///     Validates that an abbreviated function template shows no invented template header and no Template
    ///     Parameters row for its <c>auto</c> parameters, while a written template parameter still shows, in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_AbbreviatedFunctionTemplate_NoInventedTemplateHeader()
    {
        // Arrange
        var gradual = _fixture.Cpp20PublicFactory;
        var single = _fixture.Cpp20SingleFileFactory;

        // Act
        var abbreviatedPage = gradual.Writers["fixtures.declarations/abbreviated"].Operations;
        var mixedRows = gradual.Writers["fixtures.declarations/mixed"].Operations.OfType<TableOperation>().First().Rows;

        // Assert: no template header and no Template Parameters section for the invented parameters
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/abbreviated", single, "#include \"fixtures/DeclarationCpp20Fixtures.h\"\ninline void abbreviated(Sized auto x)", "inline void fixtures::declarations::abbreviated(Sized auto x)");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Box/take", single, "void take(Sized auto value)");
        Assert.DoesNotContain(abbreviatedPage.OfType<HeadingOperation>(), h => h.Text == "Template Parameters");
        Assert.DoesNotContain(GetSingleFileSignatures(single), s => s.Contains("<auto", StringComparison.Ordinal));

        // Assert: the written template parameter of a mixed function stays, alone
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/mixed", single, "template <typename T>\nvoid mixed(T first, Sized auto second)", "template <typename T>\nvoid fixtures::declarations::mixed(T first, Sized auto second)");
        Assert.Equal("T", Assert.Single(mixedRows)[0]);
    }

    /// <summary>
    ///     Validates that an explicit specialization of a function template shows <c>template &lt;&gt;</c>, its
    ///     specifiers, and its template arguments after the name, in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FunctionTemplateSpecialization_ShowsTemplateArguments()
    {
        // Act / Assert
        AssertDeclarationInBothFormats(
            _fixture.PublicFactory,
            "fixtures.declarations/max_of",
            _fixture.PublicSingleFileFactory,
            "template <>\nconstexpr const int & max_of<int>(const int &a, const int &b) noexcept",
            "template <>\nconstexpr const int & fixtures::declarations::max_of<int>(const int &a, const int &b) noexcept");
        AssertDeclarationInBothFormats(
            _fixture.PublicFactory,
            "fixtures.declarations/max_of",
            _fixture.PublicSingleFileFactory,
            "template <typename T>\nconstexpr const T & max_of(const T &a, const T &b) noexcept",
            "template <typename T>\nconstexpr const T & fixtures::declarations::max_of(const T &a, const T &b) noexcept");
    }

    /// <summary>Validates that explicitly defaulted functions show <c>= default</c> in both formats, as deleted ones show <c>= delete</c>.</summary>
    [Fact]
    public void CppGenerator_Generate_DefaultedFunctions_ShowEqualsDefault()
    {
        // Arrange
        const string Defaults = "fixtures.declarations/Defaults";

        // Act / Assert
        AssertDeclarationInBothFormats(_fixture.PublicFactory, $"{Defaults}/Defaults", _fixture.PublicSingleFileFactory, "Defaults() = default");
        AssertDeclarationInBothFormats(_fixture.PublicFactory, $"{Defaults}/Defaults", _fixture.PublicSingleFileFactory, "Defaults(Defaults &&) noexcept = default");
        AssertDeclarationInBothFormats(_fixture.PublicFactory, $"{Defaults}/operators", _fixture.PublicSingleFileFactory, "Defaults & operator=(const Defaults &) = delete");
        AssertDeclarationInBothFormats(_fixture.Cpp20PublicFactory, "fixtures.declarations/Ordered/operators", _fixture.Cpp20SingleFileFactory, "bool operator==(const Ordered &) const = default");
    }

    /// <summary>
    ///     Validates that placeholder return types (<c>auto</c>, <c>decltype(auto)</c>, <c>const auto &amp;</c>, and a
    ///     defaulted <c>auto operator&lt;=&gt;</c>) are shown as declared, not as deduced, in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DeducedReturnTypes_ShownAsDeclared()
    {
        // Arrange
        var gradual = _fixture.PublicFactory;
        var single = _fixture.PublicSingleFileFactory;

        // Act / Assert
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Defaults/deduced", single, "auto deduced() const");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Defaults/forward", single, "decltype(auto) forward(int &x) const");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Defaults/first", single, "const auto & first(const int &x) const");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/deduced", single, "inline auto deduced()", "inline auto fixtures::declarations::deduced()");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/forward_ref", single, "inline decltype(auto) forward_ref(int &x)", "inline decltype(auto) fixtures::declarations::forward_ref(int &x)");
        AssertDeclarationInBothFormats(_fixture.Cpp20PublicFactory, "fixtures.declarations/Ordered/operators", _fixture.Cpp20SingleFileFactory, "auto operator<=>(const Ordered &) const = default");
    }

    /// <summary>
    ///     Validates that the <c>inline</c>, <c>constexpr</c>, and <c>consteval</c> specifiers of functions are shown
    ///     as declared in both formats, and not where they are only implied.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_FunctionSpecifiers_ShownAsDeclared()
    {
        // Arrange
        var gradual = _fixture.PublicFactory;
        var single = _fixture.PublicSingleFileFactory;

        // Act / Assert
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Defaults/twice", single, "static constexpr int twice(int v)");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Defaults/count", single, "inline int count() const");
        AssertDeclarationInBothFormats(_fixture.Cpp20PublicFactory, "fixtures.declarations/answer", _fixture.Cpp20SingleFileFactory, "consteval int answer()", "consteval int fixtures::declarations::answer()");
        Assert.DoesNotContain(GetSingleFileSignatures(single), s => s.Contains("constexpr Defaults(", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that a C++23 explicit object parameter (deducing <c>this</c>) is shown with <c>this</c> in the
    ///     signatures and headings of both formats.
    /// </summary>
    /// <remarks>
    ///     Explicit object parameters need clang 18 or later; the test is skipped when the installed clang (such as an
    ///     older Apple clang) rejects the header.
    /// </remarks>
    [Fact]
    public void CppGenerator_Generate_ExplicitObjectParameters_ShownInBothFormats()
    {
        // Arrange: a C++23 header of its own, since the shared fixture roots are parsed as C++17 and C++20
        var includeDir = Path.Join(Path.GetTempPath(), "ApiMarkCppDeducingThis_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(includeDir);
        try
        {
            File.WriteAllText(
                Path.Join(includeDir, "deducing.h"),
                """
                #pragma once
                namespace deducing {
                /// @brief A widget whose members deduce this.
                struct Widget {
                    /// @brief Returns the object.
                    /// @tparam Self The object type.
                    /// @param self The object.
                    /// @return The object.
                    template <typename Self>
                    auto &&get(this Self &&self) { return self; }
                    /// @brief Returns one.
                    /// @param w The object.
                    /// @return One.
                    int val(this Widget w) { return 1; }
                };
                }
                """);
            var options = new CppGeneratorOptions { LibraryName = "Deducing", PublicIncludeRoots = [includeDir], CppStandard = "c++2b" };
            IApiEmitter? parsed = null;
            try
            {
                parsed = new CppGenerator(options).Parse(new InMemoryContext());
            }
            catch (InvalidOperationException)
            {
                // clang rejected the standard or the header; skipped below
            }

            if (parsed == null)
            {
                Assert.Skip("The installed clang does not support explicit object parameters.");
            }

            var gradual = new InMemoryMarkdownWriterFactory();
            var single = new InMemoryMarkdownWriterFactory();

            // Act
            parsed.Emit(gradual, new EmitConfig(), new InMemoryContext());
            parsed.Emit(single, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

            // Assert
            AssertDeclarationInBothFormats(gradual, "deducing/Widget/get", single, "template <typename Self>\nauto && get(this Self &&self)");
            AssertDeclarationInBothFormats(gradual, "deducing/Widget/val", single, "int val(this Widget w)");
            Assert.Contains(single.Writers["api"].Operations.OfType<HeadingOperation>(), h => h.Text == @"val(this Widget)");
        }
        finally
        {
            Directory.Delete(includeDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that data members, namespace-scope variables, and a <c>static</c> free function show their
    ///     specifiers and bit widths as declared, and a member with a placeholder type its initializer, in both formats.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DeclarationSpecifiers_ShownAsDeclared()
    {
        // Arrange
        var gradual = _fixture.PublicFactory;
        var single = _fixture.PublicSingleFileFactory;
        const string Specifiers = "fixtures.declarations/Specifiers";

        // Act / Assert: data members
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/label", single, "static inline int label;");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/max_value", single, "static constexpr int max_value = 100;");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/computed", single, "static constexpr int computed;");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/cache", single, "mutable int cache;");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/flags", single, "unsigned int flags : 2 + 1;");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/per_thread", single, "static thread_local int per_thread;");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/Constant/value", single, "static constexpr auto value = V;");

        // Act / Assert: namespace scope
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/g_per_thread", single, "thread_local inline int g_per_thread;");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/internal_answer", single, "static inline int internal_answer()", "static inline int fixtures::declarations::internal_answer()");
        AssertDeclarationInBothFormats(_fixture.Cpp20PublicFactory, "fixtures.declarations/counter", _fixture.Cpp20SingleFileFactory, "constinit int counter = 0;");
        AssertDeclarationInBothFormats(_fixture.Cpp20PublicFactory, "fixtures.declarations/Initialized/count", _fixture.Cpp20SingleFileFactory, "static inline constinit int count = 7;");
    }

    /// <summary>
    ///     Validates that the standard attributes of functions, data members, variables, and classes are shown in their
    ///     signatures in both formats, a GNU spelling as the standard attribute it stands for, and that a deprecated
    ///     declaration gets a deprecation note with the attribute's message.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_Attributes_ShownWithDeprecationNote()
    {
        // Arrange
        var gradual = _fixture.PublicFactory;
        var single = _fixture.PublicSingleFileFactory;
        const string Specifiers = "fixtures.declarations/Specifiers";

        // Act / Assert: attributes in both formats
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/value", single, "[[nodiscard]] int value() const noexcept");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/checked", single, "[[nodiscard(\"the value is the point\")]] int checked() const");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/fail", single, "[[noreturn]] void fail()");
        AssertDeclarationInBothFormats(gradual, $"{Specifiers}/spare", single, "[[maybe_unused]] int spare;");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/g_spare", single, "[[maybe_unused]] inline int g_spare;");
        AssertDeclarationInBothFormats(gradual, "fixtures.declarations/gnu_answer", single, "[[nodiscard]] int gnu_answer()", "[[nodiscard]] int fixtures::declarations::gnu_answer()");
        AssertDeclarationInBothFormats(_fixture.Cpp20PublicFactory, "fixtures.declarations/reasoned", _fixture.Cpp20SingleFileFactory, "[[nodiscard(\"the answer matters\")]] int reasoned()", "[[nodiscard(\"the answer matters\")]] int fixtures::declarations::reasoned()");

        // Act / Assert: deprecated declarations, with their notes
        var deprecated = _fixture.WithDeprecatedFactory;
        Assert.EndsWith("\n[[deprecated(\"use value\")]] int legacy() const", GetSignature(deprecated, $"{Specifiers}/legacy"), StringComparison.Ordinal);
        Assert.Contains("> **Deprecated:** use value", GetPageTexts(deprecated, $"{Specifiers}/legacy"));
        Assert.Contains("> **Deprecated**", GetPageTexts(deprecated, $"{Specifiers}/oldest"));
        Assert.EndsWith("\nstruct [[deprecated(\"use Specifiers\")]] Retired", GetSignature(deprecated, "fixtures.declarations/Retired"), StringComparison.Ordinal);
        Assert.Contains("> **Deprecated:** use Specifiers", GetPageTexts(deprecated, "fixtures.declarations/Retired"));
        Assert.EndsWith("\ntypedef struct [[deprecated(\"use Point\")]] { ... } old_point_t;", GetSignature(deprecated, "fixtures.declarations/old_point_t"), StringComparison.Ordinal);
        Assert.False(_fixture.PublicFactory.Writers.ContainsKey($"{Specifiers}/legacy"));
    }

    /// <summary>
    ///     Validates that doc-comment prose escapes only what HTML would misread in both formats (<c>\&lt;T\&gt;</c>),
    ///     that Markdown emphasis (<c>*many*</c>) and a backtick code span pass through, and that a leading <c>#</c> and
    ///     a raw HTML heading tag do not make a heading.
    /// </summary>
    [Fact]
    public void CppGenerator_Generate_DocText_EscapedInBothFormats()
    {
        // Arrange
        string[] expected =
        [
            "Copies values; a angle \\<T\\> and a \\< b && c \\> d.",
            "Use `std::vector<int> &v` for *many* values.\n\n\\# Not a heading\n\n\\<h2\\>Raw\\</h2\\> heading tag.\n\nOr in Python:",
        ];

        // Act
        var gradual = GetPageTexts(_fixture.PublicFactory, "fixtures.declarations/copy_values");
        var single = GetPageTexts(_fixture.PublicSingleFileFactory, "api");

        // Assert
        Assert.All(expected, text => Assert.Contains(text, gradual));
        Assert.All(expected, text => Assert.Contains(text, single));
        Assert.DoesNotContain(_fixture.PublicFactory.Writers["fixtures.declarations/copy_values"].Operations.OfType<HeadingOperation>(), h => h.Text.Contains("heading", StringComparison.Ordinal));
    }

    /// <summary>Validates that every <c>@code</c> block of a comment is shown, in source order, in both formats.</summary>
    [Fact]
    public void CppGenerator_Generate_SeveralCodeBlocks_AllShown()
    {
        // Arrange
        string[] expected = ["cpp: copy_values(a, b, c);", "py: copy_values(a, b, c)"];

        // Act
        static List<string> Blocks(IEnumerable<MarkdownOperation> operations) =>
            operations.OfType<CodeBlockOperation>().Select(c => $"{c.Language}: {c.Code}").ToList();
        var gradual = Blocks(_fixture.PublicFactory.Writers["fixtures.declarations/copy_values"].Operations);
        var single = Blocks(_fixture.PublicSingleFileFactory.Writers["api"].Operations);

        // Assert
        Assert.Equal(expected, gradual);
        Assert.Equal(expected, single.Where(block => block.Contains("copy_values", StringComparison.Ordinal)));
    }

    /// <summary>Validates that <c>@param[in]</c>, <c>@param[out]</c>, and <c>@param[in,out]</c> fill a Direction column in both formats.</summary>
    [Fact]
    public void CppGenerator_Generate_ParameterDirections_Shown()
    {
        // Arrange
        string[] expectedDirections = ["in", "out", "in, out"];

        // Act
        static TableOperation ParameterTable(IEnumerable<MarkdownOperation> operations) =>
            operations.OfType<TableOperation>().First(t => t.Rows.Any(r => r[0] == "source"));
        var gradual = ParameterTable(_fixture.PublicFactory.Writers["fixtures.declarations/copy_values"].Operations);
        var single = ParameterTable(_fixture.PublicSingleFileFactory.Writers["api"].Operations);

        // Assert
        Assert.Equal(["Parameter", "Type", "Direction", "Description"], gradual.Headers);
        Assert.Equal(expectedDirections, gradual.Rows.Select(r => r[2]));
        Assert.Equal(gradual.Headers, single.Headers);
        Assert.Equal(expectedDirections, single.Rows.Select(r => r[2]));
    }

    /// <summary>Validates that a <c>\link</c> command is shown as its text with the target as code, in both formats.</summary>
    [Fact]
    public void CppGenerator_Generate_LinkCommand_Shown()
    {
        // Arrange
        const string summary = "Draws with the specifiers (`Specifiers`).";

        // Act / Assert
        Assert.Contains(summary, GetPageTexts(_fixture.PublicFactory, "fixtures.declarations/draw"));
        Assert.Contains(summary, GetPageTexts(_fixture.PublicSingleFileFactory, "api"));
    }

    /// <summary>Validates that floating-point and hexadecimal literals are shown as written in both formats.</summary>
    [Fact]
    public void CppGenerator_Generate_LiteralValues_ShownAsWritten()
    {
        // Act / Assert
        AssertDeclarationInBothFormats(_fixture.PublicFactory, "fixtures.declarations/Specifiers/pi", _fixture.PublicSingleFileFactory, "static constexpr double pi = 3.14159;");
        AssertDeclarationInBothFormats(_fixture.PublicFactory, "fixtures.declarations/Specifiers/mask", _fixture.PublicSingleFileFactory, "static constexpr unsigned int mask = 0x10;");
        AssertDeclarationInBothFormats(_fixture.PublicFactory, "fixtures.declarations/e", _fixture.PublicSingleFileFactory, "inline constexpr double e = 2.71828;");
    }
}
