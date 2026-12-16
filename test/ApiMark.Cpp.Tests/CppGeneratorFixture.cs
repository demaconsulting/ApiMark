using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Cpp;

namespace ApiMark.Cpp.Tests;

/// <summary>
///     xUnit class fixture that runs <see cref="CppGenerator.Parse"/> and
///     <see cref="IApiEmitter.Emit(ApiMark.Core.IMarkdownWriterFactory, EmitConfig, ApiMark.Core.IContext)"/>
///     exactly once per
///     option combination per test run, caching the resulting
///     <see cref="InMemoryMarkdownWriterFactory"/> instances for every test in
///     <see cref="CppGeneratorTests"/> to read.
/// </summary>
/// <remarks>
///     Without this fixture each test would invoke clang independently, making the suite
///     proportionally slower as new tests are added.  Sharing a single fixture instance
///     caps generator runs at nine regardless of test count, while keeping each test
///     focused on a single assertion over pre-built output.
///     The nine option combinations covered are:
///     <list type="bullet">
///       <item><see cref="PublicFactory"/> — <see cref="ApiVisibility.Public"/>, <c>IncludeDeprecated = false</c></item>
///       <item><see cref="WithDeprecatedFactory"/> — <see cref="ApiVisibility.Public"/>, <c>IncludeDeprecated = true</c></item>
///       <item><see cref="PublicAndProtectedFactory"/> — <see cref="ApiVisibility.PublicAndProtected"/>, <c>IncludeDeprecated = false</c></item>
///       <item><see cref="AllFactory"/> — <see cref="ApiVisibility.All"/>, <c>IncludeDeprecated = false</c></item>
///       <item><see cref="PublicSingleFileFactory"/> — <see cref="ApiVisibility.Public"/>, single-file output format</item>
///       <item><see cref="Cpp20PublicFactory"/> — the C++20 fixture root parsed with <c>c++20</c>, <see cref="ApiVisibility.Public"/></item>
///       <item><see cref="Cpp20SingleFileFactory"/> — the C++20 fixture root parsed with <c>c++20</c>, single-file output format</item>
///       <item><see cref="Cpp20WithDeprecatedFactory"/> — the C++20 fixture root parsed with <c>c++20</c>, <c>IncludeDeprecated = true</c></item>
///       <item><see cref="MacroPublicFactory"/> — the macro fixture root, with the test-framework folder as a system include path, <see cref="ApiVisibility.Public"/></item>
///     </list>
///     All factories are immutable after construction; tests must only read from them.
/// </remarks>
public sealed class CppGeneratorFixture
{
    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> configured for
    ///     <see cref="ApiVisibility.Public"/> with <c>IncludeDeprecated = false</c>.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers reflect
    ///     the public API of the fixture headers, excluding deprecated declarations.
    /// </value>
    public InMemoryMarkdownWriterFactory PublicFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> configured for
    ///     <see cref="ApiVisibility.Public"/> with <c>IncludeDeprecated = true</c>.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers reflect
    ///     the public API of the fixture headers, including deprecated declarations.
    /// </value>
    public InMemoryMarkdownWriterFactory WithDeprecatedFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> configured for
    ///     <see cref="ApiVisibility.PublicAndProtected"/> with <c>IncludeDeprecated = false</c>.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers reflect
    ///     the public and protected API of the fixture headers, excluding deprecated declarations.
    /// </value>
    public InMemoryMarkdownWriterFactory PublicAndProtectedFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> configured for
    ///     <see cref="ApiVisibility.All"/> with <c>IncludeDeprecated = false</c>.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers reflect
    ///     the entire API surface (public, protected, and private) of the fixture headers,
    ///     excluding deprecated declarations.
    /// </value>
    public InMemoryMarkdownWriterFactory AllFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> configured for
    ///     <see cref="ApiVisibility.Public"/> using <see cref="OutputFormat.SingleFile"/> output.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose single writer reflects
    ///     the entire public API surface in a single <c>api.md</c> document.
    /// </value>
    public InMemoryMarkdownWriterFactory PublicSingleFileFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> over the C++20 fixture include
    ///     root, parsed with <c>c++20</c>, using <see cref="ApiVisibility.Public"/> and gradual-disclosure output.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers reflect the public
    ///     API of the C++20-only fixture headers, such as concepts.
    /// </value>
    public InMemoryMarkdownWriterFactory Cpp20PublicFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> over the C++20 fixture include
    ///     root, parsed with <c>c++20</c>, using <see cref="ApiVisibility.Public"/> and single-file output.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose single writer reflects the
    ///     public API of the C++20-only fixture headers in one <c>api.md</c> document.
    /// </value>
    public InMemoryMarkdownWriterFactory Cpp20SingleFileFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> over the C++20 fixture include
    ///     root, parsed with <c>c++20</c>, using <see cref="ApiVisibility.Public"/>,
    ///     <c>IncludeDeprecated = true</c>, and gradual-disclosure output.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers include the
    ///     deprecated concepts of the C++20-only fixture headers.
    /// </value>
    public InMemoryMarkdownWriterFactory Cpp20WithDeprecatedFactory { get; }

