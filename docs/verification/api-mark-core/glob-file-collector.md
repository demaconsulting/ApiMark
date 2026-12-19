## GlobFileCollector

### Verification Approach

`GlobFileCollector` is verified through direct unit tests that create an isolated
FileScope `ScratchDirectory` per test, populate it with files, folders, and links,
invoke `Collect`, `CollectBelow`, or `GetReadRoots`, and assert on the returned
list and on the warnings written to an `InMemoryContext`. The real FileScope package
is used, not a stand-in, so the tests also verify the glob features GlobFileCollector
relies on. The scratch folder is removed after each test without following links, so a
link loop left in it cannot break the cleanup.

### Test Environment

Folder links are created with `ScratchDirectory.TryCreateLink`: a junction on Windows,
which needs no privilege, and a symbolic link elsewhere. A test that needs a kind of
link the machine cannot create is skipped, or fails when `FILESCOPE_REQUIRE_LINKS=1`
is set, as in CI. Hard links need no privilege. Symbolic links to files are created only
where the machine allows it (on Windows, with Developer Mode or the symbolic-link
privilege); otherwise the test is skipped, or fails under `FILESCOPE_REQUIRE_LINKS=1`.
Expected real folders are found through a trusted FileScope scope, so short 8.3 names,
on-disk case, and the macOS `/private` prefix of the temporary folder do not affect the
comparison. Tests use isolated scratch folders so they are safe to run in
parallel. The Windows-only scenarios (the drive-root pattern, and a pattern folder spelled in
another case) are skipped on other platforms.

### Acceptance Criteria

- All `GlobFileCollector` test cases pass with zero failures.
- Empty pattern list returns an empty result.
- Relative patterns are resolved against the supplied working directory.
- Bare-star patterns (`**/*`) apply language-extension filtering.
- Explicit-extension patterns (`**/*.vhd`) select only that extension.
- Absolute patterns are supported and ignore the working directory.
- Absolute patterns with no glob metacharacters are treated as literal file paths
  and select exactly the named file when it exists and has a matching extension; one of
  another language is ignored, also when it does not exist, unless it names a folder.
- `!`-prefixed exclusion patterns remove matching files from the result.
- Patterns with a wildcard whose folder does not exist return an empty result without
  throwing.
- An include pattern without wildcards that names a missing file throws
  `FileNotFoundException` naming each such pattern once, as written, with its full path when
  that differs from the pattern; an exclusion of a missing file is ignored.
- An include pattern without wildcards that names a folder (relative, outside the working
  folder, or absolute) throws `FileNotFoundException` naming it, its full path, and the
  pattern that selects its files; an exclusion that names a folder is ignored.
- A file reached under two names (through a folder link and its real folder, by `Collect` or
  `CollectBelow`, or through two hard links) is returned once, under the name that sorts first,
  without a warning; a name that is itself a symbolic link gives way to another name of the file.
- Overlapping patterns produce a deduplicated, sorted result, in the ordinal order of the
  forward-slash form whatever the order of the patterns.
- The last matching pattern decides; an include after an exclusion brings a file back.
- Include patterns ending in `*` or `**` select only language files; exclusions remove
  every file they match.
- Names from the first wildcard on match ignoring case; `?` and `[ab]` match one character.
- A folder link found while searching is not searched and is named, in its on-disk case, in
  exactly one warning; a link loop returns each file once; a link named in a pattern's folder
  part is searched.
- `CollectBelow` takes folder names literally, searches a folder that is itself a link, and
  warns once about a link below folders that overlap.
- `GetReadRoots` returns the real folders of the files that are not links, each once. A file
  link adds no folder. A file named through a linked folder gives the real target folder, and a
  hard link gives its own folder. A folder whose pattern an exclusion emptied, or that an ignored
  pattern names, is not returned. Null or relative files throw.
- An invalid pattern throws `ArgumentException` naming it.
- `Collect` throws `ArgumentNullException` for null `patterns`, `languageExtensions`,
  `workingDirectory`, or `context`.

### Test Scenarios

**Empty patterns return empty list**: Verifies that invoking `Collect` with an
empty pattern list returns an empty result without accessing the filesystem.
Tested by `GlobFileCollector_Collect_EmptyPatterns_ReturnsEmptyList`.

**Relative `**/*.vhd` pattern finds `.vhd` files**: Verifies that a relative
explicit-extension pattern locates `.vhd` files under the working directory
and excludes files with other extensions. Tested by
`GlobFileCollector_Collect_RelativeVhdPattern_FindsVhdFiles`.

**Bare-star pattern with VHDL extensions selects `.vhd` and `.vhdl` only**:
Verifies that a `**/*` pattern triggers language-extension inference and
returns both `.vhd` and `.vhdl` files while excluding files with other
extensions (e.g. `.txt`). Tested by
`GlobFileCollector_Collect_BareStarWithVhdlExtensions_FiltersToVhdlOnly`.

