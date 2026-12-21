// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.Cpp.CppAst;

/// <summary>Specifies the access level of a C++ class member.</summary>
/// <remarks>
///     The CppAstModel record and enum types are immutable value objects populated by
///     <see cref="ClangAstParser"/> and then shared across the emitters. They are safe for
///     concurrent read access after construction because their exposed state does not mutate.
/// </remarks>
public enum CppAccessibility
{
    /// <summary>The member is publicly accessible.</summary>
    Public,

    /// <summary>The member is accessible to derived classes.</summary>
    Protected,

    /// <summary>The member is accessible only within the declaring class.</summary>
    Private,
}

/// <summary>Records the source file and line where a C++ declaration appears.</summary>
/// <param name="File">Absolute path to the source file.</param>
/// <param name="Line">One-based line number within the source file.</param>
public record CppSourceLocation(string File, int Line);

/// <summary>Holds a parameter name and its documentation text extracted from a Doxygen comment.</summary>
/// <param name="Name">The exact parameter name as it appears in the function signature.</param>
/// <param name="Description">The trimmed, normalized description text from the corresponding <c>@param</c> tag.</param>
public record CppParamDoc(string Name, string Description)
{
    /// <summary>
    ///     Gets the direction of a parameter written with <c>@param[in]</c>, <c>@param[out]</c>, or
    ///     <c>@param[in,out]</c>: <c>in</c>, <c>out</c>, or <c>in,out</c>; <see langword="null"/> when none is written.
    /// </summary>
    public string? Direction { get; init; }
}

/// <summary>
///     An example code block of a Doxygen comment: a <c>@code</c>/<c>@endcode</c> block, or a Markdown fenced or indented
///     code block.
/// </summary>
/// <param name="Code">The code, with the comment decoration removed and its indentation kept.</param>
/// <param name="Language">
///     The sanitized fenced-code language (from <c>@code{.lang}</c> or the info string of a Markdown fence), or
///     <c>cpp</c> when no valid language was given.
/// </param>
public record CppCodeExample(string Code, string Language);

/// <summary>
///     A labeled block of a Doxygen comment, such as a <c>@note</c>, <c>@warning</c>, <c>@pre</c>, or titled
///     <c>@par</c> block, rendered as a <c>&gt; **Label:** text</c> admonition.
/// </summary>
/// <param name="Label">
///     The display label, such as <c>Note</c>, <c>Warning</c>, <c>Precondition</c>, or the title of a
///     <c>@par</c> block. Never empty.
/// </param>
/// <param name="Text">The normalized one-line block text, as Markdown.</param>
public record CppDocSection(string Label, string Text);

/// <summary>
///     Holds the structured documentation extracted from a Doxygen comment block attached
///     to a C++ declaration.
/// </summary>
/// <remarks>
///     All text fields are pre-normalized: leading and trailing whitespace has been removed
///     and embedded newlines have been collapsed to single spaces where appropriate.
///     <see langword="null"/> means no documentation was found for that slot, and an empty
///     list means no entry of that kind was found. Text is Markdown: inline markup of the
///     comment (emphasis, code, links, references, formulas) is already converted, Markdown written in the comment is
///     kept, and outside code only <c>&lt;</c>, <c>&gt;</c>, a stray <c>&amp;</c>, and heading syntax are escaped.
/// </remarks>
/// <param name="Summary">
///     The brief description from <c>@brief</c>, or the first plain paragraph when
///     <c>@brief</c> is absent.
/// </param>
/// <param name="Details">
///     The detailed description: every paragraph after the summary, the text of <c>@details</c>,
///     <c>@remarks</c>, and <c>@remark</c> blocks, and untitled <c>@par</c> blocks, in source order,
///     separated by blank lines. Markdown list items keep their own lines.
/// </param>
/// <param name="Params">One entry for each <c>@param</c> tag found on the declaration.</param>
/// <param name="Returns">Return description from a <c>@return</c>, <c>@returns</c>, or <c>@result</c> tag.</param>
public record CppDocComment(
    string? Summary,
    string? Details,
    IReadOnlyList<CppParamDoc> Params,
    string? Returns)
{
    /// <summary>
    ///     Gets the example code of each <c>@code</c>/<c>@endcode</c> block and each Markdown fenced or indented code block,
    ///     in source order; empty when there is none.
    /// </summary>
    public IReadOnlyList<CppCodeExample> Examples { get; init; } = [];

    /// <summary>Gets one entry for each <c>@tparam</c> tag found on the declaration.</summary>
    public IReadOnlyList<CppParamDoc> TemplateParams { get; init; } = [];

    /// <summary>
    ///     Gets one entry for each <c>@throws</c>, <c>@throw</c>, or <c>@exception</c> tag, in source order:
    ///     <see cref="CppParamDoc.Name"/> is the exception type as written and
    ///     <see cref="CppParamDoc.Description"/> the condition (may be empty).
    /// </summary>
    public IReadOnlyList<CppParamDoc> Exceptions { get; init; } = [];

    /// <summary>
    ///     Gets one entry for each <c>@retval</c> tag, in source order: <see cref="CppParamDoc.Name"/> is the
    ///     value as written and <see cref="CppParamDoc.Description"/> its meaning (may be empty).
    /// </summary>
    public IReadOnlyList<CppParamDoc> ReturnValues { get; init; } = [];

    /// <summary>Gets the text of each <c>@see</c> or <c>@sa</c> tag, in source order.</summary>
    public IReadOnlyList<string> SeeAlso { get; init; } = [];

    /// <summary>
    ///     Gets the labeled blocks (<c>@note</c>, <c>@warning</c>, <c>@pre</c>, <c>@post</c>, <c>@deprecated</c>,
    ///     a titled <c>@par</c>, and the other admonition commands), in source order.
    /// </summary>
    public IReadOnlyList<CppDocSection> Sections { get; init; } = [];
}

