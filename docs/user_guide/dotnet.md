# .NET Documentation

<!-- cspell:ignore processint -->

## Prerequisites

The ApiMark CLI tool requires the .NET SDK 10.0 or later. See the *Installation* section
for CLI tool and MSBuild package installation steps.

To enable XML documentation generation so ApiMark can read doc comments, add the
following to your `.csproj`:

```xml
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

Without this setting, the compiler does not emit the XML doc file and ApiMark has no
documentation to read. The assembly is still documented structurally (types, signatures)
but all doc-comment content will be absent.

## CLI Options

```text
apimark dotnet [options]
```

| Option | Description |
| --- | --- |
| `--assembly <path>` | Path to the .NET assembly (required) |
| `--xml-doc <path>` | Path to the XML documentation file (required; the tool exits with code `1` without it) |
| `--output <dir>` | Output directory for Markdown files (required) |
| `--format <value>` | Output format (default: `gradual`; see below) |
| `--visibility <value>` | Visibility filter (default: `PublicAndProtected`; see below) |
| `--include-obsolete` | Include obsolete members in generated output |
| `--exclude <pattern>` | Exclude namespaces/types matching a wildcard pattern (repeatable) |
| `--external-link <Assembly=path>` | Link a referenced assembly's types to its ApiMark documentation (see below) |
| `--reference-paths <path>` | Path to a referenced assembly DLL (repeatable; see below) |
| `--library-description <text>` | Optional description for the `api.md` introduction paragraph (see below) |
| `--library-description-file <path>` | Read that description from a Markdown file (see below) |
| `--namespace-doc <Namespace=path>` | Text of a namespace page from a Markdown file (repeatable; see *Namespaces*) |
| `--enforce-docs <value>` | Enable documentation-coverage enforcement (default: disabled; see below) |
| `--enforce-docs-severity <value>` | Severity when undocumented items are found (default: `Warning`; see below) |

Option details:

- `--format <value>`: `gradual` (file-per-type) or `single-file` (single `api.md`).
- `--visibility <value>`: `Public`, `PublicAndProtected`, or `All`.
- `--external-link <Assembly=path>`: links types from the named referenced assembly to its own ApiMark documentation
  at `path` (a path relative to this API root, or an `http(s)` base URL). The assembly's DLL must also be supplied via
  `--reference-paths`. Repeatable.
- `--reference-paths <path>`: used to resolve cross-assembly `<inheritdoc/>`; also accepts `@<file>` to read
  paths/flags from a response file, one argument per line.
- `--library-description <text>`: overrides the assembly's compiled `AssemblyDescriptionAttribute` when set.
- `--library-description-file <path>`: reads the description from a Markdown file instead, relative to the current
  folder; its headings move below the `api.md` title. It cannot be combined with `--library-description`. See
  *Landing Text* in the *Command-Line Interface* guide.
- `--namespace-doc <Namespace=path>`: reads the text of the page of `Namespace` (for example `MyLib.Io`) from a
  Markdown file, relative to the current folder. Repeatable, once per namespace. See *Namespaces* below.
- `--enforce-docs <value>`: enables documentation-coverage enforcement at the given visibility tier: `Public`,
  `PublicAndProtected`, or `All`.
- `--enforce-docs-severity <value>`: `Warning` (report only) or `Error` (fail the build).

## Documented Constructs

ApiMark reflects over a .NET assembly and produces documentation for the following
constructs.

### Namespaces

Each namespace that contains at least one documented type gets a namespace summary page.
The text of a namespace can be written in either of two ways; use whichever suits the namespace.

**A `NamespaceDoc` class.** Declare an
`internal static class NamespaceDoc` inside that namespace and attach the
namespace-level XML doc comment (`/// <summary>`, and optionally `/// <remarks>` and
`/// <example>`) to it. ApiMark recognizes this carrier class by its exact shape
(`internal static class NamespaceDoc` declared within the namespace) and excludes it
from the output. Its `<summary>`, `<remarks>`, and `<example>` are all surfaced on the
namespace page — the summary and remarks as paragraphs and the example as its structured
parts: prose is rendered as paragraphs and code as fenced code blocks (a single example
may therefore produce multiple paragraphs and/or code blocks). The summary is the
namespace's description in the namespace tables, and `<see cref>` references become links.

**A Markdown file.** Map the namespace to a UTF-8 Markdown file with
`--namespace-doc <Namespace>=<path>` (MSBuild: an `ApiMarkNamespaceDocs` item, see below). The file's text is written
on the namespace page below the page heading, its headings moved down the same way as the landing text (see *Landing
Text* in the *Command-Line Interface* guide): the shallowest heading becomes level 2, or the type level in single-file
output. When the text has headings, the child-namespace and type tables get `## Namespaces` and `## Types` headings.
The first prose paragraph of the file is the namespace's description in the namespace tables.

```bash
apimark dotnet --assembly bin/MyLib.dll --xml-doc bin/MyLib.xml --output api \
  --namespace-doc MyLib.Io=docs/ns/MyLib.Io.md
```

A namespace uses one of the two: a namespace that has both a `NamespaceDoc` class and a file stops the run with an
error naming the namespace. A file for a namespace that has no page (a misspelled name, or a namespace whose types
are all excluded or not visible) gives warning `APIMARK002` and is ignored. An empty file counts as no text.

Types declared without a namespace (the C# global namespace) are documented under a
synthetic namespace named `(global namespace)`: its page is `global-namespace.md`, its
types live in `global-namespace/{type}.md`, and it is listed in `api.md` like any other
namespace. The page name cannot collide with a real namespace, because a C# namespace
identifier cannot contain a hyphen.

### Types

Public classes, interfaces, structs, enums, and delegates are documented. A delegate's page shows its declaration,
description, and type parameters, followed by its parameters, return value, and exceptions from the `<param>`,
`<returns>`, and `<exception>` tags of its doc comment, as a method's page does. The set of
visible types is controlled by `--visibility`:

- `Public` — public types only
- `PublicAndProtected` — public and protected members (default)
- `All` — all types including internal

A type's declaration lists its base class and the interfaces it declares, together with their base interfaces
(`class Widget : IBar, IFoo` when `IBar` extends `IFoo`); an interface implemented only through the base class is
listed on the base class's page. It lists only the interfaces visible at the tier: below `All`, an internal,
private, or private protected interface, or one built from such a type (`IEquatable<Hidden>`), is left out, as it has
no page and is not part of the documented API.

> **Default visibility.** The default for C# is `PublicAndProtected`, so protected members appear in
> output unless you pass `--visibility Public` (or set `ApiMarkVisibility` to `Public`). C++ and VHDL
> default to `Public`. This setting is independent of `--enforce-docs`, which has its own tier and
> stays disabled unless set.

### Members

Methods, properties, fields, events, and constructors are documented on the type page.
A static constructor you write (`static Widget() { ... }`) is listed with the constructors, after the instance
constructors, as `static Widget()`, with its `<summary>`. C# makes every static constructor private, so it is listed
only at `--visibility All`, the tier that shows private members; the static constructor the compiler adds to run static
field initializers has no source and is never listed.
Operator overloads are grouped together on a dedicated `operators.md` page within the
type folder. Operators are named in C# syntax: `operator +`, `operator >>>`, `implicit operator double`,
and C# 11 checked operators with the `checked` keyword (`operator checked +`,
`explicit operator checked byte`), so a checked operator and its unchecked counterpart get separate
headings and anchors. Each operator on the operators page has its own anchor, which names the operator with a word
instead of its symbol: `operator +(Vector, Vector)` is `operators.md#operator-plus-vector-vector` and
`operator *(Vector, Vector)` is `operators.md#operator-multiply-vector-vector` (other words include `minus`, `divide`,
`negate`, `unary-plus`, `equals`, `checked-plus`, and `plus-assign`; a conversion uses its heading words, as in
`implicit-operator-double-money`). Two operators whose anchors would still be equal (parameter types that differ only
in punctuation, such as `int` and `int[]`), or an operator whose anchor would repeat the id of another heading on the
page (the anchor `operator-negate-v` of `operator -(V)` against the heading `operator +(Negate, V)`), get `-1`, `-2`,
and so on, as GitHub numbers repeated headings, so no id appears twice on the page.
Cross-reference links to an operator use its
anchor. The C# 14 compound-assignment and instance increment and decrement operators
(`operator +=`, `operator checked ++`) are shown as instance members, without `static`, in their signatures.

