## CppTypeLinkResolver

### Verification Approach

`CppTypeLinkResolver` is unit-tested in `test/ApiMark.Cpp.Tests/CppTypeLinkResolverTests.cs`
using an `InMemoryMarkdownWriterFactory` substitute and pre-configured known-type
dictionaries. Tests cover: null/whitespace input pass-through, primitive-type
pass-through, `std::` type pass-through, exact qualified-name match, unambiguous
short-name fallback, ambiguous short-name non-link, qualified-reference
disambiguation, external-type tracking, qualifier stripping
(`const`/`volatile`/pointer/reference), template-prefix corruption prevention,
null `knownTypes` constructor rejection, and null `externalTypes` `Linkify`
rejection.

### Test Environment

No external services, network access, or file system access are required. Tests run with
the standard xUnit.net test runner. No clang installation is needed.

### Acceptance Criteria

- An exact qualified-name match in `knownTypes` always produces a Markdown link in the
  returned string.
- An unambiguous short-name reference (only one known type with that unqualified name)
  produces a Markdown link via the short-name fallback.
- An ambiguous short-name reference (two or more known types share the same unqualified
  name) produces plain text and does not produce a link.
- A fully-qualified reference to one of two ambiguously-named types resolves correctly
  via the exact-match path and produces the correct Markdown link.
- Every returned type text is Markdown-escaped (`*`, `<`, `>`, `[`, `]`, and edge underscores get a
  backslash), with the text around a link escaped on its own; a type without Markdown-significant
  characters is returned as written.
- Primitive and `std::` types are returned without a link and are not added to
  the external-types set.
- A non-std, non-library type whose stripped name carries a non-empty namespace is added
  to the caller's external-types set, and the string is returned without a link.
- A type written with a declarator group (function pointer, member pointer into a namespaced class, array reference,
  or function pointer returning a template specialization) is returned without a link and is not added to the
  external-types set, even when its base type is a known type.
- A type whose only parentheses are inside its template arguments (a function type argument or a parenthesized
  comparison) is still linked by its base type.
- Null input returns null; whitespace-only input returns unchanged — neither causes an
  exception or external-type tracking.
- When a type name appears in a template argument position sharing a prefix with the
  resolved type (e.g., `Foo<FooBar>` where `Foo` is a known type), only the actual type
  token is wrapped in a Markdown link and the template argument is left unlinked.
- Leading `const`/`volatile` and trailing pointer/reference qualifiers are stripped from
  the type name before any lookup is performed.
- Constructor throws `ArgumentNullException` when `knownTypes` is null.
- A page key containing a template name or reserved device name is linked using the
  sanitized path (e.g. `ns/Foo<int>` linked from `ns/Aux` yields `../Foo{int}.md`).
- `Linkify` throws `ArgumentNullException` when `externalTypes` is null.

### Test Scenarios