    /// <summary>
    ///     Gets the factory produced by a <see cref="CppGenerator"/> over the macro fixture include
    ///     root, whose header declares unit tests with test-framework macros, using
    ///     <see cref="ApiVisibility.Public"/> and gradual-disclosure output.
    /// </summary>
    /// <value>
    ///     A populated <see cref="InMemoryMarkdownWriterFactory"/> whose writers reflect the public
    ///     API of the macro fixture header.
    /// </value>
    public InMemoryMarkdownWriterFactory MacroPublicFactory { get; }

    /// <summary>
    ///     Initializes the fixture by invoking <see cref="CppGenerator.Parse"/> and
    ///     <see cref="IApiEmitter.Emit(ApiMark.Core.IMarkdownWriterFactory, EmitConfig, ApiMark.Core.IContext)"/>
    ///     once for each of the nine option combinations and storing the resulting factories.
    /// </summary>
    /// <remarks>
    ///     xUnit constructs this fixture once per test class and shares it across all tests
    ///     in <see cref="CppGeneratorTests"/>, so the generator runs at most nine times per run.
    /// </remarks>
    public CppGeneratorFixture()
    {
        // Run with Public visibility, excluding deprecated declarations
        var publicFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildOptions(ApiVisibility.Public, includeDeprecated: false))
            .Parse(new InMemoryContext()).Emit(publicFactory, new EmitConfig(), new InMemoryContext());
        PublicFactory = publicFactory;

