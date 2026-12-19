## PathHelpers

![PathHelpers Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

PathHelpers is the single, auditable point for the case rules of input paths shared
across ApiMark: resolving a path to its actual on-disk casing so that two
differently-cased spellings of the same file or directory can be recognized as
identical, regardless of platform or file-system case sensitivity.

Centralizing this concern here prevents it from being re-implemented (or forgotten)
independently by each caller. Output paths are not handled here: the pages and page lists
are written, contained, and deleted through the FileScope Shared Package (see *FileScope*),
which replaced the earlier safe path combiner and output-folder helper of this unit, and
the log file and results file are written with plain .NET I/O.

### Data Model

PathHelpers is a `public static` utility with no instance fields. It exposes one
public property, `Comparer`, and two public methods. `Comparer` holds no state and is
safe to call concurrently. `NormalizeCase` and `NormalizeCaseDirectory` themselves hold
no instance state, but when callers pass a shared `directoryEntryCache` dictionary they
are responsible for synchronizing their own access to it (e.g. scoping one cache per
generation run and using it from a single thread).

### Key Methods

**PathHelpers.Comparer** (`public`): The `StringComparer` (always
`StringComparer.Ordinal`) to use once paths have been normalized via `NormalizeCase`.
There is no reliable way to infer file-system case sensitivity from the operating
system alone (both macOS/Windows can host case-sensitive volumes; Linux can host
case-insensitive file systems) — comparing normalized results case-sensitively is the
only combination correct regardless of platform or file system.

**PathHelpers.NormalizeCase** (`public`): Resolves an absolute path to its actual
on-disk casing by querying the file system directly, one path segment at a time,
rather than guessing based on the operating system.

- *Parameters*: `string path` — an absolute path to normalize (e.g. via
  `Path.GetFullPath`). `Dictionary<string, string[]>? directoryEntryCache` — an
  optional, caller-owned cache of parent-directory entry listings reused across
  multiple calls to avoid redundant directory enumeration when many paths share
  common ancestor directories; pass `null` to normalize a single path with no caching.
- *Returns*: `string` — `path` with every segment that exists on disk replaced by its
  actual on-disk casing. Segments that do not exist are left exactly as supplied.
- *Root handling*: A drive-letter or UNC root prefix is never a directory entry that
  can be looked up, so it is canonicalized separately: drive letters are converted to
  uppercase (they carry no meaningful case identity); UNC server/share roots are
  converted to lowercase (a stable, deterministic form, since there is no
  locally-queryable "real" casing without a network round trip). Roots that are
  neither (e.g. Unix's `/`) are returned unchanged.
- *Ambiguity handling*: For each subsequent segment, an exact (ordinal) match against
  the parent directory's actual entries always wins when one exists. Failing that, a
  case-insensitive match is only accepted when exactly one distinct entry matches —
  if two or more case variants coexist (a case-sensitive file system) and none matches
  exactly, the method refuses to guess and returns the segment unresolved rather than
  letting unspecified directory-enumeration order silently pick one.

**PathHelpers.NormalizeCaseDirectory** (`public`): Resolves a directory path to its
actual on-disk casing (like `NormalizeCase`) and guarantees the result ends with
exactly one directory separator, for callers that treat a configured directory as a
path *prefix* — e.g. `StartsWith` matching or direct string concatenation into a glob
pattern — rather than a final destination.

- *Parameters*: `string path` — an absolute or relative directory path to normalize
  (resolved via `Path.GetFullPath` internally). `Dictionary<string, string[]>?
  directoryEntryCache` — forwarded to `NormalizeCase`; see that method for scoping
  guidance.
- *Returns*: `string` — the normalized, fully-qualified directory path with exactly one
  trailing `Path.DirectorySeparatorChar` or `Path.AltDirectorySeparatorChar`.
- *Why not compose it from `NormalizeCase`*: a naive
  `NormalizeCase(path).TrimEnd(separator) + separator` composition is unsafe for a bare
  filesystem root such as `C:\` or `/` — trimming its trailing separator produces
  `"C:"` (a drive-*relative* reference that `Path.GetFullPath` resolves against the
  current directory on that drive, not the drive's root directory) or an empty string
  (which fails `Directory.Exists` even though the root plainly exists). If a caller
  later re-derives a trailing separator by re-running that trimmed value through
  `Path.GetFullPath` or `Directory.Exists`, the root is silently corrupted rather than
  merely losing a separator. `NormalizeCaseDirectory` instead normalizes the untouched,
  fully-qualified path directly — `NormalizeCase`'s own root canonicalization already
  preserves a root's trailing separator — and appends one only when normalization did
  not already produce one (i.e. for any path below the root).

### Error Handling

**NormalizeCase**: normalization is best-effort and never throws for a not-yet-existing
path or path segment — a directory that does not exist, or one whose contents cannot
be enumerated (e.g. a transient permissions failure), is simply left unresolved without
caching the failure, so a later, successful lookup is not permanently blocked by an
earlier transient error.

### Dependencies

N/A - PathHelpers has no dependencies on other units, subsystems, OTS items, or shared
packages.

### Callers

- **ApiMark.DotNet.DotNetGenerator** — deduplicates reference-path search directories via
  `NormalizeCase`/`Comparer` before seeding a Mono.Cecil `DefaultAssemblyResolver`.
- **ApiMark.DotNet.ExternalXmlDocResolver** — keys its per-reference-path documentation
  cache via `NormalizeCase`/`Comparer` so differently-cased spellings of the same
  reference assembly path collapse to a single cache entry.
- **ApiMark.Cpp.CppGenerator** — normalizes every configured public include root via
  `NormalizeCaseDirectory` once in `Parse`, before `CollectHeaderFiles`'s existence
  check, glob-pattern synthesis, or clang invocation uses them.
- **ApiMark.Cpp.CppEmitter** — normalizes each declaration's source file via
  `NormalizeCase`/`Comparer`, and every configured public include root via
  `NormalizeCaseDirectory`, in `GetIncludePath` so the longest-matching-root comparison
  is correct regardless of the build host's file-system case sensitivity.
- **ApiMark.Cpp.CppAst.ClangAstParser** — normalizes each declaration's source file via
  `NormalizeCase`/`Comparer`, and every configured public include root via
  `NormalizeCaseDirectory`, in `IsOwned` so ownership filtering against
  `PublicIncludeRoots` and the selected-headers set is correct regardless of the build
  host's file-system case sensitivity.
- **OutputManifest** — refers to `Comparer`'s documented case rules: the folder listings,
  not the operating system, decide case.
