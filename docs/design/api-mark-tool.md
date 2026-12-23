# ApiMarkTool

![ApiMarkTool Structure](ApiMarkToolView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

## Architecture

ApiMarkTool is organized into two subsystems (`Cli` and `SelfTest`) and one top-level
unit (`Program`). It is the .NET executable (`ApiMark.Tool.dll`) distributed as part of
the NuGet package `ApiMark.MSBuild` (under `tools/net10.0/`, rolling forward to later
runtimes) and optionally as a standalone dotnet tool in the NuGet package
`DemaConsulting.ApiMark.Tool`.

- `Cli` subsystem — provides the `Context` unit, which parses command-line arguments into
  typed properties and routes all program output (stdout, stderr, and an optional log file),
  and the `HelpCommand` unit, which answers the built-in `help` command from help cards
  embedded in the tool assembly.
- `SelfTest` subsystem — provides the `Validation` unit, which runs in-process
  self-validation tests when `--validate` is specified.
- `Program` unit — the CLI entry point; offers the arguments to `HelpCommand` first, otherwise
  creates a `Context`, dispatches to the appropriate action (version display, help,
  self-validation, or main tool logic), constructs the
  appropriate `IApiGenerator` implementation for the requested language subcommand, calls
  `Parse()` to obtain an `IApiEmitter`, then calls `IApiEmitter.Emit()` with an `EmitConfig`
  built from the parsed context.

ApiMarkTool targets `net10.0;net11.0` (multi-target). It is packaged as a
dotnet tool (`PackAsTool=true`, `ToolCommandName=apimark`). Because it runs as a
standalone process rather than inside the MSBuild host, language generators may
depend on any .NET library regardless of `netstandard2.0` support requirements.

## External Interfaces

**CLI (provided)**: Command-line interface invoked by ApiMarkTask and directly by
users or CI pipelines.

- *Type*: .NET executable (run via `dotnet ApiMark.Tool.dll` or `apimark` when
  installed as a dotnet tool).
- *Role*: Provider — ApiMarkTask and end users invoke the tool directly.
- *Contract*: `apimark help [topic]` when `help` is the first argument (see *Help Command*
  below); otherwise `apimark [options] [language [language-options]]`. Standard options:
  `-v, --version`, `-?, -h, --help`, `--silent`, `--validate`,
  `--results <file>` (alias: `--result <file>`), `--format <format>` (values:
  `gradual (default)`, `single-file`), `--depth <#>`, `--log <file>`, `--keep-stale-pages`,
  `--manifest-key <key>`, `--page-list-peer <dir>` (repeatable).
  Supported subcommands: `dotnet`, `cpp`, `vhdl`.
  Options for `dotnet`: `--assembly <path>`, `--xml-doc <path>`, `--output <dir>`,
  `--visibility <value>` (when omitted the default is per language: `PublicAndProtected` for
  `dotnet`, `Public` for `cpp` and `vhdl`), `--include-obsolete`, `--exclude <pattern>` (repeatable;
  wildcard namespace/type exclusion patterns), `--reference-paths <path>` (repeatable;
  referenced assembly DLL paths used to resolve cross-assembly `<inheritdoc/>`),
  `--library-description <text>` (overrides the assembly's compiled
  `AssemblyDescriptionAttribute` in the `api.md` introduction when set),
  `--library-description-file <path>` (reads that text from a UTF-8 Markdown file instead,
  resolved against the current folder; see the landing-text note below),
  `--namespace-doc <Namespace=path>` (repeatable; the text of that namespace's page from a UTF-8
  Markdown file, an equal alternative to a `NamespaceDoc` class; see the note below),
  `--external-link <Assembly=path>` (repeatable; maps a referenced assembly name to the relative
  path or http(s) URL of its separately generated ApiMark documentation; blank values are skipped),
  `--enforce-docs <value>` (accepted for
  all three languages, though VHDL enforcement covers only the public interface —
  entities, ports, generics, packages, and exports;
  values: `Public`, `PublicAndProtected`, `All`; enables documentation-coverage
  enforcement at the given visibility tier; disabled by default), `--enforce-docs-severity
  <value>` (values: `Warning` (default), `Error`; controls whether
  violations found by `--enforce-docs` fail the build).
  Options for `cpp`: `--includes <path>` (repeatable), `--api-headers <pattern>`
  (repeatable, ordered, supports `!` exclusion patterns),
  `--library-name <name>`, `--library-description <text>`, `--library-description-file <path>`,
  `--namespace-doc <Namespace=path>` (repeatable; `Namespace` is the C++ qualified name),
  `--defines <defs>`,
  `--cpp-standard <std>`, `--clang-path <path>`, `--clang-timeout-ms <ms>` (clang subprocess
  timeout in milliseconds; default 120000), `--output <dir>`,
  `--visibility <value>`, `--include-obsolete`.
  Options for `vhdl`: `--source <glob>` (repeatable, ordered, supports `!` exclusion patterns),
  `--output <dir>`, `--library-name <name>`, `--library-description <text>`,
  `--library-description-file <path>`.
  *Landing text*: the library description, inline or from the file, is Markdown; the emitters
  write it through `MarkdownFragment`, so its headings nest below the page heading (see
  *MarkdownFragment*). The two description options cannot be combined (exit 1). An inline
  description longer than 20 lines or 2,000 characters writes the coded warning line
  `Warning APIMARK001: ...` to stdout (`IContext.WriteWarning`), which never changes the exit code;
  the MSBuild task reports such lines as MSBuild warnings with their code.
  *Namespace text*: each `--namespace-doc` file is read the same way (strict UTF-8, byte order mark
  removed, relative to the current folder) and handed to the .NET or C++ generator by namespace. A
  namespace documented both by a file and by a `NamespaceDoc` class or a doc comment fails the run
  (exit 1); a file for a namespace without a page writes `Warning APIMARK002: ...` and is ignored.
  The `vhdl` subcommand rejects the option, because VHDL has no namespaces.
  Standard flags are valid anywhere in the argument list,
  before or after the language subcommand (single-pass parser). `--enforce-docs` and
  `--enforce-docs-severity` are validated per-subcommand and, when the constructed
  generator implements `IDocumentationCoverageCapable`, dispatched polymorphically to
  scan and report undocumented items — this applies uniformly to `dotnet`, `cpp`, and
  `vhdl`; see the ApiMarkTool Program design document for the full dispatch flow.
- *Constraints*: Exits 0 on success and 1 on error; writes a descriptive message to stderr;
  writes Markdown files to the directory specified by `--output`. The folders of the
  `--output` directory, the `--log` file, and the `--results` file are created when they do not
  exist.
  *Error reporting and `--silent`/`--log`*: argument errors (an unknown argument, a missing
  option value, or one of the tool's own options given in place of a value), and a log file
  that cannot be opened, are found while the `Context` is being created, before `--silent` and
  `--log` take effect, so they are always printed to stderr and never logged. Every error found
  after that is reported through `Context.WriteError`: `--silent` hides it from the console,
  `--log` records it, and the exit code is 1 either way. An expected failure that escapes to
  `Program.Main` is printed to stderr like an argument error.

**Help Command (provided)**: Built-in help, answered from help cards embedded in the tool
assembly.

- *Type*: CLI.
- *Role*: Provider — users, CI pipelines, and AI agents run `apimark help` from the shell.
- *Contract*: `apimark help` prints the topic index (the "Help topics" heading and one row of topic id and
  description per root topic) and `apimark help <topic>` prints a topic
  card with its examples; HelpCards adds `--example`, `--search`, and `--json`. Returns exit
  code 0 for success, 2 for a wrong help argument or an unknown topic, and 70 for a defective
  card catalog.
- *Constraints*: `help` must be the first argument. It is answered before the options are
  parsed, so `--silent` and `--log` do not apply, `@file` response files are not expanded, and
  no banner is printed.

**IApiGenerator / IApiEmitter (consumed)**: Program constructs language-specific `IApiGenerator`
implementations from ApiMarkCore and dispatches to them using the two-stage pipeline.

- *Type*: In-process .NET public API.
- *Role*: Consumer — Program constructs the appropriate `IApiGenerator`
  implementation for the requested language, calls `Parse()` to obtain an
  `IApiEmitter`, then calls `IApiEmitter.Emit()` with an `EmitConfig` built
  from the parsed `Context`.
- *Contract*: `IApiGenerator.Parse(IContext context)` returns `IApiEmitter`;
  `IApiEmitter.Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)`.
- *Constraints*: The generator must be fully configured from CLI options before
  `Parse` is called; `EmitConfig` must be constructed from the parsed context
  before `Emit` is called.

## Dependencies

- **ApiMarkDotNet**: Program constructs `DotNetGenerator` for the `dotnet` language
  subcommand — see ApiMarkDotNet System Design.
- **ApiMarkCpp**: Program constructs `CppGenerator` for the `cpp` subcommand — see
  ApiMarkCpp System Design.
- **ApiMarkVhdl**: Program constructs `VhdlGenerator` for the `vhdl` subcommand — see
  ApiMarkVhdl System Design.
- **ApiMarkCore**: Program references `IApiGenerator` from ApiMarkCore — see
  ApiMarkCore System Design.
- **DemaConsulting.TestResults**: Program uses `TrxSerializer` and `JUnitSerializer`
  from this package when writing `--validate` results to a file —
  see DemaConsulting.TestResults OTS Design.
- **DemaConsulting.HelpCards**: the `HelpCommand` unit uses this package to load, validate,
  and serve the built-in help cards for the `help` command — see *DemaConsulting.HelpCards
  Integration Design*.
- **DemaConsulting.FileScope** (Shared Package): `Context` holds the run's trusted scope, through
  which the `--output` folder is resolved and the `--page-list-peer` folders are compared;
  `Validation` runs each self-test in a `ScratchDirectory` — see *FileScope*.

## Risk Control Measures

N/A - not a safety-classified software item.

## Data Flow

1. The host environment (ApiMarkTask, user, or CI pipeline) invokes
   `dotnet ApiMark.Tool.dll [options] <language> [options]`.
2. Program offers the arguments to `HelpCommand` (Cli subsystem). When the first argument is
   `help`, `HelpCommand` writes the help answer to standard output (or an error to standard
   error) and Program exits with its exit code; the remaining steps do not run.
3. Program creates a `Context` object via `Context.Create(args)` (Cli subsystem), which
   parses the command-line arguments using a single-pass parser. When `--page-list-peer`
   folders were given (the MSBuild task passes the folders of the other `ApiMarkOutput` items
   with the same page list), `Context.Create` rejects the run with an argument error, before it
   opens the `--log` file and before anything is written, when one of them is the output folder
   after links, short names, and case (`OutputManifest.FindPeerSharingFolder`); Program prints
   the error and exits with code 1. Program then dispatches
   to the appropriate priority path (version, help, validate, or main tool logic).
4. Program validates that all required options for the requested language are
   present; exits non-zero with a usage message if any are missing.
5. Program constructs the appropriate `IApiGenerator` implementation based on the
   language subcommand (`DotNetGenerator` for `dotnet`; `CppGenerator` for `cpp`;
   `VhdlGenerator` for `vhdl`).
6. Program creates a `FileMarkdownWriterFactory` for the output directory, builds an
   `EmitConfig` from the parsed context (using `--format` and `--depth`), calls
   `IApiGenerator.Parse(context)` to obtain an `IApiEmitter`, then — strictly between
   `Parse` and `Emit`, while the parsed generator state is still available — checks
   documentation coverage when `--enforce-docs` was supplied and the constructed
   generator implements `IDocumentationCoverageCapable` (true for `dotnet`, `cpp`,
   and `vhdl` alike), and finally calls
   `IApiEmitter.Emit(factory, emitConfig, context)`.
7. After `Emit` has written every page, Program calls `OutputManifest.Update` (ApiMarkCore)
   with the `--manifest-key` value and the pages that `FileMarkdownWriterFactory` reports as
   published. It writes the run's page list in the output folder (`.apimark-manifest`, or
   `.apimark-manifest-<key>` with a key) and, unless `--keep-stale-pages` was given, deletes the
   pages that list named before that this run did not write, but never a page that another page
   list in the folder names, so runs with different keys can share a folder. It then deletes the
   folders this leaves empty (never the output folder itself) and the temporary files that killed
   writes left behind once they are 10 minutes old; other files that ApiMark did not write are never
   deleted.
   Every page and page list is replaced in one step, and a page whose emitter throws before
   completing it is not published. Pages are written, and page lists and stale pages are read,
   checked, and deleted, through a block-mode scope, so not through a link inside the output folder;
   only the read-back of this run's pages for their hash follows links. When `Emit` fails, the
   published pages are listed but no page is deleted.
8. When the documentation-coverage check runs, violations are written
   to standard output; if `--enforce-docs-severity Error` was specified and at least
   one violation was found, Program reports a build failure via the same non-zero
   exit path used for other errors.
9. On success, Program exits 0. On error, exceptions are caught, written to stderr,
   and Program exits non-zero. An expected failure that escapes to `Program.Main` (an
   argument, operation, file-system, bad-data, or parser exception) is written to stderr as
   `Error: {message}` and causes exit code 1; any other exception is written as
   `Unexpected error: {message}` and re-thrown.

## Design Constraints

- Platform: targets `net10.0;net11.0` with `RollForward=LatestMajor`; runs on Linux, macOS, and Windows
  via `dotnet` or as an installed dotnet tool.
- Language extensibility: new language subcommands are added by implementing
  `IApiGenerator` and adding a dispatch branch; no changes to Core are required.
- No direct assembly reflection: all assembly reading is delegated to the
  appropriate `IApiGenerator` implementation; Program never calls Mono.Cecil or
  clang directly.
- NuGet packaging: bundled inside `ApiMark.MSBuild` under `tools/net10.0/`;
  also published separately as
  `DemaConsulting.ApiMark.Tool` for direct CLI use.
- Package SBOM: the package embeds a CycloneDX 1.6 and an SPDX 2.3 SBOM that SbomMark
  (`DemaConsulting.SbomMark.MSBuild`, a build-only package reference) generates during `dotnet pack`. SbomMark
  reads the restore graph of the tool project, which includes the projects it references, so the language
  libraries and `ApiMark.Core` become first-party components and the libraries that arrive through them (ANTLR,
  Mono.Cecil, FileScope) are listed with the versions the projects restore. `SbomMarkIncludeBuildDependencies`
  is `false`, so packages used only to build the tool (analyzers, SourceLink, SbomMark itself) are left out;
  Polyfill stays, because its source is compiled into the shipped assemblies. A shipped binary that no component
  accounts for fails the pack (`SBM3016`), and the package tests compare the shipped assemblies with the SBOM.
- Output folders and files: the `--log` and `--results` files are written with plain .NET I/O, creating a missing
  folder. Each page is written through FileScope's atomic write in a block-mode scope and replaces the page in one step
  when it is complete, so a link inside the output folder never redirects it and a link at the page path is replaced,
  never written through; pages are not flushed to storage one by one (relaxed durability), while the page list is. See
  *FileScope* for which operations use FileScope and why.
