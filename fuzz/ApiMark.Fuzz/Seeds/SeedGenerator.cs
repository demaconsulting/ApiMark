using System.Text;

namespace ApiMark.Fuzz.Seeds;

/// <summary>
///     Generates the seed corpora: small, valid or nearly valid inputs that give the fuzzer a start inside every
///     target.
/// </summary>
/// <remarks>
///     <para>
///         A seed is written as <c>{folder}/{target}/{name}.seed</c>. The extension is deliberate: the seeds are
///         hostile-looking by design and must not be picked up by the spell checker, the YAML linter, the Markdown
///         linter, or the review tracking, which select files by extension.
///     </para>
///     <para>
///         Every seed is small (a few kilobytes) and holds no path of the machine that generated it: the paths that
///         clang prints are rewritten to the fixed layout of the target.
///     </para>
/// </remarks>
internal static class SeedGenerator
{
    /// <summary>
    ///     Writes every seed of every target under a folder, replacing the generated seeds that are already there.
    /// </summary>
    /// <param name="folder">The corpus folder; a subfolder is created for each target.</param>
    /// <param name="settings">Where to find clang and the C++ fixtures.</param>
    /// <returns>The number of seed files written.</returns>
    /// <exception cref="InvalidOperationException">Thrown when clang cannot be run, fails, or the fixtures are not found.</exception>
    internal static int Generate(string folder, SeedSettings settings)
    {
        var seeds = ClangJsonSeeds.All(settings).Concat(ClangAstSeeds.All(settings)).Concat(VhdlSeeds.All(settings)).ToList();

        // Replace the generated seeds of every target, so a renamed or removed seed does not linger. Seeds that
        // were added by hand are kept: regressions (regression-*.seed) and the inputs that the fuzz campaign found
        // interesting (found-*.seed).
        foreach (var targetFolder in seeds.Select(seed => Path.Join(folder, seed.Target)).Distinct())
        {
            Directory.CreateDirectory(targetFolder);
            Directory.EnumerateFiles(targetFolder, "*.seed")
                .Where(path => !IsKeptSeed(Path.GetFileName(path)))
                .ToList()
                .ForEach(File.Delete);
        }

        seeds.ForEach(seed => File.WriteAllBytes(Path.Join(folder, seed.Target, seed.Name + ".seed"), seed.Data));
        return seeds.Count;
    }

    /// <summary>
    ///     Creates a seed from text.
    /// </summary>
    /// <param name="target">The name of the target.</param>
    /// <param name="name">The file name without the extension.</param>
    /// <param name="text">The text, written as UTF-8 without a byte order mark.</param>
    /// <returns>The seed.</returns>
    internal static Seed FromText(string target, string name, string text) =>
        new(target, name, new UTF8Encoding(false).GetBytes(text));

    /// <summary>
    ///     Finds the repository folder above the current folder, where the fixtures of the tests are.
    /// </summary>
    /// <returns>The first folder above the current folder, or the current folder itself, that holds <c>ApiMark.slnx</c>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no folder above holds <c>ApiMark.slnx</c>.</exception>
    internal static string FindRepositoryFolder()
    {
        for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Join(folder.FullName, "ApiMark.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException(
            "No folder above the current folder holds ApiMark.slnx; pass --fixtures and --vhdl-fixtures.");
    }

    /// <summary>
    ///     Tells whether a seed file was added by hand and must survive the regeneration of the generated seeds.
    /// </summary>
    /// <param name="fileName">The file name of the seed.</param>
    /// <returns>True for a regression seed and for a seed that the fuzz campaign found.</returns>
    private static bool IsKeptSeed(string fileName) =>
        fileName.StartsWith("regression-", StringComparison.Ordinal) ||
        fileName.StartsWith("found-", StringComparison.Ordinal);
}

/// <summary>
///     A seed: the target it belongs to, its file name without extension, and its bytes.
/// </summary>
/// <param name="Target">The name of the target.</param>
/// <param name="Name">The file name without the extension.</param>
/// <param name="Data">The bytes of the seed.</param>
internal readonly record struct Seed(string Target, string Name, byte[] Data);

/// <summary>
///     Where the seed generator finds its tools and inputs.
/// </summary>
/// <param name="ClangPath">
///     The clang executable; null for the <c>APIMARK_CLANG_PATH</c> environment variable, else <c>clang</c> on the
///     PATH.
/// </param>
/// <param name="FixturesFolder">
///     The <c>test/ApiMark.Cpp.Fixtures</c> folder; null to find it above the current folder, next to
///     <c>ApiMark.slnx</c>.
/// </param>
/// <param name="VhdlFixturesFolder">
///     The <c>test/ApiMark.Vhdl.Tests/Fixtures</c> folder; null to find it above the current folder, next to
///     <c>ApiMark.slnx</c>.
/// </param>
internal sealed record SeedSettings(string? ClangPath, string? FixturesFolder, string? VhdlFixturesFolder = null);
