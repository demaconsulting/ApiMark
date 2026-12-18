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
`clang -Xclang -ast-dump=json -fparse-all-comments -fsyntax-only -x c++ -std=<standard>`, followed by `-I` and
`-isystem` include paths, `-D` definitions from `--defines`, any `--clang-arg` values, and the header files.
`-fsyntax-only` parses and type-checks the headers and prints their syntax tree; it does not generate, link, or run any
code. Clang still reads every file that your headers `#include` and evaluates templates and `constexpr` code at compile
time, exactly as it would when compiling them. `--clang-arg` values (and the `ApiMarkClangArgs` MSBuild property) are
passed to clang verbatim, in order, after the tool's own arguments, so they can change what clang reads, which target it
parses for, and what it loads (for example a compiler plugin library or a `@file` of more arguments). Treat them with
the same trust as the build itself, and do not take them from an untrusted source. The tool passes no other
user-supplied compiler arguments to clang.

ApiMark reads the input files you name and writes the generated Markdown (and the optional `--log` and `--results`
files) to the paths you name. In the output folder it also writes its page list, the list of the pages it wrote:
`.apimark-manifest`, or `.apimark-manifest-<key>` with `--manifest-key` (each MSBuild `ApiMarkOutput` item passes a
key derived from its name). A key is 1 to 64 ASCII letters, digits, `-` or `_`, starting with a letter or digit, so a
page list name can never leave the output folder; any other key is rejected. ApiMark writes the list to a temporary
file `<list name>.<hex>.tmp` (`<hex>` is 32 lower-case hex digits) in the root of the output folder first, which then
replaces the list. The only files it ever deletes there are `.md` pages that its own list, written by an earlier run
with the same key, names and the current run did not write again, and whose content still matches the hash recorded
in the list when ApiMark wrote them (a page edited or re-created since is kept with a warning), plus folders that
this leaves empty, and temporary
page lists of any key with exactly that name pattern that an interrupted run left in the root of the output folder more
than ten minutes earlier. It reads the other page lists in the root of the output folder, never writes or deletes them,
and never deletes a page that one of them names; when one cannot be read, it deletes no page. It replaces its list
before it deletes any page, and deletes nothing when the list cannot be written. Before deleting, it checks
every entry of its list: an entry that
is not a relative `.md` path inside the output folder is ignored with a warning, and nothing is deleted through a
symbolic link or junction inside the output folder, so an edited list cannot make ApiMark delete files outside the
output folder or files that are not pages. The output folder itself is the one you chose and is used as it is, even
when it is a link. It also writes two kinds of short-lived temporary files to the system temp folder and
deletes them afterward: for `apimark cpp`, a combined header that `#include`s the selected headers, which is the file
clang is given; and, when the MSBuild package passes a long reference-path list, a response file. It reads the `PATH`,
`DOTNET_HOST_PATH`, `APIMARK_CLANG_PATH`, and `APIMARK_CLANG_TIMEOUT_MS` environment variables, and it does not modify
the environment.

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

Each NuGet package contains a Software Bill of Materials in SPDX 2.2 format (`_manifest/spdx_2.2/manifest.spdx.json`),
and a `THIRD-PARTY-NOTICES.md` file with the licenses of the third-party components it includes. The SBOM lists every
bundled third-party package with its exact version; the notices file names the components but carries no versions.
Pin the version you have assessed as described in *Pinning the Tool Version*.