**Absolute pattern finds files outside the working directory**: Verifies that
an absolute path pattern (e.g. `{tempDir}/**/*.vhd`) locates files correctly
regardless of the supplied working directory. Tested by
`GlobFileCollector_Collect_AbsolutePattern_FindsFiles`.

**Exclusion pattern removes matched files**: Verifies that a `!`-prefixed
pattern removes matching files from the accumulated inclusion result, so that
`["**/*.vhd", "!test/**/*.vhd"]` returns only files outside the `test/`
subtree. Tested by
`GlobFileCollector_Collect_ExclusionPattern_RemovesMatchedFiles`.

**Non-existent root returns empty without throwing**: Verifies that a pattern
whose root directory does not exist is silently skipped and contributes no
files, with no exception raised. Tested by
`GlobFileCollector_Collect_NonExistentRoot_ReturnsEmptyWithoutThrowing`.

**Missing file named without wildcards is an error**: Verifies that `["src/*.vhd",
"src/typo.vhd"]`, with only `src/a.vhd` present, throws `FileNotFoundException` whose message
names `'src/typo.vhd'` and its full path, and whose `FileName` is that full path. Tested by
`GlobFileCollector_Collect_MissingLiteralFile_ThrowsFileNotFoundExceptionNamingIt`.

**Several missing files are named once each**: Verifies that `["a_missing.vhd",
"gone_folder/b_missing.vhd", "a_missing.vhd"]` throws one `FileNotFoundException` naming both
patterns, the one in a missing folder included, and the repeated one only once. Tested by
`GlobFileCollector_Collect_SeveralMissingLiteralFiles_NamesEachOnce`.

**Exclusion of a missing file is ignored**: Verifies that `["*.vhd", "!gone.vhd"]` returns the
existing file without an exception or a message. Tested by
`GlobFileCollector_Collect_MissingLiteralExclusion_IsIgnored`.

**Folder named without wildcards is an error**: Verifies that `["src/*.vhd", "rtl",
"../outside", <absolute outside>]`, where `rtl` and `outside` are existing folders holding VHDL
files, throws `FileNotFoundException` whose message names `'rtl'` with its full path and
`use 'rtl/**' to select its files`, suggests `'../outside/**'`, names the absolute pattern as
`a folder` without repeating its path, and whose `FileName` is the full path of `rtl`. Tested by
`GlobFileCollector_Collect_LiteralFolder_ThrowsFileNotFoundExceptionSuggestingFolderPattern`.

**Exclusion of a folder is ignored**: Verifies that `["**/*.vhd", "!rtl"]`, with `rtl` an
existing folder, returns the top-level file without an exception or a message. Tested by
`GlobFileCollector_Collect_LiteralFolderExclusion_IsIgnored`.

**Missing absolute file is named once**: Verifies that an absolute pattern naming a missing
file throws `FileNotFoundException` whose message contains the path once (the pattern is
already the full path, so it is not repeated in parentheses), and whose `FileName` is that
path. Tested by `GlobFileCollector_Collect_MissingAbsoluteLiteralFile_NamesPathOnce`.

**Missing absolute file of another language is ignored**: Verifies that an absolute
`notes.txt` that does not exist, given with `*.vhd`, is dropped rather than reported as
missing. Tested by
`GlobFileCollector_Collect_MissingAbsoluteLiteralOfOtherLanguage_IsIgnored`.

**File reached through a link and its real folder is returned once**: Verifies that with
`a_link` a folder link to `real`, the patterns `real/*.vhd` and `a_link/a.vhd` return only
`a_link/a.vhd` (the name that sorts first) and write no warning. Tested by
`GlobFileCollector_Collect_FileReachedThroughLinkAndRealFolder_ReturnsFirstNameOnly`.

**Two hard links of one file are returned once**: Verifies that with `src/a.vhd` a hard link of
`src/b.vhd`, `src/*.vhd` returns only `src/a.vhd`. Tested by
`GlobFileCollector_Collect_TwoHardLinksOfOneFile_ReturnsFirstNameOnly`.

**A file link and its target give the target's name**: Verifies that with `src/alias.vhd` a
symbolic link to `src/real.vhd`, `src/*.vhd` returns only `src/real.vhd`, although the link
sorts first, and writes no warning. Needs a symbolic link to a file. Tested by
`GlobFileCollector_Collect_FileSymbolicLinkAndItsTarget_ReturnsTargetName`.

**Overlapping patterns produce sorted, deduplicated result**: Verifies that
supplying two identical patterns that both match the same files returns each
file exactly once, and that the returned list is in ascending ordinal order.
Tested by
`GlobFileCollector_Collect_OverlappingPatterns_ReturnsSortedDeduplicated`.

