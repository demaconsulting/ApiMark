### Context

![Context Structure](CliView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

#### Purpose

Context is the command-line argument parser and output router for
ApiMarkTool. It exposes parsed flags and options as typed properties and
provides `WriteLine` and `WriteError` methods that route output to stdout,
stderr, and an optional log file. Argument parsing is performed by a private
`ArgumentParser` inner class using a single left-to-right pass over the
argument array.

#### Data Model

**Properties** (all `private init`; set during construction):

| Property | Type | Default | Description |
| :------- | :--- | :------ | :---------- |
| `Version` | `bool` | `false` | `--version` / `-v` flag |
| `Help` | `bool` | `false` | `--help` / `-?` / `-h` flag |
| `Silent` | `bool` | `false` | `--silent` flag |
| `Validate` | `bool` | `false` | `--validate` flag |
| `ResultsFile` | `string?` | `null` | Path from `--results` (alias: `--result`) |
| `HeadingDepth` | `int` | `1` | Value from `--depth` (range 1–6) |
| `Title` | `string?` | `null` | Text from `--title`; never empty or white space (see notes) |
| `NoTitle` | `bool` | `false` | `--no-title` flag |
| `CompactMembers` | `bool` | `false` | `--compact-members` flag |
| `KeepStalePages` | `bool` | `false` | `--keep-stale-pages` flag |
| `ManifestKey` | `string?` | `null` | Key from `--manifest-key`; always valid for `OutputManifest.IsValidKey` |
| `PageListPeers` | `string[]` | `[]` | Folders from repeated `--page-list-peer`, as given, in order |
| `Language` | `string?` | `null` | First positional non-flag token |
| `Assembly` | `string?` | `null` | Path from `--assembly` |
| `XmlDoc` | `string?` | `null` | Path from `--xml-doc` |
| `Includes` | `string[]` | `[]` | Plain directory paths from repeated `--includes` |
| `ApiHeaders` | `string[]` | `[]` | Ordered patterns from repeated `--api-headers` (may start with `!`) |
| `Sources` | `string[]` | `[]` | Ordered glob patterns from repeated `--source` (see notes) |
| `Output` | `string?` | `null` | Directory from `--output` |
| `Visibility` | `string?` | `null` | Value from `--visibility` (see notes) |
| `IncludeObsolete` | `bool` | `false` | `--include-obsolete` flag |
| `LibraryName` | `string?` | `null` | From `--library-name`; optional, used for C++ `api.md` heading |
| `LibraryDescription` | `string?` | `null` | From `--library-description`; optional, omitted when null |
| `LibraryDescriptionFile` | `string?` | `null` | Markdown file path from `--library-description-file`, as given |
| `NamespaceDocs` | `string[]` | `[]` | `Namespace=path` entries from repeated `--namespace-doc`, in order (see notes) |
| `Defines` | `string[]` | `[]` | Preprocessor definitions from `--defines` (see notes) |
| `CppStandard` | `string?` | `null` | C++ language standard from `--cpp-standard` (see notes) |
| `ClangPath` | `string?` | `null` | Clang path from `--clang-path`; optional, auto-discovered when null |
| `ClangTimeoutMilliseconds` | `int?` | `null` | Clang timeout from `--clang-timeout-ms` (see notes) |
| `ClangArgs` | `string[]` | `[]` | Clang arguments from repeated `--clang-arg`, in order (see notes) |
| `Format` | `OutputFormat` | `GradualDisclosure` | Output format from `--format` (see notes) |
| `Excludes` | `string[]` | `[]` | Wildcard patterns from repeated `--exclude` |
| `ReferencePaths` | `string[]` | `[]` | Referenced assembly DLL paths from repeated `--reference-paths` (see notes) |
| `ExternalLinks` | `string[]` | `[]` | Raw `Assembly=path` entries from repeated `--external-link` (see notes) |
| `EnforceDocs` | `string?` | `null` | Enforcement visibility tier from `--enforce-docs` (see notes) |
| `EnforceDocsSeverity` | `string` | `"Warning"` | From `--enforce-docs-severity` (`Warning` or `Error`) |

**Property notes**:

- `Sources`: `!`-prefixed patterns are exclusions.
- `Visibility`: `null` when not supplied so `Program` applies the per-language default (dotnet `PublicAndProtected`,
  cpp and vhdl `Public`).
- `Defines`: the comma-separated value is split into entries of the form `NAME` or `NAME=value`.
- `CppStandard`: for example `c++17`; optional, the tool defaults to `c++17` when null.
- `ClangTimeoutMilliseconds`: the clang subprocess timeout in milliseconds; optional, falls back to
  `APIMARK_CLANG_TIMEOUT_MS` then a built-in 120000ms default when null.
- `ClangArgs`: each `--clang-arg` value is kept verbatim and in command-line order; a value may start with `-`
  (such as `--target=arm-none-eabi`) unless it is one of the tool's own option names, which is reported as a missing
  value. Blank values (from empty MSBuild list entries) are skipped. `Program` passes the list to clang after the
  tool's own arguments.
- `Format`: `gradual` maps to `GradualDisclosure` and `single-file` maps to `SingleFile`.
- `ReferencePaths`: used to resolve cross-assembly `<inheritdoc/>`.
- `ExternalLinks`: blank values are skipped.
- `NamespaceDocs`: split at the first `=` (the path may hold more); blank values are skipped; namespaces are
  trimmed and compared exactly (ordinal), so mapping one namespace twice is an argument error.
- `EnforceDocs`: `Public`, `PublicAndProtected`, or `All`; absent disables enforcement.

**Scope** (`DemaConsulting.FileScope.Scope`, read-only property) — the run's trusted scope,
created with `Scope.Trusted()` when the context is created: its base folder is the working
directory at that moment, it follows links, and it enforces no roots. The `--output` folder is
resolved through it, and the `--page-list-peer` folders are compared through it
(`OutputManifest.FindPeerSharingFolder`), so a later change of the working directory does not move
them. Disposed by `Dispose` (a trusted scope holds
no handles).

**Private fields**:

- `_logWriter` (`StreamWriter?`) — the optional log file writer; `null` when
  `--log` was not specified.
- `_hasErrors` (`bool`) — set to `true` by any call to `WriteError`; used
  to compute `ExitCode`.

**Derived property**:

- `ExitCode` (`int`) — returns `1` when `_hasErrors` is `true`; `0` otherwise.

#### Key Methods

**Context.Create(string[] args)** — Static factory; the only public
construction path.

- *Parameters*: `string[] args` — raw command-line arguments from the host.
- *Returns*: A new fully populated `Context` instance.
- *Algorithm*: Creates an `ArgumentParser`, calls `ParseArguments`, copies
  all parsed values to a new `Context` via property initializers, then rejects a
  page list peer in the output folder (`RejectPageListPeerInSameFolder`, below) and
  only then optionally opens the log file; when either throws, the new context is
  disposed and the exception propagates. Before any flag parsing occurs, `ParseArguments`
  expands any `@<file>` response-file tokens found anywhere in `args` into
  their constituent arguments — one argument per non-blank line of the
  referenced file, in a single non-recursive pass (a line read from a
  response file is never itself re-checked for a leading `@`) — so the rest
  of parsing is unaware of the substitution. This convention lets
  MSBuild-driven invocations (e.g. a large, harvested `ApiMarkReferencePaths`
  list) avoid operating-system command-line length limits by writing
  arguments to a file and passing a single `@<file>` token instead. A leading
  `@@` escapes a literal leading `@` in an argument value (e.g. a
  `--library-name` beginning with `@`), stripping exactly one `@` and passing
  the rest through unexpanded, so a legitimate value is never misinterpreted
  as a response-file token. Each
  `--includes` flag appends a single
  directory path to the `Includes` list; each `--api-headers` flag appends
  a single pattern string (which may start with `!`) to the `ApiHeaders`
  list, preserving order for gitignore-style evaluation; each `--source` flag
  appends a single glob pattern string (which may start with `!`) to the
  `Sources` list, preserving order for gitignore-style evaluation; each
  `--exclude` flag appends a single wildcard pattern string to the `Excludes`
  list; each `--reference-paths` flag appends a single referenced assembly DLL
  path to the `ReferencePaths` list; each `--external-link` flag appends one `Assembly=path` entry
  to the `ExternalLinks` list (a blank or whitespace-only value is skipped because MSBuild
  semicolon-splitting can produce empty segments; otherwise the value must contain a non-blank
  assembly name, a `=` separator at position greater than zero, and a non-blank path, or
  `ArgumentException` is thrown; the value must not be one of the tool's own options). Duplicate and
  case-differing names are all retained — last-wins, case-insensitive resolution is performed
  by `Program`. `--enforce-docs` and `--enforce-docs-severity` each take a single
  string value with no accumulation semantics — later flags overwrite
  earlier ones, matching `--visibility` and `--output`.
- *Preconditions*: `args` must be non-null.
- *Postconditions*: All properties reflect the parsed argument values; no
  `--page-list-peer` is the output folder; log file is open if `--log` was specified.
- *Exceptions*: `ArgumentException` on unknown flag, missing required
  value, a response-file token (`@<file>`) referencing a file that does
  not exist or cannot be read, or a `--page-list-peer` that is the output
  folder; `InvalidOperationException` if the folder of
  the log file cannot be created or the log file cannot be opened.

**RejectPageListPeerInSameFolder()** (private) — When `PageListPeers` is not empty
and `Output` is not blank, calls `OutputManifest.FindPeerSharingFolder(Scope, Output,
PageListPeers)` (ApiMarkCore), so the peers are resolved against the same working
directory as the output folder. When a peer is the same folder after links, short
names, and case, it throws `ArgumentException` (without a parameter name) with the
message `the output folder '<output>' is also the folder '<peer>' of another output
of this build that uses the page list '<list name>', so each would delete the other's
pages. Give the outputs different keys (in MSBuild, rename one ApiMarkOutput item) or
different output folders.`; `Program.Main` prints it as `Error: <message>` on standard
error and returns exit code 1. Two outputs that share one page list in one folder would
each delete the other's pages on every run, so the check runs before the log is
opened: a clashing run creates nothing, not even its log or the log's folder, which
may be the shared output folder. As for every argument error, the message goes to
standard error also with `--silent`, because no log exists yet; the MSBuild task logs
standard error lines as build errors. Without `--output` nothing is compared; the
missing option is reported by `Program`.

**OpenLogFile(string logFile)** (private) — Creates the missing folders of the log file
(`Directory.CreateDirectory`), then opens the file with a `StreamWriter` (UTF-8 without a
byte-order mark, replacing any earlier content) with `AutoFlush` enabled, so every entry is in
the file even if the tool stops before `Dispose`. Any failure (a file where a folder must be, or
an operating-system error) is wrapped in an `InvalidOperationException`.

**KnownOptions** (private, in `ArgumentParser`) — the exact set of option names
the parser recognizes: the global options and the options of every language
subcommand. `GetRequiredStringArgument` checks the token after an option that
takes a value against this set, so `--log --silent` is reported as a missing
value rather than a log file named `--silent`. Any other value, including one
that starts with `-`, is accepted. The set is kept in step with the cases of
`ParseArgument`.

**`--depth` range and validation**: `--depth` accepts integer values in the range 1–6.
The value is the level of the first heading; the emitters shift every other heading with it,
so it is not a limit on how deep the output goes.
Values outside 1–6 or non-integer values throw `ArgumentException` during parsing.
Context validates only that the value is an integer in the range 1–6 (valid ATX heading
levels in Markdown). It does not enforce format-specific constraints such as the single-file
depth limit (depth ≤ 3); those are cross-argument constraints discoverable only after both
`--depth` and `--format` are known, and are therefore enforced by the program layer in
`Program.RunToolLogic` after all arguments have been parsed.

**`--title` and `--no-title`**: `--title` takes one value; an empty or white-space value throws `ArgumentException` with
the message `--title requires a non-empty title; use --no-title to omit the heading`, so a user who meant "no heading"
is pointed at the flag that does that. `--no-title` and `--compact-members` are valueless flags. All three are in
`KnownOptions`, so none is taken as another option's value. `--keep-stale-pages` is a valueless global flag too, also in
`KnownOptions`; it sets `KeepStalePages`, which `Program.RunToolLogic` uses to keep, rather than delete, the pages an
earlier run wrote that this run does not write. Context does not reject the two together: that is a cross-argument rule
enforced by `Program.RunToolLogic`, like the single-file depth limit.

**`--manifest-key`**: a global option that takes one value, the key of the run's page list in the output folder. It is
in `KnownOptions`. The value must pass `OutputManifest.IsValidKey` (ApiMarkCore): 1 to `OutputManifest.MaxKeyLength`
(64) ASCII letters, digits, `-` and `_`, starting with a letter or digit. Any other value throws `ArgumentException`
with the message `--manifest-key requires 1 to 64 letters, digits, '-' or '_', starting with a letter or digit, got
'<value>'`, so a key can never name a file outside the output folder. The value is kept as given in `ManifestKey`;
`OutputManifest` lower-cases it for the file name. Absent, `ManifestKey` is `null` and the plain page list is used.

**`--page-list-peer`**: a global option that takes one value and may be repeated: the output folder of another output
of the build that uses the same page list. It is in `KnownOptions`, so it is never taken as another option's value,
and a missing value is an `ArgumentException` (`--page-list-peer requires a directory path argument`). The values are
kept as given, in order, in `PageListPeers`; `Create` compares them with the output folder before it opens the log
(`RejectPageListPeerInSameFolder`).

**Context.WriteLine(string message)** — Writes a line to stdout and to the
log file.

- Stdout output is suppressed when `Silent` is `true`.
- Log file write is unconditional when a log file is open.

**Context.WriteError(string message)** — Sets `_hasErrors = true` and writes
to stderr (in red) and to the log file.

- Stderr output is suppressed when `Silent` is `true`.
- `_hasErrors` is set unconditionally; `ExitCode` returns `1` from this
  point forward regardless of `Silent`.

**Context.Dispose()** — Closes and disposes the log file writer.

#### Error Handling

- Unknown flags throw `ArgumentException` with the unsupported argument
  name in the message ("Unsupported argument '{arg}'").
- Flags that require a value (e.g., `--assembly`) throw `ArgumentException`
  when the value token is absent ("{option} requires {description}") or is one
  of the tool's own option names ("{option} requires {description} but got
  another flag '{value}'").
- Argument exceptions are created without a parameter name, so the message
  that `Program` prints is exactly the text above, with no
  `(Parameter 'args')` suffix.
- A malformed `--external-link` value (no `=`, empty or whitespace-only assembly name, or empty or whitespace-only path)
  throws `ArgumentException` whose message names `--external-link` and the offending value.
- A malformed `--namespace-doc` value (no `=`, or a blank namespace or path) throws `ArgumentException` naming
  `--namespace-doc` and the value; a namespace given twice throws one naming the namespace.
- A `@<file>` response-file token referencing a missing or unreadable file
  throws `ArgumentException` naming the offending response-file path, rather
  than propagating the underlying `IOException`/`UnauthorizedAccessException`
  or silently ignoring the token.
- A `--page-list-peer` that is the output folder throws `ArgumentException`
  before the log file is opened (see `RejectPageListPeerInSameFolder`); the
  context created so far is disposed.
- Log file open failures, including a folder of the log file that cannot be
  created, throw `InvalidOperationException` wrapping the original exception
  ("Failed to open log file '{path}': {detail}").
- No exception is thrown by `WriteError`; errors are communicated through
  `ExitCode`.

#### Dependencies

- **DemaConsulting.FileScope (Shared Package)** — `Scope.Trusted()` creates the run's scope;
  see *FileScope*.
- **OutputManifest** (ApiMarkCore) — `IsValidKey` and `MaxKeyLength` check `--manifest-key`;
  `FindPeerSharingFolder` and `GetFileName` reject a `--page-list-peer` that is the output folder
  before the log is opened.
- **.NET runtime** — `System.IO.StreamWriter` and `System.Console`.

#### Callers

- **Program** — creates a `Context` instance in `Main` via
  `Context.Create(args)` and passes it to `Program.Run`. Disposes the
  context after `Run` returns.
- **Validation** — creates child `Context` instances via
  `Context.Create(childArgs)` to run self-tests in isolation and capture
  their output to a temporary log file.
