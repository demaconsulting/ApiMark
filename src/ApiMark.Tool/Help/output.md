---
title: Generated pages
summary: The Markdown pages that the tool writes, in gradual or single-file format.
aliases:
  - api-reference
  - format
  - gradual
  - single-file
  - markdown
tags:
  - reference
order: 6
see-also:
  - dotnet
  - cpp
  - vhdl
examples:
  - name: gradual
    kind: command
    language: shell
    description: Write api/api.md and one page per entity of counter.vhd.
    content: '{{tool}} vhdl --source counter.vhd --output api'
  - name: single-file
    kind: command
    language: shell
    description: Write the whole reference to api/api.md.
    content: '{{tool}} vhdl --source counter.vhd --output api --format single-file'
  - name: depth
    kind: command
    language: shell
    description: Start the single file at heading level 2, to embed it.
    content: '{{tool}} vhdl --source counter.vhd --output api --format single-file --depth 2'
  - name: depth-too-deep
    kind: command
    language: shell
    description: A single file allows a depth of 1 to 3 only. Exits 1.
    content: '{{tool}} vhdl --source counter.vhd --output api --format single-file --depth 4'
    exit: 1
    expect: '--depth must be 1-3 for single-file output'
  - name: title
    kind: command
    language: shell
    description: Use your own text for the top heading.
    content: '{{tool}} vhdl --source counter.vhd --output api --format single-file --title "Counter reference"'
  - name: no-title
    kind: command
    language: shell
    description: Leave out the top heading and start at level 2, under a chapter heading of your own.
    content: '{{tool}} vhdl --source counter.vhd --output api --format single-file --no-title --depth 2'
  - name: title-and-no-title
    kind: command
    language: shell
    description: A new title and no title at once is an error. Exits 1.
    content: '{{tool}} vhdl --source counter.vhd --output api --title Counters --no-title'
    exit: 1
    expect: 'Error: --title and --no-title cannot be used together.'
  - name: compact-members
    kind: command
    language: shell
    description: Keep members out of the table of contents; they become bold entries with anchors.
    content: '{{tool}} vhdl --source counter.vhd --output api --format single-file --compact-members'
  - name: keep-stale-pages
    kind: command
    language: shell
    description: Write the pages but delete none that an earlier run wrote.
    content: '{{tool}} vhdl --source counter.vhd --output api --keep-stale-pages'
  - name: manifest-key
    kind: command
    language: shell
    description: Keep this run's own page list, so other runs can share the folder.
    content: '{{tool}} vhdl --source counter.vhd --output api --manifest-key counter'
---
The tool writes Markdown pages into the --output folder and creates the
folder when it does not exist. The default format, gradual, writes a tree
of pages; --format single-file writes one api.md:

```shell
{{tool}} vhdl --source counter.vhd --output api
{{tool}} vhdl --source counter.vhd --output api --format single-file
```

Each run lists the files it wrote in a page list in the folder:
.apimark-manifest, or .apimark-manifest-KEY with --manifest-key KEY. The
next run with that list deletes the listed pages that it does not write
again, so pages of removed or renamed items, or of the other format, go
away, with the folders this empties. Files that {{tool}} did not write
(except old .fs-HEX.tmp files of killed writes), pages changed since, and
pages another list names, are never deleted. Every page
and page list is replaced in one step, and a page whose generation fails
partway keeps its earlier content. A link at a page path is replaced, never
written through; a page behind a link inside the folder is an error. Page
lists and stale pages are never read, written, or deleted through such a
link; a link at a page list path stays, and nothing is deleted. A first
run without a list deletes no pages and warns when other Markdown files are
there: delete stale pages by hand once. Runs that share a folder need
different keys (example: [[#manifest-key]]); a page both write, such as
api.md, holds the last run's version. --keep-stale-pages deletes no pages
(example: [[#keep-stale-pages]]).

## Gradual (default)

A tree of pages that a reader, or an AI agent, opens one level at a time:

- api.md: The index, with a one-line summary of each namespace (.NET and
  C++) or each entity and package (VHDL).
- Namespace pages: One page per namespace, with its types and their
  summaries; for VHDL, one page per entity or package.
- Type pages (.NET and C++): One page per type, in a folder named after the
  namespace, with its members and their signatures.
- Member pages: One page per member or subprogram with its full signature,
  parameters, return value, and remarks.

## Single file

--format single-file writes everything to one api.md, which suits a
document or a chat context.

## Headings

--depth N sets the level of the first heading, 1 to 6 (example:
[[#depth]]). Every other heading moves with it: `--depth 3` turns the top
heading into `###` and the headings below it into `####` and deeper. It is
not a limit on how deep the headings go, and no content is left out.
Single-file output uses three more levels below the first heading, so it
allows a depth of 1 to 3 only (example: [[#depth-too-deep]]). Gradual pages
always start at level 1.

The top heading is `NAME API Reference`, where NAME is the library or
assembly name. --title TEXT replaces its text in both formats, on the
index page of gradual output too (example: [[#title]]). --no-title leaves
the top heading out of a single file and moves every other heading up one
level, so the first heading, such as a namespace, is at the --depth level
(example: [[#no-title]]); a depth of 1 to 4 is then allowed. Use it to put
the reference under a chapter heading of your own. Gradual output ignores
--no-title. --title and --no-title cannot be used together (example:
[[#title-and-no-title]]).

A single file uses the same levels for every language. With d the --depth
value:

- d: The top heading.
- d+1: A namespace (.NET and C++), or Entities and Packages (VHDL).
- d+2: A type, free function, enum, or alias, or an entity or package.
- d+3: A member, or a section or subprogram of an entity or package.

A table of contents of every heading lists every member. To keep it to
namespaces and types, give pandoc `--toc-depth` the value d+2 (d+1 with
--no-title); pandoc's own default is 3. For a renderer without such a
limit, --compact-members writes the d+3 level as bold entries, not
headings (example: [[#compact-members]]). Each entry has an anchor whose
id is the GitHub slug of its text. Every id on the page is unique: an
entry whose slug a heading (earlier or later) or an earlier entry has is
numbered -1, -2, so a member baz() and a type Baz give the type baz and
the member baz-1. The depth may then be one level deeper: 1 to 4, or 1
to 5 together with --no-title. Gradual output ignores --compact-members.
The anchors are inline HTML, so markdownlint rule MD033 must allow the a
element if the output is linted.

The text of --library-description or --library-description-file is
Markdown. Its first heading level becomes level 2 on gradual pages and d+1
in a single file; the other headings keep their distance, up to level 6.
Code blocks and HTML are kept, headings in quotes and lists stay text, and
links are kept as written, so use absolute URLs. After text with headings,
the namespace table of api.md gets a `## Namespaces` heading.

## Names

File and folder names are legal on Windows and Linux and unique without
regard to case: illegal characters become `_`, reserved device names such
as `aux` get a trailing `_`, and a second item with the same name gets
`-2`. Links use the same names; link text keeps the real name.
