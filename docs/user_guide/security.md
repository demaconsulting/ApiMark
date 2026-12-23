# Security and Privacy

This section describes what ApiMark does and does not do on a machine, for assessors who evaluate it as
off-the-shelf software. The statements apply to the `apimark` tool and to the `DemaConsulting.ApiMark.MSBuild`
package, which runs the same tool as part of a build.

## Telemetry

ApiMark collects no telemetry and sends no usage data. The tool has no analytics, crash reporting, or update check.

## Network Access

ApiMark makes no network connections. Its source code contains no HTTP client, socket, or other network API, and it
downloads nothing at run time. Values that look like URLs are only text: the base URL of an `--external-link` is
written into the generated links and is never fetched. (Installing the tool or the package with `dotnet tool install` or
NuGet restore uses the network, but that is done by `dotnet`, not by ApiMark.)

## What ApiMark Executes

ApiMark starts a process in only these cases, always with an argument list (never through a shell):

- **`clang`** (`apimark cpp`, and `apimark --validate` when clang is found): parses the C++ headers you name, or the
  built-in C++ self-test headers. The executable is resolved from `--clang-path`, `APIMARK_CLANG_PATH`, `PATH`,
  `xcrun`, or the Visual Studio and LLVM install locations (see *C++ Documentation*).
- **`xcrun -find clang`** (`apimark cpp` and `apimark --validate` on macOS, during clang discovery): checks that the
  Xcode command-line tools provide a clang.
- **`vswhere.exe`** (`apimark cpp` and `apimark --validate` on Windows, during clang discovery): finds a Visual Studio
  installation that includes LLVM clang.
- **`dotnet`** (MSBuild package only): runs the bundled `ApiMark.Tool.dll` as a child process of the build (see
  *Installation*).

No process is started for `apimark dotnet` or `apimark vhdl`, or for the built-in `help`, `--version`, and `--help`
commands. `apimark --validate` runs its self-tests in the tool process and starts the clang processes above only for the
two C++ self-tests, which are skipped when clang cannot be found. The clang invocation is
`clang -Xclang -ast-dump=json -fsyntax-only -x c++ -std=<standard>`, followed by `-I` and
`-isystem` include paths, `-D` definitions from `--defines`, any `--clang-arg` values, and the header files.
`-fsyntax-only` parses and type-checks the headers and prints their syntax tree; it does not generate, link, or run any
code. Clang still reads every file that your headers `#include` and evaluates templates and `constexpr` code at compile
time, exactly as it would when compiling them. `--clang-arg` values (and the `ApiMarkClangArgs` MSBuild property) are
passed to clang verbatim, in order, after the tool's own arguments, so they can change what clang reads, which target it
parses for, and what it loads (for example a compiler plugin library or a `@file` of more arguments). Treat them with
the same trust as the build itself, and do not take them from an untrusted source. The tool passes no other
user-supplied compiler arguments to clang.