Explicit interface implementations are named and declared as in C#, with the interface before the member name and
without `private`: `IGenericSource<int>.GetItem()` with the signature `int IGenericSource<int>.GetItem()`, and
`IIndexerSource.Item[int]` with `int IIndexerSource.this[int index] { get; set; }`. The interface keeps the nullable
annotations of its type arguments as the type declares them in headings, rows, signatures, and cref labels
(`IEquatable<Foo?>.Equals(Foo?)`); page names do not show them (`IEquatable{Foo}.Equals.md`), because the compiler's
member names and IDs do not either. Explicitly implemented interface operators, such as generic-math operators, are
listed on the operators page (`IAdditionOperators<Vector, Vector, Vector>.operator checked +(Vector, Vector)`, signature
`static Vector IAdditionOperators<Vector, Vector, Vector>.operator checked +(Vector left, Vector right)`). Indexers are
named `Item` followed by their parameter types in brackets in headings, tables, cross-reference labels, and
`--enforce-docs` reports (`Item[int]`, `Item[string, int]`; an indexer renamed with `[IndexerName]` keeps that name), so
the indexers of one type can be told apart; their signatures declare `this[int index]`, and their pages list the index
parameters with their `<param>` descriptions in a Parameters table, as method pages do. The indexers of one type share
one page (`Item.md`) with one section each (`## Item[int] (Property)`), and each table row and cross-reference link goes
to its own section. Every other page that several members share (same-named members of different extension blocks) works
the same way. An explicit implementation of an ordinary interface method that is only named like an operator
(`int IFoo.op_Addition(int, int)`) stays a method.

An explicit implementation is private in compiled metadata, but callers reach it through the interface, so it is
documented at a `--visibility` tier exactly when the interface member it implements is visible at that tier. That
member's own accessibility counts (a C# 8 interface can declare `protected` or `internal` members), and so do the
interface itself, each type it is nested in, and its type arguments:

| Implemented interface member | `Public` | `PublicAndProtected` | `All` |
| --- | --- | --- | --- |
| A member of a public interface, such as `IEnumerable<string?>` | yes | yes | yes |
| A member of a nested `protected` or `protected internal` interface | no | yes | yes |
| A member of a `private`, `private protected`, or `internal` interface | no | no | yes |
| A member of `IEquatable<Hidden>`, where `Hidden` is internal | no | no | yes |
| A `protected` member of a public interface | no | yes | yes |
| An `internal` member of a public interface | no | no | yes |

An explicit property shows all of its accessors (`int IFoo.Level { get; set; }`). When the interface's assembly cannot
be loaded (pass it with `--reference-paths`), the implementation is treated as visible, because another assembly's
interface can normally only be implemented when it is public.
`const` fields and enum members render their compile-time value in the
signature (e.g. `public const string DefaultName = "default"`, `Active = 0`).

A type that derives from other types also gets an **Inherited Members** section (gradual disclosure and
single file). It lists, per declaring type, the properties, methods, fields, and events the type inherits
and that are visible at the active visibility tier, excluding constructors, operators, `Object` members,
and members the type overrides or hides. Inherited members get no pages of their own and are not counted
by `--enforce-docs`. The visibility tier applies to inherited members too: `Public` lists public members,
`PublicAndProtected` also lists protected and protected internal members (for example a protected field of an
external base class), and `All` lists every non-private member. A base type that has a page is linked in the
"Inherited from" heading, including nested base types; a base type without a page (generated, obsolete while
obsolete APIs are left out, or excluded with `--exclude`) is named in a code span, and an unmapped external base
appears as plain text. The same rule applies to every type reference in a member table (a Type, Returns, or
parameter cell): a type of the documented assembly is linked only when it has a page, and otherwise it is named
without a link, so no link points at a page that is never written. If a
base type's assembly cannot be resolved, a note says so; supply the assembly with
`--reference-paths` to list its members.

The primary constructor of a positional `record` or `record struct`, including a derived record whose positional
parameters are partly passed on to its base record (`record Point3(int X, int Y, int Z) : Point(X, Y)`), is described as
"Initializes a new instance of the `Type` record." ("`Type` record struct." for a record struct) instead of repeating
the type summary the compiler copies onto it; explicitly documented constructors keep their own text. A constructor
you write yourself is never treated as a primary constructor, even in a record derived from a positional record whose
parameter names it reuses (`record Derived : Base { public Derived(int X) : base(X) { } }`).

A record also lists the members the compiler adds to it that you call in C#: the `Deconstruct` method of a positional
record, the `Equals` method that takes the record itself, and the `==` and `!=` operators (on the operators page).
C# has no place for their doc comments, so they are described with standard sentences: "Deconstructs the `Point`
record into its positional parameters.", "Returns whether this `Point` record and `other` have equal values.", and
"Returns whether two `Point` records have equal values." (or "different values"), with `record struct` for a record
struct. Their parameters get standard descriptions too: each `out` parameter of `Deconstruct` reads "When this method
returns, contains the value of the `X` property." (`field` when a field you declare backs the positional parameter),
the parameter of `Equals` reads "The `Point` record to compare with this record.", and the operands of `==` and `!=`
read "The first `Point` record to compare." and "The second `Point` record to compare.". The `<param>` text of the
record itself describes the constructor's inputs, so it is not reused for `Deconstruct`. `--enforce-docs` never
reports these members. The other members the compiler adds are not listed: the clone method and
the copy constructor (used only by `with` expressions), `EqualityContract` and `PrintMembers` (protected parts of the
record pattern that C# code does not call), the `ToString`, `GetHashCode`, and `Equals(object)` overrides (they keep
the meaning of the `Object` members they override), and a derived record's `Equals` override for its base record. A
member with any of these names that you declare yourself is listed as usual, also under a derived record's Inherited
Members unless the derived record overrides it (for example an `Equals(string)` or `ToString(string)` overload, or a
`sealed override ToString()`). A derived record lists its base record's `Deconstruct` under Inherited Members too.

The parameterless constructor that the compiler adds to a class or record that declares no constructor cannot carry a
doc comment, so it is described as "Initializes a new instance of the `Type` class with default values." (`record` for a
record). Field and property initializers that use `switch` expressions, lambdas, collection expressions, or object
initializers, or that are under `#line hidden`, do not affect this. Telling it apart from a hand-written
`public Type() { }` needs the debug symbols: a PDB file (portable or Windows) next to the assembly or a portable PDB
embedded in it. SDK builds and the MSBuild integration have them by default. Without symbols, and for a hand-written
constructor that has no `<summary>` (including a struct's parameterless constructor), the constructor shows
*No description provided.* instead. A parameterless primary constructor (`class Type()`) is written in source and is
treated as hand-written. In one rare case the symbols cannot decide: a hand-written constructor can look added by the
compiler only when it is entirely under `#line hidden` in a class or record with no visible instance field or property
initializers, calls a base class constructor (implicitly or with `: base(...)`), and its body directly writes, or takes
the address of, no instance field declared by its own type (taking an address includes calling a method on a
struct-typed field or passing the field by `ref`; writes to static or inherited fields, or made through a property
setter, a called method or a lambda, do not count).

### Extension Members (C# 14)

The members of C# 14 extension blocks (`extension(Receiver r) { ... }`) are documented as they are declared, on the
page of the static class that declares the blocks. Methods, properties, static members, and operators are all
supported, as are generic blocks (`extension<T>(IEnumerable<T> source)`), constraints, and `ref`, nullable, and unnamed
receivers. The compiler's generated types (`<G>$…`, `<M>$…`) and the static methods it turns each member into
(`get_Count`, `op_Addition`, …) are never shown.

The type page lists the class's own members first (classic `this`-parameter extension methods are listed and
documented exactly as before) and then an **Extension Members** section with one sub-section per block, headed by
the block's declaration, for example `extension(Receiver r)`. Each block shows its full declaration (with any `where`
clause), the block's own `<summary>`, `<remarks>`, and `<example>` (nothing when the block has none, since C# does not
require it), a Type Parameters table, a Receiver table with the block's `<param>` text, and a table of its members.
Static members are marked `static` in that table (`static Create(int value)`), and operators link to the class's
`operators.md` page.

