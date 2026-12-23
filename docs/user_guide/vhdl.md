# VHDL Documentation

<!-- cspell:ignore INOUT -->

## Prerequisites

VHDL documentation generation has no additional prerequisites beyond the .NET SDK.
Parsing is done in-process by ApiMark's built-in VHDL parser — no external tools or
runtimes are required. There is no MSBuild integration for VHDL projects; use the
`apimark vhdl` CLI command directly.

## Language Support

ApiMark reads VHDL-2008 source files. It documents the declarations that make up the interface of a
design: entity headers (generics and ports), architecture names with their documented internals, and
package declarations. VHDL-2008
forms are accepted, including generic types, generic subprograms, and generic packages in generic
clauses, generic packages with a generic map, package and subprogram instantiations, subprogram generic
lists, extended identifiers, and bit-string literals with a length or sign. Generic types may also carry
a VHDL-2019 formal type definition (such as `type T is (<>)`, `type T is range <>`, or
`type T is private`); it is accepted and not documented. Only constant generics are
listed in the generics table, for entities, components, and generic packages alike.

The bodies of entities, architectures, package bodies, configurations, and contexts are only scanned to
find where each one ends, and every character in them must be valid VHDL. ApiMark follows the `end`
clauses of the constructs nested in a body without checking that they match: a typed `end` (such as
`end process`) closes the nearest open construct of that kind together with any construct opened inside
it, and is ignored when none is open; a bare `end;` closes the innermost open construct. The only body
structure errors reported are a design unit that is not closed before the end of the file, a design unit
`end` (such as `end architecture`) that arrives while a construct is still open, and an `end` clause that
is not terminated by its semicolon (an `end` clause holds only an optional closing word such as `process`
or `package body`, an optional name, and the `;`). Statements inside a
body are not syntax-checked, so a statement error that a simulator would report does not stop ApiMark
from documenting the file. Declarations local to a body, such as a package declared inside a package
body, are not documented; the exception is the documented internals of an architecture (see
*Architecture Internals* below).

A file with a syntax error in the structure of a part that ApiMark reads (a design-unit header, an entity
generic or port clause, or a package declaration, including a `generic`, `port`, `parameter` or
`generic map` that is not followed by its parenthesized list), an invalid character, a block comment that is not
closed, or a design unit that is not closed is reported as
`Error: failed to parse <file> — VHDL syntax errors in '<file>': line L:C ...`
and skipped; the remaining files are still documented. At most the first 100 errors of a file are listed,
followed by `... and N more errors`. Nesting deeper than ApiMark accepts is reported and skipped the
same way: parentheses nested more than 256 levels outside a body, or declarations (such as package
declarations inside package declarations) nested beyond the parser's limit. Real code stays far below
these limits.

Types, default values, constant values, type definitions and generic maps in the parsed parts are copied as
written, without the comments inside them; a subprogram signature is shown exactly as written, comments
included.
Their characters are checked (as everywhere in the file), and so are their round parentheses, which must
be balanced and nested at most 256 levels deep. They are not checked for expression syntax, so
`constant c : integer := 1 ] 2;` is documented with the value `1 ] 2`.

The following are not supported; a file that uses them usually fails to parse:

- PSL verification units (`vunit`, `vmode`, `vprop`)
- VHDL-AMS (analog and mixed-signal extensions)
- VHDL-2019 additions such as mode views (`view`), the `'record` attribute, and conditional analysis
  (formal generic type definitions are the exception: they are accepted)
- The VHDL-87 replacement characters `:` for `#` in based literals and `%` for `"` in strings

## CLI Options

```text
apimark vhdl [options]
```

| Option | Description |
| --- | --- |
| `--source <glob>` | Source glob pattern — repeatable, ordered, prefix with `!` to exclude (required) |
| `--output <dir>` | Output directory for Markdown files (required) |
| `--format <value>` | Output format: `gradual` (file-per-entity) or `single-file` (one `api.md`); default `gradual` |
| `--library-name <name>` | Library name in the top heading (default: output directory name); see also `--title` |
| `--library-description <d>` | Optional description for the library `api.md` introduction |
| `--library-description-file <path>` | Read that description from a UTF-8 Markdown file |
| `--namespace-doc` | Not supported: VHDL has no namespaces, so the option is an error |
| `--enforce-docs <value>` | Enable documentation-coverage enforcement (default: disabled; see below) |
| `--enforce-docs-severity <value>` | Severity when undocumented items are found (default: `Warning`; see below) |

