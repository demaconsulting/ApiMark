### Context

#### Verification Approach

`Context` is verified through unit tests in
`test/ApiMark.Tool.Tests/Cli/ContextTests.cs` that call `Context.Create(string[] args)`
with a specific argument array and assert on exactly one property or behavior per test.
No mocking or test doubles are used; tests rely on the real `Context` implementation
with `InternalsVisibleTo` access.

#### Test Environment

Standard .NET test runner. The log-file tests write to `Path.GetTempPath()` and clean
up after themselves; the folder-failure test creates a file in the temporary folder that
stands where the folder of the log file must be. No other external files, services, or
configuration are required.

#### Acceptance Criteria

- All `ContextTests` tests pass with zero failures.
- Each flag and option sets exactly the documented property.
- Default values match the documented defaults when no argument is supplied (Visibility = null,
  ExternalLinks empty).
- --external-link accumulates Assembly=path entries in order, skips blank values, and rejects
  malformed, missing, or flag-token values with ArgumentException naming --external-link.
- Unknown flags produce `ArgumentException`.
- `WriteError` unconditionally sets `ExitCode` to `1` regardless of the `Silent` flag.
- `--log <file>` creates the file and captures `WriteLine` output.
- `--log <file>` also captures `WriteError` output.
- A `--page-list-peer` that is the output folder is an `ArgumentException` raised before the `--log` file is
  opened, so no log is created.
- `--depth <n>` sets `HeadingDepth` to `n`; values outside 1–6 or non-integers throw `ArgumentException`.
- `--depth 4` with no `--format` flag is accepted (`HeadingDepth = 4`).
- `--depth 6` is accepted as the upper boundary of the valid ATX heading range (`HeadingDepth = 6`).
- Context validates only that the value is an integer in the range 1–6 (valid ATX heading levels). It does not enforce
  format-specific constraints such as the single-file depth limit; those are cross-argument constraints enforced by the
  program layer after all arguments are parsed.
- `--results`/`--result` sets `ResultsFile` to the supplied path.
- One of the tool's own option names supplied as the value of an option that takes a value is
  rejected with `ArgumentException`; any other value, including one that starts with `-`, is
  accepted.
- Argument-parsing `ArgumentException` messages have no `(Parameter 'args')` suffix.
- `--log <file>` creates the missing folder of the log file; a folder that cannot be created
  throws `InvalidOperationException` whose message starts with `Failed to open log file`.
- `--includes` accepts one directory path per flag; repeated flags accumulate paths into `Includes`.
- `--exclude` accepts one wildcard pattern per flag; repeated flags accumulate patterns into `Excludes` in order.
- `--reference-paths` accepts one referenced assembly DLL path per flag; repeated flags accumulate paths into
  `ReferencePaths` in order.
- `--api-headers` patterns are accumulated in order; `!`-prefixed exclusion patterns are forwarded verbatim.
- `--source` patterns are accumulated in order; `!`-prefixed exclusion patterns are forwarded verbatim.
- C++ named options (`--library-name`, `--defines`, `--cpp-standard`) set their
  corresponding properties. `--library-description` sets `LibraryDescription` and is shared
  by all three language subcommands (dotnet, C++, and VHDL), not C++-specific.
- `--clang-path` sets `ClangPath` to the supplied path.
- `--clang-timeout-ms` sets `ClangTimeoutMilliseconds` to the supplied value (minimum 1000ms);
  absent, it remains `null`; a value below 1000ms throws `ArgumentException`.
- `--clang-arg` values accumulate into `ClangArgs` verbatim and in order (also from a response file); values
  starting with `-` are accepted; absent, `ClangArgs` is empty; a missing value, or a tool option in its place, throws
  `ArgumentException` naming `--clang-arg`.
- `--format` accepts `gradual` and `single-file`; defaults to `GradualDisclosure`; invalid values throw
  `ArgumentException`.
- `--enforce-docs` sets `EnforceDocs` to the supplied visibility-tier string; absent, it
  remains `null` (enforcement disabled).
- `--enforce-docs-severity` sets `EnforceDocsSeverity` to the supplied value; absent, it
  defaults to `"Warning"`.