Member pages are written in the class's folder, named by the member (`MyExtensions/Count.md`); members with the same
name share a page with one section each, as overloads do, also when they are declared in blocks with different
receivers (a `Count` property of `extension(string s)` and one of `extension(List<int> list)`). A member
is named with its receiver, as the compiler names it: `extension(Receiver).Count`,
`extension<T>(IEnumerable<T>).Map<U>(Func<T, U>)`, `extension(ref int).Increment()`. Its signature is shown inside
its block:

```csharp
extension(Receiver r)
{
    public int Count { get; }
}
```

The page of a member of a generic block lists the block's type parameters before the member's own, and the page of
an instance member has a Receiver table; the Parameters table lists only the member's own parameters. Single-file
output writes each block after the class's own members, at the member heading level, followed by its members.

A `<see cref>` to an extension member links to its page whether it is written in extension syntax
(`<see cref="MyExtensions.extension(Receiver).Count"/>`, labeled `MyExtensions.extension(Receiver).Count`) or names
the generated method (`<see cref="MyExtensions.get_Count(Receiver)"/>`, labeled as written). A cref to an extension
member of another assembly mapped with `--external-link` links to its static class's page. Its label names the static
class; the documentation ID does not hold the block's type-parameter names or receiver, so a method of a generic block
lists numbered placeholders for the block's type parameters before its own, as the generated method declares them
(`MyExtensions.GetOr<T1, T2, T3>(T1, T3)`). An operator of a generic block cannot list type arguments in C#, so its
label uses the placeholders without declaring them (`MyExtensions.operator +(T, T)`).

Two blocks that differ only in their `where` clause (`extension<T>(List<T> list) where T : class` and
`... where T : struct`) get the same sub-section heading; the declaration shown under each heading tells them apart.

Blocks whose declarations are identical (same type parameters, receiver type, and receiver name) are merged by the
compiler, together with their doc comments, into one sub-section: their `<summary>` and `<remarks>` texts are all
shown, in declaration order, as separate paragraphs, and the members of every merged block are listed.

### Signature Details

Signatures follow C# source syntax: parameter default values (`int count = 5`), per-type
nullability (`Func<Wire, WireStyle?>?`, `Point?`, and the type arguments of base classes and interfaces, as in
`class Foo : Base<string?>, IEquatable<Foo?>`, the explicit implementation `IEquatable<Foo?>.Equals(Foo?)`, and the
inherited-members heading `Inherited from Base<string?>`),
`record`, `record struct`, `readonly struct`,
`ref struct` and `readonly ref struct` type kinds, `init` accessors, and generic method type
parameters with `where` constraints (`Map<T>(...) where T : class, new()`). Display names used for
file names and overload grouping include type parameters but never default values.

Additional details rendered in signatures:

- `params` arrays and collections (`Sum(params int[] values)`); `void` is never marked nullable.
- The `scoped` modifier on parameters (`Parse(scoped ref int position)`, `Fill(scoped Span<int> buffer)`), in
  signatures, overview rows, parameter tables, and headings. A `params` span (`Sum(params ReadOnlySpan<int> values)`)
  is implicitly scoped and shows only `params`, because `scoped params` is not valid C#.
- `required` properties and fields (`public required string Path { get; init; }`), and constructors that set them
  with `[SetsRequiredMembers]` on the line before the declaration.
- Tuples use tuple syntax with element names and per-element nullability
  (`(int Id, string? Name)?`).
- Unsafe pointer types read as in C#, with the pointed-at type simplified like any other type (`int*`, `int*[]`,
  `ref T* cursor`), never by their metadata name (`Int32*`).
- Function pointer types read as in C#, never by their metadata name (`method`): `delegate*<int, void>`,
  `delegate* unmanaged<void>`, `delegate* unmanaged[Cdecl]<Handle, int>`, and
  `delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int>`, with `ref`, `out`, `in`, and `ref readonly` on their
  parameters and returns (`delegate*<ref int, out string?, in int, void>`), per-type nullability, and nesting
  (`delegate*<delegate*<int, void>, void>`, `delegate*<int, void>[]`). A type of the documented assembly inside one is
  linked in table cells. A `delegate* managed<...>` is shown as `delegate*<...>`, because the two are identical in
  compiled metadata. The compiler writes a function pointer type as nothing in a member's documentation ID
  (`M:Ns.T.Invoke(,,)`), so overloads that differ only in their function pointer types share one ID and therefore one
  documentation entry. A `cref` cannot name a function pointer type itself, and a cref written as a raw ID to a method
  outside the documented assembly shows `delegate*` for each of them (`Native.Invoke(delegate*, int)`).
- `virtual`, `override`, `sealed override`, `abstract` and `abstract override` modifiers on methods, properties and
  events. A covariant-return override reads `public override Dog Clone()`, and an override declared `sealed override`
  keeps `sealed` also in a sealed class. Instance interface members and interface implementations carry no modifier;
  C# 11 static abstract and static virtual interface members read `public static abstract TSelf Create()` and
  `public static virtual int Count { get; }`, operators included
  (`public static abstract TSelf operator +(TSelf left, TSelf right)`).
- Generic interfaces and delegates keep the variance of their type parameters
  (`public interface IVariant<in TIn, out TOut>`, `public delegate TOut Factory<out TOut>()`); headings and links name
  them without it (`IVariant<TIn, TOut>`).
- An enum shows its underlying type unless it is `int` (`public enum Color : byte`), and a flags enum is preceded by a
  `[Flags]` line.