        // Run with Public visibility, including deprecated declarations
        var withDeprecatedFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildOptions(ApiVisibility.Public, includeDeprecated: true))
            .Parse(new InMemoryContext()).Emit(withDeprecatedFactory, new EmitConfig(), new InMemoryContext());
        WithDeprecatedFactory = withDeprecatedFactory;

        // Run with PublicAndProtected visibility, excluding deprecated declarations
        var publicAndProtectedFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildOptions(ApiVisibility.PublicAndProtected, includeDeprecated: false))
            .Parse(new InMemoryContext()).Emit(publicAndProtectedFactory, new EmitConfig(), new InMemoryContext());
        PublicAndProtectedFactory = publicAndProtectedFactory;

        // Run with All visibility, excluding deprecated declarations
        var allFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildOptions(ApiVisibility.All, includeDeprecated: false))
            .Parse(new InMemoryContext()).Emit(allFactory, new EmitConfig(), new InMemoryContext());
        AllFactory = allFactory;

        // Run with Public visibility in single-file format
        var publicSingleFileFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildOptions(ApiVisibility.Public, includeDeprecated: false))
            .Parse(new InMemoryContext()).Emit(publicSingleFileFactory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
        PublicSingleFileFactory = publicSingleFileFactory;

        // Run the C++20 fixture root (concepts) with Public visibility in gradual-disclosure format
        var cpp20PublicFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildCpp20Options())
            .Parse(new InMemoryContext()).Emit(cpp20PublicFactory, new EmitConfig(), new InMemoryContext());
        Cpp20PublicFactory = cpp20PublicFactory;

        // Run the C++20 fixture root (concepts) with Public visibility in single-file format
        var cpp20SingleFileFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildCpp20Options())
            .Parse(new InMemoryContext()).Emit(cpp20SingleFileFactory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
        Cpp20SingleFileFactory = cpp20SingleFileFactory;

        // Run the C++20 fixture root (concepts) with Public visibility, including deprecated declarations
        var cpp20WithDeprecatedFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildCpp20Options(includeDeprecated: true))
            .Parse(new InMemoryContext()).Emit(cpp20WithDeprecatedFactory, new EmitConfig(), new InMemoryContext());
        Cpp20WithDeprecatedFactory = cpp20WithDeprecatedFactory;

        // Run the macro fixture root (test-framework macros) with Public visibility in gradual-disclosure format
        var macroPublicFactory = new InMemoryMarkdownWriterFactory();
        new CppGenerator(BuildMacroOptions())
            .Parse(new InMemoryContext()).Emit(macroPublicFactory, new EmitConfig(), new InMemoryContext());
        MacroPublicFactory = macroPublicFactory;
    }

    /// <summary>
    ///     Builds a <see cref="CppGeneratorOptions"/> pointing at the macro fixture include directory,
    ///     with the self-contained test-framework folder as a system include path and
    ///     <see cref="ApiVisibility.Public"/>.
    /// </summary>
    /// <returns>A fully configured <see cref="CppGeneratorOptions"/> for the macro fixture header.</returns>
    private static CppGeneratorOptions BuildMacroOptions()
    {
        return new CppGeneratorOptions
        {
            LibraryName = "Macros",
            PublicIncludeRoots = [FixturePaths.GetMacroFixtureIncludeDir()],
            SystemIncludePaths = [FixturePaths.GetMacroFrameworkIncludeDir()],
            Visibility = ApiVisibility.Public,
        };
    }

    /// <summary>
    ///     Builds a <see cref="CppGeneratorOptions"/> pointing at the C++20 fixture include directory,
    ///     parsed with <c>c++20</c> and <see cref="ApiVisibility.Public"/>.
    /// </summary>
    /// <param name="includeDeprecated">Whether deprecated declarations are documented.</param>
    /// <returns>A fully configured <see cref="CppGeneratorOptions"/> for the C++20 fixture headers.</returns>
    private static CppGeneratorOptions BuildCpp20Options(bool includeDeprecated = false)
    {
        return new CppGeneratorOptions
        {
            LibraryName = "Fixtures20",
            PublicIncludeRoots = [FixturePaths.GetCpp20FixtureIncludeDir()],
            CppStandard = "c++20",
            Visibility = ApiVisibility.Public,
            IncludeDeprecated = includeDeprecated,
        };
    }

    /// <summary>
    ///     Builds a <see cref="CppGeneratorOptions"/> pointing at the fixture include directory
    ///     with the specified visibility and deprecated settings.
    /// </summary>
    /// <param name="visibility">Which members to include in generated output.</param>
    /// <param name="includeDeprecated">Whether to include deprecated declarations.</param>
    /// <returns>A fully configured <see cref="CppGeneratorOptions"/> for the fixture headers.</returns>
    private static CppGeneratorOptions BuildOptions(
        ApiVisibility visibility,
        bool includeDeprecated)
    {
        return new CppGeneratorOptions
        {
            LibraryName = "Fixtures",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
            Visibility = visibility,
            IncludeDeprecated = includeDeprecated,
        };
    }
}
