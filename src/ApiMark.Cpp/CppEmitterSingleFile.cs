using ApiMark.Core;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Cpp;

/// <summary>
///     Single-file emitter for C++ API documentation. Writes all documentation into a
///     single <c>api.md</c> file using heading levels offset by <see cref="EmitConfig.HeadingDepth"/>.
/// </summary>
internal sealed class CppEmitterSingleFile
{
    /// <summary>Parent emitter providing options and shared helper methods.</summary>
    private readonly CppEmitter _emitter;

    /// <summary>Namespace declarations collected during parse, sorted by namespace key.</summary>
    private readonly SortedDictionary<string, CppEmitter.NamespaceDeclarations> _namespaceDecls;

    /// <summary>Initializes a new single-file emitter.</summary>
    /// <param name="emitter">Parent emitter providing options and shared helper methods.</param>
    /// <param name="namespaceDecls">Namespace declarations collected during parse, sorted by namespace key.</param>
    /// <param name="cppResolver">Type link resolver; unused in single-file mode as type links are omitted to prevent anchor collisions.</param>
    internal CppEmitterSingleFile(
        CppEmitter emitter,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> namespaceDecls,
        CppTypeLinkResolver cppResolver)
    {
        _emitter = emitter;
        _namespaceDecls = namespaceDecls;

        // cppResolver is not used in single-file mode — type links are omitted
        // to prevent anchor collisions when all members share a single file.
        _ = cppResolver;
    }

    // =========================================================================
    // Entry point
    // =========================================================================