- Attributes that are part of the calling contract are shown as in C# source; every other attribute is hidden to keep
  signatures compact. Shown are:
  - the nullable-analysis attributes `AllowNull`, `DisallowNull`, `MaybeNull`, `NotNull`, `MaybeNullWhen`,
    `NotNullWhen`, `NotNullIfNotNull`, `DoesNotReturn`, `DoesNotReturnIf`, `MemberNotNull`, and `MemberNotNullWhen`
    (`bool TryGet(string key, [NotNullWhen(true)] out string? value)`, `[return: NotNullIfNotNull("path")]`, and
    `[MaybeNull]` on a property);
  - the caller-information attributes `CallerMemberName`, `CallerFilePath`, `CallerLineNumber`, and
    `CallerArgumentExpression` (`[CallerMemberName] string member = ""`);
  - `[DllImport(...)]`, rebuilt from the compiled P/Invoke metadata with the library and only the settings that differ
    from the C# defaults (`[DllImport("user32.dll", SetLastError = true)]`), and `[LibraryImport(...)]`;
  - `[Experimental(...)]`, `[EditorBrowsable(EditorBrowsableState.Never)]`, and `[AttributeUsage(...)]` on attribute
    classes;
  - every public attribute class that the documented assembly defines itself, with its arguments. Such an attribute is
    shown on members even when an `--exclude` pattern removes the attribute class's own page. An attribute class in a
    `System` or `System.*` namespace, or in `Microsoft.CodeAnalysis*`, never counts as defined by the documented
    assembly (polyfills of framework attributes are shown only when listed above).

  A type or member attribute stands on its own line before the declaration, after the `[Obsolete]` and `[Flags]` lines
  and before `[SetsRequiredMembers]`; return-value attributes stand on `[return: ...]` lines; parameter attributes are
  written inline before the parameter. Arguments are C# literals: positional arguments first, then named ones, with enum
  members (`EditorBrowsableState.Never`), flag combinations (`AttributeTargets.Method | AttributeTargets.Property`),
  `typeof(List<int>)` and `typeof(Dictionary<,>)`, and arrays (`new int[] { 1, 2 }`). Attributes appear in signatures
  only, never in headings, overview rows, or cross-reference labels. Hidden are the attributes the compiler generates
  (such as `Nullable`, `CompilerGenerated`, and `IsReadOnly`, which the C# syntax of the signature already shows),
  tooling attributes (such as `DebuggerStepThrough`, `ExcludeFromCodeCoverage`, and `SuppressMessage`), and attribute
  classes that the documented assembly does not make public. Attributes written on accessors (other than the null-state
  attributes of a property, which the compiler moves there) and `[field: ...]` attributes are not shown. An attribute
  whose enum argument needs an assembly that cannot be found is left out; supply that assembly with `--reference-paths`.
- `readonly` members of a struct that is not itself `readonly`: `public readonly int Get()`,
  `public int Value { readonly get; set; }`, `public readonly int Length { get; }`, and
  `public readonly event EventHandler? Changed`. The accessors of an auto-implemented property are implicitly
  `readonly`, and compiled metadata cannot tell an explicit `readonly get;` on one apart, so it is not shown.
- `volatile` fields (`public static volatile bool Ready`), and `fixed` size buffers as declared
  (`public fixed byte Data[16]`, with `fixed byte` in the Type cell).
- Constants and default values are valid C# literals of their type: `1.5f`, `1.25m`, `5L`, `7u`, and `9UL` for
  `float`, `decimal`, `long`, `uint`, and `ulong` values (enum values keep their member name or plain number), and a
  `const decimal` field reads `public const decimal Rate = 1.25m`. Line and paragraph separators (`\u2028`, `\u2029`)
  and control characters in string and char literals are escaped.
- `dynamic` wherever the declaration uses it (`public dynamic Echo(dynamic d, List<dynamic> l)`,
  `ref dynamic`, `(int Id, dynamic Value)`, `class Bag : List<dynamic>`), and `nint`/`nuint` for native integers. An
  assembly that targets .NET 7 or later shows every `IntPtr`/`UIntPtr` as `nint`/`nuint`, because there `nint` is just
  the C# keyword for `System.IntPtr` and compiled metadata cannot tell the two spellings apart; an assembly for an
  earlier target shows `nint` only where it was declared. A cref to a member outside the documented assembly shows
  `object` and `IntPtr`, because the cref text cannot carry `dynamic` or `nint`.
- Arrays of arrays list their ranks as C# does, outermost array first: `int[][,]` is an array of two-dimensional
  arrays, also in cref labels.
- A finalizer reads `~Widget()` in its signature, heading, and overview row; its page keeps the name
  `Finalize.md`.
- Property accessors that are not visible at the selected `--visibility` tier are omitted
  (a `private set` or `internal set` does not appear at the default tiers).
- Types from referenced assemblies always appear by their short name (`ExternalBaseClass`, never
  `External.ExternalBaseClass`).
- The `new` modifier is recovered for fields, constants, properties, events, and methods that hide an accessible base
  member, and `where` clauses show `notnull`, `unmanaged`, `struct`, `class`, `class?`, `new()`, nullable type
  constraints, and last the C# 13 anti-constraint `allows ref struct` (`where T : IDisposable, allows ref struct`).
  Compiled metadata does not record some source constructs, so these limits remain: `new` on a member that hides nothing
  cannot be reproduced; `new` is omitted when the base type's assembly is not resolved (use `--reference-paths`) and
  when the hidden member is `internal` in another assembly; and `notnull` is not recoverable from code compiled without
  nullable annotations. When in doubt the tool omits a modifier rather than inventing one.
- Overview rows list parameter names, defaults, nullability and `params`, and prefix non-public
  members with their accessibility (for example `protected OnResized()`) so overloads are
  distinguishable; page headings use the type-only form. The Type and Returns cells of a member that
  returns by reference, and of a `ref` field, start with `ref` or `ref readonly` (`ref readonly int`), as its
  signature does (`public readonly ref readonly int Value` for a field).

### Generic types and navigation

Generic types use escaped headings (`PropertyEditorRegistry\<TEditor\>`), a Type Parameters table taken from
`<typeparam>`, and `where` constraints in signatures. Their file names use brace arity, `Name{arity}` (for example
`PropertyEditorRegistry{1}.md` for `PropertyEditorRegistry<TEditor>` and `KeyedPair{2}.md` for
`KeyedPair<TKey, TValue>`). Braces cannot appear in a C# identifier, so `Foo{1}.md` (for `Foo<T>`) never collides with
`Foo1.md` (for a type named `Foo1`), and `Foo.md`, `Foo{1}.md` and `Foo{2}.md` stay distinct. Overload rows list every
distinct return type (including `void`); the row shows the summary only when every overload has the same summary; when
they differ, or any overload has none, it shows `Overloaded; see the member page.` instead of one overload's summary.
Cross-reference links to an overload include the signature in the link text (`UndoHistory.Transact(string, Action)`) and
end with an anchor to that overload's heading on the shared page. That anchor is the id GitHub gives the heading: when
headings would share an id because their parameter types differ only in punctuation (`Process(int)`, `Process(int[])`,
and `Process(int?)` all give `processint`) or because a parameterless overload's heading reads like the page heading
(`Process()` and `Process`), later ones are numbered in page order (`processint-1`, `processint-2`, `process-1`), so
every link reaches its own overload; other anchors are the plain heading id. `<paramref>`, `<typeparamref>`, and
`<see langword>` render as code spans. A cref to a method of the documented assembly is labeled with its type and then
exactly that method's heading: operator names, `scoped`, `out`, `ref`, `in`, `ref readonly`, `params`, `int?`,
`string?`, and the real type-parameter names, for example
`PdfPageImage.TryExportFile(out PdfExportedImage?, out string?, CancellationToken)` or
`Money.implicit operator double(Money)`. A parameterless method has no empty `()` (`Factory.Create<TResult>`). A cref
that cannot be resolved (a framework or other external method) is labeled from the cref text alone: a by-reference
parameter shows as `ref T` because the exact keyword is not in the cref, `Nullable<T>` shows as `T?`, an operator by its
C# name (`implicit operator double`, `operator checked +`), an explicit interface implementation with its interface in
C# syntax (`Impl.IFoo<int>.Run(int)`, `Shape.implicit IConv<Shape>.operator Shape(int)`) rather than the escaped
`IFoo{System#Int32}#Run` of the cref, and type parameters, whose real names are not in the cref, are numbered across the
enclosing types (outermost first) and then the method: a single type parameter is shown as `T` and several as
`T1`..`Tn`, so each name means one parameter throughout the label (`Box<T1>.Map<T2>(T1, T2)`, and
`Inner<T2>.implicit operator T2(Outer<T1>.Inner<T2>)` for a conversion of the nested `Outer<T>.Inner<U>` to `U`).
Property, field, and event crefs show `Type.Name` without parameters, like their headings; indexer crefs show the
parameter types in brackets, like their headings (`Widget.Item[int]`). A type nested in a
generic type is written with each type's own type arguments, as in C#: a parameter of type `Outer<int>.Inner<string>`
shows exactly that (not `Inner<int, string>`), and its link leads to the `Inner` page. A generic type nested only in
non-generic types keeps its short name (`Inner<string>`). A text-only `<example>` is shown as prose. Namespace pages
start with a breadcrumb back to `api.md`, and `api.md` has a Start here link and a Key Types column. Namespaces, types,
and members (after the constructors) are listed in ordinal order of their names, so upper-case names come before
lower-case ones (`Beta` before `alpha`) and the output is the same on every machine culture. A member is ordered by
the name it is shown with, so an explicit interface implementation such as `IJsonLineInfo.LineNumber` sorts under
`I`, not under its metadata name `MyLib.Json.IJsonLineInfo.LineNumber`. The Types column of `api.md` counts the
types declared directly in each namespace, the same types its namespace page lists; nested types are listed in the
Nested Types section of the type they are nested in and are not counted, and neither are the types of child
namespaces.

Each `<para>` of a doc comment is its own paragraph, separated by a blank line from the text, lists, and code blocks
around it, in summaries, remarks, `**Returns:**` and `**Value:**` text, and examples. Where the text must stay on one
line (table cells such as parameter and exception descriptions, list items, and the one-line summaries of tables and
member lists), the paragraphs are separated by a space.

Names are escaped wherever they appear as Markdown text (headings, breadcrumbs, link labels, and table cells), so
they render exactly as declared: `*`, `` ` ``, `~`, `<`, `>`, `\`, and `$` always get a backslash
(`operator \*(Pair\<int\>\*, V)`), and `_` gets one only at the edge of a word (`\_value`, `\_\_Reset\_\_()`, but
`my_field` unchanged), so a name never turns into emphasis, an HTML tag, or GitHub math. An `&` before a letter or
`#` gets one, so it cannot start a character reference, and so does the first `#` of a trailing run that a heading
would strip as its closing sequence (`a \#`). Array brackets stay as they are (`int[]`). A parameter's default value
is escaped too (`template = "\[a\](b) \&amp;"`): a bracket without a partner (`bracket = "\]"`) and both brackets of
a pair that would form a link get a backslash, so a member's link label in an overview table stays one link.
Escaping adds only backslashes, which GitHub drops from heading ids, so every anchor is the id GitHub gives the
rendered heading. Code blocks and code spans show names unescaped.

Anchors follow GitHub's slug rule for every character. In gradual-disclosure output, the anchors of overload,
combined-member, and operator sections keep the C# identifier characters outside ASCII that GitHub keeps: combining
marks (`Café` written with U+0301), letter numbers (`Ⅻ` becomes `ⅻ`), connector punctuation other than `_` (`x‿y`),
and `İ` (which becomes `i` followed by U+0307). Output generated by earlier versions dropped these characters (and
kept `İ` as it is), so such anchors, and the links to them, changed; the earlier anchors did not match the ids GitHub
gives the headings, so the links did not reach their sections. A later section of the same page can be renumbered
too: the overloads `Ⅻ()` and `Ⅻ(int)` of a method `Ⅻ` now have the anchors `ⅻ-1` and `ⅻint`. Every other anchor is
unchanged.

### Legal File Names

Every generated file and folder name is legal on Windows and Linux, and unique when compared without
regard to case. All names are decided up front by one registry, before any file or link is written; the
complete numbered rules are in `docs/design/api-mark-core/file-naming-rules.md`. In short:

- A name that is already legal is used as written (`Widget.md`).
- Generic types use brace arity: `Foo<T>` is `Foo{1}.md` and `Foo<T1,T2>` is `Foo{2}.md`. Generic methods
  get no arity.
- Explicit interface members keep their type arguments: `IFoo<int>.Get` is `IFoo{int}.Get.md`, and several
  arguments are joined with `-` (`IPair{int-string}.Get.md`). A type argument nested in a generic type is
  flattened in the file name (`IFoo<Outer<int>.Inner<string>>.Get` is `IFoo{Inner{int-string}}.Get.md`), so
  existing file names and links stay the same; headings and signatures show the C# form. Explicitly implemented
  operators get no page of their own; they are on the type's `operators.md` page.
- Illegal or link-hostile characters (`: " | ? * \ /`, control characters, spaces, brackets) become `_`.
  Reserved Windows names (`CON`, `NUL`, `PRN`, `AUX`, `COM1`, `LPT1`, and so on) get a `_` suffix
  (`CON_.md`).
- When two symbols in one folder would get the same name (compared case-insensitively), the symbol whose
  own name is unchanged keeps it, and a namespace beats a type, which beats a member. The other symbol is
  displaced to a transformed name and only as a last resort gets a numeric suffix: `Name.md` and
  `name-2.md`. This covers namespaces that clash with types, case twins, members that clash with the
  reserved `operators` page, and a root namespace named `api`.
- Symbols that are not visible are named as if they were visible, so names do not change when you change
  the visibility filter.

Limitation: a link to a type in an external (mapped) assembly uses that type's predictable name, and is
wrong if the other package had to displace it with a numeric suffix.

### Breadcrumbs

In gradual-disclosure output, every page except `api.md` begins with a breadcrumb line directly under the
heading, such as `[API Reference](../../api.md) › [Namespace](../../Namespace.md) › [Type](../Type.md)`, to
navigate back up the tree.
Single-file output has no breadcrumbs.

### Nested Types

Nested types get their own page in the gradual-disclosure tree and also appear in a
*Nested Types* section on the parent type page. The obsolete and `--exclude` filters apply to nested types exactly as
to top-level ones: an obsolete nested type (unless `--include-obsolete` is passed) or a nested type matched by an
`--exclude` pattern gets no page, no *Nested Types* row, and no single-file section, and neither do the types nested
in it.

### Obsolete Members

Types (including nested types) and members annotated with `[Obsolete]` are excluded from the output by default. Pass
`--include-obsolete` to include them. The signature of each included obsolete type, delegate, enum member, or member
then starts with its `[Obsolete]` attribute as written in source, so the page says that it is obsolete, what to use
instead, and whether using it is an error: `[Obsolete]`, `[Obsolete("Use Next.")]`, `[Obsolete("Gone.", true)]`, or
`[Obsolete("Use Next.", DiagnosticId = "AM0001", UrlFormat = "https://example.com/{0}")]`, with the message escaped
as a C# string literal. Inside a C# 14 extension block the attribute is indented with the member. Other attributes
follow the rules under *Signature Details*; the `[Obsolete]` line always comes first.

The compiler also marks every constructor of a type with `required` members `[Obsolete]` (with the fixed message
"Constructors of types with required members are not supported in this version of your compiler.") so that older
compilers cannot call it. Those constructors are documented normally. A constructor you mark `[Obsolete]` yourself
stays hidden by default, unless your attribute repeats the compiler's exact message with `error: true`.

In the same way, the compiler marks every `ref struct` `[Obsolete]` (with the fixed message "Types with embedded
references are not supported in this version of your compiler."). Ref structs are documented and checked by
`--enforce-docs` normally; a ref struct you mark `[Obsolete]` yourself stays hidden by default, unless your attribute
repeats the compiler's exact message with `error: true`. These compiler markers never appear in a signature.

### Excluding Namespaces and Types

Pass one or more `--exclude <pattern>` flags to omit namespaces and types from
generated documentation, such as ANTLR-generated parser code. Each pattern may
contain `*` as a wildcard matching any sequence of characters and is matched
against both a type's full namespace-qualified name and its containing
namespace. For example, `--exclude "Antlr4.*"` excludes every namespace and
type under `Antlr4`. A nested type is named with `.` between the types, so `--exclude "MyLib.Outer.Inner"` excludes
the nested type `Inner` of `Outer` and every type nested in it. A namespace whose every type is excluded (whether by
`--exclude` or by the visibility/obsolete filters above) does not appear in
any generated index or page.

### Cross-Assembly `<inheritdoc/>` Resolution

A member documented with a bare `<inheritdoc/>` (or an explicit
`<inheritdoc cref="..."/>`) normally inherits its documentation from a base
class, base interface, or overridden member within the *same* assembly being
documented. When the base class or interface instead lives in an externally
referenced assembly — for example a NuGet package dependency — pass one or
more `--reference-paths <path>` flags pointing at that assembly's DLL so
ApiMark can resolve the reference and inherit its documentation too.

For each configured reference path, ApiMark looks for that assembly's XML
documentation file next to the DLL (the same `<name>.xml` convention used for
the primary assembly). If no sibling XML file is found, ApiMark also tries
swapping a `ref`/`lib` path segment (some NuGet packages ship the reference
assembly under a `ref/` folder but the matching XML documentation only under
the corresponding `lib/` folder, or vice versa). If ApiMark still cannot find
documentation for the referenced assembly, or the referenced assembly itself
cannot be resolved for type-hierarchy purposes (for example, because it is
missing from all configured reference paths), the affected `<inheritdoc/>`
elements are left unresolved (no inherited content), exactly as before this
capability existed. When the inherited documentation cannot be found, the member is still counted as
documented by `--enforce-docs` and its description renders as "Inherits documentation from base member.". Pass
`--reference-paths` with the base assembly (and keep its XML documentation file beside it) to render the real text.

A bare `<inheritdoc/>` finds its base member the way C# binds it: an override inherits from the nearest base class
that declares the method, property, or event, however many classes up (an override of `ToString` in `Derived : Base`
inherits from `Object.ToString` when `Base` does not override it), and an implementation of a member of a constructed
generic interface or base class (`Compare(string, string)` implementing `IComparer<string>`) inherits from the
interface's or base class's member (`IComparer<T>.Compare(T, T)`). Interfaces inherited through other interfaces are
searched too: an implementation of `M(string)` in `C : IDerived<string>`, where `IDerived<T> : IBase<T>`, inherits
from `IBase<T>.M(T)`.

Framework members are documented in the XML files of the .NET targeting pack, beside its reference assemblies. To
inherit their documentation (`Object.ToString`, `IComparer<T>.Compare`, `IDisposable.Dispose`), pass the targeting
pack's `System.Runtime.dll`, for example
`<dotnet>/packs/Microsoft.NETCore.App.Ref/<version>/ref/net10.0/System.Runtime.dll`, whose `System.Runtime.xml` is
beside it. The documentation is read from beside the assembly file a base type is actually loaded from, and every
assembly in a reference path's folder can be loaded, so other framework assemblies in that folder resolve too (for
example `INotifyPropertyChanged` from `System.ObjectModel.dll` and `System.ObjectModel.xml`). The implementation
assemblies of the shared runtime (`<dotnet>/shared/Microsoft.NETCore.App/<version>/`) ship no XML documentation, so
passing them inherits nothing. The MSBuild integration passes the project's resolved references, which include the
targeting pack's reference assemblies, automatically.

**Known limitation**: a bare `<inheritdoc/>` that follows a *second* bare
`<inheritdoc/>` hop after resolving into an externally referenced assembly is
not currently supported. A single hop from your primary assembly into an
externally referenced assembly resolves correctly, but if that external
member's own documentation is itself a bare `<inheritdoc/>` pointing at a
further member — even one in the very same external assembly — resolution
stops at that hop and no further content is inherited. If you need
documentation to flow through more than one hop, use an explicit
`<inheritdoc cref="..."/>` at each hop instead of a bare `<inheritdoc/>` —
explicit `cref` targets resolve correctly across any number of hops,
regardless of how many assembly boundaries they cross.

**Known limitation**: a bare `<inheritdoc/>` placed directly on a *type*
declaration (a class, interface, or struct) is not currently resolved,
whether the base type is in the same assembly or an externally referenced
one. Inheritance-chain resolution only builds chain entries for members
(methods, properties, and events) declared within a type, never for the type
declaration itself, so a type documented with only a bare `<inheritdoc/>`
is left unresolved. This is a pre-existing limitation of the whole
inheritdoc chain-building mechanism, not something introduced by
cross-assembly resolution — put the documentation directly on the type, or
use an explicit `<inheritdoc cref="..."/>` targeting the base type instead.

**Note on command-line length**: each entry in `ApiMarkReferencePaths` is
logically a `--reference-paths <path>` pair passed to the `apimark` tool
process. When `ApiMarkReferencePaths` is non-empty, `ApiMarkTask`
automatically writes the harvested paths to a temporary response file (one
argument per line) and passes a single `@<file>` argument in place of the
individual `--reference-paths` pairs, avoiding the OS command-line length
risk for the common (`dotnet`) case regardless of how many reference paths
are configured; the response file is deleted once the child process
completes. `ApiMarkIncludePaths` (C++) is unaffected by this change and
retains the pre-existing, already-accepted command-line-length risk — an
extremely large number of include paths could theoretically approach OS
command-line length limits (for example, roughly 32K characters on Windows).

When ApiMark is invoked via MSBuild, `ApiMarkReferencePaths` is normally
populated automatically from the project's resolved `@(ReferencePath)` items
(see the *MSBuild Properties* section below), so most projects do not need to
set it explicitly.

### Linking to Other Assemblies' Documentation

By default, types from referenced non-System assemblies are listed in an *External Types* table.
If the dependency is also documented with ApiMark, map it with `--external-link`:

```text
apimark dotnet ... --reference-paths path/to/Other.Lib.dll --external-link Other.Lib=../Other.Lib/api
```

Types from `Other.Lib` then render as relative links into that API tree (or into an `http(s)` base
URL) and are removed from the *External Types* table. The mapped assembly's DLL must be found via
`--reference-paths` so its namespace layout is known; otherwise the mapping is ignored. Links are
not verified to exist, and single-file output never emits them. In MSBuild, use
`ApiMarkExternalLinks` with semicolon-separated `Assembly=path` pairs.

A `<see cref="..."/>` to a type (or a member of a type) in a mapped assembly also becomes a link, to that
type's page in the mapped documentation, when the cref's namespace belongs to the mapped assembly. A cref
to an unmapped assembly (including the framework) stays a plain code span. Member crefs link to the type
page, and nested types (including generic nested types) link to their nested page, such as
`Outer/Inner.md` or `Outer{1}/Inner{1}.md`.

### Cross-Reference Linking

A `<see cref="..."/>` or `<seealso cref="..."/>` reference to a type or member
declared in the assembly being documented renders as a real relative Markdown
link to that target's own page, in addition to the existing code-span
styling, whenever the target will actually be emitted under the active
visibility and obsolete-filter settings. A reference whose target is external
to the assembly, filtered out of the generated documentation, or malformed
continues to render as plain code-span text with no link, exactly as it did
before this capability existed. A reference to a constructor renders as its
declaring type's bare name with no code span and no link, also unchanged from
before this capability existed.

This capability applies only to gradual-disclosure output (`--format gradual`,
the default), where each type and member has its own page to link to. In
single-file output (`--format single-file`), every `<see cref>`/`<seealso
cref>` reference always renders as code-span-only text, since relative links
are meaningless inside a single flat document — the same reason parameter
type cells are also rendered as plain text in that mode. The text of the
reference is the same in both formats.

The same rules apply to the `cref` references of the **See also:** line (see *Doc Comments*). A web reference
(`<see href>`, `<seealso href>`, or `<a href>`) is a link in both formats.

## Documentation Coverage Enforcement

ApiMark can enforce that your public API surface (or a broader visibility tier)
carries an XML doc `<summary>`, in addition to generating documentation from
whatever comments exist today. This is opt-in and disabled by default.

Pass `--enforce-docs <tier>` to enable the check, where `<tier>` is one of:

- `Public` — flags public types and members missing a `<summary>`.
- `PublicAndProtected` — flags public and protected types and members.
- `All` — flags every type and member regardless of access modifier, including a static constructor you write
  (reported as `[Undocumented] Method: MyLib.Widget.static Widget()`); the static constructor the compiler adds for
  static field initializers is not checked.

This enforcement tier is independent of `--visibility`, which only controls
what gets emitted into the generated Markdown; you can, for example, generate
`Public`-only documentation while enforcing coverage at the `All` tier to
catch undocumented internal helpers before they become public.

By default, undocumented items are reported to the console but do not fail
the build (`--enforce-docs-severity Warning`, the default). Pass
`--enforce-docs-severity Error` to fail the build (non-zero exit code) when
one or more undocumented items are found:

```text
apimark dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output docs \
  --enforce-docs Public --enforce-docs-severity Error
```

The console report lists every undocumented type or member found, followed by
a summary count, for example:

```text
Documentation coverage check:
  [Undocumented] Type: MyLib.Widgets.Gadget
  [Undocumented] Method: MyLib.Widgets.Gadget.Reset()
Documentation coverage: 2 undocumented of 42 checked.
```

Types and members are excluded from the check exactly as they are excluded
from generated output: obsolete items are skipped unless `--include-obsolete`
is also specified, and `--exclude` patterns apply identically. A type/member
is considered "documented" when it has a non-empty `<summary>` element;
completeness of `<param>`, `<returns>`, or `<exception>` tags is not checked.

An explicit interface implementation is checked when it would be documented at
the enforcement tier, that is, when the interface member it implements is
visible at that tier (see *Members* above). A `<summary>` or an
`<inheritdoc/>` satisfies the check; documentation is not inherited
implicitly. The C# compiler does not warn about an undocumented explicit
implementation (CS1591 skips it, because it is private in metadata), so add
`/// <inheritdoc/>` to the explicit implementations of interfaces such as
`IEnumerable<T>` that the check reports.

The members of C# 14 extension blocks are checked like other members and
reported under the name the compiler's CS1591 warning uses, with the
receiver: `[Undocumented] Method: MyLib.StringExtensions.extension(string).Shout()`.
An extension block itself needs no documentation and is not checked, and
neither are the static methods the compiler generates for the members.

A parameterless constructor that the compiler adds to a class or record
without a constructor of its own is not checked, also when its field and
property initializers use `switch` expressions, lambdas, object
initializers, or other complex expressions, or are under `#line hidden`,
because it has no source line to document (the compiler's CS1591 warning
ignores it too). Detecting it needs the assembly's debug symbols (a PDB file
next to the DLL or embedded in it); without symbols every parameterless
constructor is checked, and an undocumented one is reported. A hand-written
parameterless constructor, including a struct's and a parameterless primary
constructor, is checked, unless the symbols leave nothing to tell it apart
by, which can happen only when it is entirely under `#line hidden` in a
class or record with no visible instance field or property initializers,
calls a base class constructor, and its body directly writes, or takes the
address of, no instance field declared by its own type (taking an address
includes calling a method on a struct-typed field or passing the field by
`ref`; writes to static or inherited fields, or made through a property
setter, a called method or a lambda, do not count). The same rule decides
which constructors get the standard description in the generated Markdown.

