## ClangAstParser

![ClangAstParser Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

ClangAstParser is the internal C++ parsing unit used by `CppGenerator`. It builds
a combined header in a private scratch folder, invokes `clang -ast-dump=json`, streams the returned
JSON through a temporary file in that folder into a pruned `TranslationUnitDecl` that keeps only what
the walk reads, walks it, and converts owned declarations into `CppAstModel`
records.

### Data Model

**CppCompilationResult**: immutable result returned by `Parse`.

- `Namespaces`: `IReadOnlyList<CppNamespaceDecl>` — parsed namespaces that contain
  owned declarations.
- `Errors`: `IReadOnlyList<string>` — stderr lines classified as `: error:` or
  `: fatal error:` by `CollectStderrErrors`.

**NamespaceBuilder** (private inner class): mutable namespace accumulator used
while walking the JSON AST; `Build(doc)` freezes it with the namespace's doc comment.

**_namespaceDocs** (private field): `Dictionary<string, CppDocComment>` keyed by qualified namespace
name: the doc comment of the first documented block of each namespace in an owned header, filled by
`WalkNamespace` and passed to `NamespaceBuilder.Build` by `BuildNamespaces`.

**_inlineNamespaces** (private field): `HashSet<string>` of the qualified names of the namespaces declared `inline` in
any declaration walked, filled by `WalkNamespace`; `BuildNamespaces` sets `CppNamespaceDecl.IsInline` from it.

**_enclosingScopes** (private field): `List<(string Name, bool IsInlineNamespace)>` of the namespaces and classes
whose bodies are being walked, outermost first, pushed and popped by `WalkNamespace` (with clang's `isInline`) and
`BuildClass` (the class name without template arguments); used by `NormalizeMemberPointerScopes`.

**_patternMembersById** (private field): `Dictionary<string, JsonElement>` mapping the `id` of each
member of an implicit class template instantiation to the member of the template definition it was
instantiated from, built with the declaration index by `RecordPatternMembers`; used by `ReadPatternDoc`.

**_sourceCache** (private field): `Dictionary<string, byte[]?>` of header bytes
read while recovering concept, template-parameter, and default-argument source text or the doc comment above a
macro use, keyed by the path clang reports; `null` records an unreadable file. Lives for one
`Parse` call.

**_readSourceFile** (private field): `Func<string, byte[]?>` that reads the bytes of one header
for `_sourceCache`, returning `null` for a file that cannot be read: `ReadSourceFile` (the file
system, with its read errors mapped to `null`) for `Parse`, or the in-memory sources of
`ParseAstForTests`. It is the only way header text enters the walk.

**NodeOrigin** (private record struct): the attribution of one declaration — `File`
(as clang reports it), `Line`, `Offset` (byte offset; of the outermost macro name
when the declaration comes from a macro), and `FromMacro`.

**_nodeOrigins** (private field): `Dictionary<string, NodeOrigin>` keyed by clang node
`id`, filled once by the streaming location replay of `ReadAstDocument`. Only declarations the walk can enter, in owned
files, are stored: never comments, parameters, or declarations nested in a function
body, initializer, type, or attribute. Its size follows the documented API, not the
standard library or the size of inline function bodies.

**_useSites / _useSiteDocs** (private fields): the distinct `(File, Offset)` macro use
sites of owned macro-produced declarations, and the `CppDocComment` parsed from the
doc comment written directly above each use site that has one.

**_canonicalIds** (private field): `Dictionary<string, string>` mapping the clang node `id` of
every namespace-scope declaration walked of a kind that can be redeclared (`FunctionDecl`, `FunctionTemplateDecl`,
`VarDecl`, `VarTemplateDecl`, `EnumDecl`, `TypedefDecl`, `TypeAliasDecl`) to the `id` of the first
declaration of its entity, filled by `TrackRedeclaration`.

**_entityIndex** (private field): `Dictionary<string, (NamespaceBuilder Builder, int Index)>` keyed
by the first-declaration `id`: the namespace builder and list position of the entry recorded for
that entity, so a later declaration merges into it (`AddOrMerge`). It is global rather than per
namespace builder, so a declaration in a reopened namespace block also merges.

**Scratch folder** (a FileScope `ScratchDirectory` local to `Parse`): a new folder
`apimark_clang_<random>` under the system temporary folder, readable only by its owner on Linux and
macOS, that holds every file `Parse` creates for clang: the combined header `apimark_combined.h`, the
comment header `apimark_comments.h` of the comment-only run, and the temporary files of clang's output.
`Parse` disposes it when it returns or throws, which deletes it with everything in it without following
a link left inside it, and never throws; setting `DEMA_KEEP_TEMP=1` keeps the folder and its headers for
inspection, but not clang's output, which `AstSpool` always deletes when it closes. A folder that
cannot be created is reported as an `InvalidOperationException` (`CreateScratchFolder`). `PruneAstForTests`
uses a scratch folder of its own.

**AstSpool** (private inner class): the temporary file `apimark_ast_{guid}.json` in the scratch
folder that holds clang's stdout byte for byte. It never outlives the process, even one that is
killed: on Windows it is opened with delete-on-close, so the system deletes it when its handle
closes; on Linux and macOS its name is removed right after it is opened, so the system frees it
when the last descriptor closes (should that fail, it is deleted on dispose). It has no write
buffering, so data the copy has written is visible to positioned reads at once. All reads are
positioned (`RandomAccess`), so they never move the write position. `Parse` owns it and disposes it
when the walk ends; the field `_spool` lets `EnsureDeclarationIndex` read it again.

**Pruned document** (a `JsonDocument` local to `Parse`): the copy of clang's JSON that the walk
reads, written by `ReadAstDocument` (see *Streaming input*). Its strings, numbers, and property names
keep their original bytes, so every value reads back exactly as in clang's output.

**_stubIds** (private field): `HashSet<string>` of the ids of the namespace-scope nodes whose `inner`
the pruned document leaves out or reduces, so the declaration index never takes such a node for the
full declaration.

**_declarationDocuments** (private field): the small documents of base classes read back from the
temporary file by `ExtractDeclarations`; disposed by `ReleaseDeclarationDocuments` when `Parse` ends.

### Key Methods

#### Process orchestration

- **Parse** (`IReadOnlyList<string> headers`, `CppGeneratorOptions options`) →
  `CppCompilationResult` — validates the header list, resolves clang, creates the
  scratch folder, writes the combined header into it (`ScratchDirectory.WriteText`),
  runs the process with stdout in a temporary file in the scratch folder
  (`AstSpool`), reads the pruned document while replaying its locations
  (`ReadAstDocument`), loads use-site doc comments (`LoadUseSiteDocs`), walks the
  pruned document, and returns `CppCompilationResult`. The scratch folder, the temporary
  file, the pruned document, and the documents read back by `ExtractDeclarations` are
  disposed (`using` declarations and `finally` blocks) on every path.

  - *Preconditions*: `headers` must not be null or empty; each entry must be
    non-whitespace. `options` must not be null.
  - *Postconditions*: returned `Namespaces` contains only declarations from the
    supplied header files; `Errors` contains only stderr `error` or `fatal error`
    lines; no temporary file or folder remains.
- **ReadAndWalk** (static) — the part of `Parse` after clang has run: reads the pruned
  document (`ReadAstDocument`), loads the use-site doc comments through the step it is
  given, walks the translation unit, wraps a `JsonException` as `Failed to parse clang
  JSON AST output: ...`, releases the documents read back by `ExtractDeclarations`, and
  returns the merged namespaces. `Parse` and `ParseAstForTests` both call it, so they
  convert clang's output along the same path.
- **ParseAstForTests** (internal, test-only, `ClangAstParser.Streaming.cs`) — converts
  the given JSON into a `CppCompilationResult` as `Parse` does once clang has run,
  without running clang and without reading any header file: the parser is constructed
  with a source reader over the in-memory header bytes it is given (keyed by the path
  exactly as the JSON spells it), which replaces the file-system read of
  `ReadSourceBytes`, and the use-site step is `CollectUseSiteComments` only, so the
  comments above macro uses are sliced from those bytes but the comment-only clang run
  is not started. It spools the JSON to a temporary file in a scratch folder of its own
  and resolves the paths that the JSON names against the real file system to decide
  ownership, as `PruneAstForTests` does. Its errors are those of `ReadAndWalk`, and a
  temporary file that cannot be written is wrapped the same way. The fuzz harness and the
  unit tests drive it with arbitrary JSON and header bytes.
- **FindClangExecutable** — resolves clang from explicit path, environment,
  PATH, `xcrun clang`, or Windows LLVM discovery.
- **RunProcess** — creates the temporary file first, in the scratch folder it is given (an
  `InvalidOperationException` naming
  it when that fails), launches the clang subprocess, and concurrently copies stdout byte for
  byte into the file (`CopyToAsync`) and reads stderr into a string, so neither pipe can
  deadlock; bounds the wait by a timeout resolved in precedence order (test
  seam > `CppGeneratorOptions.ClangTimeoutMilliseconds` > `APIMARK_CLANG_TIMEOUT_MS`
  environment variable > built-in 120000ms default) and kills the process tree,
  throwing `InvalidOperationException` when the process cannot be started or does
  not exit within the resolved timeout. It waits on the process's exit and on a failure
  of the copy together, so a copy that fails part-way (for example on a full disk, when
  nothing reads clang's stdout any more and clang blocks on the full pipe) ends the wait
  at once: the process tree is killed and an `InvalidOperationException` naming the
  temporary file (with the write failure as its inner exception) is thrown instead of the
  timeout message. The timeout message reports the partial stdout read back from the start
  of the file (UTF-8, at most 2000 characters, decoding only that head, with the file's
  size in bytes) and the partial stderr. After a normal exit, both pipes get the same
  bounded grace period as before; a copy that fails then also becomes the
  `InvalidOperationException` naming the temporary file. A copy still running when the
  call gives up is observed so its later failure is not unobserved. The file is deleted
  on every failure; on success the caller owns it. A failed read of the file later
  (`AstSpool.Read`) is also an `InvalidOperationException` naming it. The timeout covers
  clang only; the output is parsed after clang exits.
- **BuildArguments** — assembles the ordered clang argument list: AST-dump and
  input-type flags, `-std=`, `-I` roots, `-isystem` paths, `-D` defines, then the
  `AdditionalCompilerArguments` verbatim and in order (so they can override earlier
  flags, since clang honors the last `-std=`, or add flags such as `--target=`), and
  finally the header path. The arguments go through `ProcessStartInfo.ArgumentList`,
  so no shell quoting applies.
  **Design decision**: `-fparse-all-comments` is not passed. Without it clang attaches
  only Doxygen doc comments (`///`, `//!`, `/** */`, `/*! */`, and the trailing `///<`,
  `//!<`, `/**<`, `/*!<` forms) and never a plain `//` or `/* */` comment, so copyright
  banners, to-do notes, NOLINT markers, and commented-out code are not published as
  documentation, matching Doxygen (clang 18 and 22 alike). A plain comment between a doc
  comment and its declaration, or inside a declaration, no longer joins or hides the doc
  comment. clang still reads lines of four or more slashes and blocks opened with three
  or more stars as doc comments; `ParseFullComment` removes those separators.
- **CollectStderrErrors** — filters stderr to `error` and `fatal error` lines
  only.
- **RunClangForJson** — runs clang through `RunProcess`, throws
  `InvalidOperationException` (with clang's stderr) when clang exits non-zero and the
  file holds nothing but whitespace, appends the `CollectStderrErrors` lines to the
  caller's error list, and returns the temporary file. Shared by the main run and the
  comment-only run, so both fail the same way.
- **ParseClangJson** — parses the small output of the comment-only run, read whole
  from its temporary file, with `Utf8JsonReader` and a `MaxDepth` of 2048, because the
  AST nests deeply inside standard-library templates.

#### Streaming input

clang's JSON for one translation unit can be longer than the longest .NET string
(1,073,741,791 characters): a test file that includes GoogleTest with C++20 prints about
1.14 billion characters. So it is never held in memory whole.

- **ReadSpool** — reads the temporary file once from the start through a buffer
  (1 MiB at first) with a resumable `Utf8JsonReader` (`JsonReaderState`, `MaxDepth`
  2048) and passes every token of the root value to a visitor. When the buffer holds no
  further complete token, the unread bytes move to its start, more of the file is read
  after them, and the reader resumes from its saved state; the buffer doubles when one
  token alone fills it, so a token is never split. Offsets are 64-bit, because the output
  can exceed 2 GiB. Reading stops when the root value ends, so anything after it is
  ignored. Output that ends before the root value does, or is not JSON, raises a
  `JsonException`.
- **ReadAstDocument** (pass 1) — runs `ReadSpool` with `AstPruner`, which replays every
  location (see *Location attribution*) and at the same time writes the pruned document
  (`PrunedJsonWriter`), then parses that document (`MaxDepth` 2048). The pruned document
  mirrors what the walk reads:
  - The root and every `NamespaceDecl` and `LinkageSpecDecl` are *containers*: all their
    properties are written, and the objects of their `inner` array are *namespace-scope
    nodes*. A `NamespaceDecl` whose `name` was read and is reserved loses its `inner`,
    because `WalkNamespace` skips it.
  - A namespace-scope node loses only its `inner` (and its id joins `_stubIds`) when, as that property is reached, its
    `id` and `kind` were read, the kind is a declaration the walk enters (`IsWalkedDeclarationKind`), its `loc` is a
    non-empty object whose attribution is complete (the `loc` replayed and the `id` and `kind` read, in either order, so
    the replay could record its origin), and the replay recorded
    no origin for its id. `UpdateCurrentFile` then treats it as not owned, and every parser of such a node checks
    ownership before it reads anything but the node's own properties. All other properties stay, for the redeclaration
    chains (`previousDecl`), names, and flags read before the ownership check.
  - A `ClassTemplateDecl`, `FunctionTemplateDecl`, or `VarTemplateDecl` known not to be
    owned keeps its `inner`, but its children are treated as namespace-scope nodes in
    turn, because `WalkClassTemplate`, `ParseFreeFunctionTemplate`, and
    `ParseVariableTemplate` read their children's locations and template parameters before
    the ownership check. A template wrapper and its templated declaration share a location.
  - Every other node, including any node whose properties come in an unexpected order
    that leaves its attribution incomplete when `inner` is reached (such as `inner` before
    `loc`, or before `id` or `kind`), is written whole. A node's `loc` that comes before its
    `id` or `kind` is replayed at once, in document order, and its attribution (file, line,
    offset, and macro flags) is kept in the node's frame; the origin is recorded once both
    are read, so such a node is attributed like any other. So correctness never depends on
    clang's property order; the order clang prints (`id`, `kind`, `loc`, … , `inner` last)
    only makes the document small.
  - Strings, numbers, and property names are copied with their original (escaped) bytes,
    and only structure and commas are added, so the pruned document reads back the same
    values.
- **ExtractDeclarations** (pass 2, lazy) — `EnsureDeclarationIndex` first indexes the
  pruned document (skipping `_stubIds`) and collects the `target.id` of every
  `UsingShadowDecl` and `ConstructorUsingShadowDecl`. A target that is not indexed, or the
  target of an inherited constructor whose access is not recorded, is *missing*: its class
  is in a header that is not owned, so the pruned document does not hold it. Only then,
  one more `ReadSpool` pass (`AstDeclarationLocator`) finds the nodes reachable through
  `inner` arrays with a candidate kind, a wanted string `id`, and a `range` (the same
  nodes the index takes), and the absolute byte range of each one's parent class
  (`CXXRecordDecl`, `ClassTemplateSpecializationDecl`, or
  `ClassTemplatePartialSpecializationDecl`), or of the node itself when its parent is not a
  class. Each range is parsed into a small document that is indexed after the pruned
  document, later ranges first, so a copy of a base member that a derived class's
  using-declaration holds still wins over the base member, as before; the class gives the
  access through `RecordMemberAccess`. These documents hold complete nodes, so `_stubIds`
  does not filter them.

**Memory and temporary storage (design property).** Memory follows the documented
declarations rather than the size of clang's output: it is bounded by the read buffer, the
frame stack (at most 2048 open containers), the pruned document (owned declarations in full
plus the properties of namespace-scope declarations), `_nodeOrigins`, and any base classes
read back. The cost is temporary disk space of about the size of clang's output in the
scratch folder under the system temporary folder, freed when `Parse` ends. This property is measured by hand, not by a
requirement-linked test. Measured when streaming was introduced, generating single-file output
for a header that includes GoogleTest (the example of the issue that motivated the change), on
Windows with the MSVC standard library and `net10.0`:

- C++17 (an 807 MB dump): 5.8 GB peak working set and 11 s before; about 230 MB and 10 s to
  17 s after (most of the time is clang's).
- C++20 (a 1.14 GB dump): failed with an out-of-memory error at 2.9 GB before; about 235 MB
  and 8 s to 26 s after.
- The `ApiMark.Cpp.Tests` suite: 4.2 GB peak working set and 714 s before; 329 MB and 511 s
  after. On Linux with the GNU standard library, its peak resident set fell from 1.9 GB to 269 MB.

The generated output was byte-identical before and after for all fixture roots and the
GoogleTest example.

**Design rationale.** Copying stdout to a file, rather than reading the pipe directly in one
pass, is required because some lookups go back in the document: the declarations of a base
class in a header that is not owned come before the derived class that needs them, older clang
versions do not copy them into the using-declaration, and the access of a base constructor is
needed with every version; clang node ids are pointers, so rerunning clang cannot recover them.
Rejected alternatives:

- One `JsonDocument` per top-level node: memory is bounded only by the largest top-level node
  (a `namespace std` block can be hundreds of MB), it builds documents for content that is not
  owned, and it still needs the lookup.
- Keeping only owned top-level nodes: an owned header can be included inside a namespace or
  `extern "C"` block of a header that is not owned, and the redeclaration chains, walk state,
  and base lookups read nodes that are not owned.
- `-ast-dump-filter`: it selects by qualified-name substring, prints separate fragments rather
  than one translation unit, and breaks the location de-duplication the replay depends on.
- Parsing while copying: possible later, but not needed for correctness, and it would mix
  the parse into the process timeout.

#### Location attribution

clang prints a location's `file` only when it differs from the file of the
previously printed location, and its `line` only when either differs. Every printed
location counts, in document order: a declaration's `loc` (for a macro-produced
declaration, its `spellingLoc` and then its `expansionLoc`), the `begin` and `end` of
every `range`, and the locations inside nested nodes, attributes, and comments. A
walker that tracks only the `loc.file` of the nodes it visits therefore drifts: after
a macro use, the last printed file is the macro's header, so the macro's declarations
and the ordinary declarations that follow are treated as not owned.

- **Location replay** (`AstPruner.ReplayValue`, `TryReplayBareLocation`, `ReplayNodeLocation`, `RecordNodeOrigin`) —
  runs over every token
  of the whole document in pass 1, including the parts the pruned document leaves out, and reproduces clang's
  last-printed file and line. Each open array or object is a frame of an explicit stack, because nesting can reach the
  `MaxDepth`. A node's `id` and `kind` are remembered on its frame; any other value is *traversed*: a bare location
  updates the state, and any other array or object opens a frame. A *bare location* is an object whose first property is
  a numeric `offset` that fits an `int`, with `col` and `tokLen`; its `file` and `line`, when present, update the state,
  and `includedFrom` and `presumedFile` are ignored. Whether an object is a bare location is decided by inspecting it
  ahead on a copy of the reader (`ReadLocationObject`), which never changes state; an object that crosses the end of the
  read buffer is inspected again from the temporary file (`ProbeLocation`). Empty `{}` locations change nothing. Right
  after a node's (`id` + `kind`) non-empty `loc` is consumed, the state is the node's attribution: the expansion
  location when there is one, because it is printed last, so a macro-produced declaration belongs to the file where the
  outermost macro is used. `ReplayNodeLocation` returns that attribution (`NodeLocationReplay`) and `RecordNodeOrigin`
  stores a `NodeOrigin` only when that file is owned (ownership is
  recomputed with `IsOwned` only when the replayed file changes) and the node is a declaration the walk can enter; for a
  macro-produced declaration it also records the use site in `_useSites`. A node's `loc` that comes before its `id` or
  `kind` is replayed when it is read, keeping the document order, and its attribution waits on the frame until both are
  read. Each frame carries whether it is inside a node
  the walk never enters: a node whose `kind` does not end with `Decl` (a statement, expression, type, attribute,
  comment, or template argument) or is `ParmVarDecl` (`IsWalkedDeclarationKind`) marks itself and its whole subtree, so
  declarations in function bodies and initializers are replayed for their locations but not stored (and their ids and
  kinds are not kept as strings). It also records where a macro-produced name comes from: the replayed file right after
  the `spellingLoc` is where the name is written, and `expansionLoc.isMacroArgExpansion` marks a name taken from a macro
  argument. A name that is neither an argument nor pasted (spelled in `<scratch space>`) and is written in a file that
  is not owned sets `NodeOrigin.FixedMacroName`; a documented declaration kind named by an argument adds its use site to
  `_argumentNamedUseSites`.
- **IsMacroFrameworkHelper** — true when the declaration being walked has a fixed macro name
  and its use site is in `_argumentNamedUseSites`: the framework wrote the name and the same macro use declares
  something the user named. This hides the `YOU_CAN_ONLY_DESIGNATE_ONE_..._METHOD` guards that CppUnitTest.h's
  `TEST_METHOD_INITIALIZE(setup)` (and the other initialize and cleanup macros) declare next to `setup`, without a list
  of names, while argument and pasted names and macros that name nothing by an argument (`Q_OBJECT`-style, a GoogleTest
  `TEST`) keep their declarations. `ParseMethod`, `ParseField`, `ParseFreeFunction`, `BuildClass`, `BuildEnum`,
  `BuildTypeAlias`, and `ParseVariable` skip such declarations.
- **UpdateCurrentFile** — sets `_currentFile` and `_currentOrigin` from
  `_nodeOrigins` for the node being walked. A declaration the walk can enter with a
  non-empty `loc` but no recorded origin is in a file that is not owned, so the
  current file is cleared; nodes without a location or with an empty location, and
  nodes the replay never records (comments, parameters, non-declarations), leave the
  state unchanged.
- **GetCurrentSourceLocation** — returns `CppSourceLocation(File, Line)` from
  `_currentOrigin`, or `null` when the node is not in an owned file.

#### Use-site doc comments

clang attaches the comment above a macro use to a class the macro produces, but not
to a member function a macro declares together with a hidden helper (for example
`TEST_METHOD`).

- **LoadUseSiteDocs** — reads, for each recorded use site, the comment directly
  above it (`CollectUseSiteComments`). When at least one is
  found, all of them are parsed by one call to `ParseUseSiteComments`; otherwise no
  extra clang run happens.
- **CollectUseSiteComments** — the first step of `LoadUseSiteDocs`: for each recorded
  use site, reads the header bytes through `ReadSourceBytes` and the comment above the
  use through `ReadUseSiteComment`, and returns the use sites that have one with their
  raw comments. `ParseAstForTests` runs only this step.
- **ReadUseSiteComment** (static, pure) — returns the raw comment text or `null`.
  Only whitespace may precede the macro name on its line. The line directly above
  must end a `/**` or `/*!` block comment whose opener starts its own line, or be a
  `///` or `//!` line (`////` and trailing `///<` excluded); consecutive line
  comments are collected upward. A blank line or other text ends the comment. A UTF-8
  byte-order mark and CRLF line endings are handled.
- **ParseUseSiteComments** (static) — writes `apimark_comments.h` in the scratch folder
  holding each comment followed by `void __apimark_doc_{i}();`, runs clang on it with
  `-Xclang -ast-dump=json -fsyntax-only -x c++` (same executable
  and prefix, no include paths; the comments are Doxygen doc comments only) through `RunClangForJson`, and converts each
  placeholder's `FullComment` with `ParseFullComment`, so Doxygen commands are handled
  exactly like any other comment. The header is removed with the scratch folder.
- **GetUseSiteDoc** — returns the use-site doc of the declaration being walked when
  it comes from a macro. Declaration parsers apply it only when clang attached no
  comment of their own (`doc ??= GetUseSiteDoc()`), in `BuildClass` (read before the
  members are walked), `ParseMethod`, `ParseFreeFunction`, `ParseField`, `ParseEnum`,
  `ParseTypeAlias`, `HandleTypeAliasInClass`, and `ParseVariable`. So every undocumented class,
  member function, field, free function, enum, type alias, or variable from one macro use
  shares that use's comment. Enum values (`AddEnumConstantValue`) and concepts
  (`ParseConcept`) never take it: the comment above a macro use describes the enum,
  not each of its values, and a concept keeps only the comment clang attaches.

#### AST walking

- **WalkTranslationUnit** — starts traversal at the root `inner` array.
- **WalkNodes** — updates current-file tracking and dispatches each child node by
  `kind` (`NamespaceDecl`, `ClassTemplateDecl`, `CXXRecordDecl`, `EnumDecl`,
  `TypeAliasDecl`, `TypedefDecl`, `TypeAliasTemplateDecl`, `FunctionDecl`,
  `FunctionTemplateDecl`, `ConceptDecl`, `VarDecl`, `VarTemplateDecl`, `LinkageSpecDecl`); other
  kinds are skipped. A `LinkageSpecDecl` (`extern "C"` or `extern "C++"`, with or without braces,
  nested or not) does not open a scope, so its `inner` children are walked with the same namespace.
  Each node of a kind that can be redeclared (`FunctionDecl`, `FunctionTemplateDecl`, `VarDecl`, `VarTemplateDecl`,
  `EnumDecl`, `TypedefDecl`, `TypeAliasDecl`) first goes through `TrackRedeclaration`, before the
  ownership check, and its parser receives the returned first-declaration id.
- **Typedef-named records and enums** — `WalkNodes` holds an unnamed complete `CXXRecordDecl` or unnamed `EnumDecl`
  for one node. When the next node is a `TypedefDecl` that owns it (`TypedefOwnsTag`: the typedef's first type node
  is an `ElaboratedType` whose `ownedTagDecl` is the tag, as clang 18 and Apple clang write it, or a `RecordType`/
  `EnumType` whose `decl` is the tag, as clang 22 writes it; a `PointerType` does not match),
  `ParseTypedefNamedTag` documents the record as the class, or the enum as the enum, of the typedef's name, through
  `BuildClass`/`BuildEnum` with a name override and the typedef's comment as the fallback doc, and the typedef is not
  documented as an alias. Any other next node drops the held tag, so only the first declarator of
  `typedef struct { ... } a, *pa;` names it and `pa` stays an alias. **Design decision**: the class key word on the page
  stays `class` for structs and unions, as for every other class.
- **ParseVariableSpecialization** — handles top-level `VarTemplateSpecializationDecl` and
  `VarTemplatePartialSpecializationDecl` nodes. clang lists implicit and explicit instantiations at namespace scope too;
  clang 22 marks them with `TemplateInstantiationPattern` and clang 18 does not, but in both their `loc` is the name of
  the primary template, which no template argument list follows. So a node is skipped when it carries
  `TemplateInstantiationPattern`, is an explicit instantiation by its source (`IsExplicitInstantiation`), or has no
  template argument list after its name (`FindTemplateArgumentOpen`: the name comes from a macro, or no `<` follows it).
  An instantiation of a partial specialization instead takes
  the `loc` and range of that partial specialization, so a non-partial node whose source starts with a non-empty
  template parameter list (`StartsWithTemplateParameters`) is skipped too. A partial specialization's own parameters
  come from `CollectTemplateParams`. The variable is built by `BuildVariable` (shared with `ParseVariable`) and named
  `Name + arguments` with `IsSpecialization = true`. The arguments are read and fall back as for a class
  specialization (see `ParseClassSpecialization`).
- **TrackRedeclaration** — records the node in `_canonicalIds` and returns the id of the first
  declaration of its entity: the first-declaration id of its `previousDecl` when that is known,
  else the `previousDecl` itself, else the node's own id. clang sets `previousDecl` on every
  redeclaration in all supported versions, so declarations are matched by entity, never by name
  (overloads stay separate).
- **ParseClassSpecialization** — handles top-level `ClassTemplateSpecializationDecl` and
  `ClassTemplatePartialSpecializationDecl` nodes. Implicit instantiations appear only inside the `ClassTemplateDecl`, so
  every top-level node is written in the source; it is skipped when it is not a complete definition, is implicit, is an
  explicit instantiation such as `template struct X<long>;` (`IsExplicitInstantiation`: the node carries
  `TemplateInstantiationPattern`, which older clang versions such as clang 18 and Apple clang omit, or its source does
  not begin with `template` followed by `<`), or its name is qualified (`IsQualifiedDeclaratorName`: the source before
  the name ends in `::`, as in `template <> struct std::hash<W>` written outside `std`, which clang lists in the lexical
  scope). A partial specialization's own parameters come from `CollectTemplateParams`. The class is built by
  `BuildClass` and named `Name + arguments` with `IsSpecialization = true`. The arguments come from
  `ReadTemplateArgumentText`: the source from the end of the name token (`loc`) to the matching `>`, scanned by the
  shared nesting rules (`CppSpellingScanner.Nesting` over the header bytes, with the opening `<` forced open), so a `>`
  inside `(a > b)`, `int[2 > 1]`, or `bool{2 > 1}` does not close the list, `1 << 2` and a spaced `a < b` open none,
  and each `>` of `>>` closes one list, and stepping over comments and character and string literals whole
  (`CppSpellingScanner.SkipLiteral`, so `LiteralBox<'>'>` and `LiteralBox<')'>` keep their arguments, and an apostrophe
  in a comment opens no literal). The nesting rules are made for clang's spellings, so header text spelled differently
  can close the list at the wrong `>`: a template-id written with spaces around its `<` (`Selector<Box < int > >`)
  reads as a less-than and closes the list at its own `>`, and one written without spaces after a name
  (`Selector<Box<N<2>>`) reads like nested template-ids and does not close. So the closing `>` is accepted only when
  the text after it, past whitespace, comments, and preprocessor directive lines, continues the declaration
  (`ContinuesSpecializationDeclaration`, skipping with `SkipWhitespaceCommentsAndDirectives`: a `#` first on its line,
  after indentation, starts a directive that `SkipPreprocessorDirective` skips through its line break, following line
  continuations and stepping over block comments and literals that close on the line; directives are not evaluated,
  so Boost's `empty_value<T, N, true>` with its base clause chosen by `#if`/`#else` keeps all its arguments): a
  class head goes on only with `final`, a base clause (`:` but not `::`), `{`, or `;` (attributes go before the name),
  a variable with `=`, `{`, `(`, `[`, `;`, `__attribute__`, or `alignas`, and a function (an explicit specialization of
  a function template, `GetSpecializationKind`) only with its parameter list `(`. A list closed too early is followed by
  the rest of the arguments (`>`, `,`, or `::`), so it, like a list that does not close, is not read and falls back as
  described below: `Selector<Box < int > >` is named `Selector<ns::Box<int>>`, and the partial specialization
  `Selector<Box < T * > >` is named `Selector<ns::Box<T *>>` (clang 18 drops the namespace of a partial
  specialization's argument). A misread list that a follower of the declaration happens to continue, such as
  `Selector<Box < int >{}>`, still gives a wrong name. Each comment is replaced by one space,
  so a line comment cannot comment out the
  closing `>` of the name; whitespace runs are then collapsed outside literals only
  (`CppSpellingScanner.CollapseWhitespaceOutsideLiterals`, so `TextBox<"a  b">` keeps its string), and the whitespace
  just inside the outer brackets is removed: `Box<'y' // isn't a digit` with `>` on the next line is named
  `Box<'y'>`. An explicit specialization that no template encloses has concrete arguments, which clang 18 and 22
  report fully qualified, so `ResolveMacroQualifiedArguments` (through `ReadSpecializationArguments`, which all three
  specialization readers share) splits the written list at its top-level commas (`CppSpellingScanner.FindTopLevel`)
  and replaces each argument with a qualifier (an identifier before `::`, read with literals masked) that clang's
  spelling of the same position lacks, a macro (`SPDLOG_NAMESPACE::stopwatch`) or an alias, by clang's spelling;
  an argument without a qualifier, an expression or template argument (no `qualType`), a list longer than clang's or
  of a variadic template, and a partial specialization stay as written, and an unchanged list keeps its spacing.
  When the text cannot be read,
  `BuildTemplateArgumentFallback` joins the `TemplateArgument` `qualType`s, naming each canonical `type-parameter-D-I`
  after the Ith parameter of the template at depth D (`RenameCanonicalTemplateParameters` over the enclosing class
  templates' parameters, which `BuildClass` keeps in `_enclosingTemplateParams` while it walks a template's body, then
  the specialization's own), so a member partial specialization `pair_inner<A, C *>` of a class template keeps both
  names; a depth or index out of range, or an unnamed parameter, keeps the canonical spelling. A dependent template-id
  in an argument is written without the scope qualifier clang 22 adds (`StripDependentTemplateQualifiers`: the
  `templateName` of each `TemplateSpecializationType` under the argument that holds `::` is replaced, as a whole name
  followed by `<`, by its last component), because clang 18 reports the bare name and neither version reports the
  template's declaration, so a qualified name cannot be rebuilt for clang 18; the bare name is also how the header
  usually writes it and what the source text gives. A macro-written `FMT_TYPE_CONSTANT(basic_string_view<Char>, ...)`
  is therefore `type_constant<basic_string_view<Char>, Char>` with every clang version, while a complete type such as
  `fmt::basic_string_view<char>` (a `RecordType`, qualified by both versions) keeps its qualifier. When no argument is
  reported it uses `<...>`. The checks and naming are in `BuildClassSpecialization`, shared with the class-body walk, so
  a public explicit or partial specialization of a member class template is a nested class of the enclosing class.
- **WalkNamespace** — extends the namespace qualification and recurses; a namespace with a reserved name is skipped with
  its contents. A namespace whose `NamespaceDecl` has `isInline` (also `namespace a::inline b`) is recorded in
  `_inlineNamespaces`, and `BuildNamespaces` sets `CppNamespaceDecl.IsInline` for it, so a namespace is inline when any
  of its declarations is (a reopening may omit the keyword). A namespace block in an owned header records its own
  `FullComment` (`ReadOwnDoc`) in `_namespaceDocs` when the namespace has none yet, so the first documented block wins.
  clang attaches the comment of a nested namespace definition (`namespace a::b`) to `a` and to the nested `b`, which it
  marks `isNested`; the author wrote it for `b`, so a block whose children include an `isNested` namespace
  (`HasNestedNamespaceDefinition`) does not take it. The streaming pruner keeps the `inner` of every namespace, so its
  `FullComment` is in the pruned document.
- **WalkClassTemplate** — collects template parameters and the requires-clause (`ReadLeadingRequiresClause`) before
  building the primary `CXXRecordDecl` (`BuildClass`), which takes the clause as `CppClass.RequiresClause`.

#### Declaration parsers

- **ParseClass / BuildClass** — build `CppClass` records, including methods,
  fields, nested classes, aliases, deprecation, `final`, and direct base types.
  Members declared before any access specifier take the default access of the
  class key in `tagUsed`: public for `struct` and `union`, private for `class`; the class key is also kept as
  `CppClass.ClassKey` for the declaration line, and `ParseTypedefNamedTag`/`HandleTypedefNamedTagInClass` mark a
  record or enum named by a typedef `IsTypedefNamed`.
  Nested records go through the same method, so nested unions follow the same rule.
  Base-type extraction uses two paths: clang 18+ top-level `bases` array first,
  and older-clang `CXXBaseSpecifier` children through `HandleCxxBaseSpecifier`
  when the top-level array is absent. Both parse each specifier with `ParseBaseSpecifier`, which keeps the base as
  written: the type (`type.qualType`, as written, such as `Base<Crtp>`), `writtenAccess` as `CppBaseType.Access`
  (`null` for `none`, so an unwritten access is never shown as the access in effect), `isVirtual`, and
  `isPackExpansion`; the fields are the same in clang 18 and 22.
- **HandleNestedCxxRecord** — parses public nested class definitions.
- **HandleTypedefNamedTagInClass** — an unnamed record held in `ClassBodyState.PendingAnonymousRecord` or an unnamed
  enum held in `ClassBodyState.PendingUnnamedEnum`, followed by a public `TypedefDecl` that owns it, becomes a nested
  class or nested enum named after the typedef, as at namespace scope.
- **Member class template specializations** — a `ClassTemplateSpecializationDecl` or
  `ClassTemplatePartialSpecializationDecl` child of a class body is built by `BuildClassSpecialization` and added to the
  nested classes when the access is public; implicit instantiations appear only inside the `ClassTemplateDecl`.
- **ParseMemberFunctionTemplate** — a `FunctionTemplateDecl` in a class body is a member function template,
  constructor template, or conversion template. Its template parameters come from `CollectTemplateParams`, its
  requires-clause from `ReadLeadingRequiresClause`, and the
  templated member is the **first** `CXXMethodDecl`, `CXXConstructorDecl`, or `CXXConversionDecl` child, built by
  `ParseMethod` with the current access; the instantiations clang lists after it are skipped. clang 22 marks them
  with `TemplateInstantiationPattern`, but clang 18 and Apple clang do not, so the position decides, as in
  `ParseFreeFunctionTemplate`. The member's own doc comment wins and the template's is the fallback. The origin is
  refreshed from the templated member, except for a template a using-declaration names.
- **HandleUsingShadow** — a `UsingDecl` in a class body stores its comment and name in
  `ClassBodyState.PendingUsingDoc` and `PendingUsingName`; each following implicit `UsingShadowDecl` names a base
  member. Recent clang versions hold a copy of it in the shadow's `inner`; older ones (clang 18, Apple
  clang) give only its `target {id, kind, name}`, so `ResolveShadowTarget` takes the copy when its `kind` matches
  and else resolves the id through `FindDeclarationById`. That uses an index of the method, conversion,
  constructor, field, variable, function template, alias, typedef, record, and enum declarations (those with a source
  range, so not clang's reference stubs), built by `EnsureDeclarationIndex` on first use in one iterative pass over the
  `inner` arrays of the pruned document, plus the base classes that `ExtractDeclarations` reads back from the temporary
  file when a target is in a header that is not owned (see *Streaming input*). A `CXXMethodDecl`/`CXXConversionDecl`
  target goes through
  `ParseMethod` and a `FieldDecl`/`VarDecl` target through `ParseField`, with the current access (that
  of the using-declaration), and the member takes the using-declaration's comment, else its own, else the comment
  of the class template member it was instantiated from (`ReadPatternDoc`): clang attaches no comment to the
  methods of an implicit instantiation, so `using Base<Derived>::impl;` would otherwise lose the comment of
  `Base::impl`. `RecordPatternMembers`, run for each `ClassTemplateDecl` while the declaration index is built,
  maps each member of the template's implicit `ClassTemplateSpecializationDecl` children to the member of the
  definition with the same kind, name, and location offset (`TryGetDeclarationOffset`, the expansion offset for
  a macro-produced member); clang 22 also prints `TemplateInstantiationPattern`, but clang 18 does not, while the
  offsets match in both. Only templates whose definition is in an owned header can be matched: the pruned
  document holds no members of other class templates. The
  origin is not refreshed from the target, so the member stays attributed to the derived class. The base may be written
  in another header, and clang's JSON names a file only where it changes, so every target is parsed through
  `ReadInSourceFileOf`, which reads source text (such as template parameters) from the file the replay recorded for the
  target, or reads none when the target is in a header that is not owned. Any
  other child clears the pending comment. A `FunctionTemplateDecl` target goes through
  `ParseMemberFunctionTemplate` without refreshing the origin. A `TypeAliasDecl`, `TypedefDecl`, `CXXRecordDecl`,
  or `EnumDecl` target becomes a `CppTypeAlias` of the class named after the target, aliasing the using-declaration's
  name as written (`UsingTypeBase::value_type`), with the using-declaration's comment, else the target's; it is
  added when the access is public, like other class-scope aliases.
- **HandleInheritedConstructor** — an inheriting-constructor declaration (`using Base::Base;`) is followed by one
  implicit `ConstructorUsingShadowDecl` per base constructor, including the base's implicit copy and move
  constructors. Implicit targets and constructors whose only parameter is a reference to the base (copy and move,
  which are never inherited) are skipped. A `CXXConstructorDecl` target goes through `ParseMethod` and a
  `FunctionTemplateDecl` target through `ParseMemberFunctionTemplate`; each is renamed to the derived class and
  takes the using-declaration's comment, else its own. clang's JSON carries no access on members, so the base
  constructor's access is replayed from the `AccessSpecDecl`s of the base class body by `RecordMemberAccess` (while
  building the index) into `_memberAccessById`. After the class body is walked, `BuildClass` adds the inherited
  constructors except those whose parameter types equal those of a constructor the class declares, which hides them.
- **HandleDependentUsing** — in a class template, a using-declaration of a dependent base is an
  `UnresolvedUsingValueDecl` or `UnresolvedUsingTypenameDecl`: clang cannot resolve it before instantiation. It is
  returned as a `CppUsingDeclaration` in `CppClass.UsingDeclarations` with the declaration as written, read from the
  header through its source range plus `...` when it follows the range (a pack expansion) and `;` (else `using` +
  clang's name, with canonical `type-parameter-D-I` spellings replaced by the names of the template parameters in scope,
  as for specializations), the text after
  the last `::` of that declaration as `Name` (from `operator` on for an operator name, so a conversion such as
  `operator std::string` keeps its own `::`; clang's name when the declaration has no `::`), the current access, and its
  own comment.
- **Nested enums and typedefs** — in `ProcessClassBodyChild`, a public `EnumDecl` is built with
  `BuildEnum` (shared with `ParseEnum`) into `CppClass.Enums`, and a `TypedefDecl` goes to
  `HandleTypeAliasInClass` like a `using` alias. Both follow the nested-class rule: only public
  ones are documented.
- **FlattenAnonymousRecord** — an anonymous union or struct is an unnamed complete `CXXRecordDecl`
  followed by an implicit unnamed `FieldDecl` (and implicit `IndirectFieldDecl`s). The class walk
  keeps the unnamed record in `ClassBodyState.PendingAnonymousRecord`; when the next child is that
  implicit field, the record's non-implicit `FieldDecl`s are added through `ParseField` to the
  enclosing class's fields with the access in effect at the anonymous member, recursing into nested
  anonymous members. Any other next child (such as the named field of `struct { int x; } named;`)
  drops the pending record, so a named field of an unnamed type stays one field. The anonymous record's own
  comment has no declaration of its own to document, so its summary (else its details) is added to the front of
  the `Sections` of every field flattened out of it as a `CppDocSection` labeled `Anonymous union` or
  `Anonymous struct` (from `tagUsed`); a field without a comment gets one with only that section, so its summary,
  which documentation coverage checks, stays missing.
- **HandleClassTemplate** — parses public nested class templates, with their requires-clause, like `WalkClassTemplate`.
- **HandleTypeAliasInClass / HandleTypeAliasTemplateInClass** — parse public class-scoped aliases and alias
  templates through `BuildTypeAlias` / `BuildTypeAliasTemplate`.
- **ParseFreeFunction** — unwraps `FunctionTemplateDecl` when needed (`ParseFreeFunctionTemplate`, which passes the
  template's parameters and requires-clause as a `TemplateHead`) and builds namespace-level `CppFunction` records,
  `static` when its `storageClass` is `static` (internal linkage); the declaration parts clang normalizes are applied by
  `ApplyDeclarationAsWritten`, and a `FunctionDecl` that is not in a
  template is checked for an explicit specialization (`ApplyExplicitSpecialization`, both in the source text readers
  below).
- **AddOrMerge** — adds a namespace-scope function, variable, enum, or type alias to its
  namespace builder and records its position in `_entityIndex`, or, when the entity already has an
  entry, replaces that entry with the result of the kind's merge method. **Design decision**: one
  entry per entity. The entry keeps the first documented declaration's signature, location,
  namespace, and template parameters:
  - **MergeFunction** — parameters are merged position by position when the counts match (the first
    non-empty name and the first default argument win, so `int f(int, int = 2);` then
    `int f(int a, int b) {}` gives `int f(int a, int b = 2)`); the first doc comment found wins; the
    function is deprecated when any declaration is. The qualifiers and trailing-return flag are part of the
    first declaration's signature and stay. The attributes and deprecation message come from the first declaration
    that has them (a prototype without `[[nodiscard]]` and a definition with it), as for variables and enums.
  - **MergeVariable** — the first literal value and doc comment found win; deprecation is OR-ed. When the first
    declaration is `extern` and the later one is not, the later one is the definition and supplies the type, storage
    class, and `inline`/`constexpr`/`constinit`/`thread_local` flags, so the entry does not claim that a variable the
    header defines is defined
    elsewhere.
  - **MergeEnum** — the values come from the declaration that has them (an opaque declaration has
    none); the first doc comment wins; deprecation is OR-ed.
  - **MergeTypeAlias** — the first doc comment wins; deprecation is OR-ed.

  This documents the prototype and definition head that CppUnitTest.h's `TEST_MODULE_INITIALIZE` and
  `TEST_MODULE_CLEANUP` expand to once (clang attaches the comment above the macro use to both).
- **ParseEnum** — builds `CppEnum` and enumerator records, including per-value
  comments, through `BuildEnum`, which also keeps the scoped keyword (`scopedEnumTag`) and the fixed underlying type
  (`ReadEnumUnderlyingType`), and each enumerator's initializer (`ReadEnumeratorInitializer`).

#### Source text readers (`ClangAstParser.SourceText.cs`)

Readers that recover parts of a declaration as written from the source ranges clang reports, where the JSON holds only
a normalized, computed, or implied form. The offsets are the same in clang 18 and 22; the computed values are not, so
the text is preferred and the AST value is only the fallback (header unreadable, text from a macro).

- **ReadEnumeratorInitializer** — the initializer of an `EnumConstantDecl` is its one child that is not the doc comment
  or an attribute (`IsInitializerExpression`), whatever its kind: clang 22 wraps it in a `ConstantExpr` holding the
  computed `value`, clang 18 may give an `ImplicitCastExpr` without one, and the range covers the expression exactly in
  both. The text is read with `ReadDefaultArgumentText` (a lone `=` must precede it; a function-like macro at the end
  is extended through its arguments; lines are joined), else the `ConstantExpr` value (`ReadConstantExpressionValue`),
  else a simple literal (`ExtractDefaultValue`), else `/* ... */`, which also replaces a text longer than 64
  characters. `null` when the enumerator has no initializer.
- **ReadEnumUnderlyingType / ReadEnumBaseText** — `fixedUnderlyingType.qualType` keeps an alias as written
  (`std::uint8_t`) but spells a builtin type in full (`unsigned int` for `unsigned`), and is `int` for every scoped
  enumeration, even one with no type written, so the header decides when it can be read: the text between the `:`
  after the enumeration name (`loc`, not from a macro, separated only by whitespace and comments) and the next `{` or
  `;` is the type (whitespace runs collapsed), and a `{` or `;` after the name means none is written (`null`). An
  attribute-specifier-seq is only allowed before the name, so none is skipped after it. When the header cannot be read
  there, or the text holds a comment or preprocessor line, the reported type is used. `null` when clang reports no
  fixed underlying type.
- **ApplyDeclarationAsWritten** — applied to every function `ParseMethod` and `ParseFreeFunction` build: `IsInline`
  from the JSON `inline` property (`isInlineSpecified()`, true only for a written `inline`, also one a macro produces);
  `IsConstexpr` and `IsConsteval` (`ReadFunctionConstexprKind`): none without clang's `constexpr` flag (also set for
  `consteval`), so a keyword in an inactive `#if` branch of the head does not count; else the keyword written in the
  declaration head (`ReadDeclarationHead`), because clang's `constexpr` (`isConstexpr()`) is also true for a defaulted
  member that is only implicitly constexpr (`Widget() = default`, defaulted `operator<=>`) and its `immediate` also
  marks a `constexpr` function that escalates to an immediate one; else none for an `explicitlyDefaulted` function;
  else (a macro such as `FMT_CONSTEXPR` produced it, or the head cannot be read) `consteval` when `immediate`, else
  `constexpr`;
  `Attributes` and `DeprecationMessage` (`ReadAttributes`, `ReadDeprecationMessage`); `IsDefaulted` when
  `explicitlyDefaulted` is present (`"default"`, or `"deleted"` for a written `= default` that is
  implicitly deleted) and `explicitlyDeleted` is not; `TrailingRequiresClause` (`ReadTrailingRequiresClause`); and the
  placeholder return type of the head in place of clang's deduced type (`int ()` for `auto deduced()`), except for a
  constructor, a conversion function, or a trailing-return declaration. **Design decision**: a specifier is shown where
  it is declared, also by a macro, rather than where clang implies it; a macro that produces `constexpr` on a
  defaulted function cannot be told from the implicit one and shows none, and only an instantiated function (a member
  a using-declaration brings in from a class template base) can escalate, so only a macro-produced `constexpr` on such
  a member that escalates would read as `consteval`.
- **ApplyExplicitSpecialization** — a namespace-scope `FunctionDecl` with `TemplateArgument` children is an explicit
  specialization of a function template (its `range.begin` is the `template` of `template <>`; clang 22 also lists it,
  without a range, inside the primary `FunctionTemplateDecl`, whose first `FunctionDecl` alone is parsed): it is marked
  `IsSpecialization`, and its `TemplateArguments` are the list written after the name (`ReadTemplateArgumentText`, with
  `(` as the follower), else clang's arguments (`BuildTemplateArgumentFallback`), else `null` when no `<` follows the
  name (the arguments are deduced).
- **ReadDeclarationHead / TokenizeDeclarationHead** — the head of a function, variable, or data member declaration is
  the text from `range.begin`
  to `loc` (the name, or the `operator` keyword). It is tokenized (identifiers, literals, `::`, `&&`, `->`, single
  punctuation, each with its parenthesis depth; whitespace and comments dropped) without the parts that are never
  decl-specifiers or the type: a standard attribute (`[[...]]`), the keyword and argument list of `__attribute__`,
  `__declspec`, and `alignas`, the condition of `explicit(...)`, and a leading template header (`template <>` of an
  explicit specialization). clang 22 starts the range at a leading `[[attribute]]` and clang 18 after it, so dropping
  attributes makes both versions read the same tokens. When `range.begin` is in a macro it is the macro use, whose name
  and argument list are dropped (`API_EXPORT auto f()`). The decl-specifier keywords outside any group are the
  specifiers; the remaining tokens are a placeholder return type when `FormatPlaceholderType` accepts them: they hold
  `auto` or `decltype(auto)` (`MergeDecltypeAuto`), and no other group, literal, `->`, or trailing `::` (a qualified
  name), so a declarator group (`auto (*f())(int)`) keeps clang's type. The tokens are joined the way clang spells a
  type (`NeedsSpaceBetween`): `const auto &`, `auto &&`, `decltype(auto)`, `std::integral auto`. A name in a macro or
  a header that cannot be read gives no head.
- **ReadAttributes / ReadAttributeSpelling / ReadDeprecationMessage** — the standard attributes come from the
  `*Attr` child nodes (`WarnUnusedResultAttr` → `nodiscard`, `CXX11NoReturnAttr` and `NoReturnAttr` → `noreturn`,
  `DeprecatedAttr` → `deprecated`, `UnusedAttr` → `maybe_unused`, `NoUniqueAddressAttr` → `no_unique_address`),
  never from the declaration head, because clang 22 starts the declaration's range at a leading `[[attribute]]` and
  clang 18 after it, while the attribute node's range covers its name and arguments in both. Nodes clang adds
  (`implicit`) or copies from an earlier declaration (`inherited`) are skipped. The spelling is the node's source text
  when it starts with the standard name (`nodiscard("why")`), else the standard name, with the `message` property for
  `deprecated` (escaped for a string literal), so a GNU or Microsoft spelling or one from a macro shows the standard
  attribute with the same meaning. `ReadDeprecationMessage` returns the `message` of the `DeprecatedAttr` child (also
  an inherited one), empty without one, `null` without the attribute. **Design decision**: only these attributes are
  shown, because they change how callers use the declaration; `constinit` is a `ConstInitAttr` but a specifier, read
  by `ReadVariableSpecifiers`.
- **ReadVariableSpecifiers** — the specifiers of a `VarDecl` or `FieldDecl`: `inline` from the declaration head
  (`ReadDeclarationHead`), because clang's `inline` of a `VarDecl` is `isInline()`, also true for a `static constexpr`
  data member that is only implicitly inline; when the head cannot be read, the caller's `inline` fallback (clang's
  `inline` at namespace scope; for a data member only when it is not `constexpr`). `constexpr` is the JSON `constexpr`,
  true exactly where it is declared, also by a macro the head shows only by name; a variable is never implicitly
  `constexpr`. `constinit` is a `ConstInitAttr` child and `thread_local` the `tls` property. The head's placeholder
  type (`auto`) replaces clang's deduced type (`const int`, or `const auto` in a template).
- **ReadDeclaredValue** — the value after `=`: for a declaration with a placeholder type, the whole initializer as
  written (`ReadDefaultArgumentText`, else the literal, else `/* ... */`, which also replaces a longer text), because
  `static constexpr auto value;` is not valid C++; otherwise, for a `constexpr` or `constinit` declaration whose
  initializer is a simple literal (`ExtractConstexprFieldValue`), the literal as written (`3.14159`, `0x10`), else
  clang's value, omitted when longer than the limit. A computed initializer of a declared type is never shown.
- **ReadBitWidth** — the first expression child of a `FieldDecl` with `isBitfield`, read from its range
  (`ReadRangeSourceText`, `2 + 1`), else its computed `ConstantExpr` value.
- **ReadLeadingRequiresClause / ReadTrailingRequiresClause / ReadRequiresConstraint** — clang reports a
  requires-clause as an expression child of the template node (after its template parameters) or of the function node
  (between the parameters and the body), whose range covers the constraint but not the `requires` keyword, the same in
  clang 18 and 22. The candidates are the children that are not declarations, statements, attributes, comments,
  template arguments, or constructor initializers (`IsConstraintCandidate`); the first whose text the `requires` keyword
  precedes in the header (`IsPrecededByKeyword`) is the constraint. Its text runs over the range, through the
  arguments of a function-like macro at the end, and a constraint over several lines is joined to one line unless that
  would change its meaning (`CanJoinDefaultArgumentLines`), which gives `/* ... */`.
- **ParseTypeAlias / ParseTypeAliasTemplate** — build namespace-level `CppTypeAlias` records from
  `TypeAliasDecl`, `TypedefDecl` (a `typedef` declares the same thing as a `using` alias, so both
  share one record), and `TypeAliasTemplateDecl` nodes, through the shared builders:
  - **BuildTypeAlias** — name, underlying type (`type.qualType`), deprecation, and doc comment (its
    own, else the enclosing template's, else the use-site comment). Implicit nodes are skipped, so
    clang's builtin typedefs (`__int128_t`, `__builtin_va_list`, …) never appear; they also have
    reserved names and no file.
  - **BuildTypeAliasTemplate** — collects the template parameters and the requires-clause, then builds the first inner
    `TypeAliasDecl` with them.
- **ParseVariable** — builds namespace-level `CppVariable` records from `VarDecl` nodes:
  the type from `type.qualType` (which already holds the implied `const` of a `constexpr`
  variable), the `constexpr` and `inline` flags, `storageClass` (`static` or `extern`),
  deprecation, and the doc comment (the variable's own, else the enclosing template's, else
  the use-site comment). The specifiers come from `ReadVariableSpecifiers` (with clang's `inline` as the fallback) and
  the value from `ReadDeclaredValue`, with literals of at most `MaxVariableLiteralLength` (64) characters: a longer
  literal is omitted rather than cut, because a cut literal is not valid C++. A `VarDecl` with `parentDeclContextId` is
  the out-of-line definition
  of a static data member (`inline int Host::count = 0;`), which is already a field of its
  class, so it is skipped, as are implicit and reserved-name variables.
- **ParseVariableTemplate** — collects the parameters and the requires-clause of a `VarTemplateDecl` and builds its
  first `VarDecl` with `BuildVariable` (merged like `ParseVariable`); later children are references to the
  specializations and instantiations, which are walked at namespace scope (`ParseVariableSpecialization`).
- **CollectTemplateParams / TryParseTemplateParam** — read the `TemplateTypeParmDecl`, `NonTypeTemplateParmDecl`, and
  `TemplateTemplateParmDecl` children of a template declaration as `CppTemplateParam` records, in declaration order, for
  class templates (`WalkClassTemplate`, `HandleClassTemplate`), function templates (`ParseFreeFunctionTemplate`, which
  passes them to `ParseFreeFunction`), member function templates (`ParseMemberFunctionTemplate`), alias and variable
  templates, partial specializations, and concepts. `tagUsed` reports `class` for a constrained parameter and the JSON
  does not name its concept, so the declaration is the source text of the parameter's `range` (`ReadRangeSourceText`
  with `requireJoinable`: begin through the end token, whitespace runs collapsed, rejected when its lines cannot be
  joined, see `CanJoinDefaultArgumentLines`), which covers the parameter exactly as written, default included
  (`typename... Ts`, `unsigned long N = 4`, `Integral I = int`, `template <typename> class C = Box`); a default that
  closes on a `>` split from `>>` is covered too, because `TryGetEndpoint` reports that split token as the one byte it
  stands for. When the text cannot be read (an endpoint in a macro or another file, or an `#if` line, a line comment, or
  a line continuation inside it), the declaration is rebuilt (`RebuildTemplateParamDeclaration`: `tagUsed` or the type,
  a template template parameter's own parameters read the same way, `...` for a pack, the name) and followed by the
  default clang reports (`ReadReportedTemplateParamDefault`: a type's `qualType`, an expression as written or its value,
  a template's range text, else `/* ... */`), so `FMT_ENABLE_IF`'s `= 0` is kept. A default an earlier declaration gives
  (`defaultArg` `inherited from` that parameter) is appended to the parameter: the default recorded for that parameter
  in `_templateParamDefaults` (as written after its name, `ReadWrittenTemplateParamDefault`, else as clang reports it),
  else as clang reports it, so a definition shows the defaults of its forward declaration (the JSON library's
  `basic_json`, Eigen's `Matrix`). `isParameterPack` sets `IsPack`; unnamed parameters are kept with an empty name. A
  parameter marked `isImplicit` is skipped: clang invents one (`x:auto`) for each `auto` parameter of an abbreviated
  function template (`void f(Numeric auto x)`), which has no template header, so it would otherwise show
  `template <auto x>` and a Template Parameters row `x:auto` (the same in clang 18 and 22).
- **ParseConcept** — builds namespace-level `CppConcept` records for C++20
  `ConceptDecl` nodes (concepts may only be declared at namespace scope): template
  parameter names from `TemplateTypeParmDecl`, `NonTypeTemplateParmDecl`, and
  `TemplateTemplateParmDecl` children, the doc comment from `FullComment`, and
  deprecation from `isDeprecated` or a `DeprecatedAttr` child. clang exposes the
  constraint only as an expression tree, so the template header and constraint
  text are recovered by `ReadConceptSourceText`. When that fails, the header is
  synthesized as `template <typename A, typename B>` from the parameter names and
  the constraint is `null`; parsing never fails because of it.
- **ReadConceptSourceText** — reads the selected header's bytes once per parse
  (cached in `_sourceCache`; unreadable files cache `null`) and slices them by the
  byte offsets clang reports, which count from the start of the file as stored,
  including any UTF-8 byte-order mark, so slicing bytes before decoding UTF-8 is
  exact and CRLF files need no special handling. The template header is the text
  from `range.begin` (the `template` keyword) to `loc` (the concept name), without
  the trailing `concept` keyword and with whitespace runs collapsed to one space.
  The constraint is the text from the end of the name to
  `range.end.offset + range.end.tokLen`, trimmed, after skipping any leading
  `[[...]]` attribute groups and the `=` sign, with CRLF normalized to LF.
  `TryGetEndpoint` prefers an endpoint's `expansionLoc` (where a macro is written)
  and rejects an endpoint that names a file other than the current header; an expansion location at a `>` is the
  `>` clang split from a `>>` token (its spelling is in `<scratch space>`, never a macro use), so it is reported as
  one byte written in the header. When the
  end is inside a macro expansion, clang reports only the macro name, so
  `ExtendThroughMacroArguments` extends the slice through a following balanced
  `(...)` argument list, skipping string literals (raw strings included), character
  literals, and comments so a `)` inside them does not close the list; a `'` inside a
  number is a digit separator. Literals are lexed by `CppSpellingScanner.SkipLiteral` (see CppAstModel). A
  concept name produced by a macro, an endpoint in another file, out-of-range
  offsets, or a missing `=` yield `null` for the affected part.
- **ParseMethod** — builds `CppFunction` records for constructors, methods, and conversion functions
  (`CXXConversionDecl`, which the class-member walk dispatches beside `CXXMethodDecl`; `IsConversion` is set so the
  signature omits the return type), including `IsDeleted` and default parameters. The return type, the qualifiers, and a
  trailing return come from `SplitFunctionType` (a constructor keeps `void` as its return type but keeps its qualifiers,
  such as `noexcept`). `IsVirtual` is read from the `virtual` property and `IsPure` from `pure` (clang 18 and 22 write
  `virtual` only where the keyword is written, never an `isVirtual` key), and `IsOverride` and `IsFinal` from
  `OverrideAttr` and `FinalAttr` children through `ProcessFunctionBodyChild`, which collects the parameters, doc
  comment, deprecation, and these specifiers into a per-declaration `FunctionBodyState`. For a constructor or conversion
  function, `ExplicitSpecifier` comes from `ReadExplicitSpecifier`, and a conversion is named by `GetConversionName`
  (both below). A constructor is named after its class without template arguments (`TemplateFreeName`): clang names the
  constructor of a class template after the injected class name (`A<T>`, and clang 18 `box<type-parameter-0-0, M, true>`
  in a partial specialization), which is not how it is declared. The specifiers, `= default`, the trailing
  requires-clause, and a placeholder return type are applied by `ApplyDeclarationAsWritten`. Destructors and implicit
  members are skipped, and so are special members a macro generates (`IsMacroGeneratedSpecialMember`).
- **ReadExplicitSpecifier / FindExplicitKeyword** — clang's JSON AST has no explicit-specifier field on a
  `CXXConstructorDecl` or `CXXConversionDecl` (no key and no expression child, in clang 18 and 22 alike), so the
  specifier is read from the header. A declaration's `range.begin` is its first decl-specifier (`explicit`,
  `constexpr`, `virtual`, or a macro), never the `template <...>` header of a wrapping `FunctionTemplateDecl`, and its
  `loc` is the name (the `operator` keyword of a conversion). `FindExplicitKeyword` scans the bytes between them
  token-aware: comments and string, character, and raw string literals are stepped over whole
  (`CppSpellingScanner.SkipLiteral`), an identifier is
  read whole, and only an `explicit` outside `(...)` and `[...]` counts. That skips `[[nodiscard("explicit ...")]]`,
  `__attribute__((...))`, `__declspec(...)`, `alignas(...)`, and `/* explicit */`. clang 22 starts the range at a
  leading `[[attribute]]` and clang 18 after it; the scan gives the same result either way. A `(` after the keyword,
  possibly after whitespace and comments (`explicit /* note */ (false)`, skipped by `SkipWhitespaceAndComments`), is
  the C++20 condition, taken whole by `ExtendThroughMacroArguments` (balanced, stepping over literals and comments, so
  `explicit((sizeof(")") == 2))` stays whole); a multi-line condition is joined to one line like a default argument
  (`CanJoinDefaultArgumentLines`, `LineBreakRunRegex`), or becomes `explicit(/* ... */)` when it holds a line comment
  or a preprocessor line. A range that begins in a macro (`FIXTURES_INLINE explicit ...`) is read from the macro's
  use. An `explicit` that a macro produces (`#define MY_EXPLICIT explicit`), a name inside a macro, and a header
  that cannot be read (such as a base in a header that is not owned) give no specifier. An inherited constructor
  goes through `ParseMethod` in the base's header (`ReadInSourceFileOf`), so it keeps the base constructor's
  specifier, as in C++. Deduction guides, the only other declarations that take `explicit`, are not documented.
- **GetConversionName** — clang's `name` of a conversion spells its type canonically: template parameters as
  `type-parameter-D-I` (`operator type-parameter-0-0 *`), aliases resolved (`operator unsigned long` for
  `operator size_type`), and, in clang 18, qualified names without their scope. The `type.qualType` of the function
  keeps the declared spelling in clang 18 and 22 alike (`T *() const`, `ConversionPair<T, U> () const`,
  `size_type () const`), so the name is `operator` + the return type `SplitFunctionType` gives. A deduced conversion
  (`operator auto`, `operator const auto &`, `operator decltype(auto)`, matched by `DeducedPlaceholderRegex`) keeps
  clang's name, which holds the placeholder as written, because its `qualType` holds the deduced type once the body is
  seen (`int () const`). clang's name is also kept when the spelling has no parameter list or no return type. The
  parameter list is searched with the literals masked (`CppSpellingScanner.MaskLiterals`), so a conversion to
  `LiteralBox<'('>`, which clang names `operator LiteralBox` in clang 18 and 22, is named `operator LiteralBox<'('>`
  from its `qualType` `LiteralBox<'('> () const`. The name
  is used everywhere a conversion is shown, so headings, signatures, comment lines, operator pages, and the coverage
  display name all change together. **Design decision**: the name is rebuilt from `qualType` instead of mapping each
  canonical depth and index back to a parameter name, because that would need the template scopes of every
  enclosing class and would still not restore an alias name or clang 18's dropped scopes.
- **IsMacroGeneratedSpecialMember** — true when the member comes from a macro
  (`_currentOrigin.FromMacro`), is deleted (`explicitlyDeleted`), defaulted
  (`explicitlyDefaulted`), or implicit (`isImplicit`), and is a constructor, a
  destructor, or an `operator=` whose single parameter type is the enclosing class
  (`IsClassReferenceType` removes `const`, `volatile`, references, whitespace, template
  arguments, and namespace qualification before comparing). A deleted or defaulted
  member must also end inside the macro expansion (`IsRangeEndInMacro`: `range.end`
  carries `spellingLoc` and `expansionLoc`). A user-written member ends at a token
  written in the header (its `default`, `delete`, or last token), which clang prints
  as a bare location, so it is still documented even when its name alone is spelled
  through a macro (`#define NAME Widget` then `NAME() = default;`). An implicit member
  has no tokens of its own and follows the origin of its class.
- **ParseField** — builds `CppField` records for instance and static members (`FieldDecl` and class-scope
  `VarDecl` nodes): the specifiers and a placeholder type from `ReadVariableSpecifiers`, `mutable` from the JSON, the
  bit-field width from `ReadBitWidth`, the attributes and deprecation message (`ReadAttributes`,
  `ReadDeprecationMessage`), and the value from `ReadDeclaredValue` over the initializer (the expression child after a
  bit-field's width), with no length limit for a literal. Non-constant initializers of a declared type are never
  shown, since they are not guaranteed to be compile-time constant.
- **ExtractConstexprFieldValue** — recursively unwraps pure pass-through wrapper
  nodes clang inserts around literals (`ImplicitCastExpr`, `ConstantExpr`,
  `MaterializeTemporaryExpr`, `ExprWithCleanups`), then renders a display string
  for the following literal kinds: `IntegerLiteral`/`FloatingLiteral`/`StringLiteral`
  (clang's own pre-formatted `value` JSON string), `CXXBoolLiteralExpr` (via
  `ExtractBoolLiteralDefaultValue`), `CharacterLiteral` (via
  `ExtractCharacterLiteralValue`), and `UnaryOperator` (via
  `ExtractConstexprUnaryLiteralValue`). Any other node kind — e.g. `BinaryOperator`
  (a computed expression such as `2 * 21`) or `DeclRefExpr` (a reference to another
  named constant) — yields `null`, so the rendering feature never displays a
  folded or reconstructed value for anything other than the literal the user wrote
  directly.
- **ExtractConstexprUnaryLiteralValue** — reconstructs a leading `+`/`-` operator
  applied directly to a literal operand (e.g. `-5`) as the display string
  `"{op}{operandValue}"`, but only when the operand — after resolving its kind
  through `UnwrapPassThroughKind` — is not itself a `UnaryOperator`; this rejects
  a nested unary chain such as `- -5` (which would otherwise reconstruct as the
  misleading `--5`, readable as a C++ decrement expression rather than a
  double-negation) before delegating the actual value extraction to a recursive
  call to `ExtractConstexprFieldValue`. Any other unary opcode, or one wrapping a
  non-literal/computed operand (e.g. `-(2 * 21)`), yields `null` so compound
  expressions are never rendered as if they were literals.
- **UnwrapPassThroughKind** — resolves the `kind` of a node after unwrapping the
  same pure pass-through wrapper kinds that `ExtractConstexprFieldValue` unwraps,
  without extracting a value; used solely by `ExtractConstexprUnaryLiteralValue`
  to detect a nested `UnaryOperator` operand.
- **ExtractCharacterLiteralValue** — converts the clang-reported numeric code
  point of a `CharacterLiteral` node into a single-quoted C++-style display
  string: `0` renders as `'\0'`, and `\n`/`\r`/`\t`/`\\`/`'` render as their named
  escape forms; printable ASCII (32–126) renders as the bare character (e.g.
  `'A'`); anything else renders as the bare decimal code point as text (to avoid
  misrepresenting non-ASCII code points). Returns `null` when the `value` property
  is absent or not a JSON number.
- **ParseParameter / ReadDefaultArgumentText** — `ParseParameter` builds a `CppParameter` from a `ParmVarDecl`
  (name and `type.qualType`, and `IsExplicitObject` from `explicitObjectParameter`, which clang 18 and 22 set for a
  C++23 parameter declared with `this`, also inside a member function template). A parameter with `init` has a
  default argument, its first `inner` child, which is
  shown as written in the header: `ReadDefaultArgumentText` slices the header bytes between the expression's
  `range.begin` and `range.end` (`TryGetEndpoint`, so a macro token is located by its expansion location and an
  endpoint in another file is rejected), extending an end inside a macro through its argument list
  (`ExtendThroughMacroArguments`, so `FIXTURE_SCALE(2)` stays whole and `FIXTURE_DEFAULT_LEVEL` stays the macro
  name). The range is exact for commas (`std::map<int, int>{}`, `area(2, 3)`), parentheses, braces, string literals
  containing `)`, raw strings, lambdas, `sizeof(int) * 4`, and literal suffixes (`0U`, `1.5f`), in clang 18 and 22
  alike. The slice is accepted only when the last non-whitespace byte before it is a lone `=`
  (`IsPrecededByAssignment`); this rejects a default whose `=` comes from a macro (`int v FIXTURE_DEFAULT_ARG(5)`),
  a declaration a macro produces, a comment between `=` and the expression, and any location that does not point at
  this default. A multi-line default is put on one line (`LineBreakRunRegex` turns each line break and its
  indentation into one space; other spacing, including inside string literals, stays), unless
  `CanJoinDefaultArgumentLines` finds something whose meaning would change on one line: a line comment, a
  preprocessor directive line (`1 +` / `#ifdef A` / `2` / `#else` / `3` / `#endif` would otherwise mix both branches
  and lose `#endif`), a string, character, or raw string literal that spans lines, or a backslash line continuation.
  The scan steps over string, character, and raw string literals (`CppSpellingScanner.SkipLiteral`, which also tells
  the digit separator of `1'000` from a character literal and an identifier such as `BUFFER` from a raw-string prefix)
  and block comments whole, so a `//` inside
  `"http://x"` or `/* see http://x */` is not a line comment, and a block comment, valid C++ on one line, is kept.
  When the text cannot be read,
  `ExtractDefaultValue` renders the literal clang reports (integer, floating, bool, string, `nullptr`, a named
  constant, or a sign over one of them); when that fails too, or the result is longer than
  `MaxDefaultArgumentLength` (64) characters, the default is `ElidedDefaultArgument` (`/* ... */`). **Design
  decision**: the 64-character limit mirrors `MaxVariableLiteralLength` and never cuts an expression, but an
  over-long default is marked rather than omitted, because omitting it would make the parameter look required;
  `/* ... */` is used rather than `...`, which already means a C-style variadic or pack expansion in a parameter
  list.
- **ParseAccessSpec** — converts clang access specifiers to `CppAccessibility`.

#### Comment and text handling

- **ParseFullComment** — converts `FullComment` nodes into `CppDocComment` by walking their children in
  source order into a `FullCommentState`, whose slots are `DocText` accumulators frozen by `Build` (which
  returns `null` when every slot is empty). The first plain `ParagraphComment` is the summary and every later
  one a details paragraph (collected with `preserveLists: true`); a whitespace-only paragraph adds nothing.
  `CppDocComment.Details` joins the details paragraphs with blank lines.
- **Separator banners (IsStarBannerComment, IsSlashSeparatorText)** — clang reads a block comment opened with
  three or more stars (`/*** text */`, a `/*****` banner) and a line of four or more slashes (`////`, a
  `//////` banner line) as doc comments, which Doxygen treats as plain comments. clang gives the text after the
  opener, so the extra stars or slashes start the text. A comment whose opening text (`FindOpeningText`: the first
  `TextComment` of the comment's first top-level node, when that is a `ParagraphComment`) starts with a star, whatever
  follows it (`/***text */` too), gives no documentation (`/** *emphasis* */` starts with whitespace and is kept; a
  `///*emphasis*` line cannot be told apart and is ignored too). Only the opening is checked, so the text of a command
  or a `@code` line that starts with a star (`///@brief*Important*`, `*p = 1;`) is kept. A source line whose first
  `TextComment` is a run of slashes followed by whitespace or nothing (`IsRunBeforeWhitespace`; `/// /usr/path` is not
  a separator) is left out by
  `CollectTextNodes`, with the nodes clang split from it on that line, so a `/////`-framed `/// Doc` keeps `Doc`.
- **Markdown code blocks (HandleParagraphComment, AppendParagraphLines, HandleDetailsCommand,
  FullCommentState.OpenFence / OpenIndentedBlock, MarkdownCodeBlock)** — Doxygen reads Markdown, so a fenced or
  indented code block in a comment is code. clang splits it into one `TextComment` per source line (and more at
  `<` and `&`), into top-level paragraphs at blank lines, and reads a Doxygen command in it as a command. Only the
  top-level paragraphs (the description) and the `@details`/`@remarks`/`@remark` text are walked for code blocks; the
  text of every other command (`@brief`, `@note`, `@warning`, `@param`, ...) is collected as prose, a documented limit
  (`@code` serves code there).
  `GetCommentLines` splits a paragraph's children into source lines (`CommentLine`: child range, text, and the source
  column of the text from the `range.begin.col` clang reports, `GetCommentColumn`), each
  rebuilt as written by `RebuildCommentNodeText` (text as is, an inline command as `\name args`, an HTML tag as
  `<name attr="value">`, `<name/>`, or `</name>`, attributes from `EnumerateHtmlAttributes`). Indentation is measured
  in source columns (`CommentLine.Indent`: the text's column plus its leading whitespace, `GetIndentColumns`), so the
  comment decoration and the `/**` opener count as the whitespace Doxygen replaces them with. A tab counts as one
  column both before the text and inside it, because clang reports columns in bytes and the parser does not read the
  source line; expanding only the tabs inside the text would mix units and turn a tab-indented aligned paragraph into
  code. `RemoveIndentColumns` removes the same unit. `GetProseIndent` measures the prose column: the smallest column
  of the prose lines of the top-level paragraphs outside fences (not blank, not slash separators), of the commands (at
  their `@` or `\`), and of the continuation lines of commands' paragraphs. A fence (`TryOpenFence`) is a line of three
  or more backticks or tildes indented at most three columns past the prose, with an optional info string whose first
  word (`FenceInfoRegex`: `cpp`, `{.cpp}`, `.cpp`) is the language, sanitized by `SanitizeCodeLanguage` (letters,
  digits, `+#-_`, else `cpp`; shared with `@code{.lang}`); a backtick fence's info string cannot hold a backtick. Its
  lines are code (without the indentation up to the fence's column, `CommentLine.RemoveIndent`, and trailing
  whitespace) up to a closing
  fence of the same character, at least as long, and nothing else (`IsClosingFence`); a blank line between paragraphs
  is a blank code line, and the block ends at the next node that is not a paragraph or at the end of the comment
  (`CloseMarkdownCode`). The prose around a fence in the same paragraph is collected as separate runs
  (`AppendParagraphText`, through `CollectTextPiece` with a child range), so a fence in the first paragraph ends the
  summary and the text after it is a details paragraph; `@details`/`@remarks`/`@remark` text with a fence is split the
  same way (`HandleDetailsCommand`). A top-level paragraph after a blank line (after a paragraph or a command's
  paragraph) whose every line is indented at least four columns past the prose (`IndentedCodeColumns`) is an
  indented code block, unless the paragraph before it holds or continues a Markdown list item
  (`LastParagraphHadListItem`), whose continuation it is; consecutive ones are one block separated by a blank line.
  Each block becomes a `CppCodeExample` in `Examples` in source order, after `MarkdownCodeBlock.ToExample` trims the
  leading and trailing blank lines. **Design decision**: the blocks are code examples, like `@code`, rather than prose
  fenced blocks, because examples are shown as fenced code blocks in both formats and keep their lines; a Doxygen
  command at the start of a line inside a fence is still a command for clang (a `@param` line ends the block), a
  documented limitation (use `@code` for such code). clang keeps no marker for an inline command, so it is rebuilt
  with a backslash, the common marker in code (the escape `'\t'` reaches the parser as the command `t`); a code span
  writes it the same way.
- **Formula continuation** — clang ends the paragraph a formula is written in: `\f$...\f$`, `\f(...\f)`,
  `\f[...\f]`, and `\f{env}...\f}` become a `VerbatimBlockComment` named `f$`, `f(`, `f[`, or `f{` (with
  `VerbatimBlockLineComment` children), and the text after it a new top-level `ParagraphComment`.
  `FullCommentState.Current` is the `DocText` the last node was collected into (the summary, a details
  paragraph, the returns text, or the last parameter, exception, return value, see-also, or section entry);
  `HandleVerbatimBlockComment` appends the formula to it as `MarkdownEscaper.CodeSpan` of its trimmed lines
  (starting the summary or a details paragraph when there is none) and sets `ContinueAfterFormula`, so the next
  paragraph is appended to the same text instead of starting a new one. `CollectTextPiece` reports whether the
  source text started and ended with whitespace (`CollectedText`), so `DocText` puts a space between two pieces
  only where the source had one: `(\f$x\f$)` stays `(`x`)`. Any node that ends a text (a whitespace-only
  paragraph, a structural command) clears `Current`.
- **HandleBlockCommandComment** — dispatches on the command name (ignoring case): `brief`/`short` →
  `HandleBriefCommand` (the summary; a plain paragraph taken as the summary before it moves to the front of the
  details, as Doxygen keeps it in the detailed description; a second brief extends the summary);
  `details`/`remarks`/`remark` → a details paragraph with lists kept (`HandleDetailsCommand`, which splits it around
  a Markdown fence); `return`/`returns`/`result` → the returns
  text; `throws`/`throw`/`exception` → `Exceptions` and `retval` → `ReturnValues` through `AddNamedEntry`;
  `see`/`sa` → `SeeAlso`; `par` → `HandleParCommand`; the commands of `SectionLabels` (`note` Note, `warning`
  Warning, `attention` Attention, `pre` Precondition, `post` Postcondition, `invariant` Invariant, `deprecated`
  Deprecated, `since` Since, `todo` To do, `bug` Bug, `author`/`authors` Author, `version` Version, `date` Date,
  `copyright` Copyright) → a labeled `CppDocSection`, in source order. Every other command is ignored. Only the
  details text keeps lists; the other texts are one line. A `@deprecated` block is documentation only: it does not
  mark the declaration deprecated (only `[[deprecated]]` does).
- **AddNamedEntry** — clang versions print `@throws`/`@exception` differently: clang 22 gives the exception type
  in the command's `args` and the rest as its paragraph, clang 18 gives no `args` and the type is the first word
  of the paragraph (`GetFirstArgument`, else a split at the first space). `@retval` has `args` in both. An entry
  keeps an empty description; one without a name is dropped.
- **HandleParCommand** — clang 22 gives the title of `@par Title` in `args`; clang 18 gives none, and the title
  is the paragraph's first `TextComment` when it starts exactly where the command name ends
  (`TryGetSameLineTitle`, comparing `loc.offset` with the command's `loc.offset + tokLen`, `TryGetLocationOffset`),
  because `@par` followed by a line break has its text on a later line. `TryGetSameLineTitle` checks the JSON kind of
  each value it reads (the command and its first paragraph and text node are objects, `inner` an array, `text` a
  string, `offset` and `tokLen` numbers), so a node of any other shape has no title rather than throwing. A titled
  block is a section labeled with
  its title (the title text node skipped); an untitled one is a details paragraph.
- **HandleParamCommandComment / ReadParamDirection** — extracts `@param` entries and, for `TParamCommandComment`
  nodes, `@tparam` entries into `CppDocComment.TemplateParams`; an entry without text is dropped when the
  comment is built. clang reports a direction on every `ParamCommandComment` (`in` for a plain `@param`), with
  `explicit` true only when it is written (`@param[in]`, `@param[out]`, `@param[in,out]`), so only an explicit
  direction is kept (`FullCommentState.ParamDirections`, applied to `CppParamDoc.Direction` by `Build`).
- **HandleLinkCommand / AppendLinkRestLines** — clang 18 and 22 register `\link` as a verbatim block whose end
  command they never recognize (`closeName` empty), so every later line of the comment, including later commands,
  is a `VerbatimBlockLineComment`. The lines are joined; the link ends at `\endlink`/`@endlink` (`EndLinkRegex`),
  else at the end of its line. Its first word is the target and the rest the text, appended to the current text as
  `text (`target`)` (the code span alone without text), like `@ref target "text"`. The rest of the line and the
  following lines continue the current text until a blank line or a line that starts with a command, after which
  lines become details paragraphs split at blank lines (`FullCommentState.StartText`); all of it is escaped. Nothing
  is dropped, but commands after a `\link` are shown as text.
- **CollectTextPiece / CollectTextNodes / AppendTextNode** — flatten text-comment content; render
  `InlineCommandComment` through `AppendInlineCommand` (`b` → `**`, `em`/`e`/`a` → `*`, `c`/`p` →
  `MarkdownEscaper.CodeSpan`, other commands by clang's `renderKind`; the argument word is never dropped and
  `SplitTrailingPunctuation` keeps sentence punctuation outside the markup, but not a `)` that closes a `(` of the
  word or the `:` of a `::`, so `@c f()` is `` `f()` `` and `@c std::` stays whole); `@ref target` →
  `AppendReference` (a code span of the target, or `label (`target`)` when the next `TextComment` starts with a
  quoted label, `RefLabelRegex`, whose rest replaces that node's text); flat
  `HTMLStartTagComment`/`HTMLEndTagComment` pairs for `b`/`strong`/`i`/`em` (each tag instance is tracked on a
  stack so nested same-family tags match one-for-one; unmatched end tags are ignored and unclosed tags have their
  markers removed); and `tt`/`code`/`a` through `HandleHtmlSpanTag` (`CommentTextState.OpenSpans`): the start tag
  records where its content starts (and, for `a`, its `href` from `attrs`, `GetHtmlAttribute`, which accepts
  clang's `[["name", n], ["value", v]]` pairs and an object shape), and the matching end tag replaces the content
  with a code span or `[text](url)` (`<url>` in angle brackets when it has parentheses; the URL as text when the
  content is empty), removing emphasis markers still open inside it. A tag that is never closed, or a link whose
  target is empty or holds whitespace, a control character, `<`, or `>`, or uses a `javascript:`, `vbscript:`, or
  `data:` scheme (`IsScriptUrl`), leaves its text as written.
  By default every whitespace run collapses to one space (`WhitespaceRunRegex`). A text node on a new source line
  (`StartsNewSourceLine`) directly after another text node is joined to it with a space when neither side has
  whitespace; a text node clang split from the text before it on the same line (at `<` or `&`) is joined as written,
  so `std::vector<int>`, `operator<<`, and `const Widget&` keep their spelling. Inserted code spans and links are
  Markdown and written as they are.
- **Escaping (AppendCommentText, CommentTextState.CodeFence / InCode / EscapeUnterminatedCodeSpan)** — comment
  prose is Markdown, which Doxygen supports by default, but `A angle <T> and a < b && c > d` would lose `<T>` to an
  HTML tag, so every piece of raw comment text goes through `EscapeProseText` as it is appended, which escapes only
  `<`, `>`, and an `&` before a letter or `#` that starts no entity reference (`EntityReferenceRegex`): the text of
  `TextComment` nodes (a list item keeps its marker, `AppendListItem`), the words of `@b`/`@em` and unknown inline
  commands, `@ref` labels, `@par` titles, and `\link` text. A Markdown code span is kept, because Doxygen renders it
  as code too: a backtick run opens a span and the next run of the same length closes it, tracked in
  `CommentTextState.CodeFence` across the text nodes clang splits at `<` and `&`; inside it text is written as it
  is, an HTML tag is written as the tag, and an inline command as `\name args` (as in a Markdown code block). The
  content of an open `<tt>` or
  `<code>` tag is not escaped either (`InCode`), because the end tag makes it a code span. A span still open at
  the end of the piece is escaped from its backticks on (CommonMark shows the backticks literally).
  A raw HTML heading tag (`<h1>` to `<h6>`) is written escaped, as text. A `TextComment` that is exactly `%` is the
  escaped percent `\%` (or `@%`), whose escape clang consumed; outside code it is written `\%`, so
  `RewriteDoxygenProse` keeps it. A part that is later shown as code (the
  exception type clang 18 gives as the first word of a `@throws` text, a see-also name) is unescaped first
  (`UnescapeMarkdown`, which removes exactly the escapes collection adds, `\<`, `\>`, `\&`, `\[`, and `\%`).
  **Design decision**: Markdown written in a comment (`**bold**`, `[t](u)`, `` `code` ``, lists) passes through as
  written, because real headers rely on Doxygen's Markdown support; only what HTML would misread is escaped, and the
  pipes of table cells are escaped by the table writer.
- **RewriteDoxygenProse** — applied to every collected text (`DocText.Text`) before `EscapeHeadingSyntax`, outside
  code spans and fenced blocks (`TransformProseLines`): a Markdown inline link candidate (`MarkdownInlineLinkRegex`)
  whose text is empty or whose `[` directly follows a letter, digit, `_`, `]`, `)`, or an escaped `\>` (a raw `>`
  ends an HTML tag) is C++ (`operator[](3)`, `[](3)`, `handlers[i](x)`, `std::array<int, 3>[0](x)`) and gets its `[`
  escaped (`\[`); any other inline link whose target has no URI scheme
  (`UriSchemeRegex`, not `//host`) and whose path before `#` or `?` ends in `.html` or `.htm` points at a page of a
  Doxygen site (also an `<a href>` tag, already converted by `HandleHtmlSpanTag`) and is replaced by its text
  (`IsRelativeDoxygenPage`); other links, escaped `\[`, and images are kept as written. A `%` at the start or after a
  character other than a letter, digit, `_`, `%`, `\`, or a URL delimiter (`/`, `?`, `=`, `&`, `#`) and directly
  followed by an identifier (`::` allowed, `PercentWordRegex`) is Doxygen's prefix that suppresses an automatic link
  (`%Matrix`) and is removed (`IsDoxygenPercentPrefix`), unless the word is a printf or strftime conversion
  (`ConversionRegex`, an explicit set: a printf conversion `d i o u x X e E f F g G a A c C s S p n` with an optional
  length modifier `hh h ll l j z t L q I32 I64 I`, a strftime conversion
  `a A b B c C d D e F g G h H I j m M n p r R S t T u U V w W x X y Y z Z`, or one with an `E` or `O` modifier), so
  `50%`, `%d`, `%lu`, `%Y`, and `\%` stay and `%Q` loses its prefix. Pure and
  idempotent. **Design decision**: rewriting the collected Markdown, rather than each text node, also covers links
  that `<a href>` tags became and C++ text split over several nodes.
- **EscapeHeadingSyntax** — applied to every collected text (`DocText.Text`): a `#` that starts a line (after at
  most three spaces) and the `<` of a raw HTML heading tag (`<h1>` to `<h6>`, start or end, not already escaped)
  get a backslash, so a comment cannot add a heading whose anchor collides with the page's own; never inside a
  code span (tracked across lines, reset by a blank line) or a fenced code block (three or more backticks or
  tildes), both tracked by `TransformProseLines` and `AppendBacktickRun`, shared with `RewriteDoxygenProse`. A
  local helper until the branch is rebased onto the .NET pull request that adds
  `MarkdownEscaper.EscapeHeadingSyntax` to ApiMark.Core (marked with a TODO), following the same rule.
- **List-preserving mode** (`CollectTextPiece(node, preserveLists: true)`, `CommentTextState.PreserveLists`,
  `InList`, `ListBaseIndent`, `AppendListItem`, `NormalizeListText`) — clang emits one `TextComment` per
  source line of a paragraph and also splits a line's text at `<` and `&` (`std::vector<int>` is
  `' std::vector'`, `'<int'`, `'>'`). Only the first text of the block or a `TextComment` whose `loc` carries a
  `line` (clang's JSON dump writes `line` only when it changes, so this marks text on a new source line, after
  another text node, an inline command, or an HTML tag; `StartsNewSourceLine`) starts a source line; a text node
  clang split on the same line continues it. When such a text matches `ListItemRegex` (optional indentation, then
  `-`, `*`, `+`, `N.` or `N)`,
  then whitespace followed by text or by the end of the node, because clang splits `- @c json` into the
  text `" - "` and the command node) it is appended on a new line: the first item of the list
  is preceded by a blank line (unless it is the first text) and fixes the base indentation, and later
  items are indented by their source indentation minus that base. Inside a list, a line-starting text that
  is not an item and is indented past the base (including a whitespace-only text before an inline command
  or HTML tag) continues the item and is joined with a space; one that is not indented past the base is
  prose that ends the list: `InList` is cleared and the text starts a new paragraph after a blank line, so a
  later list starts a new list block with its own base indentation. Other text is joined as in the default mode.
  `NormalizeListText` then collapses whitespace runs per line, keeping each line's leading
  indentation. Text without list items gives the same result as the default mode.
- **CollectVerbatimBlockText / CollectVerbatimLines** — capture `@code` blocks as multi-line examples, each added to
  `CppDocComment.Examples` in source order as a `CppCodeExample`, also an empty block or one with only a language hint
  (the block being present is what counts). clang exposes `@code{.py}` as a first verbatim
  line `{.py}`; it is removed from the code and its language, sanitized to letters, digits, and `+#-_`
  (`SanitizeCodeLanguage`), is the example's `Language` (default `cpp`). Emitters pass it to `WriteCodeBlock`.
- **NormalizeSingleLine** — collapses multi-line text to a single paragraph line.

#### Type and location helpers

- **GetQualType / ReadType** — `GetQualType` returns `type.qualType` without calling conventions and without source
  locations (`RemoveSourceLocations`); `ReadType`, used for every return, parameter, field, variable, alias, and
  non-type template parameter type, also applies `NormalizeMemberPointerScopes` and
  `RestoreDependentTemplateQualifiers`.
- **RestoreDependentTemplateQualifiers** (in `ClangAstParser.SourceText.cs`) — clang 18 prints a dependent template name
  used as a template template argument without its nested-name-specifier (`apply<template fn, T...>` for
  `apply<Q::template fn, T...>`), and the JSON holds nothing more of it; clang 22 prints it whole. Each such name
  (`UnqualifiedDependentTemplateNameRegex`: `template name` right after `<` or `,`) is paired, in order, with the next
  `::template name` of the same name in the declaration's source text that no argument list follows
  (`WrittenDependentTemplateNameRegex`), and takes the qualifier `ReadDependentTemplateQualifier` reads back from that
  `::` (names with their template argument lists and the `template` keyword of a dependent template component, joined by
  `::`, and a leading global `::`: `Q`, `quote<F>`, `::ns::Q`, `Q::template nested<int>`). A type without such a name
  returns at once, so the header is read only where clang lost a qualifier; when the text cannot be read or holds no
  matching name, the type is kept as clang printed it.
- **RemoveSourceLocations** — clang names a lambda's closure type and an unnamed type after its location,
  `ns::(lambda at C:\Users\me\inc\p.hpp:18:19)`, which holds the absolute header path. At each `(`,
  `SourceLocationStartRegex` (`\G\((lambda|unnamed|anonymous)(?: [a-z]+)? at `) finds such a name and
  `SourceLocationEndRegex` (`:\d+:\d+\)`) its end, so a path with parentheses (`Program Files (x86)`) is removed whole;
  the name becomes its first word (`(lambda)`, `(unnamed)`, `(anonymous)`), because clang 18 writes
  `(unnamed struct at ...)` and clang 22 `(unnamed at ...)`, and the scope qualifier written before it is dropped. One
  linear pass; text without `at` is returned unchanged.
- **DeclareClosureTypeAuto** — a variable or static data member whose whole type, apart from cv-qualifiers, is
  `(lambda)` is declared `auto` (`ClosureTypeRegex`), so `inline auto on_event = [](int) {};` shows
  `inline auto on_event;` and a `constexpr` one `constexpr auto` (the emitter drops the implied `const`).
- **NormalizeMemberPointerScopes** — clang 22 writes the class of a member pointer as written (`int Statics::*`),
  clang 18 fully qualified without inline namespaces (`int conf::Statics::*`). For each `::*` outside template
  arguments (searched in `CppSpellingScanner.MaskNestedText`, right to left), `CppSpellingScanner.ReadQualifierChain`
  reads the chain of
  components before it (identifiers, each with optional template arguments), and `CountEnclosingScopePrefix`
  removes the longest leading run of components equal to `_enclosingScopes` from the outermost (skipping inline
  namespaces the chain leaves out), never the last component. Both versions then give `Statics::*`, `Inner::*` for a
  nested class, `other::Thing::*` for a foreign class, and `Box<T>::*` in a template. A global qualifier before the
  chain (`CppSpellingScanner.HasGlobalQualifier`), which clang 22 keeps as written (`int ::conf::Statics::*`,
  `int ::Thing::*`) and clang 18 leaves out, is removed too, in every scope including the global namespace, so the
  output has clang 18's form: `Statics::*` and `Thing::*`, never the invalid `::Statics::*` that removing only the
  enclosing scopes would leave. Like clang 18's spelling, `Thing::*` inside a namespace that also declares a `Thing`
  then no longer tells the global `::Thing` from that namespace's `Thing`; this ambiguity is accepted so both clang
  versions give the same documentation.
- **SplitFunctionType** — splits a function `qualType` into the return type, the qualifiers after the parameter
  list, and whether the declaration used a trailing return type (`FunctionTypeParts`). clang spells a function type
  as an abstract declarator with the parameter list and qualifiers at the position of the name: `int (int) const`,
  `void (*(int))(int)` (returns a function pointer), `int (&() &&)[3]` (returns an array reference),
  `void (C::*())(int)` (returns a member-function pointer), `void (*(*(int))(double))(char)`, and
  `auto (int) const -> void (*)(int)` exactly when the declaration used a trailing return type (there is no other
  JSON flag for it, in clang 18 and 22 alike). The scan runs over a copy with every character and string literal
  masked (`CppSpellingScanner.MaskLiterals`), because clang prints a character or string template argument, a
  `decltype` operand, or an exception-specification operand as a literal that may hold any parenthesis or bracket
  (`LiteralBox<'('> (*(int))(double)`, `void (decltype(')'))`, `void () noexcept(sizeof(LiteralBox<')'>) > 0)`);
  the parts are sliced from the original spelling at the same offsets. `FindParameterListOpen` scans left to right,
  skipping template arguments whole (`CppSpellingScanner.SkipTemplateArguments`, which follows the shared nesting rules
  so `(N > 2)`, `int[N > 1 ? 1 : 2]`, and the unparenthesized `1 < 2` of `Box<1 < 2> (*(int))(double)` neither close
  nor keep open the arguments, and steps over literals): a `(` right after an identifier character belongs
  to a type specifier (`decltype(`, `typeof(`, `_Atomic(`,
  `__attribute__((`) and is skipped to its match (`CppSpellingScanner.FindMatchingParenthesis`); a `(` followed by
  pointer, reference, or member-pointer operators
  and another `(` opens a declarator group (`FindDeclaratorGroupNestedOpen`, which scans an optional member-pointer
  class qualifier with its template arguments stepped over by `CppSpellingScanner.SkipTemplateArguments`, so the class
  `Box<(1 > 2)>` of `void (Box<(1 > 2)>::*())(int)` and the class `TBox<int[N > 1 ? 1 : 2]>` are recognized, then the
  operators with their cv-qualifiers),
  and the scan descends into it; any other
  `(` opens the function's parameter list. The qualifiers run from its matching `)` to the close of the enclosing
  group, to a top-level `->`, or to the end (found by advancing a `CppSpellingScanner.Nesting`, so an exception
  specification is stepped over whole), with `__attribute__((...))` spellings removed (`RemoveAttributeSpellings`,
  which also searches a literal-masked copy)
  and whitespace collapsed outside literals (`CppSpellingScanner.CollapseWhitespaceOutsideLiterals`, so
  `noexcept(sizeof(TextBox<"a  b">) > 0)` keeps its string): `const`, `const noexcept`, `&&`,
  `noexcept(sizeof(int) == 4)`, `throw()`. The return
  type is the text before the parameter list joined with the text after the qualifiers (`void (*` and `)(int)` give
  `void (*)(int)`), or the text after `->`. When no parameter list is found, the whole spelling is the return type
  with no qualifiers, so an unexpected spelling is shown rather than lost. The spelling it receives has no
  calling-convention attribute (see `GetQualType`). The previous right-to-left scan for the last parenthesized
  group broke every declarator-form return, every trailing return, and every `noexcept(expression)` or `throw()`.
- **GetQualType / RemoveCallingConventions** — every type the parser records (return,
  parameter, field, variable, alias, base, and template-argument fallback types) is read
  through `GetQualType`, which removes each calling-convention type attribute clang appends
  (`CallingConventionAttributeRegex`: `__attribute__((cdecl))`, `stdcall`, `fastcall`,
  `thiscall`, `vectorcall`, `regcall`, `pascal`, `ms_abi`, `sysv_abi`, the Swift, preserve,
  AArch64, RISC-V, and `pcs("...")` conventions, with the whitespace before it), wherever it
  occurs, including inside a function-pointer parameter type. clang prints a convention in this
  form whatever the header wrote (`__cdecl`, `__stdcall`, a macro such as `WINAPI` or
  `CALLING_CONVENTION`, or the attribute), on every target. **Design decision**: calling
  conventions are omitted rather than reproduced, because the convention is an ABI detail the
  compiler takes from the header and callers never write; it is often spelled through a macro, so
  reproducing it as written would need source slicing that macros make unreliable, and clang
  reports only its canonical attribute. Other type attributes (such as `neon_vector_type`) are kept.
  On a target that does not support a convention, clang prints a `-Wignored-attributes` warning
  (not an error) and may drop the attribute; the result is the same.
- **UpdateCurrentFile / GetCurrentSourceLocation** — see *Location attribution*.
- **IsOwned** — enforces the selected-header plus include-root ownership rule.
  Uses `ApiMark.Core.PathHelpers.NormalizeCase` to resolve the source file, and
  `ApiMark.Core.PathHelpers.NormalizeCaseDirectory` to resolve each configured public
  include root, to their actual on-disk casing (rather than guessing case sensitivity
  from the operating system); `NormalizeCaseDirectory` guarantees each normalized root
  ends with exactly one trailing separator and never corrupts a bare filesystem root
  (e.g. `C:\` or `/`) into an ambiguous drive-relative or empty path the way a manual
  trim-then-normalize composition would. The method then checks the
  root-prefix match via `StringComparison.Ordinal` (the same case-sensitive
  comparison `PathHelpers.Comparer` exposes) and the selected-headers membership
  check via the `PathHelpers.Comparer`-backed `_selectedHeaders` set, so header
  path matching is correct regardless of the build host's file-system case
  sensitivity. Both the per-declaration ownership result (keyed by the
  as-supplied, non-normalized source file) and the normalized public include
  roots (computed once by the constructor) are memoized, since `_currentFile`
  commonly repeats across many consecutive declarations. `Parse` normalizes
  `CppGeneratorOptions.PublicIncludeRoots` once up front — before building the
  clang `-I` arguments — and passes both the resulting `normalizedOptions` and
  the same `directoryEntryCache` instance into this constructor, so re-deriving
  `_normalizedPublicIncludeRoots` here is a cheap, already-cached no-op (every
  directory segment was already enumerated and cached during `Parse`'s own
  normalization pass) rather than a fresh re-scan. This also keeps the
  constructor correct on its own if it is ever invoked with un-normalized
  options and a fresh cache directly.
- **GetKind / GetName / GetNsBuilder / BuildNamespaces** — JSON and
  namespace-builder utilities.
- **GetDeclarationName / IsReservedIdentifier** — return a declaration's name, or
  `null` when it is reserved for the C++ implementation: it begins with two
  underscores or with an underscore and an ASCII uppercase letter. Used instead of
  `GetName` for namespaces, classes (including nested classes and templates),
  methods, fields, free functions, enums, enumerators, type aliases, concepts, and variables, so
  reserved declarations are never documented or counted by documentation coverage.
  Template and function parameter names are not filtered.

### Error Handling

- `ArgumentNullException` — thrown when `headers` or `options` is null.
- `ArgumentException` — thrown when `headers` is empty or contains null/whitespace
  entries.
- `InvalidOperationException` — thrown when clang cannot be found, when clang exits
  non-zero and produces no usable JSON (the message carries clang's stderr), or when
  stdout is not valid JSON, including output that ends before its root object does
  (a `JsonException` from either streaming pass becomes `Failed to parse clang JSON
  AST output: ...`). Also thrown, naming the temporary file, when the file for
  clang's output cannot be created or written (for example because the temporary
  folder is full). The comment-only run of `ParseUseSiteComments` fails the same way,
  through `RunClangForJson`; its stderr error lines are appended to `Errors`.
- Also thrown when the scratch folder cannot be created under the system temporary
  folder (the message names the folder and the reason). A combined header or comment
  header that cannot be written throws the `IOException` or
  `UnauthorizedAccessException` of the write.
- The scratch folder, with the combined header and the comment header in it, is
  removed when `Parse` returns or throws, without following a link left inside it and
  without throwing (a cleanup failure never hides the result). The temporary file of
  clang's output is deleted on close and is disposed on every path: by `RunProcess` or
  `RunClangForJson` when they fail, and by `Parse` (with the pruned document and the
  documents read back by `ExtractDeclarations`) when the walk ends or fails.
- An unreadable header loses only the use-site doc comments (or concept text) read
  from it; parsing continues.
- A location whose file path cannot be resolved (a path that holds a NUL character,
  which `Path.GetFullPath` rejects) is treated by `IsOwned` as a file that is not
  owned, so the declarations attributed to it are not documented; parsing continues.
- A location value of a JSON type clang does not print — an `offset` or `line` that is
  not a number, or a `file` that is not a string, in a node's `loc`, its `spellingLoc`
  or `expansionLoc`, a `range`, or any other object the replay probes as a location — is
  ignored as if it were not printed (a nested object or array is skipped whole), so a
  change to the shape of clang's output cannot fail pruning; parsing continues.
- A class template member whose location `offset` is not a number is ignored when the
  members of the template definition are matched with the members of its instantiations
  (`TryGetDeclarationOffset`), as if it had no offset: that member is not matched, so a
  using-declaration that names it gets no doc comment from the template definition;
  parsing continues.
- A source-location endpoint of a JSON shape clang does not print, read where header text
  is sliced (`TryGetEndpoint`) — an endpoint or expansion location that is not an object,
  or an `offset` or `tokLen` that is not a number that fits an `int`, or whose sum does
  not fit an `int` — gives no position,
  so the text falls back to what the JSON holds; a `file` that is not a string is ignored,
  as if it were not printed; parsing continues.
- A node property that clang prints as a string or a boolean but that has another JSON
  type — a `kind`, `name`, `storageClass`, or `type.qualType` that is not a string, a
  `type` that is not an object, or a boolean flag that is not a boolean — is ignored by
  the shared JSON helpers (`GetStringProperty`, `GetKind`, `GetName`, `GetStorageClass`,
  `GetQualType`, `GetBoolProperty`), as if it were not printed, and so is any property of
  a node that is not an object; parsing continues. Every boolean flag the walk reads
  (such as `isImplicit`, `isDeprecated`, `completeDefinition`, `variadic`, and
  `explicitlyDeleted`) goes through `GetBoolProperty`, so a flag that is not a boolean is
  read as not set. Other string properties read outside these helpers (such as `tagUsed`
  or `access`) are not covered; see the open item below.
- A tree of a shape clang does not print is skipped where it holds no declaration the
  walk can read: a root that is not an object, an `inner` of the root, a namespace, or a
  class that is not an array, and an element of an `inner` array that is not an object
  (`WalkTranslationUnit`, `WalkNodes`, `BuildClass`, `UpdateCurrentFile`), and the
  `inner` of a declaration whose doc comment is read that is not an array gives no doc
  comment (`ReadOwnDoc`); parsing continues.
- A class template specialization whose name offset is past the end of the header bytes
  is treated like one in a header that cannot be read (`IsQualifiedDeclaratorName`): its
  name is not known to be qualified, so it is documented; parsing continues.
- A literal or default-argument expression of a JSON shape clang does not print — a literal
  `value`, an `opcode`, or a referenced declaration of another type, or an `inner` that is
  not an array — gives no value (`ExtractConstexprFieldValue`, `ExtractDefaultValue` and
  their helpers, `ParseParameter`, `ReadDefaultArgumentText`, through `GetStringProperty`
  and `TryGetFirstInner`), so the value is left out or shown as `/* ... */`; parsing
  continues.
- Open item, not handled: the walk's other nested reads (about 60) do not check their JSON
  type. They include an `inner` read as an array or as an object (such as in
  `CollectTemplateParams`, `ParseFreeFunction`, and `BuildEnum`), a nested object such as a
  `range` (`ReadDeclarationHead`), and string properties read outside the shared helpers
  (such as `tagUsed` and `access`). Changing a single value of an owned declaration to an
  unexpected JSON kind can reach these reads — for example, a class template or a function
  whose `inner` is an object, an enum whose `inner` is a number, or a function whose
  `range` is a number. The conversion then fails with an undocumented
  `InvalidOperationException` from System.Text.Json instead of skipping the value. The
  scheduled `clang-ast` fuzz campaign (`fuzz.yaml`) is expected to report findings in this
  class until a follow-up adds a type-checked accessor layer for every nested read of the
  walk; filing a follow-up issue for it is recommended.

### External Interfaces

#### clang (consumed)

- *Type*: out-of-process OTS CLI tool.
- *Role*: consumer.
- *Contract*: launches clang as a subprocess via `RunProcess`, copies stdout (JSON
  AST) into a temporary file and reads it back as a stream, captures stderr, and maps
  a non-zero exit code with no usable JSON to `InvalidOperationException`. Relies on
  clang printing a declaration's spelling and
  expansion locations for macro expansions and printing a location's `file` and
  `line` only when they differ from the previously printed location's. When owned
  macro-produced declarations have a doc comment above the macro use, clang runs a
  second time, on a header of those comments only in the scratch folder. Relies on
  clang attaching only Doxygen doc comments without `-fparse-all-comments` (plain `//`
  and `/* */` comments get no `FullComment`), and on the comment node shapes of clang 18
  and 22: one `TextComment` per source line (more at `<` and `&`), a `line` in `loc` only
  when the line changes, and a new top-level `ParagraphComment` after a blank line.
- *Constraints*: must be discoverable at runtime and able to read the scratch folder
  under the system temporary folder, which needs free space of about the size of
  clang's output while `Parse` runs.

### Dependencies

- **CppGeneratorOptions** — supplies include roots, defines, standard, clang path,
  clang subprocess timeout, and additional compiler arguments.
- **CppAstModel** — destination record model for parsed output.
- **System.Text.Json** — Utf8JsonReader streams clang's output; JsonDocument holds the pruned document and is
  traversed by the walk.
- **PathHelpers** — `NormalizeCase` and `NormalizeCaseDirectory` resolve source files and
  public include roots to their actual on-disk casing for the ownership check.
- **FileScope** (Shared Package) — `ScratchDirectory` creates, writes, and removes the scratch
  folder of the files created for clang; see *FileScope*.

### Callers

- **CppGenerator** — sole caller of `ClangAstParser.Parse`.