- An `@<file>` token expands into the response file's non-blank lines, one argument per
  line, before the rest of parsing runs; a `@<file>` token referencing a missing or
  unreadable file throws `ArgumentException` naming the offending path. A leading `@@`
  escapes a literal leading `@` in an argument value, passing the value through with
  exactly one `@` stripped rather than expanding it as a response-file token.

#### Test Scenarios

**`Context_Create_WithClangArgOptions_CollectsValuesInOrder`**: repeated `--clang-arg` interleaved with another
option → `ClangArgs` holds every value in command-line order.

**`Context_Create_WithDashPrefixedClangArg_AcceptsValue`**: `--clang-arg --target=arm-none-eabi` and other
`-`-prefixed values are accepted verbatim.

**`Context_Create_WithoutClangArgOption_LeavesClangArgsEmpty`**: no `--clang-arg` → `ClangArgs` is empty.

**`Context_Create_ClangArgWithoutValue_ThrowsArgumentException`**: `--clang-arg` as the last argument →
`ArgumentException` with `--clang-arg requires a clang argument`.

**`Context_Create_ClangArgFollowedByToolOption_ThrowsMissingValueError`**: `--clang-arg --output` →
`ArgumentException` reporting another flag in place of the value.

**`Context_Create_ClangArgsFromResponseFile_CollectsDashPrefixedValues`**: a response file with one argument per
line, as the MSBuild task writes it, yields the `-`-prefixed values in order.

**`Context_Create_WithVersionFlag_SetsVersionTrue`**: `--version` → `Version = true`.

**`Context_Create_WithShortVersionFlag_SetsVersionTrue`**: `-v` → `Version = true`.

**`Context_Create_WithHelpFlag_SetsHelpTrue`**: `--help` → `Help = true`.

**`Context_Create_WithHelpShortFlags_SetHelpTrue`**: `-?` and `-h` → `Help = true`
(theory test covering both variants).

**`Context_Create_WithSilentFlag_SetsSilentTrue`**: `--silent` → `Silent = true`.

**`Context_Create_WithValidateFlag_SetsValidateTrue`**: `--validate` → `Validate = true`.

**`Context_Create_WithLanguageSubcommand_SetsLanguage`**: `"dotnet"` → `Language = "dotnet"`.

**`Context_Create_WithAssemblyOption_SetsAssemblyPath`**: `--assembly my.dll` →
`Assembly = "my.dll"`.

**`Context_Create_WithXmlDocOption_SetsXmlDocPath`**: `--xml-doc my.xml` →
`XmlDoc = "my.xml"`.

**`Context_Create_WithOutputOption_SetsOutputPath`**: `--output out/dir` →
`Output = "out/dir"`.

**`Context_Create_WithVisibilityOption_SetsVisibility`**: `--visibility PublicAndProtected`
→ `Visibility = "PublicAndProtected"`.

**`Context_Create_WithIncludeObsoleteFlag_SetsIncludeObsoleteTrue`**: `--include-obsolete`
→ `IncludeObsolete = true`.

**`Context_Create_WithIncludesOption_SetsIncludes`**: `--includes path/a` →
`Includes = ["path/a"]` (one path per flag; no comma splitting).

**`Context_Create_WithRepeatedIncludes_AccumulatesAllPaths`**:
`--includes /usr/include --includes /opt/include` → `Includes = ["/usr/include", "/opt/include"]`.

**`Context_Create_WithExcludeOption_SetsExcludes`**: `--exclude Antlr4.*` →
`Excludes = ["Antlr4.*"]`.

**`Context_Create_WithRepeatedExcludeFlags_AccumulatesAllPatternsInOrder`**:
`--exclude Antlr4.* --exclude Foo.Bar --exclude *.Internal` →
`Excludes = ["Antlr4.*", "Foo.Bar", "*.Internal"]` (order preserved).

**`Context_Create_WithReferencePathsOption_SetsReferencePaths`**: `--reference-paths /refs/One.dll`
→ `ReferencePaths = ["/refs/One.dll"]`.