    /// <summary>
    ///     Emits all documentation content into a single <c>api.md</c> file using
    ///     heading levels offset by <see cref="EmitConfig.HeadingDepth"/>.
    /// </summary>
    /// <param name="factory">Factory used to create the single Markdown writer.</param>
    /// <param name="config">Emission configuration including heading depth and format.</param>
    /// <param name="context">Logging and diagnostic context.</param>
    /// <remarks>
    ///     Structure: H{depth} library title (or <see cref="EmitConfig.Title"/>), H{depth+1} namespace,
    ///     H{depth+2} type/function/enum (with signature and member bullet list), H{depth+3} individual
    ///     class members. With <see cref="EmitConfig.OmitTitle"/> the title is left out and every
    ///     other heading moves up one level. With <see cref="EmitConfig.CompactMembers"/> the member
    ///     level is written as anchored bold entries instead of headings. The convention appendix is
    ///     omitted — it describes multi-file layout.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown before <c>api.md</c> is created when <see cref="EmitConfig.CompactMembers"/> is set
    ///     and the type level is deeper than H6.
    /// </exception>
    internal void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        EmitSingleFile(factory, config);
    }

    // =========================================================================
    // Single-file emitter methods
    // =========================================================================

    /// <summary>
    ///     Writes all content into a single <c>api.md</c> file.
    /// </summary>
    /// <remarks>
    ///     The base level is the level of the top heading. When
    ///     <see cref="EmitConfig.OmitTitle"/> is set, the top heading is not written and the
    ///     base level is one less than <see cref="EmitConfig.HeadingDepth"/>, so every other
    ///     heading moves up one level and the namespace headings are at the configured depth.
    /// </remarks>
    private void EmitSingleFile(IMarkdownWriterFactory factory, EmitConfig config)
    {
        var depth = config.OmitTitle ? config.HeadingDepth - 1 : config.HeadingDepth;

        // All output goes into the single api.md file; with compact members every heading below
        // the type level (depth+2) is written as an anchored bold entry instead. The compact level
        // is validated before opening so an invalid level never creates or leaks the api.md writer.
        if (config.CompactMembers)
        {
            CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(depth + 2);
        }

        var fileWriter = factory.CreateMarkdown("", "api");
        using var writer = config.CompactMembers
            ? new CompactHeadingMarkdownWriter(fileWriter, depth + 2)
            : fileWriter;
        if (!config.OmitTitle)
        {
            writer.WriteHeading(depth, config.Title ?? $"{_emitter.Options.LibraryName} API Reference");
        }

        // Emit optional library description paragraph
        if (!string.IsNullOrWhiteSpace(_emitter.Options.Description))
        {
            writer.WriteParagraph(_emitter.Options.Description);
        }

        foreach (var (_, nsDecls) in _namespaceDecls)
        {
            // H{depth+1} namespace heading
            var nsDisplay = nsDecls.DisplayName;
            writer.WriteHeading(depth + 1, nsDisplay);

            // Optional namespace summary from the doc comment
            var nsSummary = CppEmitter.GetSummary(nsDecls.Doc);
            if (!string.IsNullOrEmpty(nsSummary))
            {
                writer.WriteParagraph(nsSummary);
            }

            // Emit each class as an H{depth+2} section
            foreach (var cls in nsDecls.Classes)
            {
                WriteSingleFileClassSection(writer, depth, nsDisplay, cls);
            }

            // Emit each free function (including namespace-level operators) as an H{depth+2} section
            foreach (var fn in nsDecls.FreeFunctions
                .OrderBy(fn => fn.Name, StringComparer.Ordinal))
            {
                WriteSingleFileFreeFunctionSection(writer, depth, nsDisplay, fn);
            }

            // Emit each enum as an H{depth+2} section
            foreach (var en in nsDecls.Enums.OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                WriteSingleFileEnumSection(writer, depth, en);
            }

            // Emit each namespace-level type alias as an H{depth+2} section
            foreach (var alias in nsDecls.TypeAliases.OrderBy(a => a.Name, StringComparer.Ordinal))
            {
                WriteSingleFileTypeAliasSection(writer, depth, nsDisplay, alias);
            }

            // Emit each namespace-level C++20 concept as an H{depth+2} section
            foreach (var concept in nsDecls.Concepts.OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                WriteSingleFileConceptSection(writer, depth, nsDisplay, concept);
            }

            // Emit each namespace-scope variable as an H{depth+2} section, each variable template
            // specialization right after its primary template
            foreach (var variable in CppEmitter.OrderVariables(nsDecls.Variables))
            {
                WriteSingleFileVariableSection(writer, depth, nsDisplay, variable);
            }
        }
    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single C++ class, including a member
    ///     bullet list and H{depth+3} sections for each visible member, followed by
    ///     peer H{depth+2} sections for any nested classes.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace (e.g. <c>"mylib"</c>).</param>
    /// <param name="cls">The class to emit.</param>
    /// <param name="parentClassName">When non-null, a parent-context note is emitted for nested types.</param>
    private void WriteSingleFileClassSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        CppClass cls,
        string? parentClassName = null)
    {
        writer.WriteHeading(depth + 2, cls.Name);

        // Note the parent class for nested types so readers have context
        if (!string.IsNullOrEmpty(parentClassName))
        {
            writer.WriteParagraph($"Nested type of `{parentClassName}`.");
        }

        WriteSingleFileClassSignature(writer, nsDisplay, cls);
        WriteSingleFileClassDocBlock(writer, cls);
        CppEmitter.WriteTemplateParametersSection(writer, 0, cls.TemplateParams, cls.Doc);
        WriteSingleFileClassMembers(writer, depth, nsDisplay, cls);
        WriteSingleFileClassTypeAliases(writer, depth, nsDisplay, cls);
        WriteSingleFileClassEnums(writer, depth, cls);
        WriteSingleFileClassUsingDeclarations(writer, depth, cls);

        // Emit nested classes as peer H{depth+2} sections with a parent-context note, each
        // specialization of a member class template right after its primary template
        foreach (var nested in CppEmitter.OrderClasses(cls.NestedClasses))
        {
            WriteSingleFileClassSection(writer, depth, nsDisplay, nested, cls.Name);
        }
    }

    /// <summary>
    ///     Emits the fenced C++ signature block for a class (qualified name comment, optional
    ///     template declaration, and <c>#include</c> directive) when a source location is available.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="cls">The class whose signature to emit.</param>
    private void WriteSingleFileClassSignature(IMarkdownWriter writer, string nsDisplay, CppClass cls)
    {
        var sourceFile = cls.Location?.File;
        if (string.IsNullOrEmpty(sourceFile))
        {
            return;
        }

        var includePath = _emitter.GetIncludePath(sourceFile);
        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? cls.Name : $"{nsDisplay}::{cls.Name}";
        var sigParts = new List<string> { $"// {qualifiedName}" };
        var templateDecl = CppEmitter.BuildTemplateDeclaration(cls);
        if (!string.IsNullOrEmpty(templateDecl))
        {
            sigParts.Add(templateDecl);
        }

        sigParts.Add($"#include \"{includePath}\"");
        writer.WriteSignature("cpp", string.Join("\n", sigParts));
    }

    /// <summary>
    ///     Emits the summary (always), details, <c>@note</c> blockquote, and <c>@code</c>
    ///     example block for a class's documentation comment.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="cls">The class whose documentation to emit.</param>
    private static void WriteSingleFileClassDocBlock(IMarkdownWriter writer, CppClass cls)
    {
        // Summary (always emitted)
        var typeSummary = CppEmitter.GetSummary(cls.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(typeSummary) ? typeSummary : CppEmitter.NoDescriptionPlaceholder);

        var typeDetails = CppEmitter.GetDetails(cls.Doc);
        if (!string.IsNullOrEmpty(typeDetails))
        {
            writer.WriteParagraph(typeDetails);
        }

        // Emit @note as a blockquote when present
        var typeNote = CppEmitter.GetNote(cls.Doc);
        if (!string.IsNullOrEmpty(typeNote))
        {
            writer.WriteParagraph($"> **Note:** {typeNote}");
        }

        // Emit @code example block when present
        var typeExample = CppEmitter.GetExample(cls.Doc);
        if (!string.IsNullOrEmpty(typeExample))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(cls.Doc), typeExample);
        }
    }

    /// <summary>
    ///     Emits the compact member bullet list and H{depth+3} sections for each visible
    ///     constructor, method, and field of a class.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="cls">The class whose members to emit.</param>
    private void WriteSingleFileClassMembers(IMarkdownWriter writer, int depth, string nsDisplay, CppClass cls)
    {
        // Collect visible members — include operators so they appear alongside other members
        var visibleCtors = _emitter.GetVisibleConstructors(cls).OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var visibleMethods = _emitter.GetVisibleMethods(cls)
            .OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
        var visibleFields = _emitter.GetVisibleFields(cls).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();

        var allMembers = visibleCtors.Cast<object>()
            .Concat(visibleMethods.Cast<object>())
            .Concat(visibleFields.Cast<object>())
            .ToList();

        if (allMembers.Count == 0)
        {
            return;
        }

        // Compact bullet list (no anchor links — names can collide across types in single file)
        var bulletLines = allMembers.Select(member =>
        {
            var (displayName, memberSummary) = GetMemberDisplayAndSummary(member, cls.Name);
            return $"- **{displayName}**: {memberSummary}";
        });
        writer.WriteParagraph(string.Join("\n", bulletLines));

        // Emit each member as an H{depth+3} section
        foreach (var member in allMembers)
        {
            WriteSingleFileMemberSection(writer, depth, nsDisplay, member, cls.Name);
        }
    }

    /// <summary>
    ///     Emits class-scoped type aliases as H{depth+3} sub-entries below the member sections, with
    ///     the Template Parameters table of an alias template.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="cls">The class whose type aliases to emit.</param>
    private static void WriteSingleFileClassTypeAliases(IMarkdownWriter writer, int depth, string nsDisplay, CppClass cls)
    {
        var classScope = string.IsNullOrEmpty(nsDisplay) ? cls.Name : $"{nsDisplay}::{cls.Name}";
        foreach (var alias in cls.TypeAliases.OrderBy(a => a.Name, StringComparer.Ordinal))
        {
            writer.WriteHeading(depth + 3, alias.Name);
            var aliasQualifiedName = $"{classScope}::{alias.Name}";
            writer.WriteSignature("cpp", $"// {aliasQualifiedName}\n{CppEmitter.BuildTypeAliasDeclaration(alias)};");
            var aliasSummary = CppEmitter.GetSummary(alias.Doc);
            writer.WriteParagraph(!string.IsNullOrEmpty(aliasSummary) ? aliasSummary : CppEmitter.NoDescriptionPlaceholder);
            CppEmitter.WriteTemplateParametersSection(writer, 0, alias.TemplateParams, alias.Doc);
        }
    }

    /// <summary>
    ///     Emits the public nested enums of a class as H{depth+3} sub-entries, each with its summary
    ///     and values table, below the class-scoped type aliases.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="cls">The class whose nested enums to emit.</param>
    private static void WriteSingleFileClassEnums(IMarkdownWriter writer, int depth, CppClass cls)
    {
        foreach (var en in cls.Enums.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            writer.WriteHeading(depth + 3, en.Name);
            var summary = CppEmitter.GetSummary(en.Doc);
            writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);
            if (en.Values.Count > 0)
            {
                writer.WriteTable(
                    new[] { "Value", CppEmitter.DescriptionColumnHeader },
                    en.Values.Select(item => new[] { item.Name, CppEmitter.GetSummary(item.Doc) ?? CppEmitter.NoDescriptionPlaceholder }));
            }
        }
    }

    /// <summary>
    ///     Emits the visible dependent using-declarations of a class as one H{depth+3} "Using Declarations"
    ///     sub-entry, below the nested enums, with a table of each declaration as written and its summary.
    /// </summary>
    /// <remarks>
    ///     A dependent using-declaration (<c>using Base&lt;T&gt;::f;</c>) names no member that can be resolved, so
    ///     it is listed as written rather than as a member section.
    /// </remarks>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="cls">The class whose using-declarations to emit.</param>
    private void WriteSingleFileClassUsingDeclarations(IMarkdownWriter writer, int depth, CppClass cls)
    {
        var rows = _emitter.GetVisibleUsingDeclarations(cls)
            .Select(u => new[] { $"`{u.Declaration}`", CppEmitter.GetSummary(u.Doc) ?? CppEmitter.NoDescriptionPlaceholder })
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        writer.WriteHeading(depth + 3, "Using Declarations");
        writer.WriteTable(new[] { "Declaration", CppEmitter.DescriptionColumnHeader }, rows);
    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single free function.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="fn">The free function to emit.</param>
    private static void WriteSingleFileFreeFunctionSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        CppFunction fn)
    {
        // Show parameter types in the heading so overloads are distinguishable
        var paramTypes = string.Join(", ", fn.Parameters.Select(p => CppEmitter.SimplifyTypeName(p.TypeName)));
        writer.WriteHeading(depth + 2, $"{fn.Name}({paramTypes})");

        // Signature as fenced code block
        writer.WriteSignature("cpp", BuildFunctionSignature(fn, nsDisplay));

        var summary = CppEmitter.GetSummary(fn.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        var details = CppEmitter.GetDetails(fn.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        CppEmitter.WriteTemplateParametersSection(writer, 0, fn.TemplateParams, fn.Doc);

        // Parameters table (if any)
        if (fn.Parameters.Count > 0)
        {
            WriteSingleFileParametersTable(writer, fn);
        }

    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single C++ enum.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="en">The enum to emit.</param>
    private static void WriteSingleFileEnumSection(IMarkdownWriter writer, int depth, CppEnum en)
    {
        writer.WriteHeading(depth + 2, en.Name);

        var summary = CppEmitter.GetSummary(en.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        if (en.Values.Count > 0)
        {
            var enumHeaders = new[] { "Value", CppEmitter.DescriptionColumnHeader };
            var enumRows = en.Values.Select(item =>
            {
                var itemSummary = CppEmitter.GetSummary(item.Doc) ?? CppEmitter.NoDescriptionPlaceholder;
                return new[] { item.Name, itemSummary };
            });
            writer.WriteTable(enumHeaders, enumRows);
        }
    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single namespace-level C++ type alias.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="alias">The type alias to emit.</param>
    /// <remarks>
    ///     Mirrors the content produced by <c>WriteTypeAliasPage</c> in gradual-disclosure mode:
    ///     a heading, fenced <c>cpp</c> code block with the <c>using</c> declaration, and a
    ///     summary paragraph (or the no-description placeholder when no doc comment is present).
    /// </remarks>
    private static void WriteSingleFileTypeAliasSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        CppTypeAlias alias)
    {
        writer.WriteHeading(depth + 2, alias.Name);

        // using declaration as a fenced code block — mirrors the gradual-disclosure alias page
        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? alias.Name : $"{nsDisplay}::{alias.Name}";
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildTypeAliasDeclaration(alias)};");

        // Emit summary from doc comment or placeholder
        var summary = CppEmitter.GetSummary(alias.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);
        CppEmitter.WriteTemplateParametersSection(writer, 0, alias.TemplateParams, alias.Doc);
    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single namespace-level C++20 concept.
    /// </summary>
    /// <remarks>
    ///     Mirrors the content of the gradual-disclosure concept page: a heading, a fenced
    ///     <c>cpp</c> block with the qualified name and the concept declaration, the summary
    ///     paragraph (or the no-description placeholder), and any extended details.
    /// </remarks>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="concept">The concept to emit.</param>
    private static void WriteSingleFileConceptSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        CppConcept concept)
    {
        writer.WriteHeading(depth + 2, concept.Name);

        // Concept declaration as a fenced code block — mirrors the gradual-disclosure concept page
        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? concept.Name : $"{nsDisplay}::{concept.Name}";
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildConceptDeclaration(concept)}");

        // Emit summary from doc comment or placeholder
        var summary = CppEmitter.GetSummary(concept.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        // Emit extended details when the doc comment contains a @details or @remarks block
        var details = CppEmitter.GetDetails(concept.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        CppEmitter.WriteTemplateParametersSection(writer, 0, concept.TemplateParams, concept.Doc);
    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single namespace-scope variable or variable template.
    /// </summary>
    /// <remarks>
    ///     Mirrors the content of the gradual-disclosure variable page: a heading, a fenced <c>cpp</c>
    ///     block with the qualified name and the declaration, the summary paragraph (or the
    ///     no-description placeholder), and any extended details.
    /// </remarks>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="variable">The variable to emit.</param>
    private static void WriteSingleFileVariableSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        CppVariable variable)
    {
        writer.WriteHeading(depth + 2, variable.Name);

        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? variable.Name : $"{nsDisplay}::{variable.Name}";
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildVariableDeclaration(variable)}");

        var summary = CppEmitter.GetSummary(variable.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : CppEmitter.NoDescriptionPlaceholder);

        var details = CppEmitter.GetDetails(variable.Doc);
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        CppEmitter.WriteTemplateParametersSection(writer, 0, variable.TemplateParams, variable.Doc);
    }

    /// <summary>
    ///     Emits an H{depth+3} section for a single class member (constructor, method, or field).
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="member">The member to emit; either <see cref="CppFunction"/> or <see cref="CppField"/>.</param>
    /// <param name="className">The declaring class name, used to build qualified names.</param>
    private static void WriteSingleFileMemberSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        object member,
        string className)
    {
        var (displayName, memberSummary) = GetMemberDisplayAndSummary(member, className);
        writer.WriteHeading(depth + 3, displayName);

        switch (member)
        {
            case CppFunction fn:
                WriteSingleFileFunctionMemberBody(writer, nsDisplay, className, fn, memberSummary);
                break;

            case CppField field:
                WriteSingleFileFieldMemberBody(writer, nsDisplay, className, field, memberSummary);
                break;
        }
    }

    /// <summary>
    ///     Emits the signature, summary, parameters table, returns note, and code example
    ///     for a single function/method member section.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="className">The declaring class name, used to build the qualified name comment.</param>
    /// <param name="fn">The function/method to emit.</param>
    /// <param name="memberSummary">The resolved summary text (or placeholder) for the member.</param>
    private static void WriteSingleFileFunctionMemberBody(
        IMarkdownWriter writer,
        string nsDisplay,
        string className,
        CppFunction fn,
        string memberSummary)
    {
        // Build fully-qualified comment + unqualified signature — matches gradual page style; a member
        // function template shows its template header on the line before the signature
        var qualifiedName = string.IsNullOrEmpty(nsDisplay)
            ? $"{className}::{fn.Name}"
            : $"{nsDisplay}::{className}::{fn.Name}";
        var fnSig = CppEmitter.BuildFunctionDeclaration(fn);
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{fnSig}");

        writer.WriteParagraph(!string.IsNullOrEmpty(memberSummary) ? memberSummary : CppEmitter.NoDescriptionPlaceholder);

        CppEmitter.WriteTemplateParametersSection(writer, 0, fn.TemplateParams, fn.Doc);

        if (fn.Parameters.Count > 0)
        {
            WriteSingleFileParametersTable(writer, fn);
        }

        // Returns section for non-void non-constructor methods
        if (!fn.IsConstructor)
        {
            var returnTypeName = CppEmitter.SimplifyTypeName(fn.ReturnTypeName);
            if (!string.Equals(returnTypeName, "void", StringComparison.Ordinal))
            {
                var returnDescription = CppEmitter.GetReturnDescription(fn.Doc);
                writer.WriteParagraph(
                    $"**Returns:** {(!string.IsNullOrEmpty(returnDescription) ? returnDescription : returnTypeName)}");
            }
        }

        // Emit @code example block when present
        var fnExample = CppEmitter.GetExample(fn.Doc);
        if (!string.IsNullOrEmpty(fnExample))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(fn.Doc), fnExample);
        }
    }

    /// <summary>
    ///     Emits the declaration, summary, and code example for a single field member section.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <param name="className">The declaring class name, used to build the qualified name comment.</param>
    /// <param name="field">The field to emit.</param>
    /// <param name="memberSummary">The resolved summary text (or placeholder) for the member.</param>
    private static void WriteSingleFileFieldMemberBody(
        IMarkdownWriter writer,
        string nsDisplay,
        string className,
        CppField field,
        string memberSummary)
    {
        // Build fully-qualified comment + field declaration — matches gradual page style
        var qualifiedFieldName = string.IsNullOrEmpty(nsDisplay)
            ? $"{className}::{field.Name}"
            : $"{nsDisplay}::{className}::{field.Name}";
        // The name goes inside the declarator, and a literal value of a constexpr/literal-initialized
        // constant is appended so readers can see compile-time values without opening the header
        writer.WriteSignature("cpp", $"// {qualifiedFieldName}\n{CppEmitter.BuildFieldDeclaration(field)}");

        writer.WriteParagraph(!string.IsNullOrEmpty(memberSummary) ? memberSummary : CppEmitter.NoDescriptionPlaceholder);

        // Emit @code example block when present
        var fieldExample = CppEmitter.GetExample(field.Doc);
        if (!string.IsNullOrEmpty(fieldExample))
        {
            writer.WriteCodeBlock(CppEmitter.GetExampleLanguage(field.Doc), fieldExample);
        }
    }

    /// <summary>
    ///     Writes a parameters table for a function when it has at least one parameter.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="fn">The function whose parameters to tabulate.</param>
    private static void WriteSingleFileParametersTable(IMarkdownWriter writer, CppFunction fn)
    {
        var paramHeaders = new[] { "Parameter", "Type", CppEmitter.DescriptionColumnHeader };
        var paramRows = fn.Parameters.Select(p =>
        {
            var paramSummary = CppEmitter.GetParamDescription(fn.Doc, p.Name) ?? CppEmitter.NoDescriptionPlaceholder;
            return new[] { p.Name, CppEmitter.SimplifyTypeName(p.TypeName), paramSummary };
        });
        writer.WriteTable(paramHeaders, paramRows);
    }

    /// <summary>
    ///     Returns a one-line function signature string suitable for a fenced code block.
    /// </summary>
    /// <param name="fn">The function for which to build a signature.</param>
    /// <param name="nsDisplay">Display name of the enclosing namespace.</param>
    /// <returns>A one-line C++ function signature string.</returns>
    private static string BuildFunctionSignature(CppFunction fn, string nsDisplay)
    {
        var paramList = string.Join(", ", fn.Parameters.Select(p =>
            $"{CppEmitter.SimplifyTypeName(p.TypeName)} {p.Name}"));
        var qualifiedName = string.IsNullOrEmpty(nsDisplay)
            ? fn.Name
            : $"{nsDisplay}::{fn.Name}";
        var signature = $"{CppEmitter.SimplifyTypeName(fn.ReturnTypeName)} {qualifiedName}({paramList})";

        // A function template shows its template header on the line before the signature
        var templateHeader = CppEmitter.BuildTemplateHeader(fn.TemplateParams, isSpecialization: false);
        return templateHeader.Length > 0 ? $"{templateHeader}\n{signature}" : signature;
    }

    /// <summary>
    ///     Returns the display name and one-line summary for a class member.
    /// </summary>
    /// <param name="member">The member object; either <see cref="CppFunction"/> or <see cref="CppField"/>.</param>
    /// <param name="className">The declaring class name, used to format constructor display names.</param>
    /// <returns>A tuple of (DisplayName, Summary) for use in headings and bullet lists.</returns>
    private static (string DisplayName, string Summary) GetMemberDisplayAndSummary(object member, string className)
    {
        switch (member)
        {
            case CppFunction fn:
                var paramTypes = string.Join(", ", fn.Parameters.Select(p => CppEmitter.SimplifyTypeName(p.TypeName)));
                var baseName = string.Equals(fn.Name, className, StringComparison.Ordinal)
                    ? className  // constructor display: same as class name
                    : fn.Name;
                return ($"{baseName}({paramTypes})", CppEmitter.GetSummary(fn.Doc) ?? CppEmitter.NoDescriptionPlaceholder);

            case CppField field:
                return (field.Name, CppEmitter.GetSummary(field.Doc) ?? CppEmitter.NoDescriptionPlaceholder);

            default:
                return (string.Empty, CppEmitter.NoDescriptionPlaceholder);
        }
    }
}
