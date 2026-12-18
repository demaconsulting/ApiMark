using ApiMark.Core;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies on-disk case normalization for <see cref="PathHelpers"/>.
/// </summary>
public sealed class PathHelpersTests
{
    /// <summary>
    ///     Creates a new, uniquely-named temporary directory on disk for a test to populate.
    /// </summary>
    /// <returns>The full path of the newly created temporary directory.</returns>
    private static string CreateTempDirectory()
    {
        var dir = Path.Join(Path.GetTempPath(), "ApiMarkPathHelpersTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    ///     Validates that <see cref="PathHelpers.NormalizeCase"/> resolves a
    ///     differently-cased input path to the real, on-disk casing of an existing directory and
    ///     file, regardless of the current platform or file system's own case sensitivity — the
    ///     normalization is driven entirely by looking up the actual directory entries, not by any
    ///     platform assumption.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_ExistingPathWithDifferentCaseInput_ResolvesToActualOnDiskCasing()
    {
        // Arrange: create a directory and file with a known, specific mixed-case spelling.
        var root = CreateTempDirectory();
        try
        {
            var actualSubDir = Path.Join(root, "MyLib");
            Directory.CreateDirectory(actualSubDir);
            var actualFilePath = Path.Join(actualSubDir, "Foo.dll");
            File.WriteAllBytes(actualFilePath, []);

            // Act: normalize an input path that names the same file but with different casing on
            // both the directory and file-name segments.
            var differentlyCasedInput = Path.Join(root, "MYLIB", "FOO.DLL");
            var normalized = PathHelpers.NormalizeCase(differentlyCasedInput);

            // Assert: the normalized result matches the real on-disk casing exactly, not the
            // differently-cased input.
            Assert.Equal(actualFilePath, normalized, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <see cref="PathHelpers.NormalizeCase"/> canonicalizes a
    ///     Windows drive-letter root prefix so that two differently-cased spellings of the same
    ///     drive (e.g. <c>c:\...</c> and <c>C:\...</c>) normalize to an identical result — closing
    ///     a gap where the root prefix, unlike every subsequent segment, cannot be resolved via a
    ///     directory-entry lookup and was previously preserved verbatim, breaking the
    ///     documented at-most-once/deduplication guarantee for two spellings of the same root.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_DifferentlyCasedDriveLetterRoot_ProducesIdenticalResult()
    {
        var root = CreateTempDirectory();
        try
        {
            var actualFilePath = Path.Join(root, "Foo.dll");
            File.WriteAllBytes(actualFilePath, []);

            // This scenario only applies on platforms with a drive-letter root (Windows); on
            // other platforms Path.GetPathRoot returns "/" and there is no drive letter to vary.
            var rootPrefix = Path.GetPathRoot(actualFilePath) ?? string.Empty;
            if (rootPrefix.Length is not (2 or 3) || rootPrefix[1] != ':')
            {
                return;
            }

            var lowerCasedInput = char.ToLowerInvariant(actualFilePath[0]) + actualFilePath[1..];
            var upperCasedInput = char.ToUpperInvariant(actualFilePath[0]) + actualFilePath[1..];

            var normalizedLower = PathHelpers.NormalizeCase(lowerCasedInput);
            var normalizedUpper = PathHelpers.NormalizeCase(upperCasedInput);

            // Assert: both spellings of the drive letter normalize to the exact same string, so
            // downstream Ordinal comparison correctly treats them as the same file.
            Assert.Equal(normalizedUpper, normalizedLower, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that two differently-cased input paths naming the SAME real, existing file
    ///     normalize to an identical result, proving they can be safely compared with a
    ///     case-sensitive comparer after normalization.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_TwoCaseVariantsOfSamePath_ProduceIdenticalResult()
    {
        var root = CreateTempDirectory();
        try
        {
            var actualSubDir = Path.Join(root, "Lib");
            Directory.CreateDirectory(actualSubDir);
            var actualFilePath = Path.Join(actualSubDir, "Foo.dll");
            File.WriteAllBytes(actualFilePath, []);

            var normalizedLower = PathHelpers.NormalizeCase(Path.Join(root, "lib", "foo.dll"));
            var normalizedUpper = PathHelpers.NormalizeCase(Path.Join(root, "LIB", "FOO.DLL"));

            Assert.Equal(normalizedLower, normalizedUpper, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that <see cref="PathHelpers.NormalizeCase"/> falls back to the
    ///     caller-supplied casing for segments that do not exist on disk (e.g. a reference path
    ///     that does not resolve to a real file), rather than throwing.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_NonExistentPath_PreservesSuppliedCasing()
    {
        var root = CreateTempDirectory();
        try
        {
            var nonExistentPath = Path.Join(root, "DoesNotExist", "Missing.dll");

            var normalized = PathHelpers.NormalizeCase(nonExistentPath);

            Assert.Equal(nonExistentPath, normalized, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that when two entries coexist in the same directory differing only by case
    ///     (possible on a case-sensitive file system), <see cref="PathHelpers.NormalizeCase"/>
    ///     prefers the exact (ordinal) match over an incidental case-insensitive one, rather than
    ///     letting unspecified directory-enumeration order decide which entry "wins".
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_CaseSensitiveFileSystemWithBothCasings_PrefersExactMatch()
    {
        var root = CreateTempDirectory();
        try
        {
            var lower = Path.Join(root, "foo.dll");
            var upper = Path.Join(root, "Foo.dll");
            File.WriteAllBytes(lower, []);
            File.WriteAllBytes(upper, []);

            // On a case-insensitive file system, the second write overwrites the same physical
            // file as the first, leaving only one directory entry — this scenario cannot be
            // exercised there, so skip rather than assert something meaningless.
            if (Directory.EnumerateFileSystemEntries(root).Count() < 2)
            {
                return;
            }

            // Act: request the path spelled exactly as the entry actually named "Foo.dll"
            var normalized = PathHelpers.NormalizeCase(upper);

            // Assert: the exact match is returned regardless of enumeration order
            Assert.Equal(upper, normalized, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that when two entries coexist in the same directory differing only by case
    ///     (possible on a case-sensitive file system) and the supplied segment matches neither one
    ///     exactly (a third casing), <see cref="PathHelpers.NormalizeCase"/> refuses to
    ///     guess which of the two coexisting entries was meant — preserving the as-supplied casing
    ///     — rather than letting unspecified directory-enumeration order silently pick one.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_CaseSensitiveFileSystemWithBothCasings_AmbiguousThirdCasing_PreservesSuppliedCasing()
    {
        var root = CreateTempDirectory();
        try
        {
            var lower = Path.Join(root, "foo.dll");
            var upper = Path.Join(root, "Foo.dll");
            File.WriteAllBytes(lower, []);
            File.WriteAllBytes(upper, []);

            // On a case-insensitive file system, the second write overwrites the same physical
            // file as the first, leaving only one directory entry — this scenario cannot be
            // exercised there, so skip rather than assert something meaningless.
            if (Directory.EnumerateFileSystemEntries(root).Count() < 2)
            {
                return;
            }

            // Act: request a third casing that matches neither coexisting entry exactly
            var thirdCasing = Path.Join(root, "FOO.dll");
            var normalized = PathHelpers.NormalizeCase(thirdCasing);

            // Assert: neither coexisting entry is guessed at; the supplied casing is preserved
            Assert.Equal(thirdCasing, normalized, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that a caller-supplied <c>directoryEntryCache</c> dictionary, shared across
    ///     multiple <see cref="PathHelpers.NormalizeCase"/> calls for paths under the
    ///     same ancestor directory, still resolves each path correctly — proving the cache reuse
    ///     added to avoid redundant directory enumeration does not corrupt results for a second,
    ///     differently-named file once the shared ancestor directory's entries are cached.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCase_WithSharedDirectoryEntryCache_ResolvesMultipleSiblingPaths()
    {
        var root = CreateTempDirectory();
        try
        {
            var actualSubDir = Path.Join(root, "Shared");
            Directory.CreateDirectory(actualSubDir);
            var fileA = Path.Join(actualSubDir, "A.dll");
            var fileB = Path.Join(actualSubDir, "B.dll");
            File.WriteAllBytes(fileA, []);
            File.WriteAllBytes(fileB, []);

            var cache = new Dictionary<string, string[]>(PathHelpers.Comparer);
            var normalizedA = PathHelpers.NormalizeCase(Path.Join(root, "SHARED", "a.dll"), cache);
            var normalizedB = PathHelpers.NormalizeCase(Path.Join(root, "SHARED", "b.dll"), cache);

            Assert.Equal(fileA, normalizedA, StringComparer.Ordinal);
            Assert.Equal(fileB, normalizedB, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Regression test proving that <see cref="PathHelpers.NormalizeCaseDirectory"/> does not
    ///     corrupt a bare drive-letter root (e.g. <c>C:\</c> on Windows) into an ambiguous
    ///     drive-relative reference. A naive <c>NormalizeCase(path).TrimEnd(separator) +
    ///     separator</c> composition would strip the drive root's own trailing separator down to
    ///     <c>"C:"</c> before normalizing, and re-resolving that trimmed form via
    ///     <see cref="Path.GetFullPath(string)"/> silently resolves it against the current
    ///     directory on that drive instead of the drive's actual root directory.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCaseDirectory_DriveLetterRoot_DoesNotResolveToCurrentDirectory()
    {
        var driveRoot = Path.GetPathRoot(Directory.GetCurrentDirectory()) ?? string.Empty;

        // This scenario only applies on platforms with a drive-letter root (Windows); on other
        // platforms Path.GetPathRoot returns "/" and there is no ambiguous drive-relative form.
        if (driveRoot.Length is not (2 or 3) || driveRoot[1] != ':')
        {
            return;
        }

        var result = PathHelpers.NormalizeCaseDirectory(driveRoot);

        // Assert: the result is the drive root itself (with exactly one trailing separator), not
        // silently resolved against the current directory on that drive.
        Assert.Equal(
            char.ToUpperInvariant(driveRoot[0]) + ":" + Path.DirectorySeparatorChar,
            result,
            StringComparer.Ordinal);
        Assert.NotEqual(Directory.GetCurrentDirectory() + Path.DirectorySeparatorChar, result, StringComparer.Ordinal);
    }

    /// <summary>
    ///     Verifies that <see cref="PathHelpers.NormalizeCaseDirectory"/> always returns a path
    ///     ending with exactly one directory separator, for both a bare root and a subdirectory
    ///     several levels below it — proving callers can safely use the result as a
    ///     <see cref="string.StartsWith(string, StringComparison)"/> prefix without needing to
    ///     re-derive or re-append a separator themselves.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCaseDirectory_SubdirectoryPath_ProducesExactlyOneTrailingSeparator()
    {
        var root = CreateTempDirectory();
        try
        {
            var actualSubDir = Path.Join(root, "Lib", "Include");
            Directory.CreateDirectory(actualSubDir);

            // Supply the subdirectory without a trailing separator.
            var result = PathHelpers.NormalizeCaseDirectory(actualSubDir);

            Assert.Equal(actualSubDir + Path.DirectorySeparatorChar, result, StringComparer.Ordinal);
            Assert.Equal(1, result.Length - result.TrimEnd(Path.DirectorySeparatorChar).Length);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Verifies that <see cref="PathHelpers.NormalizeCaseDirectory"/> does not append a
    ///     second trailing separator when the input already ends with one.
    /// </summary>
    [Fact]
    public void PathHelpers_NormalizeCaseDirectory_InputAlreadyHasTrailingSeparator_DoesNotDoubleSeparator()
    {
        var root = CreateTempDirectory();
        try
        {
            var actualSubDir = Path.Join(root, "Lib");
            Directory.CreateDirectory(actualSubDir);

            var result = PathHelpers.NormalizeCaseDirectory(actualSubDir + Path.DirectorySeparatorChar);

            Assert.Equal(actualSubDir + Path.DirectorySeparatorChar, result, StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