**`Context_Create_WithRepeatedReferencePathsFlags_AccumulatesAllPathsInOrder`**:
`--reference-paths /refs/One.dll --reference-paths /refs/Two.dll --reference-paths /refs/Three.dll`
→ `ReferencePaths = ["/refs/One.dll", "/refs/Two.dll", "/refs/Three.dll"]`.

**`Context_Create_WithResponseFileArgument_ExpandsIntoMultipleReferencePaths`**: a
`@<file>` token referencing a response file containing two
`--reference-paths`/path line pairs → `ReferencePaths` populated with both paths,
in order.

**`Context_Create_WithResponseFileContainingBlankLines_SkipsBlankLines`**: a
`@<file>` token referencing a response file with blank/whitespace-only lines
interspersed between real arguments → the blank lines are skipped and only the
real path is populated.

**`Context_Create_WithResponseFileArgumentForMissingFile_ThrowsArgumentException`**:
a `@<file>` token referencing a nonexistent file → `ArgumentException` naming
the missing path, rather than a confusing downstream failure.

**`Context_Create_WithEscapedAtSignArgument_PassesThroughLiteralValue`**: `--library-name
@@mylib` → `LibraryName = "@mylib"` (the escaped leading `@@` is
reduced to a literal `@` and the value is never treated as a response-file
token, even though `@mylib` is not a real file).

**`Context_Create_WithDepthOption_SetsHeadingDepth`**: `--depth 3` → `HeadingDepth = 3`.

**`Context_Create_WithDepthOptionOutOfRange_ThrowsArgumentException`**: `--depth 0`, `--depth 7`,
and `--depth abc` each throw `ArgumentException` (theory test covering all three variants).

**`Context_Create_WithDepth4_SetsHeadingDepth`**: `--depth 4` → `HeadingDepth = 4` (depth 4 is
within the valid 1–6 range; format-specific constraints are enforced downstream).

**`Context_Create_WithDepth6_SetsHeadingDepth`**: `--depth 6` → `HeadingDepth = 6` (depth 6 is
the upper boundary of the valid ATX heading range and must be accepted without error).

**`Context_Create_WithResultsOption_SetsResultsFile`**: `--results results.trx` and
`--result results.trx` both set `ResultsFile = "results.trx"` (theory test covering both variants).

**`Context_Create_WithNoArguments_HasDefaultValues`**: Empty args → all properties at
documented defaults; `ExitCode = 0`, `HeadingDepth = 1`, `Includes` empty,
`ReferencePaths` empty.

**`Context_Create_WithUnknownFlag_ThrowsArgumentException`**: `--not-a-flag` →
`ArgumentException` thrown.

**`Context_WriteError_SetsExitCodeToOne`**: `WriteError("oops")` → `ExitCode = 1`.

**`Context_Create_WithLogFile_OpensAndWritesToLog`**: `--log <tempPath>` + `WriteLine`

- `Dispose` → file exists and contains the written line.

**`Context_Cli_ParsesAllGlobalFlags`**: All global flags in one array → all
corresponding properties set simultaneously.

**`Context_Create_WithFormatGradual_SetsGradualDisclosureFormat`**: `--format gradual` →
`Format = OutputFormat.GradualDisclosure`.

**`Context_Create_WithFormatSingleFile_SetsSingleFileFormat`**: `--format single-file` →
`Format = OutputFormat.SingleFile`.

**`Context_Create_WithNoFormatOption_DefaultsToGradualDisclosure`**: No `--format` argument →
`Format = OutputFormat.GradualDisclosure` (default).

**`Context_Create_WithInvalidFormat_ThrowsArgumentException`**: `--format unknown-value` →
`ArgumentException` thrown.

**`Context_Create_WithRepeatedApiHeaders_AccumulatesAllPatternsInOrder`**:
`--api-headers "**/*" --api-headers "!**/detail/**" --api-headers "**/detail/public_api.h"` →
`ApiHeaders = ["**/*", "!**/detail/**", "**/detail/public_api.h"]`.

**`Context_Create_WithApiHeadersExclusionPattern_ForwardsVerbatim`**:
`--api-headers "!**/internal/**"` → `ApiHeaders = ["!**/internal/**"]`
(the `!` prefix is preserved verbatim so `CppGenerator` can apply gitignore semantics).

