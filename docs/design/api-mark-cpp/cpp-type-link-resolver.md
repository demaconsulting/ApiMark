## CppTypeLinkResolver

![CppTypeLinkResolver Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppTypeLinkResolver resolves simplified C++ type strings to Markdown table-cell
and paragraph content. It links documented intra-library types, leaves primitives and `std::`
types without a link, and accumulates non-`std` external type references for later
emission in page-level `External Types` tables. Its result is Markdown: the type text is escaped
with `MarkdownEscaper.Escape`, so the `*`, `<`, and `>` of a type render literally, and the
callers write it into cells and paragraphs as it is.

### Data Model

**`_knownTypes`** (private): `IReadOnlyDictionary<string, string>` mapping fully
qualified C++ names (`::`) to documentation page keys (`/`).

**`Primitives`** (private static): `HashSet<string>` containing primitive and
fundamental C++ type names that must always remain plain text.

**CppExternalTypeInfo** (internal record): ordered external-type entry recorded by
`Linkify` when the base type is not known locally.

- `TypeString`: `string` — short type name rendered in the table.
- `Namespace`: `string` — external namespace using `::` separators.
- *Ordering*: comparison sorts first by `TypeString`, then by `Namespace`, so page
  output is deterministic.

### Key Methods

**CppTypeLinkResolver(knownTypes)** (internal constructor): stores `knownTypes` as the
private `_knownTypes` field.

- *Parameter*: `knownTypes: IReadOnlyDictionary<string, string>` — mapping from fully
  qualified C++ name to documentation page key.
- *Preconditions*: `knownTypes` must not be null; throws `ArgumentNullException` if null.

- **Linkify** — returns null/whitespace input unchanged; returns the Markdown-escaped value
  (`MarkdownEscaper.Escape`) for primitives and `std::` types; also returns the escaped value when
  qualifier stripping yields an empty string (degenerate input), and, without tracking an external type, when the
  type holds a `(` outside template arguments (`HasDeclaratorGroup`, checked on the whole spelling before stripping,
  because stripping cuts at the first `<`): a type written with a declarator group, such as a function pointer
  (`void (*)(int)`, `acme::Box<int> (*)(int)`), a member pointer (`void (acme::Target::*)(int)`), or an array
  reference (`int (&)[3]`), has no single base name, and splitting it at the last `::` gave a garbled External Types
  entry. A `(` inside template arguments (`std::function<void (int)>`, `Box<(3 > 2)>`) does not count, and a
  comparison inside an argument, parenthesized or not or inside array bounds, neither opens nor closes template
  arguments, so those types are still linked by their base name (`Box<1 < 2>`) while `Box<1 < 2> (*)(int)` and
  `TBox<int[N < 2 ? 1 : 2]> (*)(int)` have a declarator group and are left unlinked.
  Character and string literals do not count either way: `Box<'('> (*)(int)` has a declarator group and is left
  unlinked, while `Box<')'>` has none and is linked;
  resolves exact
  qualified matches first; falls back to an unambiguous short-name match; when no
  known type matches and the stripped name has a non-empty non-`std` namespace,
  records a `CppExternalTypeInfo` entry.
  For qualified type strings, the splice uses a position-aware algorithm to prevent
  template-argument prefix corruption: derives `startIdx` as the position after the
  last `::` in the original string (or 0 for unqualified types), calls
  `IndexOf(shortName, startIdx)` to locate the exact token, then reconstructs the
  result as `Escape(original[..idx]) + linked + Escape(original[(idx + shortName.Length)..])`,
  where `linked` is `[Escape(shortName)](path)`: the text around the link is escaped on its own,
  so `const acme::Box<int *> *` becomes `const acme::[Box](Box.md)\<int \*\> \*`. Every result is
  final Markdown and must not be escaped again; a pipe is left for the table writer.
  A null `currentFolder` is treated as an empty string (root-level file).
  The target page key is mapped to the registry-approved names (`CppNames`); nothing is escaped again.
  `currentFolder` is the output folder exactly as the emitter writes it (already sanitized by the
  emitter) and is used as is, never sanitized again, so links match the legal file names written
  by the emitter without detours.
  `knownTypes` values stay raw page keys.
- **FindPageKey** — performs exact qualified lookup first, then a short-name scan
  that returns null when the short name is ambiguous.
- **HasDeclaratorGroup** — returns whether a type spelling holds a `(` outside template arguments: whether a `(` is
  left in the copy `CppSpellingScanner.MaskNestedText` returns, in which the literals, the content of every
  template-argument list, and the content of every expression are masked by the shared nesting rules (template-argument
  depth tracked apart from parenthesis, bracket, and brace depth). So a bracket or parenthesis inside a literal such as
  `'('` or `"a)b"` is never counted, and a type specifier such as `decltype(x)` keeps its `(` and counts.
- **StripQualifiers** — repeatedly removes leading and trailing `const`,
  `volatile`, reference, pointer, and template-argument syntax until the base name
  stabilizes.
- **ExtractNamespace** — returns everything before the last `::`, or an empty
  string for unqualified names.

### Error Handling

Constructor throws `ArgumentNullException` when `knownTypes` is null. `Linkify` throws
`ArgumentNullException` when `externalTypes` is null. All other unsupported input
(null/whitespace `cppTypeString`, empty stripped name) is handled by returning the input
(null/whitespace) or its escaped form (empty stripped name) rather than throwing.

### External Interfaces

N/A - in-process utility class only.

### Dependencies

- **System.IO.Path** — computes relative Markdown paths.
- **System.Collections.Generic** — stores known types and external-type sets.
- **CppAstModel** — `CppSpellingScanner.MaskNestedText` masks a type spelling before `HasDeclaratorGroup` searches it.
- **MarkdownEscaper** (ApiMarkCore) — escapes the type text around and inside the link; the unit
  tests use the real escaper.

### Callers

- **CppGenerator** — constructs the resolver from the flattened known-type map.
- **CppEmitter** — stores and forwards the resolver.
- **CppEmitterGradualDisclosure** — calls `Linkify` for return-type, parameter,
  field-type, and alias-type cells and the Returns paragraph.
