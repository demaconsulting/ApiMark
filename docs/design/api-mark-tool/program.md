## Program

![Program Structure](ApiMarkToolView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

Program is the CLI entry point for ApiMarkTool. It hands the `help` command to
`HelpCommand`, otherwise parses command-line arguments
via the `Context` class, dispatches to the appropriate priority path (version, help,
self-validation, or main tool logic), constructs the appropriate `IApiGenerator`
implementation for the requested language using a language switch, calls `Parse` to
obtain an `IApiEmitter`, and calls `Emit` with an `EmitConfig` constructed from the
CLI options. It is the sole public CLI surface of ApiMarkTool.

### Data Model

**Program**: Static class — contains the CLI entry point, dispatch logic, generator
construction, and help/banner printing.

**Program.Version** (public static `string` property): Returns the informational
version string read from `AssemblyInformationalVersionAttribute` via reflection, with
fallback to `AssemblyVersion`, then `"0.0.0"`. Used by `PrintBanner`
and `Run` when responding to `--version`.

**Program constants** (private `const`): `MaxInlineDescriptionLines` (`20`) and `MaxInlineDescriptionCharacters`
(`2000`), the limits of an inline `--library-description` above which `LongInlineDescriptionWarningCode`
(`"APIMARK001"`) is written.

**Context** (`Cli/Context.cs`): See *Cli Subsystem Design* (`cli.md`) and
*Context Unit Design* (`cli/context.md`) for the full data model and interface.

**Validation** (`SelfTest/Validation.cs`): See *SelfTest Subsystem Design*
(`self-test.md`) and *Validation Unit Design* (`self-test/validation.md`) for
the full design.

### Key Methods

**Program.Main**: CLI entry point.

- *Parameters*: `string[] args` — command-line arguments from the host environment.
- *Returns*: `int` — exit code; 0 on success, 1 on error; for the `help` command, the exit
  code of `HelpCommand` (see *Help Command* in the ApiMarkTool system design).
- *Preconditions*: None — `Main` handles all argument parsing errors gracefully.
- *Postconditions*: On success, the output directory contains a complete Markdown
  tree for the requested component. On error, a descriptive message is written to
  stderr and the process exits non-zero.

Execution steps: first call `HelpCommand.Default.TryRun(args, out exitCode)` — the `help`
command is not an option or a language, so `Context.Create` would not recognize it — and
return that exit code when the help command answers; otherwise create `Context` from args,
call `Run`, and return `context.ExitCode`.
Any exception for which `IsExpectedError` returns true is caught, written to
`Console.Error` as `"Error: {message}"`, and exit 1 is returned. All other exceptions
are written to `Console.Error` as `"Unexpected error: {message}"` and re-thrown.

**Program.IsExpectedError** (internal static): Classifies an exception that reached `Main`.

- *Parameters*: `Exception ex` — the exception; not null.
- *Returns*: `bool` — true for `ArgumentException`, `InvalidOperationException`, `IOException`
  (and its subclasses, such as `FileNotFoundException`), `UnauthorizedAccessException`,
  `FormatException`, `InvalidDataException`, and the exceptions of the parsers the tool uses:
  `JsonException` (the clang JSON AST), `XmlException` (XML documentation files), and
  `BadImageFormatException` (an assembly that Mono.Cecil cannot read); false otherwise.
- *Preconditions*: None.
- *Postconditions*: None; the method has no side effects.

The listed failures are caused by what the user supplied (arguments, files, or data), so they
are reported as a plain error rather than as a defect. The VHDL parser collects its syntax
errors into an `InvalidOperationException`, and the tool has no network code, so no other
exception types are listed. This is the single place to extend when a new parser is added.

**Program.Run** (public static): Priority-ordered dispatch method.

- *Parameters*: `Context context` — fully initialized context.
- Priority 1: `--version` — writes version string, returns immediately (no banner).
- Banner is printed for all paths that do not return at Priority 1.
- Priority 2: `--help` — prints help text.
- Priority 3: `--validate` — calls `Validation.Run`.
- Priority 4: main tool logic via `RunToolLogic`.

**Program.RunToolLogic** (private static): Validates required options, constructs
the generator, and calls `Parse` then `Emit`.

- *Parameters*: `Context context`.
- Validates `Language` and `Output` for all subcommands; additionally validates `Assembly` and
  `XmlDoc` for dotnet, `Includes` for cpp, and at least one non-exclusion `--source` pattern
  (i.e. a pattern not prefixed with `!`) for vhdl; calls `context.WriteError` and `PrintHelp`
  if any are missing.
- A run with a `--page-list-peer` that is the output folder never reaches this method:
  `Context.Create` rejects it with an `ArgumentException` before it opens the log, which `Main`
  prints as `Error: <message>` with exit code 1, so nothing is written (see *Context*).
- Rejects `--title` combined with `--no-title` (in either format) with
  `context.WriteError("Error: --title and --no-title cannot be used together.")` and exits
  without constructing the generator. Silently preferring one would hide a contradictory
  configuration, for example from MSBuild properties merged from several files.
- Rejects a non-blank `--library-description` combined with a non-blank
  `--library-description-file` with `Error: --library-description and --library-description-file cannot be
  used together (MSBuild: ApiMarkLibraryDescription and ApiMarkLibraryDescriptionFile).` and exits without
  constructing the generator, for the same reason. A blank value counts as not given, as the MSBuild task
  forwards no empty property.
- Calls `WarnOnLongInlineDescription` after the option checks and before the generator is built.
- Rejects `--namespace-doc` for the `vhdl` subcommand with `Error: --namespace-doc is not supported for the vhdl
  subcommand; VHDL has no namespaces.` and exits without constructing the generator, so a mapping is never
  silently dropped.
- Inside the `try` block, calls `ReadLandingText` and then `ReadNamespaceDocs` before `CreateGenerator`, so a
  missing or invalid file fails (through the catch-all `context.WriteError`) before any page is written or deleted.
- Enforces the single-file format depth constraint: if `Format` is `SingleFile` and
  `HeadingDepth` is greater than `GetMaxSingleFileDepth(context)`, calls
  `context.WriteError` with the diagnostic `--depth must be 1-{max} for single-file output
  (member headings would exceed H6 at depth {N}).` and exits without constructing the
  generator. This check is placed here rather than in `Context` because it is a
  cross-argument constraint (requiring knowledge of `--format`, `--depth`, and the heading
  options) that can only be evaluated after the full argument list is parsed. The
  single-file emitters render member headings at `depth+3`; a depth above the limit would
  produce H7+ headings unsupported by CommonMark.
- Documentation-coverage enforcement dispatches polymorphically across all three
  languages: when `--enforce-docs` is set, `RunToolLogic` calls
  `generator.Parse(context)` first, then (before constructing the
  `IMarkdownWriterFactory` or calling `Emit`) checks whether the constructed
  generator implements `IDocumentationCoverageCapable`. When it does — true for
  `dotnet`, `cpp`, and `vhdl` today — `RunToolLogic` calls
  `coverageCapable.CheckDocumentationCoverage(context.EnforceDocs)` and passes
  the result to `ReportDocumentationCoverage`. When it does not (a defensive
  fallback for a future generator that has not yet adopted the capability),
  `RunToolLogic` writes an informational `context.WriteLine` note instead of
  failing. This ordering is mandatory: `Emit` disposes generator-owned parsed
  state (for example, the DotNet assembly), so the coverage check must run
  strictly between `Parse` and `Emit`.
- Calls `CreateGenerator(context, landingText, namespaceDocs)`, then `generator.Parse(context)` to get an
  `IApiEmitter`, resolves the output folder once through the run's scope
  (`context.Scope.Resolve(context.Output)`, against the working directory captured when the
  context was created), constructs the `FileMarkdownWriterFactory` for that folder, then calls
  `emitter.Emit(factory, emitConfig, context)` where
  `emitConfig` is constructed from `context.Format`, `context.HeadingDepth`,
  `context.Title`, `context.NoTitle` (as `OmitTitle`), and `context.CompactMembers`.
  All exceptions are caught and routed to `context.WriteError`.
- After `Emit` returns, calls `OutputManifest.Update(outputDirectory, context.ManifestKey,
  factory.WrittenFiles, removeStale: !context.KeepStalePages, context)`. This writes the run's
  page list in the output folder (`.apimark-manifest`, or `.apimark-manifest-<key>` with
  `--manifest-key`) and, unless `--keep-stale-pages` was given, deletes the pages that list named
  before that were not written again, but never a page that another page list in the folder
  names. It runs only after every page is written, so a run never deletes a
  page before its replacement exists. A page list that cannot be written is a `Warning:` from
  `OutputManifest`: nothing is deleted, the list on disk is either the earlier one or the new one (both
  still name the stale pages for a later run), and the exit code is unchanged.
  Documentation-coverage failures
  at `Error` severity do not stop `Emit`, so the cleanup still runs and the exit code stays 1.
- When `Emit` throws, calls `TryRecordPagesAfterFailure` and rethrows, so the original
  error is reported as before. A run that stops before the factory exists (missing options,
  argument or generator errors) does not touch the page list.

**Program.TryRecordPagesAfterFailure** (private static): Best-effort
`OutputManifest.Update(outputDirectory, context.ManifestKey, ..., removeStale: false, ...)`
after a failed `Emit`, so the pages are recorded in the same page list a successful run with
the same `--manifest-key` uses. It lists the
pages the failed run published (so a later successful run can delete those it does not write
again; a page whose writing failed partway was not published and keeps its earlier content)
and deletes no page, because the earlier pages may be all the user has until the
error is fixed. A page list that cannot be written is reported by `OutputManifest` itself
as a `Warning:` line; any other exception while recording, expected or not, is written as a
`Warning:` line here and not rethrown, so the emit error is always the one the user sees.

**Program.WarnOnLongInlineDescription** (private static): Writes the coded warning `APIMARK001` through
`IContext.WriteWarning` when the inline `--library-description` is longer than `MaxInlineDescriptionLines` (20)
lines or `MaxInlineDescriptionCharacters` (2,000) characters. The text is measured after `\r\n` and lone `\r` become
`\n` and the trailing `\n` are removed, so CRLF counts as one line break and a final line ending adds no line; lines
are the `\n`-separated lines and characters are `string.Length`. Exactly the limits do not warn. The message names
the counts and suggests `--library-description-file` (MSBuild: `ApiMarkLibraryDescriptionFile`), for example the
package README. A warning never changes the exit code, and a description file is never measured.

**Program.ReadLandingText** (private static): Returns the landing text: the content of the
`--library-description-file` when one was given (through `ReadMarkdownFile`), otherwise the inline
`--library-description`.

**Program.ReadNamespaceDocs** (private static): Reads the file of each `--namespace-doc` entry (split at its first
`=`, both sides trimmed) through `ReadMarkdownFile` and returns an ordinal dictionary of namespace to text, leaving
out a file that holds only white space. Error messages name the namespace: `Namespace doc file '<path>' for
namespace '<ns>' was not found ('<full path>').`

**Program.ReadMarkdownFile** (private static): Reads one operator-named Markdown file for `ReadLandingText` and
`ReadNamespaceDocs`; the parameters `kind` and `qualifier` give the wording of its messages.

- The file is an operator-named input and is read with plain .NET I/O (see *FileScope*). The path is resolved
  through `context.Scope.Resolve` against the working directory captured when the context was created, as
  `--output` is; the MSBuild task starts the tool in the project folder, so there it is relative to the project.
- The bytes are decoded with a strict `UTF8Encoding` (`throwOnInvalidBytes: true`) and a leading byte order mark
  is removed; line endings are left to `MarkdownFragment` and the writer.
- A missing file throws `FileNotFoundException` (`Library description file '<path>' was not found ('<full
  path>').`); invalid UTF-8 throws `InvalidDataException` (`... is not valid UTF-8 ...`). Both reach the
  catch-all of `RunToolLogic`: `Error:` and exit code 1.
- A file holding only white space returns `null`, the same as no description, so .NET falls back to the
  `AssemblyDescriptionAttribute`.

**Program.GetMaxSingleFileDepth** (private static): Returns the largest `--depth` value that keeps every single-file
heading at H6 or above: 3 (three levels below the first heading: namespace, type, member), plus 1 when `NoTitle` is set
because the top heading level is removed, plus 1 when `CompactMembers` is set because the member level is written as
entries, not headings (so the diagnostic names the type headings in that case). Deriving the limit from the deepest
heading actually written lets an option that removes a level raise the limit, while the default message stays
`--depth must be 1-3 for single-file output`.

**Program.ReportDocumentationCoverage** (private static): Writes the
documentation-coverage scan results to the context output stream, and signals
a build failure via `context.WriteError` when the configured severity is
`Error` and at least one violation was found.

- *Parameters*: `Context context`; `DocumentationCoverageResult result` — the
  scan result from `IDocumentationCoverageCapable.CheckDocumentationCoverage`
  on whichever generator is active for the selected language.
- *Algorithm*: Parses `context.EnforceDocsSeverity` into the private
  `EnforcementSeverity` enum (`Warning`, `Error`), throwing `ArgumentException`
  for an unrecognized value. Writes one line per undocumented item, followed
  by a single summary line reporting the undocumented/checked counts. Calls
  `context.WriteError` exactly once — never per item — only when
  `result.HasViolations` is `true` and severity is `Error`; this keeps the
  console output proportionate to a single logical failure rather than
  flooding the error channel with one entry per undocumented item.
- *Reporting scope*: Console-only for v1 — there is no new results-file
  format; enforcement reuses the existing `Context.WriteError`/`ExitCode`
  mechanism that already gates the process exit code for every other kind of
  tool error.

**Program.CreateGenerator** (private static): Constructs and returns an
`IApiGenerator` configured from the parsed context.

- *Parameters*: `Context context` — fully parsed CLI context; `string? landingText` — the library description
  from `ReadLandingText`, or `null` when none was given; `IReadOnlyDictionary<string, string> namespaceDocs` — the
  namespace texts from `ReadNamespaceDocs`, passed as `NamespaceDocs` to the .NET and C++ generator options.
- *Returns*: `IApiGenerator` — language-specific generator instance.
- *Preconditions*: `context.Language` must be a recognized, implemented subcommand.
- Throws `ArgumentException` for invalid `Visibility` values; throws
  `NotSupportedException` for unrecognized or not-yet-implemented language
  identifiers.
- For the `cpp` language, `CppGeneratorOptions` is populated with `PublicIncludeRoots` (from `context.Includes`),
  `ApiHeaderPatterns` (from `context.ApiHeaders`), and the other cpp-specific options (`LibraryName`, `Description`,
  `Defines`, `CppStandard`, `Visibility`, `IncludeDeprecated`, `ClangPath`, `ClangTimeoutMilliseconds`), and
  `AdditionalCompilerArguments` is set from `context.ClangArgs` (the `--clang-arg` values, in order). The `LibraryName`
  is resolved from `context.LibraryName` when set; otherwise it falls back to the last segment of `context.Output`, or
  `"Library"` if the output path is also absent.
- For the `dotnet` language, `DotNetGeneratorOptions.ReferencePaths` is
  populated from `context.ReferencePaths` — the accumulated `--reference-paths`
  values — so `DotNetGenerator` can resolve cross-assembly `<inheritdoc/>`
  targets against the referenced assemblies alongside the primary assembly and
  exclude patterns.
- For the `dotnet` language, `DotNetGeneratorOptions.LibraryDescription` is
  populated from the `landingText` parameter (the file text or the inline description), mirroring the equivalent cpp
  (`CppGeneratorOptions.Description`) and vhdl (`VhdlGeneratorOptions.Description`)
  mappings below, so the `dotnet` subcommand also honors an explicitly-supplied
  `--library-description` / `ApiMarkLibraryDescription` override for the `api.md`
  introduction paragraph rather than silently ignoring it.
- *Visibility resolution*: `context.Visibility` is `null` when `--visibility` was not
  supplied. In that case `CreateGenerator` applies the per-language default:
  `PublicAndProtected` for `dotnet` (protected members are part of the inheritance API
  surface), and `Public` for `cpp` and `vhdl`. The resulting string is parsed
  case-insensitively into the dotnet `ApiVisibility` enum; an unknown value throws
  `ArgumentException`. For `cpp` the ordinal is cast to `ApiMark.Cpp.ApiVisibility`
  (identical values). `vhdl` has no visibility concept, so the value is parsed only
  for uniform validation and is not forwarded to `VhdlGeneratorOptions`.
- For the `dotnet` language, `DotNetGeneratorOptions.ExternalLinks` is populated by
  `ParseExternalLinks(context.ExternalLinks)` (see below).
- For the `vhdl` language, `VhdlGeneratorOptions` is populated with `Sources`
  (from `context.Sources`), `LibraryName` (from `context.LibraryName`, same
  fallback as C++), and `Description` (from `context.LibraryDescription`).
- `--enforce-docs` is validated per-subcommand, before construction, so an
  invalid value fails fast for all three languages uniformly: for `dotnet` and
  `cpp`, `context.EnforceDocs` is parsed as the corresponding language's
  `ApiVisibility` enum (case-insensitive), throwing `ArgumentException` with
  the invalid value included in the message when parsing fails, and the parsed
  tier is assigned to `DotNetGeneratorOptions.EnforceDocsVisibility` or
  `CppGeneratorOptions.EnforceDocsVisibility` respectively; for `vhdl`,
  `context.EnforceDocs` is validated against the same three-word vocabulary
  (reusing the dotnet `ApiVisibility` enum purely for consistent validation
  and error messages) but the parsed enum value is discarded — only the raw
  string is forwarded to `VhdlGeneratorOptions.EnforceDocsVisibility`, since
  VHDL has no visibility concept and treats all three tiers identically (see
  `ApiMark.Vhdl.DocumentationCoverageChecker`). When `context.EnforceDocs` is
  absent, each language's `EnforceDocsVisibility` option remains `null`/empty
  and enforcement stays disabled — the same conservative-default reasoning
  applied to every other opt-in CLI flag.

**Program.ParseExternalLinks** (private static): Converts the raw `Assembly=path`
entries of `Context.ExternalLinks` into the dictionary consumed by
`DotNetGeneratorOptions.ExternalLinks`.

- *Parameters*: `string[] entries` — entries already validated by `Context` (non-empty
  assembly name and non-empty path around the first `=`).
- *Returns*: `Dictionary<string, string>` keyed with `StringComparer.OrdinalIgnoreCase`
  by trimmed assembly name; the value is the trimmed path or URL.
- *Algorithm*: for each entry split at the first `=`; later entries for the same
  assembly (compared case-insensitively) replace earlier ones (last wins). An entry
  without a name before the `=` (including one with no `=` at all) is skipped
  defensively rather than throwing, although `Context` never produces such entries.
- Downstream validation of the path or URL (relative path or `http(s)` only) and of
  the referenced DLL is performed by `DotNetGenerator`, not by Program.

**Program.PrintBanner** (private static): Prints the application banner (tool name,
version, copyright line, and a blank line).

**Program.PrintHelp** (private static): Prints usage, the global options, and one line per
language that points to its help topic (`apimark help dotnet`, `cpp`, `vhdl`) to the context
output stream; the language-specific options are described in those topics. Every line fits
80 columns, with long descriptions wrapped under the description column. The `--depth` entry
states that the option sets the level of the first heading, that all other headings move with
it, and that it is not a limit on how deep the output goes. The global options include
`--keep-stale-pages` and `--manifest-key KEY`, which names the run's page list so runs that
share one `--output` folder keep each other's pages. The usage synopsis
includes the
line `apimark help [topic]` (taken from `HelpCommand.ToolName`), and the text ends with a
blank line and `HelpCommand.Default.Footer`, the pointer to the help command. Called for
`--help` and after each missing-option error in `RunToolLogic`.

### Error Handling

Argument parsing errors in `Context.Create` (unrecognized flags, missing values)
throw `ArgumentException`, which is caught in `Main`, written to `Console.Error`
as `"Error: {message}"`, and returns exit code 1. Log file open failures
(including a folder of the log file that cannot be created) throw
`InvalidOperationException`, handled the same way. These errors are found before
the `Context` exists, so `--silent` and `--log` do not apply to them. Generator
construction and execution errors inside
`RunToolLogic` are caught locally and routed to `context.WriteError` so that
`context.ExitCode` becomes 1 without an unhandled-exception stack trace; like
every error reported through the context, `--silent` hides them from the console
and `--log` records them.
An invalid `--enforce-docs` value throws `ArgumentException` from
`CreateGenerator`; an invalid `--enforce-docs-severity` value throws
`ArgumentException` from `ReportDocumentationCoverage` — both are caught by
the same `try`/`catch` in `RunToolLogic` and routed to `context.WriteError`.
Any other expected failure (see `IsExpectedError`) that escapes to `Main` is
written to `Console.Error` as `"Error: {message}"` with exit code 1. Unexpected
exceptions propagated out of `Main` are written to `Console.Error` as
`"Unexpected error: {message}"` and re-thrown. Messages passed to
`context.WriteError` carry their own `Error:` prefix, because `WriteError` adds
none.

### Dependencies

- **HelpCommand** (Cli subsystem) — answers the `help` command before the options are
  parsed, and supplies the usage line tool name and the footer that ends the usage text —
  see *HelpCommand Unit Design* (`cli/help-command.md`).
- **Context** (Cli subsystem) — owns argument parsing and output routing; created by
  Program — see *Cli Subsystem Design* (`cli.md`) and *Context Unit Design*
  (`cli/context.md`).
- **Validation** (SelfTest subsystem) — runs self-validation tests when `--validate`
  is specified — see *SelfTest Subsystem Design* (`self-test.md`) and *Validation
  Unit Design* (`self-test/validation.md`).
- **IApiGenerator** — Program references `IApiGenerator` from ApiMarkCore as the
  common interface for all language generators — see IApiGenerator Unit Design.
- **IApiEmitter** — Program calls `IApiEmitter.Emit` on the value returned by
  `IApiGenerator.Parse` — see IApiEmitter Unit Design.
- **EmitConfig** — Program constructs an `EmitConfig` from `Context.Format` and
  `Context.HeadingDepth` before calling `IApiEmitter.Emit` — see EmitConfig Unit Design.
- **FileMarkdownWriterFactory** — Program constructs it for the output folder, passes it
  to `Emit`, and reads its `WrittenFiles` afterward — see FileMarkdownWriterFactory Unit
  Design.
- **OutputManifest** — Program calls `OutputManifest.Update` after `Emit` to record the
  written pages and delete stale pages — see OutputManifest Unit Design.
- **IDocumentationCoverageCapable** — Program tests each constructed generator
  for this interface via `generator is IDocumentationCoverageCapable` and, when
  implemented, calls `CheckDocumentationCoverage(context.EnforceDocs)` between
  `Parse` and `Emit` when `--enforce-docs` was specified — see
  IDocumentationCoverageCapable Unit Design.
- **DotNetGenerator** — Program constructs `DotNetGenerator` for the `dotnet`
  language subcommand — see DotNetGenerator Unit Design.
- **CppGenerator** (ApiMarkCpp) — instantiated for the `cpp` subcommand — see
  ApiMarkCpp Component Design.
- **VhdlGenerator** (ApiMarkVhdl) — instantiated for the `vhdl` subcommand — see
  ApiMarkVhdl Component Design.

### Callers

N/A - entry point, called by the host environment (ApiMarkTask process spawn,
dotnet tool invocation, or CI pipeline script).