`--enforce-docs` and `--enforce-docs-severity` are also available for the
`cpp` and `vhdl` subcommands (see the C++ and VHDL user guides), each with a
scan scoped to what that language's parser understands as a documentable
declaration.

## Doc Comments

ApiMark reads standard C# XML doc comments (`///`).

| Tag | Purpose |
| --- | --- |
| `<summary>` | One-line description shown in index tables and at the top of detail pages |
| `<remarks>` | Extended description rendered below the summary |
| `<param name="...">` | Description for a method, constructor, indexer, or delegate parameter |
| `<returns>` | Description for the return value of a method or delegate |
| `<value>` | Description of the value of a property or indexer, shown as a **Value:** line |
| `<exception cref="...">` | Documents an exception the method or delegate may throw |
| `<example>` | Code example rendered in a fenced code block (see below) |
| `<seealso cref="..."/>`, `<seealso href="..."/>` | Related documentation, listed in a **See also:** line (see below) |
| `<see href="...">`, `<a href="...">` | Rendered as a Markdown link (see below) |
| `<list>` | Bullet, numbered, and table lists rendered as their Markdown equivalents (see below) |
| `<b>`, `<strong>` | Rendered as Markdown **bold** |
| `<i>`, `<em>` | Rendered as Markdown *italic* |
| `<code>` | Rendered as a fenced block (multi-line) or code span (see below) |

