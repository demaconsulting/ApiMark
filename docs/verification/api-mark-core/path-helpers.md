## PathHelpers

### Verification Approach

PathHelpers is verified with unit tests in `test/ApiMark.Core.Tests/PathHelpersTests.cs`.
The tests call the real implementation directly and cover on-disk case normalization.
`NormalizeCase`, `NormalizeCaseDirectory`, and `Comparer` are `public` so they can be called
directly from `ApiMark.DotNet` (`DotNetGenerator`, `ExternalXmlDocResolver`) and `ApiMark.Cpp`.
The containment of output paths and the creation of output folders, which this unit provided
before, are verified through the FileScope Shared Package (see *FileScope Verification*).

### Test Environment

N/A - standard test environment using the .NET test runner is sufficient. Some
`NormalizeCase` scenarios that require two directory entries differing only by case to
coexist (exercising the ambiguous-fallback and exact-match-preference behavior) can only
run to full effect on a case-sensitive file system; on a case-insensitive file system the
second write overwrites the same physical entry as the first, so those tests detect this
at run time and skip the assertion rather than exercising a scenario the file system
cannot represent.

### Acceptance Criteria

- All `PathHelpersTests` test cases pass with zero failures.
- `NormalizeCase` resolves a differently-cased input path to the real on-disk casing of
  an existing file/directory, for both leaf and intermediate segments.
- `NormalizeCase` canonicalizes a Windows drive-letter root prefix so two differently
  cased spellings of the same drive normalize identically.
- `NormalizeCase` falls back to the caller-supplied casing for segments that do not
  exist on disk, rather than throwing.
- `NormalizeCase` prefers an exact (ordinal) match over an incidental case-insensitive
  one when two entries differing only by case coexist in the same directory.
- `NormalizeCase` preserves the caller-supplied casing (refuses to guess) when a
  supplied segment matches neither of two coexisting, differently-cased entries exactly.
- `NormalizeCase` correctly resolves multiple sibling paths when a caller-supplied
  `directoryEntryCache` is shared across calls.
- `NormalizeCaseDirectory` normalizes a bare filesystem root (e.g. a drive letter root)
  to its actual on-disk casing without corrupting it into a drive-relative or empty
  path, and the result is not equal to the current working directory.
- `NormalizeCaseDirectory` returns a normal subdirectory path with exactly one trailing
  directory separator.
- `NormalizeCaseDirectory` does not double the trailing separator when the input path
  already ends with one.

### Test Scenarios

**PathHelpers_NormalizeCase_ExistingPathWithDifferentCaseInput_ResolvesToActualOnDiskCasing**:
Verifies that a differently-cased input path resolves to the real on-disk casing of both
an intermediate directory segment and the leaf file segment.

**PathHelpers_NormalizeCase_DifferentlyCasedDriveLetterRoot_ProducesIdenticalResult**:
Verifies that two differently-cased spellings of the same Windows drive-letter root
normalize to an identical result (skipped on platforms without a drive-letter root).

**PathHelpers_NormalizeCase_TwoCaseVariantsOfSamePath_ProduceIdenticalResult**: Verifies
that two differently-cased input paths naming the same real file normalize to an
identical result, proving they can be safely compared with a case-sensitive comparer
afterward.

**PathHelpers_NormalizeCase_NonExistentPath_PreservesSuppliedCasing**: Verifies that a
path that does not resolve to a real file preserves the caller-supplied casing rather
than throwing.

**PathHelpers_NormalizeCase_CaseSensitiveFileSystemWithBothCasings_PrefersExactMatch**:
Verifies that when two entries differing only by case coexist (case-sensitive file
systems only), an exact match is always preferred over an incidental case-insensitive
one, regardless of directory-enumeration order.

**PathHelpers_NormalizeCase_CaseSensitiveFileSystemWithBothCasings_AmbiguousThirdCasing_PreservesSuppliedCasing**:
Verifies that when two entries differing only by case coexist and the supplied segment
matches neither exactly, the caller-supplied casing is preserved rather than guessing.

**PathHelpers_NormalizeCase_WithSharedDirectoryEntryCache_ResolvesMultipleSiblingPaths**:
Verifies that a caller-supplied `directoryEntryCache`, shared across multiple
`NormalizeCase` calls for paths under the same ancestor directory, still resolves each
path correctly.

**PathHelpers_NormalizeCaseDirectory_DriveLetterRoot_DoesNotResolveToCurrentDirectory**:
Verifies that normalizing a bare drive-letter root (e.g. `C:\`) produces the drive root
in uppercase with its trailing separator intact, and specifically does not resolve to
the current working directory the way a manual trim-then-`Path.GetFullPath` composition
would. Skipped when the platform-appropriate drive-letter root does not exist.

**PathHelpers_NormalizeCaseDirectory_SubdirectoryPath_ProducesExactlyOneTrailingSeparator**:
Verifies that normalizing an ordinary existing subdirectory produces a result with
exactly one trailing directory separator.

**PathHelpers_NormalizeCaseDirectory_InputAlreadyHasTrailingSeparator_DoesNotDoubleSeparator**:
Verifies that normalizing a path that already ends with a directory separator does not
produce a doubled separator in the result.
