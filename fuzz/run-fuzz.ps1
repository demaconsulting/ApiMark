#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds, instruments, and runs the ApiMark fuzz harness (SharpFuzz + libFuzzer), or replays the corpora.

.DESCRIPTION
    Run 'pwsh ./fuzz/run-fuzz.ps1 -Help' for the usage. The workflow, the targets, and the triage of a finding
    are described in fuzz/README.md. The script works from any directory.

    Fuzz mode steps: (1) restore the pinned 'sharpfuzz' tool; (2) publish the harness to fuzz/bin/plain (the
    libraries under test target net10.0 only, so the .NET 10 SDK is enough); (3) copy it to fuzz/bin/instrumented
    and instrument every library except the harness itself, SharpFuzz, dnlib and the System.* assemblies (the
    assembly with the libFuzzer loop must never be instrumented); (4) download the pinned libfuzzer-dotnet release
    into fuzz/.tools and verify its SHA-256; (5) run libFuzzer per target with a working corpus under
    fuzz/work/corpus/<target> that starts from the committed seeds in fuzz/corpus/<target>; (6) report every crash
    artifact with the command that replays it.
#>
[CmdletBinding()]
param(
    [string]$Target = 'All',
    [int]$Duration = 600,
    [ValidateSet('Fuzz', 'Replay', 'Build', 'List')]
    [string]$Mode = 'Fuzz',
    [int]$MaxLen = 0,
    [string]$WorkDir,
    [string]$LibFuzzerPath,
    [string[]]$Instrument,
    [switch]$NoBuild,
    [switch]$Help
)

$ErrorActionPreference = 'Stop'

# The libFuzzer driver release that is downloaded; the assets are verified against these SHA-256 hashes
$LibFuzzerTag = 'v2025.05.02.0904'
$LibFuzzerAssets = @{
    Linux   = @{ Name = 'libfuzzer-dotnet-ubuntu'; Sha256 = 'C2C2A90D94C409A4AF339A0D4F244E0442C5A5D249BE0F1252BA07871F285958' }
    Windows = @{ Name = 'libfuzzer-dotnet-windows.exe'; Sha256 = '17AF5B3F6FF4D2C57B44B9A35C13051B570EB66F0557D00015DF3832709050BF' }
}

# The libFuzzer limits: an input is a hang after 30 seconds (a 64 KiB input is handled in milliseconds, so only a real
# hang reaches it) and the .NET heap is capped so a runaway allocation is an exception (a crash artifact) instead of a
# stalled machine
$HangTimeoutSeconds = 30
$RssLimitMb = 4096
$HeapHardLimit = '0x100000000'

# The longest input per target, in bytes; every other target uses the default
$MaxLenDefault = 65536
$MaxLenByTarget = @{}

# The libraries under test: each must be among the instrumented assemblies, or the fuzzer runs without feedback
$ProductAssemblies = @('ApiMark.Core.dll', 'ApiMark.Cpp.dll', 'ApiMark.Vhdl.dll', 'Antlr4.Runtime.Standard.dll')

function Show-Usage {
    @'
run-fuzz.ps1 - build, instrument, and run the ApiMark fuzz harness (SharpFuzz + libFuzzer).

  -Target <name|All>    The fuzz target (default All). Names: clang-ast, clang-json, vhdl (-Mode List prints them).
  -Mode <mode>          Fuzz (default): fuzz with libFuzzer, then report crash artifacts.
                        Replay: run the committed seeds and any saved crashes once, with no fuzzer (any OS).
                        Build: only build and instrument the harness.   List: print the target names.
  -Duration <seconds>   Fuzzing time per target (default 600).
  -MaxLen <bytes>       Override the longest input per target (default 64 KiB).
  -WorkDir <folder>     Working corpora, crash artifacts, and logs (default fuzz/work).
  -LibFuzzerPath <exe>  Use this libfuzzer-dotnet instead of downloading the pinned release.
  -Instrument <dlls>    File names to instrument instead of every library (for example ApiMark.Cpp.dll).
  -NoBuild              Reuse the existing fuzz/bin/plain and fuzz/bin/instrumented.
  -Help                 Print this text and exit 0.

Fuzz mode runs on Linux (use WSL on Windows: copy the repository to the WSL file system, not under /mnt/c, which is
slow) and on Windows. Exit code 0: no crash; 1: a crash, hang, or out-of-memory artifact was saved or the run failed.
Examples:
  pwsh ./fuzz/run-fuzz.ps1 -Mode Replay -Target All
  pwsh ./fuzz/run-fuzz.ps1 -Target clang-json -Duration 60
  pwsh ./fuzz/run-fuzz.ps1 -Mode Build
See fuzz/README.md for the approach, the triage of a finding, and the manual commands.
'@ | Write-Host
}

