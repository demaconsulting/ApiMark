---
title: Troubleshooting
summary: Fix the common error messages, and find out why a run printed nothing.
aliases:
  - errors
  - problems
  - faq
tags:
  - troubleshooting
order: 11
see-also:
  - command-line
  - cpp
  - vhdl
examples:
  - name: wrong-case
    kind: command
    language: shell
    description: Language names are lower case. Exits 1.
    content: '{{tool}} DotNet --output api'
    exit: 1
    expect: "Unrecognized language subcommand 'DotNet'"
  - name: flag-as-value
    kind: command
    language: shell
    description: An option is never taken as the value of the option before it. Exits 1.
    content: '{{tool}} vhdl --output --source'
    exit: 1
    expect: "--output requires a directory path argument but got another flag '--source'"
  - name: missing-assembly
    kind: command
    language: shell
    description: An assembly that does not exist. Exits 1.
    content: '{{tool}} dotnet --assembly Missing.dll --xml-doc Missing.xml --output api'
    exit: 1
    expect: 'Error: Assembly file not found.'
  - name: unknown-topic
    kind: command
    language: shell
    description: A help topic that does not exist. Exits 2.
    content: '{{tool}} help no-such-topic'
    exit: 2
    expect: 'no-such-topic'
---
Find the message you see, then apply the fix after it. Errors go to
standard error, and most of them start with `Error:`. They exit 1, or 2 for
a wrong `help` argument; --silent hides some of them (more in
[[command-line]]).

- `No language subcommand specified`: Name `dotnet`, `cpp`, or `vhdl`.
- `--output is required`: Every language needs --output. This is reported
  before an unknown language.
- `Unrecognized language subcommand`: The names are lower case (example:
  [[#wrong-case]]).
- `requires ... but got another flag`: The option before it has no value
  (example: [[#flag-as-value]]).
- `Unsupported argument`: Check the spelling. Only one language word is
  allowed, and `help` must come first.
- `Assembly file not found` or `XML documentation file not found`: Check
  the paths (example: [[#missing-assembly]]); build the project with
  GenerateDocumentationFile on.
- `no .vhd or .vhdl files matched`: Globs are relative to the current
  folder; quote them so that the shell does not expand them.
- `File not found: 'GLOB'`: A glob without wildcards names a file that does
  not exist; check its spelling and the current folder. For a folder, the
  message says `a folder`: write `DIR/**` to select its files. Globs
  with wildcards may match nothing.
- `is not a valid glob pattern`: Write `**` only as a whole segment and
  close each `[`; write `[[]` for a literal `[`.
- `did not read FILE`: The VHDL file links to a file outside the folders
  of the selected files; add a glob that selects the file it points to.
- `the folder link ... was not searched` (a warning): Links to folders
  found while searching are skipped; name the folder in a glob, or as an
  --includes folder, to include it.
- `Public include root not found`: An --includes folder is missing.
- `Clang executable not found`: Install LLVM clang, also on the CI runner,
  or set --clang-path or APIMARK_CLANG_PATH to the clang program, not its
  folder (search order in [[cpp]]).
- clang did not finish in time: Raise --clang-timeout-ms (more in
  [[cpp]]).
- `Failed to write clang's JSON output to the temporary file`: The
  temporary folder is full. clang's output is kept there while it is read,
  about 1 GB for a test file that includes GoogleTest with C++20. Free some
  space, or point TEMP or TMPDIR at a larger folder.
- `clang reported errors in public headers`: Add the missing --includes or
  --defines, pass target flags with --clang-arg (such as
  `--target=arm-none-eabi` for ARM builtins), or fix the header.
- `--depth must be 1-3 for single-file output` (or a larger range): Lower
  --depth. --no-title and --compact-members each allow one more level
  (more in [[output]]).
- `--title and --no-title cannot be used together`: Keep only one of them.
- `--title requires a non-empty title`: Give the text, or use --no-title
  to leave the heading out.
- `Invalid visibility value` or `Invalid --enforce-docs value`: Use
  Public, PublicAndProtected, or All.
- `Unable to read response file`: In PowerShell, quote `"@FILE"` (more in
  [[response-files]]).
- `Failed to open log file` or `Failed to write results file`: The file
  cannot be written, or its folder cannot be created, for example because
  a file has the folder's name. A missing folder is created.
- `Unknown help card`: The topic does not exist; the message lists the
  topics and the exit code is 2 (example: [[#unknown-topic]]).

## Nothing printed, but exit code 1

--silent hides the errors of a run; add --log FILE to keep them.
`{{tool}} --silent help` is such a run: `help` that is not the first
argument is read as a language.

## Pages without descriptions or without types

For .NET, check that the XML file belongs to the same build as the
assembly, and keep its debug symbols (a PDB beside the DLL or embedded in
it) so that the constructors that the compiler adds get a description. A
reference without types means
that --visibility or --exclude left nothing to document. For C++, some
kinds of declarations, such as macro definitions and friend declarations
are never documented (list in [[cpp]]).