/// <summary>Names a base type in a C++ class inheritance list.</summary>
/// <remarks>
///     The base is shown in the class declaration line as written in the header, so the access, <c>virtual</c>, and
///     pack expansion are kept as declared: a base of a <c>struct</c> written without an access specifier
///     (<c>struct Crtp : Base&lt;Crtp&gt;</c>) has no <see cref="Access"/> and is not shown as <c>public</c>.
/// </remarks>
/// <param name="Name">
///     The display name of the base type as clang reports it in <c>type.qualType</c>,
///     e.g. <c>"Shape"</c> or <c>"std::enable_shared_from_this&lt;Foo&gt;"</c>; the pattern of a pack
///     expansion (<c>"Bs"</c> for <c>Bs...</c>) without the ellipsis.
/// </param>
public record CppBaseType(string Name)
{
    /// <summary>
    ///     Gets the access specifier written for the base (<c>public</c>, <c>protected</c>, or <c>private</c>), or
    ///     <see langword="null"/> when none is written and the default access of the class key applies.
    /// </summary>
    public string? Access { get; init; }

    /// <summary>Gets a value indicating whether the base is declared <c>virtual</c>.</summary>
    public bool IsVirtual { get; init; }

    /// <summary>Gets a value indicating whether the base is a pack expansion (<c>Bs...</c>).</summary>
    public bool IsPackExpansion { get; init; }
}

/// <summary>
///     Describes a single template parameter of a class, function, alias, variable, or concept template.
/// </summary>
/// <param name="Name">
///     The parameter name as declared, e.g. <c>"T"</c> or <c>"N"</c>; empty for an unnamed parameter
///     (<c>template &lt;typename, int = 0&gt;</c>), which is kept so the template header stays complete.
/// </param>
public record CppTemplateParam(string Name)
{
    /// <summary>
    ///     Gets the parameter as written in the header with whitespace runs collapsed, including its kind,
    ///     constraint, pack ellipsis, and default (e.g. <c>"std::integral I = int"</c>, <c>"typename... Ts"</c>,
    ///     <c>"template &lt;typename&gt; class C = Box"</c>), or <see langword="null"/> when unknown; the
    ///     template header then shows <c>typename</c> and the name.
    /// </summary>
    public string? Declaration { get; init; }

    /// <summary>Gets a value indicating whether the parameter is a parameter pack.</summary>
    public bool IsPack { get; init; }
}

/// <summary>Represents a single enumerator constant declared inside a C++ enum.</summary>
/// <param name="Name">The enumerator name, e.g. <c>"Active"</c>.</param>
/// <param name="Doc">Doxygen documentation attached to this value, or <see langword="null"/> when absent.</param>
public record CppEnumValue(string Name, CppDocComment? Doc)
{
    /// <summary>
    ///     Gets the initializer of the enumerator as written in the header, on one line (e.g. <c>"0x10"</c> for
    ///     <c>On = 0x10</c>, <c>"1u &lt;&lt; 0"</c>); the value clang computed when the text cannot be read from the
    ///     header; <c>"/* ... */"</c> when it is longer than 64 characters; or <see langword="null"/> when the
    ///     enumerator has no initializer (its value follows from the previous one).
    /// </summary>
    public string? Initializer { get; init; }
}

/// <summary>Represents a single parameter in a C++ function or method signature.</summary>
/// <param name="Name">The parameter name as declared in the header.</param>
/// <param name="TypeName">
///     The parameter type as clang reports it in <c>type.qualType</c>,
///     e.g. <c>"const std::string &amp;"</c>.
/// </param>
/// <param name="DefaultValue">
///     The default argument as written in the header, on one line (e.g. <c>"0U"</c>, <c>"nullptr"</c>,
///     <c>"std::map&lt;int, int&gt;{}"</c>, <c>"FIXTURE_SCALE(2)"</c>); a literal rendering of the value when the
///     text cannot be read from the header (for example when the <c>=</c> itself comes from a macro);
///     <c>"/* ... */"</c> when the default is longer than 64 characters or cannot be represented; or
///     <see langword="null"/> when no default is declared. A parameter with a default is never shown as required.
/// </param>
public record CppParameter(string Name, string TypeName, string? DefaultValue = null)
{
    /// <summary>
    ///     Gets a value indicating whether the parameter is a C++23 explicit object parameter, declared with
    ///     <c>this</c> (<c>auto &amp;&amp;get(this Self &amp;&amp;self)</c>), which binds the object the member is called on
    ///     rather than an argument.
    /// </summary>
    public bool IsExplicitObject { get; init; }
}

