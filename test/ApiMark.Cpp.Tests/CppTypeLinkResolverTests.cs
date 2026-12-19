using System.Collections.Generic;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Unit tests for <see cref="CppTypeLinkResolver"/>.</summary>
public class CppTypeLinkResolverTests
{
    /// <summary>
    ///     Validates that an exact qualified-name match in <c>knownTypes</c> produces a Markdown link.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_ExactQualifiedMatch_EmitsLink()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Foo", "ns/Foo" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("ns::Foo", "ns", externalTypes);

        // Assert: exact qualified match produces a link
        Assert.Contains("[Foo]", result, StringComparison.Ordinal);
        Assert.Contains("Foo.md", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the current folder and page keys are used as approved paths and are not
    ///     mapped again, so links into and out of a generic type's folder stay direct.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_ApprovedFolder_IsUsedAsIs()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Foo", "ns/Foo{int}" },
            { "ns::Foo::Inner", "ns/Foo{int}/Inner" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();
        const string folder = "ns/Foo{int}";

        // Act
        var sibling = resolver.Linkify("ns::Foo::Inner", folder, externalTypes);
        var owner = resolver.Linkify("ns::Foo", folder, externalTypes);

        // Assert
        Assert.Equal("ns::Foo::[Inner](Inner.md)", sibling);
        Assert.Equal("ns::[Foo](../Foo{int}.md)", owner);
    }

    /// <summary>
    ///     Validates that approved page keys with displaced names are linked as given.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_DisplacedPageKey_EmitsApprovedRelativeLink()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Foo", "ns/Foo{int}" },
            { "ns::Aux", "ns/Aux-2" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var fromSibling = resolver.Linkify("ns::Foo", "ns/Aux-2", externalTypes);
        var displaced = resolver.Linkify("ns::Aux", "ns", externalTypes);

        // Assert
        Assert.Equal("ns::[Foo](../Foo{int}.md)", fromSibling);
        Assert.Equal("ns::[Aux](Aux-2.md)", displaced);
    }

    /// <summary>
    ///     Validates that an unqualified short-name reference that matches exactly one known type
    ///     produces a Markdown link via the short-name fallback.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_UnambiguousShortName_EmitsLink()
    {
        // Arrange: only one type has the unqualified name "Bar"
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Bar", "ns/Bar" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("Bar", "ns", externalTypes);

        // Assert: unambiguous short name produces a link with correct path; no external type tracked
        Assert.Contains("[Bar]", result, StringComparison.Ordinal);
        Assert.Contains("Bar.md", result, StringComparison.Ordinal);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that when two documented types share the same unqualified name (e.g.
    ///     <c>Outer::size_type</c> and <c>Other::size_type</c>), an unqualified reference to
    ///     <c>size_type</c> does NOT produce a link — the short-name fallback must not return
    ///     a non-deterministic result.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_AmbiguousShortName_EmitsPlainText()
    {
        // Arrange: two types share the unqualified name "size_type"
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Outer::size_type", "ns/Outer/size_type" },
            { "ns::Other::size_type", "ns/Other/size_type" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("size_type", "ns", externalTypes);

        // Assert: ambiguous short name must not produce a link
        Assert.DoesNotContain("[size_type]", result, StringComparison.Ordinal);
        Assert.Equal("size_type", result);
    }

    /// <summary>
    ///     Validates that a fully-qualified reference to one of two ambiguously-named types
    ///     still resolves correctly via the exact-match path.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_QualifiedReferenceToAmbiguousType_EmitsCorrectLink()
    {
        // Arrange: two types share the unqualified name "size_type"
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Outer::size_type", "ns/Outer/size_type" },
            { "ns::Other::size_type", "ns/Other/size_type" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act: use the fully-qualified name to disambiguate
        var result = resolver.Linkify("ns::Outer::size_type", "ns", externalTypes);

        // Assert: qualified reference resolves to the correct page
        Assert.Contains("[size_type]", result, StringComparison.Ordinal);
        Assert.Contains("Outer/size_type.md", result, StringComparison.Ordinal);
    }

    /// <summary>Validates that primitive types are returned unchanged and are not tracked as external types.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_PrimitiveType_ReturnsUnchanged()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("int", string.Empty, externalTypes);

        // Assert
        Assert.Equal("int", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that <c>std::</c> types are returned unchanged and are not tracked as external types.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_StdType_ReturnsUnchanged()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("const std::string &", string.Empty, externalTypes);

        // Assert
        Assert.Equal("const std::string &", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that a null type string is returned unchanged.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_NullInput_ReturnsNull()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(null, string.Empty, externalTypes);

        // Assert
        Assert.Null(result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that a whitespace-only type string is returned unchanged.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_WhitespaceInput_ReturnsUnchanged()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("   ", string.Empty, externalTypes);

        // Assert
        Assert.Equal("   ", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that an external namespaced type is tracked for the External Types section.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_ExternalType_AddsToExternalTypesSet()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("acme::Logger *", string.Empty, externalTypes);

        // Assert
        Assert.Equal(@"acme::Logger \*", result);
        Assert.Single(externalTypes);
        Assert.Equal("Logger", externalTypes.First().TypeString);
        Assert.Equal("acme", externalTypes.First().Namespace);
    }

    /// <summary>
    ///     Validates that a type written with a declarator group (a function pointer, an array reference, or a pointer
    ///     to a function returning a template specialization) is
    ///     returned as written and never linked or tracked as an external type, so no link or External Types row is
    ///     split out of its spelling, even when its base type is a known type with template arguments.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_DeclaratorType_ReturnsUnchangedWithoutTracking()
    {
        // Arrange: Box is a known type, so a base type stripped from a declarator would be linked
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "acme::Box", "acme/Box" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var functionPointer = resolver.Linkify("void (*)(int)", string.Empty, externalTypes);
        var arrayReference = resolver.Linkify("int (&)[3]", string.Empty, externalTypes);
        var templateFunctionPointer = resolver.Linkify("acme::Box<int> (*)(int)", string.Empty, externalTypes);
        var comparisonFunctionPointer = resolver.Linkify("Box<(3 > 2)> (*)(int)", string.Empty, externalTypes);
        var externalTemplateFunctionPointer = resolver.Linkify("other::Bag<int> (*)(int)", string.Empty, externalTypes);

        // Assert
        Assert.Equal(@"void (\*)(int)", functionPointer);
        Assert.Equal(@"int (&)\[3\]", arrayReference);
        Assert.Equal(@"acme::Box\<int\> (\*)(int)", templateFunctionPointer);
        Assert.Equal(@"Box\<(3 \> 2)\> (\*)(int)", comparisonFunctionPointer);
        Assert.Equal(@"other::Bag\<int\> (\*)(int)", externalTemplateFunctionPointer);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that the class of a member pointer is linked when it names a known type, written as clang writes
    ///     it relative to the enclosing scopes, fully qualified, nested, with template arguments, inside a declarator
    ///     group, or after a pointee type that is itself linked, and that no external type is tracked.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_MemberPointerToKnownClass_LinksClassWithoutTracking()
    {
        // Arrange: other::Inner shares the short name Inner, so Inner alone is resolved from the page's folder
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ns::Statics"] = "ns/Statics",
            ["ns::Statics::Inner"] = "ns/Statics/Inner",
            ["other::Inner"] = "other/Inner",
            ["ns::Box"] = "ns/Box",
            ["ns::Widget"] = "ns/Widget",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var relative = resolver.Linkify("int Statics::*", "ns", externalTypes);
        var qualified = resolver.Linkify("int ns::Statics::*", "ns", externalTypes);
        var nested = resolver.Linkify("int Statics::Inner::*", "ns", externalTypes);
        var nestedRelative = resolver.Linkify("int Inner::*", "ns/Statics", externalTypes);
        var otherRelative = resolver.Linkify("int Inner::*", "other", externalTypes);
        var unresolvable = resolver.Linkify("int Inner::*", string.Empty, externalTypes);
        var template = resolver.Linkify("T Box<T>::*", "ns", externalTypes);
        var method = resolver.Linkify("void (Statics::*)(int) const", "ns", externalTypes);
        var knownPointee = resolver.Linkify("const ns::Widget Statics::* const", "ns", externalTypes);

        // Assert
        Assert.Equal(@"int [Statics](Statics.md)::\*", relative);
        Assert.Equal(@"int ns::[Statics](Statics.md)::\*", qualified);
        Assert.Equal(@"int Statics::[Inner](Statics/Inner.md)::\*", nested);
        Assert.Equal(@"int [Inner](Inner.md)::\*", nestedRelative);
        Assert.Equal(@"int [Inner](Inner.md)::\*", otherRelative);
        Assert.Equal(@"int Inner::\*", unresolvable);
        Assert.Equal(@"T [Box](Box.md)\<T\>::\*", template);
        Assert.Equal(@"void ([Statics](Statics.md)::\*)(int) const", method);
        Assert.Equal(@"const ns::[Widget](Widget.md) [Statics](Statics.md)::\* const", knownPointee);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that the class of a member pointer that is not a known type (a foreign class, a namespaced
    ///     external class, also in a member-function pointer, an ambiguous short name, or a <c>std::</c> class) is
    ///     escaped as written and never tracked
    ///     as an external type, so no External Types row with an empty type or a namespace such as <c>int Thing</c>
    ///     is produced, while an external pointee type is still tracked.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_MemberPointerToUnknownClass_TracksOnlyPointee()
    {
        // Arrange: two known types share the short name Inner, so Inner alone is ambiguous
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ns::A::Inner"] = "ns/A/Inner",
            ["ns::B::Inner"] = "ns/B/Inner",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var foreign = resolver.Linkify("int Thing::*", "ns", externalTypes);
        var external = resolver.Linkify("int acme::Thing::*", "ns", externalTypes);
        var ambiguous = resolver.Linkify("int Inner::*", "ns", externalTypes);
        var standard = resolver.Linkify("int std::pair<int, int>::*", "ns", externalTypes);
        var externalPointee = resolver.Linkify("acme::Value Thing::*", "ns", externalTypes);
        var externalMethod = resolver.Linkify("void (acme::Target::*)(int)", string.Empty, externalTypes);

        // Assert
        Assert.Equal(@"int Thing::\*", foreign);
        Assert.Equal(@"int acme::Thing::\*", external);
        Assert.Equal(@"int Inner::\*", ambiguous);
        Assert.Equal(@"int std::pair\<int, int\>::\*", standard);
        Assert.Equal(@"acme::Value Thing::\*", externalPointee);
        Assert.Equal(@"void (acme::Target::\*)(int)", externalMethod);
        Assert.Equal([new CppExternalTypeInfo("Value", "acme")], externalTypes);
    }

    /// <summary>
    ///     Validates that a member pointer whose class is written with a global qualifier, as clang 22 keeps it
    ///     (<c>int ::Thing::*</c>, <c>int ::ns::Widget::*</c>), escapes the qualifier with the class, links a known
    ///     class by its exact name only, and tracks no external type, also inside a declarator group and after an
    ///     external pointee type.
    /// </summary>
    /// <remarks>
    ///     Regression test: the global qualifier was left with the pointee type, so <c>int ::</c> was linked on its own
    ///     and gave an External Types row with no type and the namespace <c>int</c>.
    /// </remarks>
    [Fact]
    public void CppTypeLinkResolver_Linkify_MemberPointerWithGlobalQualifier_LinksClassWithoutTracking()
    {
        // Arrange: ns::Thing shares the short name Thing, but ::Thing names the global class only
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ns::Widget"] = "ns/Widget",
            ["ns::Thing"] = "ns/Thing",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var unknownGlobal = resolver.Linkify("int ::Thing::*", "ns", externalTypes);
        var known = resolver.Linkify("int ::ns::Widget::*", "ns", externalTypes);
        var method = resolver.Linkify("void (::ns::Widget::*)(int)", "ns", externalTypes);
        var standard = resolver.Linkify("int ::std::pair<int, int>::*", "ns", externalTypes);
        var externalPointee = resolver.Linkify("acme::Value ::ns::Widget::*", "ns", externalTypes);

        // Assert
        Assert.Equal(@"int ::Thing::\*", unknownGlobal);
        Assert.Equal(@"int ::ns::[Widget](Widget.md)::\*", known);
        Assert.Equal(@"void (::ns::[Widget](Widget.md)::\*)(int)", method);
        Assert.Equal(@"int ::std::pair\<int, int\>::\*", standard);
        Assert.Equal(@"acme::Value ::ns::[Widget](Widget.md)::\*", externalPointee);
        Assert.Equal([new CppExternalTypeInfo("Value", "acme")], externalTypes);
    }

    /// <summary>
    ///     Validates that a type written with a global qualifier (<c>::std::string</c>, <c>::acme::Widget</c>,
    ///     <c>::other::Bag</c>) is looked up and tracked without it: a <c>std::</c> type stays plain, a known type is
    ///     linked by its exact name only, and an external type is tracked in its namespace, never in <c>::other</c>.
    /// </summary>
    /// <remarks>
    ///     Regression test: the leading <c>::</c> stayed in the name, so <c>::std::string</c> was tracked as an external
    ///     type in the namespace <c>::std</c> and a known type was not linked.
    /// </remarks>
    [Fact]
    public void CppTypeLinkResolver_Linkify_GlobalQualifiedType_ResolvesWithoutQualifier()
    {
        // Arrange: Widget is the short name of acme::Widget, but ::Widget names a global class only
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["acme::Widget"] = "acme/Widget",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var standard = resolver.Linkify("const ::std::string &", "acme", externalTypes);
        var known = resolver.Linkify("const ::acme::Widget &", "acme", externalTypes);
        var globalShortName = resolver.Linkify("::Widget *", "acme", externalTypes);
        var primitive = resolver.Linkify("::size_t", "acme", externalTypes);
        var external = resolver.Linkify("::other::Bag<int>", "acme", externalTypes);

        // Assert
        Assert.Equal("const ::std::string &", standard);
        Assert.Equal("const ::acme::[Widget](Widget.md) &", known);
        Assert.Equal(@"::Widget \*", globalShortName);
        Assert.Equal("::size_t", primitive);
        Assert.Equal(@"::other::Bag\<int\>", external);
        Assert.Equal([new CppExternalTypeInfo("Bag", "other")], externalTypes);
    }

    /// <summary>
    ///     Validates that a parenthesis inside template arguments, as in a function type argument or a parenthesized
    ///     comparison, does not make a type a declarator type, so the base type is still linked.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_ParenthesesInTemplateArguments_LinksBaseType()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "acme::Box", "acme/Box" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var functionArgument = resolver.Linkify("acme::Box<void (int)>", "acme", externalTypes);
        var comparisonArgument = resolver.Linkify("const acme::Box<(3 > 2)> &", "acme", externalTypes);
        var stdFunction = resolver.Linkify("std::function<void (int)>", "acme", externalTypes);

        // Assert
        Assert.Equal(@"acme::[Box](Box.md)\<void (int)\>", functionArgument);
        Assert.Equal(@"const acme::[Box](Box.md)\<(3 \> 2)\> &", comparisonArgument);
        Assert.Equal(@"std::function\<void (int)\>", stdFunction);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a declarator type whose template arguments hold a character literal with a parenthesis or an
    ///     angle bracket is returned as written and never linked or tracked as an external type.
    /// </summary>
    /// <remarks>Regression test: the literal hid the declarator group, so the base type was linked or tracked.</remarks>
    [Fact]
    public void CppTypeLinkResolver_Linkify_LiteralTemplateArgumentDeclaratorType_ReturnsUnchangedWithoutTracking()
    {
        // Arrange: Box is a known type, so a base type stripped from a declarator would be linked
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "acme::Box", "acme/Box" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var openPointer = resolver.Linkify("acme::Box<'('> (*)(int)", "acme", externalTypes);
        var lessPointer = resolver.Linkify("Box<'<'> (*)(double)", "acme", externalTypes);
        var stringPointer = resolver.Linkify("acme::Box<\"a(b\"> (*)(int)", "acme", externalTypes);
        var externalPointer = resolver.Linkify("other::Bag<'('> (*)(int)", string.Empty, externalTypes);

        // Assert
        Assert.Equal(@"acme::Box\<'('\> (\*)(int)", openPointer);
        Assert.Equal(@"Box\<'\<'\> (\*)(double)", lessPointer);
        Assert.Equal(@"acme::Box\<""a(b""\> (\*)(int)", stringPointer);
        Assert.Equal(@"other::Bag\<'('\> (\*)(int)", externalPointer);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a character or string literal holding a parenthesis or an angle bracket inside template
    ///     arguments does not make a type a declarator type, so the base type is still linked.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_LiteralTemplateArgument_LinksBaseType()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "acme::Box", "acme/Box" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var closeReference = resolver.Linkify("const acme::Box<')'> &", "acme", externalTypes);
        var openValue = resolver.Linkify("acme::Box<'('>", "acme", externalTypes);
        var stringValue = resolver.Linkify("acme::Box<\"a)b\">", "acme", externalTypes);

        // Assert
        Assert.Equal(@"const acme::[Box](Box.md)\<')'\> &", closeReference);
        Assert.Equal(@"acme::[Box](Box.md)\<'('\>", openValue);
        Assert.Equal(@"acme::[Box](Box.md)\<""a)b""\>", stringValue);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a declarator type whose template arguments hold a comparison, inside array bounds,
    ///     unparenthesized, or parenthesized, is returned as written and never linked or tracked as an external type.
    /// </summary>
    /// <remarks>
    ///     Regression test: a bracket or an unparenthesized <c>&lt;</c> kept a template-argument list open, so the
    ///     declarator group was taken for part of an argument and the base type was linked.
    /// </remarks>
    [Fact]
    public void CppTypeLinkResolver_Linkify_ComparisonTemplateArgumentDeclaratorType_ReturnsUnchangedWithoutTracking()
    {
        // Arrange: Box and TBox are known types, so a base type stripped from a declarator would be linked
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "acme::Box", "acme/Box" },
            { "acme::TBox", "acme/TBox" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var boundPointer = resolver.Linkify("TBox<int[N < 2 ? 1 : 2]> (*)(int)", "acme", externalTypes);
        var lessPointer = resolver.Linkify("acme::Box<1 < 2> (*)(int)", "acme", externalTypes);
        var parenthesizedPointer = resolver.Linkify("Box<(1 < 2)> (*)(int)", "acme", externalTypes);
        var externalPointer = resolver.Linkify("other::Bag<1 < 2> (*)(int)", string.Empty, externalTypes);

        // Assert
        Assert.Equal(@"TBox\<int\[N \< 2 ? 1 : 2\]\> (\*)(int)", boundPointer);
        Assert.Equal(@"acme::Box\<1 \< 2\> (\*)(int)", lessPointer);
        Assert.Equal(@"Box\<(1 \< 2)\> (\*)(int)", parenthesizedPointer);
        Assert.Equal(@"other::Bag\<1 \< 2\> (\*)(int)", externalPointer);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a comparison inside template arguments, parenthesized, nested, unparenthesized, or inside
    ///     array bounds, does not make a type a declarator type, so the base type is still linked.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_ComparisonTemplateArgument_LinksBaseType()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "acme::Box", "acme/Box" },
            { "acme::TBox", "acme/TBox" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var parenthesized = resolver.Linkify("acme::Box<(1 < 2)>", "acme", externalTypes);
        var nested = resolver.Linkify("acme::Box<Inner<(1 > 2)>>", "acme", externalTypes);
        var unparenthesized = resolver.Linkify("acme::Box<1 < 2>", "acme", externalTypes);
        var bound = resolver.Linkify("TBox<int[N > 1 ? 1 : 2]>", "acme", externalTypes);

        // Assert
        Assert.Equal(@"acme::[Box](Box.md)\<(1 \< 2)\>", parenthesized);
        Assert.Equal(@"acme::[Box](Box.md)\<Inner\<(1 \> 2)\>\>", nested);
        Assert.Equal(@"acme::[Box](Box.md)\<1 \< 2\>", unparenthesized);
        Assert.Equal(@"[TBox](TBox.md)\<int\[N \> 1 ? 1 : 2\]\>", bound);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that leading qualifiers are removed repeatedly before lookup so qualified types still resolve.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_QualifiedType_StripsQualifiersBeforeLookup()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "fixtures::SampleClass", "fixtures/SampleClass" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("volatile const fixtures::SampleClass &", "fixtures", externalTypes);

        // Assert
        Assert.Contains("[SampleClass]", result, StringComparison.Ordinal);
        Assert.Contains("SampleClass.md", result, StringComparison.Ordinal);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that the template-argument prefix corruption prevention algorithm
    ///     links only the actual type token and leaves a sharing-prefix template argument unchanged.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_QualifiedTypeWithSameNamePrefixInTemplateArg_EmitsLinkWithoutCorruption()
    {
        // Arrange: Foo is a known intra-library type; FooBar is a template argument not in knownTypes
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Foo", "ns/Foo" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("ns::Foo<FooBar>", "ns", externalTypes);

        // Assert: "Foo" is linked but "FooBar" is not wrapped in a link
        Assert.Contains("[Foo](", result, StringComparison.Ordinal);
        Assert.DoesNotContain("[FooBar]", result, StringComparison.Ordinal);
        Assert.EndsWith(@"\<FooBar\>", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that Linkify correctly resolves a qualified intra-library type whose
    ///     template argument is also a qualified name sharing the same namespace prefix,
    ///     without corrupting the template argument.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_QualifiedTypeWithQualifiedTemplateArgSharingPrefix_EmitsLinkWithoutCorruption()
    {
        // Arrange: Foo is a known intra-library type; ns::FooBar is a qualified template
        // argument NOT in knownTypes — the old LastIndexOf("::", cppTypeString) approach
        // would find the '::' inside the template arg and corrupt "FooBar" into "[Foo](...)Bar"
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ns::Foo", "ns/Foo" },
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("ns::Foo<ns::FooBar>", "ns", externalTypes);

        // Assert: "Foo" is linked but the template argument "FooBar" is not corrupted
        Assert.Contains("[Foo](", result, StringComparison.Ordinal);
        Assert.DoesNotContain("[FooBar]", result, StringComparison.Ordinal);
        Assert.EndsWith(@"\<ns::FooBar\>", result, StringComparison.Ordinal);
    }

    /// <summary>Validates that the constructor throws when knownTypes is null.</summary>
    [Fact]
    public void CppTypeLinkResolver_Constructor_NullKnownTypes_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentNullException>(() => new CppTypeLinkResolver(null!));
    }

    /// <summary>Validates that Linkify throws when externalTypes is null.</summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_NullExternalTypes_ThrowsArgumentNullException()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => resolver.Linkify("SomeType", string.Empty, null!));
    }

    /// <summary>
    ///     Validates that template, pointer, and edge-underscore types that are not linked are returned as
    ///     Markdown-escaped text, so they render literally in a table cell or paragraph.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_TemplateAndPointerTypes_ReturnsEscapedText()
    {
        // Arrange
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var vector = resolver.Linkify("std::vector<int>", string.Empty, externalTypes);
        var pointer = resolver.Linkify("int **", string.Empty, externalTypes);
        var impl = resolver.Linkify("const __detail::_Impl &", string.Empty, externalTypes);

        // Assert
        Assert.Equal(@"std::vector\<int\>", vector);
        Assert.Equal(@"int \*\*", pointer);
        Assert.Equal(@"const \_\_detail::\_Impl &", impl);
    }

    /// <summary>
    ///     Validates that an intra-library type with qualifiers and template arguments is returned with the
    ///     text around the link escaped and the link itself kept as Markdown.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_IntraLibraryTypeWithQualifiers_EscapesAroundLink()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal) { ["acme::Box"] = "acme/Box" };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var result = resolver.Linkify("const acme::Box<int *> *", "acme", externalTypes);

        // Assert
        Assert.Equal(@"const acme::[Box](Box.md)\<int \*\> \*", result);
    }

    /// <summary>
    ///     Validates that an unqualified type written in a namespace named <c>global</c> links the type of that
    ///     namespace, not the global type of the same name, while the same name written in the global namespace links
    ///     the global type.
    /// </summary>
    /// <remarks>
    ///     Regression test: the global type is known by its plain name, so an exact match on <c>Widget</c> won over
    ///     C++ name lookup and <c>void f(Widget *)</c> in <c>namespace global</c> linked the global <c>Widget</c>.
    /// </remarks>
    [Fact]
    public void CppTypeLinkResolver_Linkify_UnqualifiedNameInNamespaceNamedGlobal_LinksEnclosingNamespaceType()
    {
        // Arrange: a global Widget and a Widget in the namespace named global
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Widget"] = "global-namespace/Widget",
            ["global::Widget"] = "global/Widget",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var inNamespace = resolver.Linkify("Widget *", "global", externalTypes, "global");
        var inGlobalNamespace = resolver.Linkify("Widget *", "global-namespace", externalTypes, string.Empty);
        var qualified = resolver.Linkify("global::Widget *", "global-namespace", externalTypes, string.Empty);

        // Assert
        Assert.Equal(@"[Widget](Widget.md) \*", inNamespace);
        Assert.Equal(@"[Widget](Widget.md) \*", inGlobalNamespace);
        Assert.Equal(@"global::[Widget](../global/Widget.md) \*", qualified);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that an unqualified or relatively qualified type name is looked up from the innermost enclosing
    ///     scope outward (class, then namespace, then the global namespace), that template arguments of the scope are
    ///     ignored, and that a name no enclosing scope declares still uses the unambiguous short-name fallback.
    /// </summary>
    [Fact]
    public void CppTypeLinkResolver_Linkify_UnqualifiedName_ResolvesInnermostScopeFirst()
    {
        // Arrange: Widget in three scopes, Item twice (so its short name alone is ambiguous), Gadget once
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Widget"] = "global-namespace/Widget",
            ["ns::Widget"] = "ns/Widget",
            ["ns::Outer"] = "ns/Outer",
            ["ns::Outer::Widget"] = "ns/Outer/Widget",
            ["ns::Outer::Inner"] = "ns/Outer/Inner",
            ["ns::Box::Item"] = "ns/Box/Item",
            ["other::Item"] = "other/Item",
            ["lib::Gadget"] = "lib/Gadget",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var inClass = resolver.Linkify("Widget", string.Empty, externalTypes, "ns::Outer");
        var inOtherClass = resolver.Linkify("Widget", string.Empty, externalTypes, "ns::Other");
        var inOtherNamespace = resolver.Linkify("Widget", string.Empty, externalTypes, "other");
        var relative = resolver.Linkify("Outer::Inner", string.Empty, externalTypes, "ns::Outer");
        var templateScope = resolver.Linkify("Item", string.Empty, externalTypes, "ns::Box<std::map<int, int>>");
        var shortName = resolver.Linkify("Gadget", string.Empty, externalTypes, "ns");

        // Assert
        Assert.Equal("[Widget](ns/Outer/Widget.md)", inClass);
        Assert.Equal("[Widget](ns/Widget.md)", inOtherClass);
        Assert.Equal("[Widget](global-namespace/Widget.md)", inOtherNamespace);
        Assert.Equal("Outer::[Inner](ns/Outer/Inner.md)", relative);
        Assert.Equal("[Item](ns/Box/Item.md)", templateScope);
        Assert.Equal("[Gadget](lib/Gadget.md)", shortName);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that the class of a member pointer written relative to its scope (<c>int Statics::*</c>) is
    ///     looked up from the enclosing scope outward, so a class of the enclosing namespace wins over a global class
    ///     of the same name, which is linked only from the global namespace.
    /// </summary>
    /// <remarks>
    ///     Regression test: the global class, known by its plain name, was an exact match and won over the class of
    ///     the enclosing namespace.
    /// </remarks>
    [Fact]
    public void CppTypeLinkResolver_Linkify_MemberPointerClass_ResolvesEnclosingScopeBeforeGlobal()
    {
        // Arrange
        var knownTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Statics"] = "global-namespace/Statics",
            ["ns::Statics"] = "ns/Statics",
        };
        var resolver = new CppTypeLinkResolver(knownTypes);
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        var inNamespace = resolver.Linkify("int Statics::*", string.Empty, externalTypes, "ns");
        var inClass = resolver.Linkify("void (Statics::*)(int)", string.Empty, externalTypes, "ns::Statics");
        var inGlobalNamespace = resolver.Linkify("int Statics::*", string.Empty, externalTypes, string.Empty);

        // Assert
        Assert.Equal(@"int [Statics](ns/Statics.md)::\*", inNamespace);
        Assert.Equal(@"void ([Statics](ns/Statics.md)::\*)(int)", inClass);
        Assert.Equal(@"int [Statics](global-namespace/Statics.md)::\*", inGlobalNamespace);
        Assert.Empty(externalTypes);
    }
}