**Declarator types left unlinked**: Verifies that, with `acme::Box` a known type, `void (acme::Target::*)(int)`,
`void (*)(int)`, `int (&)[3]`, `acme::Box<int> (*)(int)`, `Box<(3 > 2)> (*)(int)`, and `other::Bag<int> (*)(int)` are
returned unchanged and that no external type is tracked. Regression test for the garbled External Types row of a
function returning a member pointer (issue #139), and for a declarator type whose base type has template arguments
being linked by that base type. Tested by `CppTypeLinkResolver_Linkify_DeclaratorType_ReturnsUnchangedWithoutTracking`.

**Parentheses inside template arguments**: Verifies that `acme::Box<void (int)>` and `const acme::Box<(3 > 2)> &`
link `Box` and keep the rest as written, that `std::function<void (int)>` is returned unchanged, and that no external
type is tracked. Tested by `CppTypeLinkResolver_Linkify_ParenthesesInTemplateArguments_LinksBaseType`.

**Declarator types with literal template arguments left unlinked**: Verifies that, with `acme::Box` a known type,
`acme::Box<'('> (*)(int)`, `Box<'<'> (*)(double)`, `acme::Box<"a(b"> (*)(int)`, and the external
`other::Bag<'('> (*)(int)` are returned unchanged and that no external type is tracked. Regression test for a
parenthesis or angle bracket inside a literal hiding the declarator group, so the base type was linked or tracked.
Tested by `CppTypeLinkResolver_Linkify_LiteralTemplateArgumentDeclaratorType_ReturnsUnchangedWithoutTracking`.

**Literals inside template arguments**: Verifies that `const acme::Box<')'> &`, `acme::Box<'('>`, and
`acme::Box<"a)b">` link `Box` and keep the rest as written, and that no external type is tracked. Tested by
`CppTypeLinkResolver_Linkify_LiteralTemplateArgument_LinksBaseType`.

**Declarator types with comparison template arguments left unlinked**: Verifies that, with `acme::Box` and
`acme::TBox` known types, `TBox<int[N < 2 ? 1 : 2]> (*)(int)`, `acme::Box<1 < 2> (*)(int)`, `Box<(1 < 2)> (*)(int)`,
and the external `other::Bag<1 < 2> (*)(int)` are returned unchanged and that no external type is tracked. Regression
test for a bracket or an unparenthesized `<` that kept the template arguments open, so the declarator group was taken
for part of an argument. Tested by
`CppTypeLinkResolver_Linkify_ComparisonTemplateArgumentDeclaratorType_ReturnsUnchangedWithoutTracking`.

**Comparisons inside template arguments**: Verifies that `acme::Box<(1 < 2)>`, `acme::Box<Inner<(1 > 2)>>`,
`acme::Box<1 < 2>`, and `TBox<int[N > 1 ? 1 : 2]>` link their base type and keep the rest as written, and that no
external type is tracked. Tested by `CppTypeLinkResolver_Linkify_ComparisonTemplateArgument_LinksBaseType`.

**Illegal page keys are linked with sanitized paths**: Verifies that `Linkify` sanitizes each
segment of the target page key and uses the current folder as already sanitized (never sanitizing
it a second time), so links match the legal files written. Tested by
`CppTypeLinkResolver_Linkify_DisplacedPageKey_EmitsApprovedRelativeLink` and
`CppTypeLinkResolver_Linkify_ApprovedFolder_IsUsedAsIs`.

**Exact qualified match emits a link**: Verifies that when a fully-qualified type name
(e.g. `"ns::Foo"`) exactly matches a key in `knownTypes`, `Linkify` returns a string
containing a Markdown link with the short type name and the resolved relative path.
Tested by `CppTypeLinkResolver_Linkify_ExactQualifiedMatch_EmitsLink`.

**Unambiguous short name emits a link**: Verifies that when only one known type has the
unqualified name being resolved (e.g. `"Bar"` with only `"ns::Bar"` in `knownTypes`),
`Linkify` returns a Markdown link via the short-name fallback path.
Tested by `CppTypeLinkResolver_Linkify_UnambiguousShortName_EmitsLink`.

**Ambiguous short name emits plain text**: Verifies that when two known types share the
same unqualified name (e.g. `"size_type"` is both `"ns::Outer::size_type"` and
`"ns::Other::size_type"`), an unqualified reference produces plain text and no link,
preventing non-deterministic navigation.
Tested by `CppTypeLinkResolver_Linkify_AmbiguousShortName_EmitsPlainText`.

**Qualified reference to ambiguous type emits correct link**: Verifies that a
fully-qualified reference (e.g. `"ns::Outer::size_type"`) still resolves to the correct
page even when two types share the same unqualified name, because the exact-match path
takes precedence over the ambiguous short-name path.
Tested by
`CppTypeLinkResolver_Linkify_QualifiedReferenceToAmbiguousType_EmitsCorrectLink`.

**Primitive type returns unchanged**: Verifies that primitive C++ types such as `int` are
returned as plain text without being tracked as external types. Tested by
`CppTypeLinkResolver_Linkify_PrimitiveType_ReturnsUnchanged`.

**Null input returns null**: Verifies that passing a null type string returns null
without throwing. Tested by `CppTypeLinkResolver_Linkify_NullInput_ReturnsNull`.

**Whitespace input returns unchanged**: Verifies that a whitespace-only string is returned
unchanged. Tested by `CppTypeLinkResolver_Linkify_WhitespaceInput_ReturnsUnchanged`.

**std:: type returns unchanged**: Verifies that `std::` types are returned as plain text
and are not tracked as external types. Tested by
`CppTypeLinkResolver_Linkify_StdType_ReturnsUnchanged`.

**External namespaced type is tracked**: Verifies that a non-std, non-library external type
with a namespace qualifier is added to the caller's external-types set. Tested by
`CppTypeLinkResolver_Linkify_ExternalType_AddsToExternalTypesSet`.

**Qualifiers stripped before lookup**: Verifies that leading `const`/`volatile` and trailing
reference/pointer qualifiers are removed before the base name is looked up. Tested by
`CppTypeLinkResolver_Linkify_QualifiedType_StripsQualifiersBeforeLookup`.

**Template arg prefix not corrupted**: Verifies that when a type name appears as both an
intra-library type (e.g. `Foo`) and a prefix of a template argument (e.g. `FooBar`), only
the actual type token is linked and the template argument is left unchanged. Tested by
`CppTypeLinkResolver_Linkify_QualifiedTypeWithSameNamePrefixInTemplateArg_EmitsLinkWithoutCorruption`.

**Constructor rejects null knownTypes**: Verifies that passing `null` as the `knownTypes`
argument to the constructor throws `ArgumentNullException` immediately. Tested by
`CppTypeLinkResolver_Constructor_NullKnownTypes_ThrowsArgumentNullException`.

**Linkify rejects null externalTypes**: Verifies that passing `null` as the `externalTypes`
argument to `Linkify` throws `ArgumentNullException`. Tested by
`CppTypeLinkResolver_Linkify_NullExternalTypes_ThrowsArgumentNullException`.

**Unlinked types are escaped**: Verifies that `std::vector<int>`, `int **`, and
`const __detail::_Impl &` are returned as `std::vector\<int\>`, `int \*\*`, and
`const \_\_detail::\_Impl &`. Tested by
`CppTypeLinkResolver_Linkify_TemplateAndPointerTypes_ReturnsEscapedText`.

**Text around a link is escaped**: Verifies that `const acme::Box<int *> *` resolved from the folder
`acme` is returned as `const acme::[Box](Box.md)\<int \*\> \*`. Tested by
`CppTypeLinkResolver_Linkify_IntraLibraryTypeWithQualifiers_EscapesAroundLink`.
