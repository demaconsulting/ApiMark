// cspell:ignore FEFF
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace ApiMark.MSBuild.PackageTests;

/// <summary>
///     Package-level integration tests that verify the <c>DemaConsulting.ApiMark.MSBuild</c> NuGet
///     package produces correct documentation when consumed by a real <c>dotnet build</c> invocation.
/// </summary>
/// <remarks>
///     These tests exercise the full package install path: the <c>.targets</c> file is auto-imported
///     by NuGet, <c>UsingTask</c> loads the task assembly from <c>tasks/netstandard2.0/</c>, and the
///     task spawns <c>ApiMark.Tool.dll</c> from <c>tools/net10.0/</c>. This is the only test layer
///     that catches wrong paths inside the <c>.nupkg</c>.
///
///     The tests require the package to be pre-built by the build script. They are skipped gracefully
///     when no <c>.nupkg</c> is found so local developers who have not run the pack step are not
///     blocked. In CI the build script runs <c>dotnet pack</c> and sets
///     <c>APIMARK_TEST_PACKAGES_DIR</c> before invoking <c>dotnet test</c>.
/// </remarks>
public class PackageIntegrationTests
{
    /// <summary>
    ///     Validates that a .NET project referencing the <c>DemaConsulting.ApiMark.MSBuild</c> NuGet
    ///     package generates <c>api.md</c> automatically when <c>dotnet build</c> runs.
    /// </summary>
    /// <remarks>
    ///     This test exercises the complete package-consumption path: NuGet restore, <c>.targets</c>
    ///     auto-import, task assembly loading, and out-of-process tool spawn. It is skipped when the
    ///     packed <c>.nupkg</c> is not present in the local packages directory.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_AutoDocumentsOnBuild()
    {
        var packagesDir = SkipIfPackageAbsent();
        var outputDir = string.Empty;

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            outputDir = Path.Join(workDir, "api");
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{outputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode == 0,
                $"dotnet build failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");

            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                $"api.md was not created in '{outputDir}'.\nBuild output:\n{result.Output}");
        });
    }

    /// <summary>
    ///     Validates that <c>dotnet pack</c> includes the generated <c>api/</c> documentation folder
    ///     in the <c>.nupkg</c> when <c>ApiMarkPackDocs=true</c> is set.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_PacksDocs_WhenApiMarkPackDocsTrue()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var packOutputDir = Path.Join(workDir, "pkg");
            Directory.CreateDirectory(packOutputDir);

            var result = RunProcess(
                "dotnet",
                $"pack SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                $"-p:ApiMarkPackDocs=true " +
                $"--output \"{packOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode == 0,
                $"dotnet pack failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");

            var nupkg = Directory.GetFiles(packOutputDir, "*.nupkg").FirstOrDefault();
            Assert.NotNull(nupkg);

            using var zip = ZipFile.OpenRead(nupkg);
            Assert.Contains(zip.Entries, e => e.FullName == "api/api.md");
        });
    }

    /// <summary>
    ///     Validates that a multi-targeted .NET project can pack with
    ///     <c>ApiMarkPackDocs=true</c> without duplicate <c>api/</c> entries.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_MultiTarget_PacksDocsWithoutDuplicateApiEntries()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.MultiTarget.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var packOutputDir = Path.Join(workDir, "pkg");
            Directory.CreateDirectory(packOutputDir);

            var buildResult = RunProcess(
                "dotnet",
                $"build SampleLib.MultiTarget.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                "--disable-build-servers",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                buildResult.ExitCode == 0,
                $"dotnet build failed (exit {buildResult.ExitCode}).\nstdout:\n{buildResult.Output}\nstderr:\n{buildResult.Error}");

            var packResult = RunProcess(
                "dotnet",
                $"pack SampleLib.MultiTarget.csproj --configuration Release --no-build " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                "--disable-build-servers " +
                $"--output \"{packOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                packResult.ExitCode == 0,
                $"dotnet pack failed (exit {packResult.ExitCode}).\nstdout:\n{packResult.Output}\nstderr:\n{packResult.Error}");

            var nupkg = Directory.GetFiles(packOutputDir, "*.nupkg").FirstOrDefault();
            Assert.NotNull(nupkg);

            using var zip = ZipFile.OpenRead(nupkg);
            var duplicateApiEntries = zip.Entries
                .Where(e => e.FullName.StartsWith("api/", StringComparison.Ordinal))
                .GroupBy(e => e.FullName)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();
            Assert.Empty(duplicateApiEntries);
            Assert.Contains(zip.Entries, e => e.FullName == "api/api.md");
        });
    }

    /// <summary>
    ///     Validates that a no-op rebuild of a multi-targeted project keeps every current page, that
    ///     rebuilding after a type was renamed deletes the
    ///     pages of the old type exactly once per build, keeps the pages of the new type and the
    ///     user's own files, and that <c>dotnet pack --no-build</c> then packs exactly the current
    ///     pages, without the old type's pages and without ApiMark's page list.
    /// </summary>
    /// <remarks>
    ///     Only the first target framework generates the pages; the build of the second target
    ///     framework finishes afterwards, so the new type's pages still being there proves that no
    ///     target framework deletes the pages of another.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_MultiTarget_RemovedTypePagesDeletedAndNotPacked()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.MultiTarget.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var packOutputDir = Path.Join(workDir, "pkg");
            Directory.CreateDirectory(packOutputDir);
            var buildArguments =
                $"build SampleLib.MultiTarget.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" --disable-build-servers";

            // Arrange: a first build documents SampleClass
            var firstBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            Assert.True(
                firstBuild.ExitCode == 0,
                $"first dotnet build failed (exit {firstBuild.ExitCode}).\nstdout:\n{firstBuild.Output}\nstderr:\n{firstBuild.Error}");
            Assert.Contains(PageNames(outputDir), name => name.Contains("SampleClass", StringComparison.Ordinal));
            var currentPages = PageNames(outputDir);

            // Act / Assert: a no-op rebuild without any change succeeds and keeps every current page
            var noOpBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            Assert.True(
                noOpBuild.ExitCode == 0,
                $"no-op dotnet build failed (exit {noOpBuild.ExitCode}).\nstdout:\n{noOpBuild.Output}\nstderr:\n{noOpBuild.Error}");
            Assert.Equal(currentPages, PageNames(outputDir));

            // Arrange: the user adds a file and renames the type
            var userFile = Path.Join(outputDir, "notes.txt");
            File.WriteAllText(userFile, "user notes");
            var sourcePath = Path.Join(workDir, "SampleClass.cs");
            File.WriteAllText(
                sourcePath,
                File.ReadAllText(sourcePath).Replace("class SampleClass", "class RenamedClass", StringComparison.Ordinal));

            // Act: rebuild, then pack the result without building again
            var secondBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            var pack = RunProcess(
                "dotnet",
                $"pack SampleLib.MultiTarget.csproj --configuration Release --no-build " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" --disable-build-servers " +
                $"--output \"{packOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: both runs succeeded
            Assert.True(
                secondBuild.ExitCode == 0,
                $"second dotnet build failed (exit {secondBuild.ExitCode}).\nstdout:\n{secondBuild.Output}\nstderr:\n{secondBuild.Error}");
            Assert.True(
                pack.ExitCode == 0,
                $"dotnet pack failed (exit {pack.ExitCode}).\nstdout:\n{pack.Output}\nstderr:\n{pack.Error}");

            // Assert: on disk, no file of the old type is left (ApiMark removes the folders it empties), the
            // new type is documented, and the user file stays
            var entries = Directory.GetFiles(outputDir, "*", SearchOption.AllDirectories);
            Assert.DoesNotContain(entries, path => Path.GetFileName(path).Contains("SampleClass", StringComparison.Ordinal));
            Assert.Contains(entries, path => Path.GetFileName(path).StartsWith("RenamedClass", StringComparison.Ordinal) &&
                                             path.EndsWith(".md", StringComparison.Ordinal));
            Assert.Equal("user notes", File.ReadAllText(userFile));

            // Assert: the package holds exactly the pages on disk, and neither the old type nor the page list
            var nupkg = Directory.GetFiles(packOutputDir, "*.nupkg").FirstOrDefault();
            Assert.NotNull(nupkg);
            using var zip = ZipFile.OpenRead(nupkg);
            var packedApiEntries = zip.Entries
                .Select(e => e.FullName)
                .Where(name => name.StartsWith("api/", StringComparison.Ordinal))
                .ToList();
            Assert.DoesNotContain(packedApiEntries, name => name.Contains("SampleClass", StringComparison.Ordinal));
            Assert.DoesNotContain(packedApiEntries, name => name.StartsWith("api/.apimark-manifest", StringComparison.Ordinal));
            var packedPages = packedApiEntries
                .Where(name => name.EndsWith(".md", StringComparison.Ordinal))
                .Select(name => name["api/".Length..])
                .Order(StringComparer.Ordinal);
            Assert.Equal(PageNames(outputDir), packedPages);
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkKeepStalePages=true</c> reaches the tool through the package's
    ///     <c>.targets</c> file: after a type is renamed, the rebuild keeps the old type's pages.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_KeepStalePages_KeepsRemovedTypePages()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var buildArguments =
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" --disable-build-servers";

            // Arrange: a first build documents SampleClass; then the type is renamed
            var firstBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            Assert.True(
                firstBuild.ExitCode == 0,
                $"first dotnet build failed (exit {firstBuild.ExitCode}).\nstdout:\n{firstBuild.Output}\nstderr:\n{firstBuild.Error}");
            var oldPages = PageNames(outputDir).Where(name => name.Contains("SampleClass", StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(oldPages);
            var sourcePath = Path.Join(workDir, "SampleClass.cs");
            File.WriteAllText(
                sourcePath,
                File.ReadAllText(sourcePath).Replace("class SampleClass", "class RenamedClass", StringComparison.Ordinal));

            // Act: rebuild with ApiMarkKeepStalePages set
            var secondBuild = RunProcess(
                "dotnet",
                buildArguments + " -p:ApiMarkKeepStalePages=true",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the old type's pages are still there next to the new type's pages
            Assert.True(
                secondBuild.ExitCode == 0,
                $"second dotnet build failed (exit {secondBuild.ExitCode}).\nstdout:\n{secondBuild.Output}\nstderr:\n{secondBuild.Error}");
            var pages = PageNames(outputDir);
            Assert.All(oldPages, page => Assert.Contains(page, pages));
            Assert.Contains(pages, name => name.Contains("RenamedClass", StringComparison.Ordinal));
        });
    }

    /// <summary>
    ///     Validates that two <c>ApiMarkOutput</c> items that share one output folder keep each other's
    ///     pages across a no-op rebuild, that a rename still removes every stale page of both, and that
    ///     <c>dotnet pack</c> packs exactly the pages on disk and none of the items' page lists.
    /// </summary>
    /// <remarks>
    ///     Item <c>full</c> runs first and documents the protected <c>ProtectedSentinelValue</c> member,
    ///     on a page of its own; item <c>public</c> runs second in the same folder and does not write that
    ///     page. With one shared page list, <c>public</c> would delete it on the very first build. Item
    ///     <c>full</c> has no <c>OutputDir</c>, so it also covers the fallback to <c>ApiMarkOutputDir</c>.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_OutputItemsShareFolder_KeepEachOthersPagesAndRemoveOwnStalePages()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();
        const string protectedMember = "ProtectedSentinelValue";

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            // Arrange: two output items that write to the same folder with different visibility
            var projectPath = Path.Join(workDir, "SampleLib.csproj");
            File.WriteAllText(
                projectPath,
                File.ReadAllText(projectPath).Replace(
                    "</Project>",
                    "  <ItemGroup>\n" +
                    "    <ApiMarkOutput Include=\"full\" Visibility=\"PublicAndProtected\" />\n" +
                    "    <ApiMarkOutput Include=\"public\" OutputDir=\"$(ApiMarkOutputDir)\" Visibility=\"Public\" />\n" +
                    "  </ItemGroup>\n" +
                    "</Project>",
                    StringComparison.Ordinal));
            var outputDir = Path.Join(workDir, "api");
            var packOutputDir = Path.Join(workDir, "pkg");
            Directory.CreateDirectory(packOutputDir);
            var buildArguments =
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" --disable-build-servers";

            // Act: the first build runs both items
            var firstBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));

            // Assert: the page only item full writes survived item public, and each item has its own list
            Assert.True(
                firstBuild.ExitCode == 0,
                $"first dotnet build failed (exit {firstBuild.ExitCode}).\nstdout:\n{firstBuild.Output}\nstderr:\n{firstBuild.Error}");
            Assert.Contains(PageNames(outputDir), name => name.Contains(protectedMember, StringComparison.Ordinal));
            var pageLists = Directory.GetFiles(outputDir, ".apimark-manifest*")
                .Select(path => Path.GetFileName(path))
                .Where(name => !name.EndsWith(".tmp", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal);
            Assert.Equal([".apimark-manifest-full", ".apimark-manifest-public"], pageLists);
            var currentPages = PageNames(outputDir);

            // Act / Assert: a no-op rebuild keeps every page
            var noOpBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            Assert.True(
                noOpBuild.ExitCode == 0,
                $"no-op dotnet build failed (exit {noOpBuild.ExitCode}).\nstdout:\n{noOpBuild.Output}\nstderr:\n{noOpBuild.Error}");
            Assert.Equal(currentPages, PageNames(outputDir));

            // Arrange: the user adds a file and renames the type
            var userFile = Path.Join(outputDir, "notes.txt");
            File.WriteAllText(userFile, "user notes");
            var sourcePath = Path.Join(workDir, "SampleClass.cs");
            File.WriteAllText(
                sourcePath,
                File.ReadAllText(sourcePath).Replace("class SampleClass", "class RenamedClass", StringComparison.Ordinal));

            // Act: rebuild, then pack the result without building again
            var secondBuild = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            var pack = RunProcess(
                "dotnet",
                $"pack SampleLib.csproj --configuration Release --no-build " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" --disable-build-servers " +
                $"--output \"{packOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: both runs succeeded
            Assert.True(
                secondBuild.ExitCode == 0,
                $"second dotnet build failed (exit {secondBuild.ExitCode}).\nstdout:\n{secondBuild.Output}\nstderr:\n{secondBuild.Error}");
            Assert.True(
                pack.ExitCode == 0,
                $"dotnet pack failed (exit {pack.ExitCode}).\nstdout:\n{pack.Output}\nstderr:\n{pack.Error}");

            // Assert: no file of the old type is left (ApiMark removes the folders it empties), the new
            // type is documented by both items, and the user file stays
            var entries = Directory.GetFiles(outputDir, "*", SearchOption.AllDirectories);
            Assert.DoesNotContain(entries, path => Path.GetFileName(path).Contains("SampleClass", StringComparison.Ordinal));
            var pages = PageNames(outputDir);
            Assert.Contains(pages, name => name.Contains("RenamedClass", StringComparison.Ordinal) &&
                                           name.Contains(protectedMember, StringComparison.Ordinal));
            Assert.Equal("user notes", File.ReadAllText(userFile));

            // Assert: the package holds exactly the pages on disk and none of the page lists
            var nupkg = Directory.GetFiles(packOutputDir, "*.nupkg").FirstOrDefault();
            Assert.NotNull(nupkg);
            using var zip = ZipFile.OpenRead(nupkg);
            var packedApiEntries = zip.Entries
                .Select(e => e.FullName)
                .Where(name => name.StartsWith("api/", StringComparison.Ordinal))
                .ToList();
            Assert.DoesNotContain(packedApiEntries, name => name.StartsWith("api/.apimark-manifest", StringComparison.Ordinal));
            var packedPages = packedApiEntries
                .Where(name => name.EndsWith(".md", StringComparison.Ordinal))
                .Select(name => name["api/".Length..])
                .Order(StringComparer.Ordinal);
            Assert.Equal(pages, packedPages);
        });
    }

    /// <summary>
    ///     Validates that two <c>ApiMarkOutput</c> items whose names give the same page list (<c>Docs</c> and
    ///     <c>docs</c>) and that name one folder in two ways (relative <c>api</c> and
    ///     <c>$(MSBuildProjectDirectory)\api</c>) fail the build, each in its own run, before either writes a
    ///     page or a page list, while an unrelated item still writes its pages.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_OutputItemsWithSamePageListInOneFolder_FailBuildAndWriteNothing()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            // Arrange: two items with the same page list in one folder, and an unrelated item
            var projectPath = Path.Join(workDir, "SampleLib.csproj");
            File.WriteAllText(
                projectPath,
                File.ReadAllText(projectPath).Replace(
                    "</Project>",
                    "  <ItemGroup>\n" +
                    "    <ApiMarkOutput Include=\"Docs\" OutputDir=\"api\" />\n" +
                    "    <ApiMarkOutput Include=\"docs\" OutputDir=\"$(MSBuildProjectDirectory)" + Path.DirectorySeparatorChar + "api\" />\n" +
                    "    <ApiMarkOutput Include=\"public\" OutputDir=\"public-api\" Visibility=\"Public\" />\n" +
                    "  </ItemGroup>\n" +
                    "</Project>",
                    StringComparison.Ordinal));

            // Act: build
            var build = RunProcess(
                "dotnet",
                "build SampleLib.csproj --configuration Release --disable-build-servers",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the build fails with the conflict error, nothing is in the shared folder, and the
            // unrelated item wrote its pages and page list
            var output = build.Output + build.Error;
            Assert.True(build.ExitCode != 0, $"dotnet build should fail.\nstdout:\n{build.Output}\nstderr:\n{build.Error}");
            Assert.Contains("is also the folder", output, StringComparison.Ordinal);
            Assert.Contains(".apimark-manifest-docs", output, StringComparison.Ordinal);
            var sharedFolder = Path.Join(workDir, "api");
            Assert.True(
                !Directory.Exists(sharedFolder) || Directory.GetFileSystemEntries(sharedFolder).Length == 0,
                $"the shared folder must stay empty, but holds: {string.Join(", ", Directory.Exists(sharedFolder) ? Directory.GetFileSystemEntries(sharedFolder) : [])}");
            Assert.True(File.Exists(Path.Join(workDir, "public-api", ".apimark-manifest-public")));
            Assert.NotEmpty(PageNames(Path.Join(workDir, "public-api")));
        });
    }

    /// <summary>
    ///     Validates that <c>dotnet pack</c> leaves out only ApiMark's own page list in the root of the
    ///     output folder and the temporary file of an interrupted FileScope write, still packs a user's
    ///     files whose names merely start like a page list (also one named like the temporary page list
    ///     of an earlier ApiMark version), and packs user files whose names hold special characters
    ///     (<c>' ; % $ @ ( )</c> and spaces), in the root, in a subfolder, and in a subfolder whose own
    ///     name holds such characters, each once under its own path.
    /// </summary>
    /// <remarks>
    ///     The user files named like a page list are in the root of the folder, because NuGet itself
    ///     never packs a file whose name starts with a dot in a subfolder (warning NU5119). NuGet may
    ///     store a package entry name percent-encoded, so entry names are compared unescaped.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_PacksUserFilesNamedLikePageLists()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var packOutputDir = Path.Join(workDir, "pkg");
            Directory.CreateDirectory(packOutputDir);
            var properties =
                $"-p:ApiMarkOutputDir=\"{outputDir}\" -p:ApiMarkPackDocs=true --disable-build-servers";

            // Arrange: a build writes the pages and the page list
            var build = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release {properties}",
                workDir,
                IsolatedNuGetEnv(workDir));
            Assert.True(
                build.ExitCode == 0,
                $"dotnet build failed (exit {build.ExitCode}).\nstdout:\n{build.Output}\nstderr:\n{build.Error}");
            Assert.True(File.Exists(Path.Join(outputDir, ".apimark-manifest")));

            // Arrange: user files with names like a page list or a temporary file (ApiMark writes no
            // temporary file of its own any more), and the temporary file that a killed page or page list
            // write leaves behind (FileScope's stable pattern, Scope.IsTemporaryName)
            string[] userFiles =
            [
                ".apimark-manifest.notes.md",
                ".apimark-manifest-notes.md",
                ".apimark-manifest.bak",
                $".apimark-manifest.{Guid.NewGuid():N}.tmp",
                ".apimark-0123456789ab.tmp",
                ".fs-0123456789a.tmp",
            ];
            foreach (var userFile in userFiles)
            {
                File.WriteAllText(Path.Join(outputDir, userFile), "user notes");
            }

            string[] temporaryFiles = [".fs-0123456789ab.tmp"];
            foreach (var temporaryFile in temporaryFiles)
            {
                File.WriteAllText(Path.Join(outputDir, temporaryFile), "partial page");
            }

            // Arrange: user files whose names hold characters that MSBuild or NuGet treat specially,
            // in the root, in a plain subfolder, and in a subfolder whose own name holds them too
            string[] specialNames = ["owner's-notes.md", "notes;v2.md", "100%.md", "$x.md", "@x.md", "(x).md", "a b.md"];
            const string specialFolder = "o'x;y (z)";
            Directory.CreateDirectory(Path.Join(outputDir, "guides"));
            Directory.CreateDirectory(Path.Join(outputDir, specialFolder));
            foreach (var name in specialNames)
            {
                File.WriteAllText(Path.Join(outputDir, name), "user notes");
                File.WriteAllText(Path.Join(outputDir, "guides", name), "user notes");
                File.WriteAllText(Path.Join(outputDir, specialFolder, name), "user notes");
            }

            // Act: pack the result without building again
            var pack = RunProcess(
                "dotnet",
                $"pack SampleLib.csproj --configuration Release --no-build {properties} " +
                $"--output \"{packOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the pack succeeded
            Assert.True(
                pack.ExitCode == 0,
                $"dotnet pack failed (exit {pack.ExitCode}).\nstdout:\n{pack.Output}\nstderr:\n{pack.Error}");

            // Assert: the pages and the user files are packed; the page list and the temporary file are not
            var nupkg = Directory.GetFiles(packOutputDir, "*.nupkg").FirstOrDefault();
            Assert.NotNull(nupkg);
            using var zip = ZipFile.OpenRead(nupkg);
            var packedEntries = zip.Entries.Select(e => e.FullName).ToList();
            Assert.Contains("api/api.md", packedEntries);
            Assert.All(userFiles, userFile => Assert.Contains($"api/{userFile}", packedEntries));
            Assert.DoesNotContain("api/.apimark-manifest", packedEntries);
            Assert.All(temporaryFiles, temporaryFile => Assert.DoesNotContain($"api/{temporaryFile}", packedEntries));

            // Assert: each special name is packed once in the root, once in guides/, and once in the
            // special folder, and nowhere else (a name split at ';' would land at a second, wrong path)
            var unescapedEntries = packedEntries.Select(Uri.UnescapeDataString).ToList();
            var expectedSpecial = specialNames
                .SelectMany(name => new[] { $"api/{name}", $"api/guides/{name}", $"api/{specialFolder}/{name}" })
                .Order(StringComparer.Ordinal);
            var packedSpecial = unescapedEntries
                .Where(entry => specialNames.Any(name => entry.EndsWith(name, StringComparison.Ordinal)))
                .Order(StringComparer.Ordinal);
            Assert.Equal(expectedSpecial, packedSpecial);
        });
    }

    /// <summary>
    ///     Lists the Markdown pages under <paramref name="outputDir"/>.
    /// </summary>
    /// <param name="outputDir">The ApiMark output directory of a completed build.</param>
    /// <returns>The pages as '/'-separated paths relative to the folder, in ordinal order.</returns>
    private static List<string> PageNames(string outputDir) =>
        Directory.GetFiles(outputDir, "*.md", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(outputDir, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    ///     Validates that the <c>api/</c> documentation folder is <em>not</em> included in the
    ///     <c>.nupkg</c> when <c>ApiMarkPackDocs</c> is not set (opt-in behavior).
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_DoesNotPackDocs_ByDefault()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var packOutputDir = Path.Join(workDir, "pkg");
            Directory.CreateDirectory(packOutputDir);

            var result = RunProcess(
                "dotnet",
                $"pack SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                $"-p:ApiMarkPackDocs=false " +
                $"--output \"{packOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode == 0,
                $"dotnet pack failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");

            var nupkg = Directory.GetFiles(packOutputDir, "*.nupkg").FirstOrDefault();
            Assert.NotNull(nupkg);

            using var zip = ZipFile.OpenRead(nupkg);
            Assert.DoesNotContain(zip.Entries, e => e.FullName.StartsWith("api/"));
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkEnforceDocs</c>/<c>ApiMarkEnforceDocsSeverity</c> reach
    ///     <c>ApiMark.Tool</c> through the real <c>.targets</c>-driven package path, failing the
    ///     build when an undocumented public member is present at <c>Error</c> severity.
    /// </summary>
    /// <remarks>
    ///     This is the wiring proof that the unit-level <c>ApiMarkTaskTests</c> cannot provide:
    ///     it exercises the actual <c>DemaConsulting.ApiMark.MSBuild.targets</c> property binding,
    ///     not just <c>ApiMarkTask.BuildArguments</c> in isolation. Before the <c>.targets</c> file
    ///     forwarded these two MSBuild properties into the <c>ApiMarkTask</c> invocation, this
    ///     build would succeed regardless of the undocumented member because the enforcement flags
    ///     never reached the task.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_EnforceDocs_FailsBuildOnUndocumentedApi()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLibEnforceDocs", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                "-p:ApiMarkEnforceDocs=Public " +
                "-p:ApiMarkEnforceDocsSeverity=Error",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode != 0,
                "dotnet build unexpectedly succeeded with an undocumented public member and " +
                $"--enforce-docs-severity Error.\nstdout:\n{result.Output}\nstderr:\n{result.Error}");
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkReferencePaths</c> is auto-populated from the resolved
    ///     <c>@(ReferencePath)</c> items when the project has a real <c>PackageReference</c> and
    ///     the user has not explicitly set <c>ApiMarkReferencePaths</c>.
    /// </summary>
    /// <remarks>
    ///     This is the wiring proof that <c>ApiMarkTaskTests</c> (which only constructs
    ///     <c>ApiMarkTask</c> directly via its C# properties) cannot provide: it exercises the
    ///     actual <c>DemaConsulting.ApiMark.MSBuild.targets</c> <c>ItemGroup</c>/<c>PropertyGroup</c>
    ///     auto-harvest logic, which only runs under a real MSBuild/<c>dotnet build</c> invocation
    ///     against a project with a resolvable <c>@(ReferencePath)</c> item group. The fixture
    ///     project references a companion <c>ReferencedLib</c> project (via <c>ProjectReference</c>,
    ///     not a NuGet package) purely so that <c>@(ReferencePath)</c> is non-empty after restore
    ///     without requiring any network access. In addition to the build succeeding and
    ///     generating output, this test queries the effective <c>ApiMarkReferencePaths</c>
    ///     property value via <c>dotnet build -getProperty</c> after the build, and asserts it was
    ///     actually populated with a path pointing at the referenced <c>ReferencedLib</c> assembly
    ///     — proving the auto-harvest logic ran and picked up the expected reference, not merely
    ///     that the build did not crash.
    ///     <para>
    ///     Beyond the mechanical harvest proof above, this test also asserts that the harvested
    ///     path is actually *consumed*: the fixture's <c>SampleLib.Describable</c> type overrides
    ///     <c>ReferencedLib.ReferencedClass.Describe</c> with a bare <c>&lt;inheritdoc/&gt;</c>, so
    ///     the generated output can only contain <c>ReferencedClass.Describe</c>'s sentinel summary
    ///     text if ApiMark's cross-assembly &lt;inheritdoc/&gt; resolution actually opened and
    ///     parsed <c>ReferencedLib.xml</c> via the harvested reference path — a build that merely
    ///     harvests the path without forwarding/using it (or a regression that silently drops
    ///     external inheritdoc resolution) would produce output missing that sentinel text.
    ///     </para>
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_AutoPopulatesReferencePathsFromResolvedReferences()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLibWithReference", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{outputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode == 0,
                $"dotnet build failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");

            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                $"api.md was not created in '{outputDir}'.\nBuild output:\n{result.Output}");

            // Query the effective ApiMarkReferencePaths value the .targets file computed during
            // that build, proving the auto-harvest ItemGroup/PropertyGroup actually populated it
            // from @(ReferencePath) rather than merely not crashing.
            var propertyResult = RunProcess(
                "dotnet",
                "build SampleLib.csproj --configuration Release -t:Build -getProperty:ApiMarkReferencePaths " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                propertyResult.ExitCode == 0,
                $"dotnet build -getProperty failed (exit {propertyResult.ExitCode}).\n" +
                $"stdout:\n{propertyResult.Output}\nstderr:\n{propertyResult.Error}");

            var harvestedPaths = ExtractGetPropertyValue(propertyResult.Output, "ApiMarkReferencePaths");
            Assert.False(
                string.IsNullOrWhiteSpace(harvestedPaths),
                "ApiMarkReferencePaths was not auto-populated from @(ReferencePath); " +
                $"expected a non-empty, semicolon-separated list of DLL paths.\n{propertyResult.Output}");
            Assert.Contains(
                "ReferencedLib",
                harvestedPaths,
                StringComparison.OrdinalIgnoreCase);

            // Beyond the mechanical harvest proof above, confirm the harvested reference path
            // was actually consumed: SampleLib.Describable.Describe uses a bare <inheritdoc/>
            // targeting ReferencedLib.ReferencedClass.Describe, so this sentinel text can only
            // appear in the generated output if ApiMark's cross-assembly <inheritdoc/>
            // resolution opened and parsed ReferencedLib.xml via the harvested path. Search all
            // generated Markdown files (rather than a single known file) because the default
            // "gradual" format spreads output across per-type/per-member files.
            var generatedText = string.Join(
                '\n',
                Directory.EnumerateFiles(outputDir, "*.md", SearchOption.AllDirectories)
                    .Select(File.ReadAllText));
            Assert.Contains(
                "sentinel description used solely to verify",
                generatedText,
                StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkDisableReferencePathsHarvest=true</c> suppresses the
    ///     <c>.targets</c> file's auto-harvest of <c>@(ReferencePath)</c> into
    ///     <c>ApiMarkReferencePaths</c>, leaving it empty rather than silently repopulated.
    /// </summary>
    /// <remarks>
    ///     MSBuild cannot distinguish a property that was never set from one explicitly set to an
    ///     empty value (both evaluate to <c>'$(ApiMarkReferencePaths)' == ''</c>), so passing
    ///     <c>-p:ApiMarkReferencePaths=""</c> alone does not — and cannot — suppress auto-harvest;
    ///     the real opt-out mechanism is the dedicated <c>ApiMarkDisableReferencePathsHarvest</c>
    ///     boolean property. This test exercises that real mechanism and proves suppression by
    ///     querying the effective <c>ApiMarkReferencePaths</c> value via
    ///     <c>dotnet build -getProperty</c> and asserting it stayed empty, rather than merely
    ///     checking that the build succeeded.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_DisableReferencePathsHarvest_SuppressesAutoHarvest()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLibWithReference", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                "-p:ApiMarkDisableReferencePathsHarvest=true",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode == 0,
                $"dotnet build failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");

            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                $"api.md was not created in '{outputDir}'.\nBuild output:\n{result.Output}");

            // Query the effective ApiMarkReferencePaths value the .targets file computed during
            // that build, proving auto-harvest was actually suppressed rather than merely not
            // crashing.
            var propertyResult = RunProcess(
                "dotnet",
                "build SampleLib.csproj --configuration Release -t:Build -getProperty:ApiMarkReferencePaths " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" -p:ApiMarkDisableReferencePathsHarvest=true",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                propertyResult.ExitCode == 0,
                $"dotnet build -getProperty failed (exit {propertyResult.ExitCode}).\n" +
                $"stdout:\n{propertyResult.Output}\nstderr:\n{propertyResult.Error}");

            var effectiveValue = ExtractGetPropertyValue(propertyResult.Output, "ApiMarkReferencePaths");
            Assert.True(
                string.IsNullOrWhiteSpace(effectiveValue),
                "ApiMarkReferencePaths was auto-harvested even though " +
                $"ApiMarkDisableReferencePathsHarvest=true was set.\n{propertyResult.Output}");
        });
    }

    /// <summary>
    ///     Validates that a non-empty <c>ApiMarkReferencePaths</c> value set explicitly via a
    ///     project property survives the <c>.targets</c> file's auto-harvest logic unchanged.
    /// </summary>
    /// <remarks>
    ///     This is the wiring proof, exercised through the real <c>.targets</c> file rather than
    ///     the task in isolation, that a user-supplied non-empty <c>ApiMarkReferencePaths</c>
    ///     value is never overwritten by auto-harvesting from <c>@(ReferencePath)</c>: the
    ///     auto-harvest <c>ItemGroup</c>/<c>PropertyGroup</c> in the <c>.targets</c> file is
    ///     conditioned on <c>'$(ApiMarkReferencePaths)' == ''</c>, so a non-empty explicit value
    ///     must short-circuit that condition and reach <c>ApiMarkTask</c> unmodified. The fixture
    ///     project references a companion <c>ReferencedLib</c> project so that
    ///     <c>@(ReferencePath)</c> is non-empty and harvesting would otherwise have something to
    ///     (incorrectly) overwrite the value with.
    ///     This test asserts the effective post-build <c>ApiMarkReferencePaths</c> property value
    ///     (queried via <c>dotnet build -getProperty</c>) equals exactly the explicit value
    ///     supplied on the command line.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_ExplicitReferencePaths_NotOverwritten()
    {
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLibWithReference", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var explicitReferencePath = Path.Join(workDir, "explicit-reference.dll");
            File.WriteAllBytes(explicitReferencePath, []);

            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                $"-p:ApiMarkReferencePaths=\"{explicitReferencePath}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                result.ExitCode == 0,
                $"dotnet build failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");

            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                $"api.md was not created in '{outputDir}'.\nBuild output:\n{result.Output}");

            // Query the effective ApiMarkReferencePaths value the .targets file computed during
            // that build, proving the explicit non-empty value survived the auto-harvest
            // ItemGroup/PropertyGroup unchanged rather than merely not crashing.
            var propertyResult = RunProcess(
                "dotnet",
                "build SampleLib.csproj --configuration Release -t:Build -getProperty:ApiMarkReferencePaths " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" -p:ApiMarkReferencePaths=\"{explicitReferencePath}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                propertyResult.ExitCode == 0,
                $"dotnet build -getProperty failed (exit {propertyResult.ExitCode}).\n" +
                $"stdout:\n{propertyResult.Output}\nstderr:\n{propertyResult.Error}");

            var effectiveValue = ExtractGetPropertyValue(propertyResult.Output, "ApiMarkReferencePaths");
            Assert.Equal(explicitReferencePath, effectiveValue);
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkExternalLinks</c> set on a consuming project reaches
    ///     <c>ApiMark.Tool</c> through the packaged <c>.targets</c> file, so types from the mapped
    ///     referenced assembly render as links into its separately generated documentation.
    /// </summary>
    /// <remarks>
    ///     The fixture's <c>SampleLib.Describable</c> derives from <c>ReferencedLib.ReferencedClass</c>,
    ///     and the auto-harvested <c>ApiMarkReferencePaths</c> lets the tool resolve that assembly's
    ///     namespace layout. The mapped base URL can only appear in the generated Markdown if the
    ///     <c>.targets</c> file passed <c>ApiMarkExternalLinks</c> to the task and the task forwarded it
    ///     to the tool as <c>--external-link</c>.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_ExternalLinks_LinksReferencedTypesToMappedDocs()
    {
        // Arrange: skip when the package is absent and choose a distinctive mapped base URL
        var packagesDir = SkipIfPackageAbsent();
        const string baseUrl = "https://example.com/referenced-lib/api";

        RunInIsolation(packagesDir, "DotNet/SampleLibWithReference", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");

            // Act: build the consuming project with ReferencedLib mapped to the base URL
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" " +
                $"-p:ApiMarkExternalLinks=\"ReferencedLib={baseUrl}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the build succeeds and the generated output links into the mapped documentation
            Assert.True(
                result.ExitCode == 0,
                $"dotnet build failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");
            Assert.Contains(
                $"{baseUrl}/",
                ReadGeneratedMarkdown(outputDir),
                StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that leaving <c>ApiMarkVisibility</c> unset lets <c>ApiMark.Tool</c> apply its own
    ///     .NET default (<c>PublicAndProtected</c>) rather than a value forced by the packaged
    ///     <c>.targets</c> file, and that an explicitly set value still reaches the tool.
    /// </summary>
    /// <remarks>
    ///     The fixture's <c>SampleLib.SampleClass</c> declares the protected
    ///     <c>ProtectedSentinelValue</c> property. It is documented only when the tool's default
    ///     applies, so its presence proves the <c>.targets</c> file did not force <c>Public</c>; its
    ///     absence after a second build with <c>ApiMarkVisibility=Public</c> proves the property is
    ///     still forwarded when the project sets it.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_Visibility_UnsetKeepsToolDefaultAndSetValueIsForwarded()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();
        const string protectedMember = "ProtectedSentinelValue";

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var defaultOutputDir = Path.Join(workDir, "api-default");
            var publicOutputDir = Path.Join(workDir, "api-public");

            // Act: build once with ApiMarkVisibility unset and once with it set to Public
            var defaultResult = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{defaultOutputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));
            var publicResult = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{publicOutputDir}\" -p:ApiMarkVisibility=Public",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the unset build documents the protected member and the Public build omits it
            Assert.True(
                defaultResult.ExitCode == 0,
                $"dotnet build failed (exit {defaultResult.ExitCode}).\n" +
                $"stdout:\n{defaultResult.Output}\nstderr:\n{defaultResult.Error}");
            Assert.True(
                publicResult.ExitCode == 0,
                $"dotnet build failed (exit {publicResult.ExitCode}).\n" +
                $"stdout:\n{publicResult.Output}\nstderr:\n{publicResult.Error}");
            Assert.Contains(protectedMember, ReadGeneratedMarkdown(defaultOutputDir), StringComparison.Ordinal);
            Assert.DoesNotContain(protectedMember, ReadGeneratedMarkdown(publicOutputDir), StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that the packaged <c>.targets</c> file forwards <c>PackageVersion</c>,
    ///     <c>Version</c> and <c>ApiMarkLinkVersion</c> to the task, observed through the expanded
    ///     <c>{version}</c> token in the generated external links and the version-mismatch warning.
    /// </summary>
    /// <remarks>
    ///     The fixture sets <c>Version</c> to <c>1.0.0</c>. The first build sets
    ///     <c>PackageVersion</c> to <c>2.0.0</c>: the links use <c>2.0.0</c> (proving
    ///     <c>PackageVersion</c> arrived) and the warning names both <c>2.0.0</c> and <c>1.0.0</c>
    ///     (proving <c>Version</c> arrived). The second build also sets <c>ApiMarkLinkVersion</c> to
    ///     <c>3.0.0</c>: the links use <c>3.0.0</c> and the warning is suppressed (proving
    ///     <c>ApiMarkLinkVersion</c> arrived).
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_VersionProperties_ExpandVersionTokenAndWarnOnMismatch()
    {
        // Arrange: skip when the package is absent and map ReferencedLib to a versioned base URL
        var packagesDir = SkipIfPackageAbsent();
        const string externalLinks = "ReferencedLib=https://example.com/referenced-lib/{version}/api";
        const string mismatchWarning = "PackageVersion '2.0.0' differs from Version '1.0.0'";

        RunInIsolation(packagesDir, "DotNet/SampleLibWithReference", "SampleLib.csproj", workDir =>
        {
            var packageOutputDir = Path.Join(workDir, "api-package");
            var overrideOutputDir = Path.Join(workDir, "api-override");

            // Act: build with a differing PackageVersion, then again with an ApiMarkLinkVersion override
            var packageResult = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{packageOutputDir}\" " +
                $"-p:ApiMarkExternalLinks=\"{externalLinks}\" -p:PackageVersion=2.0.0",
                workDir,
                IsolatedNuGetEnv(workDir));
            var overrideResult = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{overrideOutputDir}\" " +
                $"-p:ApiMarkExternalLinks=\"{externalLinks}\" -p:PackageVersion=2.0.0 " +
                "-p:ApiMarkLinkVersion=3.0.0",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: PackageVersion expands the token and the mismatch with Version is warned about
            Assert.True(
                packageResult.ExitCode == 0,
                $"dotnet build failed (exit {packageResult.ExitCode}).\n" +
                $"stdout:\n{packageResult.Output}\nstderr:\n{packageResult.Error}");
            Assert.Contains(
                "https://example.com/referenced-lib/2.0.0/api/",
                ReadGeneratedMarkdown(packageOutputDir),
                StringComparison.Ordinal);
            Assert.Contains(mismatchWarning, packageResult.Output, StringComparison.Ordinal);

            // Assert: ApiMarkLinkVersion overrides the token and suppresses the warning
            Assert.True(
                overrideResult.ExitCode == 0,
                $"dotnet build failed (exit {overrideResult.ExitCode}).\n" +
                $"stdout:\n{overrideResult.Output}\nstderr:\n{overrideResult.Error}");
            Assert.Contains(
                "https://example.com/referenced-lib/3.0.0/api/",
                ReadGeneratedMarkdown(overrideOutputDir),
                StringComparison.Ordinal);
            Assert.DoesNotContain(mismatchWarning, overrideResult.Output, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkTitle</c> and <c>ApiMarkNoTitle</c> set on a consuming project reach
    ///     <c>ApiMark.Tool</c> through the packaged <c>.targets</c> file, observed through the top
    ///     heading of the generated single-file <c>api.md</c>.
    /// </summary>
    /// <remarks>
    ///     The first build sets <c>ApiMarkTitle</c>: the top heading carries that text instead of the
    ///     default <c>API Reference</c> heading, proving <c>--title</c> was forwarded. The second build
    ///     sets <c>ApiMarkNoTitle=true</c>: the top heading is left out and the <c>SampleLib</c>
    ///     namespace moves up to level 1, proving <c>--no-title</c> was forwarded.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_TitleProperties_SetOrLeaveOutTopHeading()
    {
        // Arrange: skip when the package is absent and choose a distinctive title
        var packagesDir = SkipIfPackageAbsent();
        const string title = "Sample Heading Title";

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var titleOutputDir = Path.Join(workDir, "api-title");
            var noTitleOutputDir = Path.Join(workDir, "api-no-title");

            // Act: build single-file output once with ApiMarkTitle and once with ApiMarkNoTitle
            var titleResult = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{titleOutputDir}\" -p:ApiMarkFormat=single-file " +
                $"-p:ApiMarkTitle=\"{title}\"",
                workDir,
                IsolatedNuGetEnv(workDir));
            var noTitleResult = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{noTitleOutputDir}\" -p:ApiMarkFormat=single-file " +
                "-p:ApiMarkNoTitle=true",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the titled build opens with the configured title in place of the default heading
            Assert.True(
                titleResult.ExitCode == 0,
                $"dotnet build failed (exit {titleResult.ExitCode}).\n" +
                $"stdout:\n{titleResult.Output}\nstderr:\n{titleResult.Error}");
            var titleHeadings = ReadSingleFileHeadings(titleOutputDir);
            Assert.Equal($"# {title}", titleHeadings[0]);
            Assert.Contains("## SampleLib", titleHeadings);
            Assert.DoesNotContain(titleHeadings, h => h.Contains("API Reference", StringComparison.Ordinal));

            // Assert: the untitled build leaves out the top heading and opens with the namespace
            Assert.True(
                noTitleResult.ExitCode == 0,
                $"dotnet build failed (exit {noTitleResult.ExitCode}).\n" +
                $"stdout:\n{noTitleResult.Output}\nstderr:\n{noTitleResult.Error}");
            var noTitleHeadings = ReadSingleFileHeadings(noTitleOutputDir);
            Assert.Equal("# SampleLib", noTitleHeadings[0]);
            Assert.Contains("## SampleClass", noTitleHeadings);
            Assert.DoesNotContain(noTitleHeadings, h => h.Contains("API Reference", StringComparison.Ordinal));
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkCompactMembers</c> set on a consuming project reaches
    ///     <c>ApiMark.Tool</c> through the packaged <c>.targets</c> file, observed through the members
    ///     of the generated single-file <c>api.md</c> becoming anchored bold entries.
    /// </summary>
    /// <remarks>
    ///     Default single-file output writes the <c>SampleClass.Name</c> property as a level-4 heading.
    ///     An anchored bold entry for it, with the <c>SampleClass</c> type still a level-3 heading and no
    ///     heading deeper than level 3, can only appear if the <c>.targets</c> file passed
    ///     <c>ApiMarkCompactMembers</c> to the task and the task forwarded <c>--compact-members</c>.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_CompactMembers_WritesMembersAsAnchoredEntries()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");

            // Act: build single-file output with ApiMarkCompactMembers set
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release " +
                $"-p:ApiMarkOutputDir=\"{outputDir}\" -p:ApiMarkFormat=single-file " +
                "-p:ApiMarkCompactMembers=true",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the type stays a heading, no member heading remains, and the member is an anchored entry
            Assert.True(
                result.ExitCode == 0,
                $"dotnet build failed (exit {result.ExitCode}).\nstdout:\n{result.Output}\nstderr:\n{result.Error}");
            var headings = ReadSingleFileHeadings(outputDir);
            Assert.Contains("### SampleClass", headings);
            Assert.DoesNotContain(headings, h => h.StartsWith("####", StringComparison.Ordinal));
            var markdown = File.ReadAllText(Path.Join(outputDir, "api.md"));
            Assert.Matches(@"(?m)^<a id=""[^""]+""></a>\*\*Name\*\*", markdown);
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkLibraryDescriptionFile</c> set on a consuming project makes a
    ///     package README the landing text of <c>api.md</c>, resolved against the project directory,
    ///     that the file is listed for the Visual Studio up-to-date check, and that an edit to the file
    ///     alone is picked up by the next build.
    /// </summary>
    /// <remarks>
    ///     The README sits in a folder whose name has a space and a non-ASCII letter, starts with a
    ///     byte order mark, and uses CRLF line endings. The build runs from a different working folder,
    ///     so the relative path can only resolve against the project directory. Its <c>#</c> heading
    ///     must come out as <c>##</c> below the page title, followed by a <c>## Namespaces</c> heading.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_LibraryDescriptionFile_WritesReadmeTracksAndRegenerates()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();
        const string readmeFolder = "my docs ü";

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            var readmePath = Path.Join(workDir, readmeFolder, "README.md");
            Directory.CreateDirectory(Path.GetDirectoryName(readmePath)!);
            File.WriteAllBytes(
                readmePath,
                [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("# SampleLib Package\r\n\r\nFirst landing text.\r\n\r\n## Usage\r\n\r\nCall it.\r\n")]);
            var otherDir = Path.Join(workDir, "elsewhere");
            Directory.CreateDirectory(otherDir);
            var buildArguments =
                $"build ../SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{outputDir}\" " +
                $"-p:ApiMarkLibraryDescriptionFile=\"{readmeFolder}/README.md\"";

            // Act: build from another folder
            var first = RunProcess("dotnet", buildArguments, otherDir, IsolatedNuGetEnv(workDir));

            // Assert: the README is the landing text, its headings demoted, with LF line endings only
            Assert.True(
                first.ExitCode == 0,
                $"dotnet build failed (exit {first.ExitCode}).\nstdout:\n{first.Output}\nstderr:\n{first.Error}");
            var api = File.ReadAllText(Path.Join(outputDir, "api.md"));
            Assert.Contains(
                "\n## SampleLib Package\n\nFirst landing text.\n\n### Usage\n\nCall it.\n\n## Namespaces\n",
                api,
                StringComparison.Ordinal);
            Assert.DoesNotContain('\r', api);
            Assert.DoesNotContain('\uFEFF', api);

            // Act: list the Visual Studio up-to-date check inputs of the restored project
            var items = RunProcess(
                "dotnet",
                $"msbuild SampleLib.csproj -getItem:UpToDateCheckInput -p:ApiMarkLibraryDescriptionFile=\"{readmeFolder}/README.md\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the README is one of them
            Assert.True(
                items.ExitCode == 0,
                $"dotnet msbuild -getItem failed (exit {items.ExitCode}).\nstdout:\n{items.Output}\nstderr:\n{items.Error}");
            using (var document = JsonDocument.Parse(items.Output.Trim()))
            {
                var identities = document.RootElement.GetProperty("Items").GetProperty("UpToDateCheckInput")
                    .EnumerateArray()
                    .Select(item => item.GetProperty("Identity").GetString() ?? string.Empty)
                    .ToList();
                Assert.Contains(identities, identity => identity.EndsWith("README.md", StringComparison.Ordinal));
            }

            // Act: edit only the README and build again
            File.WriteAllText(readmePath, "# SampleLib Package\n\nSecond landing text.\n");
            var second = RunProcess("dotnet", buildArguments, otherDir, IsolatedNuGetEnv(workDir));

            // Assert: the edit reached the page
            Assert.True(
                second.ExitCode == 0,
                $"dotnet build failed (exit {second.ExitCode}).\nstdout:\n{second.Output}\nstderr:\n{second.Error}");
            api = File.ReadAllText(Path.Join(outputDir, "api.md"));
            Assert.Contains("Second landing text.", api, StringComparison.Ordinal);
            Assert.DoesNotContain("First landing text.", api, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that setting both <c>ApiMarkLibraryDescription</c> and
    ///     <c>ApiMarkLibraryDescriptionFile</c> fails the build with an error naming both properties.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_LibraryDescriptionAndFile_FailBuild()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            File.WriteAllText(Path.Join(workDir, "README.md"), "# SampleLib\n");

            // Act
            var result = RunProcess(
                "dotnet",
                $"build SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{Path.Join(workDir, "api")}\" " +
                "-p:ApiMarkLibraryDescription=Inline -p:ApiMarkLibraryDescriptionFile=README.md",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert
            Assert.True(result.ExitCode != 0, $"dotnet build unexpectedly succeeded.\nstdout:\n{result.Output}");
            Assert.Contains(
                "ApiMarkLibraryDescription and ApiMarkLibraryDescriptionFile",
                result.Output + result.Error,
                StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that a long inline <c>ApiMarkLibraryDescription</c> produces MSBuild warning
    ///     <c>APIMARK001</c> without failing the build, and that <c>NoWarn</c> suppresses it.
    /// </summary>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_LongInlineDescription_WarnsWithCodeAndNoWarnSuppresses()
    {
        // Arrange: skip when the package is absent; a description one character over the limit
        var packagesDir = SkipIfPackageAbsent();
        var longDescription = new string('x', 2001);

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var buildArguments =
                $"build SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{Path.Join(workDir, "api")}\" " +
                $"-p:ApiMarkLibraryDescription={longDescription}";

            // Act: build once as is, and once with the code in NoWarn
            var warned = RunProcess("dotnet", buildArguments, workDir, IsolatedNuGetEnv(workDir));
            var suppressed = RunProcess("dotnet", buildArguments + " -p:NoWarn=APIMARK001", workDir, IsolatedNuGetEnv(workDir));

            // Assert: the first build succeeds with the coded warning
            Assert.True(
                warned.ExitCode == 0,
                $"dotnet build failed (exit {warned.ExitCode}).\nstdout:\n{warned.Output}\nstderr:\n{warned.Error}");
            Assert.Contains("warning APIMARK001", warned.Output, StringComparison.Ordinal);
            Assert.Contains("ApiMarkLibraryDescriptionFile", warned.Output, StringComparison.Ordinal);

            // Assert: the second build succeeds without it
            Assert.True(
                suppressed.ExitCode == 0,
                $"dotnet build failed (exit {suppressed.ExitCode}).\nstdout:\n{suppressed.Output}\nstderr:\n{suppressed.Error}");
            Assert.DoesNotContain("APIMARK001", suppressed.Output + suppressed.Error, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Validates that <c>ApiMarkNamespaceDocs</c> items declared in a consuming project write the
    ///     text of their Markdown files on the namespace page, resolved against the project directory,
    ///     list the files for the Visual Studio up-to-date check, give MSBuild warning <c>APIMARK002</c>
    ///     for a namespace without a page, and that an item without <c>Namespace</c> metadata fails the
    ///     build.
    /// </summary>
    /// <remarks>
    ///     The file sits in a folder whose name has a space and a non-ASCII letter, and the build runs from
    ///     a different working folder. Its <c>#</c> heading must come out as <c>##</c> below the namespace
    ///     page title, and its first paragraph is the namespace's description in <c>api.md</c>.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_DotNetProject_NamespaceDocItems_WriteNamespaceText()
    {
        // Arrange: skip when the package is absent
        var packagesDir = SkipIfPackageAbsent();
        const string docsFolder = "ns docs ü";

        RunInIsolation(packagesDir, "DotNet/SampleLib", "SampleLib.csproj", workDir =>
        {
            var outputDir = Path.Join(workDir, "api");
            Directory.CreateDirectory(Path.Join(workDir, docsFolder));
            File.WriteAllText(Path.Join(workDir, docsFolder, "SampleLib.md"), "# Samples\n\nThe sample types.\n\n## Use\n\nCall them.\n");
            File.WriteAllText(Path.Join(workDir, docsFolder, "Missing.md"), "Nothing documents this.\n");
            var projectPath = Path.Join(workDir, "SampleLib.csproj");
            var project = File.ReadAllText(projectPath);
            File.WriteAllText(
                projectPath,
                project.Replace(
                    "</Project>",
                    $"""
                      <ItemGroup>
                        <ApiMarkNamespaceDocs Include="{docsFolder}/SampleLib.md" Namespace="SampleLib" />
                        <ApiMarkNamespaceDocs Include="{docsFolder}/Missing.md" Namespace="SampleLib.Missing" />
                      </ItemGroup>
                    </Project>
                    """));
            var otherDir = Path.Join(workDir, "elsewhere");
            Directory.CreateDirectory(otherDir);
            var buildArguments = $"build ../SampleLib.csproj --configuration Release -p:ApiMarkOutputDir=\"{outputDir}\"";

            // Act: build from another folder
            var first = RunProcess("dotnet", buildArguments, otherDir, IsolatedNuGetEnv(workDir));

            // Assert: the text on the namespace page, its summary in api.md, and the coded warning
            Assert.True(
                first.ExitCode == 0,
                $"dotnet build failed (exit {first.ExitCode}).\nstdout:\n{first.Output}\nstderr:\n{first.Error}");
            var page = File.ReadAllText(Path.Join(outputDir, "SampleLib.md"));
            Assert.Contains("\n## Samples\n\nThe sample types.\n\n### Use\n\nCall them.\n\n## Types\n", page, StringComparison.Ordinal);
            Assert.Contains("| The sample types. |", File.ReadAllText(Path.Join(outputDir, "api.md")), StringComparison.Ordinal);
            Assert.Contains("warning APIMARK002", first.Output, StringComparison.Ordinal);
            Assert.Contains("'SampleLib.Missing'", first.Output, StringComparison.Ordinal);

            // Act: list the Visual Studio up-to-date check inputs
            var items = RunProcess("dotnet", "msbuild SampleLib.csproj -getItem:UpToDateCheckInput", workDir, IsolatedNuGetEnv(workDir));

            // Assert: both namespace files are among them
            Assert.True(
                items.ExitCode == 0,
                $"dotnet msbuild -getItem failed (exit {items.ExitCode}).\nstdout:\n{items.Output}\nstderr:\n{items.Error}");
            using (var document = JsonDocument.Parse(items.Output.Trim()))
            {
                var identities = document.RootElement.GetProperty("Items").GetProperty("UpToDateCheckInput")
                    .EnumerateArray()
                    .Select(item => item.GetProperty("Identity").GetString() ?? string.Empty)
                    .ToList();
                Assert.Contains(identities, identity => identity.EndsWith("SampleLib.md", StringComparison.Ordinal));
                Assert.Contains(identities, identity => identity.EndsWith("Missing.md", StringComparison.Ordinal));
            }

            // Act: drop the Namespace metadata of the second item and build again
            File.WriteAllText(projectPath, File.ReadAllText(projectPath).Replace(" Namespace=\"SampleLib.Missing\"", string.Empty));
            var second = RunProcess("dotnet", buildArguments, otherDir, IsolatedNuGetEnv(workDir));

            // Assert: the build fails, naming the item
            Assert.True(second.ExitCode != 0, $"dotnet build unexpectedly succeeded.\nstdout:\n{second.Output}");
            Assert.Contains("has no Namespace metadata", second.Output + second.Error, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Reads the ATX heading lines of the single-file <c>api.md</c> under <paramref name="outputDir"/>.
    /// </summary>
    /// <param name="outputDir">The ApiMark output directory of a completed single-file build.</param>
    /// <returns>The heading lines in document order, without trailing white space.</returns>
    private static List<string> ReadSingleFileHeadings(string outputDir)
    {
        var apiMdPath = Path.Join(outputDir, "api.md");
        Assert.True(File.Exists(apiMdPath), $"api.md was not created in '{outputDir}'.");
        return File.ReadAllLines(apiMdPath)
            .Select(line => line.TrimEnd())
            .Where(line => line.StartsWith('#'))
            .ToList();
    }

    /// <summary>
    ///     Reads and concatenates every generated Markdown file under <paramref name="outputDir"/>.
    /// </summary>
    /// <remarks>
    ///     The default <c>gradual</c> format spreads output across per-namespace and per-type files,
    ///     so assertions search all generated Markdown rather than a single known file.
    /// </remarks>
    /// <param name="outputDir">The ApiMark output directory of a completed build.</param>
    /// <returns>The text of all generated Markdown files, separated by newlines.</returns>
    private static string ReadGeneratedMarkdown(string outputDir)
    {
        Assert.True(Directory.Exists(outputDir), $"ApiMark output directory '{outputDir}' was not created.");
        return string.Join(
            '\n',
            Directory.EnumerateFiles(outputDir, "*.md", SearchOption.AllDirectories)
                .Select(File.ReadAllText));
    }

    /// <summary>
    ///     Extracts the value of a single MSBuild property from the captured stdout of a
    ///     <c>dotnet build -getProperty:{propertyName}</c> invocation.
    /// </summary>
    /// <remarks>
    ///     When exactly one property is requested, <c>dotnet build -getProperty</c> emits the raw
    ///     property value as plain text; when combined with other <c>-getProperty</c>/<c>-getItem</c>
    ///     requests it instead emits a JSON report (<c>{ "Properties": { "Name": "Value" } }</c>).
    ///     Asserting against the raw captured stdout directly (rather than through this helper) is
    ///     unreliable because it conflates the property value with the surrounding report/output
    ///     format, so every test that reads a <c>-getProperty</c> value must extract it through this
    ///     shared helper instead of trimming and asserting on the whole captured output.
    /// </remarks>
    /// <param name="capturedOutput">The captured stdout of the <c>dotnet build -getProperty</c> invocation.</param>
    /// <param name="propertyName">The MSBuild property name that was requested via <c>-getProperty</c>.</param>
    /// <returns>The extracted property value, or an empty string when the property is empty/unset.</returns>
    private static string ExtractGetPropertyValue(string capturedOutput, string propertyName)
    {
        var trimmed = capturedOutput.Trim();
        if (!trimmed.StartsWith('{'))
        {
            // Single-property requests are emitted as the raw value with no surrounding report.
            return trimmed;
        }

        using var document = JsonDocument.Parse(trimmed);
        if (document.RootElement.TryGetProperty("Properties", out var properties) &&
            properties.TryGetProperty(propertyName, out var value))
        {
            return value.GetString() ?? string.Empty;
        }

        throw new InvalidOperationException(
            $"Property '{propertyName}' was not found in the -getProperty JSON output:\n{capturedOutput}");
    }

    /// <summary>
    ///     Skips the calling test if the pre-built <c>DemaConsulting.ApiMark.MSBuild</c> package is
    ///     absent, and returns the packages directory path when present.
    /// </summary>
    private static string SkipIfPackageAbsent()
    {
        var packagesDir = ResolvePackagesDir();
        var packageExists = Directory.Exists(packagesDir) &&
                            Directory.GetFiles(packagesDir, "DemaConsulting.ApiMark.MSBuild.*.nupkg").Length > 0;
        if (!packageExists)
        {
            Assert.Skip(
                $"No DemaConsulting.ApiMark.MSBuild .nupkg found in '{packagesDir}'. " +
                "Run 'dotnet pack src/ApiMark.MSBuild/ApiMark.MSBuild.csproj' first.");
        }

        return packagesDir;
    }

    /// <summary>
    ///     Runs <paramref name="action"/> in an isolated temp directory pre-populated with the
    ///     fixture project files and a local <c>nuget.config</c>, then cleans up on exit.
    /// </summary>
    /// <remarks>
    ///     The fixture project file at <paramref name="projectFileName"/> uses a placeholder version of
    ///     <c>0.0.0</c> for the <c>DemaConsulting.ApiMark.MSBuild</c> package reference.
    ///     This method detects the actual version from the <c>.nupkg</c> filename and patches
    ///     the copy in the isolated directory so <c>dotnet restore</c> can resolve it
    ///     regardless of whether the build is a local dev build or a CI versioned build.
    /// </remarks>
    /// <param name="packagesDir">Directory containing the pre-built <c>.nupkg</c> files.</param>
    /// <param name="fixtureSubPath">
    ///     Sub-path relative to the test binary's <c>Fixtures/</c> directory (e.g.
    ///     <c>"DotNet/SampleLib"</c> or <c>"Cpp/SampleLib"</c>).
    /// </param>
    /// <param name="projectFileName">
    ///     Name of the project file within the fixture directory (e.g. <c>"SampleLib.csproj"</c> or
    ///     <c>"SampleLib.vcxproj"</c>). The package version placeholder is patched in this file.
    /// </param>
    /// <param name="action">Callback invoked with the path to the prepared work directory.</param>
    private static void RunInIsolation(string packagesDir, string fixtureSubPath, string projectFileName, Action<string> action)
    {
        var testBinDir = Path.GetDirectoryName(typeof(PackageIntegrationTests).Assembly.Location)!;
        var fixtureDir = Path.Join(testBinDir, "Fixtures", fixtureSubPath);
        var workDir = Path.Join(
            Path.GetTempPath(),
            $"apimark-pkg-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);

        try
        {
            // Copy all files and subdirectories from fixtureDir to workDir so that fixtures
            // with nested directories (e.g. the Cpp fixture's include/ subdirectory) are
            // fully available in the isolated environment.
            foreach (var file in Directory.GetFiles(fixtureDir, "*", SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(fixtureDir, file);
                var destPath = Path.Join(workDir, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                File.Copy(file, destPath);
            }

            // Detect the actual package version from the .nupkg filename and patch the
            // fixture project file so restore resolves it in both dev and CI builds.
            var nupkgPath = Directory.GetFiles(packagesDir, "DemaConsulting.ApiMark.MSBuild.*.nupkg").First();
            var packageVersion = Path.GetFileNameWithoutExtension(nupkgPath)
                .Substring("DemaConsulting.ApiMark.MSBuild.".Length);
            var projectPath = Path.Join(workDir, projectFileName);
            File.WriteAllText(
                projectPath,
                File.ReadAllText(projectPath).Replace(
                    "Include=\"DemaConsulting.ApiMark.MSBuild\" Version=\"0.0.0\"",
                    $"Include=\"DemaConsulting.ApiMark.MSBuild\" Version=\"{packageVersion}\""));

            // Write a nuget.config so NuGet restores DemaConsulting.ApiMark.MSBuild from the
            // local packages directory without reaching out to nuget.org.
            var nugetConfig = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="local" value="{packagesDir}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """;
            File.WriteAllText(Path.Join(workDir, "nuget.config"), nugetConfig);

            action(workDir);
        }
        finally
        {
            if (Directory.Exists(workDir))
            {
                Directory.Delete(workDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that a C++ vcxproj referencing the <c>DemaConsulting.ApiMark.MSBuild</c> NuGet
    ///     package generates <c>api.md</c> automatically when <c>msbuild.exe</c> runs.
    /// </summary>
    /// <remarks>
    ///     This test is skipped on non-Windows platforms and when MSBuild with C++ tools is not
    ///     installed. It exercises the complete package-consumption path via a real msbuild.exe
    ///     invocation: NuGet restore, C++ targets import, and out-of-process tool spawn.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_AutoDocumentsOnBuild()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.Skip("vcxproj integration tests only run on Windows.");
        }

        var packagesDir = SkipIfPackageAbsent();

        var msbuildExe = FindMsBuildExe();
        if (msbuildExe == null)
        {
            Assert.Skip("MSBuild with C++ tools (VC.Tools.x86.x64) not found; skipping vcxproj test.");
        }

        // Arrange / Act / Assert: run restore as a separate msbuild pass so that the
        // NuGet-generated .g.targets is on disk before the Build evaluation begins.
        // A single /t:restore;Build invocation evaluates the project once — before restore
        // creates obj\*.nuget.g.targets — so the Condition="Exists(...)" import fires false
        // and the ApiMark targets are never loaded. Two separate invocations ensure that the
        // generated file exists when the project is re-evaluated for the Build pass.
        RunInIsolation(packagesDir, "Cpp/SampleLib", "SampleLib.vcxproj", workDir =>
        {
            // Restore pass: generates obj\SampleLib.vcxproj.nuget.g.targets on disk
            var restoreResult = RunProcess(
                msbuildExe,
                "SampleLib.vcxproj /t:restore",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                restoreResult.ExitCode == 0,
                $"msbuild restore failed (exit {restoreResult.ExitCode}).\nstdout:\n{restoreResult.Output}\nstderr:\n{restoreResult.Error}");

            var outputDir = Path.Join(workDir, "api");

            // Build pass: re-evaluates the project so Exists(...) picks up the generated
            // targets file and the AfterTargets="Build" hook runs ApiMark documentation generation
            var buildResult = RunProcess(
                msbuildExe,
                $"SampleLib.vcxproj /t:Build /p:Configuration=Release /p:Platform=x64 /p:ApiMarkOutputDir=\"{outputDir}\"",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                buildResult.ExitCode == 0,
                $"msbuild build failed (exit {buildResult.ExitCode}).\nstdout:\n{buildResult.Output}\nstderr:\n{buildResult.Error}");

            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                $"api.md was not created in '{outputDir}'.\nBuild output:\n{buildResult.Output}");
        });
    }

    /// <summary>
    ///     Validates that the <c>ApiMarkClangArgs</c> property set on a C++ vcxproj build reaches
    ///     clang through the <c>DemaConsulting.ApiMark.MSBuild</c> package, so a declaration that
    ///     exists only under a clang-argument define is documented.
    /// </summary>
    /// <remarks>
    ///     This is the wiring proof that <c>ApiMarkTaskTests</c> (which sets the task property
    ///     directly) cannot provide: it exercises the packed <c>.targets</c> file binding
    ///     <c>$(ApiMarkClangArgs)</c> to the task. The fixture's <c>SampleLib::ClangArgProbe</c>
    ///     class is guarded by <c>#ifdef X_CLANG_ARG_PROBE</c>, so it can only appear in the
    ///     generated documentation when <c>-DX_CLANG_ARG_PROBE</c> passed from the MSBuild
    ///     property through the task and the tool's <c>--clang-arg</c> option to clang. The test is
    ///     skipped on non-Windows platforms and when MSBuild with C++ tools is not installed.
    /// </remarks>
    [Fact]
    public void ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_ClangArgs_ReachClang()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.Skip("vcxproj integration tests only run on Windows.");
        }

        var packagesDir = SkipIfPackageAbsent();

        var msbuildExe = FindMsBuildExe();
        if (msbuildExe == null)
        {
            Assert.Skip("MSBuild with C++ tools (VC.Tools.x86.x64) not found; skipping vcxproj test.");
        }

        RunInIsolation(packagesDir, "Cpp/SampleLib", "SampleLib.vcxproj", workDir =>
        {
            // Arrange: restore as a separate msbuild pass so the NuGet-generated .g.targets that
            // imports the ApiMark targets is on disk before the Build evaluation begins
            var restoreResult = RunProcess(
                msbuildExe,
                "SampleLib.vcxproj /t:restore",
                workDir,
                IsolatedNuGetEnv(workDir));

            Assert.True(
                restoreResult.ExitCode == 0,
                $"msbuild restore failed (exit {restoreResult.ExitCode}).\nstdout:\n{restoreResult.Output}\nstderr:\n{restoreResult.Error}");

            var outputDir = Path.Join(workDir, "api");

            // Act: build with ApiMarkClangArgs defining the macro that enables the probe class
            var buildResult = RunProcess(
                msbuildExe,
                "SampleLib.vcxproj /t:Build /p:Configuration=Release /p:Platform=x64 " +
                $"/p:ApiMarkOutputDir=\"{outputDir}\" " +
                "/p:ApiMarkClangArgs=-DX_CLANG_ARG_PROBE",
                workDir,
                IsolatedNuGetEnv(workDir));

            // Assert: the build succeeds and the generated documentation includes the probe class
            Assert.True(
                buildResult.ExitCode == 0,
                $"msbuild build failed (exit {buildResult.ExitCode}).\nstdout:\n{buildResult.Output}\nstderr:\n{buildResult.Error}");

            Assert.True(
                Directory.Exists(outputDir),
                $"Output directory '{outputDir}' was not created.\nBuild output:\n{buildResult.Output}");

            var documentsProbe = Directory
                .GetFiles(outputDir, "*.md", SearchOption.AllDirectories)
                .Any(file => File.ReadAllText(file).Contains("ClangArgProbe", StringComparison.Ordinal));
            Assert.True(
                documentsProbe,
                "The generated documentation does not mention ClangArgProbe, so ApiMarkClangArgs did not " +
                $"reach clang.\nBuild output:\n{buildResult.Output}");
        });
    }

    /// <summary>
    ///     Locates <c>msbuild.exe</c> with C++ tools via vswhere, returning null when not found.
    /// </summary>
    /// <remarks>
    ///     Uses vswhere to query for a Visual Studio installation that includes
    ///     <c>Microsoft.VisualStudio.Component.VC.Tools.x86.x64</c>, then resolves the
    ///     MSBuild executable path within that installation. Returns the first valid match when
    ///     vswhere reports multiple results.
    /// </remarks>
    /// <returns>
    ///     Absolute path to <c>MSBuild.exe</c>, or <c>null</c> if vswhere is absent or no
    ///     matching installation exists.
    /// </returns>
    private static string? FindMsBuildExe()
    {
        var vsWherePath = Path.Join(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Microsoft Visual Studio", "Installer", "vswhere.exe");

        if (!File.Exists(vsWherePath))
        {
            return null;
        }

        var psi = new ProcessStartInfo(vsWherePath)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-latest");
        psi.ArgumentList.Add("-requires");
        psi.ArgumentList.Add("Microsoft.VisualStudio.Component.VC.Tools.x86.x64");
        psi.ArgumentList.Add("-find");
        psi.ArgumentList.Add(@"MSBuild\**\Bin\MSBuild.exe");

        using var process = Process.Start(psi);
        if (process == null)
        {
            return null;
        }

        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();

        // vswhere -find may return multiple matches; take the first valid one
        var msbuildPath = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .FirstOrDefault(File.Exists);

        return msbuildPath;
    }

    /// <summary>
    ///     Returns extra environment variables that redirect the NuGet global package cache into
    ///     the isolated work directory, preventing stale cached versions of the package under test
    ///     from shadowing the freshly-packed <c>.nupkg</c>, and that stop MSBuild from leaving
    ///     reusable worker nodes or a build server running after the build.
    /// </summary>
    /// <remarks>
    ///     A lingering MSBuild node keeps the packed <c>ApiMark.MSBuild.dll</c> task assembly loaded,
    ///     and Windows then refuses to delete the work directory (access denied) when the test cleans up.
    /// </remarks>
    private static Dictionary<string, string> IsolatedNuGetEnv(string workDir) =>
        new()
        {
            ["NUGET_PACKAGES"] = Path.Join(workDir, "nuget-packages"),
            ["MSBUILDDISABLENODEREUSE"] = "1",
            ["MSBUILDUSESERVER"] = "0"
        };

    /// <summary>
    ///     Resolves the directory containing the pre-built <c>DemaConsulting.ApiMark.MSBuild</c>
    ///     NuGet package.
    /// </summary>
    /// <remarks>
    ///     Checks <c>APIMARK_TEST_PACKAGES_DIR</c> first (set by the build script) and falls back
    ///     to navigating from the test binary up to the repository <c>test/packages/</c> directory.
    /// </remarks>
    /// <returns>The absolute path to the packages directory (may or may not exist).</returns>
    internal static string ResolvePackagesDir()
    {
        var fromEnv = Environment.GetEnvironmentVariable("APIMARK_TEST_PACKAGES_DIR");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return Path.GetFullPath(fromEnv);
        }

        // Navigate from bin/[Config]/net10.0 up 4 levels to test/, then into packages/
        var testBinDir = Path.GetDirectoryName(typeof(PackageIntegrationTests).Assembly.Location)!;
        return Path.GetFullPath(Path.Join(testBinDir, "..", "..", "..", "..", "packages"));
    }

    /// <summary>
    ///     Runs an external process and captures its stdout, stderr, and exit code.
    /// </summary>
    private static (string Output, string Error, int ExitCode) RunProcess(
        string executable,
        string arguments,
        string workingDirectory,
        Dictionary<string, string>? extraEnvironment = null)
    {
        var psi = new ProcessStartInfo(executable, arguments)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        if (extraEnvironment != null)
        {
            foreach (var (key, value) in extraEnvironment)
            {
                psi.Environment[key] = value;
            }
        }

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start process: {executable}");

        // Read both streams concurrently before waiting for exit to prevent deadlock:
        // reading one stream synchronously while the process blocks writing to the other
        // would deadlock when either output buffer fills. Async reads drain both buffers in parallel.
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();

        var output = outputTask.GetAwaiter().GetResult();
        var error = errorTask.GetAwaiter().GetResult();

        return (output, error, process.ExitCode);
    }
}