Tag details:

- `<summary>`, `<remarks>`, `<returns>`, `<value>`, `<example>`: when a member's documentation holds several of them (a
  partial type documented on more than one part, merged extension blocks, or a tag written twice), all are shown in
  declaration order: as separate paragraphs on detail pages, and (for `<summary>`) joined by a space in index tables
  and lists. Empty ones are skipped.
- `<param>`, `<returns>`, `<exception>` on a delegate: a delegate page lists them in Parameters, Returns, and
  Exceptions sections after its Type Parameters (single-file output: a Parameters table, a **Returns:** line, and an
  Exceptions table, as for a method).
- `<value>`: written as a **Value:** line on a property's or indexer's page or section, where a method shows its
  **Returns:** line.
- `<seealso>`: the `<seealso>` elements written beside `<summary>` are listed, in order, in a **See also:** line that
  closes the description of a type, delegate, extension block, or namespace (before any section heading) and ends a
  member's page or section. A `cref` reads like an inline `<see cref>` (a code span, linked in gradual-disclosure output
  when the target has a page), and an `href` is a link. A `<seealso>` inside the text is shown where it is written.
- `<see href="url">text</see>`, `<seealso href="url">text</seealso>`, and an HTML `<a href="url">text</a>` become the
  link `[text](url)`; without text the URL is the label. Spaces, parentheses, `<`, `>`, `\`, and `|` in the URL are
  percent-encoded so the link stays valid, also in a table cell. Square brackets in the text are escaped, and so is a
  backslash at the end of the text (`a\` reads `[a\\](url)`), so the text cannot end the link early. A
  `cref` wins over an `href` on the same element.
- `<example>`: a `<code lang="xml">` attribute selects the fence language; without it, or with an invalid value, the
  fence uses `csharp`.
- `<list>`: bullet (`type="bullet"`), numbered (`type="number"`), and table (`type="table"`) lists are supported;
  `<item>` `<term>`/`<description>` pairs render as **term** — description.
- `<code>`: the `lang` attribute (or `language` alias) selects the fence language using letters, digits, and `+#-_`;
  without it, or with an invalid value, the fence uses `csharp`.

