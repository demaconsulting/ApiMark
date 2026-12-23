using ApiMark.Core;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Cpp;

/// <summary>
///     Emitter that holds pre-parsed C++ namespace declarations and can write the Markdown
///     documentation tree in either gradual-disclosure or single-file format.
/// </summary>
/// <remarks>
///     Created exclusively by <see cref="CppGenerator.Parse"/>.
/// </remarks>
internal sealed partial class CppEmitter : IApiEmitter
{
    /// <summary>Column header label used in all generated Markdown tables for the description column.</summary>
    internal const string DescriptionColumnHeader = "Description";

    /// <summary>Placeholder emitted in description cells when no doc comment summary is available.</summary>
    internal const string NoDescriptionPlaceholder = "*No description provided.*";

    /// <summary>
    ///     Reserved namespace key, and so page and folder name, of the declarations in the C++ global namespace.
    /// </summary>
    /// <remarks>
    ///     A C++ identifier cannot contain <c>-</c>, so the key never equals the key of a real namespace (such as
    ///     <c>namespace global</c>), and the pages are named like the global namespace of the .NET output.
    /// </remarks>
    internal const string GlobalNamespaceKey = "global-namespace";

    /// <summary>The heading and index name of the C++ global namespace, which has no name of its own.</summary>
    internal const string GlobalNamespaceDisplayName = "(global namespace)";

    /// <summary>Configuration controlling which headers, roots, visibility, and other parse options to apply.</summary>
    private readonly CppGeneratorOptions _options;

    /// <summary>Namespace declarations collected during parse, sorted by namespace key.</summary>
    private readonly SortedDictionary<string, NamespaceDeclarations> _namespaceDecls;

    /// <summary>Type link resolver built from the parsed namespace declarations.</summary>
    private readonly CppTypeLinkResolver _cppResolver;

    /// <summary>
    ///     Initializes a new <see cref="CppEmitter"/> with pre-parsed namespace data.
    /// </summary>
    /// <param name="options">Generator configuration options.</param>
    /// <param name="namespaceDecls">Namespace declarations collected during parse.</param>
    /// <param name="cppResolver">Type link resolver built from the parsed namespace declarations.</param>
    /// <param name="names">
    ///     The approved file names shared with <paramref name="cppResolver"/>; built from
    ///     <paramref name="namespaceDecls"/> when omitted.
    /// </param>
    internal CppEmitter(
        CppGeneratorOptions options,
        SortedDictionary<string, NamespaceDeclarations> namespaceDecls,
        CppTypeLinkResolver cppResolver,
        CppNames? names = null)
    {
        _options = options;
        _namespaceDecls = namespaceDecls;
        _cppResolver = cppResolver;
        Names = names ?? CppNames.Build(namespaceDecls);
        _normalizedPublicIncludeRoots = options.PublicIncludeRoots
            .Select(root => PathHelpers.NormalizeCaseDirectory(root, _includeRootDirectoryEntryCache))
            .ToList();
    }

    /// <summary>Gets the generator configuration options.</summary>
    internal CppGeneratorOptions Options => _options;

    /// <summary>Gets the approved file names of every page of the documentation tree.</summary>
    internal CppNames Names { get; }

    /// <summary>
    ///     Emits the complete Markdown documentation tree in the format specified by
    ///     <paramref name="config"/>.
    /// </summary>
    /// <param name="factory">Factory for creating per-file Markdown writers.</param>
    /// <param name="config">Output configuration (format and heading depth).</param>
    /// <param name="context">Output channel for informational and error messages.</param>
    public void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        ArgumentNullException.ThrowIfNull(factory);

