# ApiMarkCpp

![ApiMarkCpp Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

## Architecture

ApiMarkCpp provides C++ language support by parsing selected public headers with
clang, converting the JSON AST into immutable C# records, and emitting Markdown
through the ApiMarkCore interfaces. The system contains the following units:

- **CppGenerator** — selects public headers, invokes clang, filters deprecated
  top-level declarations, builds the known-type map, and returns `CppEmitter`.
- **CppAstModel** — immutable AST record types exchanged between parser and
  emitters, and the shared lexical rules (`CppSpellingScanner`) for finding brackets
  and parentheses outside the character and string literals of the C++ spellings
  those records hold.
- **ClangAstParser** — invokes clang, walks the JSON AST, and returns
  `CppCompilationResult`. Also extracts a literal display value for `constexpr`
  fields whose initializer is a single simple-literal expression (integer,
  floating-point, character, boolean, or string), leaving the value unset for
  computed expressions so compound initializers are never folded.
- **CppEmitter** — format dispatcher and shared-helper hub, including the one doc-comment writer both output
  formats use, so gradual-disclosure pages and the single file show the same documentation in the same order.
- **CppEmitterGradualDisclosure** — writes namespace, type, member, operator,
  enum, alias, nested-type, and class-scoped alias pages. Shows each field's
  declaration with the name inside its declarator and appends `= <value>`
  when `CppField.Value` is populated.
- **CppEmitterSingleFile** — writes all documentation into one `api.md` file,
  showing field declarations the same way, mirroring the gradual-disclosure
  rendering.
- **CppTypeLinkResolver** — resolves intra-library type links and tracks external
  types.
- **DocumentationCoverageChecker** — scans parsed namespace declarations for
  declarations missing a Doxygen summary at a caller-supplied enforcement
  tier, powering the opt-in `--enforce-docs` CLI flag and `ApiMarkEnforceDocs`
  MSBuild property. See the CppGenerator DocumentationCoverageChecker design
  document for the scan algorithm.
  **Known limitation**: unlike the .NET checker, this checker has no
  exclude-pattern support, because `CppGeneratorOptions` has no
  namespace/type exclude-pattern option today (only file-selection glob
  patterns).

```mermaid
flowchart TD
    CppGenerator --> ClangAstParser
    CppGenerator --> GlobFileCollector["GlobFileCollector (ApiMarkCore)"]
    GlobFileCollector --> FileScope["FileScope (Shared Package)"]
    ClangAstParser --> clang["clang -ast-dump=json (OTS)"]
    ClangAstParser --> FileScope
    ClangAstParser --> CppAstModel
    CppGenerator --> CppAstModel
    CppGenerator --> CppEmitter
    CppEmitter --> CppEmitterGradualDisclosure
    CppEmitter --> CppEmitterSingleFile
    CppEmitterGradualDisclosure --> CppEmitter
    CppEmitterSingleFile --> CppEmitter
    CppEmitter --> CppTypeLinkResolver
    CppEmitter --> IMarkdownWriterFactory
    CppGenerator --> CppTypeLinkResolver
    CppEmitter --> CppAstModel
    CppEmitterGradualDisclosure --> CppAstModel
    CppEmitterSingleFile --> CppAstModel
    CppEmitterGradualDisclosure --> CppTypeLinkResolver
    CppTypeLinkResolver --> CppAstModel
    CppEmitterGradualDisclosure --> IMarkdownWriterFactory
    CppEmitterSingleFile --> IMarkdownWriterFactory
    CppGenerator --> DocumentationCoverageChecker
```

## External Interfaces

### IApiGenerator / IApiEmitter (provided)

- *Type*: in-process .NET interfaces.
- *Role*: provider.
- *Contract*: `CppGenerator.Parse(IContext)` returns a `CppEmitter`, and
  `IApiEmitter.Emit(IMarkdownWriterFactory, EmitConfig, IContext)` writes the
  requested Markdown layout.
- *Constraints*: callers must provide a valid `CppGeneratorOptions`; `Emit` throws
  `ArgumentNullException` when the writer factory is null.

### IDocumentationCoverageCapable (provided)

- *Type*: in-process .NET interface (ApiMarkCore).
- *Role*: provider.
- *Contract*: `CppGenerator.CheckDocumentationCoverage(string? enforceTier)`
  returns a `DocumentationCoverageResult` describing declarations missing a
  Doxygen summary. Powers the opt-in `--enforce-docs`/`--enforce-docs-severity`
  CLI flags and `ApiMarkEnforceDocs`/`ApiMarkEnforceDocsSeverity` MSBuild
  properties for the `cpp` language.
- *Constraints*: must be called after `Parse()` has completed successfully;
  throws `ArgumentException` for an unrecognized tier value and
  `InvalidOperationException` when called before `Parse()` or when no
  enforcement tier is configured.

### clang (consumed)

- *Type*: out-of-process OTS CLI tool.
- *Role*: consumer.
- *Contract*: `ClangAstParser` invokes `clang -ast-dump=json -fsyntax-only -x c++`
  plus configured include paths, defines, and additional compiler arguments; clang
  attaches Doxygen doc comments only (`-fparse-all-comments` is deliberately not
  passed, so plain `//` and `/* */` comments are never documentation).
- *Constraints*: clang must be discoverable through `ClangPath`,
  `APIMARK_CLANG_PATH`, PATH, `xcrun clang`, or Windows LLVM discovery; parse
  failures surface as `InvalidOperationException`.

### IMarkdownWriterFactory (consumed)

- *Type*: in-process .NET interface from ApiMarkCore.
- *Role*: consumer.
- *Contract*: `CppEmitter` receives a factory instance from the caller and passes
  it to the format-specific emitter (`CppEmitterGradualDisclosure` or
  `CppEmitterSingleFile`) to create `IMarkdownWriter` instances for each output file.
- *Constraints*: must not be null; `CppEmitter.Emit` throws `ArgumentNullException`
  when the factory is null.

### MSBuild (consumed via ApiMarkTask)

- *Type*: build-property interface exposed by the ApiMark MSBuild integration.
- *Role*: consumer.
- *Contract*: the `.targets` file forwards nine C++ properties into
  `CppGeneratorOptions`:
  - `$(ApiMarkLibraryName)` → `LibraryName`
  - `$(ApiMarkLibraryDescription)` → `Description`
  - `$(ApiMarkIncludePaths)` → `PublicIncludeRoots` (selects clang `-I` paths)
  - `$(ApiMarkApiHeaders)` → `ApiHeaderPatterns` (gitignore-style header-selection
    patterns)
  - `$(ApiMarkDefines)` → `Defines`
  - `$(ApiMarkCppStandard)` → `CppStandard`
  - `$(ApiMarkClangPath)` → `ClangPath` (explicit clang executable override)
  - `$(ApiMarkClangArgs)` → `AdditionalCompilerArguments` (through repeated
    `--clang-arg`; extra clang arguments passed verbatim after ApiMark's own)
  - `$(ApiMarkVisibility)` → `Visibility` (access-specifier filter)
  - `$(ApiMarkIncludeObsolete)` → `IncludeDeprecated` (deprecated-API inclusion flag)
- *Constraints*: missing or invalid option values surface through constructor
  validation (`ArgumentException`) or parse-time root validation
  (`DirectoryNotFoundException`).

## Dependencies

- **clang** — external AST parser used through `ClangAstParser`.
- **ApiMarkCore** — provides `IApiGenerator`, `IApiEmitter`, `EmitConfig`,
  `IContext`, `IMarkdownWriterFactory`, `GlobFileCollector`, `CompactHeadingMarkdownWriter`,
  and `MarkdownEscaper`.
- **FileScope** (Shared Package) — expands the header selection through `GlobFileCollector`
  without entering links to folders found below the include roots, and gives `ClangAstParser`
  the private scratch folder of the files it creates for clang; see *FileScope*.

## Risk Control Measures

N/A - not a safety-classified software item.

## Data Flow

1. The caller builds `CppGeneratorOptions` and calls `CppGenerator.Parse(context)`.
   `CppGenerator` resolves `ApiHeaderPatterns` using `WorkingDirectory` or the
   process CWD, enumerates the selected headers (writing a warning for each folder
   link it does not search), and invokes `ClangAstParser`.
2. `ClangAstParser` invokes clang on a combined header in its private scratch folder,
   streams the JSON AST from a temporary file in that folder into a pruned document,
   walks it, removes the scratch folder, and returns
   `CppCompilationResult` containing only declarations whose
   source files are both selected headers and under configured public include
   roots.
3. `CppGenerator` logs system-header diagnostics, rejects public-header parse
   failures, applies `IncludeDeprecated` while collecting namespaces, and builds a
   known-type map covering namespaces, nested classes, and type aliases.
4. `CppEmitter.Emit` routes by `OutputFormat`: `GradualDisclosure` uses
   `CppEmitterGradualDisclosure`, which produces one `api.md` index and separate
   per-namespace, per-type, per-member, per-operator, per-enum, per-alias,
   per-concept, per-nested-type, and per-class-scoped-alias pages.
   `SingleFile` uses `CppEmitterSingleFile`, which writes the entire API reference
   into a single `api.md` file with library-name and namespace headings followed by
   type, free-function, enum, type-alias, and concept sections (all at H{depth+2}) and
   individual member and class-scoped type-alias sub-entries at H{depth+3}.
5. During emission, the `Visibility` access-specifier filter (Public/PublicAndProtected/All)
   is applied by `CppEmitter` helper methods to include or exclude class members based on
   their C++ access specifier. Regular members receive per-member pages (gradual-disclosure);
   case-insensitive collisions are combined onto a single lowercase page;
   operator overloads are detected by name and grouped onto shared class-level or
   namespace-level `operators.md` pages.
6. Type pages render the class signature line with `final` and direct base-class
   names, then write member tables, nested-class tables, and alias tables.
7. Table-cell type strings are resolved through `CppTypeLinkResolver`. Exact
   qualified matches and unambiguous short-name matches become Markdown links;
   unknown non-`std` namespaced types are accumulated and emitted in an
   `External Types` section at the bottom of the affected page.
8. Every C++ name, signature, and type written into a heading, list, link text, paragraph, or
   table cell is escaped with `MarkdownEscaper`, so `int* operator*(int* b)`, `Box<int>`, and
   `std::vector<int>` render literally; escaping keeps heading ids unchanged, and a pipe is left
   for the table writer.

## Design Constraints

- Platform: class library targeting modern .NET runtimes; clang is an external
  host dependency.
- Header ownership: only declarations physically defined in selected public
  headers are documented. A declaration produced by a macro expansion belongs to the
  header where the outermost macro is used, not to the header that defines the macro,
  so a macro defined in a selected header but used only in another header documents
  nothing.
- Resource use: memory follows the documented declarations, not the size of clang's
  JSON output, which can exceed a billion characters for a test file that includes a
  large framework; the output is held in a temporary file instead, which needs free
  space of about its size in the temporary folder while a parse runs.
- Links: links to folders found below the include roots or while expanding
  `ApiHeaderPatterns` are not searched, so a link loop cannot hang a run; an include
  root, or the folder part of a pattern, that is a link is searched.
- Validation: constructor misuse raises `ArgumentNullException` or
  `ArgumentException`; missing default include roots raise
  `DirectoryNotFoundException`; clang discovery or AST failures raise
  `InvalidOperationException`.
- Output scope: operator overloads are grouped; macro definitions themselves are out
  of scope, while the declarations macros produce (such as unit-test classes and
  methods) are documented; names reserved for the implementation (`__name`, `_Name`),
  including reserved namespaces with their contents, are not documented; deleted,
  defaulted, or implicit special members produced by a macro are not documented;
  primary templates, their explicit and partial specializations at namespace scope, and C++20
  concepts are documented, while instantiations, class-scope specializations, and variable template
  specializations are not in scope.
