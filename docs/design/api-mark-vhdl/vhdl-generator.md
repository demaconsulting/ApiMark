## VhdlGenerator

![VhdlGenerator Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlGenerator is the public entry point for VHDL API documentation generation.
It implements `IApiGenerator`, accepts `VhdlGeneratorOptions`, evaluates all
configured glob patterns to enumerate VHDL source files, reads each selected file
only inside the folders of the selected files that are not links, delegates parsing
to `VhdlAstParser`,
and returns a `VhdlEmitter` ready to produce Markdown output.

### Data Model

**VhdlGeneratorOptions** (public): Configuration record supplied by the caller.

- `LibraryName`: `string` — the name of the VHDL library to document; must be non-empty.
- `Description`: `string` — introductory paragraph text emitted at the top of the api index
  page (gradual disclosure) or below the top-level heading (single-file). An empty string
  produces no description paragraph.
- `Sources`: `IList<string>` — glob patterns that identify source files to include.
  Patterns prefixed with `!` are exclusion patterns. Evaluated with gitignore-style
  last-match-wins semantics by `GlobFileCollector` from ApiMarkCore. An empty list
  produces no matched files.
- `WorkingDirectory`: `string?` — the base directory for glob evaluation. When `null`,
  defaults to `Directory.GetCurrentDirectory()`.
- `EnforceDocsVisibility`: `string?` — optional documentation-coverage
  enforcement tier string (`"Public"`/`"PublicAndProtected"`/`"All"`).
  Defaults to `null` (enforcement disabled). Unlike the .NET and C++ options
  types, this is stored as a raw string rather than an `ApiVisibility` enum,
  since VHDL has no corresponding visibility enum to parse into — see the
  VhdlGenerator DocumentationCoverageChecker design document.

### Key Methods

**VhdlGenerator constructor**: Validates configuration at construction time.

- *Parameters*: `VhdlGeneratorOptions options` — must not be null and `LibraryName`
  must be non-empty.
- *Returns*: a configured `VhdlGenerator` instance.
- *Preconditions*: `options` is not null; `options.LibraryName` is not null or whitespace.
- *Postconditions*: the instance is ready to call `Parse`.
- *Algorithm*: throws `ArgumentNullException` when `options` is null; throws
  `ArgumentException` when `options.LibraryName` is null or whitespace; normalizes
  a null `options.Sources` to an empty list.

**VhdlGenerator.Parse** (implements `IApiGenerator`): Enumerates source files and
returns a ready-to-emit `VhdlEmitter`.

- *Parameters*: `IContext context` — logging channel; must not be null.
- *Returns*: `IApiEmitter` — a `VhdlEmitter` holding all parsed file models.
- *Algorithm*:
  1. Resolve the working directory: use `options.WorkingDirectory` when non-null,
     otherwise `Directory.GetCurrentDirectory()`.
  2. Call `GlobFileCollector.Collect(_options.Sources, VhdlExtensions, cwd, context)` to
     build the sorted, deduplicated list of matched `.vhd` and `.vhdl` files (a file
     reached through a link and through its folder, or through two hard links, once);
     each folder link not searched is written as a `Warning:` line. A
     `FileNotFoundException` for a pattern without wildcards that names a missing
     file or a folder propagates from here, before any file is read or parsed.
  3. When no files are matched, emit `"Error: no .vhd or .vhdl files matched the
     --source patterns."` via `context.WriteError` and return an empty `VhdlEmitter`.
  4. Read the files (`ReadSourceFiles`, an iterator, so one text is held at a time):
     take the real folders of the selected files that are not links
     (`GlobFileCollector.GetReadRoots`), so no pattern, whether excluded, ignored, or
     naming a folder, widens them, and a link adds no folder. When there are none
     (every selected file is a link), report each file as `Error: did not read <file>
     — every selected file is a link, so no source folder may be read.` with the hint
     below, and read nothing. Otherwise create one read-only scope (`CreateSourceScope`:
     `LinkMode.Within`, `ReadOnly`, `AllowHardLinks`, `AcceptReducedGuarantees`, the real
     folders as roots). For each file, resolve its real path with `TryGetRealPath`
     through a trusted FileScope scope over `cwd` and read it there with
     `TryReadAllText` (`TryReadSource`). The scope decides on the file it opened: a
     file whose real location is outside every root, at any depth (a symbolic link to a
     file elsewhere, also one swapped in after the patterns were expanded), is refused.
     The real paths are used because a contained scope refuses 8.3 short names, which
     the temporary folder of some hosts contains.
  5. Call `VhdlAstParser.Parse(filePath, sourceText)` for each file read, emitting
     `context.WriteLine($"Parsing {file}")` before each parse call. Only
     `InvalidOperationException`, `VhdlAstParser`'s documented report of syntax
     errors, is caught per file.
  6. Cache the parsed file models on the generator instance so
     `CheckDocumentationCoverage` can be called afterward without re-parsing.
  7. Construct and return `new VhdlEmitter(options, fileModels)`.

**VhdlGenerator.CheckDocumentationCoverage** (`IDocumentationCoverageCapable`):
scans the file models cached by the most recent `Parse` call for entities,
ports, generics, packages, and package-level exports lacking a documentation
summary. See the VhdlGenerator DocumentationCoverageChecker design document
for the scan algorithm and the public-interface-only scope decision.

- *Parameters*: `string? enforceTier` — the enforcement tier string
  (`"Public"`/`"PublicAndProtected"`/`"All"`, case-insensitive), or
  `null`/empty to fall back to `VhdlGeneratorOptions.EnforceDocsVisibility`.
- *Returns*: a `DocumentationCoverageResult` describing every undocumented
  declaration found.
- *Preconditions*: must be called after `Parse` has completed.
- *Postconditions*: the parsed tier value itself is discarded beyond
  validation — VHDL has no visibility concept, so all three recognized
  values enable the identical public-interface-only check.

### Error Handling

- `ArgumentNullException` — thrown by the constructor when `options` is null, and by
  `Parse` when `context` is null.
- `ArgumentException` — thrown by the constructor when `LibraryName` is null or
  whitespace; thrown by `CheckDocumentationCoverage` when the enforcement tier is
  set but not one of `Public`, `PublicAndProtected`, or `All` (case-insensitive).
- `ArgumentException` — propagated from `GlobFileCollector` by `Parse` when a source
  pattern cannot be parsed; the message names the pattern.
- `FileNotFoundException` — propagated from `GlobFileCollector` by `Parse` when a
  source pattern without wildcards names a file that does not exist or names a folder;
  the message names each such pattern (and for a folder the pattern that selects its
  files). It is thrown before any file is read, so the tool
  reports it as an `Error:` line and exits 1 without writing or deleting pages.
- VHDL syntax errors are caught per file: `VhdlAstParser.Parse` reports them as
  `InvalidOperationException`, which is caught, written as `Error: failed to parse <file> — <message>`
  via `context.WriteError`, and the file is skipped, so a single malformed file does not
  abort the entire parse run. Only that exception type is caught: the parser does no I/O
  (the text is read before, by `ReadSourceFiles`), so any other exception from it is a
  defect. It propagates to the tool, which stops the run without writing pages: an
  exception type the tool expects (see `Program.IsExpectedError`) is reported as
  `Error: <message>` with exit code 1, and any other (for example a
  `NullReferenceException`) is reported as `Unexpected error: <message>` and rethrown, so
  the process ends with the runtime's crash code. Either way the defect is not passed off
  as a syntax error of the user's file.
- A file the source scope refuses is reported as `Error: did not read <file> — <reason>`
  via `context.WriteError` (with the hint `To read it, add a --source pattern that
  selects the file it points to.` when the reason is a location outside the roots, a
  refused link, or an escape), and an operating-system error while reading as
  `Error: could not read <file> — <reason>`; the file is skipped and the others are
  read. When every selected file is a link, each is reported as `Error: did not read
  <file> — every selected file is a link, so no source folder may be read.` with the
  same hint, and no file is read. When the scope cannot be created, one
  `Error: could not read the VHDL sources: <reason>` is written and no file is read.
  Each of these errors makes the tool exit with code 1.
- `InvalidOperationException` — thrown by `CheckDocumentationCoverage` when called
  before `Parse`, or when no enforcement tier is configured via either the
  parameter or `VhdlGeneratorOptions.EnforceDocsVisibility`.

### Dependencies

- **VhdlAstParser** (internal) — called once per matched source file.
- **VhdlEmitter** (internal) — constructed and returned from `Parse`.
- **IApiGenerator** (ApiMarkCore) — the interface this class implements.
- **IDocumentationCoverageCapable** (ApiMarkCore) — the capability interface this
  class implements.
- **DocumentationCoverageChecker** (internal) — performs the actual scan on
  behalf of `CheckDocumentationCoverage`.
- **GlobFileCollector** (ApiMarkCore) — used to evaluate `Sources` glob patterns
  and return sorted, deduplicated file paths, and to name the real folders of the
  selected files that are not links (`GetReadRoots`).
- **FileScope** (Shared Package) — `Scope.Trusted`, `TryGetRealPath`, `Scope.Create`
  with `LinkMode.Within`, and `TryReadAllText` read the sources only inside those
  folders; see *FileScope*.

### Callers

- **ApiMark host / CLI** — constructs `VhdlGenerator` with a `VhdlGeneratorOptions`
  instance, calls `Parse` to obtain an `IApiEmitter`, and — when `--enforce-docs`
  is configured — calls `CheckDocumentationCoverage` via the
  `IDocumentationCoverageCapable` interface. VHDL enforcement is CLI-only today:
  `ApiMarkTask` (MSBuild) has no VHDL language support at all, so
  `CheckDocumentationCoverage` is reachable only through the `ApiMark.Tool` CLI.
