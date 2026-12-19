using ApiMark.Core;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Cpp;

/// <summary>
///     Gradual-disclosure emitter for C++ API documentation. Writes one file per namespace,
///     type, and member, creating a navigable tree of Markdown pages.
/// </summary>
internal sealed class CppEmitterGradualDisclosure
{
    /// <summary>Column headers for the file-naming and path-convention table on the index page.</summary>
    private static readonly string[] PathConventionHeaders = ["Symbol kind", "Path pattern"];

    /// <summary>
    ///     Row data for the file-naming and path-convention table on the index page. Every
    ///     <c>{...}</c> segment is the name approved by the shared symbol-name registry, so it is legal on
    ///     Windows and Linux and unique inside its folder (for example <c>Foo&lt;int&gt;</c> becomes
    ///     <c>Foo{int}</c>).
    /// </summary>
    private static readonly string[][] PathConventionRows =
    [
        ["Namespace", "`{Namespace}.md`"],
        ["Type", "`{Namespace}/{TypeName}.md`"],
        ["Member", "`{Namespace}/{TypeName}/{MemberName}.md`"],
        ["Nested type", "`{Namespace}/{OuterType}/{NestedType}.md`"],
        ["Class-scoped type alias", "`{Namespace}/{TypeName}/{AliasName}.md`"],
        ["Free function", "`{Namespace}/{FunctionName}.md`"],
        ["Enum", "`{Namespace}/{EnumName}.md`"],
        ["Type alias", "`{Namespace}/{AliasName}.md`"],
        ["Concept", "`{Namespace}/{ConceptName}.md`"],
        ["Variable", "`{Namespace}/{VariableName}.md`"],
        ["Operators (class)", "`{Namespace}/{TypeName}/operators.md`"],
        ["Operators (namespace)", "`{Namespace}/operators.md`"],
    ];

    /// <summary>Determines whether a name is a C++ operator overload name (see <see cref="CppEmitter.IsOperatorName"/>).</summary>
    /// <param name="name">The function name.</param>
    /// <returns><see langword="true"/> for operator overloads.</returns>
    private static bool IsOperatorName(string name) => CppEmitter.IsOperatorName(name);

    /// <summary>Column/heading label for a member's return-value documentation.</summary>
    private const string ReturnsLabel = "Returns";

    /// <summary>Column/heading label for a table or section listing operator overloads.</summary>
    private const string OperatorsLabel = "Operators";

    /// <summary>Parent emitter providing options and shared helper methods.</summary>
    private readonly CppEmitter _emitter;

    /// <summary>The approved file names of every page; the only source of file and link paths.</summary>
    private readonly CppNames _names;

    /// <summary>Namespace declarations collected during parse, sorted by namespace key.</summary>
    private readonly SortedDictionary<string, CppEmitter.NamespaceDeclarations> _namespaceDecls;

    /// <summary>Type link resolver built from the parsed namespace declarations.</summary>
    private readonly CppTypeLinkResolver _cppResolver;

    /// <summary>Initializes a new gradual-disclosure emitter.</summary>
    /// <param name="emitter">Parent emitter providing options and shared helper methods.</param>
    /// <param name="namespaceDecls">Namespace declarations collected during parse, sorted by namespace key.</param>
    /// <param name="cppResolver">Type link resolver built from the parsed namespace declarations.</param>
    internal CppEmitterGradualDisclosure(
        CppEmitter emitter,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> namespaceDecls,
        CppTypeLinkResolver cppResolver)
    {
        _emitter = emitter;
        _names = emitter.Names;
        _namespaceDecls = namespaceDecls;
        _cppResolver = cppResolver;
    }

    // =========================================================================
    // Entry point
    // =========================================================================