ApiMark reads the input files you name and writes the generated Markdown (and the optional `--log` and `--results`
files) to the paths you name. When it expands the C++ `--includes` and `--api-headers` and the VHDL `--source` patterns,
it does not enter a symbolic link or junction to a folder that it finds while searching (it names each in a warning), so
a link cannot add files from elsewhere or make the search loop; a folder you name yourself is used even when it is a
link. It reads a VHDL source only when its real location, with links resolved, is inside, at any depth, the folder of a
selected source file that is not itself a link, deciding on the file it opened, so no `--source` pattern (excluded,
ignored, or naming a folder) can widen what is read; a source that is a link to a file elsewhere is reported as an error
and not read, so a link committed to a source tree cannot make ApiMark read, and echo into its error messages, a file
outside the folders of the files you selected. C++ headers are read by clang, which follows `#include` wherever it
leads. In the output folder it also writes its page list, the list of the pages it wrote: `.apimark-manifest`, or
`.apimark-manifest-<key>` with `--manifest-key` (each MSBuild `ApiMarkOutput` item passes a key derived from its name).
A key is 1 to 64 ASCII letters, digits, `-` or `_`, starting with a letter or digit, so a page list name can never leave
the output folder; any other key is rejected. Every page and page list is written through the DemaConsulting.FileScope
package to a temporary file next to it (`.fs-<12 hex>.tmp`) and then replaces it in one step, so a reader never sees a
partly written file; the temporary file is removed on every failure except a killed process, is never packed, and a
later run that deletes stale pages removes one that a killed run left behind once it is 10 minutes old. Pages are not
flushed to storage one by one, so a power loss can lose pages of the last run, never leave a half-written one; the page
list is flushed. A page is written one name at a time from the output folder, refusing any symbolic link or junction
inside the output folder, so such a link makes that page fail with an error that names the link instead of redirecting
it. A symbolic link, junction, or hard link at the path of a page is replaced as a name, never written through. The
`--log` and `--results` files are ordinary files at the paths you name and are written like any other tool's output. A
symbolic link or junction at the path of a page list is never read, written through, or replaced: ApiMark leaves it in
place, warns, and deletes no page. The only files ApiMark ever deletes in the output folder are `.md` pages that its own
list, written by an earlier run with the same key, names and the current run did not write again, and whose content
still matches the hash recorded in the list when ApiMark wrote them (a page edited or re-created since, or replaced by a
link, is kept with a warning), then the folders that this leaves empty, never the output folder itself, each only while
it is a real folder (not a link) with no entries, and the old temporary files of killed writes described above. It reads
the other page lists in the root of the output folder, never writes or deletes them, and never deletes a page that one
of them names; when one cannot be read, it deletes no page. It replaces its list before it deletes any page, and deletes
nothing when the list cannot be written. Before deleting, it checks every entry of its list: an entry that is not a
relative `.md` path inside the output folder is ignored with a warning. Every read, check, and deletion of a page list
or stale page walks the path one name at a time from the output folder and decides on the opened handles, refusing any
symbolic link or junction inside the output folder, so an edited list or a link swapped in during the run cannot make
ApiMark read or delete files outside the output folder or files that are not pages. The content check and the deletion
of a stale page are one operation on the same opened file, so a file put at the page's name during the check is never
deleted unchecked: on Windows nobody can replace the page while it is checked, and on Linux and macOS a page replaced or
changed during the check is kept, with a warning, for a later run to check again. The pages the current run wrote are
read back for the content hash in the page list following links, so a link swapped in after a page was written can only
change the recorded hash, never what is deleted. On network shares, container overlay file systems, and other file
systems that are not known to be local, the handle-based checks fall back to the file names, which can race with a
concurrent change: there a file swapped in between the content check and the deletion of a stale page could be deleted,
and so could an emptied folder that changes between its check and its removal. ApiMark accepts this so that cleanup
still works in containers and on network shares, and when a run deleted a page or folder that way it says so in one
`Note:` line that names the output folder. The output folder itself is the one you chose and is used as it is, even when
it is a link. `apimark --validate` runs its self-tests in temporary folders that it deletes afterward without following
links; when the environment variable `DEMA_KEEP_TEMP` is set to `1`, these folders are kept for inspection. For
`apimark cpp` it writes the files it creates for clang (a combined header that `#include`s the selected headers, which
is the file clang is given, a header of doc comments when macros need one, and clang's output) into a new folder of its
own in the system temp folder, readable only by you on Linux and macOS, and deletes that folder with everything in it
when parsing ends, also after a failure, without following links (`DEMA_KEEP_TEMP=1` keeps the folder and its headers;
clang's output is always deleted). When the MSBuild package passes a long reference-path list, it also writes a
short-lived response file to the system temp folder and deletes it afterward. It reads the `PATH`, `DOTNET_HOST_PATH`,
`APIMARK_CLANG_PATH`, `APIMARK_CLANG_TIMEOUT_MS`, and `DEMA_KEEP_TEMP` environment variables, and it does not modify the
environment.

## Inputs Are Parsed, Not Executed

ApiMark never runs code from its inputs:

- A .NET assembly is read as metadata with Mono.Cecil; it is not loaded into the process, so none of its code,
  static constructors, or module initializers run.
- VHDL source is parsed in-process by a generated ANTLR4 parser; it is never simulated or synthesized.
- C++ headers are parsed (not compiled to object code, linked, or run) by the clang process described above.

Treat C++ headers and include paths from an untrusted source as untrusted input. Clang reads every file that the
headers include and can consume substantial CPU time and memory on hostile or
very large input (the `--clang-timeout-ms` limit bounds the run time), and, like any compiler, it can contain
vulnerabilities that malformed input might trigger. ApiMark does not sandbox clang. For untrusted C++ sources, run
ApiMark in a disposable, isolated environment such as a container or a CI job without secrets.

## Build Provenance

Each NuGet package contains a Software Bill of Materials in two formats, CycloneDX 1.6
(`_manifest/cyclonedx_1.6/manifest.cdx.json`) and SPDX 2.3 (`_manifest/spdx_2.3/manifest.spdx.json`), and a
`THIRD-PARTY-NOTICES.md` file with the licenses of the third-party components it includes. The SBOM lists every
bundled third-party package with its exact version, and leaves out the tools that only build the package; the
notices file names the components but carries no versions.
Pin the version you have assessed as described in *Pinning the Tool Version*.
