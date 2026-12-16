using System.Runtime.CompilerServices;

namespace ApiMark.Cpp.Tests;

/// <summary>Helper that resolves fixture header paths for integration tests.</summary>
internal static class FixturePaths
{
    /// <summary>Absolute path to the fixture include directory resolved at compile time.</summary>
    private static readonly string IncludeDir = ResolveIncludeDir();

    /// <summary>
    ///     Returns the path to the fixtures include directory.
    /// </summary>
    /// <returns>Absolute path to the include/ directory containing fixture headers.</returns>
    public static string GetFixtureIncludeDir() => IncludeDir;

    /// <summary>Returns the path to the fixtures namespace directory.</summary>
    /// <returns>Absolute path to the include/fixtures/ directory containing per-fixture headers.</returns>
    public static string GetFixtureNamespaceDir() =>
        Path.Join(IncludeDir, "fixtures");

    /// <summary>
    ///     Returns the path to the C++20 fixture include directory, a separate include root
    ///     whose headers (such as concepts) must be parsed with <c>-std=c++20</c>.
    /// </summary>
    /// <returns>Absolute path to the include-cpp20/ directory.</returns>
    public static string GetCpp20FixtureIncludeDir() =>
        Path.GetFullPath(Path.Join(IncludeDir, "..", "include-cpp20"));

    /// <summary>Returns the path to the C++20 fixtures namespace directory.</summary>
    /// <returns>Absolute path to the include-cpp20/fixtures/ directory.</returns>
    public static string GetCpp20FixtureNamespaceDir() =>
        Path.Join(GetCpp20FixtureIncludeDir(), "fixtures");

    /// <summary>
    ///     Returns the path to the ARM fixture include directory, a separate include root whose
    ///     headers call ARM builtins and parse only when clang targets ARM.
    /// </summary>
    /// <returns>Absolute path to the include-arm/ directory.</returns>
    public static string GetArmFixtureIncludeDir() =>
        Path.GetFullPath(Path.Join(IncludeDir, "..", "include-arm"));

    /// <summary>
    ///     Returns the path to the macro fixture include directory, a separate include root whose
    ///     header declares unit tests with the test-framework macros of
    ///     <see cref="GetMacroFrameworkIncludeDir"/>.
    /// </summary>
    /// <returns>Absolute path to the include-macros/ directory.</returns>
    public static string GetMacroFixtureIncludeDir() =>
        Path.GetFullPath(Path.Join(IncludeDir, "..", "include-macros"));

    /// <summary>Returns the path to the macro fixtures namespace directory.</summary>
    /// <returns>Absolute path to the include-macros/fixtures/ directory.</returns>
    public static string GetMacroFixtureNamespaceDir() =>
        Path.Join(GetMacroFixtureIncludeDir(), "fixtures");

    /// <summary>
    ///     Returns the path to the self-contained test-framework header folder, passed to clang as a
    ///     system include path and never documented.
    /// </summary>
    /// <returns>Absolute path to the macro-framework/ directory.</returns>
    public static string GetMacroFrameworkIncludeDir() =>
        Path.GetFullPath(Path.Join(IncludeDir, "..", "macro-framework"));

    /// <summary>
    ///     Resolves the fixture include directory at compile time using <see cref="CallerFilePathAttribute"/>.
    /// </summary>
    /// <remarks>
    ///     <see cref="CallerFilePathAttribute"/> injects the compile-time path of this source file
    ///     (i.e. <c>test/ApiMark.Cpp.Tests/FixturePaths.cs</c>). Navigating one level up reaches
    ///     <c>test/</c>, from which the fixture headers under
    ///     <c>ApiMark.Cpp.Fixtures/include/</c> are directly reachable — no build output copy needed.
    /// </remarks>
    private static string ResolveIncludeDir([CallerFilePath] string? sourceFile = null)
    {
        var testDir = Path.GetDirectoryName(sourceFile)!;
        return Path.GetFullPath(Path.Join(testDir, "..", "ApiMark.Cpp.Fixtures", "include"));
    }
}