/// <summary>Represents a field (data member) of a C++ class or struct.</summary>
/// <param name="Name">The field name.</param>
/// <param name="TypeName">
///     The field type as clang reports it in <c>type.qualType</c>, or the placeholder type as written
///     (<c>auto</c>) for a static data member declared with one.
/// </param>
/// <param name="Accessibility">The access level of the field.</param>
/// <param name="IsStatic">
///     <see langword="true"/> when the field is a static class member variable.
/// </param>
/// <param name="IsDeprecated">
///     <see langword="true"/> when the field carries a <c>[[deprecated]]</c> attribute.
/// </param>
/// <param name="Location">Source location of the field declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this field, or <see langword="null"/> when absent.</param>
/// <param name="Value">
///     The initializer as display text: a single simple literal (integer, floating-point, character, boolean, or
///     string) as written in the header (<c>"0x10"</c>, <c>"3.14159"</c>, <c>"\"default\""</c>) on a
///     <c>constexpr</c> or <c>constinit</c> member, or the whole initializer as written on a member declared with a
///     placeholder type (<c>auto</c>). Is <see langword="null"/> for computed expressions (e.g. <c>2 * 21</c>) of a
///     member with a declared type, non-constant members, and members with no initializer.
/// </param>
public record CppField(
    string Name,
    string TypeName,
    CppAccessibility Accessibility,
    bool IsStatic,
    bool IsDeprecated,
    CppSourceLocation? Location,
    CppDocComment? Doc,
    string? Value = null)
{
    /// <summary>Gets a value indicating whether the static data member is declared with the <c>constexpr</c> specifier.</summary>
    /// <remarks>
    ///     A signature then shows <c>constexpr</c> and drops the top-level <c>const</c> it implies from
    ///     <see cref="TypeName"/>. Only a written <c>constexpr</c> counts; one a macro produces is not seen.
    /// </remarks>
    public bool IsConstexpr { get; init; }

    /// <summary>Gets a value indicating whether the static data member is declared with the <c>inline</c> specifier.</summary>
    /// <remarks>A <c>static constexpr</c> data member is implicitly inline, but only a written <c>inline</c> counts.</remarks>
    public bool IsInline { get; init; }

    /// <summary>Gets a value indicating whether the data member is declared <c>mutable</c>.</summary>
    public bool IsMutable { get; init; }

    /// <summary>Gets a value indicating whether the static data member is declared with the C++20 <c>constinit</c> specifier.</summary>
    public bool IsConstinit { get; init; }

    /// <summary>Gets a value indicating whether the static data member has thread storage duration (<c>thread_local</c>).</summary>
    public bool IsThreadLocal { get; init; }

    /// <summary>
    ///     Gets the width of a bit-field as written on one line (<c>3</c>, <c>2 + 1</c>), or <see langword="null"/>
    ///     when the member is not a bit-field.
    /// </summary>
    public string? BitWidth { get; init; }

    /// <summary>
    ///     Gets the standard attributes of the data member without brackets, in source order (<c>maybe_unused</c>,
    ///     <c>deprecated("use y")</c>); empty when there are none.
    /// </summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>
    ///     Gets the message of the data member's <c>deprecated</c> attribute, empty when the attribute has none, or
    ///     <see langword="null"/> when the member has no such attribute.
    /// </summary>
    public string? DeprecationMessage { get; init; }
}

