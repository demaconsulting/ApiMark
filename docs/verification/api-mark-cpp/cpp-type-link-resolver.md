## CppTypeLinkResolver

### Verification Approach

`CppTypeLinkResolver` is unit-tested in `test/ApiMark.Cpp.Tests/CppTypeLinkResolverTests.cs`
using an `InMemoryMarkdownWriterFactory` substitute and pre-configured known-type
dictionaries. Tests cover: null/whitespace input pass-through, primitive-type
pass-through, `std::` type pass-through, exact qualified-name match, unambiguous
short-name fallback, ambiguous short-name non-link, qualified-reference
disambiguation, external-type tracking, member-pointer class linking, qualifier stripping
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
- An unqualified or relatively qualified name, and the class of a member pointer, is looked up from the scope it is
  written in outward (class, then namespace, then the global namespace last, ignoring the scope's template
  arguments), so `Widget` in `namespace global` links `global::Widget` even when a global `Widget` is known.
- Every returned type text is Markdown-escaped (`*`, `<`, `>`, `[`, `]`, and edge underscores get a
  backslash), with the text around a link escaped on its own; a type without Markdown-significant
  characters is returned as written.
- Primitive and `std::` types are returned without a link and are not added to
  the external-types set.
- A non-std, non-library type whose stripped name carries a non-empty namespace is added
  to the caller's external-types set, and the string is returned without a link.
- A type written with a declarator group (function pointer, array reference, or function pointer returning a template
  specialization) is returned without a link and is not added to the external-types set, even when its base type is
  a known type.
- The class written before each `::*` of a member pointer is linked when it names a known type (relative, fully
  qualified, nested, with template arguments, or inside a declarator group; a relative name shared by several known
  types resolves to the one nearest the page's folder, and a tie gives no link), is escaped as written otherwise, and
  is
  never added to the external-types set; the pointee type of a member pointer without a declarator group is
  resolved like any type. A global qualifier before the class (`int ::ns::Widget::*`) is escaped with the class, is
  never resolved as part of the pointee type, and makes the class match a known type by its exact name only.
- A type written with a global qualifier (`::std::string`, `::acme::Widget`, `::other::Bag<int>`) is resolved
  without the leading `::`: a `std::` type or a primitive is not linked, a known type is linked only by its exact
  name, and an external type is tracked in its namespace without the leading `::`.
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

**Declarator types left unlinked**: Verifies that, with `acme::Box` a known type,
`void (*)(int)`, `int (&)[3]`, `acme::Box<int> (*)(int)`, `Box<(3 > 2)> (*)(int)`, and `other::Bag<int> (*)(int)` are
returned unchanged and that no external type is tracked. Regression test for the garbled External Types row of a
function returning a member pointer (issue #139), and for a declarator type whose base type has template arguments
being linked by that base type. Tested by `CppTypeLinkResolver_Linkify_DeclaratorType_ReturnsUnchangedWithoutTracking`.

**Member-pointer classes linked**: Verifies that, with `ns::Statics`, `ns::Statics::Inner`, `other::Inner`, `ns::Box`,
and `ns::Widget` known types, `int Statics::*`, `int ns::Statics::*`, `int Statics::Inner::*`, `int Inner::*` (from
the folders `ns/Statics` and `other`), `T Box<T>::*`, `void (Statics::*)(int) const`, and
`const ns::Widget Statics::* const` link the class (and the known pointee `Widget`) with the rest escaped as written,
choosing the `Inner` nearest the page's folder, that `int Inner::*` from the root folder, where both are equally near,
is not linked, and that no external type is tracked. Regression test for the
External Types rows with no type and the namespace `int Statics` that splitting a member pointer at its last `::`
gave. Tested by `CppTypeLinkResolver_Linkify_MemberPointerToKnownClass_LinksClassWithoutTracking`.

**Member-pointer classes that are not known**: Verifies that `int Thing::*`, `int acme::Thing::*`, the ambiguous
`int Inner::*`, `int std::pair<int, int>::*`, and the member-function pointer `void (acme::Target::*)(int)` (issue
#139) are returned escaped as written, and that only the external pointee of
`acme::Value Thing::*` is tracked. Tested by
`CppTypeLinkResolver_Linkify_MemberPointerToUnknownClass_TracksOnlyPointee`.

**Member-pointer classes with a global qualifier**: Verifies that, with `ns::Widget` and `ns::Thing` known types,
`int ::Thing::*` is returned escaped as written without linking `ns::Thing`, that `int ::ns::Widget::*`,
`void (::ns::Widget::*)(int)`, and `acme::Value ::ns::Widget::*` link `Widget` with the global qualifier escaped as
written, that `int ::std::pair<int, int>::*` is not linked, and that only the external pointee `acme::Value` is
tracked. Regression test for the pointee `int ::` that gave an External Types row with no type and the namespace
`int` when clang 22 kept the global qualifier. Tested by
`CppTypeLinkResolver_Linkify_MemberPointerWithGlobalQualifier_LinksClassWithoutTracking`.

**Types with a global qualifier**: Verifies that, with `acme::Widget` a known type, `const ::std::string &` and
`::size_t` are returned without a link, that `const ::acme::Widget &` links `Widget`, that `::Widget *` is not linked
to `acme::Widget`, and that `::other::Bag<int>` is tracked as `Bag` in the namespace `other` (not `::other`) as the
only external type. Regression test for `::std::string` tracked in the namespace `::std`. Tested by
`CppTypeLinkResolver_Linkify_GlobalQualifiedType_ResolvesWithoutQualifier`.

**Unqualified name in a namespace named global**: Verifies that, with a global `Widget` (`global-namespace/Widget`)
and `global::Widget` (`global/Widget`) known, `Widget *` written in the scope `global` links `global::Widget`
(`[Widget](Widget.md) \*` from the folder `global`), that `Widget *` written in the global namespace links the
global `Widget`, and that `global::Widget *` links `global::Widget` from the global namespace's folder. Regression
test for the exact plain-name match that linked the global `Widget`. Tested by
`CppTypeLinkResolver_Linkify_UnqualifiedNameInNamespaceNamedGlobal_LinksEnclosingNamespaceType`.

**Innermost scope first**: Verifies that `Widget` links `ns::Outer::Widget` from the scope `ns::Outer`, `ns::Widget`
from `ns::Other`, and the global `Widget` from `other`; that `Outer::Inner` from `ns::Outer` links
`ns::Outer::Inner`; that `Item` from `ns::Box<std::map<int, int>>` links `ns::Box::Item` although `other::Item`
shares its short name; and that `Gadget`, declared in no enclosing scope, links its only known type by short name.
Tested by `CppTypeLinkResolver_Linkify_UnqualifiedName_ResolvesInnermostScopeFirst`.

**Member-pointer class from the enclosing scope**: Verifies that, with a global `Statics` and `ns::Statics` known,
`int Statics::*` from the scope `ns` and `void (Statics::*)(int)` from `ns::Statics` link `ns::Statics`, and
`int Statics::*` from the global namespace links the global `Statics`. Tested by
`CppTypeLinkResolver_Linkify_MemberPointerClass_ResolvesEnclosingScopeBeforeGlobal`.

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