**`Context_Create_WithSingleInclude_SetsSinglePath`**: `--includes /usr/include` →
`Includes = ["/usr/include"]`, `ApiHeaders` is empty.

**`Context_Create_WithNoArguments_HasEmptyApiHeaders`**: Empty args →
`ApiHeaders` defaults to an empty array.

**`Context_Create_WithLibraryNameOption_SetsLibraryName`**: `--library-name MyAwesomeLib` →
`LibraryName = "MyAwesomeLib"`.

**`Context_Create_WithLibraryDescriptionOption_SetsLibraryDescription`**:
`--library-description "A fast geometry library."` → `LibraryDescription = "A fast geometry library."`.

**`Context_Create_WithLibraryDescriptionFile_SetsProperty`**: `--library-description-file "docs/api landing.md"` →
`LibraryDescriptionFile = "docs/api landing.md"` (kept as given), `LibraryDescription = null`.

**`Context_Create_LibraryDescriptionFileWithoutValue_Throws`**: `--library-description-file` at the end of the
arguments, or followed by `--silent`, throws `ArgumentException` (error path).

**`Context_Create_WithDefinesOption_SetsDefines`**: `--defines MYLIB_API=,NDEBUG` →
`Defines = ["MYLIB_API=", "NDEBUG"]` (comma-separated value split into individual entries).

**`Context_Create_WithCppStandardOption_SetsCppStandard`**: `--cpp-standard c++20` →
`CppStandard = "c++20"`.

**`Context_Create_WithClangPathOption_SetsClangPath`**: `--clang-path /usr/bin/clang` →
`ClangPath = "/usr/bin/clang"`.

**`Context_Create_WithClangTimeoutMsOption_SetsClangTimeoutMilliseconds`**:
`--clang-timeout-ms 300000` → `ClangTimeoutMilliseconds = 300000`.

**`Context_Create_WithoutClangTimeoutMsOption_LeavesClangTimeoutMillisecondsNull`**: no
`--clang-timeout-ms` option → `ClangTimeoutMilliseconds = null`.

**`Context_Create_WithClangTimeoutMsOptionBelowMinimum_ThrowsArgumentException`**:
`--clang-timeout-ms 500` → throws `ArgumentException` (below the 1000ms minimum).

**`Context_Create_WithSourceOption_SetsSources`**: `--source "src/**/*.vhd"` →
`Sources = ["src/**/*.vhd"]`.

**`Context_Create_WithRepeatedSource_AccumulatesAllPaths`**:
`--source "src/**/*.vhd" --source "src/**/*.vhdl"` → `Sources = ["src/**/*.vhd", "src/**/*.vhdl"]`.

**`Context_Create_WithSourceExclusionPattern_ForwardsVerbatim`**:
`--source "src/**/*.vhd" --source "!src/tb/**/*.vhd"` →
`Sources = ["src/**/*.vhd", "!src/tb/**/*.vhd"]`
(the `!` prefix is preserved verbatim so `VhdlGenerator` can apply gitignore semantics).

**`Context_OpenLogFile_ErrorOutputAlsoWrittenToLog`**: `--log <tempPath>` + `WriteError`
→ file exists and contains the error message after `Dispose`.

**`Context_Create_WithDepth3AndSingleFileFormat_Succeeds`**: `--format single-file --depth 3`
parses successfully with `HeadingDepth = 3` and `Format = OutputFormat.SingleFile`
(boundary value is accepted; whether depth 3 is also valid for a particular emitter is
enforced by the emitter layer, not by Context).

**`Context_Create_WithFlagValueForOutput_ThrowsArgumentException`**: `["dotnet", "--output", "--silent"]`
— a flag token supplied as the `--output` value — throws `ArgumentException`, confirming
that the parser rejects flag tokens as string-valued option values.

**`Context_Create_WithFlagValueForLog_ThrowsArgumentException`**: `["--log", "--silent"]`
— a flag token supplied as the `--log` value — throws `ArgumentException`, confirming
that the parser rejects flag tokens as string-valued option values.