Doc comment text is written as Markdown (emphasis, lists, links, and code spans you type render as such), with two
exceptions that keep each page's headings and links correct:

- Lines that would render as headings show as text: a line starting with `#` to `######` and a space (also after a
  list or quote marker), and a line of only `---` or `===` directly under text, get a backslash. ApiMark numbers the
  heading ids of every page from the headings it writes, and links to overloads and members on other pages are built
  from those ids before the page is written; a heading in your text would add an id that shifts them. The words are
  kept. Lines inside a fenced code block (also one that opens inside a list item, such as a fence right after `- ` or
  indented to the item's text), in `<c>`, or in `<code>` are never changed. A `---` after a blank line
  stays a horizontal rule, but one directly under a list item shows as text.
- Characters written with XML escapes show as typed: `List&lt;T&gt;` shows as `List<T>` (it is written `List\<T\>`)
  instead of disappearing as an HTML tag, `&lt;h2&gt;` shows as text instead of becoming a heading, and `&amp;amp;`
  shows as `&amp;`. Every `<` and `>` of the text (and of a `<see>` label) is escaped, so raw HTML and `>` block
  quotes cannot be written in doc text. XML elements that are not doc tags, such as `<h2>`, keep only their text.

The space or line break between two inline tags is kept: `<c>a</c> <c>b</c>` shows two code spans separated by a
space, and two `<see>` references written side by side stay apart.

Missing `<summary>` tags render as *No description provided.* in the output, except for a
compiler-generated parameterless constructor, which gets a standard description (see *Members*). Missing
`<param>` descriptions render as *No description provided.* in parameter tables.

## Output Structure

ApiMark supports two output formats selectable via `--format`.

### Gradual Disclosure (default: `--format gradual`)

A hierarchy of Markdown files designed for incremental context loading. Each level
links to the next, as shown below.

![Gradual-disclosure pages: root index, namespace summary, type page, member detail](gradual-disclosure.svg)

| File | Description |
| --- | --- |
| `api.md` | Root index — lists all namespaces with type counts and one-line summaries |
| `{namespace}.md` | Namespace summary — lists all types, enums, aliases, and functions with one-line summaries |
| `{namespace}/{type}.md` | Type page — members grouped by kind with signatures and doc comment details |
| `{namespace}/{alias}.md` | Type alias page — `using` declaration, underlying type, and doc comment |
| `{namespace}/{type}/{member}.md` | Member detail page — full signature, parameters, return value, remarks, example |
| `{namespace}/{type}/{nested-type}.md` | Nested type page — same structure as a top-level type page |
| `{namespace}/{type}/{alias}.md` | Class-scoped type alias page — alias declared inside a class body |

An AI agent can read the root index first, drill into the relevant namespace or type
page, and then read the member detail — consuming only as much context as the task
requires.

### Single File (`--format single-file`)

All content is written to a single `api.md` file using a flat heading hierarchy:

| Level | Content |
| --- | --- |
| H1 | Assembly name |
| H2 | Namespace |
| H3 | Type (with prototype code block and member bullet list) |
| H4 | Individual member (signature, parameters, return value, example) |

Single-file output is best suited for contexts where a complete, linear reference is
preferred over a navigable multi-file tree, such as attaching documentation to a chat
context window.

The levels above are for the default `--depth 1`. `--depth` moves every heading, `--title`
replaces the text of the top heading, `--no-title` leaves the top heading out and moves
every other heading up one level, and `--compact-members` writes the H4 members as anchored
bold entries; see *Single-File Headings* in the *CLI Reference*.

## MSBuild Integration

Add the `DemaConsulting.ApiMark.MSBuild` NuGet package to your `.csproj`:

```xml
<ItemGroup>
  <PackageReference Include="DemaConsulting.ApiMark.MSBuild" Version="x.y.z" />
</ItemGroup>
```

Enable XML documentation generation so ApiMark can read your doc comments:

```xml
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

After the next `dotnet build`, documentation is written to `$(MSBuildProjectDirectory)\api`.

### C#-Specific MSBuild Properties

| Property | Default | Description |
| --- | --- | --- |
| `ApiMarkAssemblyPath` | `$(TargetPath)` | Path to the compiled assembly |
| `ApiMarkXmlDocPath` | `$(DocumentationFile)` | Path to the XML documentation file |
| `ApiMarkVisibility` | `PublicAndProtected` | Visibility filter: `Public`, `PublicAndProtected`, `All` |
| `ApiMarkExternalLinks` | (empty) | `Assembly=path` pairs forwarded as `--external-link` (see below) |
| `ApiMarkIncludeObsolete` | `false` | Include `[Obsolete]` members in generated output |
| `ApiMarkExclude` | (empty) | Wildcard patterns identifying namespaces/types to exclude (see below) |
| `ApiMarkLibraryDescription` | *(unset)* | Optional description for the `api.md` introduction paragraph (see below) |
| `ApiMarkLibraryDescriptionFile` | *(unset)* | Markdown file with that description, such as `README.md` (see below) |
| `ApiMarkReferencePaths` | Auto-populated from `@(ReferencePath)` | Paths to referenced assembly DLLs (see below) |
| `ApiMarkDisableReferencePathsHarvest` | `false` | Set to `true` to disable auto-population (see below) |
| `ApiMarkEnforceDocs` | (unset) | Enforcement visibility tier for documentation-coverage checking (see below) |
| `ApiMarkEnforceDocsSeverity` | `Warning` | Severity when undocumented items are found (see below) |

Property details:

- `ApiMarkExternalLinks`: semicolon-separated `Assembly=path` pairs linking referenced assemblies' types to their
  ApiMark documentation (relative path or `http(s)` URL); forwarded as `--external-link`.
- `ApiMarkExclude`: semicolon-separated wildcard patterns identifying namespaces/types to exclude, e.g.
  `Antlr4.*;MyNamespace.Generated.*`.
- `ApiMarkLibraryDescription`: when set, overrides the assembly's compiled `AssemblyDescriptionAttribute`. Longer
  than 20 lines or 2,000 characters, it gives warning `APIMARK001` (see the *MSBuild* guide).
- `ApiMarkLibraryDescriptionFile`: a Markdown file, relative to the project folder, whose text is the description,
  for example the package README; not together with `ApiMarkLibraryDescription`.
- `ApiMarkNamespaceDocs` (items, not a property): each item's `Include` is a Markdown file, relative to the project
  folder, and its required `Namespace` metadata the namespace whose page text it is; forwarded as `--namespace-doc`.
  It is the Markdown-file way to write a namespace's text, next to the `NamespaceDoc` class (see *Namespaces*).
- `ApiMarkReferencePaths`: semicolon-separated paths to referenced assembly DLLs, used to resolve cross-assembly
  `<inheritdoc/>`. Auto-populated from the project's resolved `@(ReferencePath)` items when not explicitly set; set
  explicitly to a non-empty list to override. When non-empty, `ApiMarkTask` automatically forwards the paths via a
  temporary `@<file>` response file rather than individual `--reference-paths` arguments, avoiding OS command-line
  length limits.
- `ApiMarkDisableReferencePathsHarvest`: set to `true` to disable auto-population of `ApiMarkReferencePaths` from
  `@(ReferencePath)` without providing a replacement list. Needed because MSBuild cannot distinguish "never set" from
  "explicitly set to empty" for a plain property, so setting `ApiMarkReferencePaths=""` alone does not suppress
  auto-harvesting.
- `ApiMarkEnforceDocs`: `Public`, `PublicAndProtected`, or `All`; omitted disables enforcement.
- `ApiMarkEnforceDocsSeverity`: `Warning` (report only) or `Error` (fail the build); only takes effect when
  `ApiMarkEnforceDocs` is also set.

See the *MSBuild Integration* section for common properties (`ApiMarkOutputDir`,
`ApiMarkFormat`, `DisableApiMark`, `ApiMarkPackDocs`) that apply to all project types.

### Configuration Example

```xml
<PropertyGroup>
  <!-- Required: enable XML documentation so ApiMark can read doc comments -->
  <GenerateDocumentationFile>true</GenerateDocumentationFile>

  <!-- Change the output directory -->
  <ApiMarkOutputDir>$(MSBuildProjectDirectory)\docs\api</ApiMarkOutputDir>

  <!-- Include protected members as well as public ones -->
  <ApiMarkVisibility>PublicAndProtected</ApiMarkVisibility>

  <!-- Add a one-line description to api.md (overrides AssemblyDescriptionAttribute) -->
  <ApiMarkLibraryDescription>A fast, reliable serialization library.</ApiMarkLibraryDescription>

  <!-- Or use the package README as the landing text of api.md instead -->
  <!-- <ApiMarkLibraryDescriptionFile>README.md</ApiMarkLibraryDescriptionFile> -->

  <!-- Include the generated api/ folder in the NuGet package -->
  <ApiMarkPackDocs>true</ApiMarkPackDocs>

  <!-- Disable generation entirely (e.g., for test projects) -->
  <DisableApiMark>true</DisableApiMark>
</PropertyGroup>

<ItemGroup>
  <!-- Optional: take the text of a namespace page from a Markdown file instead of a NamespaceDoc class -->
  <ApiMarkNamespaceDocs Include="docs/ns/MyLib.Io.md" Namespace="MyLib.Io" />
</ItemGroup>
```
