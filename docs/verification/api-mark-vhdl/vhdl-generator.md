## VhdlGenerator

### Verification Approach

`VhdlGenerator` is verified with unit tests in `test/ApiMark.Vhdl.Tests/VhdlGeneratorTests.cs`.
Tests exercise the full VHDL generation pipeline using the fixture files in
`test/ApiMark.Vhdl.Tests/Fixtures/` and an `InMemoryMarkdownWriterFactory` test double that
captures emitted output without performing file-system I/O.

### Test Environment

Standard .NET test runner (`dotnet test`). No external tools or services are required. The
source-reading tests build their sources in a FileScope `ScratchDirectory` and create the links
with `ScratchDirectory.TryCreateLink`: folder links are junctions on Windows (no privilege) and
symbolic links elsewhere; the file-link tests need symbolic links to files, which Windows allows
only with Developer Mode or as an administrator. A test whose kind of link cannot be created is
skipped, or fails when `FILESCOPE_REQUIRE_LINKS=1` is set, as in CI.

### Acceptance Criteria

- `VhdlGenerator(null)` throws `ArgumentNullException` immediately, before any pipeline
  processing begins.
- `VhdlGenerator` with an empty or whitespace `LibraryName` throws `ArgumentException`.
- Running `Parse` with a source pattern that matches no files calls `context.WriteError`
  and returns an emitter that produces no output.
- Running `Generate` against the fixture files produces an `api.md` entrypoint file.
- Running `Generate` against the fixture files produces at least one entity detail page.
- Running `Generate` against all fixture files produces the expected output structure
  including entity pages, a package page, and no standalone architecture pages.
- When one source file contains invalid VHDL, `Parse` reports exactly one error via
  `context.WriteError` naming the file and its syntax errors, and continues processing remaining
  valid files, which still produce output.
- A source file that is a symbolic link to a file outside the folders of the selected files that
  are not links is reported as one `Error: did not read` naming it, with the hint to add a
  `--source` pattern that selects the file it points to; its content appears in no message and
  no page, and the other sources are documented.
- This holds also when a `--source` pattern names the target's folder but selects no file there:
  a pattern the selection ignores (an absolute path to a file that is not VHDL), or a pattern
  whose files a later exclusion removes.
- A symbolic link into the folder of a selected file that is not a link, at any depth, is read.
- A symbolic link to another selected file gives one parse, under the target's name.
- When the only selected file is a link, it is reported with the hint and not read.
- A pattern folder that is itself a link, and a source with a second hard link elsewhere, are
  read without an error.
- A link loop below a source folder parses each file once and is reported as a warning, not an
  error.
- A source reached through a folder link and through its real folder is parsed and documented
  once.
- A source pattern without wildcards that names a missing file makes `Parse` throw
  `FileNotFoundException` naming it, before any file is parsed and without an error line.
- A source pattern without wildcards that names a folder makes `Parse` throw
  `FileNotFoundException` naming it and the pattern that selects its files, before any file is
  parsed and without an error line.

### Test Scenarios

**Constructor rejects null options**: Verifies that constructing `VhdlGenerator` with a
`null` options argument throws `ArgumentNullException`, providing a clear error rather than
a deferred null-reference failure.
This scenario is tested by `VhdlGenerator_Constructor_NullOptions_ThrowsArgumentNullException`.

**Constructor rejects empty LibraryName**: Verifies that constructing `VhdlGenerator` with
an empty `LibraryName` throws `ArgumentException`.
This scenario is tested by `VhdlGenerator_Constructor_EmptyLibraryName_ThrowsArgumentException`.

**Constructor rejects whitespace LibraryName**: Verifies that constructing `VhdlGenerator`
with a whitespace-only `LibraryName` throws `ArgumentException`.
This scenario is tested by `VhdlGenerator_Constructor_WhitespaceLibraryName_ThrowsArgumentException`.

**No files matched emits error and produces no output**: Verifies that when the source glob
pattern matches no files, `context.WriteError` is called and the returned emitter produces
no output writers.
This scenario is tested by
`VhdlGenerator_Parse_NoFilesMatched_EmitsErrorAndReturnsEmptyEmitter`.

**Generate fixture file creates api entrypoint**: Verifies that the full pipeline, when run
against the counter fixture file, produces an `api.md` output file via the writer factory.
This scenario is tested by `VhdlGenerator_Generate_FixtureFile_CreatesApiEntrypoint`.

**Generate fixture file creates entity page**: Verifies that the full pipeline produces at
least one entity detail page in addition to the api index, confirming that per-entity Markdown
is emitted.
This scenario is tested by `VhdlGenerator_Generate_FixtureFile_CreatesEntityPage`.

**Generate all fixtures produces expected output structure**: Verifies that running the
generator against all fixture files (counter.vhd, mux.vhd, common_types.vhd) produces
entity pages, a package page, and no standalone architecture pages.
This scenario is tested by `VhdlGenerator_Generate_AllFixtures_ProducesExpectedOutputStructure`.