**Literal absolute file path selects exactly the named file**: Verifies that an
absolute pattern with no glob metacharacters (e.g., `/absolute/path/to/file.vhd`)
is treated as a literal file path and returned in the result when the file exists
and has a matching extension, without any directory traversal. Tested by
`GlobFileCollector_Collect_LiteralAbsoluteFilePath_SelectsExactFile`.

**Literal absolute exclusion path removes exactly the named file**: Verifies that
an absolute literal exclusion pattern (no glob metacharacters, prefixed with `!`)
removes exactly the named file from the accumulated inclusion result. Tested by
`GlobFileCollector_Collect_LiteralAbsoluteExclusionPath_RemovesExactFile`.

**Null patterns throws ArgumentNullException**: Verifies that passing `null` for the
`patterns` argument throws `ArgumentNullException` immediately. Tested by
`GlobFileCollector_Collect_NullPatterns_ThrowsArgumentNullException`.

**Null languageExtensions throws ArgumentNullException**: Verifies that passing `null`
for the `languageExtensions` argument throws `ArgumentNullException` immediately. Tested
by `GlobFileCollector_Collect_NullLanguageExtensions_ThrowsArgumentNullException`.

**Null workingDirectory throws ArgumentNullException**: Verifies that passing `null`
for the `workingDirectory` argument throws `ArgumentNullException` immediately. Tested
by `GlobFileCollector_Collect_NullWorkingDirectory_ThrowsArgumentNullException`.

**Null context throws ArgumentNullException**: Verifies that passing `null` for the
`context` argument throws `ArgumentNullException` immediately. Tested by
`GlobFileCollector_Collect_NullContext_ThrowsArgumentNullException`.

**Relative literal file path selects exactly that file**: Verifies that `src/design.vhd`
resolved against the working directory returns only that file. Tested by
`GlobFileCollector_Collect_RelativeLiteralFilePath_SelectsExactFile`.

**Trailing `**` selects only language files**: Verifies that `src/**` returns the `.vhd`
and `.vhdl` files at every depth and not a `.txt` file beside them (before this change,
every file was returned). Tested by
`GlobFileCollector_Collect_TrailingDoubleStarInclude_SelectsOnlyLanguageFiles`.

**Drive-root absolute pattern finds files (Windows)**: Verifies that a pattern spelled from
the drive root (`C:\…\*.vhd`) is walked from its folder. Tested by
`GlobFileCollector_Collect_AbsoluteDriveRootPattern_FindsFiles`.

**Last matching pattern decides**: Verifies that `["**/*.vhd", "!tb/**", "tb/keep.vhd"]`
returns the design file and the test bench brought back, not the other test bench. Tested
by `GlobFileCollector_Collect_ExclusionThenInclusion_LastMatchingPatternDecides`.

**Bare-star exclusion removes files of any extension**: Verifies that `!notes/*` removes a
`.txt` file that `**/*.txt` selected. Tested by
`GlobFileCollector_Collect_BareStarExclusion_RemovesFilesOfAnyExtension`.

**Wildcard part ignores case**: Verifies that `**/*.VHD` finds `a.vhd` and `B.Vhd`, returned
with their on-disk names. Tested by `GlobFileCollector_Collect_WildcardPart_IgnoresCase`.

**Character wildcards**: Verifies that `src/[ab].vhd` and `src/?.vhdl` select `a.vhd`,
`b.vhd`, and `d.vhdl` but not `c.vhd` or `dd.vhdl`. Tested by
`GlobFileCollector_Collect_QuestionMarkAndCharacterClass_MatchOneCharacter`.

**Order is the forward-slash ordinal order**: Verifies that `Z.vhd`, `a.vhd`, `a/b.vhd`, and
`aB.vhd` are returned in that order for a relative and an absolute pattern given in either
order; with native Windows separators `aB.vhd` would sort before `a\b.vhd`. Tested by
`GlobFileCollector_Collect_MixedPatterns_ReturnsOrdinalForwardSlashOrder`.

**Link loop below a pattern folder**: Verifies that with `src/loop` linking back to `src`,
`src/**/*.vhd` completes, returns each real file once and none through the loop, and writes
exactly one warning, naming the link. Tested by
`GlobFileCollector_Collect_LinkLoopBelowPatternFolder_ReturnsEachFileOnceAndWarns`.

**Folder link to outside is not searched**: Verifies that a link `src/ext` to a folder outside
`src` contributes no file and is named in exactly one warning. Tested by
`GlobFileCollector_Collect_FolderLinkToOutside_IsNotSearchedAndWarns`.