**`Context_Create_WithEnforceDocsOption_SetsEnforceDocs`**: `--enforce-docs PublicAndProtected`
→ `EnforceDocs = "PublicAndProtected"`.

**`Context_Create_WithoutEnforceDocsOption_LeavesEnforceDocsNull`**: No `--enforce-docs`
argument → `EnforceDocs = null` (enforcement disabled by default).

**`Context_Create_WithEnforceDocsSeverityOption_SetsEnforceDocsSeverity`**:
`--enforce-docs-severity Error` → `EnforceDocsSeverity = "Error"`.

**`Context_Create_WithoutEnforceDocsSeverityOption_DefaultsToWarning`**: No
`--enforce-docs-severity` argument → `EnforceDocsSeverity = "Warning"` (documented default).

**`Context_Create_WithFlagValueForEnforceDocs_ThrowsArgumentException`**:
`["--enforce-docs", "--silent"]` — a flag token supplied as the `--enforce-docs` value —
throws `ArgumentException`.

**`Context_Create_UnknownArgument_MessageHasNoParameterName`**: `["--unknown"]` throws an
`ArgumentException` whose message is exactly `Unsupported argument '--unknown'`, with no
`(Parameter 'args')` suffix.

**`Context_Create_LogFollowedByOption_ThrowsMissingValueError`**: `["--log", "--silent"]`
throws an `ArgumentException` whose message is exactly
`--log requires a filename argument but got another flag '--silent'`; the option is not taken
as the file name.

**`Context_Create_ValueFollowedBySubcommandOption_ThrowsMissingValueError`**:
`["cpp", "--includes", "--clang-timeout-ms"]` throws an `ArgumentException` whose message
starts with `--includes requires a directory path argument`, confirming that the known-option
list covers the options of the language subcommands.

**`Context_Create_DashPrefixedValue_SetsValue`**:
`["--results", "-results.trx", "--library-description", "-beta-"]` → `ResultsFile =
"-results.trx"`, `LibraryDescription = "-beta-"`, and `ExitCode = 0`: a value that starts with
`-` but is not an option of the tool is accepted.

**`Context_Create_LogInMissingFolder_CreatesLogFile`**: `--log` with a path below a folder that
does not exist, then `WriteLine` → the folder is created and the log file contains the message.

**`Context_Create_LogFolderBlockedByFile_ThrowsInvalidOperationException`**: `--log` with a path
whose folder name is taken by an existing file → `InvalidOperationException` whose message starts
with `Failed to open log file`.

**`Context_Create_WithExternalLinkOption_AccumulatesEntries`**: Arrange two `--external-link`
flags (`Lib.One=../One/api`, `Lib.Two=https://example.com/api`). Act: `Context.Create`.
Expected: `ExternalLinks` contains both raw entries in order.

**`Context_Create_WithMalformedExternalLink_ThrowsArgumentException`**: Arrange a value with no `=` (`NoSeparator`), an
empty name (`=path`), a whitespace-only name (`=x`) or an empty path (`Assembly=`). Act: `Context.Create`. Expected:
`ArgumentException` whose message names `--external-link`.

**`Context_Create_WithBlankExternalLinkValue_SkipsEntry`**: Arrange one valid entry and a second
`--external-link` whose value is empty or whitespace. Expected: only the valid entry is retained,
no exception.

**`Context_Create_WithExternalLinkMissingValue_ThrowsArgumentException`**: `["--external-link"]`
with no following token. Expected: `ArgumentException` naming `--external-link`.

**`Context_Create_WithExternalLinkFlagAsValue_ThrowsArgumentException`**:
`["--external-link", "--silent"]`. Expected: `ArgumentException` naming `--external-link`; the
flag token is not consumed as a value.

**`Context_Create_WithDuplicateAndCaseDifferingExternalLinks_RetainsAllEntriesInOrder`**:
`Lib=../a`, `Lib=../b`, `LIB=../c`. Expected: all three entries retained in order; last-wins and
case-insensitive resolution belong to `Program` (see its verification document).

**Defaults**: `Context_Create_WithNoArguments_HasDefaultValues` additionally asserts
`Visibility` is `null` (deferring to the per-language default applied by `Program`) and
`ExternalLinks` is empty.