        // Dispatch to the appropriate emitter based on the requested output format
        if (config.Format == OutputFormat.SingleFile)
        {
            new CppEmitterSingleFile(this, _namespaceDecls, _cppResolver).Emit(factory, config, context);
        }
        else
        {
            new CppEmitterGradualDisclosure(this, _namespaceDecls, _cppResolver).Emit(factory, config, context);
        }
    }

    // =========================================================================
    // Ownership and include-path helpers
    // =========================================================================

    /// <summary>
    ///     Qualifies a name with a C++ scope, leaving it unqualified in the global namespace, whose qualifier is empty.
    /// </summary>
    /// <param name="qualifier">The qualified scope name, such as <c>mylib::Widget</c>, or empty for the global namespace.</param>
    /// <param name="name">The name to qualify.</param>
    /// <returns><c>qualifier::name</c>, or <paramref name="name"/> when the qualifier is empty.</returns>
    internal static string Qualify(string qualifier, string name) =>
        string.IsNullOrEmpty(qualifier) ? name : $"{qualifier}::{name}";

    /// <summary>
    ///     Determines whether a C++ function name denotes an operator overload (<c>operator+</c>,
    ///     <c>operator()</c>, <c>operator bool</c>, ...) rather than an ordinary identifier that merely
    ///     starts with the letters <c>operator</c> (such as <c>operators</c> or <c>operator_count</c>).
    /// </summary>
    /// <param name="name">The function name.</param>
    /// <returns><see langword="true"/> when the name is an operator overload name.</returns>
    internal static bool IsOperatorName(string name)
    {
        const string prefix = "operator";
        if (!name.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        // The keyword is followed by a symbol or a space; an identifier character means a plain name.
        return name.Length == prefix.Length || !(char.IsLetterOrDigit(name[prefix.Length]) || name[prefix.Length] == '_');
    }

    /// <summary>
    ///     Directory-entry cache shared across all <see cref="GetIncludePath"/> calls for the
    ///     lifetime of this emitter, since <see cref="CppGeneratorOptions.PublicIncludeRoots"/> and
    ///     the directories under them do not change mid-generation-run.
    /// </summary>
    private readonly Dictionary<string, string[]> _includeRootDirectoryEntryCache = new(PathHelpers.Comparer);

    /// <summary>
    ///     Each configured <see cref="CppGeneratorOptions.PublicIncludeRoots"/> entry, resolved to
    ///     its actual on-disk casing and pre-trimmed, precomputed once in the constructor rather
    ///     than recomputed on every <see cref="GetIncludePath"/> call: the roots list is fixed for
    ///     the lifetime of this emitter, so recomputing it per declaration would needlessly repeat
    ///     <see cref="PathHelpers.NormalizeCase"/> work for every emitted declaration.
    /// </summary>
    private readonly IReadOnlyList<string> _normalizedPublicIncludeRoots;

    /// <summary>
    ///     Memoizes <see cref="GetIncludePath"/> results keyed by the as-supplied source file path,
    ///     since many declarations commonly share the same source file and each call would
    ///     otherwise re-normalize and re-scan <see cref="_normalizedPublicIncludeRoots"/> for the
    ///     same file.
    /// </summary>
    private readonly Dictionary<string, string> _includePathCache = new(StringComparer.Ordinal);

    /// <summary>
    ///     Derives the canonical <c>#include</c> path for a declaration from its source file,
    ///     relative to the longest matching public include root.
    /// </summary>
    /// <remarks>
    ///     The longest-root rule ensures that the most specific root wins when multiple roots
    ///     overlap (e.g. both <c>include/</c> and <c>include/mylib/</c> are configured). Both the
    ///     source file and each candidate root are normalized to their actual on-disk casing via
    ///     <see cref="PathHelpers.NormalizeCase"/> before comparison, rather than guessing case
    ///     sensitivity from the operating system: both Windows and macOS can host case-sensitive
    ///     volumes, and Linux can host case-insensitive file systems, so an OS-based guess can
    ///     incorrectly fail to match (or incorrectly match) paths that differ only in case.
    ///     <see cref="_normalizedPublicIncludeRoots"/> is produced by
    ///     <see cref="PathHelpers.NormalizeCaseDirectory"/>, which guarantees each root already
    ///     ends with exactly one directory separator, so it can be used directly as a
    ///     <see cref="string.StartsWith(string, StringComparison)"/> prefix without re-deriving
    ///     or re-appending a separator here.
    /// </remarks>
    /// <param name="sourceFile">
    ///     The absolute or relative source file path. Must not be null.
    /// </param>
    /// <returns>
    ///     A forward-slash-separated relative path suitable for a <c>#include</c> directive
    ///     (e.g. <c>mylib/renderer.h</c>). Falls back to the normalized file path when no root matches.
    /// </returns>
    internal string GetIncludePath(string sourceFile)
    {
        ArgumentNullException.ThrowIfNull(sourceFile);

        if (_includePathCache.TryGetValue(sourceFile, out var cached))
        {
            return cached;
        }

        var normalized = PathHelpers.NormalizeCase(Path.GetFullPath(sourceFile), _includeRootDirectoryEntryCache);

        // Select the longest matching root so the most specific prefix wins
        var matchingRoot = _normalizedPublicIncludeRoots
            .Where(root => normalized.StartsWith(root, StringComparison.Ordinal))
            .OrderByDescending(root => root.Length, Comparer<int>.Default)
            .FirstOrDefault();

        string result;
        if (matchingRoot == null)
        {
            result = normalized.Replace('\\', '/');
        }
        else
        {
            // Strip the root prefix — matchingRoot already includes its own trailing separator
            var relativePath = normalized[matchingRoot.Length..];
            result = relativePath.Replace('\\', '/');
        }

        _includePathCache[sourceFile] = result;
        return result;
    }

    // =========================================================================
    // Visibility filtering
    // =========================================================================

    /// <summary>
    ///     Returns the visible constructors of a class, filtered by the configured
    ///     <see cref="CppGeneratorOptions.Visibility"/> and <see cref="CppGeneratorOptions.IncludeDeprecated"/>.
    /// </summary>
    /// <param name="cls">The class whose constructors to filter.</param>
    /// <returns>Constructors that pass both the visibility and deprecated filters.</returns>
    internal IEnumerable<CppFunction> GetVisibleConstructors(CppClass cls)
    {
        return cls.Members
            .Where(c => c.IsConstructor && IsVisibleMember(c.Accessibility))
            .Where(c => _options.IncludeDeprecated || !c.IsDeprecated);
    }

    /// <summary>
    ///     Returns the visible methods of a class, filtered by the configured
    ///     <see cref="CppGeneratorOptions.Visibility"/> and <see cref="CppGeneratorOptions.IncludeDeprecated"/>.
    /// </summary>
    /// <param name="cls">The class whose methods to filter.</param>
    /// <returns>Methods that pass both the visibility and deprecated filters.</returns>
    internal IEnumerable<CppFunction> GetVisibleMethods(CppClass cls)
    {
        return cls.Members
            .Where(m => !m.IsConstructor && IsVisibleMember(m.Accessibility))
            .Where(m => _options.IncludeDeprecated || !m.IsDeprecated);
    }

    /// <summary>
    ///     Returns the visible fields of a class, filtered by the configured
    ///     <see cref="CppGeneratorOptions.Visibility"/> and <see cref="CppGeneratorOptions.IncludeDeprecated"/>.
    /// </summary>
    /// <param name="cls">The class whose fields to filter.</param>
    /// <returns>Fields that pass both the visibility and deprecated filters.</returns>
    internal IEnumerable<CppField> GetVisibleFields(CppClass cls)
    {
        return cls.Fields
            .Where(f => IsVisibleMember(f.Accessibility))
            .Where(f => _options.IncludeDeprecated || !f.IsDeprecated);
    }

    /// <summary>
    ///     Returns the dependent using-declarations of a class that the configured
    ///     <see cref="CppGeneratorOptions.Visibility"/> shows, in declaration order.
    /// </summary>
    /// <remarks>A using-declaration cannot be marked deprecated, so only the visibility filter applies.</remarks>
    /// <param name="cls">The class whose using-declarations to filter.</param>
    /// <returns>The visible using-declarations.</returns>
    internal IEnumerable<CppUsingDeclaration> GetVisibleUsingDeclarations(CppClass cls)
    {
        return cls.UsingDeclarations.Where(u => IsVisibleMember(u.Accessibility));
    }

    /// <summary>
    ///     Determines whether a class member with the given accessibility should appear in the
    ///     generated output based on <see cref="CppGeneratorOptions.Visibility"/>.
    /// </summary>
    /// <param name="accessibility">The accessibility of the member.</param>
    /// <returns><see langword="true"/> when the member should be included.</returns>
    internal bool IsVisibleMember(CppAccessibility accessibility)
    {
        return _options.Visibility switch
        {
            ApiVisibility.Public => accessibility == CppAccessibility.Public,
            ApiVisibility.PublicAndProtected => accessibility is CppAccessibility.Public or CppAccessibility.Protected,
            ApiVisibility.All => true,

            // Default to public-only for any unrecognized future enum value
            _ => accessibility == CppAccessibility.Public,
        };
    }

    // =========================================================================
    // Comment extraction helpers
    // =========================================================================

    /// <summary>
    ///     Returns the brief summary text from a <see cref="CppDocComment"/>.
    /// </summary>
    /// <param name="doc">The doc comment to inspect. May be null.</param>
    /// <returns>The summary string, or <see langword="null"/> when <paramref name="doc"/> is null.</returns>
    internal static string? GetSummary(CppDocComment? doc) => doc?.Summary;

    /// <summary>
    ///     Derives a one-line description for a namespace, used as the description in <c>api.md</c>: the
    ///     first prose paragraph of its Markdown file, or the summary of its doc comment.
    /// </summary>
    /// <param name="nsDecls">The namespace declarations to inspect.</param>
    /// <returns>A short description, or <see cref="NoDescriptionPlaceholder"/> when none is found.</returns>
    internal static string GetNamespaceDescription(NamespaceDeclarations nsDecls)
    {
        return (nsDecls.File is { } file ? file.Summary : GetSummary(nsDecls.Doc)) ?? NoDescriptionPlaceholder;
    }

    // =========================================================================
    // Signature builders
    // =========================================================================

    /// <summary>
    ///     Builds the C++ signature of a function, method, constructor, operator, or conversion function
    ///     for display in a fenced code block, written the way C++ declares it.
    /// </summary>
    /// <remarks>
    ///     This is the one signature builder of both output formats, so every page, section, and compact
    ///     member shows the same declaration. Each part goes where the C++ declarator grammar puts it:
    ///     <list type="bullet">
    ///       <item><c>static</c> or <c>virtual</c> leads (mutually exclusive; <c>static</c> wins; never on a constructor).</item>
    ///       <item>
    ///         <see cref="CppFunction.ExplicitSpecifier"/> (<c>explicit</c> or <c>explicit(expression)</c>, as written,
    ///         on a constructor or conversion function) follows <c>static</c> or <c>virtual</c>, then <c>inline</c>,
    ///         then <c>constexpr</c> or <c>consteval</c>, all before the declarator, as in
    ///         <c>virtual explicit operator int() const</c> or <c>static constexpr int cf(int a)</c>.
    ///       </item>
    ///       <item>
    ///         The name, then the template arguments of an explicit specialization (<c>max_of&lt;int&gt;</c>), then the
    ///         parameters, each written with <see cref="BuildParameterDeclarator"/> (<c>this</c> before an explicit
    ///         object parameter) and its default argument as written, then <c>...</c> for a C-style variadic function,
    ///         then <see cref="CppFunction.Qualifiers"/> (cv, ref, exception specification).
    ///       </item>
    ///       <item>
    ///         A return type with a declarator group (a pointer or reference to a function or array, or a member
    ///         pointer) takes the name, parameters, and qualifiers inside its innermost group, as in
    ///         <c>void (*get(int id) const noexcept)(int)</c> or <c>int (&amp;row() &amp;&amp;)[3]</c>; any other
    ///         return type precedes them. A trailing-return declaration is written in the trailing form, as declared:
    ///         <c>auto get(int id) const -&gt; void (*)(int)</c>. Constructors and conversion functions have no
    ///         return type. A placeholder return type (<c>auto</c>, <c>decltype(auto)</c>) is shown as declared.
    ///       </item>
    ///       <item>
    ///         The trailing requires-clause (<c>requires (sizeof(T) &gt; 1)</c>), <c>override</c>, <c>final</c>, and
    ///         <c>= 0</c>, <c>= delete</c>, or <c>= default</c> follow the whole declarator.
    ///       </item>
    ///     </list>
    ///     Stateless and thread-safe.
    /// </remarks>
    /// <param name="fn">The function to produce a signature for.</param>
    /// <param name="declaredName">
    ///     The name to declare, such as a namespace-qualified name (<c>ns::get</c>), or <see langword="null"/> to
    ///     use <see cref="CppFunction.Name"/>.
    /// </param>
    /// <returns>
    ///     A C++ declaration such as <c>static string GetGreeting(const string &amp;name)</c>,
    ///     <c>void (*get_handler(int id))(int)</c>, <c>Circle(double radius)</c> for a constructor, or
    ///     <c>explicit operator bool() const</c> for an explicit conversion function.
    /// </returns>
    internal static string BuildMethodSignature(CppFunction fn, string? declaredName = null) =>
        BuildSignaturePrefix(fn) + BuildFunctionDeclarator(fn, declaredName) + BuildSignatureSuffix(fn);

    /// <summary>
    ///     Builds the attributes and decl-specifiers a signature starts with, each followed by a space: the attributes
    ///     (<c>[[nodiscard]]</c>), <c>static</c> or <c>virtual</c>, the explicit specifier, <c>inline</c>, then
    ///     <c>constexpr</c> or <c>consteval</c>.
    /// </summary>
    /// <param name="fn">The function.</param>
    /// <returns>The specifiers, such as <c>[[nodiscard]] static constexpr </c>, or an empty string when there are none.</returns>
    private static string BuildSignaturePrefix(CppFunction fn)
    {
        // Constructors have no storage qualifier; static and virtual are mutually exclusive, and static wins
        string?[] specifiers =
        [
            BuildAttributeSpecifiers(fn.Attributes),
            fn.IsStatic && !fn.IsConstructor ? "static" : null,
            fn.IsVirtual && !fn.IsStatic && !fn.IsConstructor ? "virtual" : null,
            fn.ExplicitSpecifier.Length > 0 ? fn.ExplicitSpecifier : null,
            fn.IsInline ? "inline" : null,
            fn.IsConstexpr && !fn.IsConsteval ? "constexpr" : null,
            fn.IsConsteval ? "consteval" : null,
        ];
        return string.Concat(specifiers.OfType<string>().Select(specifier => specifier + " "));
    }

    /// <summary>
    ///     Builds the attribute specifiers of a declaration, each attribute in its own brackets, as in
    ///     <c>[[nodiscard]] [[deprecated("use g")]]</c>.
    /// </summary>
    /// <param name="attributes">The attributes without brackets.</param>
    /// <returns>The attribute specifiers, or <see langword="null"/> when there are none.</returns>
    internal static string? BuildAttributeSpecifiers(IReadOnlyList<string> attributes) =>
        attributes.Count == 0 ? null : string.Join(' ', attributes.Select(attribute => $"[[{attribute}]]"));

    /// <summary>
    ///     Builds the declarator of a signature with its return type: the name, the template arguments of an explicit
    ///     specialization, the parameters, and the qualifiers, placed relative to the return type.
    /// </summary>
    /// <param name="fn">The function.</param>
    /// <param name="declaredName">The name to declare, or <see langword="null"/> to use <see cref="CppFunction.Name"/>.</param>
    /// <returns>The return type and declarator, such as <c>void (*get(int id))(int)</c>.</returns>
    private static string BuildFunctionDeclarator(CppFunction fn, string? declaredName)
    {
        // The parameter list: each declarator with its default argument, then "..." for a variadic function
        var paramParts = fn.Parameters
            .Select(p => p.DefaultValue != null
                ? $"{BuildParameterDeclarator(p)} = {p.DefaultValue}"
                : BuildParameterDeclarator(p))
            .ToList();
        if (fn.IsVariadic)
        {
            paramParts.Add("...");
        }

        // The name, parameters, and qualifiers form the function declarator the return type wraps
        var core = $"{declaredName ?? fn.Name}{fn.TemplateArguments}({string.Join(", ", paramParts)})";
        if (fn.Qualifiers.Length > 0)
        {
            core = $"{core} {fn.Qualifiers}";
        }

        // Place the function declarator relative to the return type
        var returnTypeName = SimplifyTypeName(fn.ReturnTypeName);
        if (fn.IsConstructor || fn.IsConversion)
        {
            return core;
        }

        if (fn.HasTrailingReturn)
        {
            return $"auto {core} -> {returnTypeName}";
        }

        return FindDeclaratorGroupEnd(returnTypeName) >= 0
            ? BuildDeclarator(returnTypeName, core)
            : $"{returnTypeName} {core}";
    }

    /// <summary>
    ///     Builds what follows the whole declarator of a signature, each part after a space: the trailing
    ///     requires-clause, <c>override</c>, <c>final</c>, then <c>= 0</c>, <c>= delete</c>, or <c>= default</c>.
    /// </summary>
    /// <param name="fn">The function.</param>
    /// <returns>The suffix, such as <c> requires (sizeof(T) &gt; 1)</c> or <c> override = 0</c>, or an empty string.</returns>
    private static string BuildSignatureSuffix(CppFunction fn)
    {
        string?[] parts =
        [
            fn.TrailingRequiresClause == null ? null : $"requires {fn.TrailingRequiresClause}",
            fn.IsOverride ? "override" : null,
            fn.IsFinal ? "final" : null,
            fn.IsPure ? "= 0" : null,
            fn.IsDeleted ? "= delete" : null,
            fn.IsDefaulted ? "= default" : null,
        ];
        return string.Concat(parts.OfType<string>().Select(part => " " + part));
    }

    /// <summary>
    ///     Builds the declaration of a function, method, or constructor for display in a signature block:
    ///     the template header of a function template on its own line, then the signature.
    /// </summary>
    /// <remarks>
    ///     Shared by free-function pages and sections and class member pages and sections in both output formats,
    ///     so a function shows the same declaration everywhere, and a member function template shows its template
    ///     header the same way a free function template does.
    /// </remarks>
    /// <param name="fn">The function to produce a declaration for.</param>
    /// <param name="declaredName">
    ///     The name to declare, such as the namespace-qualified name the single-file format shows for a free
    ///     function, or <see langword="null"/> to use <see cref="CppFunction.Name"/>.
    /// </param>
    /// <returns>
    ///     A declaration such as <c>template &lt;typename T&gt;\nT as() const</c>,
    ///     <c>template &lt;typename T&gt; requires std::copyable&lt;T&gt;\nT copy(const T &amp;v)</c>,
    ///     <c>template &lt;&gt;\nconst int &amp;max_of&lt;int&gt;(...)</c> for an explicit specialization, or
    ///     <see cref="BuildMethodSignature"/> alone for a function that is not a template.
    /// </returns>
    internal static string BuildFunctionDeclaration(CppFunction fn, string? declaredName = null)
    {
        var templateHeader = BuildTemplateHeader(fn.TemplateParams, fn.IsSpecialization, fn.RequiresClause);
        var signature = BuildMethodSignature(fn, declaredName);
        return templateHeader.Length > 0 ? $"{templateHeader}\n{signature}" : signature;
    }

    /// <summary>
    ///     Builds the parameter-type list that headings, link texts, and bullets show after a function name to tell
    ///     overloads apart, such as <c>const char *, int, ...</c>.
    /// </summary>
    /// <remarks>
    ///     Shared by every heading and overload link of both output formats so they list the same types; a C-style
    ///     variadic function ends the list with <c>...</c>, so <c>log(const char *)</c> and
    ///     <c>log(const char *, ...)</c> stay distinguishable, and an explicit object parameter keeps its <c>this</c>
    ///     (<c>get(this Self &amp;&amp;)</c>), so it is not read as an argument. Stateless and thread-safe.
    /// </remarks>
    /// <param name="fn">The function whose parameter types to list.</param>
    /// <returns>The simplified parameter types separated by <c>", "</c>; empty for a function without parameters.</returns>
    internal static string BuildParameterTypeList(CppFunction fn)
    {
        var types = fn.Parameters.Select(p => p.IsExplicitObject ? $"this {SimplifyTypeName(p.TypeName)}" : SimplifyTypeName(p.TypeName));
        return string.Join(", ", fn.IsVariadic ? types.Append("...") : types);
    }

    /// <summary>
    ///     Builds the label that headings, link texts, and bullets show for a function to tell its overloads apart:
    ///     the name, the parameter types, and the cv- and ref-qualifiers, such as <c>subset() const &amp;</c>.
    /// </summary>
    /// <remarks>
    ///     Shared by every heading, overload link, and member bullet of both output formats, so they all name an
    ///     overload the same way and the anchors made from the headings differ. Member functions can be overloaded on
    ///     their cv-qualifiers and ref-qualifier alone (<c>get()</c> and <c>get() const</c>, or <c>subset() &amp;</c>
    ///     and <c>subset() &amp;&amp;</c>), so those follow the parameter list as in the declaration; the exception
    ///     specification cannot tell overloads apart and is left to the signature. Stateless and thread-safe.
    /// </remarks>
    /// <param name="fn">The function to label.</param>
    /// <returns>A label such as <c>log(const char *, ...)</c>, <c>get() const</c>, or <c>subset() const &amp;&amp;</c>.</returns>
    internal static string BuildOverloadLabel(CppFunction fn)
    {
        // The cv- and ref-qualifiers lead the qualifiers clang writes; the exception specification follows them
        var qualifiers = fn.Qualifiers
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .TakeWhile(token => token is "const" or "volatile" or "&" or "&&");
        var label = $"{fn.Name}({BuildParameterTypeList(fn)})";
        return string.Join(' ', qualifiers.Prepend(label));
    }

    /// <summary>
    ///     Builds the class declaration line for a <see cref="CppClass"/> for display in the signature block of its
    ///     type page or section, as declared: the class key, the name, <c>final</c>, and the base clause.
    /// </summary>
    /// <remarks>
    ///     Every class shows this line so readers see at a glance whether the type is a <c>class</c>, <c>struct</c>,
    ///     or <c>union</c>, whether it can be derived from, and what it inherits, without opening the header. Each base
    ///     shows the access and <c>virtual</c> written in the header and nothing more, so <c>struct Crtp :
    ///     Base&lt;Crtp&gt;</c> is not shown as <c>public Base&lt;Crtp&gt;</c>, and a pack expansion keeps its
    ///     <c>...</c>. An unnamed record named by a <c>typedef</c> is shown in the typedef form, because it has no
    ///     name of its own to declare. Standard attributes go between the class key and the name, where C++ puts them
    ///     (<c>class [[deprecated]] Old</c>). Stateless and thread-safe.
    /// </remarks>
    /// <param name="cls">The C++ class to produce a declaration line for.</param>
    /// <returns>
    ///     A C++ declaration string such as <c>struct Point</c>, <c>class FinalClass final : public Shape</c>,
    ///     <c>struct Crtp : Base&lt;Crtp&gt;</c>, or <c>typedef struct { ... } point;</c>.
    /// </returns>
    internal static string BuildClassDeclaration(CppClass cls)
    {
        // Attributes follow the class key, also in the typedef form of an unnamed record
        var baseClause = BuildBaseClause(cls.BaseTypes);
        var attributes = BuildAttributeSpecifiers(cls.Attributes) is { } specifiers ? $" {specifiers}" : string.Empty;
        if (cls.IsTypedefNamed)
        {
            return $"typedef {cls.ClassKey}{attributes}{baseClause} {{ ... }} {cls.Name};";
        }

        // The final specifier tells readers the class cannot be used as a base class
        var final = cls.IsFinal ? " final" : string.Empty;
        return $"{cls.ClassKey}{attributes} {cls.Name}{final}{baseClause}";
    }

    /// <summary>Builds the base clause of a class declaration, such as <c> : public Shape, Renderable</c>.</summary>
    /// <param name="baseTypes">The direct base types, in declaration order.</param>
    /// <returns>The clause with its leading <c> : </c>, or an empty string when the class has no named base.</returns>
    private static string BuildBaseClause(IReadOnlyList<CppBaseType> baseTypes)
    {
        var specifiers = baseTypes
            .Select(BuildBaseSpecifier)
            .Where(specifier => specifier.Length > 0)
            .ToList();
        return specifiers.Count > 0 ? $" : {string.Join(", ", specifiers)}" : string.Empty;
    }

    /// <summary>
    ///     Builds one base specifier as written: the written access, <c>virtual</c>, and the type, with <c>...</c>
    ///     after a pack expansion.
    /// </summary>
    /// <param name="baseType">The base type.</param>
    /// <returns>A specifier such as <c>protected virtual Base&lt;int&gt;</c> or <c>Bs...</c>; empty when the type has no name.</returns>
    private static string BuildBaseSpecifier(CppBaseType baseType)
    {
        var name = SimplifyTypeName(baseType.Name);
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        string?[] parts = [baseType.Access, baseType.IsVirtual ? "virtual" : null, baseType.IsPackExpansion ? $"{name}..." : name];
        return string.Join(' ', parts.Where(part => !string.IsNullOrEmpty(part)));
    }

    /// <summary>
    ///     Builds the enumeration declaration line for a <see cref="CppEnum"/> for display in the signature block of its
    ///     page or section, as declared: <c>enum</c>, the scoped keyword, the name, and the fixed underlying type.
    /// </summary>
    /// <remarks>
    ///     Readers need to know whether the enumerators are scoped (written <c>Mode::On</c>) and which type holds them,
    ///     so the line shows both. An unnamed enumeration named by a <c>typedef</c> is shown in the typedef form.
    ///     Standard attributes go between the key and the name (<c>enum class [[deprecated]] Mode</c>).
    ///     Stateless and thread-safe.
    /// </remarks>
    /// <param name="en">The enumeration.</param>
    /// <returns>
    ///     A declaration such as <c>enum class Mode : unsigned char</c>, <c>enum Flags : unsigned</c>, <c>enum Color</c>,
    ///     or <c>typedef enum { ... } mode_t;</c>.
    /// </returns>
    internal static string BuildEnumDeclaration(CppEnum en)
    {
        // Attributes follow the key, also in the typedef form of an unnamed enumeration
        var enumBase = string.IsNullOrEmpty(en.UnderlyingType) ? string.Empty : $" : {en.UnderlyingType}";
        var attributes = BuildAttributeSpecifiers(en.Attributes) is { } specifiers ? $" {specifiers}" : string.Empty;
        if (en.IsTypedefNamed)
        {
            return $"typedef enum{attributes}{enumBase} {{ ... }} {en.Name};";
        }

        var key = string.IsNullOrEmpty(en.ScopedKeyword) ? "enum" : $"enum {en.ScopedKeyword}";
        return $"{key}{attributes} {en.Name}{enumBase}";
    }

    /// <summary>
    ///     Builds the signature block of a class: the qualified-name comment, the <c>#include</c> directive, the
    ///     template header, and the class declaration line, in that order.
    /// </summary>
    /// <remarks>
    ///     Shared by the type page and the single-file section, so both formats show the same block. The template
    ///     header goes right before the declaration it introduces (never before the <c>#include</c>), so the last
    ///     lines form a valid declaration head.
    /// </remarks>
    /// <param name="cls">The class.</param>
    /// <param name="qualifiedName">The qualified name shown in the comment, such as <c>mylib::Array&lt;T, N&gt;</c>.</param>
    /// <param name="includePath">The include path of the header declaring the class, or <see langword="null"/> when unknown.</param>
    /// <returns>The signature block text, lines separated by <c>\n</c>.</returns>
    internal static string BuildClassSignature(CppClass cls, string qualifiedName, string? includePath) =>
        BuildTypeSignature(qualifiedName, includePath, BuildTemplateDeclaration(cls), BuildClassDeclaration(cls));

    /// <summary>
    ///     Builds the signature block of an enumeration: the qualified-name comment, the <c>#include</c> directive, and
    ///     the enumeration declaration line.
    /// </summary>
    /// <remarks>Shared by the enum page and the single-file section, so both formats show the same block.</remarks>
    /// <param name="en">The enumeration.</param>
    /// <param name="qualifiedName">The qualified name shown in the comment, such as <c>mylib::Mode</c>.</param>
    /// <param name="includePath">The include path of the header declaring the enumeration, or <see langword="null"/> when unknown.</param>
    /// <returns>The signature block text, lines separated by <c>\n</c>.</returns>
    internal static string BuildEnumSignature(CppEnum en, string qualifiedName, string? includePath) =>
        BuildTypeSignature(qualifiedName, includePath, string.Empty, BuildEnumDeclaration(en));

    /// <summary>Gets the column headers of the values table of an enumeration, shared by both formats.</summary>
    internal static string[] EnumValueHeaders => ["Value", DescriptionColumnHeader];

    /// <summary>
    ///     Builds the row of an enumerator in the values table of an enumeration: the enumerator with its initializer as
    ///     written (<c>On = 0x10</c>), escaped, and its summary.
    /// </summary>
    /// <remarks>Shared by both formats so an enumerator reads the same everywhere. Stateless and thread-safe.</remarks>
    /// <param name="value">The enumerator.</param>
    /// <returns>The two table cells.</returns>
    internal static string[] BuildEnumValueRow(CppEnumValue value)
    {
        var text = value.Initializer == null ? value.Name : $"{value.Name} = {value.Initializer}";
        return [MarkdownEscaper.Escape(text), GetSummary(value.Doc) ?? NoDescriptionPlaceholder];
    }

    /// <summary>Joins the lines of a type signature block, leaving out the include and template lines when empty.</summary>
    /// <param name="qualifiedName">The qualified name shown in the comment.</param>
    /// <param name="includePath">The include path, or <see langword="null"/> when unknown.</param>
    /// <param name="templateHeader">The template header, or empty for a declaration that is not a template.</param>
    /// <param name="declaration">The declaration line.</param>
    /// <returns>The signature block text.</returns>
    private static string BuildTypeSignature(string qualifiedName, string? includePath, string templateHeader, string declaration)
    {
        string?[] lines =
        [
            $"// {qualifiedName}",
            includePath == null ? null : $"#include \"{includePath}\"",
            templateHeader.Length > 0 ? templateHeader : null,
            declaration,
        ];
        return string.Join("\n", lines.OfType<string>());
    }

    /// <summary>Returns the include path of the header a declaration is in, or <see langword="null"/> when its location is unknown.</summary>
    /// <param name="location">The declaration's source location, or <see langword="null"/>.</param>
    /// <returns>The include path (see <see cref="GetIncludePath(string)"/>), or <see langword="null"/>.</returns>
    internal string? GetIncludePathOrNull(CppSourceLocation? location) =>
        string.IsNullOrEmpty(location?.File) ? null : GetIncludePath(location.File);

    /// <summary>
    ///     Builds the paragraph that marks an inline namespace, naming the namespace whose members its declarations also
    ///     are, or <see langword="null"/> for a namespace that is not inline.
    /// </summary>
    /// <remarks>
    ///     The declarations of an inline namespace (<c>inline namespace v1</c>) can be named without it (<c>conf::f</c>
    ///     for <c>conf::v1::f</c>), so both formats say so under the namespace heading.
    /// </remarks>
    /// <param name="nsDecls">The namespace.</param>
    /// <returns>The paragraph Markdown, or <see langword="null"/>.</returns>
    internal static string? BuildInlineNamespaceNote(NamespaceDeclarations nsDecls)
    {
        if (!nsDecls.IsInline)
        {
            return null;
        }

        var separator = nsDecls.QualifiedName.LastIndexOf("::", StringComparison.Ordinal);
        var enclosing = separator < 0
            ? "the global namespace"
            : MarkdownEscaper.CodeSpan(nsDecls.QualifiedName[..separator]);
        return $"Inline namespace: its declarations are also members of {enclosing}.";
    }

    /// <summary>
    ///     Builds the template parameter display suffix for a class (e.g. <c>&lt;T&gt;</c>
    ///     for <c>template&lt;typename T&gt; class Stack</c>).
    /// </summary>
    /// <param name="cls">The class to inspect for template parameters.</param>
    /// <returns>
    ///     A string of the form <c>&lt;T, U&gt;</c> when the class has template parameters,
    ///     or an empty string when the class is not a template or has no named parameters.
    /// </returns>
    internal static string BuildTemplateParamDisplay(CppClass cls)
    {
        // A specialization's name already holds its template arguments
        if (cls.IsSpecialization)
        {
            return string.Empty;
        }

        // Collect the name of each parameter, with ... after a pack; skip unnamed parameters
        var paramNames = cls.TemplateParams
            .Where(tp => !string.IsNullOrEmpty(tp.Name))
            .Select(tp => tp.IsPack ? $"{tp.Name}..." : tp.Name)
            .ToList();

        return paramNames.Count > 0 ? $"<{string.Join(", ", paramNames)}>" : string.Empty;
    }

    /// <summary>
    ///     Orders classes by name (ordinal) with each class template specialization placed right after
    ///     its primary template, specializations of one template in ordinal order.
    /// </summary>
    /// <remarks>
    ///     Sorting by the raw name would separate a specialization from its primary, because
    ///     <c>traits2</c> sorts before <c>traits&lt;int&gt;</c>; the primary template name of a
    ///     specialization is its name up to the first <c>&lt;</c>.
    /// </remarks>
    /// <param name="classes">The classes to order.</param>
    /// <returns>The classes in display order.</returns>
    internal static IEnumerable<CppClass> OrderClasses(IEnumerable<CppClass> classes) =>
        OrderByPrimaryTemplate(classes, c => c.Name, c => c.IsSpecialization);

    /// <summary>
    ///     Orders namespace-scope variables by name (ordinal) with each variable template specialization
    ///     placed right after its primary template, specializations of one template in ordinal order.
    /// </summary>
    /// <remarks>Applies the rule of <see cref="OrderClasses"/> to variables, so <c>size_v&lt;int&gt;</c> follows <c>size_v</c>.</remarks>
    /// <param name="variables">The variables to order.</param>
    /// <returns>The variables in display order.</returns>
    internal static IEnumerable<CppVariable> OrderVariables(IEnumerable<CppVariable> variables) =>
        OrderByPrimaryTemplate(variables, v => v.Name, v => v.IsSpecialization);

    /// <summary>
    ///     Orders declarations by the name of their primary template, then primaries before
    ///     specializations, then by name (all ordinal).
    /// </summary>
    /// <typeparam name="T">The declaration record type.</typeparam>
    /// <param name="items">The declarations to order.</param>
    /// <param name="name">Selects a declaration's name (a specialization's holds its template arguments).</param>
    /// <param name="isSpecialization">Selects whether a declaration is a specialization.</param>
    /// <returns>The declarations in display order.</returns>
    private static IEnumerable<T> OrderByPrimaryTemplate<T>(IEnumerable<T> items, Func<T, string> name, Func<T, bool> isSpecialization) =>
        items
            .OrderBy(item => GetPrimaryTemplateName(name(item), isSpecialization(item)), StringComparer.Ordinal)
            .ThenBy(isSpecialization)
            .ThenBy(name, StringComparer.Ordinal);

    /// <summary>Returns the primary template name of a declaration: its name, without the template arguments of a specialization.</summary>
    /// <param name="name">The declaration name.</param>
    /// <param name="isSpecialization">Whether the declaration is a specialization.</param>
    /// <returns>The name of the primary template, such as <c>traits</c> for <c>traits&lt;int&gt;</c>.</returns>
    private static string GetPrimaryTemplateName(string name, bool isSpecialization)
    {
        var lt = isSpecialization ? name.IndexOf('<', StringComparison.Ordinal) : -1;
        return lt >= 0 ? name[..lt] : name;
    }

    /// <summary>
    ///     Builds the <c>template &lt;...&gt;</c> declaration line for a class, shown right before its declaration line
    ///     in the signature block (see <see cref="BuildClassSignature"/>).
    /// </summary>
    /// <param name="cls">The class to inspect for template parameters.</param>
    /// <returns>
    ///     A string such as <c>template &lt;class T, unsigned long N = 4&gt;</c>, <c>template &lt;&gt;</c>
    ///     for an explicit specialization, or an empty string for non-template classes.
    /// </returns>
    internal static string BuildTemplateDeclaration(CppClass cls) =>
        BuildTemplateHeader(cls.TemplateParams, cls.IsSpecialization, cls.RequiresClause);

    /// <summary>
    ///     Builds the declaration of a C++20 concept for display in a signature block: the
    ///     template header on one line and the <c>concept</c> definition on the next.
    /// </summary>
    /// <remarks>
    ///     Shared by both output formats so a concept reads the same on its own page and in a
    ///     single-file section. When the constraint expression could not be recovered from the
    ///     header, <c>...</c> stands in for it so the declaration still shows the concept's shape.
    /// </remarks>
    /// <param name="concept">The concept to produce a declaration for.</param>
    /// <returns>
    ///     A string such as <c>template &lt;typename T&gt;\nconcept Small = sizeof(T) &lt;= 8;</c>.
    /// </returns>
    internal static string BuildConceptDeclaration(CppConcept concept) =>
        $"{concept.TemplateHeader}\nconcept {concept.Name} = {concept.ConstraintExpression ?? "..."};";

    /// <summary>
    ///     Builds the <c>template &lt;...&gt;</c> header line of a template declaration from its
    ///     parameters, each shown as declared (kind, constraint, pack, and default).
    /// </summary>
    /// <remarks>
    ///     Shared by every templated declaration (classes, functions, aliases, and variables) so each
    ///     shows its template header the same way. An explicit specialization has no parameters and
    ///     shows <c>template &lt;&gt;</c>. A requires-clause after the template parameters is written on the
    ///     header line, as <c>template &lt;typename T&gt; requires std::copyable&lt;T&gt;</c>.
    /// </remarks>
    /// <param name="templateParams">The template parameters, in declaration order.</param>
    /// <param name="isSpecialization">Whether the declaration is an explicit or partial specialization.</param>
    /// <param name="requiresClause">The constraint of the requires-clause, or <see langword="null"/> when there is none.</param>
    /// <returns>
    ///     A header such as <c>template &lt;typename T&gt;</c>, <c>template &lt;&gt;</c> for an explicit
    ///     specialization, or an empty string for a declaration that is not a template.
    /// </returns>
    internal static string BuildTemplateHeader(IReadOnlyList<CppTemplateParam> templateParams, bool isSpecialization, string? requiresClause = null)
    {
        if (templateParams.Count == 0)
        {
            return isSpecialization ? "template <>" : string.Empty;
        }

        // Each parameter is shown as declared; one without a recorded declaration shows typename
        var header = $"template <{string.Join(", ", templateParams.Select(tp => tp.Declaration ?? $"typename {tp.Name}".TrimEnd()))}>";
        return requiresClause == null ? header : $"{header} requires {requiresClause}";
    }

    /// <summary>
    ///     Builds the <c>using</c> declaration of a type alias for display in a signature block,
    ///     preceded by its template header when it is an alias template.
    /// </summary>
    /// <remarks>
    ///     A <c>typedef</c> is shown in the equivalent <c>using</c> form, so every alias reads the
    ///     same way and declarator syntax such as <c>typedef void (*f)(int)</c> need not be rebuilt.
    /// </remarks>
    /// <param name="alias">The alias to produce a declaration for.</param>
    /// <returns>A declaration such as <c>template &lt;typename T&gt;\nusing vec_t = std::vector&lt;T&gt;</c>, without a trailing semicolon.</returns>
    internal static string BuildTypeAliasDeclaration(CppTypeAlias alias)
    {
        var templateHeader = BuildTemplateHeader(alias.TemplateParams, isSpecialization: false, alias.RequiresClause);
        var declaration = $"using {alias.Name} = {SimplifyTypeName(alias.UnderlyingTypeName)}";
        return templateHeader.Length > 0 ? $"{templateHeader}\n{declaration}" : declaration;
    }

    /// <summary>
    ///     Builds the declaration of a namespace-scope variable for display in a signature block,
    ///     preceded by its template header when it is a variable template.
    /// </summary>
    /// <remarks>
    ///     The attributes come first, then the specifiers in the order <c>extern</c>/<c>static</c>,
    ///     <c>thread_local</c>, <c>inline</c>, <c>constexpr</c>, <c>constinit</c>. clang reports the type of a
    ///     <c>constexpr</c> variable with the implied top-level <c>const</c>, which is dropped so the declaration
    ///     reads as written (<c>inline constexpr int max_widgets = 16;</c>). An explicit variable template
    ///     specialization shows <c>template &lt;&gt;</c> and a partial one its own parameters.
    /// </remarks>
    /// <param name="variable">The variable to produce a declaration for.</param>
    /// <returns>A declaration such as <c>inline constexpr int MaxWidgets = 16;</c>.</returns>
    internal static string BuildVariableDeclaration(CppVariable variable)
    {
        var templateHeader = BuildTemplateHeader(variable.TemplateParams, variable.IsSpecialization, variable.RequiresClause);
        string?[] specifiers =
        [
            BuildAttributeSpecifiers(variable.Attributes),
            variable.StorageClass is "extern" or "static" ? variable.StorageClass : null,
            variable.IsThreadLocal ? "thread_local" : null,
            variable.IsInline ? "inline" : null,
            variable.IsConstexpr ? "constexpr" : null,
            variable.IsConstinit ? "constinit" : null,
        ];
        var declaration = BuildDataDeclaration(specifiers, variable.TypeName, variable.IsConstexpr, variable.Name, null, variable.Value);
        return templateHeader.Length > 0 ? $"{templateHeader}\n{declaration}" : declaration;
    }

    /// <summary>
    ///     Builds the declaration of a class field for display in a signature block, as declared: the attributes and
    ///     specifiers, the name placed inside its declarator, a bit-field's width, and the value when one is known.
    /// </summary>
    /// <remarks>
    ///     Shared by the gradual-disclosure member pages, the combined member pages, and the single-file
    ///     member sections (including compact members) so a field reads the same everywhere. The attributes come
    ///     first, then the specifiers in the order <c>static</c>, <c>thread_local</c>, <c>inline</c>,
    ///     <c>constexpr</c>, <c>constinit</c>, <c>mutable</c>. A <c>constexpr</c> member drops the top-level
    ///     <c>const</c> it implies, as a variable does (<c>static constexpr int MaxCount = 42;</c>), while any other
    ///     member keeps clang's spelling of its type (<c>void (*const noop)(int)</c>).
    /// </remarks>
    /// <param name="field">The field to produce a declaration for.</param>
    /// <returns>
    ///     A declaration such as <c>void (*callback)(int);</c>, <c>int values[4];</c>, <c>unsigned int flags : 3;</c>,
    ///     or <c>static constexpr int MaxCount = 42;</c>.
    /// </returns>
    internal static string BuildFieldDeclaration(CppField field)
    {
        string?[] specifiers =
        [
            BuildAttributeSpecifiers(field.Attributes),
            field.IsStatic ? "static" : null,
            field.IsThreadLocal ? "thread_local" : null,
            field.IsInline ? "inline" : null,
            field.IsConstexpr ? "constexpr" : null,
            field.IsConstinit ? "constinit" : null,
            field.IsMutable ? "mutable" : null,
        ];
        return BuildDataDeclaration(specifiers, field.TypeName, field.IsConstexpr, field.Name, field.BitWidth, field.Value);
    }

    /// <summary>
    ///     Builds the declaration of a variable or data member from its parts: the specifiers, the declarator, the
    ///     bit-field width, and the value.
    /// </summary>
    /// <param name="specifiers">The attributes and specifiers in order; <see langword="null"/> entries are left out.</param>
    /// <param name="typeName">The declared type.</param>
    /// <param name="isConstexpr">Whether the declaration is <c>constexpr</c>, so the type's implied <c>const</c> is dropped.</param>
    /// <param name="name">The declared name.</param>
    /// <param name="bitWidth">The bit-field width, or <see langword="null"/>.</param>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The declaration, ending with <c>;</c>.</returns>
    private static string BuildDataDeclaration(
        string?[] specifiers,
        string typeName,
        bool isConstexpr,
        string name,
        string? bitWidth,
        string? value)
    {
        // The name goes into the declarator: after the type for a plain type, inside the parentheses
        // of a function or array pointer/reference, and before the bounds of an array
        var simplified = SimplifyTypeName(typeName);
        var declarator = BuildDeclarator(isConstexpr ? RemoveImpliedConst(simplified) : simplified, name);
        var prefix = string.Concat(specifiers.OfType<string>().Select(specifier => specifier + " "));
        var width = bitWidth == null ? string.Empty : $" : {bitWidth}";
        var initializer = value == null ? string.Empty : $" = {value}";
        return $"{prefix}{declarator}{width}{initializer};";
    }

    /// <summary>
    ///     Builds the declarator of a function parameter for a signature, with the name placed inside its
    ///     declarator, or the type alone for an unnamed parameter.
    /// </summary>
    /// <remarks>
    ///     Shared by every signature that names its parameters (gradual-disclosure, combined, and single-file
    ///     member pages and the single-file free-function sections) so a parameter reads the same as a field:
    ///     <c>void (*cb)(int)</c>, <c>int (&amp;values)[4]</c>, <c>void (Widget::*handler)(int)</c>, and
    ///     <c>const char *name</c>, while a function pointer inside template arguments stays in the type
    ///     (<c>box&lt;void (*)(int)&gt; callbacks</c>). Headings and the Type column of parameter tables show the
    ///     type alone, which is already valid as written. A parameter pack keeps clang's spelling with the
    ///     ellipsis before the name (<c>Args &amp;&amp;... args</c>), except that a pack whose type has a declarator
    ///     group takes the ellipsis inside the group, where C++ requires it (clang's <c>Ts (*)(int)...</c> declares
    ///     <c>Ts (*...callbacks)(int)</c>). An explicit object parameter starts with <c>this</c>
    ///     (<c>this Self &amp;&amp;self</c>).
    /// </remarks>
    /// <param name="parameter">The parameter to produce a declarator for.</param>
    /// <returns>The declarator, such as <c>int count</c> or <c>void (*cb)(int)</c>, or the type when unnamed.</returns>
    internal static string BuildParameterDeclarator(CppParameter parameter)
    {
        var declarator = BuildParameterDeclaratorCore(parameter);
        return parameter.IsExplicitObject ? $"this {declarator}" : declarator;
    }

    /// <summary>Builds the declarator of a function parameter without the <c>this</c> of an explicit object parameter.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The declarator, or the type when unnamed.</returns>
    private static string BuildParameterDeclaratorCore(CppParameter parameter)
    {
        var typeName = SimplifyTypeName(parameter.TypeName);

        // A pack of function or array pointers puts the ellipsis before the name, inside the group
        if (typeName.EndsWith("...", StringComparison.Ordinal))
        {
            var elementType = typeName[..^"...".Length].TrimEnd();
            if (FindDeclaratorGroupEnd(elementType) >= 0)
            {
                return BuildDeclarator(elementType, $"...{parameter.Name}");
            }
        }

        return string.IsNullOrEmpty(parameter.Name) ? typeName : BuildDeclarator(typeName, parameter.Name);
    }

    /// <summary>
    ///     Combines a type spelling, as clang prints it, with a declared name into a C++ declarator.
    /// </summary>
    /// <remarks>
    ///     clang prints a type as an abstract declarator, so the name position is not always the end:
    ///     <c>void (*)(int)</c> declares <c>void (*callback)(int)</c>, <c>int (&amp;)[4]</c> declares
    ///     <c>int (&amp;arr)[4]</c>, and <c>int[4]</c> declares <c>int arr[4]</c>. The name goes into the
    ///     first parenthesized pointer, reference, or member-pointer group outside template arguments
    ///     (<c>box&lt;void (*)(int)&gt;</c> declares <c>box&lt;void (*)(int)&gt; name</c>), and of a
    ///     nested one such as <c>void (*(*)(int))(double)</c> the innermost, before any array bounds in it
    ///     (<c>void (*[4])(int)</c> declares <c>void (*handlers[4])(int)</c>); otherwise before the array bounds;
    ///     otherwise after the type. Pointer and reference punctuation binds to the name without a space. A bracket or
    ///     parenthesis inside a character or string literal, as in <c>Box&lt;')'&gt; (*)(int)</c> (which declares
    ///     <c>Box&lt;')'&gt; (*cb)(int)</c>) or <c>Box&lt;')'&gt;[2]</c>, is never counted, and a comparison inside
    ///     template arguments neither opens nor closes them, so <c>Box&lt;(1 &gt; 2)&gt;[2]</c> declares
    ///     <c>Box&lt;(1 &gt; 2)&gt; values[2]</c> and <c>Box&lt;1 &lt; 2&gt; (*)(int)</c> declares
    ///     <c>Box&lt;1 &lt; 2&gt; (*cb)(int)</c> (see <see cref="CppSpellingScanner"/>).
    /// </remarks>
    /// <param name="typeName">The type spelling, such as <c>const char *</c> or <c>void (*)(int)</c>.</param>
    /// <param name="name">The declared name.</param>
    /// <returns>The declarator, such as <c>const char *name</c> or <c>void (*callback)(int)</c>.</returns>
    internal static string BuildDeclarator(string typeName, string name)
    {
        // A parenthesized declarator group: the first group that holds only pointer operators and bounds
        var groupEnd = FindDeclaratorGroupEnd(typeName);
        if (groupEnd >= 0)
        {
            var prefix = typeName[..groupEnd].TrimEnd();
            return $"{prefix}{SeparatorBefore(prefix)}{name}{typeName[groupEnd..]}";
        }

        // Array bounds at the top level (not inside template arguments such as unique_ptr<int[]>)
        var bounds = CppSpellingScanner.FindTopLevel(typeName, '[');
        if (bounds >= 0)
        {
            var prefix = typeName[..bounds].TrimEnd();
            return $"{prefix}{SeparatorBefore(prefix)}{name}{typeName[bounds..]}";
        }

        return $"{typeName}{SeparatorBefore(typeName)}{name}";
    }

    /// <summary>Returns the separator between a declarator prefix and the name: none after <c>*</c>, <c>&amp;</c>, or <c>(</c>, otherwise a space.</summary>
    /// <param name="prefix">The text written before the name.</param>
    /// <returns>An empty string or a single space.</returns>
    private static string SeparatorBefore(string prefix) =>
        prefix.Length == 0 || prefix[^1] is '*' or '&' or '(' or '^' ? string.Empty : " ";

    /// <summary>
    ///     Returns the offset where the name goes in the first parenthesized group of a type spelling whose
    ///     content is a pointer, reference, or member-pointer operator (with optional cv-qualifiers),
    ///     optionally followed by array bounds, such as <c>(*)</c>, <c>(&amp;)</c>, <c>(*const)</c>,
    ///     <c>(Widget::*)</c>, or <c>(*[4])</c>: the start of the bounds, else the closing <c>)</c>.
    /// </summary>
    /// <remarks>
    ///     A group inside template arguments belongs to the argument type, not to the declarator, so it is
    ///     skipped: <c>box&lt;void (*)(int)&gt;</c> declares <c>box&lt;void (*)(int)&gt; name</c>. The group is
    ///     searched in a copy of the spelling with the same offsets in which the literals, the content of every
    ///     template-argument list, and the content of every expression are masked (see
    ///     <see cref="CppSpellingScanner.MaskNestedText"/>), so a bracket or parenthesis inside a literal is never
    ///     paired (<c>Box&lt;')'&gt; (*)(int)</c> declares <c>Box&lt;')'&gt; (*cb)(int)</c>), a comparison inside a
    ///     template argument never opens or closes one (<c>Box&lt;1 &lt; 2&gt; (*)(int)</c> declares
    ///     <c>Box&lt;1 &lt; 2&gt; (*cb)(int)</c>), the member-pointer group <c>(TBox&lt;int[N &gt; 1 ? 1 : 2]&gt;::*)</c> is
    ///     still found, and the parentheses inside a type specifier such as <c>_Atomic(void (*)(int))</c> are not taken
    ///     for a group of the declarator.
    /// </remarks>
    /// <param name="typeName">The type spelling.</param>
    /// <returns>The offset of the name position, or -1 when the type has no such group.</returns>
    private static int FindDeclaratorGroupEnd(string typeName)
    {
        // Search a copy with the same offsets in which no literal, template argument, or expression holds a parenthesis
        var masked = CppSpellingScanner.MaskNestedText(typeName);
        for (var close = masked.IndexOf(')'); close >= 0; close = masked.IndexOf(')', close + 1))
        {
            var open = masked.LastIndexOf('(', close);
            if (open < 0)
            {
                return -1;
            }

            var match = DeclaratorGroupPattern().Match(masked[(open + 1)..close]);
            if (match.Success)
            {
                var bounds = match.Groups["bounds"];
                return bounds.Length > 0 ? open + 1 + bounds.Index : close;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Matches the content of a parenthesized declarator group: an optional class qualifier for a
    ///     member pointer, then pointer or reference operators each optionally followed by cv-qualifiers,
    ///     then optional array bounds (captured as <c>bounds</c>) for an array of pointers.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(?:[\w:<>, ]*::)?(?:[*&^]\s*(?:(?:const|volatile|restrict|__restrict)\b\s*)*)+(?<bounds>(?:\[[^\]]*\]\s*)*)$")]
    private static partial System.Text.RegularExpressions.Regex DeclaratorGroupPattern();

    /// <summary>
    ///     Writes the "Template Parameters" section of a templated declaration: one row per named
    ///     template parameter with its <c>@tparam</c> description, or the no-description placeholder.
    /// </summary>
    /// <remarks>
    ///     Shared by the class, free-function, alias, variable, and concept pages so a reader learns
    ///     what each template argument means. Unnamed parameters cannot be documented and are left out;
    ///     nothing is written when no parameter is named.
    /// </remarks>
    /// <param name="writer">The Markdown writer for the current page.</param>
    /// <param name="headingLevel">The heading level of the section, or 0 to write the table without a heading.</param>
    /// <param name="templateParams">The template parameters, in declaration order.</param>
    /// <param name="doc">The doc comment holding the <c>@tparam</c> descriptions, or <see langword="null"/>.</param>
    internal static void WriteTemplateParametersSection(
        IMarkdownWriter writer,
        int headingLevel,
        IReadOnlyList<CppTemplateParam> templateParams,
        CppDocComment? doc)
    {
        var named = templateParams.Where(tp => !string.IsNullOrEmpty(tp.Name)).ToList();
        if (named.Count == 0)
        {
            return;
        }

        if (headingLevel > 0)
        {
            writer.WriteHeading(headingLevel, "Template Parameters");
        }

        var rows = named.Select(tp => new[]
        {
            MarkdownEscaper.Escape(tp.Name),
            doc?.TemplateParams.FirstOrDefault(p => string.Equals(p.Name, tp.Name, StringComparison.Ordinal))?.Description
                ?? NoDescriptionPlaceholder,
        });
        writer.WriteTable(new[] { headingLevel > 0 ? "Parameter" : "Template Parameter", DescriptionColumnHeader }, rows);
    }

    /// <summary>
    ///     Removes the top-level <c>const</c> that <c>constexpr</c> implies from a clang type string.
    /// </summary>
    /// <remarks>
    ///     A reference (<c>&amp;</c> or <c>&amp;&amp;</c>) has no top-level <c>const</c>: a leading
    ///     <c>const</c> belongs to the referred-to object, as in <c>const int &amp;</c>, so a reference
    ///     type is returned unchanged. For a function or member-function pointer clang writes the
    ///     top-level <c>const</c> inside the parenthesized declarator group, as in
    ///     <c>void (*const)(int)</c>, so it is removed there (giving <c>void (*)(int)</c>); a group whose
    ///     outermost operator is a reference, such as <c>(*const &amp;)</c>, is left unchanged.
    /// </remarks>
    /// <param name="typeName">The type, such as <c>const int</c>, <c>const char *const</c>, or <c>void (*const)(int)</c>.</param>
    /// <returns>The type without its top-level <c>const</c>, such as <c>int</c>, <c>const char *</c>, or <c>void (*)(int)</c>.</returns>
    private static string RemoveImpliedConst(string typeName)
    {
        // A reference's leading const qualifies the referred-to object, so it must stay
        if (typeName.TrimEnd().EndsWith('&'))
        {
            return typeName;
        }

        // A function or member pointer's top-level const ends its declarator group, where the name goes
        var groupEnd = FindDeclaratorGroupEnd(typeName);
        if (groupEnd >= 0)
        {
            var group = typeName[..groupEnd].TrimEnd();
            if (group.EndsWith("*const", StringComparison.Ordinal))
            {
                return group[..^"const".Length] + typeName[groupEnd..];
            }

            return typeName;
        }

        // A pointer's top-level const follows the last '*'; any other type's precedes the type
        if (typeName.EndsWith("*const", StringComparison.Ordinal))
        {
            return typeName[..^"const".Length];
        }

        return typeName.StartsWith("const ", StringComparison.Ordinal) ? typeName["const ".Length..] : typeName;
    }

    /// <summary>
    ///     Simplifies a C++ type display name by writing the fully spelled-out standard string type
    ///     (<c>basic_string&lt;char, char_traits&lt;char&gt;, allocator&lt;char&gt;&gt;</c>) as <c>string</c>.
    /// </summary>
    /// <remarks>
    ///     clang spells <c>std::string</c> that way only where it has lost the typedef (a canonical type), and the
    ///     two name the same type, so the short spelling is shown. Only that whole template-id is replaced: any
    ///     other use of <c>basic_string</c> (<c>std::basic_string&lt;Char&gt;</c>,
    ///     <c>std::basic_string&lt;wchar_t&gt;</c>) and names that merely contain it (<c>basic_string_view</c>,
    ///     <c>my_basic_string</c>) are kept as written, because rewriting them gives invalid C++ or names an unrelated
    ///     type. The template-id must be unqualified or qualified by <c>std::</c> (with an optional leading <c>::</c>,
    ///     and an optional standard library inline namespace <c>__1</c> or <c>__cxx11</c>, which is dropped): a
    ///     <c>basic_string</c> of another namespace (<c>vendor::basic_string&lt;char, ...&gt;</c>) is a different type
    ///     and is kept. Pure and thread-safe.
    /// </remarks>
    /// <param name="typeName">The raw display name from the clang AST <c>type.qualType</c>.</param>
    /// <returns>The type name with each spelled-out standard string written as <c>string</c>.</returns>
    internal static string SimplifyTypeName(string typeName) =>
        typeName.Contains("basic_string<char,", StringComparison.Ordinal)
            ? SpelledOutStringRegex().Replace(typeName, "${scope}string")
            : typeName;

    /// <summary>
    ///     Matches the spelled-out standard string type, <c>basic_string&lt;char, char_traits&lt;char&gt;,
    ///     allocator&lt;char&gt;&gt;</c>, with or without <c>std::</c> before its default arguments and with any
    ///     spacing, as a whole name that is unqualified or qualified by <c>std::</c> (<c>::std::</c>,
    ///     <c>std::__1::</c>, and <c>std::__cxx11::</c> too), never by another scope.
    /// </summary>
    /// <returns>The regular expression; group <c>scope</c> is the <c>std::</c> qualifier without an inline namespace.</returns>
    [System.Text.RegularExpressions.GeneratedRegex(
        @"(?<![\w:])(?:(?<scope>(?:::)?std::)(?:__1::|__cxx11::)?)?basic_string<char,\s*(?:std::)?char_traits<char>,\s*(?:std::)?allocator<char>\s*>")]
    private static partial System.Text.RegularExpressions.Regex SpelledOutStringRegex();

    /// <summary>
    ///     Renders a C++ type for the single-file format, which has no type links: simplified and escaped.
    /// </summary>
    /// <param name="typeName">The type as recorded.</param>
    /// <returns>The Markdown of the type.</returns>
    internal static string RenderEscapedType(string typeName) => MarkdownEscaper.Escape(SimplifyTypeName(typeName));

    // =========================================================================
    // Shared member pages
    // =========================================================================

    /// <summary>
    ///     Writes a combined Markdown page for a group of C++ members that share one name
    ///     (overloaded methods or constructors), placing all of them on a single page.
    /// </summary>
    /// <remarks>
    ///     The page path is the approved path of the member page in <paramref name="names"/>.
    ///     All members are documented together under H2 sub-headings that show the exact
    ///     display name, its parameter types and the member kind (e.g., <c>Name(int) (Method)</c>).
    /// </remarks>
    /// <param name="factory">Factory for creating the output writer.</param>
    /// <param name="names">The approved file names of the documentation tree.</param>
    /// <param name="classKey">The registry key of the declaring class.</param>
    /// <param name="nsDisplayName">
    ///     The C++ qualified namespace name forwarded to <see cref="CppEmitterGradualDisclosure.WriteFunctionContent"/>
    ///     so it can emit fully-qualified signature comments.
    /// </param>
    /// <param name="cls">The declaring class.</param>
    /// <param name="members">
    ///     The ordered list of members that share one name. Elements must be <see cref="CppFunction"/>
    ///     or <see cref="CppField"/>. Must contain at least two elements.
    /// </param>
    /// <param name="cppResolver">Type link resolver used to linkify parameter type cells.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="members"/> contains fewer than two elements.
    ///     A combined page requires at least two members; call individual member page writers for single members.
    /// </exception>
    internal static void WriteCombinedMemberPage(
        IMarkdownWriterFactory factory,
        CppNames names,
        string classKey,
        string nsDisplayName,
        CppClass cls,
        IReadOnlyList<object> members,
        CppTypeLinkResolver cppResolver)
    {
        if (members.Count < 2)
        {
            throw new ArgumentException("WriteCombinedMemberPage requires at least two members.", nameof(members));
        }

        var pageName = GetMemberBaseName(members[0], cls.Name);
        var memberKey = CppNames.MemberKey(classKey, pageName);
        var combinedCurrentFolder = names.Directory(memberKey);
        using var writer = factory.CreateMarkdown(combinedCurrentFolder, names.Name(memberKey));

        writer.WriteHeading(1, MarkdownEscaper.Escape(pageName));

        // Accumulate external types across all members on this shared page
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        foreach (var member in members)
        {
            switch (member)
            {
                case CppFunction fn:
                    // Constructors and methods both use WriteFunctionContent but need distinct labels.
                    // Include parameter types and qualifiers in the heading so overloaded functions are distinguishable.
                    var fnKind = fn.IsConstructor ? "Constructor" : "Method";
                    var signature = MarkdownEscaper.Escape(BuildOverloadLabel(fn));
                    writer.WriteHeading(2, $"{signature} ({fnKind})");
                    CppEmitterGradualDisclosure.WriteFunctionContent(writer, fn, new CppFunctionWriteContext(nsDisplayName, cls.Name, cppResolver, combinedCurrentFolder, externalTypes, 3));
                    break;

                case CppField field:
                    writer.WriteHeading(2, $"{MarkdownEscaper.Escape(field.Name)} (Field)");
                    CppEmitterGradualDisclosure.WriteFieldContent(writer, field, new CppFunctionWriteContext(nsDisplayName, cls.Name, cppResolver, combinedCurrentFolder, externalTypes, 3));
                    break;
            }
        }

        WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Returns the base name used to compute the file name for a class member, applying
    ///     the convention that constructors use the declaring class name.
    /// </summary>
    /// <remarks>
    ///     This mirrors the DotNet generator's <c>BuildMethodFileName</c> pattern: constructors
    ///     are identified by the class name in the file tree rather than by a generic token,
    ///     so they receive pages at <c>{ClassName}/{ClassName}.md</c>.
    /// </remarks>
    /// <param name="member">The member whose base name to compute.</param>
    /// <param name="className">The name of the declaring class, used for constructors.</param>
    /// <returns>
    ///     The class name when <paramref name="member"/> is a constructor; otherwise the
    ///     member's own name.
    /// </returns>
    internal static string GetMemberBaseName(object member, string className) => member switch
    {
        CppFunction fn when fn.IsConstructor => className,
        CppFunction fn => fn.Name,
        CppField field => field.Name,
        _ => className,
    };

    /// <summary>
    ///     Writes the "External Types" section at the end of a generated Markdown page,
    ///     listing all non-standard C++ types referenced in table cells on that page.
    /// </summary>
    /// <remarks>
    ///     The section is emitted only when <paramref name="externalTypes"/> is non-empty.
    ///     Rows are sorted alphabetically by type string because <see cref="SortedSet{T}"/>
    ///     preserves the order defined by <see cref="CppExternalTypeInfo.CompareTo"/>.
    /// </remarks>
    /// <param name="writer">The Markdown writer for the current page.</param>
    /// <param name="externalTypes">
    ///     The set of external types accumulated during table row generation. May be empty.
    /// </param>
    internal static void WriteExternalTypesSection(IMarkdownWriter writer, SortedSet<CppExternalTypeInfo> externalTypes)
    {
        if (externalTypes.Count == 0)
        {
            return;
        }

        writer.WriteHeading(2, "External Types");
        writer.WriteTable(
            ["Type", "Namespace"],
            externalTypes.Select(t => new[] { MarkdownEscaper.Escape(t.TypeString), MarkdownEscaper.Escape(t.Namespace) }));
    }

    // =========================================================================
    // Inner data model
    // =========================================================================

    /// <summary>
    ///     Accumulates the owned C++ declarations that belong to a single namespace,
    ///     ready for Markdown output.
    /// </summary>
    internal sealed class NamespaceDeclarations
    {
        /// <summary>
        ///     Initializes a new instance with the given display name, optional doc comment, and qualified name.
        /// </summary>
        /// <param name="displayName">
        ///     The name shown for the namespace: its C++ qualified name (e.g. <c>mylib::rendering</c>), or
        ///     <see cref="GlobalNamespaceDisplayName"/> for the global namespace. Used as the Markdown heading.
        /// </param>
        /// <param name="doc">
        ///     The doc comment attached to the namespace declaration, or <see langword="null"/>
        ///     when no namespace-level comment is available.
        /// </param>
        /// <param name="qualifiedName">
        ///     The C++ qualifier of the namespace's declarations, empty for the global namespace, or
        ///     <see langword="null"/> when it equals <paramref name="displayName"/>.
        /// </param>
        public NamespaceDeclarations(string displayName, CppDocComment? doc = null, string? qualifiedName = null)
        {
            DisplayName = displayName;
            Doc = doc;
            QualifiedName = qualifiedName ?? displayName;
        }

        /// <summary>Gets the name shown for the namespace, used as the Markdown page heading and in api.md.</summary>
        public string DisplayName { get; }

        /// <summary>
        ///     Gets the C++ qualified namespace name that qualifies the namespace's declarations in signatures,
        ///     comments, type links, and reports; empty for the global namespace, whose declarations are unqualified.
        /// </summary>
        public string QualifiedName { get; }

        /// <summary>Gets the doc comment attached to the namespace declaration, if any.</summary>
        public CppDocComment? Doc { get; }

        /// <summary>
        ///     Gets or sets the namespace text from a Markdown file (<see cref="CppGeneratorOptions.NamespaceDocs"/>),
        ///     written in place of <see cref="Doc"/>; <see langword="null"/> when the namespace has none. Set by
        ///     <see cref="CppGenerator"/> only for a namespace without a doc comment.
        /// </summary>
        public MarkdownFragment? File { get; set; }

        /// <summary>
        ///     Gets a value indicating whether the namespace is an inline namespace, whose declarations are also members
        ///     of the enclosing namespace (see <see cref="BuildInlineNamespaceNote"/>).
        /// </summary>
        public bool IsInline { get; init; }

        /// <summary>Gets the list of owned classes and structs declared in this namespace.</summary>
        public List<CppClass> Classes { get; } = [];

        /// <summary>Gets the list of owned enums declared in this namespace.</summary>
        public List<CppEnum> Enums { get; } = [];

        /// <summary>Gets the list of owned <c>using</c> type aliases declared in this namespace.</summary>
        public List<CppTypeAlias> TypeAliases { get; } = [];

        /// <summary>Gets the list of owned free functions declared in this namespace.</summary>
        public List<CppFunction> FreeFunctions { get; } = [];

        /// <summary>Gets the list of owned C++20 concepts declared in this namespace.</summary>
        public List<CppConcept> Concepts { get; } = [];

        /// <summary>Gets the list of owned namespace-scope variables and variable templates declared in this namespace.</summary>
        public List<CppVariable> Variables { get; } = [];
    }
}

/// <summary>
///     Bundles the per-type-page writing context that is constant across all member pages
///     generated for a single C++ class. Used to reduce parameter counts on the
///     helper methods that emit individual member pages and table rows.
/// </summary>
internal sealed record CppTypePageWriteContext(
    IMarkdownWriterFactory Factory,
    string ParentKey,
    string NsDisplayName,
    CppClass Class,
    CppTypeLinkResolver CppResolver,
    CppNames Names)
{
    /// <summary>Gets the registry key of the class.</summary>
    public string ClassKey => CppNames.ClassKey(ParentKey, Class.Name);

    /// <summary>Gets the approved folder holding the class page.</summary>
    public string PageDirectory => Names.Directory(ClassKey);

    /// <summary>Gets the relative link from the class page to the page of <paramref name="targetKey"/>.</summary>
    public string Link(string targetKey) => Names.Link(PageDirectory, targetKey);

    /// <summary>
    ///     Gets the C++ scope of the class's members: the class's qualified name, from which the type link resolver
    ///     looks up the types its page names.
    /// </summary>
    public string Scope => CppEmitter.Qualify(NsDisplayName, Class.Name);
}

/// <summary>
///     Bundles the per-function documentation writing context passed to
///     <see cref="CppEmitterGradualDisclosure.WriteFunctionContent"/> so that callers do not need to thread five
///     constant parameters through each call site.
/// </summary>
internal sealed record CppFunctionWriteContext(
    string NsDisplayName,
    string ClassName,
    CppTypeLinkResolver CppResolver,
    string CurrentFolder,
    ISet<CppExternalTypeInfo> ExternalTypes,
    int ParametersHeadingLevel = 2)
{
    /// <summary>
    ///     Gets the C++ scope of the member: the qualified name of its class, from which the type link resolver looks
    ///     up the types the member's documentation names.
    /// </summary>
    public string Scope => CppEmitter.Qualify(NsDisplayName, ClassName);
}