**Invalid file emits error and valid files still produce output**: Verifies that when
the source file set contains one invalid VHDL file and one valid VHDL file, the generator
reports exactly one error via `context.WriteError`, starting with `Error: failed to parse` and
naming `invalid.vhd` and its VHDL syntax errors, and still emits the page of the valid entity.
This scenario is tested by `VhdlGenerator_Parse_InvalidVhdlFile_EmitsErrorAndSkipsFile`.

**Source file linked to outside is not read**: Verifies that with `src/evil.vhd` a symbolic
link to `outside/secret.vhd` (a valid entity named `secret_marker`) and the pattern `src/*.vhd`,
exactly one error starting with `Error: did not read` names `evil.vhd` and carries the hint to
add a `--source` pattern that selects the file it points to, no message and no page
mentions `secret_marker`, and the real source in `src` is documented.
This scenario is tested by `VhdlGenerator_Parse_SourceFileLinkToOutside_ReportsErrorWithoutReading`.

**Ignored pattern does not widen reads**: Verifies that with the patterns
`<abs>/outside/allowed.txt` and `src/*.vhd`, and `src/evil.vhd` a symbolic link to
`outside/secret.vhd` (entity `secret_marker`), exactly one error starting with
`Error: did not read` names `evil.vhd`, no message and no page mentions `secret_marker`, and
`good_unit` is documented.
This scenario is tested by
`VhdlGenerator_Parse_SourceFileLinkIntoFolderOfIgnoredPattern_ReportsErrorWithoutReading`.

**Excluded pattern does not widen reads**: Verifies that with the patterns `src/*.vhd`,
`outside/*.vhd`, and `!outside/**`, and `src/evil.vhd` a symbolic link to `outside/secret.vhd`
(entity `secret_marker`), exactly one error starting with `Error: did not read` names
`evil.vhd`, no message and no page mentions `secret_marker`, and `good_unit` is documented.
This scenario is tested by
`VhdlGenerator_Parse_SourceFileLinkIntoFolderOfExcludedPattern_ReportsErrorWithoutReading`.

**Link into the folder of a selected file is read**: Verifies that with the regular file
`src/real.vhd` and `src/alias.vhd` a symbolic link to `src/lib/e.vhd` (a file the pattern does
not select), the pattern `src/*.vhd` documents both entities without an error.
This scenario is tested by `VhdlGenerator_Parse_SourceFileLinkIntoFolderOfSelectedFile_IsRead`.

**Link to a selected file is parsed once under the target's name**: Verifies that with
`src/alias.vhd` a symbolic link to `src/real.vhd`, the pattern `src/*.vhd` writes one `Parsing`
line, for `real.vhd`, no error, and documents `real_unit`.
This scenario is tested by `VhdlGenerator_Parse_SourceFileLinkToSelectedFile_ParsesTargetOnce`.

**Only selected source is a link**: Verifies that with `src/alias.vhd` a symbolic link to
`src/lib/e.vhd` and no regular file selected by `src/*.vhd`, exactly one error starting with
`Error: did not read` names `alias.vhd` with the hint to select the file it points to, nothing is
parsed, and the entity is not documented.
This scenario is tested by `VhdlGenerator_Parse_OnlySourceIsLink_ReportsErrorWithoutReading`.

**Pattern folder that is a link is read**: Verifies that with `ip` a folder link to `outside/ip`,
the pattern `ip/**/*.vhd` documents the entity in it without an error.
This scenario is tested by `VhdlGenerator_Parse_SourceFolderIsLink_ReadsSources`.

**Link loop below a source folder**: Verifies that with `src/loop` linking back to `src`, the
pattern `src/**/*.vhd` parses each of the two files once, writes a warning naming the loop, and
writes no error.
This scenario is tested by `VhdlGenerator_Parse_LinkLoopBelowSourceFolder_ParsesEachFileOnce`.

**Source with a second hard link is read**: Verifies that `src/h.vhd`, a hard link to a file
outside `src`, is read and documented without an error.
This scenario is tested by `VhdlGenerator_Parse_SourceWithSecondHardLink_IsRead`.

**Source reached through a link and its real folder is parsed once**: Verifies that with `alias` a
folder link to `src`, the patterns `src/*.vhd` and `alias/a.vhd` write one `Parsing` line, no error,
and a page for the entity.
This scenario is tested by `VhdlGenerator_Parse_SourceReachedThroughLinkAndRealFolder_ParsesItOnce`.

**Missing source file named without wildcards stops the parse**: Verifies that with
`src/good.vhd` present and the patterns `src/good.vhd` and `src/typo.vhd`, `Parse` throws
`FileNotFoundException` whose message names `src/typo.vhd`, no `Parsing` line is written, and no
error is reported through the context.
This scenario is tested by `VhdlGenerator_Parse_MissingNamedSourceFile_ThrowsFileNotFoundException`.

**Source folder named without wildcards stops the parse**: Verifies that with `src/good.vhd` and
`rtl/other.vhd` present and the patterns `src/*.vhd` and `rtl`, `Parse` throws
`FileNotFoundException` whose message names `'rtl'` and `use 'rtl/**'`, no `Parsing` line is
written, and no error is reported through the context.
This scenario is tested by `VhdlGenerator_Parse_NamedSourceFolder_ThrowsFileNotFoundException`.