if ($Help) {
    Show-Usage
    exit 0
}

$FuzzRoot = $PSScriptRoot
$RepoRoot = Split-Path $FuzzRoot -Parent
$Project = Join-Path $FuzzRoot 'ApiMark.Fuzz/ApiMark.Fuzz.csproj'
$AssemblyFile = 'ApiMark.Fuzz.dll'
$OutPlain = Join-Path $FuzzRoot 'bin/plain'
$OutInstrumented = Join-Path $FuzzRoot 'bin/instrumented'
$ToolsDir = Join-Path $FuzzRoot '.tools'
$CorpusDir = Join-Path $FuzzRoot 'corpus'
$DictDir = Join-Path $FuzzRoot 'dict'
if (-not $WorkDir) { $WorkDir = Join-Path $FuzzRoot 'work' }
$WorkDir = [System.IO.Path]::GetFullPath($WorkDir)

function Invoke-Checked {
    # Runs a native command and stops the script when it fails
    param([string]$What, [scriptblock]$Command)
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed with exit code $LASTEXITCODE" }
}

function Build-Harness {
    # Publishes the harness, and for fuzzing also an instrumented copy
    param([bool]$WithInstrumentation)

    Write-Host "Building the fuzz harness (net10.0)..."
    Remove-Item $OutPlain -Recurse -Force -ErrorAction SilentlyContinue
    Invoke-Checked 'dotnet publish' { dotnet publish $Project -c Release -o $OutPlain --nologo -v quiet }
    if (-not $WithInstrumentation) { return }

    Write-Host "Instrumenting the libraries under test..."
    Push-Location $RepoRoot
    try {
        Invoke-Checked 'dotnet tool restore' { dotnet tool restore | Out-Null }
        Remove-Item $OutInstrumented -Recurse -Force -ErrorAction SilentlyContinue
        Copy-Item $OutPlain $OutInstrumented -Recurse

        # Never instrument the entry assembly (it holds the libFuzzer loop: instrumenting it crashes the process at
        # start-up), SharpFuzz itself, dnlib, or the framework
        $excluded = @($AssemblyFile, 'dnlib.dll', 'SharpFuzz.CommandLine.dll', 'SharpFuzz.Common.dll', 'SharpFuzz.dll')
        $candidates = Get-ChildItem $OutInstrumented -File -Filter '*.dll' |
            Where-Object { $_.Name -notin $excluded -and $_.Name -notlike 'System.*' }
        if ($Instrument) { $candidates = $candidates | Where-Object { $_.Name -in $Instrument } }

        $names = $candidates | ForEach-Object { $_.Name }
        $missing = $ProductAssemblies | Where-Object { $_ -notin $names }
        if ($missing -and -not $Instrument) { throw "Not among the libraries to instrument: $($missing -join ', ')" }
        $results = $candidates | ForEach-Object {
            dotnet sharpfuzz $_.FullName *> $null
            [pscustomobject]@{ Name = $_.Name; Exit = $LASTEXITCODE }
        }
        $failed = $results | Where-Object { $_.Exit -ne 0 } | ForEach-Object { $_.Name }
        Write-Host "Instrumented $(@($results).Count - @($failed).Count) assemblies; not instrumentable (no code to cover): $($failed -join ', ')"
        $failedProduct = $ProductAssemblies | Where-Object { $_ -in $failed }
        if ($failedProduct) { throw "The libraries under test could not be instrumented: $($failedProduct -join ', ')" }
    }
    finally {
        Pop-Location
    }
}

function Get-TargetNames {
    # Asks the built harness for its target names
    $names = & dotnet (Join-Path $OutPlain $AssemblyFile) list
    if ($LASTEXITCODE -ne 0) { throw 'The harness could not list its targets' }
    return @($names)
}

