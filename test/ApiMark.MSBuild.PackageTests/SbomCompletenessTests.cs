using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace ApiMark.MSBuild.PackageTests;

/// <summary>
///     Package-level tests that verify the SBOMs embedded in each ApiMark NuGet package list every
///     third-party library the package ships, and only what it ships.
/// </summary>
/// <remarks>
///     SbomMark (<c>DemaConsulting.SbomMark.MSBuild</c>) embeds a CycloneDX 1.6 and an SPDX 2.3 SBOM in each
///     package on <c>dotnet pack</c>. It reads the restore graph of the packed project, which covers the
///     libraries that reach the tool package through a <c>ProjectReference</c> (for example <c>Mono.Cecil</c>
///     via <c>ApiMark.DotNet</c>); the MSBuild package names the restore graph of the tool it bundles under
///     <c>tools/</c> with an <c>SbomMarkAssetsFile</c> item. These tests open each packed <c>.nupkg</c>, list the
///     third-party assemblies it contains (everything except ApiMark's own <c>ApiMark.*</c> assemblies) and
///     assert that each one belongs to a package named in <c>_manifest/spdx_2.3/manifest.spdx.json</c>, and
///     that neither SBOM names a build-only package (analyzers, SourceLink, the MSBuild reference assemblies,
///     SbomMark itself). <c>Polyfill</c> is not build-only: it is a source-only package whose code is compiled
///     into the shipped assemblies, so SbomMark lists it as shipped.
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

    /// <summary>Location of the SPDX SBOM inside a package.</summary>
    private const string SpdxEntryName = "_manifest/spdx_2.3/manifest.spdx.json";

    /// <summary>Location of the CycloneDX SBOM inside a package.</summary>
    private const string CycloneDxEntryName = "_manifest/cyclonedx_1.6/manifest.cdx.json";

    /// <summary>
    ///     Name prefixes of the build-only packages the projects reference (analyzers, SourceLink, the
    ///     compile-only MSBuild reference assemblies the MSBuild host provides, and the SBOM generator), none
    ///     of which ships in a package.
    /// </summary>
    private static readonly string[] BuildOnlyPackagePrefixes =
    [
        "DemaConsulting.SbomMark.",
        "Microsoft.Build.",
        "Microsoft.CodeAnalysis.",
        "Microsoft.Sbom.",
        "Microsoft.SourceLink.",
        "SonarAnalyzer.",
    ];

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
    ///     Validates that the SBOMs of the tool package name no build-only package.
    /// </summary>
    [Fact]
    public void ApiMarkTool_NuGetPackage_Sbom_ExcludesBuildOnlyPackages()
    {
        // Arrange / Act / Assert: analyzers, SourceLink, and SbomMark build the tool but do not ship in it
        AssertSbomExcludesBuildOnlyPackages(ToolPackageId);
    }

    /// <summary>
    ///     Validates that the SBOMs of the MSBuild package name no build-only package.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_Sbom_ExcludesBuildOnlyPackages()
    {
        // Arrange / Act / Assert: analyzers, SourceLink, SbomMark, and the MSBuild reference assemblies do not ship
        AssertSbomExcludesBuildOnlyPackages(MsbuildPackageId);
    }

    /// <summary>
    ///     Finds the newest packed <paramref name="packageId"/> package, skipping the calling test when it has
    ///     not been packed.
    /// </summary>
    /// <param name="packageId">The NuGet package ID.</param>
    /// <returns>The path of the package.</returns>
    private static string FindPackageOrSkip(string packageId)
    {
        var packagesDir = PackageIntegrationTests.ResolvePackagesDir();
        var nupkg = Directory.Exists(packagesDir)
            ? Directory.GetFiles(packagesDir, $"{packageId}.*.nupkg")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        if (nupkg is null)
        {
            Assert.Skip($"No {packageId} .nupkg found in '{packagesDir}'. Run 'dotnet pack' for the project first.");
        }

        return nupkg;
    }

    /// <summary>
    ///     Reads a JSON entry of a package, failing the test when the package does not contain it.
    /// </summary>
    /// <param name="zip">The opened package.</param>
    /// <param name="entryName">The path of the entry in the package.</param>
    /// <param name="nupkg">The path of the package, for the failure message.</param>
    /// <returns>The parsed JSON document.</returns>
    private static JsonDocument ReadJsonEntry(ZipArchive zip, string entryName, string nupkg)
    {
        var entry = zip.GetEntry(entryName);
        Assert.True(entry is not null, $"{Path.GetFileName(nupkg)} contains no '{entryName}'.");
        using var stream = entry!.Open();
        return JsonDocument.Parse(stream);
    }

    /// <summary>
    ///     Opens the newest packed <paramref name="packageId"/> package and asserts that neither of its SBOMs
    ///     names a build-only package and that the CycloneDX SBOM marks no component as excluded from the
    ///     delivery.
    /// </summary>
    /// <param name="packageId">The NuGet package ID.</param>
    private static void AssertSbomExcludesBuildOnlyPackages(string packageId)
    {
        // Arrange: find the packed package, skipping when it has not been packed
        var nupkg = FindPackageOrSkip(packageId);

        // Act: read the package names of both SBOMs and the scope of each CycloneDX component
        using var zip = ZipFile.OpenRead(nupkg);
        using var spdx = ReadJsonEntry(zip, SpdxEntryName, nupkg);
        using var cycloneDx = ReadJsonEntry(zip, CycloneDxEntryName, nupkg);
        var spdxNames = spdx.RootElement.GetProperty("packages")
            .EnumerateArray()
            .Select(p => p.GetProperty("name").GetString() ?? string.Empty);
        var components = cycloneDx.RootElement.TryGetProperty("components", out var list)
            ? list.EnumerateArray().ToList()
            : [];
        var cycloneDxNames = components.Select(c => c.GetProperty("name").GetString() ?? string.Empty);
        var buildOnly = spdxNames.Concat(cycloneDxNames)
            .Where(name => BuildOnlyPackagePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var excluded = components
            .Where(c => c.TryGetProperty("scope", out var scope) && scope.GetString() == "excluded")
            .Select(c => c.GetProperty("name").GetString())
            .ToList();

        // Assert: the SBOMs list what ships, not the tools that build the package
        Assert.True(
            buildOnly.Count == 0,
            $"The SBOMs of {Path.GetFileName(nupkg)} name these build-only packages: {string.Join(", ", buildOnly)}. " +
            "Set SbomMarkIncludeBuildDependencies to false in the packed project.");
        Assert.True(
            excluded.Count == 0,
            $"The CycloneDX SBOM of {Path.GetFileName(nupkg)} lists components that do not ship: " +
            $"{string.Join(", ", excluded)}.");
    }

    /// <summary>
    ///     Opens the newest packed <paramref name="packageId"/> package and asserts that its SBOM names a
    ///     package for every third-party assembly it ships and carries the version of the package itself.
    /// </summary>
    /// <param name="packageId">The NuGet package ID.</param>
    private static void AssertSbomListsEveryBundledLibrary(string packageId)
    {
        // Arrange: find the packed package, skipping when it has not been packed
        var nupkg = FindPackageOrSkip(packageId);
        var packageVersion = Path.GetFileNameWithoutExtension(nupkg)[(packageId.Length + 1)..];

        // Act: list the third-party assemblies and the SBOM packages
        using var zip = ZipFile.OpenRead(nupkg);
        var thirdPartyEntries = zip.Entries
            .Where(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Where(e => !e.Name.StartsWith("ApiMark.", StringComparison.OrdinalIgnoreCase))
            .ToList();

        using var sbom = ReadJsonEntry(zip, SpdxEntryName, nupkg);
        var sbomPackages = sbom.RootElement.GetProperty("packages")
            .EnumerateArray()
            .Select(p => (
                Name: p.GetProperty("name").GetString() ?? string.Empty,
                Version: p.TryGetProperty("versionInfo", out var v) ? v.GetString() : null))
            .ToList();

        // Assert: every third-party assembly is part of a package named in the SBOM. An assembly may be
        // one of several shipped by a package (Mono.Cecil.Mdb.dll belongs to Mono.Cecil), so an assembly
        // maps to a package when its name equals the package name or starts with the name and a dot.
        // Each package entry that maps to an assembly must also carry a non-empty version, and that version
        // must agree with the version stamped in the DLL, so an SBOM entry that lost or misstates its
        // version does not satisfy the check.
        Assert.NotEmpty(thirdPartyEntries);
        var candidates = sbomPackages
            .Where(p => !string.Equals(p.Name, packageId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var unlisted = new List<string>();
        var unversioned = new List<string>();
        var mismatched = new List<string>();
        foreach (var dllEntry in thirdPartyEntries)
        {
            var dll = Path.GetFileNameWithoutExtension(dllEntry.Name);

            // An assembly may be one of several shipped by a package (Mono.Cecil.Mdb.dll belongs to
            // Mono.Cecil): it maps to a package whose name equals the assembly name or continues it after a dot
            var matches = candidates
                .Where(p => dll.Equals(p.Name, StringComparison.OrdinalIgnoreCase) ||
                            dll.StartsWith(p.Name + ".", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count == 0)
            {
                unlisted.Add(dllEntry.FullName);
                continue;
            }

            var versioned = matches.Where(p => !string.IsNullOrWhiteSpace(p.Version)).ToList();
            if (versioned.Count == 0)
            {
                unversioned.Add($"{dllEntry.FullName} (package {matches[0].Name})");
                continue;
            }

            var dllVersion = ReadDllVersion(dllEntry);
            if (dllVersion is not null &&
                !versioned.Any(p => SameVersion(p.Version!, dllVersion)))
            {
                mismatched.Add(
                    $"{dllEntry.FullName}: DLL {dllVersion}, SBOM {string.Join("/", versioned.Select(p => p.Version))}");
            }
        }

        Assert.True(
            unlisted.Count == 0,
            $"The SBOM of {Path.GetFileName(nupkg)} lists no package for these shipped assemblies: " +
            $"{string.Join(", ", unlisted)}. A project that the package bundles without referencing its assembly " +
            "needs an SbomMarkAssetsFile item with Bundled=\"true\" in the packed project.");
        Assert.True(
            unversioned.Count == 0,
            $"The SBOM of {Path.GetFileName(nupkg)} names these packages without a version: " +
            $"{string.Join(", ", unversioned)}.");
        Assert.True(
            mismatched.Count == 0,
            $"The SBOM of {Path.GetFileName(nupkg)} records versions that differ from the shipped assemblies: " +
            $"{string.Join("; ", mismatched)}.");

        // Assert: the package itself is described with the version it is packed with, not the 0.0.0
        // placeholder of the project file
        var ownEntries = sbomPackages
            .Where(p => string.Equals(p.Name, packageId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.NotEmpty(ownEntries);
        Assert.All(ownEntries, p => Assert.Equal(packageVersion, p.Version));
    }

    /// <summary>
    ///     Reads the product (informational) version stamped in a packed assembly, without any build
    ///     metadata suffix.
    /// </summary>
    /// <param name="entry">The DLL entry of the package.</param>
    /// <returns>The version text, or <c>null</c> when the assembly carries none.</returns>
    private static string? ReadDllVersion(ZipArchiveEntry entry)
    {
        var temp = Path.Join(Path.GetTempPath(), $"apimark-sbom-{Guid.NewGuid():N}.dll");
        try
        {
            entry.ExtractToFile(temp);
            var product = FileVersionInfo.GetVersionInfo(temp).ProductVersion;
            return string.IsNullOrWhiteSpace(product) ? null : product.Split('+')[0];
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>
    ///     Compares an SBOM package version with an assembly version on major, minor and patch, so that
    ///     <c>0.11.6</c> equals <c>0.11.6.0</c>; versions that are not numeric must match exactly.
    /// </summary>
    /// <param name="sbomVersion">The version recorded in the SBOM.</param>
    /// <param name="dllVersion">The version stamped in the assembly.</param>
    /// <returns><c>true</c> when the versions agree.</returns>
    private static bool SameVersion(string sbomVersion, string dllVersion)
    {
        static bool TryParse(string text, out Version version) =>
            Version.TryParse(text.Split('-')[0], out version!);

        if (TryParse(sbomVersion, out var a) && TryParse(dllVersion, out var b))
        {
            return a.Major == b.Major && a.Minor == b.Minor && Math.Max(a.Build, 0) == Math.Max(b.Build, 0);
        }

        return string.Equals(sbomVersion, dllVersion, StringComparison.OrdinalIgnoreCase);
    }
}
