using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace ApiMark.MSBuild.PackageTests;

/// <summary>
///     Package-level tests that verify the SBOM embedded in each ApiMark NuGet package lists every
///     third-party library the package ships.
/// </summary>
/// <remarks>
///     <c>Microsoft.Sbom.Targets</c> only sees the package graph it is pointed at. Libraries that reach a
///     package through a <c>ProjectReference</c> (for example <c>Mono.Cecil</c> via <c>ApiMark.DotNet</c>)
///     are missing from the SBOM unless the build stages the referenced projects' restore graphs
///     (see <c>src/ApiMark.Sbom.targets</c>). These tests open each packed <c>.nupkg</c>, list the
///     third-party assemblies it contains (everything except ApiMark's own <c>ApiMark.*</c> assemblies) and
///     assert that each one belongs to a package named in <c>_manifest/spdx_2.2/manifest.spdx.json</c>.
///
///     The tests read the packages from the same directory as <see cref="PackageIntegrationTests"/> and are
///     skipped when a package has not been packed there.
/// </remarks>
public class SbomCompletenessTests
{
    /// <summary>Package ID of the tool package.</summary>
    private const string ToolPackageId = "DemaConsulting.ApiMark.Tool";

    /// <summary>Package ID of the MSBuild package.</summary>
    private const string MsbuildPackageId = "DemaConsulting.ApiMark.MSBuild";

    /// <summary>Location of the SBOM inside a package.</summary>
    private const string SbomEntryName = "_manifest/spdx_2.2/manifest.spdx.json";

    /// <summary>
    ///     Validates that the SBOM of the tool package lists a package for every bundled third-party assembly.
    /// </summary>
    [Fact]
    public void ApiMarkTool_NuGetPackage_Sbom_ListsEveryBundledThirdPartyLibrary()
    {
        // Arrange / Act / Assert: the tool package bundles the libraries of every referenced project
        AssertSbomListsEveryBundledLibrary(ToolPackageId);
    }

    /// <summary>
    ///     Validates that the SBOM of the MSBuild package lists a package for every bundled third-party assembly.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_Sbom_ListsEveryBundledThirdPartyLibrary()
    {
        // Arrange / Act / Assert: the MSBuild package bundles the published tool and its libraries
        AssertSbomListsEveryBundledLibrary(MsbuildPackageId);
    }

    /// <summary>
    ///     Opens the newest packed <paramref name="packageId"/> package and asserts that its SBOM names a
    ///     package for every third-party assembly it ships and carries the version of the package itself.
    /// </summary>
    /// <param name="packageId">The NuGet package ID.</param>
    private static void AssertSbomListsEveryBundledLibrary(string packageId)
    {
        // Arrange: find the packed package, skipping when it has not been packed
        var packagesDir = PackageIntegrationTests.ResolvePackagesDir();
        var nupkg = Directory.Exists(packagesDir)
            ? Directory.GetFiles(packagesDir, $"{packageId}.*.nupkg")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        if (nupkg is null)
        {
            Assert.Skip($"No {packageId} .nupkg found in '{packagesDir}'. Run 'dotnet pack' for the project first.");
            return;
        }

        var packageVersion = Path.GetFileNameWithoutExtension(nupkg)[(packageId.Length + 1)..];

        // Act: list the third-party assemblies and the SBOM packages
        using var zip = ZipFile.OpenRead(nupkg);
        var thirdPartyAssemblies = zip.Entries
            .Where(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(e => Path.GetFileNameWithoutExtension(e.Name))
            .Where(name => !name.StartsWith("ApiMark.", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sbomEntry = zip.GetEntry(SbomEntryName);
        Assert.True(sbomEntry is not null, $"{Path.GetFileName(nupkg)} contains no '{SbomEntryName}'.");
        using var sbomStream = sbomEntry!.Open();
        using var sbom = JsonDocument.Parse(sbomStream);
        var sbomPackages = sbom.RootElement.GetProperty("packages")
            .EnumerateArray()
            .Select(p => (
                Name: p.GetProperty("name").GetString() ?? string.Empty,
                Version: p.TryGetProperty("versionInfo", out var v) ? v.GetString() : null))
            .ToList();

        // Assert: every third-party assembly is part of a package named in the SBOM. An assembly may be
        // one of several shipped by a package (Mono.Cecil.Mdb.dll belongs to Mono.Cecil), so an assembly
        // maps to a package when its name equals the package name or starts with the name and a dot.
        Assert.NotEmpty(thirdPartyAssemblies);
        var sbomNames = sbomPackages
            .Select(p => p.Name)
            .Where(name => !string.Equals(name, packageId, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var unlisted = thirdPartyAssemblies
            .Where(dll => !sbomNames.Any(name =>
                dll.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                dll.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        Assert.True(
            unlisted.Count == 0,
            $"The SBOM of {Path.GetFileName(nupkg)} lists no package for these shipped assemblies: " +
            $"{string.Join(", ", unlisted)}. Add the project that brings them in to the ApiMarkSbomProject " +
            "items of the packed project (see src/ApiMark.Sbom.targets).");

        // Assert: the package itself is described with the version it is packed with, not the 0.0.0
        // placeholder of the project file
        var ownEntries = sbomPackages
            .Where(p => string.Equals(p.Name, packageId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.NotEmpty(ownEntries);
        Assert.All(ownEntries, p => Assert.Equal(packageVersion, p.Version));
    }
}