function Get-LibFuzzer {
    # Returns the path of libfuzzer-dotnet: the given one, or the pinned release downloaded and verified
    if ($LibFuzzerPath) { return $LibFuzzerPath }

    $asset = if ($IsWindows) { $LibFuzzerAssets.Windows } elseif ($IsLinux) { $LibFuzzerAssets.Linux } else { throw 'Fuzz mode runs on Linux and Windows only; use -Mode Replay on this platform' }
    $path = Join-Path $ToolsDir $asset.Name
    $valid = (Test-Path $path) -and ((Get-FileHash $path -Algorithm SHA256).Hash -eq $asset.Sha256)
    if (-not $valid) {
        Write-Host "Downloading $($asset.Name) $LibFuzzerTag..."
        New-Item -ItemType Directory -Force $ToolsDir | Out-Null
        Invoke-WebRequest "https://github.com/Metalnem/libfuzzer-dotnet/releases/download/$LibFuzzerTag/$($asset.Name)" -OutFile $path
        $actual = (Get-FileHash $path -Algorithm SHA256).Hash
        if ($actual -ne $asset.Sha256) {
            Remove-Item $path -Force
            throw "The downloaded $($asset.Name) has SHA-256 $actual, expected $($asset.Sha256)"
        }
    }

    if ($IsLinux) { chmod +x $path }
    return $path
}

function Get-CrashArtifacts {
    # The files libFuzzer saves for a crash, a leak, an out-of-memory input, and a hang
    param([string]$Folder)
    if (-not (Test-Path $Folder)) { return @() }
    return @(Get-ChildItem $Folder -File | Where-Object { $_.Name -match '^(crash|leak|oom|timeout)-' })
}

function Invoke-WithoutKeptTemp {
    # Runs a script block with DEMA_KEEP_TEMP unset: the code under test keeps every scratch folder when it is set,
    # and one folder per input would fill the disk during a fuzz run. The variable is restored afterwards.
    param([scriptblock]$Block)
    $kept = $env:DEMA_KEEP_TEMP
    Remove-Item Env:DEMA_KEEP_TEMP -ErrorAction SilentlyContinue
    try {
        & $Block
    }
    finally {
        if ($null -ne $kept) { $env:DEMA_KEEP_TEMP = $kept }
    }
}

function Invoke-Replay {
    # Replays the committed seeds and any saved crashes of a target with the plain harness; returns the exit code
    param([string]$Name)
    $inputs = @((Join-Path $CorpusDir $Name))
    $crashes = Join-Path $WorkDir "crashes/$Name"
    if (Test-Path $crashes) { $inputs += $crashes }
    Invoke-WithoutKeptTemp { & dotnet (Join-Path $OutPlain $AssemblyFile) replay $Name @inputs | Out-Host }
    return $LASTEXITCODE
}

function Invoke-Fuzz {
    # Fuzzes one target with libFuzzer; returns an object with the exit code, the log path, and the crash artifacts
    param([string]$Name, [string]$LibFuzzer)

    $workCorpus = Join-Path $WorkDir "corpus/$Name"
    $crashes = Join-Path $WorkDir "crashes/$Name"
    $log = Join-Path $WorkDir "$Name.log"
    New-Item -ItemType Directory -Force $workCorpus, $crashes | Out-Null
    Copy-Item (Join-Path $CorpusDir $Name '*') $workCorpus -Force

    $length = if ($MaxLen -gt 0) { $MaxLen } elseif ($MaxLenByTarget.ContainsKey($Name)) { $MaxLenByTarget[$Name] } else { $MaxLenDefault }
    $arguments = @(
        "-max_total_time=$Duration", "-timeout=$HangTimeoutSeconds", "-rss_limit_mb=$RssLimitMb", "-max_len=$length",
        "-artifact_prefix=$crashes$([System.IO.Path]::DirectorySeparatorChar)")
    $dictionary = Join-Path $DictDir "$Name.dict"
    if (Test-Path $dictionary) { $arguments += "-dict=$dictionary" }
    $arguments += @('--target_path=dotnet', "--target_arg=$(Join-Path $OutInstrumented $AssemblyFile)", $workCorpus, (Join-Path $CorpusDir $Name))

    Write-Host "Fuzzing target '$Name' for $Duration s (max input $length bytes)..."
    $env:APIMARK_FUZZ_TARGET = $Name
    $env:DOTNET_GCHeapHardLimit = $HeapHardLimit
    try {
        Invoke-WithoutKeptTemp {
            & $LibFuzzer @arguments 2>&1 | Tee-Object -FilePath $log | ForEach-Object { if ($_ -match 'pulse|DONE|ERROR|crash|timeout|oom|Test unit written') { Write-Host $_ } }
        }
        $exit = $LASTEXITCODE
    }
    finally {
        Remove-Item Env:APIMARK_FUZZ_TARGET, Env:DOTNET_GCHeapHardLimit -ErrorAction SilentlyContinue
    }

    return [pscustomobject]@{ Name = $Name; Exit = $exit; Log = $log; Crashes = Get-CrashArtifacts $crashes }
}

