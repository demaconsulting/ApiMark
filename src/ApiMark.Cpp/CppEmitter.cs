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

    /// <summary>Reserved namespace key and heading used for declarations in the C++ global namespace.</summary>
    internal const string GlobalNamespaceKey = "global";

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
    ///     Returns the extended details text from a <see cref="CppDocComment"/>.
    /// </summary>
    /// <param name="doc">The doc comment to inspect. May be null.</param>
    /// <returns>The details string, or <see langword="null"/> when absent.</returns>
    internal static string? GetDetails(CppDocComment? doc) => doc?.Details;

    /// <summary>
    ///     Extracts the <c>@note</c> text from a <see cref="CppDocComment"/>, or returns
    ///     <see langword="null"/> when no note is present.
    /// </summary>
    /// <param name="doc">The doc comment to inspect. May be null.</param>
    /// <returns>The note string, or <see langword="null"/> when absent.</returns>
    internal static string? GetNote(CppDocComment? doc) => doc?.Note;

    /// <summary>Gets the example code from a doc comment, or <see langword="null"/> when absent.</summary>
    /// <param name="doc">The doc comment to read, or <see langword="null"/>.</param>
    /// <returns>The example code string, or <see langword="null"/>.</returns>
    internal static string? GetExample(CppDocComment? doc) => doc?.Example;

    /// <summary>Gets the fenced-code language of the example, defaulting to <c>cpp</c>.</summary>
    /// <param name="doc">The doc comment to read, or <see langword="null"/>.</param>
    /// <returns>The language identifier.</returns>
    internal static string GetExampleLanguage(CppDocComment? doc) => doc?.ExampleLanguage ?? "cpp";

    /// <summary>
    ///     Looks up the description for a named parameter in a <see cref="CppDocComment"/>.
    /// </summary>
    /// <param name="doc">The doc comment containing the <c>@param</c> entries. May be null.</param>
    /// <param name="paramName">The exact parameter name to look up.</param>
    /// <returns>The trimmed description, or <see langword="null"/> when no matching entry exists.</returns>
    internal static string? GetParamDescription(CppDocComment? doc, string paramName)
    {
        return doc?.Params
            .FirstOrDefault(p => string.Equals(p.Name, paramName, StringComparison.Ordinal))
            ?.Description;
    }

    /// <summary>
    ///     Returns the return description from a <see cref="CppDocComment"/>.
    /// </summary>
    /// <param name="doc">The doc comment to inspect. May be null.</param>
    /// <returns>The return description, or <see langword="null"/> when absent.</returns>
    internal static string? GetReturnDescription(CppDocComment? doc) => doc?.Returns;

    /// <summary>
    ///     Derives a one-line description for a namespace from its doc comment, used as the
    ///     description in <c>api.md</c>.
    /// </summary>
    /// <param name="nsDecls">The namespace declarations to inspect.</param>
    /// <returns>A short description, or <see cref="NoDescriptionPlaceholder"/> when none is found.</returns>
    internal static string GetNamespaceDescription(NamespaceDeclarations nsDecls)
    {
        return GetSummary(nsDecls.Doc) ?? NoDescriptionPlaceholder;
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
    ///         on a constructor or conversion function) follows <c>static</c> or <c>virtual</c> and precedes the
    ///         declarator, as in <c>virtual explicit operator int() const</c>.
    ///       </item>
    ///       <item>
    ///         The parameters, each written with <see cref="BuildParameterDeclarator"/> and its default argument as
    ///         written, then <c>...</c> for a C-style variadic function, then <see cref="CppFunction.Qualifiers"/>
    ///         (cv, ref, exception specification) follow the name.
    ///       </item>
    ///       <item>
    ///         A return type with a declarator group (a pointer or reference to a function or array, or a member
    ///         pointer) takes the name, parameters, and qualifiers inside its innermost group, as in
    ///         <c>void (*get(int id) const noexcept)(int)</c> or <c>int (&amp;row() &amp;&amp;)[3]</c>; any other
    ///         return type precedes them. A trailing-return declaration is written in the trailing form, as declared:
    ///         <c>auto get(int id) const -&gt; void (*)(int)</c>. Constructors and conversion functions have no
    ///         return type.
    ///       </item>
    ///       <item><c>override</c>, <c>final</c>, <c>= 0</c>, and <c>= delete</c> follow the whole declarator.</item>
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
    internal static string BuildMethodSignature(CppFunction fn, string? declaredName = null)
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
        var core = $"{declaredName ?? fn.Name}({string.Join(", ", paramParts)})";
        if (fn.Qualifiers.Length > 0)
        {
            core = $"{core} {fn.Qualifiers}";
        }

        var sb = new System.Text.StringBuilder();

        // Constructors have no return type or storage qualifier prefix; static and virtual are
        // mutually exclusive, and static takes priority
        if (!fn.IsConstructor)
        {
            if (fn.IsStatic)
            {
                sb.Append("static ");
            }
            else if (fn.IsVirtual)
            {
                sb.Append("virtual ");
            }
        }

        // The explicit specifier is a decl-specifier: after static or virtual, before the declarator
        if (fn.ExplicitSpecifier.Length > 0)
        {
            sb.Append(fn.ExplicitSpecifier).Append(' ');
        }

        // Place the function declarator relative to the return type
        var returnTypeName = SimplifyTypeName(fn.ReturnTypeName);
        if (fn.IsConstructor || fn.IsConversion)
        {
            sb.Append(core);
        }
        else if (fn.HasTrailingReturn)
        {
            sb.Append("auto ").Append(core).Append(" -> ").Append(returnTypeName);
        }
        else if (FindDeclaratorGroupEnd(returnTypeName) >= 0)
        {
            sb.Append(BuildDeclarator(returnTypeName, core));
        }
        else
        {
            sb.Append(returnTypeName).Append(' ').Append(core);
        }

        // The override and final specifiers, then the pure or deleted specifier, follow the whole declarator
        if (fn.IsOverride)
        {
            sb.Append(" override");
        }

        if (fn.IsFinal)
        {
            sb.Append(" final");
        }

        if (fn.IsPure)
        {
            sb.Append(" = 0");
        }

        if (fn.IsDeleted)
        {
            sb.Append(" = delete");
        }

        return sb.ToString();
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
    ///     A declaration such as <c>template &lt;typename T&gt;\nT as() const</c>, or <see cref="BuildMethodSignature"/>
    ///     alone for a function that is not a template.
    /// </returns>
    internal static string BuildFunctionDeclaration(CppFunction fn, string? declaredName = null)
    {
        var templateHeader = BuildTemplateHeader(fn.TemplateParams, isSpecialization: false);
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
    ///     <c>log(const char *, ...)</c> stay distinguishable. Stateless and thread-safe.
    /// </remarks>
    /// <param name="fn">The function whose parameter types to list.</param>
    /// <returns>The simplified parameter types separated by <c>", "</c>; empty for a function without parameters.</returns>
    internal static string BuildParameterTypeList(CppFunction fn)
    {
        var types = fn.Parameters.Select(p => SimplifyTypeName(p.TypeName));
        return string.Join(", ", fn.IsVariadic ? types.Append("...") : types);
    }

    /// <summary>
    ///     Builds the class declaration line for a <see cref="CppClass"/> for display in the
    ///     signature block of its type page, appending <c>final</c> when the class is marked
    ///     final and base class names when inheritance is present.
    /// </summary>
    /// <remarks>
    ///     Used when <see cref="CppClass.IsFinal"/> is true or when the class has direct base
    ///     types so that the declaration fragment makes the constraint and inheritance chain
    ///     immediately visible to readers without them needing to open the header file.
    /// </remarks>
    /// <param name="cls">The C++ class to produce a declaration line for.</param>
    /// <returns>
    ///     A C++ declaration string such as <c>class FinalClass final</c>,
    ///     <c>class FinalClass final : public Shape</c>, or
    ///     <c>class Circle : public Shape</c>.
    /// </returns>
    internal static string BuildClassDeclaration(CppClass cls)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("class ");
        sb.Append(cls.Name);

        // Append the final specifier so readers can see at a glance that the class
        // cannot be used as a base class
        if (cls.IsFinal)
        {
            sb.Append(" final");
        }

        // Append base class names in the declaration when inheritance is present
        // so the inheritance chain is visible without opening the header
        if (cls.BaseTypes.Count > 0)
        {
            var baseNames = cls.BaseTypes
                .Select(bt => SimplifyTypeName(bt.Name))
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();
            if (baseNames.Count > 0)
            {
                sb.Append(" : ");
                sb.Append(string.Join(", ", baseNames.Select(n => $"public {n}")));
            }
        }

        return sb.ToString();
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
    ///     Builds the <c>template &lt;...&gt;</c> declaration line for a class, suitable for inclusion
    ///     before the <c>#include</c> line in the signature block.
    /// </summary>
    /// <param name="cls">The class to inspect for template parameters.</param>
    /// <returns>
    ///     A string such as <c>template &lt;class T, unsigned long N = 4&gt;</c>, <c>template &lt;&gt;</c>
    ///     for an explicit specialization, or an empty string for non-template classes.
    /// </returns>
    internal static string BuildTemplateDeclaration(CppClass cls) =>
        BuildTemplateHeader(cls.TemplateParams, cls.IsSpecialization);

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
    ///     shows <c>template &lt;&gt;</c>.
    /// </remarks>
    /// <param name="templateParams">The template parameters, in declaration order.</param>
    /// <param name="isSpecialization">Whether the declaration is an explicit or partial specialization.</param>
    /// <returns>
    ///     A header such as <c>template &lt;typename T&gt;</c>, <c>template &lt;&gt;</c> for an explicit
    ///     specialization, or an empty string for a declaration that is not a template.
    /// </returns>
    internal static string BuildTemplateHeader(IReadOnlyList<CppTemplateParam> templateParams, bool isSpecialization)
    {
        if (templateParams.Count == 0)
        {
            return isSpecialization ? "template <>" : string.Empty;
        }

        // Each parameter is shown as declared; one without a recorded declaration shows typename
        return $"template <{string.Join(", ", templateParams.Select(tp => tp.Declaration ?? $"typename {tp.Name}".TrimEnd()))}>";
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
        var templateHeader = BuildTemplateHeader(alias.TemplateParams, isSpecialization: false);
        var declaration = $"using {alias.Name} = {SimplifyTypeName(alias.UnderlyingTypeName)}";
        return templateHeader.Length > 0 ? $"{templateHeader}\n{declaration}" : declaration;
    }

    /// <summary>
    ///     Builds the declaration of a namespace-scope variable for display in a signature block,
    ///     preceded by its template header when it is a variable template.
    /// </summary>
    /// <remarks>
    ///     The qualifiers are written in the order <c>extern</c>/<c>static</c>, <c>inline</c>,
    ///     <c>constexpr</c>. clang reports the type of a <c>constexpr</c> variable with the implied
    ///     top-level <c>const</c>, which is dropped so the declaration reads as written
    ///     (<c>inline constexpr int max_widgets = 16;</c>). An explicit variable template specialization
    ///     shows <c>template &lt;&gt;</c> and a partial one its own parameters.
    /// </remarks>
    /// <param name="variable">The variable to produce a declaration for.</param>
    /// <returns>A declaration such as <c>inline constexpr int MaxWidgets = 16;</c>.</returns>
    internal static string BuildVariableDeclaration(CppVariable variable)
    {
        var sb = new System.Text.StringBuilder();
        var templateHeader = BuildTemplateHeader(variable.TemplateParams, variable.IsSpecialization);
        if (templateHeader.Length > 0)
        {
            sb.Append(templateHeader).Append('\n');
        }

        if (variable.StorageClass is "extern" or "static")
        {
            sb.Append(variable.StorageClass).Append(' ');
        }

        if (variable.IsInline)
        {
            sb.Append("inline ");
        }

        if (variable.IsConstexpr)
        {
            sb.Append("constexpr ");
        }

        // The name goes into the declarator: after the type for a plain type, inside the parentheses
        // of a function or array pointer/reference, and before the bounds of an array
        var typeName = SimplifyTypeName(variable.TypeName);
        if (variable.IsConstexpr)
        {
            typeName = RemoveImpliedConst(typeName);
        }

        sb.Append(BuildDeclarator(typeName, variable.Name));
        if (variable.Value != null)
        {
            sb.Append(" = ").Append(variable.Value);
        }

        sb.Append(';');
        return sb.ToString();
    }

    /// <summary>
    ///     Builds the declaration of a class field for display in a signature block, with the name
    ///     placed inside its declarator and the literal value appended when one is known.
    /// </summary>
    /// <remarks>
    ///     Shared by the gradual-disclosure member pages, the combined member pages, and the single-file
    ///     member sections (including compact members) so a field reads the same everywhere. A field
    ///     signature does not show <c>static</c> or <c>constexpr</c>, so the type keeps clang's spelling,
    ///     including the top-level <c>const</c> that <c>constexpr</c> implies (<c>void (*const noop)(int)</c>,
    ///     <c>const int MaxCount = 42</c>); only namespace-scope variables, which show <c>constexpr</c>,
    ///     drop it.
    /// </remarks>
    /// <param name="field">The field to produce a declaration for.</param>
    /// <returns>A declaration such as <c>void (*callback)(int);</c>, <c>int values[4];</c>, or <c>int MaxCount = 42;</c>.</returns>
    internal static string BuildFieldDeclaration(CppField field)
    {
        var declarator = BuildDeclarator(SimplifyTypeName(field.TypeName), field.Name);
        return field.Value is not null ? $"{declarator} = {field.Value};" : $"{declarator};";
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
    ///     <c>Ts (*...callbacks)(int)</c>).
    /// </remarks>
    /// <param name="parameter">The parameter to produce a declarator for.</param>
    /// <returns>The declarator, such as <c>int count</c> or <c>void (*cb)(int)</c>, or the type when unnamed.</returns>
    internal static string BuildParameterDeclarator(CppParameter parameter)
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
    ///     <c>Box&lt;')'&gt; (*cb)(int)</c>) or <c>Box&lt;')'&gt;[2]</c>, is never counted (see
    ///     <see cref="CppSpellingScanner"/>).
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
    ///     skipped: <c>box&lt;void (*)(int)&gt;</c> declares <c>box&lt;void (*)(int)&gt; name</c>. Character and string
    ///     literals are masked first (see <see cref="CppSpellingScanner.MaskLiterals"/>), so a bracket or parenthesis
    ///     inside one is never paired: <c>Box&lt;')'&gt; (*)(int)</c> declares <c>Box&lt;')'&gt; (*cb)(int)</c>. A
    ///     parenthesized expression inside template arguments is masked next (see
    ///     <see cref="MaskTemplateArgumentParentheses"/>), so the member-pointer group <c>(Box&lt;(1 &gt; 2)&gt;::*)</c>
    ///     is still found.
    /// </remarks>
    /// <param name="typeName">The type spelling.</param>
    /// <returns>The offset of the name position, or -1 when the type has no such group.</returns>
    private static int FindDeclaratorGroupEnd(string typeName)
    {
        // Search a copy with the same offsets in which no literal or template argument holds a parenthesis or comparison
        var masked = MaskTemplateArgumentParentheses(CppSpellingScanner.MaskLiterals(typeName));
        for (var close = masked.IndexOf(')'); close >= 0; close = masked.IndexOf(')', close + 1))
        {
            var open = masked.LastIndexOf('(', close);
            if (open < 0)
            {
                return -1;
            }

            // A group nested inside template arguments is part of an argument type
            if (AngleDepthAt(masked, open) > 0)
            {
                continue;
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
    ///     Returns a type spelling in which every parenthesized text inside template arguments, such as the
    ///     <c>(1 &gt; 2)</c> of <c>Box&lt;(1 &gt; 2)&gt;</c> or the <c>(*)</c> and <c>(int)</c> of
    ///     <c>box&lt;void (*)(int)&gt;</c>, is replaced by underscores of the same length.
    /// </summary>
    /// <remarks>
    ///     The offsets stay the same, so <see cref="FindDeclaratorGroupEnd"/> searches the masked text and applies
    ///     its offsets to the original. Masking keeps a parenthesis inside a template argument from being paired
    ///     with a declarator group's parenthesis, and a <c>&gt;</c> comparison inside it from closing the template
    ///     arguments. A <c>(</c> outside template arguments, such as a declarator group or a parameter list, is kept,
    ///     and template arguments inside it are masked the same way. The input must already have its literals masked
    ///     (see <see cref="CppSpellingScanner.MaskLiterals"/>), so a <c>'('</c> or <c>'&lt;'</c> is not taken for a
    ///     bracket. Pure and never throws.
    /// </remarks>
    /// <param name="typeName">The type spelling with its literals masked.</param>
    /// <returns>The masked spelling, the same length as <paramref name="typeName"/>.</returns>
    private static string MaskTemplateArgumentParentheses(string typeName)
    {
        var chars = typeName.ToCharArray();
        var angleDepth = 0;
        var maskDepth = 0;
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (maskDepth > 0 || (c == '(' && angleDepth > 0))
            {
                // Inside a parenthesized template argument: count its parentheses and mask every character
                maskDepth += c switch
                {
                    '(' => 1,
                    ')' => -1,
                    _ => 0,
                };
                chars[i] = '_';
            }
            else if (c == '<')
            {
                angleDepth++;
            }
            else if (c == '>' && angleDepth > 0)
            {
                angleDepth--;
            }
        }

        return new string(chars);
    }

    /// <summary>Returns the number of template-argument lists that are open at an offset of a type spelling.</summary>
    /// <remarks>
    ///     Angle brackets inside a closed group, such as the parameter list of <c>void (*)(box&lt;int&gt;)</c>,
    ///     are balanced and cancel out. The text must have its literals masked, so a <c>'&lt;'</c> does not count.
    /// </remarks>
    /// <param name="text">The type spelling, masked as <see cref="FindDeclaratorGroupEnd"/> masks it.</param>
    /// <param name="offset">The offset to measure the depth at.</param>
    /// <returns>The number of unclosed <c>&lt;</c> before <paramref name="offset"/>.</returns>
    private static int AngleDepthAt(string text, int offset) =>
        text.Take(offset).Sum(c => c switch
        {
            '<' => 1,
            '>' => -1,
            _ => 0,
        });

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
            tp.Name,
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
    ///     Simplifies a C++ type display name by replacing verbose internal STL names
    ///     with their idiomatic user-facing spellings.
    /// </summary>
    /// <param name="typeName">The raw display name from the clang AST <c>type.qualType</c>.</param>
    /// <returns>A more readable type name string.</returns>
    internal static string SimplifyTypeName(string typeName)
    {
        // std::string is a typedef for std::basic_string<char>; replace the internal name
        return typeName
            .Replace("basic_string<char, char_traits<char>, allocator<char>>", "string")
            .Replace("basic_string<char,char_traits<char>,allocator<char>>", "string")
            .Replace("basic_string", "string");
    }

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

        writer.WriteHeading(1, pageName);

        // Accumulate external types across all members on this shared page
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        foreach (var member in members)
        {
            switch (member)
            {
                case CppFunction fn:
                    // Constructors and methods both use WriteFunctionContent but need distinct labels.
                    // Include parameter types in the heading so overloaded functions are distinguishable.
                    var fnKind = fn.IsConstructor ? "Constructor" : "Method";
                    writer.WriteHeading(2, $"{fn.Name}({BuildParameterTypeList(fn)}) ({fnKind})");
                    CppEmitterGradualDisclosure.WriteFunctionContent(writer, fn, new CppFunctionWriteContext(nsDisplayName, cls.Name, cppResolver, combinedCurrentFolder, externalTypes, 3));
                    break;

                case CppField field:
                    writer.WriteHeading(2, $"{field.Name} (Field)");
                    CppEmitterGradualDisclosure.WriteFieldContent(writer, nsDisplayName, cls.Name, field);
                    break;
            }
        }

        WriteExternalTypesSection(writer, externalTypes);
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
            externalTypes.Select(t => new[] { t.TypeString, t.Namespace }));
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
        ///     Initializes a new instance with the given display name and optional doc comment.
        /// </summary>
        /// <param name="displayName">
        ///     The C++ qualified namespace name (e.g. <c>mylib::rendering</c>),
        ///     used as the Markdown page heading.
        /// </param>
        /// <param name="doc">
        ///     The doc comment attached to the namespace declaration, or <see langword="null"/>
        ///     when no namespace-level comment is available.
        /// </param>
        public NamespaceDeclarations(string displayName, CppDocComment? doc = null)
        {
            DisplayName = displayName;
            Doc = doc;
        }

        /// <summary>Gets the C++ qualified namespace name used as the Markdown page heading.</summary>
        public string DisplayName { get; }

        /// <summary>Gets the doc comment attached to the namespace declaration, if any.</summary>
        public CppDocComment? Doc { get; }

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
    int ParametersHeadingLevel = 2);