Option details:

- `--enforce-docs <value>`: `Public`, `PublicAndProtected`, or `All`. All three values are accepted for CLI
  consistency with `dotnet`/`cpp` but behave identically — see *Documentation Coverage Enforcement* below.
- `--enforce-docs-severity <value>`: `Warning` (report only) or `Error` (fail the build).

## File Discovery

### `--source <pattern>` (repeatable, at least one required)

Glob patterns that select which VHDL source files are documented. The full pattern rules are
in *Glob Patterns*.

- Patterns may be **absolute** (e.g. `/data/hdl/**/*.vhd`, `C:\projects\hdl\**\*`)
  or **relative** (resolved from the current working directory).
- Patterns ending with `*` or `**` (no extension) select both `.vhd` and `.vhdl` files.
- Patterns ending with a specific extension (e.g. `**/*.vhd`) select only that extension.
- Prefix a pattern with `!` to exclude matching files. Patterns apply in order and the last
  pattern that matches a file decides, so a later include brings an excluded file back.
- Links to folders found while searching are not entered; each is named in a `Warning:`.
- A pattern without wildcards must name an existing file; otherwise the run stops with
  `Error: File not found: ...` and exit code 1, and no file is read. A folder named without
  wildcards stops the run the same way: write `rtl/**`, not `rtl`, to select the files in it.
- A file reached twice (through a link and through its folder, or through two hard links) is
  parsed once, under the name that is not a link.
- A source file is read only when its real location is inside, at any depth, the folder of a
  selected source file that is not itself a link, so no pattern can widen what is read. A
  source file that is a symbolic link to a file elsewhere is not read: it is reported as
  `Error: did not read <file> — <reason>`, the other files are still documented, and the run
  exits with code 1. To document such a file, add a `--source` pattern that selects the file
  it points to. Links into those folders, folders you name that are themselves links, and
  files with several hard links are read normally. A volume mounted inside a source folder is
  not crossed; name the mounted folder in a pattern of its own.

### Examples

```text
# Include all .vhd and .vhdl files under src/
apimark vhdl --source "src/**/*" --output docs/api

# Include .vhd files only, exclude testbenches
apimark vhdl \
  --source "src/**/*.vhd" \
  --source "!src/tb/**" \
  --output docs/api

# Absolute path
apimark vhdl \
  --source "C:\projects\hdl\src\**\*" \
  --output docs/api
```

If the evaluated patterns match no `.vhd` or `.vhdl` files, ApiMark writes a diagnostic
error to standard error and produces no output files.

## Documented Constructs

ApiMark parses VHDL source files and produces documentation for the following
constructs when they carry `--!` doc comments.

### Entities

Each entity gets its own page containing:

- A Tests list of the entity's `@test` descriptions, written only when it has any
- A generics table (name, type, default value, description), written only when the
  entity declares at least one generic
- A ports table (name, direction, type, description), written only when the entity
  declares at least one port. The direction is `IN`, `OUT`, `INOUT`, `BUFFER`, or `LINKAGE`,
  as written (`IN` when no mode is written). A Default column is added before the
  description when at least one port has a default value
- An inline list of all architectures declared for that entity, each followed by a list of
  its documented internals (see *Architecture Internals* below)

An entity without generics or ports, such as a test bench, therefore has no empty
Generics or Ports section.

When the entity's file has an `@file` block (see *File Description* below), its description
is shown after the entity's own description, before the first sub-heading.

### Architecture Internals

The internals of an architecture are an implementation detail, so only the **documented**
ones are listed, as a bulleted list right after the architecture's line. An internal is
documented when a `--!` block comment with a summary is placed directly before it; an
internal without one is left out. The list is deliberately compact: each internal is one line
with its name, kind, declared type or definition, and summary only. Its details and its
`@param`, `@return`, and `@test` text are not shown.

The internals are the items written directly in the architecture:

- `type` declarations (including enumeration, record, and protected types) and `subtype` declarations
- `constant` declarations
- `signal` declarations
- **labeled** `process` statements (`label : process ...`); an unlabeled process has no name
  and is never listed

Other declarations of an architecture, such as subprogram declarations and bodies, are not listed.

A documented protected type is listed as `protected`, followed by a nested item for each of its
documented methods, overloads labeled with their parameter types as described under *Overloaded
Subprograms*. Like every internal, a method shows only its label, kind, and summary; its signature,
parameters, and return value are shown in full only for a protected type declared in a package:

```markdown
- **cnt_t** (type `protected`): Local counter.
  - **inc()** (procedure): Adds one.
  - **inc(natural)** (procedure): Adds n.
```

Items nested in a subprogram body, a protected type body, a block, a generate statement, or a
process are not listed. An internal declaration that ApiMark cannot read (for example a
protected type body) is left out without an error. Architecture internals are never checked
by `--enforce-docs`, at any tier (see *Documentation Coverage Enforcement* below).

```vhdl
architecture rtl of counter is
  --! State machine states.
  type state_t is (idle, running);
  --! Current state.
  signal state : state_t;
  signal scratch : std_logic;  -- undocumented: not listed
begin
  --! Advances the state on each clock edge.
  advance : process (clk) begin
  end process advance;
end architecture rtl;
```

The architecture above is listed as:

```markdown
**rtl** (`counter.vhd`)

- **state_t** (type `(idle, running)`): State machine states.
- **state** (signal `state_t`): Current state.
- **advance** (process): Advances the state on each clock edge.
```

### Packages

Each package gets its own page. The following member kinds are documented:

- The generics of a generic package (`package p is generic (...)`), in a generics table
  like an entity's