function Write-Summary {
    # Writes the outcome of the fuzz runs to the console and, in GitHub Actions, to the step summary
    param($Results)
    $lines = @('| Target | Executions | Coverage | Crashes |', '| :--- | ---: | :--- | ---: |')
    foreach ($result in $Results) {
        $last = Get-Content $result.Log | Where-Object { $_ -match '^#\d+' } | Select-Object -Last 1
        $executions = if ($last -match '^#(\d+)') { $Matches[1] } else { 'n/a' }
        $coverage = if ($last -match '(cov: \d+ ft: \d+)') { $Matches[1] } else { 'n/a' }
        $lines += "| $($result.Name) | $executions | $coverage | $(@($result.Crashes).Count) |"
    }
    $lines | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) { $lines | Add-Content $env:GITHUB_STEP_SUMMARY }
}

# --- main ---

if ($Duration -lt 1) { Write-Host 'Error: -Duration must be at least 1 second.'; Show-Usage; exit 1 }
if ($MaxLen -lt 0) { Write-Host 'Error: -MaxLen must be 0 (the default per target) or a positive number of bytes.'; Show-Usage; exit 1 }
if ($IsLinux -and $FuzzRoot.StartsWith('/mnt/')) {
    Write-Warning 'The repository is on a Windows drive mounted into WSL; builds and fuzzing are very slow there. Copy it to the WSL file system.'
}

if (-not $NoBuild) { Build-Harness -WithInstrumentation ($Mode -in 'Fuzz', 'Build') }
if (-not (Test-Path (Join-Path $OutPlain $AssemblyFile))) { throw "The harness is not built: run without -NoBuild (expected $OutPlain)" }

$known = Get-TargetNames
if ($Mode -eq 'List') {
    $known | Write-Host
    exit 0
}

if ($Mode -eq 'Build') {
    Write-Host "Built: $OutPlain and $OutInstrumented"
    exit 0
}

$targets = if ($Target -eq 'All') { $known } else { @($Target) }
$unknown = $targets | Where-Object { $_ -notin $known }
if ($unknown) { Write-Host "Error: unknown target '$($unknown -join ', ')'. Known: $($known -join ', ')"; Show-Usage; exit 1 }

if ($Mode -eq 'Replay') {
    $codes = $targets | ForEach-Object { Invoke-Replay $_ }
    exit $(if ($codes | Where-Object { $_ -ne 0 }) { 1 } else { 0 })
}

$libFuzzer = Get-LibFuzzer
if (-not (Test-Path (Join-Path $OutInstrumented $AssemblyFile))) {
    throw "The instrumented harness is not built: run without -NoBuild (expected $OutInstrumented)"
}

New-Item -ItemType Directory -Force $WorkDir | Out-Null
$results = $targets | ForEach-Object { Invoke-Fuzz $_ $libFuzzer }
Write-Summary $results

$crashed = $results | Where-Object { @($_.Crashes).Count -gt 0 -or $_.Exit -ne 0 }
$crashed | ForEach-Object {
    Write-Host "Target '$($_.Name)' failed (libFuzzer exit code $($_.Exit)); log: $($_.Log)"
    $name = $_.Name
    $_.Crashes | ForEach-Object {
        Write-Host "  artifact: $($_.FullName)"
        Write-Host "  replay:   dotnet $(Join-Path $OutPlain $AssemblyFile) replay $name $($_.FullName)"
    }
}
exit $(if ($crashed) { 1 } else { 0 })