**Link warning uses the on-disk case (Windows)**: Verifies that `SRC/**/*.vhd`, which finds the
folder `src` because Windows names ignore case, returns the file and names the link `src\ext`
in its on-disk case in one warning, not as the pattern spelled the folder. Tested by
`GlobFileCollector_Collect_PatternFolderInOtherCase_NamesLinkInOnDiskCase`.

**Pattern that names a linked folder searches it**: Verifies that `ext/**/*.vhd` with `ext` a
link returns the file named through the link, without a warning. Tested by
`GlobFileCollector_Collect_PatternNamesLinkedFolder_SearchesIt`.

**Non-canonical literal path is normalized**: Verifies that `sub/../entity.vhd` selects the
file and returns its normalized path. Tested by
`GlobFileCollector_Collect_LiteralAbsoluteFilePath_NonCanonicalPath_NormalizesAndSelectsFile`.

**Literal exclusion of another language is ignored**: Verifies that `!…/readme.txt` neither
adds nor removes a file. Tested by
`GlobFileCollector_Collect_LiteralAbsoluteExclusionPath_WrongExtension_IsNoOp`.

**Invalid pattern is rejected**: Verifies that `src/a**.vhd` throws an `ArgumentException`
whose message names the pattern. Tested by
`GlobFileCollector_Collect_InvalidPattern_ThrowsArgumentException`.

**Folder names are literal for CollectBelow**: Verifies that a folder named `inc[1]` is
searched and only its header is returned. Tested by
`GlobFileCollector_CollectBelow_FolderNameWithPatternCharacters_FindsFiles`.

**Linked folder with a loop for CollectBelow**: Verifies that a folder that is itself a link is
searched, a loop below it returns each header once, and the loop is named in one warning. Tested
by `GlobFileCollector_CollectBelow_FolderIsLinkWithLoopInside_ReturnsEachFileOnce`.

**Overlapping folders warn once for CollectBelow**: Verifies that `inc` and `inc/sub`, with
`inc/sub/loop` linking back to `inc`, return each header once and name the link in one warning,
although both walks meet it. Tested by
`GlobFileCollector_CollectBelow_OverlappingFoldersWithLink_WarnsOnce`.

**A folder and a link to it give each file once for CollectBelow**: Verifies that `inc` and
`inc_alias`, a folder link to `inc`, return `inc/a.h` and `inc/sub/b.hpp` once each, named
through `inc`, without a warning. Tested by
`GlobFileCollector_CollectBelow_FolderAndLinkToIt_ReturnsEachFileOnce`.

**Read roots of regular files**: Verifies that `work/src/a.vhd`, `work/src/b.vhd`,
`work/src/sub/c.vhd`, and `lib/d.vhd` give the real folders `work/src`, `work/src/sub`, and
`lib`, once each and in the order of their first file. Needs no link, so it runs on every
machine. Tested by `GlobFileCollector_GetReadRoots_RegularFiles_ReturnsTheirRealFoldersOnce`.

**Folder of an excluded pattern is not a root**: Verifies that `src/*.vhd`, `outside/*.vhd`,
and `!outside/**` select only `src/good.vhd`, and that its read roots are only `src`, so a
pattern whose files an exclusion removed cannot widen what may be read. Needs no link, so it
runs on every machine. Tested by
`GlobFileCollector_GetReadRoots_FolderOfExcludedPattern_AddsNoRoot`.

**Folder of an ignored pattern is not a root**: Verifies that an absolute
`outside/allowed.txt` (ignored, because it is not VHDL) and `src/*.vhd` give the read roots
`src` only. Needs no link, so it runs on every machine. Tested by
`GlobFileCollector_GetReadRoots_FolderOfIgnoredPattern_AddsNoRoot`.

**File in a named linked folder gives the target folder**: Verifies that with `ip` a folder
link to `outside/ip`, the file `ip/core.vhd` selected by `ip/*.vhd` gives the real folder
`outside/ip` and not the link. Tested by
`GlobFileCollector_GetReadRoots_FileInNamedLinkedFolder_ReturnsTargetFolder`.

**Hard link gives its own folder**: Verifies that `src/h.vhd`, a hard link of
`outside/h.vhd`, gives the read root `src`. Tested by
`GlobFileCollector_GetReadRoots_HardLink_ReturnsItsOwnFolder`.

**File symbolic link adds no root**: Verifies that `src/evil.vhd`, a symbolic link to
`outside/secret.vhd`, gives no read root on its own, and that with the regular file
`other/r.vhd` the read roots are only `other`. Needs a symbolic link to a file. Tested by
`GlobFileCollector_GetReadRoots_FileSymbolicLink_AddsNoRoot`.

**Null or relative files are refused**: Verifies that a null list or a null file throws
`ArgumentNullException` and a relative file throws `ArgumentException`. Tested by
`GlobFileCollector_GetReadRoots_NullOrRelativeFile_Throws`.
