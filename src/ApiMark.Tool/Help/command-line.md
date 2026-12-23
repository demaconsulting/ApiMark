---
title: Command-line options
summary: The global options, the order in which a run handles them, and the exit codes.
aliases:
  - options
  - flags
  - usage
  - exit-codes
tags:
  - reference
order: 2
see-also:
  - troubleshooting
  - response-files
examples:
  - name: usage
    kind: command
    language: shell
    description: Print the usage text. It ends with a pointer to this help.
    content: '{{tool}} --help'
    expect: "Run '{{tool}} help' for topics and examples."
  - name: silent-log
    kind: command
    language: shell
    description: Hide the console output and keep it in a log file.
    content: '{{tool}} --silent --log output.log --version'
  - name: unknown-option
    kind: command
    language: shell
    description: An unknown argument is printed even with --silent. Exits 1.
    content: '{{tool}} --silent --unknown'
    exit: 1
    expect: "Error: Unsupported argument '--unknown'"
  - name: no-language
    kind: command
    language: shell
    description: Without a language there is nothing to do. Exits 1.
    content: '{{tool}}'
    exit: 1
    expect: 'Error: No language subcommand specified.'
---
A run has the form `{{tool}} [OPTIONS] LANGUAGE [LANGUAGE-OPTIONS]`.
LANGUAGE is the first word that is not an option: `dotnet`, `cpp`, or
`vhdl`, written in lower case. Common runs:

```shell
{{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api
{{tool}} --silent --log apimark.log vhdl --source "*.vhd" --output api
{{tool}} --validate --results validation.trx
```

The second run writes its output to the log file only. The options of the
language may come before or after it, in any order (more in [[dotnet]],
[[cpp]], and [[vhdl]]). A value may not be one of the options, such as
--silent; any other value, even one that starts with `-`, is taken as given.

## Options

- -v, --version: Print only the version.
- -?, -h, --help: Print the usage text.
- --silent: Hide console output. Errors still set exit code 1.
- --log FILE: Also write the output to FILE; it is replaced, and a missing
  folder is created.
- --output DIR: The folder for the pages; every language needs it.
- --format VALUE: gradual (default) or single-file (more in [[output]]).
- --depth N: Level of the first heading, 1 to 6; default 1. All other
  headings move with it, so it is not a limit on how deep the output goes.
  With --format single-file only 1 to 3 is allowed, one more each with
  --no-title and --compact-members (more in [[output]]).
- --title TEXT: Text of the top heading instead of `NAME API Reference`,
  in both formats. It may not be empty.
- --no-title: Leave out the top heading of single-file output and move the
  other headings up one level. Gradual output keeps its heading. It cannot
  be combined with --title.
- --compact-members: Write the members of single-file output as bold
  entries with anchors, not headings, so a table of contents lists only
  namespaces and types. Gradual output is not changed.
- --keep-stale-pages: Keep the pages an earlier run wrote that this run
  does not write again, instead of deleting them (more in [[output]]).
- --manifest-key KEY: Name of this run's page list, so runs that share one
  --output folder keep each other's pages (more in [[output]]).
- --page-list-peer DIR: Output folder of another run with the same page
  list; the run fails before it writes anything if DIR is the --output
  folder (links, short names, and case resolved). May be repeated.
- --visibility VALUE: Public, PublicAndProtected, or All; default per
  language.
- --enforce-docs TIER: Report undocumented items (more in [[doc-coverage]]).
- --enforce-docs-severity VALUE: Warning (default) or Error, in any case.
  With Error, an undocumented item makes the run exit 1. It has no effect
  without --enforce-docs.
- --validate: Run the self-tests (more in [[self-validation]]).
- --results, --result FILE: Write the self-test results as .trx or .xml.

Any argument can also come from a file as @FILE (more in
[[response-files]]).

## Landing text

The text at the top of api.md comes from --library-description TEXT or,
for `dotnet`, `cpp`, and `vhdl`, from a UTF-8 Markdown file such as the
README with --library-description-file PATH; giving both exits 1. The text
is Markdown. Its first heading level becomes level 2 on gradual pages and
the namespace level in a single file; the other headings keep their
distance, up to level 6. Code blocks and HTML are kept, headings in quotes
and lists stay text, and links are kept as written, so use absolute URLs.
An inline text over 20 lines or 2,000 characters prints
`Warning APIMARK001`, which suggests the file and never changes the exit
code. For `dotnet` and `cpp`, --namespace-doc NS=PATH reads the text of a
namespace page the same way; its headings start at level 2, or at the type
level in a single file. A namespace that has no page prints
`Warning APIMARK002`.

## Order

--version, when the arguments parse, prints only the version and skips
everything else, even a wrong value such as an unknown visibility.
Otherwise the tool prints a banner, then handles the first of --help,
--validate, or the language.

## Errors

An unknown argument, an option without its value, or a log file that
cannot be opened prints `Error: ...` and exits 1 (example:
[[#unknown-option]]). These errors are found before --silent and --log
take effect, so they are always printed and never logged. Every later
error, such as a missing language (example: [[#no-language]]), an input
file that does not exist, or a results file that cannot be written, is
hidden by --silent, written to the file by --log, and also exits 1.

## Exit codes

- 0: Success.
- 1: An error, a failed self-test, or undocumented items at severity Error.
- 2: A wrong `help` argument, such as an unknown topic.

## Help

`help` is a command, not an option, and must be the first argument.
--silent and --log do not apply to it, and an unknown topic exits 2.