    /// <summary>
    ///     Emits the full gradual-disclosure Markdown tree: one library index page,
    ///     one namespace summary per namespace, one type page per class, and
    ///     one detail page per member.
    /// </summary>
    /// <param name="factory">Factory used to create per-file Markdown writers.</param>
    /// <param name="config">Emission configuration including heading depth and format.</param>
    /// <param name="context">Logging and diagnostic context.</param>
    internal void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        EmitGradualDisclosure(factory, config.Title);
    }

    /// <summary>
    ///     Writes the complete gradual-disclosure tree starting with the API index page,
    ///     then iterating over all namespace declarations.
    /// </summary>
    /// <param name="factory">Factory used to create per-file Markdown writers.</param>
    /// <param name="title">Index page heading text, or <see langword="null"/> for the default.</param>
    private void EmitGradualDisclosure(IMarkdownWriterFactory factory, string? title)
    {
        // Write the library entrypoint page listing all discovered namespaces
        WriteApiPage(factory, _namespaceDecls, title);

        // Write one namespace summary page per namespace, one type page per owned class,
        // one detail page per owned free function, and one detail page per owned enum
        foreach (var (nsKey, nsDecls) in _namespaceDecls)
        {
            var nsRegistryKey = CppNames.NamespaceKey(nsKey);
            WriteNamespacePage(factory, nsKey, nsDecls, _cppResolver);
            foreach (var cls in nsDecls.Classes)
            {
                WriteTypePage(new CppTypePageWriteContext(factory, nsRegistryKey, nsDecls.DisplayName, cls, _cppResolver, _names));
                WriteNestedTypePages(factory, nsRegistryKey, nsDecls.DisplayName, cls, _cppResolver);
            }

            // Partition free functions into regular functions and operator overloads; all operator
            // overloads share a single operators.md page instead of producing individual files
            var nsOperatorFunctions = nsDecls.FreeFunctions
                .Where(fn => IsOperatorName(fn.Name))
                .ToList();

            // Overloads of one function share one page named after the function
            foreach (var overloads in nsDecls.FreeFunctions
                .Where(fn => !IsOperatorName(fn.Name))
                .GroupBy(fn => fn.Name, StringComparer.Ordinal))
            {
                WriteFreeFunctionPage(factory, nsRegistryKey, nsDecls.DisplayName, overloads.ToList(), _cppResolver);
            }

            if (nsOperatorFunctions.Count > 0)
            {
                WriteNamespaceOperatorsPage(factory, nsRegistryKey, nsDecls.DisplayName, nsOperatorFunctions, _cppResolver);
            }

            // Write one enum detail page per owned enum declared in this namespace
            foreach (var en in nsDecls.Enums)
            {
                WriteEnumPage(factory, nsRegistryKey, nsDecls.DisplayName, en);
            }

            // Write one type alias page per owned using-alias declared in this namespace
            foreach (var alias in nsDecls.TypeAliases)
            {
                WriteTypeAliasPage(factory, nsRegistryKey, nsDecls.DisplayName, alias, _cppResolver);
            }

            // Write one concept page per owned C++20 concept declared in this namespace
            foreach (var concept in nsDecls.Concepts)
            {
                WriteConceptPage(factory, nsRegistryKey, nsDecls.DisplayName, concept);
            }

            // Write one variable page per owned namespace-scope variable or variable template
            foreach (var variable in nsDecls.Variables)
            {
                WriteVariablePage(factory, nsRegistryKey, nsDecls.DisplayName, variable, _cppResolver);
            }
        }
    }

    // =========================================================================
    // Page writers
    // =========================================================================

    /// <summary>
    ///     Writes the library entrypoint <c>api.md</c> listing all documented namespaces.
    /// </summary>
    /// <param name="factory">Factory for creating the output writer.</param>
    /// <param name="namespaces">All documented namespaces grouped and sorted by key.</param>
    /// <param name="title">
    ///     Heading text from <see cref="EmitConfig.Title"/>, or <see langword="null"/> for the
    ///     default <c>{LibraryName} API Reference</c>.
    /// </param>
    private void WriteApiPage(
        IMarkdownWriterFactory factory,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> namespaces,
        string? title)
    {
        using var writer = factory.CreateMarkdown("", "api");
        writer.WriteHeading(1, title ?? $"{_emitter.Options.LibraryName} API Reference");

        // Emit optional library description paragraph
        if (!string.IsNullOrWhiteSpace(_emitter.Options.Description))
        {
            writer.WriteParagraph(_emitter.Options.Description);
        }

        if (namespaces.Count == 0)
        {
            // Emit a fallback paragraph so api.md is never completely empty
            writer.WriteParagraph("No public API declarations found.");
            writer.Complete();
            return;
        }

        // All-namespaces table — lists every namespace so AI agents get a complete map in one read.
        // Declarations count reflects only declarations directly in each namespace
        var headers = new[] { "Namespace", "Declarations", CppEmitter.DescriptionColumnHeader };
        var rows = namespaces.Select(kv =>
        {
            var nsDecls = kv.Value;
            var declarationCount = nsDecls.Classes.Count + nsDecls.Enums.Count + nsDecls.FreeFunctions.Count + nsDecls.TypeAliases.Count + nsDecls.Concepts.Count + nsDecls.Variables.Count;
            var description = CppEmitter.GetNamespaceDescription(nsDecls);
            return new[] { $"[{MarkdownEscaper.Escape(nsDecls.DisplayName)}]({_names.Link(string.Empty, CppNames.NamespaceKey(kv.Key))})", declarationCount.ToString(), description };
        });
        writer.WriteTable(headers, rows);

        // Path convention appendix — helps AI agents navigate without a separate resolver
        writer.WriteHeading(2, "File Naming and Path Convention");
        writer.WriteParagraph("Documentation paths are derived deterministically from fully-qualified symbol names. Namespace separators (`::`) are replaced with `.` in file and folder names. When two symbols in one folder would share a name (ignoring case), the first keeps the plain name and the other receives a numeric suffix such as `-2`.");
        writer.WriteTable(PathConventionHeaders, PathConventionRows);
        writer.Complete();
    }

    /// <summary>
    ///     Writes the type page for a single C++ class or struct, including the qualified
    ///     name, an optional template declaration, an optional <c>#include</c> directive,
    ///     summary, base types, and grouped member sub-tables for constructors, methods, and fields.
    /// </summary>
    /// <param name="ctx">The type-page context encapsulating factory, namespace, class, and resolver.</param>
    private void WriteTypePage(CppTypePageWriteContext ctx)
    {
        // Build the template parameter suffix (e.g. "<T>" for template<typename T> class Stack)
        var templateParamDisplay = CppEmitter.BuildTemplateParamDisplay(ctx.Class);
        var displayName = string.IsNullOrEmpty(templateParamDisplay)
            ? ctx.Class.Name
            : $"{ctx.Class.Name}{templateParamDisplay}";

        // Fully-qualified name for the signature comment (e.g. "fixtures::Stack<T>")
        var qualifiedClassName = string.IsNullOrEmpty(ctx.NsDisplayName)
            ? displayName
            : $"{ctx.NsDisplayName}::{displayName}";

        using var writer = ctx.Factory.CreateMarkdown(ctx.PageDirectory, _names.Name(ctx.ClassKey));
        writer.WriteHeading(1, MarkdownEscaper.Escape(displayName));
        WriteClassSignatureBlock(writer, ctx.Class, qualifiedClassName);

        // Emit summary from doc comment, or placeholder when no comment is present
        var typeSummary = CppEmitter.GetSummary(ctx.Class.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(typeSummary) ? typeSummary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var typeDetails = CppEmitter.GetDetails(ctx.Class.Doc);
        if (!string.IsNullOrEmpty(typeDetails))
        {
            writer.WriteParagraph(typeDetails);
        }

        // Emit @note as a blockquote when present
        var typeNote = CppEmitter.GetNote(ctx.Class.Doc);
        if (!string.IsNullOrEmpty(typeNote))
        {
            writer.WriteParagraph($"> **Note:** {typeNote}");
        }

        // Emit @code example block when present
        var typeExample = CppEmitter.GetExample(ctx.Class.Doc);
        if (!string.IsNullOrEmpty(typeExample))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(ctx.Class.Doc), typeExample);
        }

        CppEmitter.WriteTemplateParametersSection(writer, 2, ctx.Class.TemplateParams, ctx.Class.Doc);
        WriteClassBaseTypesParagraph(writer, ctx.Class);

        // Collect visible constructors, methods, and fields; sorted alphabetically for deterministic output
        var visibleCtors = _emitter.GetVisibleConstructors(ctx.Class).OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var visibleMethods = _emitter.GetVisibleMethods(ctx.Class).OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
        var visibleFields = _emitter.GetVisibleFields(ctx.Class).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        var visibleUsingDeclarations = _emitter.GetVisibleUsingDeclarations(ctx.Class).ToList();

        // Accumulate external type references found in type-column cells on this page
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Early exit when the class has no members, no nested classes, no type aliases, and no
        // using-declarations — emitting an empty page with only the signature and summary is still valid output
        if (visibleCtors.Count == 0 && visibleMethods.Count == 0 && visibleFields.Count == 0
            && ctx.Class.NestedClasses.Count == 0 && ctx.Class.TypeAliases.Count == 0 && ctx.Class.Enums.Count == 0
            && visibleUsingDeclarations.Count == 0)
        {
            writer.Complete();
            return;
        }

        // Partition methods into operator overloads and regular methods; operator overloads are
        // grouped onto a single operators.md page to prevent file-name collisions
        var operatorMethods = visibleMethods
            .Where(m => IsOperatorName(m.Name))
            .ToList();
        var regularMethods = visibleMethods
            .Where(m => !IsOperatorName(m.Name))
            .ToList();

        // Group the visible members by exact name: overloads share one page, while names that differ
        // only in case get separate pages whose file names the registry has already made unique
        var allMembers = new List<object>(
            visibleCtors.Cast<object>()
                .Concat(regularMethods.Cast<object>())
                .Concat(visibleFields.Cast<object>()));

        var memberGroups = new Dictionary<string, List<object>>(StringComparer.Ordinal);
        foreach (var member in allMembers)
        {
            var baseName = CppEmitter.GetMemberBaseName(member, ctx.Class.Name);
            if (!memberGroups.TryGetValue(baseName, out var list))
            {
                list = [];
                memberGroups[baseName] = list;
            }

            list.Add(member);
        }

        var writtenKeys = new HashSet<string>(StringComparer.Ordinal);
        var ctorRows = new List<string[]>();
        var methodRows = new List<string[]>();
        var fieldRows = new List<string[]>();

        foreach (var ctor in visibleCtors)
        {
            ProcessClassConstructorMember(ctx, ctor, memberGroups, writtenKeys, ctorRows);
        }

        foreach (var method in regularMethods)
        {
            ProcessClassMethodMember(ctx, method, memberGroups, writtenKeys, methodRows, externalTypes);
        }

        foreach (var field in visibleFields)
        {
            ProcessClassFieldMember(ctx, field, memberGroups, writtenKeys, fieldRows, externalTypes);
        }

        WriteClassMemberTables(writer, ctx, operatorMethods, ctorRows, methodRows, fieldRows, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Emits the fenced C++ signature block for a class, including the qualified name comment,
    ///     optional template declaration, <c>#include</c> directive, and optional class declaration line.
    /// </summary>
    private void WriteClassSignatureBlock(IMarkdownWriter writer, CppClass cls, string qualifiedClassName)
    {
        var sourceFile = cls.Location?.File;
        if (string.IsNullOrEmpty(sourceFile))
        {
            return;
        }

        var includePath = _emitter.GetIncludePath(sourceFile);
        var sigParts = new List<string> { $"// {qualifiedClassName}" };

        // Prepend the template<...> line when the class is a template so the signature
        // is a valid, copy-pasteable C++ forward-declaration fragment
        var templateDecl = CppEmitter.BuildTemplateDeclaration(cls);
        if (!string.IsNullOrEmpty(templateDecl))
        {
            sigParts.Add(templateDecl);
        }

        sigParts.Add($"#include \"{includePath}\"");

        // Append the class declaration line when the class is marked final or has base types
        if (cls.IsFinal || cls.BaseTypes.Count > 0)
        {
            sigParts.Add(CppEmitter.BuildClassDeclaration(cls));
        }

        writer.WriteSignature("cpp", string.Join("\n", sigParts));
    }

    /// <summary>
    ///     Emits the <c>**Inherits**: …</c> paragraph listing simplified base type names when
    ///     the class has one or more public base types.
    /// </summary>
    private static void WriteClassBaseTypesParagraph(IMarkdownWriter writer, CppClass cls)
    {
        if (cls.BaseTypes.Count == 0)
        {
            return;
        }

        var baseNames = cls.BaseTypes
            .Select(bt => CppEmitter.SimplifyTypeName(bt.Name))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();
        if (baseNames.Count > 0)
        {
            writer.WriteParagraph($"**Inherits**: {string.Join(", ", baseNames.Select(MarkdownEscaper.Escape))}");
        }
    }

    /// <summary>
    ///     Processes a single constructor by writing its detail page (or a shared collision page)
    ///     and appending the appropriate row to <paramref name="ctorRows"/>.
    /// </summary>
    private static void ProcessClassConstructorMember(
        CppTypePageWriteContext ctx,
        CppFunction ctor,
        Dictionary<string, List<object>> memberGroups,
        HashSet<string> writtenKeys,
        List<string[]> ctorRows)
    {
        var baseName = CppEmitter.GetMemberBaseName(ctor, ctx.Class.Name);
        var memberKey = WriteMemberGroupPage(ctx, baseName, memberGroups[baseName], writtenKeys);
        var ctorSummary = CppEmitter.GetSummary(ctor.Doc) ?? CppEmitter.NoDescriptionPlaceholder;

        // Show simplified parameter types in the link text so readers can
        // distinguish overloaded constructors at a glance
        var paramTypes = CppEmitter.BuildParameterTypeList(ctor);
        var linkText = MarkdownEscaper.Escape($"{ctx.Class.Name}({paramTypes})");

        ctorRows.Add(new[] { $"[{linkText}]({ctx.Link(memberKey)})", ctorSummary });
    }

    /// <summary>
    ///     Writes the page of a member name once, as a single-member page or, when overloads share
    ///     the name, as a combined page, and returns the registry key of that page.
    /// </summary>
    private static string WriteMemberGroupPage(
        CppTypePageWriteContext ctx,
        string baseName,
        List<object> group,
        HashSet<string> writtenKeys)
    {
        var memberKey = CppNames.MemberKey(ctx.ClassKey, baseName);
        if (writtenKeys.Add(baseName))
        {
            if (group.Count == 1)
            {
                WriteMemberPage(ctx.Factory, ctx.Names, memberKey, ctx.NsDisplayName, ctx.Class, group[0], ctx.CppResolver);
            }
            else
            {
                CppEmitter.WriteCombinedMemberPage(ctx.Factory, ctx.Names, ctx.ClassKey, ctx.NsDisplayName, ctx.Class, group, ctx.CppResolver);
            }
        }

        return memberKey;
    }

    /// <summary>
    ///     Processes a single regular method by writing its detail page (or a shared collision page)
    ///     and appending the appropriate row to <paramref name="methodRows"/>.
    /// </summary>
    private static void ProcessClassMethodMember(
        CppTypePageWriteContext ctx,
        CppFunction method,
        Dictionary<string, List<object>> memberGroups,
        HashSet<string> writtenKeys,
        List<string[]> methodRows,
        SortedSet<CppExternalTypeInfo> externalTypes)
    {
        var baseName = CppEmitter.GetMemberBaseName(method, ctx.Class.Name);
        var memberKey = WriteMemberGroupPage(ctx, baseName, memberGroups[baseName], writtenKeys);
        var methodSummary = CppEmitter.GetSummary(method.Doc) ?? CppEmitter.NoDescriptionPlaceholder;

        // Linkify the return type cell using the type link resolver (folder of the type page)
        var returnType = ctx.CppResolver.Linkify(CppEmitter.SimplifyTypeName(method.ReturnTypeName), ctx.PageDirectory, externalTypes)!;

        // Show simplified parameter types in the link text so readers can
        // distinguish overloaded methods at a glance
        var methodParamTypes = CppEmitter.BuildParameterTypeList(method);
        var linkText = MarkdownEscaper.Escape($"{method.Name}({methodParamTypes})");
        methodRows.Add(new[] { $"[{linkText}]({ctx.Link(memberKey)})", returnType, methodSummary });
    }

    /// <summary>
    ///     Processes a single field by writing its detail page (or a shared collision page)
    ///     and appending the appropriate row to <paramref name="fieldRows"/>.
    /// </summary>
    private static void ProcessClassFieldMember(
        CppTypePageWriteContext ctx,
        CppField field,
        Dictionary<string, List<object>> memberGroups,
        HashSet<string> writtenKeys,
        List<string[]> fieldRows,
        SortedSet<CppExternalTypeInfo> externalTypes)
    {
        var baseName = CppEmitter.GetMemberBaseName(field, ctx.Class.Name);
        var memberKey = WriteMemberGroupPage(ctx, baseName, memberGroups[baseName], writtenKeys);
        var fieldSummary = CppEmitter.GetSummary(field.Doc) ?? CppEmitter.NoDescriptionPlaceholder;

        // Linkify the field type cell using the type link resolver (folder of the type page)
        var typeName = ctx.CppResolver.Linkify(CppEmitter.SimplifyTypeName(field.TypeName), ctx.PageDirectory, externalTypes)!;

        fieldRows.Add(new[] { $"[{MarkdownEscaper.Escape(field.Name)}]({ctx.Link(memberKey)})", typeName, fieldSummary });
    }

    /// <summary>
    ///     Emits all member sub-tables (Constructors, Methods, Fields, Operators, Nested Classes,
    ///     Enums, Type Aliases, and Using Declarations) onto the type page in canonical section order.
    /// </summary>
    private void WriteClassMemberTables(
        IMarkdownWriter writer,
        CppTypePageWriteContext ctx,
        List<CppFunction> operatorMethods,
        List<string[]> ctorRows,
        List<string[]> methodRows,
        List<string[]> fieldRows,
        SortedSet<CppExternalTypeInfo> externalTypes)
    {
        // Emit grouped sub-tables in the canonical order: Constructors, Methods, Fields
        if (ctorRows.Count > 0)
        {
            writer.WriteHeading(2, "Constructors");
            writer.WriteTable(new[] { "Constructor", CppEmitter.DescriptionColumnHeader }, ctorRows);
        }

        if (methodRows.Count > 0)
        {
            writer.WriteHeading(2, "Methods");
            writer.WriteTable(new[] { "Member", ReturnsLabel, CppEmitter.DescriptionColumnHeader }, methodRows);
        }

        if (fieldRows.Count > 0)
        {
            writer.WriteHeading(2, "Fields");
            writer.WriteTable(new[] { "Member", "Type", CppEmitter.DescriptionColumnHeader }, fieldRows);
        }

        // Emit Operators section when the class has operator overloads — all operators share
        // a single page to prevent file-name collisions between operator+, operator-, etc.
        if (operatorMethods.Count > 0)
        {
            WriteClassOperatorsPage(ctx, operatorMethods);
            writer.WriteHeading(2, OperatorsLabel);
            writer.WriteTable(
                new[] { OperatorsLabel, CppEmitter.DescriptionColumnHeader },
                new[] { new[] { $"[operators]({ctx.Link(CppNames.OperatorsKey(ctx.ClassKey))})", "Operator overloads" } });
        }

        // Emit Nested Classes table so readers can discover inner types without browsing the header
        if (ctx.Class.NestedClasses.Count > 0)
        {
            writer.WriteHeading(2, "Nested Classes");
            var nestedHeaders = new[] { "Type", CppEmitter.DescriptionColumnHeader };
            var nestedRows = CppEmitter.OrderClasses(ctx.Class.NestedClasses)
                .Select(nested =>
                {
                    var summary = CppEmitter.GetSummary(nested.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    return new[] { $"[{MarkdownEscaper.Escape(nested.Name)}]({ctx.Link(CppNames.ClassKey(ctx.ClassKey, nested.Name))})", summary };
                });
            writer.WriteTable(nestedHeaders, nestedRows);
        }

        // Emit Enums table for public nested enums, which have their own pages in the class folder
        if (ctx.Class.Enums.Count > 0)
        {
            writer.WriteHeading(2, "Enums");
            var enumRows = ctx.Class.Enums
                .OrderBy(e => e.Name, StringComparer.Ordinal)
                .Select(en =>
                {
                    var summary = CppEmitter.GetSummary(en.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    return new[] { $"[{MarkdownEscaper.Escape(en.Name)}]({ctx.Link(CppNames.EnumKey(ctx.ClassKey, en.Name))})", summary };
                });
            writer.WriteTable(new[] { "Enum", CppEmitter.DescriptionColumnHeader }, enumRows);
        }

        // Emit Type Aliases table for public class-scoped using-aliases
        if (ctx.Class.TypeAliases.Count > 0)
        {
            writer.WriteHeading(2, "Type Aliases");
            var aliasHeaders = new[] { "Alias", "Underlying Type", CppEmitter.DescriptionColumnHeader };
            var aliasRows = ctx.Class.TypeAliases
                .OrderBy(a => a.Name, StringComparer.Ordinal)
                .Select(alias =>
                {
                    var summary = CppEmitter.GetSummary(alias.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    var underlying = ctx.CppResolver.Linkify(CppEmitter.SimplifyTypeName(alias.UnderlyingTypeName), ctx.PageDirectory, externalTypes)!;
                    return new[] { $"[{MarkdownEscaper.Escape(alias.Name)}]({ctx.Link(CppNames.AliasKey(ctx.ClassKey, alias.Name))})", underlying, summary };
                });
            writer.WriteTable(aliasHeaders, aliasRows);
        }

        // Emit the dependent using-declarations as written; they name no resolvable member, so they get no pages
        var usingRows = _emitter.GetVisibleUsingDeclarations(ctx.Class)
            .Select(u => new[] { MarkdownEscaper.CodeSpan(u.Declaration), CppEmitter.GetSummary(u.Doc) ?? CppEmitter.NoDescriptionPlaceholder })
            .ToList();
        if (usingRows.Count > 0)
        {
            writer.WriteHeading(2, "Using Declarations");
            writer.WriteTable(new[] { "Declaration", CppEmitter.DescriptionColumnHeader }, usingRows);
        }

        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
    }

    /// <summary>
    ///     Recursively writes type alias pages, nested enum pages, and nested class pages for a class.
    /// </summary>
    private void WriteNestedTypePages(
        IMarkdownWriterFactory factory,
        string parentKey,
        string parentDisplayName,
        CppClass cls,
        CppTypeLinkResolver cppResolver)
    {
        // The class key and display name form the base for all children of this class
        var clsKey = CppNames.ClassKey(parentKey, cls.Name);
        var clsDisplayName = $"{parentDisplayName}::{cls.Name}";

        // Write one type alias page per public class-scoped using-alias
        foreach (var alias in cls.TypeAliases)
        {
            WriteTypeAliasPage(factory, clsKey, clsDisplayName, alias, cppResolver);
        }

        // Write one enum page per public nested enum
        foreach (var en in cls.Enums)
        {
            WriteEnumPage(factory, clsKey, clsDisplayName, en);
        }

        // Write one type page per public nested class and recurse into its own children
        foreach (var nested in cls.NestedClasses)
        {
            WriteTypePage(new CppTypePageWriteContext(factory, clsKey, clsDisplayName, nested, cppResolver, _names));
            WriteNestedTypePages(factory, clsKey, clsDisplayName, nested, cppResolver);
        }
    }

    /// <summary>
    ///     Writes the combined operator overloads page for a class.
    /// </summary>
    private void WriteClassOperatorsPage(
        CppTypePageWriteContext ctx,
        IReadOnlyList<CppFunction> operators)
    {
        var cls = ctx.Class;
        var nsDisplayName = ctx.NsDisplayName;
        var opsKey = CppNames.OperatorsKey(ctx.ClassKey);
        var opsCurrentFolder = _names.Directory(opsKey);
        using var writer = ctx.Factory.CreateMarkdown(opsCurrentFolder, _names.Name(opsKey));
        writer.WriteHeading(1, OperatorsLabel);
        // Emit the qualified class name comment and #include directive from the first operator
        // that has source location information — gives readers context without browsing headers
        var qualifiedClassName = string.IsNullOrEmpty(nsDisplayName)
            ? cls.Name
            : $"{nsDisplayName}::{cls.Name}";
        var firstWithLocation = operators.FirstOrDefault(op => op.Location != null);
        if (firstWithLocation != null)
        {
            var includePath = _emitter.GetIncludePath(firstWithLocation.Location!.File);
            writer.WriteSignature("cpp", $"// {qualifiedClassName}\n#include \"{includePath}\"");
        }

        writer.WriteParagraph($"Operator overloads for {MarkdownEscaper.Escape(cls.Name)}.");

        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Emit an H2 section for each operator so readers can locate a specific overload quickly
        foreach (var op in operators)
        {
            var paramTypes = CppEmitter.BuildParameterTypeList(op);
            writer.WriteHeading(2, MarkdownEscaper.Escape($"{op.Name}({paramTypes})"));
            WriteFunctionContent(writer, op, new CppFunctionWriteContext(nsDisplayName, cls.Name, ctx.CppResolver, opsCurrentFolder, externalTypes, 3));
        }

        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Writes the combined operator overloads page for a namespace.
    /// </summary>
    private void WriteNamespaceOperatorsPage(
        IMarkdownWriterFactory factory,
        string nsRegistryKey,
        string nsDisplayName,
        IReadOnlyList<CppFunction> operators,
        CppTypeLinkResolver cppResolver)
    {
        var opsKey = CppNames.OperatorsKey(nsRegistryKey);
        var opsCurrentFolder = _names.Directory(opsKey);
        using var writer = factory.CreateMarkdown(opsCurrentFolder, _names.Name(opsKey));
        writer.WriteHeading(1, OperatorsLabel);
        // Emit the qualified name comment and #include directive from the first operator that
        // has source location information so readers know which header to include
        var firstWithLocation = operators.FirstOrDefault(op => op.Location != null);
        if (firstWithLocation != null)
        {
            var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
                ? firstWithLocation.Name
                : $"{nsDisplayName}::{firstWithLocation.Name}";
            var includePath = _emitter.GetIncludePath(firstWithLocation.Location!.File);
            writer.WriteSignature("cpp", $"// {qualifiedName}\n#include \"{includePath}\"");
        }

        var displayNs = string.IsNullOrEmpty(nsDisplayName) ? CppEmitter.GlobalNamespaceKey : nsDisplayName;
        writer.WriteParagraph($"Operator overloads in the {MarkdownEscaper.Escape(displayNs)} namespace.");

        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Emit an H2 section for each operator so readers can locate a specific overload quickly
        foreach (var op in operators)
        {
            var paramTypes = CppEmitter.BuildParameterTypeList(op);
            writer.WriteHeading(2, MarkdownEscaper.Escape($"{op.Name}({paramTypes})"));
            WriteFreeFunctionContent(writer, nsDisplayName, op, cppResolver, opsCurrentFolder, externalTypes, parametersHeadingLevel: 3);
        }

        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Writes the detail page for a single namespace-level free function.
    /// </summary>
    private void WriteFreeFunctionPage(
        IMarkdownWriterFactory factory,
        string nsRegistryKey,
        string nsDisplayName,
        List<CppFunction> overloads,
        CppTypeLinkResolver cppResolver)
    {
        var fnKey = CppNames.FunctionKey(nsRegistryKey, overloads[0].Name);
        var fnCurrentFolder = _names.Directory(fnKey);
        using var writer = factory.CreateMarkdown(fnCurrentFolder, _names.Name(fnKey));
        writer.WriteHeading(1, MarkdownEscaper.Escape(overloads[0].Name));
        var externalTypes = new SortedSet<CppExternalTypeInfo>();
        if (overloads.Count == 1)
        {
            WriteFreeFunctionContent(writer, nsDisplayName, overloads[0], cppResolver, fnCurrentFolder, externalTypes);
        }
        else
        {
            // Overloads share one page; each gets its own section
            foreach (var fn in overloads)
            {
                var paramTypes = CppEmitter.BuildParameterTypeList(fn);
                writer.WriteHeading(2, MarkdownEscaper.Escape($"{fn.Name}({paramTypes})"));
                WriteFreeFunctionContent(writer, nsDisplayName, fn, cppResolver, fnCurrentFolder, externalTypes, parametersHeadingLevel: 3);
            }
        }

        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Writes the body content for a namespace-level free function page without the heading.
    /// </summary>
    private void WriteFreeFunctionContent(
        IMarkdownWriter writer,
        string nsDisplayName,
        CppFunction fn,
        CppTypeLinkResolver cppResolver,
        string currentFolder,
        ISet<CppExternalTypeInfo> externalTypes,
        int parametersHeadingLevel = 2)
    {
        // Emit the fully-qualified name as a comment followed by the optional #include
        // directive and C++ signature so that an AI reader has all context needed to
        // use the function without browsing the header tree
        var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
            ? fn.Name
            : $"{nsDisplayName}::{fn.Name}";
        // A function template shows its template header on the line before the signature
        var signature = CppEmitter.BuildFunctionDeclaration(fn);
        if (fn.Location != null)
        {
            var includePath = _emitter.GetIncludePath(fn.Location.File);
            writer.WriteSignature("cpp", $"// {qualifiedName}\n#include \"{includePath}\"\n{signature}");
        }
        else
        {
            writer.WriteSignature("cpp", $"// {qualifiedName}\n{signature}");
        }

        // Emit summary from doc comment or placeholder when no comment is present
        var summary = CppEmitter.GetSummary(fn.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var details = CppEmitter.GetDetails(fn.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        // Emit @note as a blockquote when present
        var note = CppEmitter.GetNote(fn.Doc);
        if (!string.IsNullOrEmpty(note))
        {
            writer.WriteParagraph($"> **Note:** {note}");
        }

        // Emit @code example block when present
        var example = CppEmitter.GetExample(fn.Doc);
        if (!string.IsNullOrEmpty(example))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(fn.Doc), example);
        }

        CppEmitter.WriteTemplateParametersSection(writer, parametersHeadingLevel, fn.TemplateParams, fn.Doc);

        // Emit parameter table when the function has at least one parameter
        if (fn.Parameters.Count > 0)
        {
            writer.WriteHeading(parametersHeadingLevel, "Parameters");
            var paramHeaders = new[] { "Parameter", "Type", CppEmitter.DescriptionColumnHeader };

            // Linkify parameter type cells; resolver tracks external types encountered
            var paramRows = fn.Parameters.Select(p =>
                new[] { MarkdownEscaper.Escape(p.Name), cppResolver.Linkify(CppEmitter.SimplifyTypeName(p.TypeName), currentFolder, externalTypes)!, CppEmitter.GetParamDescription(fn.Doc, p.Name) ?? CppEmitter.NoDescriptionPlaceholder });
            writer.WriteTable(paramHeaders, paramRows);
        }

        // Emit return description when the function is not void
        var returnTypeName = CppEmitter.SimplifyTypeName(fn.ReturnTypeName);
        if (!string.Equals(returnTypeName, "void", StringComparison.Ordinal))
        {
            // Always linkify/track the return type even when a doc description is present
            var linkedReturnType = cppResolver.Linkify(returnTypeName, currentFolder, externalTypes)!;
            writer.WriteHeading(parametersHeadingLevel, ReturnsLabel);
            var returnDescription = CppEmitter.GetReturnDescription(fn.Doc);
            writer.WriteParagraph(!string.IsNullOrEmpty(returnDescription) ? returnDescription : linkedReturnType);
        }

    }

    /// <summary>
    ///     Writes the detail page for a single class member (method or field).
    /// </summary>
    private static void WriteMemberPage(
        IMarkdownWriterFactory factory,
        CppNames names,
        string memberKey,
        string nsDisplayName,
        CppClass cls,
        object member,
        CppTypeLinkResolver cppResolver)
    {
        var memberCurrentFolder = names.Directory(memberKey);
        using var memberWriter = factory.CreateMarkdown(memberCurrentFolder, names.Name(memberKey));

        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Dispatch to the appropriate page writer based on the concrete member type
        switch (member)
        {
            case CppFunction method:
                WriteFunctionPage(memberWriter, nsDisplayName, cls.Name, method, cppResolver, memberCurrentFolder, externalTypes);
                break;

            case CppField field:
                WriteFieldPage(memberWriter, nsDisplayName, cls.Name, field);
                break;
        }

        CppEmitter.WriteExternalTypesSection(memberWriter, externalTypes);
        memberWriter.Complete();
    }

    /// <summary>
    ///     Writes the detail content for a method member page.
    /// </summary>
    private static void WriteFunctionPage(
        IMarkdownWriter writer,
        string nsDisplayName,
        string className,
        CppFunction method,
        CppTypeLinkResolver cppResolver,
        string currentFolder,
        ISet<CppExternalTypeInfo> externalTypes)
    {
        writer.WriteHeading(1, MarkdownEscaper.Escape($"{className}.{method.Name}"));
        WriteFunctionContent(writer, method, new CppFunctionWriteContext(nsDisplayName, className, cppResolver, currentFolder, externalTypes));
    }

    /// <summary>
    ///     Writes the body content for a method member page without the heading.
    ///     Also called from <see cref="CppEmitter.WriteCombinedMemberPage"/>.
    /// </summary>
    internal static void WriteFunctionContent(
        IMarkdownWriter writer,
        CppFunction method,
        CppFunctionWriteContext ctx)
    {
        // Emit the fully-qualified name as a comment followed by the C++ signature so that
        // an AI reader has the namespace and class context needed to call the member correctly;
        // a member function template shows its template header on the line before the signature
        var qualifiedName = string.IsNullOrEmpty(ctx.NsDisplayName)
            ? $"{ctx.ClassName}::{method.Name}"
            : $"{ctx.NsDisplayName}::{ctx.ClassName}::{method.Name}";
        var signature = CppEmitter.BuildFunctionDeclaration(method);
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{signature}");

        // Emit summary from doc comment or placeholder
        var summary = CppEmitter.GetSummary(method.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var details = CppEmitter.GetDetails(method.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        // Emit @note as a blockquote when present
        var note = CppEmitter.GetNote(method.Doc);
        if (!string.IsNullOrEmpty(note))
        {
            writer.WriteParagraph($"> **Note:** {note}");
        }

        // Emit @code example block when present
        var example = CppEmitter.GetExample(method.Doc);
        if (!string.IsNullOrEmpty(example))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(method.Doc), example);
        }

        CppEmitter.WriteTemplateParametersSection(writer, ctx.ParametersHeadingLevel, method.TemplateParams, method.Doc);

        // Emit parameter table when the method has at least one parameter
        if (method.Parameters.Count > 0)
        {
            writer.WriteHeading(ctx.ParametersHeadingLevel, "Parameters");
            var paramHeaders = new[] { "Parameter", "Type", CppEmitter.DescriptionColumnHeader };

            // Linkify parameter type cells; resolver tracks external types encountered
            var paramRows = method.Parameters.Select(p =>
                new[] { MarkdownEscaper.Escape(p.Name), ctx.CppResolver.Linkify(CppEmitter.SimplifyTypeName(p.TypeName), ctx.CurrentFolder, ctx.ExternalTypes)!, CppEmitter.GetParamDescription(method.Doc, p.Name) ?? CppEmitter.NoDescriptionPlaceholder });
            writer.WriteTable(paramHeaders, paramRows);
        }

        // Emit return description when the method is not void and is not a constructor;
        // constructors have no return type so the return section would be meaningless
        if (!method.IsConstructor)
        {
            var returnTypeName = CppEmitter.SimplifyTypeName(method.ReturnTypeName);
            if (!string.Equals(returnTypeName, "void", StringComparison.Ordinal))
            {
                // Always linkify/track the return type even when a doc description is present
                var linkedReturnType = ctx.CppResolver.Linkify(returnTypeName, ctx.CurrentFolder, ctx.ExternalTypes)!;
                writer.WriteHeading(ctx.ParametersHeadingLevel, ReturnsLabel);
                var returnDescription = CppEmitter.GetReturnDescription(method.Doc);
                writer.WriteParagraph(!string.IsNullOrEmpty(returnDescription) ? returnDescription : linkedReturnType);
            }
        }
    }

    /// <summary>
    ///     Writes the detail content for a field member page.
    /// </summary>
    private static void WriteFieldPage(
        IMarkdownWriter writer,
        string nsDisplayName,
        string className,
        CppField field)
    {
        writer.WriteHeading(1, MarkdownEscaper.Escape($"{className}.{field.Name}"));
        WriteFieldContent(writer, nsDisplayName, className, field);
    }

    /// <summary>
    ///     Writes the body content for a field member page without the heading.
    ///     Also called from <see cref="CppEmitter.WriteCombinedMemberPage"/>.
    /// </summary>
    internal static void WriteFieldContent(
        IMarkdownWriter writer,
        string nsDisplayName,
        string className,
        CppField field)
    {
        // Build the fully-qualified name comment so readers know the exact symbol to reference
        var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
            ? $"{className}::{field.Name}"
            : $"{nsDisplayName}::{className}::{field.Name}";
        // The name goes inside the declarator, and a literal value of a constexpr/literal-initialized
        // constant is appended so readers can see compile-time values without opening the header
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildFieldDeclaration(field)}");

        // Emit summary from doc comment or placeholder
        var summary = CppEmitter.GetSummary(field.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var details = CppEmitter.GetDetails(field.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        // Emit @note as a blockquote when present
        var note = CppEmitter.GetNote(field.Doc);
        if (!string.IsNullOrEmpty(note))
        {
            writer.WriteParagraph($"> **Note:** {note}");
        }

        // Emit @code example block when present
        var example = CppEmitter.GetExample(field.Doc);
        if (!string.IsNullOrEmpty(example))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(field.Doc), example);
        }

    }

    /// <summary>
    ///     Writes the detail page for a single C++ enum.
    /// </summary>
    private void WriteEnumPage(
        IMarkdownWriterFactory factory,
        string parentKey,
        string nsDisplayName,
        CppEnum cppEnum)
    {
        var enumKey = CppNames.EnumKey(parentKey, cppEnum.Name);
        using var writer = factory.CreateMarkdown(_names.Directory(enumKey), _names.Name(enumKey));
        writer.WriteHeading(1, MarkdownEscaper.Escape(cppEnum.Name));

        // Emit the fully-qualified name comment and optional #include directive so readers
        // have everything needed to use the type without browsing the header tree
        var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
            ? cppEnum.Name
            : $"{nsDisplayName}::{cppEnum.Name}";
        if (cppEnum.Location != null)
        {
            var includePath = _emitter.GetIncludePath(cppEnum.Location.File);
            writer.WriteSignature("cpp", $"// {qualifiedName}\n#include \"{includePath}\"");
        }
        else
        {
            writer.WriteSignature("cpp", $"// {qualifiedName}");
        }

        // Emit summary from doc comment or placeholder
        var enumSummary = CppEmitter.GetSummary(cppEnum.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(enumSummary) ? enumSummary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var enumDetails = CppEmitter.GetDetails(cppEnum.Doc);
        if (!string.IsNullOrEmpty(enumDetails))
        {
            writer.WriteParagraph(enumDetails);
        }

        // Emit @note as a blockquote when present
        var enumNote = CppEmitter.GetNote(cppEnum.Doc);
        if (!string.IsNullOrEmpty(enumNote))
        {
            writer.WriteParagraph($"> **Note:** {enumNote}");
        }

        // Emit @code example block when present
        var enumExample = CppEmitter.GetExample(cppEnum.Doc);
        if (!string.IsNullOrEmpty(enumExample))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(cppEnum.Doc), enumExample);
        }

        // Emit a values table so readers can see all valid values and their meanings
        if (cppEnum.Values.Count > 0)
        {
            writer.WriteHeading(2, "Values");
            var headers = new[] { "Value", CppEmitter.DescriptionColumnHeader };
            var rows = cppEnum.Values.Select(item =>
            {
                var itemSummary = CppEmitter.GetSummary(item.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                return new[] { MarkdownEscaper.Escape(item.Name), itemSummary };
            });
            writer.WriteTable(headers, rows);
        }

        writer.Complete();
    }

    /// <summary>
    ///     Writes a documentation page for a <c>using</c> type alias declaration.
    /// </summary>
    private void WriteTypeAliasPage(
        IMarkdownWriterFactory factory,
        string parentKey,
        string nsDisplayName,
        CppTypeAlias alias,
        CppTypeLinkResolver cppResolver)
    {
        var aliasKey = CppNames.AliasKey(parentKey, alias.Name);
        var aliasFolder = _names.Directory(aliasKey);
        using var writer = factory.CreateMarkdown(aliasFolder, _names.Name(aliasKey));
        writer.WriteHeading(1, MarkdownEscaper.Escape(alias.Name));

        // Accumulate external type references found in the underlying type on this page
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Emit the fully-qualified name comment, optional #include, and the using declaration
        // so readers have everything needed to use the alias without browsing the header tree
        var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
            ? alias.Name
            : $"{nsDisplayName}::{alias.Name}";
        var simplifiedUnderlying = CppEmitter.SimplifyTypeName(alias.UnderlyingTypeName);
        var declaration = CppEmitter.BuildTypeAliasDeclaration(alias);
        if (alias.Location != null)
        {
            var includePath = _emitter.GetIncludePath(alias.Location.File);
            writer.WriteSignature("cpp", $"// {qualifiedName}\n#include \"{includePath}\"\n{declaration}");
        }
        else
        {
            writer.WriteSignature("cpp", $"// {qualifiedName}\n{declaration}");
        }

        // Emit summary from doc comment or placeholder
        var summary = CppEmitter.GetSummary(alias.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var details = CppEmitter.GetDetails(alias.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        // Emit @note as a blockquote when present
        var aliasNote = CppEmitter.GetNote(alias.Doc);
        if (!string.IsNullOrEmpty(aliasNote))
        {
            writer.WriteParagraph($"> **Note:** {aliasNote}");
        }

        // Emit @code example block when present
        var aliasExample = CppEmitter.GetExample(alias.Doc);
        if (!string.IsNullOrEmpty(aliasExample))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(alias.Doc), aliasExample);
        }

        CppEmitter.WriteTemplateParametersSection(writer, 2, alias.TemplateParams, alias.Doc);

        // Resolve the underlying type to track any non-std external type references
        cppResolver.Linkify(simplifiedUnderlying, aliasFolder, externalTypes);
        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Writes a documentation page for a C++20 <c>concept</c> declaration.
    /// </summary>
    /// <remarks>
    ///     Mirrors <see cref="WriteTypeAliasPage"/>: the signature block gives the qualified name,
    ///     the <c>#include</c> line, and the full declaration (template header and constraint) so a
    ///     reader can see which template arguments satisfy the concept without opening the header.
    /// </remarks>
    /// <param name="factory">Factory for creating the output writer.</param>
    /// <param name="parentKey">The registry key of the namespace that declares the concept.</param>
    /// <param name="nsDisplayName">The qualified namespace name; empty for the global namespace.</param>
    /// <param name="concept">The concept to document.</param>
    private void WriteConceptPage(
        IMarkdownWriterFactory factory,
        string parentKey,
        string nsDisplayName,
        CppConcept concept)
    {
        var conceptKey = CppNames.ConceptKey(parentKey, concept.Name);
        using var writer = factory.CreateMarkdown(_names.Directory(conceptKey), _names.Name(conceptKey));
        writer.WriteHeading(1, MarkdownEscaper.Escape(concept.Name));

        // Emit the fully-qualified name comment, optional #include, and the concept declaration
        var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
            ? concept.Name
            : $"{nsDisplayName}::{concept.Name}";
        var declaration = CppEmitter.BuildConceptDeclaration(concept);
        if (concept.Location != null)
        {
            var includePath = _emitter.GetIncludePath(concept.Location.File);
            writer.WriteSignature("cpp", $"// {qualifiedName}\n#include \"{includePath}\"\n{declaration}");
        }
        else
        {
            writer.WriteSignature("cpp", $"// {qualifiedName}\n{declaration}");
        }

        // Emit summary from doc comment or placeholder
        var summary = CppEmitter.GetSummary(concept.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var details = CppEmitter.GetDetails(concept.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        // Emit @note as a blockquote when present
        var note = CppEmitter.GetNote(concept.Doc);
        if (!string.IsNullOrEmpty(note))
        {
            writer.WriteParagraph($"> **Note:** {note}");
        }

        // Emit @code example block when present
        var example = CppEmitter.GetExample(concept.Doc);
        if (!string.IsNullOrEmpty(example))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(concept.Doc), example);
        }

        CppEmitter.WriteTemplateParametersSection(writer, 2, concept.TemplateParams, concept.Doc);
        writer.Complete();
    }

    /// <summary>
    ///     Writes a documentation page for a namespace-scope variable or variable template.
    /// </summary>
    /// <remarks>
    ///     Mirrors <see cref="WriteTypeAliasPage"/>: the signature block gives the qualified name, the
    ///     <c>#include</c> line, and the declaration with its qualifiers and literal value, so a reader
    ///     can use the variable without opening the header.
    /// </remarks>
    /// <param name="factory">Factory for creating the output writer.</param>
    /// <param name="parentKey">The registry key of the namespace that declares the variable.</param>
    /// <param name="nsDisplayName">The qualified namespace name; empty for the global namespace.</param>
    /// <param name="variable">The variable to document.</param>
    /// <param name="cppResolver">Type link resolver used to track external types in the variable type.</param>
    private void WriteVariablePage(
        IMarkdownWriterFactory factory,
        string parentKey,
        string nsDisplayName,
        CppVariable variable,
        CppTypeLinkResolver cppResolver)
    {
        var variableKey = CppNames.VariableKey(parentKey, variable.Name);
        var variableFolder = _names.Directory(variableKey);
        using var writer = factory.CreateMarkdown(variableFolder, _names.Name(variableKey));
        writer.WriteHeading(1, MarkdownEscaper.Escape(variable.Name));

        // Emit the fully-qualified name comment, optional #include, and the declaration
        var qualifiedName = string.IsNullOrEmpty(nsDisplayName)
            ? variable.Name
            : $"{nsDisplayName}::{variable.Name}";
        var declaration = CppEmitter.BuildVariableDeclaration(variable);
        if (variable.Location != null)
        {
            var includePath = _emitter.GetIncludePath(variable.Location.File);
            writer.WriteSignature("cpp", $"// {qualifiedName}\n#include \"{includePath}\"\n{declaration}");
        }
        else
        {
            writer.WriteSignature("cpp", $"// {qualifiedName}\n{declaration}");
        }

        WriteDocBody(writer, variable.Doc);
        CppEmitter.WriteTemplateParametersSection(writer, 2, variable.TemplateParams, variable.Doc);

        // Resolve the variable type to track any non-std external type references
        var externalTypes = new SortedSet<CppExternalTypeInfo>();
        cppResolver.Linkify(CppEmitter.SimplifyTypeName(variable.TypeName), variableFolder, externalTypes);
        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Writes the summary (or the no-description placeholder), details, note, and code example of
    ///     a doc comment, in the order every declaration page uses.
    /// </summary>
    /// <param name="writer">The Markdown writer for the current page.</param>
    /// <param name="doc">The doc comment, or <see langword="null"/> when the declaration has none.</param>
    private static void WriteDocBody(IMarkdownWriter writer, CppDocComment? doc)
    {
        var summary = CppEmitter.GetSummary(doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        var details = CppEmitter.GetDetails(doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        var note = CppEmitter.GetNote(doc);
        if (!string.IsNullOrEmpty(note))
        {
            writer.WriteParagraph($"> **Note:** {note}");
        }

        var example = CppEmitter.GetExample(doc);
        if (!string.IsNullOrEmpty(example))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(doc), example);
        }
    }

    /// <summary>
    ///     Writes the summary page for a single namespace, listing its owned types,
    ///     enums, type aliases, concepts, and free functions.
    /// </summary>
    private void WriteNamespacePage(
        IMarkdownWriterFactory factory,
        string nsKey,
        CppEmitter.NamespaceDeclarations nsDecls,
        CppTypeLinkResolver cppResolver)
    {
        // The page sits at the root under its approved name; the types, enums, aliases, and
        // functions it links to live in the namespace's approved folder
        var nsRegistryKey = CppNames.NamespaceKey(nsKey);
        using var writer = factory.CreateMarkdown(_names.Directory(nsRegistryKey), _names.Name(nsRegistryKey));
        var nsDir = _names.Directory(nsRegistryKey);
        writer.WriteHeading(1, $"{MarkdownEscaper.Escape(nsDecls.DisplayName)} Namespace");

        // Accumulate external type references found in type-column cells on this page
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Type table — one row per owned class or struct, sorted alphabetically with each
        // specialization right after its primary template
        if (nsDecls.Classes.Count > 0)
        {
            writer.WriteHeading(2, "Types");
            var typeHeaders = new[] { "Type", CppEmitter.DescriptionColumnHeader };
            var typeRows = CppEmitter.OrderClasses(nsDecls.Classes)
                .Select(cls =>
                {
                    var summary = CppEmitter.GetSummary(cls.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    return new[] { $"[{MarkdownEscaper.Escape(cls.Name)}]({_names.Link(nsDir, CppNames.ClassKey(nsRegistryKey, cls.Name))})", summary };
                });
            writer.WriteTable(typeHeaders, typeRows);
        }

        // Enum table — one row per owned enum, sorted alphabetically
        if (nsDecls.Enums.Count > 0)
        {
            writer.WriteHeading(2, "Enums");
            var enumHeaders = new[] { "Enum", CppEmitter.DescriptionColumnHeader };
            var enumRows = nsDecls.Enums
                .OrderBy(e => e.Name, StringComparer.Ordinal)
                .Select(en =>
                {
                    var summary = CppEmitter.GetSummary(en.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    return new[] { $"[{MarkdownEscaper.Escape(en.Name)}]({_names.Link(nsDir, CppNames.EnumKey(nsRegistryKey, en.Name))})", summary };
                });
            writer.WriteTable(enumHeaders, enumRows);
        }

        // Type alias table — one row per owned using-alias, sorted alphabetically
        if (nsDecls.TypeAliases.Count > 0)
        {
            writer.WriteHeading(2, "Type Aliases");
            var aliasHeaders = new[] { "Alias", "Underlying Type", CppEmitter.DescriptionColumnHeader };
            var aliasRows = nsDecls.TypeAliases
                .OrderBy(a => a.Name, StringComparer.Ordinal)
                .Select(alias =>
                {
                    var summary = CppEmitter.GetSummary(alias.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    var underlying = cppResolver.Linkify(CppEmitter.SimplifyTypeName(alias.UnderlyingTypeName), string.Empty, externalTypes)!;
                    return new[] { $"[{MarkdownEscaper.Escape(alias.Name)}]({_names.Link(nsDir, CppNames.AliasKey(nsRegistryKey, alias.Name))})", underlying, summary };
                });
            writer.WriteTable(aliasHeaders, aliasRows);
        }

        // Concept table — one row per owned C++20 concept, sorted alphabetically
        if (nsDecls.Concepts.Count > 0)
        {
            writer.WriteHeading(2, "Concepts");
            var conceptHeaders = new[] { "Concept", CppEmitter.DescriptionColumnHeader };
            var conceptRows = nsDecls.Concepts
                .OrderBy(c => c.Name, StringComparer.Ordinal)
                .Select(concept =>
                {
                    var summary = CppEmitter.GetSummary(concept.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    return new[] { $"[{MarkdownEscaper.Escape(concept.Name)}]({_names.Link(nsDir, CppNames.ConceptKey(nsRegistryKey, concept.Name))})", summary };
                });
            writer.WriteTable(conceptHeaders, conceptRows);
        }

        // Partition free functions into regular functions and operator overloads; operator names
        // such as operator+, operator-, and operator<< all sanitize to the same file name and
        // must be grouped onto a single operators.md page to avoid file-name collisions
        var regularFreeFunctions = nsDecls.FreeFunctions
            .Where(fn => !IsOperatorName(fn.Name))
            .ToList();
        var operatorFreeFunctions = nsDecls.FreeFunctions
            .Where(fn => IsOperatorName(fn.Name))
            .ToList();

        // Regular free-function table — one row per owned free function, sorted alphabetically
        if (regularFreeFunctions.Count > 0)
        {
            writer.WriteHeading(2, "Functions");
            var fnHeaders = new[] { "Function", ReturnsLabel, CppEmitter.DescriptionColumnHeader };
            var overloadedNames = regularFreeFunctions
                .GroupBy(f => f.Name, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToHashSet(StringComparer.Ordinal);
            var fnRows = regularFreeFunctions
                .OrderBy(f => f.Name, StringComparer.Ordinal)
                .Select(fn =>
                {
                    var summary = CppEmitter.GetSummary(fn.Doc) ?? CppEmitter.NoDescriptionPlaceholder;

                    // Linkify the return type cell; namespace page folder is "" (root)
                    var returnType = cppResolver.Linkify(
                        CppEmitter.SimplifyTypeName(fn.ReturnTypeName), string.Empty, externalTypes)!;
                    var linkText = overloadedNames.Contains(fn.Name)
                        ? $"{fn.Name}({CppEmitter.BuildParameterTypeList(fn)})"
                        : fn.Name;
                    return new[] { $"[{MarkdownEscaper.Escape(linkText)}]({_names.Link(nsDir, CppNames.FunctionKey(nsRegistryKey, fn.Name))})", returnType, summary };
                });
            writer.WriteTable(fnHeaders, fnRows);
        }

        // Operators section — a single row linking to the shared operators.md page so readers
        // can navigate to all operator overloads without hitting file-name collision pages
        if (operatorFreeFunctions.Count > 0)
        {
            writer.WriteHeading(2, OperatorsLabel);
            writer.WriteTable(
                new[] { OperatorsLabel, CppEmitter.DescriptionColumnHeader },
                new[] { new[] { $"[operators]({_names.Link(nsDir, CppNames.OperatorsKey(nsRegistryKey))})", "Operator overloads" } });
        }

        // Variable table — one row per owned namespace-scope variable, sorted alphabetically with each
        // variable template specialization right after its primary template
        if (nsDecls.Variables.Count > 0)
        {
            writer.WriteHeading(2, "Variables");
            var variableHeaders = new[] { "Variable", "Type", CppEmitter.DescriptionColumnHeader };
            var variableRows = CppEmitter.OrderVariables(nsDecls.Variables)
                .Select(variable =>
                {
                    var summary = CppEmitter.GetSummary(variable.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                    var type = cppResolver.Linkify(CppEmitter.SimplifyTypeName(variable.TypeName), string.Empty, externalTypes)!;
                    return new[] { $"[{MarkdownEscaper.Escape(variable.Name)}]({_names.Link(nsDir, CppNames.VariableKey(nsRegistryKey, variable.Name))})", type, summary };
                });
            writer.WriteTable(variableHeaders, variableRows);
        }

        CppEmitter.WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }
}