/// <summary>Represents a method, constructor, or free function in the C++ AST.</summary>
/// <remarks>
///     Both class members (methods, constructors) and namespace-level free functions
///     use this record. Callers can distinguish them by checking
///     <see cref="IsConstructor"/> and the enclosing <see cref="CppClass"/> or
///     <see cref="CppNamespaceDecl"/>.
/// </remarks>
/// <param name="Name">
///     The function or method name. For a conversion function it is <c>operator</c> followed by the conversion
///     type as declared, with the template parameter and alias names written in the header (<c>"operator T *"</c>,
///     <c>"operator size_type"</c>), or with its placeholder for a deduced one (<c>"operator auto"</c>).
/// </param>
/// <param name="ReturnTypeName">
///     The return type as an abstract declarator, the way clang spells a type: <c>"int"</c>,
///     <c>"const char *"</c>, <c>"void (*)(int)"</c> for a function returning a function pointer, or
///     <c>"int (&amp;)[3]"</c> for one returning a reference to an array. For a declaration with a trailing
///     return type (see <see cref="HasTrailingReturn"/>) it is the declared trailing type, not <c>auto</c>.
///     For a declared placeholder return type it is the placeholder as written (<c>"auto"</c>,
///     <c>"decltype(auto)"</c>, <c>"const auto &amp;"</c>), not the type clang deduced from the body.
///     For constructors this is always <c>"void"</c>; for a conversion function it is the conversion type.
/// </param>
/// <param name="Parameters">Ordered list of declared parameters (excludes the implicit variadic <c>...</c>).</param>
/// <param name="Accessibility">The access level; always <see cref="CppAccessibility.Public"/> for free functions.</param>
/// <param name="IsStatic"><see langword="true"/> when the method has the <c>static</c> storage class.</param>
/// <param name="IsVirtual">
///     <see langword="true"/> when the method is declared with the <c>virtual</c> keyword (an override that does
///     not repeat the keyword is <see langword="false"/>; see <see cref="IsOverride"/>).
/// </param>
/// <param name="IsConstructor"><see langword="true"/> when the declaration is a constructor.</param>
/// <param name="IsVariadic"><see langword="true"/> when the function is variadic (ends with <c>...</c>).</param>
/// <param name="IsDeprecated">
///     <see langword="true"/> when the function carries a <c>[[deprecated]]</c> attribute.
/// </param>
/// <param name="IsDeleted">
///     <see langword="true"/> when the function is declared <c>= delete</c>, explicitly forbidding its use.
/// </param>
/// <param name="Location">Source location of the declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this function, or <see langword="null"/> when absent.</param>
public record CppFunction(
    string Name,
    string ReturnTypeName,
    IReadOnlyList<CppParameter> Parameters,
    CppAccessibility Accessibility,
    bool IsStatic,
    bool IsVirtual,
    bool IsConstructor,
    bool IsVariadic,
    bool IsDeprecated,
    bool IsDeleted,
    CppSourceLocation? Location,
    CppDocComment? Doc)
{
    /// <summary>
    ///     Gets the template parameters of a function template: a free function template, a member
    ///     function template, or a constructor or conversion template; empty otherwise.
    /// </summary>
    public IReadOnlyList<CppTemplateParam> TemplateParams { get; init; } = [];

    /// <summary>
    ///     Gets the cv-qualifiers, ref-qualifier, and exception specification written after the parameter
    ///     list, as clang spells them, such as <c>"const"</c>, <c>"const noexcept"</c>, <c>"&amp;&amp;"</c>,
    ///     <c>"const &amp;"</c>, <c>"noexcept(sizeof(int) == 4)"</c>, or <c>"throw()"</c>; empty when there are none.
    /// </summary>
    /// <remarks>
    ///     They are part of the function type, so a signature shows them right after the parameter list (inside
    ///     the declarator of a function that returns a function pointer). Calling conventions and other
    ///     <c>__attribute__((...))</c> spellings are never included, because a caller never writes them.
    /// </remarks>
    public string Qualifiers { get; init; } = string.Empty;

    /// <summary>
    ///     Gets a value indicating whether the function is declared with a trailing return type
    ///     (<c>auto f(int) -&gt; R</c>); <see cref="ReturnTypeName"/> then holds <c>R</c>.
    /// </summary>
    /// <remarks>
    ///     A signature shows such a declaration in the trailing form, as written, because the trailing type may
    ///     name the parameters (<c>-&gt; decltype(x + 1)</c>) and cannot always move to the front.
    /// </remarks>
    public bool HasTrailingReturn { get; init; }

    /// <summary>Gets a value indicating whether the member function is declared with the <c>override</c> specifier.</summary>
    public bool IsOverride { get; init; }

    /// <summary>Gets a value indicating whether the member function is declared with the <c>final</c> specifier.</summary>
    public bool IsFinal { get; init; }

    /// <summary>Gets a value indicating whether the member function is a pure virtual function (declared <c>= 0</c>).</summary>
    public bool IsPure { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the member is a conversion function (<c>operator bool() const</c>), which
    ///     a signature writes without a return type because the conversion type is part of its name.
    /// </summary>
    public bool IsConversion { get; init; }

    /// <summary>
    ///     Gets the explicit specifier of a constructor, constructor template, conversion function, or conversion
    ///     template as written: <c>"explicit"</c>, or <c>"explicit(expression)"</c> for a C++20 conditional one
    ///     (such as <c>"explicit(sizeof(T) &gt; 4)"</c>, also <c>"explicit(true)"</c> and <c>"explicit(false)"</c>);
    ///     empty when none is declared.
    /// </summary>
    /// <remarks>
    ///     It tells callers whether the constructor or conversion takes part in implicit conversions, so a signature
    ///     shows it first, as declared. The expression is on one line; a condition whose lines cannot be joined
    ///     (a line comment or preprocessor line inside) is <c>"explicit(/* ... */)"</c>. An <c>explicit</c> that a
    ///     macro produces is not seen and leaves this empty.
    /// </remarks>
    public string ExplicitSpecifier { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the function is declared with the <c>inline</c> specifier.</summary>
    /// <remarks>A function defined in its class body is implicitly inline, but only a written <c>inline</c> counts.</remarks>
    public bool IsInline { get; init; }

    /// <summary>Gets a value indicating whether the function is declared with the <c>constexpr</c> specifier.</summary>
    /// <remarks>
    ///     Only a written <c>constexpr</c> counts: a defaulted special member or comparison that is implicitly
    ///     <c>constexpr</c> (<c>Widget() = default;</c>) is not marked. A <c>constexpr</c> that a macro produces is not
    ///     seen.
    /// </remarks>
    public bool IsConstexpr { get; init; }

    /// <summary>Gets a value indicating whether the function is declared with the C++20 <c>consteval</c> specifier.</summary>
    /// <remarks>
    ///     Only a written <c>consteval</c> counts, not a <c>constexpr</c> function template that becomes an immediate
    ///     function because it calls one.
    /// </remarks>
    public bool IsConsteval { get; init; }

    /// <summary>Gets a value indicating whether the function is explicitly defaulted (declared <c>= default</c>).</summary>
    public bool IsDefaulted { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the function is an explicit specialization of a function template
    ///     (<c>template &lt;&gt; const int &amp;max_of&lt;int&gt;(const int &amp;a, const int &amp;b)</c>), so its
    ///     template header is <c>template &lt;&gt;</c>.
    /// </summary>
    public bool IsSpecialization { get; init; }

    /// <summary>
    ///     Gets the template argument list written after the name of an explicit specialization, with whitespace runs
    ///     collapsed (<c>&lt;int&gt;</c>), clang's arguments when the text cannot be read, or <see langword="null"/> when
    ///     none is written (the arguments are deduced) or the function is not a specialization.
    /// </summary>
    public string? TemplateArguments { get; init; }

    /// <summary>
    ///     Gets the constraint of the requires-clause after the template header of a function template, as written
    ///     on one line (<c>std::copyable&lt;T&gt;</c> for <c>template &lt;typename T&gt; requires std::copyable&lt;T&gt;</c>),
    ///     or <see langword="null"/> when there is none.
    /// </summary>
    public string? RequiresClause { get; init; }

    /// <summary>
    ///     Gets the constraint of the trailing requires-clause after the declarator, as written on one line
    ///     (<c>(sizeof(T) &gt; 1)</c> for <c>void sink(T) requires (sizeof(T) &gt; 1)</c>), or <see langword="null"/>
    ///     when there is none.
    /// </summary>
    public string? TrailingRequiresClause { get; init; }

    /// <summary>
    ///     Gets the standard attributes of the function without brackets, in source order (<c>nodiscard</c>,
    ///     <c>nodiscard("why")</c>, <c>noreturn</c>, <c>deprecated("use g")</c>); empty when there are none.
    /// </summary>
    /// <remarks>
    ///     An attribute spelled another way (<c>__attribute__((warn_unused_result))</c>) is the standard attribute
    ///     with the same meaning (<c>nodiscard</c>).
    /// </remarks>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>
    ///     Gets the message of the function's <c>deprecated</c> attribute, empty when the attribute has none, or
    ///     <see langword="null"/> when the function has no such attribute.
    /// </summary>
    public string? DeprecationMessage { get; init; }
}

/// <summary>Represents a C++ class or struct declaration.</summary>
/// <remarks>
///     Template classes carry their type parameters in <see cref="TemplateParams"/>; non-template
///     classes have an empty list. <see cref="Members"/> contains all constructors and methods;
///     callers use <see cref="CppFunction.IsConstructor"/> to distinguish them.
///     <see cref="NestedClasses"/> holds any public nested class or struct declarations found
///     inside the class body. <see cref="TypeAliases"/> holds any public <c>using</c> type alias
///     declarations scoped to this class, including the base types a using-declaration names.
///     Constructors a class inherits (<c>using Base::Base;</c>) are among its <see cref="Members"/>.
/// </remarks>
/// <param name="Name">The unqualified class name.</param>
/// <param name="BaseTypes">Direct base classes, in declaration order.</param>
/// <param name="TemplateParams">Template type parameters; empty for non-template classes.</param>
/// <param name="Members">All constructors and methods declared in the class body, in declaration order.</param>
/// <param name="Fields">All data member fields declared in the class body, in declaration order.</param>
/// <param name="NestedClasses">
///     Public nested class and struct declarations found inside the class body, in declaration order.
///     Empty when no nested classes are present.
/// </param>
/// <param name="TypeAliases">
///     Public <c>using</c> type alias declarations scoped to this class, in declaration order.
///     Empty when no class-scoped aliases are present.
/// </param>
/// <param name="IsDeprecated">
///     <see langword="true"/> when the class carries a <c>[[deprecated]]</c> attribute.
/// </param>
/// <param name="IsFinal">
///     <see langword="true"/> when the class is marked <c>final</c> and cannot be used as a base class.
/// </param>
/// <param name="Location">Source location of the class declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this class, or <see langword="null"/> when absent.</param>
public record CppClass(
    string Name,
    IReadOnlyList<CppBaseType> BaseTypes,
    IReadOnlyList<CppTemplateParam> TemplateParams,
    IReadOnlyList<CppFunction> Members,
    IReadOnlyList<CppField> Fields,
    IReadOnlyList<CppClass> NestedClasses,
    IReadOnlyList<CppTypeAlias> TypeAliases,
    bool IsDeprecated,
    bool IsFinal,
    CppSourceLocation? Location,
    CppDocComment? Doc)
{
    /// <summary>Gets the public enums declared inside the class body, in declaration order.</summary>
    public IReadOnlyList<CppEnum> Enums { get; init; } = [];

    /// <summary>
    ///     Gets a value indicating whether the class is an explicit or partial specialization of a class
    ///     template. Its <see cref="Name"/> then holds the template name followed by the template
    ///     arguments as written, with whitespace runs collapsed (for example <c>traits&lt;int&gt;</c>).
    /// </summary>
    public bool IsSpecialization { get; init; }

    /// <summary>
    ///     Gets the dependent using-declarations of a class template (<c>using Base&lt;T&gt;::f;</c>), which
    ///     cannot be resolved to a member and are shown as written, in declaration order; empty when there are none.
    /// </summary>
    public IReadOnlyList<CppUsingDeclaration> UsingDeclarations { get; init; } = [];

    /// <summary>
    ///     Gets the class key the class is declared with: <c>class</c>, <c>struct</c>, or <c>union</c>. Defaults to
    ///     <c>class</c>.
    /// </summary>
    /// <remarks>
    ///     The class key tells readers the default member and base access (public for <c>struct</c> and
    ///     <c>union</c>) and whether the type is a union, so the declaration line shows it as written.
    /// </remarks>
    public string ClassKey { get; init; } = "class";

    /// <summary>
    ///     Gets a value indicating whether the class is an unnamed record that a <c>typedef</c> names
    ///     (<c>typedef struct { ... } point;</c>), so its <see cref="Name"/> is the typedef name and the
    ///     declaration line shows the typedef form.
    /// </summary>
    public bool IsTypedefNamed { get; init; }

    /// <summary>
    ///     Gets the constraint of the requires-clause after the template header of a class template, as written on
    ///     one line (<c>std::copyable&lt;T&gt;</c>), or <see langword="null"/> when there is none.
    /// </summary>
    public string? RequiresClause { get; init; }

    /// <summary>
    ///     Gets the standard attributes of the class without brackets, in source order (<c>nodiscard</c>,
    ///     <c>deprecated("use Widget2")</c>); empty when there are none.
    /// </summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>
    ///     Gets the message of the class's <c>deprecated</c> attribute, empty when the attribute has none, or
    ///     <see langword="null"/> when the class has no such attribute.
    /// </summary>
    public string? DeprecationMessage { get; init; }
}

/// <summary>
///     Represents a using-declaration in a class template that names a member of a dependent base
///     (<c>using Base&lt;T&gt;::f;</c>, <c>using typename Base&lt;T&gt;::type;</c>, or <c>using Base&lt;T&gt;::Base;</c>).
/// </summary>
/// <remarks>
///     The base depends on a template parameter, so clang cannot tell which member, type, or constructors the
///     declaration names until the template is instantiated. Such a declaration is therefore documented as
///     written instead of as the member it brings in.
/// </remarks>
/// <param name="Name">
///     The name the declaration brings in: the text after the last <c>::</c>, such as <c>f</c> or <c>Base</c>, or from
///     <c>operator</c> on for an operator name, such as <c>operator std::string</c>.
/// </param>
/// <param name="Declaration">
///     The declaration as written in the header with whitespace runs collapsed, ending in <c>;</c>
///     (for example <c>using Base&lt;T&gt;::f;</c>).
/// </param>
/// <param name="Accessibility">The access in effect at the declaration.</param>
/// <param name="Location">Source location of the declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to the declaration, or <see langword="null"/> when absent.</param>
public record CppUsingDeclaration(
    string Name,
    string Declaration,
    CppAccessibility Accessibility,
    CppSourceLocation? Location,
    CppDocComment? Doc);

/// <summary>Represents a C++ enum declaration (both scoped <c>enum class</c> and plain <c>enum</c>).</summary>
/// <param name="Name">The unqualified enum name.</param>
/// <param name="Values">All enumerator constants in declaration order.</param>
/// <param name="IsDeprecated">
///     <see langword="true"/> when the enum carries a <c>[[deprecated]]</c> attribute.
/// </param>
/// <param name="Location">Source location of the enum declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this enum, or <see langword="null"/> when absent.</param>
public record CppEnum(
    string Name,
    IReadOnlyList<CppEnumValue> Values,
    bool IsDeprecated,
    CppSourceLocation? Location,
    CppDocComment? Doc)
{
    /// <summary>
    ///     Gets the keyword of a scoped enumeration as written (<c>class</c> for <c>enum class</c>, <c>struct</c> for
    ///     <c>enum struct</c>), or <see langword="null"/> for an unscoped enumeration.
    /// </summary>
    public string? ScopedKeyword { get; init; }

    /// <summary>
    ///     Gets the fixed underlying type as written in the header (e.g. <c>"unsigned char"</c>,
    ///     <c>"std::uint8_t"</c>, <c>"unsigned"</c>), as clang reports it when the text cannot be read from the
    ///     header (e.g. <c>"unsigned int"</c>), or <see langword="null"/> when the enumeration declares none.
    /// </summary>
    public string? UnderlyingType { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the enum is an unnamed enumeration that a <c>typedef</c> names
    ///     (<c>typedef enum { ... } mode_t;</c>), so its <see cref="Name"/> is the typedef name and the
    ///     declaration line shows the typedef form.
    /// </summary>
    public bool IsTypedefNamed { get; init; }

    /// <summary>
    ///     Gets the standard attributes of the enumeration without brackets, in source order
    ///     (<c>deprecated("use Mode2")</c>); empty when there are none.
    /// </summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>
    ///     Gets the message of the enumeration's <c>deprecated</c> attribute, empty when the attribute has none, or
    ///     <see langword="null"/> when the enumeration has no such attribute.
    /// </summary>
    public string? DeprecationMessage { get; init; }
}

/// <summary>Represents a <c>using</c> type alias, <c>typedef</c>, or alias template declared in a C++ namespace or class.</summary>
/// <param name="Name">The alias name (e.g. <c>fatal_error_code_t</c>).</param>
/// <param name="UnderlyingTypeName">
///     The underlying type string as reported by clang (e.g. <c>int32_t</c> or
///     <c>void (*)(fatal_error_code_t, const void *)</c>).
/// </param>
/// <param name="IsDeprecated">
///     <see langword="true"/> when the alias carries a <c>[[deprecated]]</c> attribute.
/// </param>
/// <param name="Location">Source location of the alias declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this alias, or <see langword="null"/> when absent.</param>
public record CppTypeAlias(
    string Name,
    string UnderlyingTypeName,
    bool IsDeprecated,
    CppSourceLocation? Location,
    CppDocComment? Doc)
{
    /// <summary>Gets the template parameters of an alias template; empty for a plain alias or <c>typedef</c>.</summary>
    public IReadOnlyList<CppTemplateParam> TemplateParams { get; init; } = [];

    /// <summary>
    ///     Gets the constraint of the requires-clause after the template header of an alias template, as written on
    ///     one line, or <see langword="null"/> when there is none.
    /// </summary>
    public string? RequiresClause { get; init; }
}

/// <summary>Represents a C++20 <c>concept</c> declaration in a C++ namespace.</summary>
/// <remarks>
///     A concept names a compile-time requirement on template arguments, so readers need its
///     template parameters and its constraint expression to know which types satisfy it. The
///     constraint is kept as it is written in the header (including macro invocations), because
///     clang exposes it only as an expression tree with no source spelling.
/// </remarks>
/// <param name="Name">The unqualified concept name (e.g. <c>Hashable</c>).</param>
/// <param name="TemplateParams">The template parameters of the concept, in declaration order.</param>
/// <param name="TemplateHeader">
///     The template header as written in the header with whitespace runs collapsed to one space
///     (e.g. <c>template &lt;typename T&gt;</c>), or a header synthesized from
///     <paramref name="TemplateParams"/> when the source text is unavailable.
/// </param>
/// <param name="ConstraintExpression">
///     The constraint expression after <c>=</c> as written in the header (line endings normalized to
///     <c>\n</c>), or <see langword="null"/> when the source text could not be recovered.
/// </param>
/// <param name="IsDeprecated">
///     <see langword="true"/> when the concept carries a <c>[[deprecated]]</c> attribute.
/// </param>
/// <param name="Location">Source location of the concept declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this concept, or <see langword="null"/> when absent.</param>
public record CppConcept(
    string Name,
    IReadOnlyList<CppTemplateParam> TemplateParams,
    string TemplateHeader,
    string? ConstraintExpression,
    bool IsDeprecated,
    CppSourceLocation? Location,
    CppDocComment? Doc);

/// <summary>Represents a namespace-scope C++ variable or variable template.</summary>
/// <remarks>
///     Namespace-scope constants such as <c>inline constexpr int max_widgets = 16;</c> are part of a
///     library's public API, so readers need their type, qualifiers, and (for a simple literal) value.
/// </remarks>
/// <param name="Name">The unqualified variable name.</param>
/// <param name="TypeName">
///     The variable type as clang reports it in <c>type.qualType</c>; for a <c>constexpr</c> variable it
///     includes the implied top-level <c>const</c> (e.g. <c>const int</c>).
/// </param>
/// <param name="TemplateParams">The template parameters of a variable template; empty otherwise.</param>
/// <param name="IsConstexpr"><see langword="true"/> when the variable is declared <c>constexpr</c>.</param>
/// <param name="IsInline"><see langword="true"/> when the variable is declared <c>inline</c>.</param>
/// <param name="StorageClass">The storage class (<c>static</c> or <c>extern</c>), or <see langword="null"/> when none is written.</param>
/// <param name="Value">
///     The initializer as display text: a simple literal as written in the header (<c>16</c>, <c>0x10</c>,
///     <c>3.14159</c>) on a <c>constexpr</c> or <c>constinit</c> variable, at most 64 characters (fields have no length
///     limit), or the whole initializer as written for a variable with a placeholder type (<c>auto</c>), otherwise
///     <see langword="null"/>.
/// </param>
/// <param name="IsDeprecated"><see langword="true"/> when the variable carries a <c>[[deprecated]]</c> attribute.</param>
/// <param name="Location">Source location of the variable declaration, or <see langword="null"/> when unavailable.</param>
/// <param name="Doc">Doxygen documentation attached to this variable, or <see langword="null"/> when absent.</param>
public record CppVariable(
    string Name,
    string TypeName,
    IReadOnlyList<CppTemplateParam> TemplateParams,
    bool IsConstexpr,
    bool IsInline,
    string? StorageClass,
    string? Value,
    bool IsDeprecated,
    CppSourceLocation? Location,
    CppDocComment? Doc)
{
    /// <summary>
    ///     Gets a value indicating whether the variable is an explicit or partial specialization of a
    ///     variable template. Its <see cref="Name"/> then holds the template name followed by the template
    ///     arguments as written, with whitespace runs collapsed (for example <c>size_v&lt;int&gt;</c>), and
    ///     <see cref="TemplateParams"/> holds a partial specialization's own parameters.
    /// </summary>
    public bool IsSpecialization { get; init; }

    /// <summary>
    ///     Gets the constraint of the requires-clause after the template header of a variable template, as written on
    ///     one line, or <see langword="null"/> when there is none.
    /// </summary>
    public string? RequiresClause { get; init; }

    /// <summary>Gets a value indicating whether the variable is declared with the C++20 <c>constinit</c> specifier.</summary>
    public bool IsConstinit { get; init; }

    /// <summary>Gets a value indicating whether the variable has thread storage duration (<c>thread_local</c>).</summary>
    public bool IsThreadLocal { get; init; }

    /// <summary>
    ///     Gets the standard attributes of the variable without brackets, in source order (<c>maybe_unused</c>,
    ///     <c>deprecated("use y")</c>); empty when there are none.
    /// </summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>
    ///     Gets the message of the variable's <c>deprecated</c> attribute, empty when the attribute has none, or
    ///     <see langword="null"/> when the variable has no such attribute.
    /// </summary>
    public string? DeprecationMessage { get; init; }
}

/// <summary>
///     Groups all owned declarations contributed by a single C++ namespace (or the global namespace).
/// </summary>
/// <remarks>
///     Multiple translation units may open the same namespace; the parser merges their contributions
///     into a single <see cref="CppNamespaceDecl"/>. The global (unnamed) namespace is represented
///     with <see cref="QualifiedName"/> equal to an empty string.
/// </remarks>
/// <param name="QualifiedName">
///     The fully-qualified C++ namespace name using <c>::</c> separators (e.g. <c>"mylib::rendering"</c>),
///     or an empty string for the global namespace.
/// </param>
/// <param name="Classes">All owned class and struct declarations contributed to this namespace.</param>
/// <param name="FreeFunctions">All owned free function declarations contributed to this namespace.</param>
/// <param name="Enums">All owned enum declarations contributed to this namespace.</param>
/// <param name="TypeAliases">All owned <c>using</c> type alias declarations contributed to this namespace.</param>
/// <param name="Doc">
///     Doxygen documentation attached to the namespace (the first documented <c>namespace</c> block in an
///     owned header; for <c>namespace a::b</c> the comment documents <c>b</c> only), or
///     <see langword="null"/> when absent.
/// </param>
public record CppNamespaceDecl(
    string QualifiedName,
    IReadOnlyList<CppClass> Classes,
    IReadOnlyList<CppFunction> FreeFunctions,
    IReadOnlyList<CppEnum> Enums,
    IReadOnlyList<CppTypeAlias> TypeAliases,
    CppDocComment? Doc)
{
    /// <summary>Gets all owned C++20 <c>concept</c> declarations contributed to this namespace.</summary>
    public IReadOnlyList<CppConcept> Concepts { get; init; } = [];

    /// <summary>Gets all owned namespace-scope variables and variable templates contributed to this namespace.</summary>
    public IReadOnlyList<CppVariable> Variables { get; init; } = [];

    /// <summary>
    ///     Gets a value indicating whether the namespace is declared <c>inline</c> (<c>inline namespace v1</c> or
    ///     <c>namespace a::inline v1</c>), so its declarations are also members of the enclosing namespace.
    /// </summary>
    public bool IsInline { get; init; }
}

/// <summary>Encapsulates the complete parsed result returned by <see cref="ClangAstParser"/>.</summary>
/// <param name="Namespaces">
///     All namespaces that contain at least one owned declaration. The global namespace
///     appears with <see cref="CppNamespaceDecl.QualifiedName"/> equal to an empty string.
/// </param>
/// <param name="Errors">
///     Error and warning messages emitted by clang to standard error during parsing.
///     A non-empty list does not necessarily mean the output is unusable — clang may emit
///     warnings for system or third-party headers while successfully parsing owned headers.
/// </param>
public record CppCompilationResult(
    IReadOnlyList<CppNamespaceDecl> Namespaces,
    IReadOnlyList<string> Errors);