**Title option**: `Context_Create_WithTitleOption_SetsTitle` — `--title "Probe Reference"` sets
`Title`; without the option `Title` is `null`. `Context_Create_WithBlankTitle_ThrowsArgumentException`
— an empty and a white-space value (boundary values) throw `ArgumentException` with the message
`--title requires a non-empty title; use --no-title to omit the heading`.
`Context_Create_WithTitleMissingValue_ThrowsArgumentException` — `--title` as the last argument
reports `--title requires a title argument`.

**No-title flag**: `Context_Create_WithNoTitleFlag_SetsNoTitle` — `--no-title` sets `NoTitle`;
it is `false` by default. `Context_Create_LogFollowedByNoTitle_ThrowsMissingValueError` —
`--log --no-title` reports a missing log file name, proving `--no-title` is a known option.

**Compact-members flag**: `Context_Create_WithCompactMembersFlag_SetsCompactMembers` —
`--compact-members` sets `CompactMembers`; it is `false` by default.
`Context_Create_LogFollowedByCompactMembers_ThrowsMissingValueError` — `--log --compact-members`
reports a missing log file name, proving `--compact-members` is a known option.

**Keep-stale-pages flag**: `Context_Create_WithKeepStalePagesFlag_SetsKeepStalePages` —
`--keep-stale-pages` sets `KeepStalePages`, also after the language subcommand and without taking
the next argument as its value; it is `false` by default.
`Context_Create_LogFollowedByKeepStalePages_ThrowsMissingValueError` — `--log --keep-stale-pages`
reports a missing log file name, proving `--keep-stale-pages` is a known option.

**Manifest-key option**: `Context_Create_WithManifestKey_SetsManifestKey` — `--manifest-key` sets
`ManifestKey` as given, before and after the language subcommand, and the next option is still parsed.
`Context_Create_WithoutManifestKey_ManifestKeyIsNull` — without the option, `ManifestKey` is null.
`Context_Create_WithInvalidManifestKey_ThrowsArgumentException` — `a.b`, `../x`, `a/b`, `-a`, and a
65-character key are rejected with a message that names `--manifest-key` and the value.
`Context_Create_LogFollowedByManifestKey_ThrowsMissingValueError` — `--log --manifest-key x` reports a
missing log file name, proving `--manifest-key` is a known option, and `--manifest-key` without a value is
a missing-value error.
`Context_Create_PageListPeerOption_CollectsEveryFolder` — two `--page-list-peer` options, before and after
the language subcommand (one value starting with `-`), give `PageListPeers` `api` and `-docs-` in order, the
next option is still parsed, and without the option `PageListPeers` is empty.
`Context_Create_PageListPeerWithoutValue_ReportsArgumentError` — `--page-list-peer` without a value, with
`--silent` as its value, and as the value of `--log` are all missing-value errors with the usual messages.
`Context_Create_PageListPeerIsOutputFolder_ThrowsWithoutOpeningLog` — with `--output` a folder that does not
exist yet, `--manifest-key Docs`, the output folder with a trailing separator as `--page-list-peer`, and `--log`
inside the output folder, `Create` throws an `ArgumentException` without a parameter name whose message starts
with `the output folder '<output>' is also the folder '<peer>'` and names `.apimark-manifest-docs`; neither the
log file nor the output folder is created.

**Namespace doc option**: Verifies that repeated `--namespace-doc` values are kept in order as given, including a
path with spaces, a non-ASCII letter, and a further `=`, and that a blank value is skipped; that a value without `=`,
with a blank namespace, or with a blank path throws an `ArgumentException` naming the option and the value; that a
namespace given twice (also with surrounding spaces) throws one naming the namespace, while names differing only in
case are different namespaces (boundary); and that the option without a value or followed by another option throws.
These scenarios are tested by `Context_Create_WithNamespaceDocs_Repeatable_CollectsEntries`,
`Context_Create_NamespaceDocMalformed_Throws`, `Context_Create_NamespaceDocDuplicateNamespace_Throws`, and
`Context_Create_NamespaceDocWithoutValue_Throws`.
