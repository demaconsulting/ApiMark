# Frequently Asked Questions

## C# and .NET

### My .NET API documentation is empty or missing

Ensure XML documentation generation is enabled in your `.csproj`:

```xml
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

Without this, the compiler does not emit the XML doc file and ApiMark has no
documentation to read. The assembly is still documented structurally (types,
signatures) but all doc-comment content will be absent.

### How do I include the generated docs in my NuGet package?

Set `ApiMarkPackDocs` to `true`:

```xml
<PropertyGroup>
  <ApiMarkPackDocs>true</ApiMarkPackDocs>
</PropertyGroup>
```

The `api/` folder is included in the `.nupkg` at `api/`. This works with both
`dotnet pack` and `dotnet pack --no-build` provided the docs already exist on disk.

### How do I disable ApiMark for test projects or internal assemblies?

```xml
<PropertyGroup>
  <DisableApiMark>true</DisableApiMark>
</PropertyGroup>
```

Set this in any project where documentation generation is not wanted — test
projects, benchmark projects, or internal tooling.

### Internal and protected members are showing up in my output

For C# projects the default visibility is `PublicAndProtected`, so protected members are documented. If you only want
public members, or if internal members are appearing, set it explicitly in the affected project (also check whether
`ApiMarkVisibility` is set upstream, e.g. in a `Directory.Build.props`). C++ and VHDL still default to `Public`:

```xml
<PropertyGroup>
  <ApiMarkVisibility>Public</ApiMarkVisibility>
</PropertyGroup>
```

---

## C++

### My C++ output is empty or clang cannot be found

ApiMark locates clang using this priority order:

1. `--clang-path` CLI option or `ApiMarkClangPath` MSBuild property
2. `APIMARK_CLANG_PATH` environment variable
3. `clang` on the system `PATH`
4. `xcrun clang` (macOS)
5. vswhere / `C:\Program Files\LLVM\bin\clang.exe` (Windows)

If none of these resolve, set `APIMARK_CLANG_PATH` in your CI environment or shell
profile, or pass `--clang-path` explicitly.

### Clang takes a long time or appears to hang

The clang subprocess invocation is bounded by a timeout (default `120000`ms / 2 minutes), after
which the process (and its tree) is killed and a diagnostic `InvalidOperationException` is
raised rather than hanging the build indefinitely. Large C++ projects with a slow clang
invocation can raise this timeout via:

1. `--clang-timeout-ms <ms>` CLI option or `ApiMarkClangTimeoutMs` MSBuild property
2. `APIMARK_CLANG_TIMEOUT_MS` environment variable
3. Built-in default of `120000`ms

If clang still never exits even after raising the timeout, the underlying cause is usually an
interactive prompt (e.g. a first-run Xcode license prompt blocked on stdin) or a starved CI
runner; check the diagnostic error message, which includes the OS, PID, elapsed time, and any
partial stdout/stderr clang had already produced.

### My headers target an embedded processor and clang reports undeclared builtins

Headers written for another target, such as an ARM microcontroller, use builtins (for example
`__builtin_arm_dsb`) that clang only knows when it parses for that target. Pass the target with
`--clang-arg --target=arm-none-eabi` on the command line, or set
`<ApiMarkClangArgs>--target=arm-none-eabi</ApiMarkClangArgs>` in MSBuild. Headers that include
standard headers may also need the target's `--sysroot` or `-isystem` paths, passed the same way.

### No headers are being documented

When `--api-headers` is not specified, ApiMark documents all headers with
recognized extensions (`.h`, `.hpp`, `.hxx`, `.h++`) under the `--includes`
directories. If output is empty, confirm that `--includes` points to the directory
that actually contains the headers and that the headers use a recognized extension.
A symbolic link or junction to a folder below an `--includes` directory is not
searched (a warning names it); give that folder as an `--includes` directory of its
own, or name it in an `--api-headers` pattern, to document its headers.

### How do I exclude third-party or generated headers from my docs?

Use `--api-headers` with gitignore-style exclusion patterns:

```text
apimark cpp \
  --includes include/ \
  --api-headers "include/**" \
  --api-headers "!include/third_party/**"
