# Installation

## Prerequisites

### .NET

The ApiMark CLI tool and MSBuild package require the .NET SDK (version 10.0 or later). Projects being documented can
still target earlier frameworks.

The tool targets `net10.0` and `net11.0` with `RollForward` set to `LatestMajor`, so it runs on the .NET 10 runtime or
any later runtime. Installing the CLI with `dotnet tool install` needs the SDK; running an installed tool needs only a
.NET 10 or later runtime.

### How the MSBuild Package Finds .NET

The MSBuild task itself is a `netstandard2.0` assembly that runs inside the MSBuild host, but it does not run the
documentation generator in-process. It starts the bundled `ApiMark.Tool.dll` (packed under `tools/net10.0/`) as a child
process, `dotnet <path-to-ApiMark.Tool.dll> <arguments>`, and it locates the `dotnet` executable like this:

1. The `DOTNET_HOST_PATH` environment variable, when it is set and names a file that exists. The .NET SDK sets this
   variable for every build it runs, so `dotnet build` and `dotnet msbuild` normally use the same `dotnet` that runs the
   build.
2. Otherwise, the first `dotnet` (`dotnet.exe` on Windows) found in the directories of the `PATH` environment variable.

The task fails the build with an error if neither is found, or if the bundled `ApiMark.Tool.dll` is missing. It does not
download or install a .NET runtime and does not search any other location (such as `DOTNET_ROOT` or the default install
folders). The `dotnet` it finds must have a .NET 10 or later runtime available, because the bundled tool is a `net10.0`
application with `RollForward` set to `LatestMajor`; if it does not, the child process fails and the build reports
`ApiMark.Tool exited with code <n>`. When building from Visual Studio (which does not set `DOTNET_HOST_PATH`), make sure
`dotnet` is on `PATH`.

### C++ (clang)

C++ documentation generation additionally requires `clang` to be installed. See the
*C++ Documentation* section for platform-specific installation instructions and clang
executable discovery details.

ApiMark does not enforce a minimum clang version: it does not check the version and relies only on the
`-Xclang -ast-dump=json` output of clang. The version tested in continuous integration on Windows is
LLVM 22.1.8 (required there because the Visual Studio C++ standard library headers of MSVC 14.52 reject older
clang versions); on Linux and macOS the tests use the clang that the runner image provides, which is not pinned. The
parser reads base-class information from the top-level `bases` array that clang 18 and later emit, and keeps a fallback
for older versions that is not pinned by a CI job. Use a recent clang (the tested version or later) so that the system
headers of your toolchain parse.

### VHDL

VHDL documentation generation has no additional prerequisites — parsing is done
in-process by ApiMark's built-in VHDL parser.

### Supported Platforms and Hardware

ApiMark is managed .NET code with no native components of its own. It is built and tested in continuous integration on
Windows, Linux (Ubuntu), and macOS (the `windows-latest`, `ubuntu-latest`, and `macos-latest` runner images). Other
operating systems and CPU architectures that run .NET 10 should work but are not tested. There are no special hardware
requirements (no GPU, no network device, no particular CPU features). Memory use grows with the size of the input: the
complete clang JSON syntax tree of the C++ headers, or the assembly metadata of a .NET assembly, is held in memory while
the documentation is generated.

## CLI Tool

Install the ApiMark CLI as a global .NET tool:

```bash
dotnet tool install --global DemaConsulting.ApiMark.Tool
```

Verify the installation:

```bash
apimark --version
```

## MSBuild Package

Add the `DemaConsulting.ApiMark.MSBuild` NuGet package to any supported project to
automatically generate API documentation after every build:

```xml
<ItemGroup>
  <PackageReference Include="DemaConsulting.ApiMark.MSBuild" Version="x.y.z" />
</ItemGroup>
```

See the *.NET Documentation* section for C#-specific setup steps and the
*C++ Documentation* section for C++-specific setup steps.

## Pinning the Tool Version

For reproducible builds, install the CLI as a local tool pinned to an exact version instead of a global tool. Create a
tool manifest in the repository root and install the tool into it:

```bash
dotnet new tool-manifest
dotnet tool install DemaConsulting.ApiMark.Tool --version x.y.z
```

Replace `x.y.z` with the exact version to use. Then run the tool with `dotnet tool run apimark` (or `dotnet apimark`),
and restore it on another machine or in CI with `dotnet tool restore`. Keep `"rollForward": false` (the default that
`dotnet tool install` writes) for the tool in `.config/dotnet-tools.json`, so that `dotnet` applies no additional
roll-forward override to it; the `version` entry is the exact version that is restored. Note that ApiMark itself is
built with `RollForward` `LatestMajor`, so it may still run on a newer installed runtime than the one it targets.

```json
{
  "version": 1,
  "isRoot": true,
  "tools": {
    "demaconsulting.apimark.tool": {
      "version": "x.y.z",
      "commands": ["apimark"],
      "rollForward": false
    }
  }
}
```

The MSBuild package is pinned by the exact `Version` of its `PackageReference`; it bundles its own copy of the tool.
