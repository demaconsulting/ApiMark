## GlobFileCollector

![GlobFileCollector Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

GlobFileCollector is a stateless utility class in ApiMarkCore that provides
filesystem-based file discovery using gitignore-style glob patterns. It is
shared across all ApiMark language generators that require pattern-driven file
collection (currently C++ and VHDL), so the pattern language, the treatment of
links, and the order of the files are the same for every language. Callers
supply an ordered list of inclusion and exclusion patterns (or, for C++ include
folders, a list of folders), a set of language-specific file extensions, and a
working directory for relative pattern resolution; the collector returns a
deduplicated list of absolute file paths in a fixed order. The walk itself is
done by the FileScope Shared Package (see *FileScope*).

### Data Model

`GlobFileCollector` is a `public static class` with no instance state. All
members are stateless and thread-safe; each call creates and disposes its own
FileScope scope.

Internal fields and types:

- `WalkOptions` (`GlobOptions`, private static readonly): the options of every
  walk, the FileScope defaults spelled out: names compared ignoring case,
  links to folders found while walking not entered, braces literal, wildcards
  matching names that start with a dot, no depth limit.
- `CleanPattern` (private readonly record struct): one trimmed pattern without
  its `!` mark (`Body`, never empty) and whether it excludes (`IsExclusion`).

Pattern language (provided by FileScope and documented for users in the
*Glob Patterns* section of the user guide):

- `/` separates segments (also `\` on Windows); `*` matches within one name;
  `**` as a whole segment matches any number of folders; `?` matches one
  character; `[abc]`, `[a-z]`, and `[!abc]` match one character of, or not of,
  a set; `{a,b}` is literal.
- Patterns apply in order; a leading `!` excludes; the last pattern that
  matches a file decides.
- Names from the first wildcard on are compared ignoring case on every
  operating system; the folder part before the first wildcard (the literal
  base) is opened as a path, so its case follows the operating system.

### Key Methods

**GlobFileCollector.Collect** (public static): Collects the files that an
ordered pattern list selects.

- *Parameters*:
  - `IEnumerable<string> patterns` — ordered glob patterns; entries prefixed
    with `!` exclude; leading and trailing white space is ignored.
  - `IEnumerable<string> languageExtensions` — file extensions including the
    leading dot (e.g. `.vhd`, `.h`), compared ignoring case.
  - `string workingDirectory` — fully qualified folder that relative patterns
    are resolved against.
  - `IContext context` — receives the warnings of the walk.
- *Returns*: `IReadOnlyList<string>` — the fully qualified selected files, each
  once (also by file identity: a file reached through a link and its real
  folder, or through two hard links, is returned under the name that sorts
  first), every existing name in its on-disk case, sorted by ordinal comparison
  of their forward-slash form.
- *Preconditions*: no argument and no pattern is null.
- *Algorithm*:
  1. Clean the patterns (`CleanPatterns`): trim, split off `!`, skip empty
     patterns and a lone `!`, and drop an absolute wildcard-free pattern whose
     extension is not a language extension (it cannot name a source file),
     unless it names an existing folder (kept so that step 7 refuses it).
  2. Return an empty list when nothing is left, without touching the file system.
  3. Validate the cleaned patterns as written with `PatternList.Of`, so an
     invalid pattern is reported with the text the user wrote.
  4. Expand each include pattern whose last segment is a bare `*` or `**`
     into one pattern per language extension (`ExpandForLanguage`:
     `src/*` → `src/*.h`, …; `include/**` → `include/**/*.h`, …);
     exclusions and other patterns are matched as written.
  5. Create a trusted scope at `workingDirectory` (`Scope.Trusted`) and walk
     once with `Scope.Glob` and `WalkOptions`.
  6. Report the diagnostics (`ReportDiagnostics`).
  7. Throw `FileNotFoundException` when `GlobResult.MissingLiterals` is not
     empty or an include pattern without wildcards names an existing folder
     (`ThrowIfLiteralsNameNoFile`), naming each such pattern once, as written,
     with its full path (`ToFullPath`), the missing files first, and for a
     folder the pattern that selects its files (`rtl` → `rtl/**`); the
     exception's `FileName` is the full path of the first. A file named
     without wildcards is never optional: a misspelling would otherwise leave
     the file out of the documentation silently, and a later step would delete
     its pages as stale. A folder named without wildcards selects no file (the
     walk matches files only, and FileScope does not list an existing path as
     missing), so it is found from the cleaned patterns and refused the same
     way. Only include patterns are checked, so an exclusion of a missing file
     or of a folder is not reported.
  8. Order the matches (`OrderFiles`).

**GlobFileCollector.CollectBelow** (public static): Collects every file with a
language extension below each given folder.

- *Parameters*: `IEnumerable<string> folders` (fully qualified),
  `IEnumerable<string> languageExtensions`, `IContext context`.
- *Returns*: as `Collect`.
- *Algorithm*: one pattern `**/*<ext>` per extension; each folder is the base
  of its own trusted scope and walk, so its name is never read as a pattern
  (a folder named `inc[1]` works) and a folder that is itself a link is
  entered; the diagnostics of each walk are reported, through one set of
  written messages shared by all walks so folders that overlap do not repeat a
  link warning (other FileScope diagnostics name a path relative to the walk's
  folder, so overlapping folders can report one such problem once per walk),
  and the matches of all walks are ordered together, keeping one name per file
  (two folders that are one folder through a link give each file once).

**GlobFileCollector.GetPatternFolders** (public static): Returns the existing
folders that the include patterns kept by `Collect` name before their first
wildcard.

- *Parameters*: `IEnumerable<string> patterns`,
  `IEnumerable<string> languageExtensions`, `string workingDirectory`.
- *Returns*: fully qualified folders in pattern order, each once (ordinal).
- *Algorithm*: for every include pattern that `CleanPatterns` keeps with the
  same `languageExtensions` as `Collect` (an absolute wildcard-free pattern of
  another language, which `Collect` ignores, names no folder), skip a
  wildcard-free pattern whose path is not an existing file (a folder such as
  `rtl` or `../outside`, or a missing file, which `Collect` refuses), take
  `GlobPattern.Parse(body).LiteralBase` (`src` for `src/**/*.vhd`, the file's
  folder for a wildcard-free pattern, empty for `**/*.vhd`), resolve it against
  `workingDirectory` unless rooted (`ResolvePath`), and keep it when the folder
  exists.
- *Purpose*: VhdlGenerator reads the selected sources only inside these folders,
  so a pattern that selects no file cannot widen what may be read.

**GlobFileCollector.ReportDiagnostics** (private static): Writes one
`Warning:` line through `IContext.WriteLine` per distinct diagnostic of a call
of `Collect` or `CollectBelow` (the caller passes the set of messages already
written, shared across the walks of `CollectBelow`). A link
not entered (`LinkNotEntered`) gets a message of its own naming the full path
of the link in its on-disk case (`ToFullPath` applies `PathHelpers.NormalizeCase`,
because FileScope spells the folder part as the pattern wrote it) and how to
include its files (name the folder itself before the
first wildcard, or as an include folder); a folder reached twice, a folder that
cannot be read, an entry refused, and a depth limit use FileScope's message.
`NoMatch` is not reported, because optional folders are common in shared
configurations; `MissingLiteral` is not a warning because `Collect` throws for
it.

**GlobFileCollector.ThrowIfLiteralsNameNoFile** (private static): Throws the
`FileNotFoundException` of step 7 of `Collect`, with the message
`File not found: 'PATTERN' (FULL PATH). A pattern without wildcards must name
an existing file.` (`Files not found:` and a comma-separated list when more
than one pattern names no file); a folder is described as
`'PATTERN' (FULL PATH is a folder; use 'PATTERN/**' to select its files)`
(`DescribeLiteral`). When the pattern is already its full path (an absolute
pattern), the path is not repeated: `'PATTERN'` for a missing file and
`'PATTERN' (a folder; use 'PATTERN/**' to select its files)` for a folder.

**GlobFileCollector.OrderFiles** (private static): Normalizes each match with
`PathHelpers.NormalizeCase` (one directory-entry cache per call), removes
duplicates with `PathHelpers.Comparer`, sorts by the ordinal order of the
forward-slash form, and keeps one name per file (`RemoveOtherNamesOfSameFile`).
FileScope returns the literal base of a match as the pattern spelled it, so the
normalization keeps two spellings of one folder from yielding two strings for
one file; sorting the forward-slash form gives the same order on every
operating system.

**GlobFileCollector.RemoveOtherNamesOfSameFile** (private static): Keeps the
first path of each key in the sorted order (`DistinctBy`). The key
(`GetIdentityKey`) is the file identity from `FileId.TryGet`; a path whose identity cannot be read (the
file vanished or cannot be opened), or whose identity has no file index
(`Index == 0`, reported by some file systems), is its own key, so it is always
kept (the paths are already distinct). So the first name of a file in result
order is kept, whatever the order of the patterns, and an unknown identity
never merges two files.
FileScope's walk enters each folder once within one `Glob` (a folder reached
again is a `CycleSkipped` diagnostic), but files reached by separate patterns
(a wildcard-free pattern through a link and a wildcard pattern through the
real folder), by separate walks (`CollectBelow`, one per folder), or through
hard links are all matches; names cannot tell these apart, the identity
(volume and file index on Windows, device and inode on Linux and macOS, read
after links) can. A duplicate header without an include guard would fail
clang with a redefinition error, and a duplicate VHDL file would document its
entities twice. The cost is one handle opened and closed per selected file,
small next to parsing it.

**GlobFileCollector.ExpandForLanguage**, **GetLastSegment**, **ToFullPath**,
**ResolvePath**, **ToForwardSlashes**, **GetIdentityKey** (private static): helpers for the steps
above; the last segment is split on `/` and, on Windows, `\`.

### Error Handling

- `ArgumentNullException` when an argument or a pattern is null.
- `ArgumentException` (FileScope's `PathException`) when a pattern cannot be
  parsed (`**` inside a name, an unclosed `[`, a drive-relative `C:foo.h`, a
  root-relative `\foo.h`, `..` after a wildcard); the message names the
  pattern. It propagates to the generator and from there to the tool, which
  prints it as an `Error:` line. A working directory or folder that is not
  fully qualified is reported the same way.
- `FileNotFoundException` from `Collect` when an include pattern without
  wildcards names a file that does not exist (also when its folder is
  missing) or names a folder; it propagates to the generator before any file
  is read, and from there to the tool, which prints it as an `Error:` line and
  exits 1 without writing pages.
- A pattern with a wildcard whose folder is missing selects nothing without a
  message.
- Links not entered, unreadable folders, and refused entries are warnings; the
  walk continues and never throws for them.
- I/O errors while normalizing the case of a match are handled by
  `PathHelpers.NormalizeCase`, which keeps the spelling it was given.

### Dependencies

- **FileScope** (Shared Package) — `Scope.Trusted`, `Scope.Glob`, `GlobOptions`,
  `PatternList`, `GlobPattern`, the glob diagnostics, `GlobResult.MissingLiterals`,
  and `FileId.TryGet`; see *FileScope*.
- **PathHelpers** — on-disk case of the matches and the ordinal comparer.
- **IContext** — output channel of the warnings.

### Callers

- **CppGenerator** — calls `GlobFileCollector.CollectBelow` with C++ header
  extensions (`.h`, `.hpp`, `.hxx`, `.h++`) and the include folders when no
  `ApiHeaderPatterns` are given, and `GlobFileCollector.Collect` with the
  configured `ApiHeaderPatterns` otherwise, to determine which headers are
  passed to clang and documented.
- **VhdlGenerator** — calls `GlobFileCollector.Collect` with VHDL extensions
  (`.vhd`, `.vhdl`) and the configured `Sources` patterns to discover which
  VHDL files are parsed, and `GlobFileCollector.GetPatternFolders` with the
  same extensions to find the folders it may read them from.