- Type declarations. A record type is shown as `record`, followed by a table of its fields
  (name, type, and the `--!` comment at the end of the field's line). A protected type is
  shown as `protected`, followed by its methods (see *Protected Types* below)
- Constant declarations
- Signal, shared variable, alias, and attribute declarations, listed under **Other
  Declarations** only when they have a `--!` comment (like architecture internals); an
  attribute specification (`attribute keep of s : signal is true;`) is not listed
- Component declarations, each with its generics and ports tables (as for an entity)
  after the bold labels **Generics:** and **Ports:**
- Subprograms (procedures and functions) — subprograms get their own detail pages in
  gradual-disclosure format

A package instantiation (`package inst_pkg is new work.gen_pkg generic map (N => 8);`)
is documented as a package of its own: it is listed with the packages, and its page names the
instantiated package and the generic map. A package instantiation inside a package is not
documented.

```vhdl
package conf_pkg is
  --! A bus transfer.
  type transfer_t is record
    addr : unsigned(7 downto 0);  --! Target address
    data : std_logic_vector(7 downto 0);  --! Data byte
  end record;
end package conf_pkg;
```

The record type above is listed as:

```markdown
**transfer_t** — `record`

A bus transfer.

| Name | Type | Description |
| --- | --- | --- |
| addr | unsigned(7 downto 0) | Target address |
| data | std_logic_vector(7 downto 0) | Data byte |
```

The file description of the package's file is shown after its description, as for entities.

### Protected Types

A protected type declaration (`type t is protected ... end protected;`) is documented like
the package: each of its methods (the procedures and functions it declares, `pure` and
`impure` alike) is listed after a bold **Methods:** label with its signature, the `--!` block
directly above it, its parameters, and its return value, exactly as a package subprogram. The
generics of a VHDL-2019 generic clause are shown in a generics table after a bold
**Generics:** label. A method is documented only by the `--!` block on the lines directly
above it; a method written on the same line as the type header or the previous method has
none. The protected type body (`type t is protected body`) is never documented.

```vhdl
package counter_pkg is
  --! A shared counter.
  type counter_t is protected
    --! Increments the counter.
    --! @param n Amount to add.
    procedure increment(n : natural := 1);
    --! Returns the count.
    impure function get return natural;
  end protected counter_t;
end package counter_pkg;
```

In single-file output the protected type above is listed as:

````markdown
**counter_t** — `protected`

A shared counter.

**Methods:**

**increment** — *Procedure*

```vhdl
procedure increment(n : natural := 1)
```

Increments the counter.

| Name | Type | Default | Description |
| --- | --- | --- | --- |
| n | natural | 1 | Amount to add. |

**get** — *Function*

```vhdl
impure function get return natural
```

Returns the count.

**Returns:** *No description provided.*
````

In gradual-disclosure output the methods are listed in the same place as links with their
summaries, and each method gets its own detail page in a folder named after the type
(`counter_pkg/counter_t/increment.md`); the type itself has no page.

### Overloaded Subprograms

When several subprograms of a package, or several methods of a protected type, share a name,
each is labeled with its parameter types, and a function also with its return type, in its
heading, link text, and list item, so the overloads can be told apart without opening them:
`log(string)` and `log(string, natural)`, or `to_slv(integer) return std_logic_vector`. The
types are shown as written, including file parameters, without parameter names, modes, or
default values. A subprogram whose name is not overloaded keeps its plain name. In single-file
output each overload therefore gets its own heading anchor, made from its label.

## Doc Comments

ApiMark reads `--!` prefix block comments placed immediately before the construct they
describe. Trailing inline `--!` comments are also supported for ports, generics, and
record fields, including the generics and ports of components and generic packages.

| Tag | Purpose |
| --- | --- |
| `@brief` | One-line description shown in index tables and at the top of detail pages |
| `@param <name>` | Description for a subprogram parameter, port, or generic |
| `@return` | Description for a function return value |
| `@test <text>` | One test the item performs, for example a check made by a test bench (one line per tag) |
| `@file <name>` | Marks a `--!` block as the description of the whole file (see *File Description*) |

If `@brief` is absent, the first non-empty line of the doc comment block becomes the
summary. Missing descriptions render as *No description provided.* in the output.

### Tests

Each `@test` line describes one test. The `@test` lines are taken out of the description
and listed, in source order, as a bulleted list under a **Tests** heading on the section or
page of an entity, package, or subprogram, after its description. In single-file output a
subprogram's list follows a bold **Tests:** label instead of a heading, because the
subprogram heading is already the deepest heading. On any other item, such
as an architecture, type, constant, or component, `@test` lines are removed from the
description and not shown. A `@test` line without text is ignored.

```vhdl
--! @brief Simple inverter.
--!
--! **Test Abstract**
--! Drives the input high and low and checks the output.
--!
--! @test Output is low when input is high.
--! @test Output is high when input is low.
entity inverter_tb is
end entity inverter_tb;
```

The entity above gets the description paragraph and this Tests list:

```markdown
- Output is low when input is high.
- Output is high when input is low.
```

### File Description

The first `--!` block that contains an `@file` line describes the file rather than the
declaration after it. It is never attached to the next entity or package, even without a
blank line in between, and the `@file` line itself is not shown. The description is shown,
as ``File `name`: summary`` followed by its details, on the section or page of every entity
and package declared in that file.

```vhdl
--! @file counter.vhd
--! @brief File-level description of the counter unit.

--! @brief Synchronous counter.
entity counter is
end entity counter;
```

### Line Breaks and Paragraphs

The description text keeps the lines of the `--!` block, and it is Markdown: consecutive
lines form one paragraph, and a single line break shows as a space. This lets long prose be
wrapped over several `--!` lines. To start a new paragraph, put a blank `--!` line between
the two parts.

A line that holds only a bold or emphasis label, such as `**Test Abstract**`, `__Inputs__`,
`*Note*:`, or `@b Outputs`, is the exception: it is kept as its own paragraph, so no blank `--!`
line is needed before or after it. In the example above, `**Test Abstract**` shows on a line of
its own, above the sentence that follows it. A label directly below a list item is part of that
item, as in Markdown; put a blank `--!` line between them to end the list. Lines inside code
blocks are never changed.

Lists need no blank `--!` line before them either. A line that starts with `-`, `*`, or `+`, or
with a number followed by `.` or `)`, and then a space is a list item; ApiMark puts a blank line
before a list that directly follows a text line, and keeps each item on its own line:

```vhdl
--! @brief Inverter with selectable modes.
--! The inverter supports these modes:
--! - normal
--! - inverted
--!   - inverted with hold
```

Indent a nested item more than its parent item, as in Markdown; the indentation that all lines of
the `--!` block share is removed, so the usual `--! text` style and a block indented as a whole
read the same. A non-item line right after an item continues that item; put a blank `--!` line
after the list to start a new paragraph.

For subprogram parameters, object-class keywords (`SIGNAL`, `VARIABLE`, `CONSTANT`,
`FILE`) are stripped from display and direction keywords (`IN`, `OUT`, `INOUT`,
`BUFFER`) are prepended to the type name in the parameters table, and a Default column is
added when at least one parameter has a default value. Entity and component ports are
shown with separate Direction and Type columns.

### Emphasis and Code Blocks

Inline Doxygen commands in `--!` comments render as Markdown: `@b`/`\b` → **bold**,
`@em`/`@e`/`@a` → *italic*, `@c`/`@p` → `code`. They take a single word, leave trailing
punctuation outside the markers, and are ignored inside backtick spans and fenced blocks.

Code in detail text can be written with `@code` … `@endcode` or with a Markdown fence. The fence
language defaults to `vhdl`; `@code{.py}` selects another language (letters, digits, and `+#-_`).

### Entity Example

```vhdl
--! @brief Synchronous binary counter entity.
--!
--! Note that changes to maxcount_in should only be performed
--! when the counter is cleared.
ENTITY counter IS
    GENERIC (
        width : natural := 1 --! Width of the counter
    );
    PORT (
        clk_in : IN std_logic; --! Module clock
        rst_in : IN std_logic  --! Asynchronous reset
    );
END ENTITY counter;
```

### Subprogram Example

```vhdl
--! @brief Convert a std_logic_vector to natural.
--! @param v The vector to convert.
--! @return The natural value.
FUNCTION to_natural(v : IN STD_LOGIC_VECTOR) RETURN natural;
```

## Output Structure

ApiMark supports two output formats selectable via `--format`.

### Gradual Disclosure (default: `--format gradual`)

A hierarchy of Markdown files designed for incremental context loading.

| File | Description |
| --- | --- |
| `api.md` | Root index — lists all entities and packages with one-line summaries |
| `{entity-name}.md` | Entity page — tests, generics and ports tables, and inline architecture list |
| `{package-name}.md` | Package page — tests, generics, types, constants, other declarations, components, subprograms |
| `{package-name}/{subprogram-name}.md` | Subprogram detail page — tests, parameters table, returns, and signature |
| `{package-name}/{type-name}/{method-name}.md` | Protected type method detail page, laid out like a subprogram page |

Tests, generics, ports, and parameters appear only when present, and returns only for functions.

An AI agent can read the root index first, drill into the relevant entity or package
page, and then read the subprogram detail — consuming only as much context as the task
requires.

### File Naming

File and folder names are legal on both Windows and Linux and unique without regard to case. All
names are decided up front by one registry. VHDL identifiers are case-insensitive, so an entity
and a package with the same name (or names differing only in case, such as `Api` and `API`) would
share a file name: the entity keeps the plain name and the other gets `-2` (`counter.md`, `counter-2.md`).
Each overload of a subprogram gets its own page, numbered in declaration order (`Add.md`, `Add-2.md`); the
overloads are told apart by their labels (see *Overloaded Subprograms*), not by their page names. The methods of
a protected type get pages in a folder named after the type (`counter_pkg/counter_t/get.md`), numbered the same
way. Reserved Windows device names
(for example an entity named `aux`) get a trailing `_` (`aux_.md`), any other illegal character becomes
`_`, and an entity named `api` is displaced from the reserved index page. See
`docs/design/api-mark-core/file-naming-rules.md`.

### Single File (`--format single-file`)

All content is written to a single `api.md` file using a flat heading hierarchy:

| Level | Content |
| --- | --- |
| H1 | Library name |
| H2 | `Entities` and `Packages` groups |
| H3 | Entity or package name |
| H4 | Section or subprogram |

The H4 sections are `Generics`, `Ports`, `Architectures`, `Types`, `Constants`,
`Other Declarations`, and `Components`.

A subprogram is laid out like a C++ or .NET member: its signature as a `vhdl` code block, its description, a
parameters table, and a `**Returns:**` paragraph for functions, with no headings below the subprogram heading.

Single-file output is best suited for contexts where a complete, linear reference is
preferred over a navigable multi-file tree, such as attaching documentation to a chat
context window.

The levels above are for the default `--depth 1`. `--depth` moves every heading, `--title`
replaces the text of the top heading, `--no-title` leaves the top heading out and moves
every other heading up one level, and `--compact-members` writes the H4 sections and
subprograms as anchored bold entries; see *Single-File Headings* in the *CLI Reference*.

### Extended Identifiers and Anchors

Names are written so that they render as declared, including extended identifiers. An extended
identifier such as `\my*name\` or `\a|b\` keeps its backslashes on the page: the Markdown source
reads `\\my\*name\\`, so the backslashes and the asterisk are not taken as Markdown syntax, and the
pipe of `\a|b\` is escaped only inside tables. Types, default values, definitions, and file names
are shown as code spans, and a type or default value written over several lines is shown on one
line. An underscore inside a word (`std_logic_vector`) stays as written.

Extended identifiers are case-sensitive, as in VHDL: architectures of `\Bus\` are listed only
under `\Bus\`, not under `\bus\`, and `@param \Bus\` describes only the parameter `\Bus\`, while
basic identifiers still match without regard to case. An `@param` tag may name an extended
identifier that contains spaces: in `@param \my name\ The value.` the name ends at the closing
backslash.

Anchors are stable:

- Gradual-disclosure pages are addressed by file name (see *File Naming*) and have no anchors of
  their own.
- On a single-file page, a heading's anchor is the GitHub slug of the name as shown. Basic
  identifiers become lower-case. Extended identifiers keep their letters, digits, `-`, and `_`,
  and lose the backslashes and other punctuation, so `\bus*\` gets `#bus`. The escapes never change
  an anchor.
- A repeated anchor is numbered `-1`, `-2` in page order, and with `--compact-members` an entry is
  numbered past every heading anchor of the page.

## Documentation Coverage Enforcement

ApiMark can enforce that entities, ports, generics, packages, and package-level
exported declarations carry a documentation summary, in addition to generating
documentation from whatever comments exist today. This is opt-in and disabled
by default.

Pass `--enforce-docs <tier>` to enable the check, where `<tier>` is one of
`Public`, `PublicAndProtected`, or `All`. **All three values are accepted but
behave identically for VHDL** — VHDL has no accessibility/visibility concept
analogous to C#/C++ access modifiers, so the three-value vocabulary exists
purely for CLI consistency with the `dotnet` and `cpp` subcommands.

An undocumented overloaded subprogram or protected type method is reported under the label shown in the
output (see *Overloaded Subprograms*), such as `counter_pkg.log(string, natural)`, so each overload can be found.

By default, undocumented items are reported to the console but do not fail
the build (`--enforce-docs-severity Warning`, the default). Pass
`--enforce-docs-severity Error` to fail the build (non-zero exit code) when
one or more undocumented items are found:

```text
apimark vhdl --source "src/**/*" --output docs/api \
  --enforce-docs Public --enforce-docs-severity Error
```

### Known v1 Limitations

- **Public-interface-only scope.** The check covers entities (and their
  generics/ports), architectures (their own summary only), and packages (and
  their generics, exported types with the fields of record types and the generics and methods of
  protected types, constants, components with their generics and ports, and subprogram declarations). A
  package's signals, shared variables, aliases, and attributes are listed only
  when documented, so they are never checked.
- **Architecture internals are never checked.** The types, constants,
  signals, and processes inside an architecture body are an implementation
  detail: the documented ones are listed in the output (see *Architecture
  Internals* above), and undocumented ones are simply left out. They are
  not enforced at any tier, and VHDL has no `--visibility` option to change
  that.
- **CLI-only — no MSBuild support.** There is no MSBuild task support for
  VHDL projects at all (see *Prerequisites* above), so
  `--enforce-docs`/`--enforce-docs-severity` are reachable only through the
  `apimark vhdl` CLI command directly, never through an MSBuild property.