```

The last pattern that matches a header decides whether it is documented, so the
headers under `include/third_party/` are left out (see *Glob Patterns*).

### My project has complex include paths or multiple build targets

For projects with unusual include structures, generated headers, or multiple build
configurations, the MSBuild auto-detection of `AdditionalIncludeDirectories` may
not produce the right set of paths. In these cases, run `apimark cpp` as a
dedicated documentation step rather than relying on the MSBuild plugin:

```bash
apimark cpp \
  --includes src/mylib/include \
  --includes build/generated/include \
  --api-headers "mylib/**" \
  --output docs/api
```

For multi-target projects (e.g. a library that ships as both a static and shared
build), run the documentation step once against the canonical include tree and
share the output across all packages rather than regenerating per target. In CI
this is typically a separate job that runs before packaging.

---

## MSBuild and CI

### How do I run ApiMark in CI without rebuilding?

Use the CLI tool directly in a separate CI step:

```bash
# C#
apimark dotnet --assembly bin/Release/net10.0/MyLib.dll --xml-doc bin/Release/net10.0/MyLib.xml --output docs/api

# C++
apimark cpp --includes include/ --output docs/api
```

This avoids triggering a full build and gives precise control over inputs and
outputs, which is useful when documentation is published independently of the
build artifact.

### How do I run self-validation in CI?

```bash
apimark --validate --results results/apimark.trx
```

The `--results` flag writes a `.trx` or `.xml` results file compatible with most
CI test reporters. The suite runs the `dotnet`, `cpp`, and `vhdl` commands end to
end on small sample sources — single-file and gradual-disclosure output plus the
`--enforce-docs` gate — and checks the exact output, in addition to basic
version/help checks; the C++ tests are skipped (not failed) when clang is
unavailable, so they do not affect the exit code. The exit code is non-zero if
any validation test fails. See *Self-Validation* in the command-line reference
for what each test proves.

### ApiMark is slowing down my build

Set `DisableApiMark=true` on projects where documentation is not needed (test
projects, benchmarks). For C++ projects with many headers, use `--api-headers`
patterns to limit which files are parsed by clang — undocumented headers still
contribute to compilation but are not analyzed for documentation.

---

## VHDL

### How do I specify which .vhd files to document?

Use `--source` with a glob pattern:

```bash
apimark vhdl --source "src/**/*.vhd" --output docs/api
```

Multiple `--source` patterns are evaluated in order using gitignore-style
last-match-wins semantics. A pattern prefixed with `!` excludes matching files.

### How do I exclude testbenches or simulation-only files?

Use an exclusion pattern after the inclusion pattern:

```bash
apimark vhdl \
  --source "src/**/*.vhd" \
  --source "!src/tb/**/*.vhd" \
  --output docs/api
```

Files matching the exclusion pattern (`!src/tb/**/*.vhd`) are removed from
the set even if they matched an earlier inclusion pattern.

### What VHDL constructs are documented?

ApiMark documents the following VHDL constructs when they carry `--!` doc comments:

- **Entities** — entity name, generic parameters, port declarations
- **Architectures** — architecture name and doc comment (listed inline on the entity page)
- **Packages** — package name, generics, types (with record fields), constants, documented signals,
  shared variables, aliases, and attributes, components (with their generics and ports), and subprograms
- **Package instantiations** — listed as packages, with the instantiated package and generic map

`--!` doc comments are single-line comments prefixed with `--!` placed
immediately before the construct they describe.

### Does VHDL support require any additional tools?

No. VHDL parsing is done in-process by ApiMark's built-in VHDL parser —
no external tools or runtimes are required beyond the .NET SDK.
