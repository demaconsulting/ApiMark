---
title: VHDL libraries
summary: Document VHDL entities and packages from their --! comments.
aliases:
  - hdl
  - vhd
tags:
  - reference
order: 5
see-also:
  - output
  - doc-coverage
examples:
  - name: counter
    kind: source
    language: vhdl
    save-as: counter.vhd
    description: An entity with --! comments.
    content: |
      --! @brief Synchronous binary counter.
      ENTITY counter IS
          GENERIC (
              WIDTH : INTEGER := 8 --! Width of the count in bits
          );
          PORT (
              clk : IN STD_LOGIC; --! Rising-edge clock
              rst : IN STD_LOGIC  --! Synchronous reset, active high
          );
      END ENTITY counter;
  - name: generate
    kind: command
    language: shell
    description: Write the pages of every .vhd file in the folder to api.
    content: '{{tool}} vhdl --source "*.vhd" --output api'
    expect: 'counter.vhd'
  - name: single-file
    kind: command
    language: shell
    description: Write one api.md with the heading "Counters API Reference".
    content: '{{tool}} vhdl --source "*.vhd" --output api --format single-file --library-name Counters'
  - name: no-match
    kind: command
    language: shell
    description: Globs that match no file are an error. Exits 1.
    content: '{{tool}} vhdl --source "rtl/**/*.vhd" --output api'
    exit: 1
    expect: 'Error: no .vhd or .vhdl files matched the --source patterns.'
  - name: missing-file
    kind: command
    language: shell
    description: A file named without wildcards must exist. Exits 1.
    content: '{{tool}} vhdl --source rtl/top.vhd --output api'
    exit: 1
    expect: "Error: File not found: 'rtl/top.vhd'"
---
`{{tool}} vhdl` documents VHDL entities with their generics, ports, and
architectures, and packages (and package instances) with their generics,
types, constants, components, and subprograms. It parses the source files itself; it needs no simulator or
other tool. An entity gets a generics or ports table only when it has
generics or ports.

```shell
{{tool}} vhdl --source "*.vhd" --output api
```

The tool prints `Parsing FILE` for each file, and fails when no file
matches (example: [[#no-match]]) or when a glob without wildcards names a
missing file (example: [[#missing-file]]) or a folder (write `rtl/**`, not
`rtl`).

## Options

- --source GLOB: The files to read; `!` excludes. Required.
- --output DIR: The folder for the pages. Required.
- --library-name NAME: The top heading; default: the output folder name.
- --library-description TEXT: The text at the top of api.md.
- --library-description-file PATH: Read that text from a UTF-8 Markdown file,
  such as the README; its headings move below the top heading.
- --enforce-docs TIER: Report undocumented items (more in [[doc-coverage]]).

--source may be repeated. Globs are relative to the current folder and
apply in order: the last one that matches a file decides, and `!` excludes.
A glob ending in `*` or `**` selects .vhd and .vhdl files. Names match
ignoring case; `?` and `[abc]` match one character. Links to folders found
while searching are skipped with a warning. A file reached twice, such as
through a link and its folder, is read once. A file is read only inside the
folders of the selected files that are not links: a link to a file
elsewhere is an error and is not read. Quote globs so that the shell does
not expand them.

## Comments

Write `--!` lines just before an entity, package, or subprogram (full file:
[[#counter]]). `@brief` gives the summary (else the first line),
`@param NAME` describes a parameter of a function or procedure, and
`@return` the result of a function. Each `@test` line describes one test
and is listed under Tests for the entity, package, or subprogram.
The first block with an `@file` line describes the file; it is shown with
each entity and package of that file. The types, constants, signals, and
labeled processes in an architecture are listed with it only when they have
a `--!` comment, and so are the signals, shared variables, aliases, and
attributes of a package.
A port, generic, or record field is described only by
a `--!` comment at the end of its line; `@param` does not apply to it.
Comment lines join into one paragraph; a blank `--!` line starts a new one.
A line holding only a label such as `**Test Abstract**` stays its own paragraph.
Lines starting with `- ` or `1. ` form a list; no blank `--!` line is needed before it.

There is no MSBuild support for VHDL; run the tool from a script or CI.
