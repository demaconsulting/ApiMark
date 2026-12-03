## PathHelpers

![PathHelpers Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

PathHelpers is the single, auditable point for three related path-safety and
path-reliability concerns shared across ApiMark:

- Combining user-supplied path segments with a base directory without permitting
  directory-traversal escapes.
- Resolving a path to its actual on-disk casing so that two differently-cased
  spellings of the same file or directory can be recognized as identical, regardless
  of platform or file-system case sensitivity.
- Creating the missing folder of an output file before the file is written.

Centralizing these concerns here prevents them from being re-implemented (or forgotten)
independently by each caller.

### Data Model

PathHelpers is a `public static` utility with no instance fields. It exposes one
public property, `Comparer`, and four methods. `SafePathCombine` and `Comparer` hold
no state and are safe to call concurrently. `NormalizeCase` and `NormalizeCaseDirectory`
themselves hold no instance state, but when callers pass a shared `directoryEntryCache`
dictionary they are responsible for synchronizing their own access to it (e.g. scoping
one cache per generation run and using it from a single thread). `CreateParentDirectory`
creates folders on the file system.

### Key Methods

**PathHelpers.SafePathCombine** (`internal`): Safely combines a base path with one or
more validated relative path segments.

- *Parameters*: `string basePath` — trusted base directory. `params string[] relativePaths`
  — zero or more caller-supplied relative path segments appended in order.
- *Returns*: `string` — the combined path. When no segments are supplied, returns
  `basePath` unchanged.
- *Preconditions*: `basePath` must not be null. `relativePaths` must not be null. Each
  segment must not be null.
- *Postconditions*: The returned path is the result of joining all segments to `basePath`
  in order and resolves within the normalized base path.
- *Throws*: `ArgumentNullException` when `basePath`, `relativePaths`, or any individual
  segment is null. `ArgumentException` when the combined path resolves outside `basePath`.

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

**PathHelpers.CreateParentDirectory** (`public`): Creates the folder that will hold an
output file, when that folder does not exist.

- *Parameters*: `string path` — path of the output file, absolute or relative to the
  current directory.
- *Returns*: `void`.
- *Preconditions*: `path` is non-null and not empty or blank.
- *Postconditions*: The folder of `path` exists; the file itself is not created.

Steps: (1) reject a null, empty, or blank path via `ArgumentException.ThrowIfNullOrWhiteSpace`;
(2) resolve the path with `Path.GetFullPath` and take its folder with
`Path.GetDirectoryName`, returning when there is none (a root path); (3) call
`Directory.CreateDirectory`, which creates every missing folder and leaves an existing
folder unchanged. Every output file the tool writes outside a folder it creates itself
(the `--log` file and the `--results` file) passes through this method, so a missing
output folder is handled in one place.

### Error Handling

**SafePathCombine**: joins all segments using `Path.Join`, then applies a single
escape check: `Path.GetFullPath` is called on both the base and the combined path, and
`Path.GetRelativePath` confirms the result still resolves under the base.
`ArgumentException` is thrown when and only when the normalized combined path escapes
(resolves above) the base directory — that is, when the relative path from the base
to the combined result starts with `..` or is itself rooted.

Individual segments may contain `..` components or be rooted provided the combined
result does not escape — for example segments `["baa", ".."]` on base `C:\foo` resolve
back to `C:\foo` and are accepted. Only the final resolved position matters.

`Path.Join` is used rather than `Path.Combine` so no segment can silently replace the
base path.

**NormalizeCase**: normalization is best-effort and never throws for a not-yet-existing
path or path segment — a directory that does not exist, or one whose contents cannot
be enumerated (e.g. a transient permissions failure), is simply left unresolved without
caching the failure, so a later, successful lookup is not permanently blocked by an
earlier transient error.

**CreateParentDirectory**: throws `ArgumentNullException` for a null path and
`ArgumentException` for an empty or blank path, and propagates `ArgumentException`
(invalid path), `NotSupportedException` (unsupported path format), `IOException` (for
example, a file has the folder's name), and `UnauthorizedAccessException` from the BCL.
It does not report errors itself; callers turn these exceptions into an `Error:` message
and exit code 1.

### Dependencies

N/A - PathHelpers has no dependencies on other units, subsystems, OTS items, or shared
packages.

### Callers

- **FileMarkdownWriterFactory** — combines the configured output root with caller-supplied
  subfolder and file-name segments before creating directories and files.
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
- **ApiMark.Tool.Cli.Context** — calls `CreateParentDirectory` before opening the
  `--log` file.
- **ApiMark.Tool.SelfTest.Validation** — calls `CreateParentDirectory` before writing
  the `--results` file.
