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

    /// <summary>
    ///     The doc-comment layout of every single-file section and compact member: no section headings, and
    ///     types escaped rather than linked (type links are omitted in single-file mode).
    /// </summary>
    private static readonly CppDocLayout InlineLayout = new(0, CppEmitter.RenderEscapedType);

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

        // All output goes into the single api.md page, opened like every language's single page:
        // it starts with the duplicate-heading lint directive, and with compact members every
        // heading below the type level (depth+2) is written as an anchored bold entry instead. The
        // compact level is validated before opening so an invalid level never creates the page.
        using var writer = SingleFilePage.Open(factory, config, depth + 2);
        if (!config.OmitTitle)
        {
            writer.WriteHeading(depth, config.Title ?? $"{_emitter.Options.LibraryName} API Reference");
        }

        // The landing text is Markdown: its headings move to the namespace level, so its sections
        // are siblings of the namespaces (see MarkdownFragment)
        if (!string.IsNullOrWhiteSpace(_emitter.Options.Description))
        {
            MarkdownFragment.Parse(_emitter.Options.Description).Write(writer, depth + 1);
        }

        foreach (var (_, nsDecls) in _namespaceDecls)
        {
            // H{depth+1} namespace heading; declarations are qualified with the qualified name, which is empty
            // for the global namespace
            var nsDisplay = nsDecls.QualifiedName;
            writer.WriteHeading(depth + 1, MarkdownEscaper.Escape(nsDecls.DisplayName));

            // An inline namespace says that its declarations are also members of the enclosing namespace
            if (CppEmitter.BuildInlineNamespaceNote(nsDecls) is { } inlineNote)
            {
                writer.WriteParagraph(inlineNote);
            }

            // The namespace's own documentation: its Markdown file, with its shallowest heading at the
            // type level so its sections are siblings of the declarations (see MarkdownFragment), or
            // its doc comment. A namespace never has both (CppGenerator rejects that)
            if (nsDecls.File is { } namespaceFile)
            {
                namespaceFile.Write(writer, depth + 2);
            }
            else
            {
                CppEmitter.WriteDocumentation(writer, nsDecls.Doc, InlineLayout with { WritePlaceholder = false });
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
                WriteSingleFileEnumSection(writer, depth + 2, nsDisplay, en);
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

        writer.Complete();
    }

    /// <summary>
    ///     Emits an H{depth+2} section for a single C++ class, including a member
    ///     bullet list and H{depth+3} sections for each visible member, followed by
    ///     peer H{depth+2} sections for any nested classes.
    /// </summary>
    /// <remarks>
    ///     A nested class is qualified with its enclosing classes (<c>mylib::Widget::Inner</c>), as on its
    ///     gradual-disclosure page, so the qualified names of the class, its members, aliases, and enums are the same in
    ///     both formats.
    /// </remarks>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="scope">
    ///     The qualified name of the enclosing scope: the namespace (e.g. <c>"mylib"</c>, empty for the global
    ///     namespace) or, for a nested class, the enclosing class (e.g. <c>"mylib::Widget"</c>).
    /// </param>
    /// <param name="cls">The class to emit.</param>
    /// <param name="parentClassName">When non-null, a parent-context note is emitted for nested types.</param>
    private void WriteSingleFileClassSection(
        IMarkdownWriter writer,
        int depth,
        string scope,
        CppClass cls,
        string? parentClassName = null)
    {
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(cls.Name));

        // Note the parent class for nested types so readers have context
        if (!string.IsNullOrEmpty(parentClassName))
        {
            writer.WriteParagraph($"Nested type of {MarkdownEscaper.CodeSpan(parentClassName)}.");
        }

        // The signature names the class with its template parameters, like the gradual type page
        var qualifiedName = CppEmitter.Qualify(scope, cls.Name + CppEmitter.BuildTemplateParamDisplay(cls));
        writer.WriteSignature("cpp", CppEmitter.BuildClassSignature(cls, qualifiedName, _emitter.GetIncludePathOrNull(cls.Location)));
        CppEmitter.WriteDocumentation(writer, cls.Doc, InlineLayout with { TemplateParams = cls.TemplateParams, Deprecation = cls.DeprecationMessage });
        WriteSingleFileClassMembers(writer, depth, scope, cls);
        WriteSingleFileClassTypeAliases(writer, depth, scope, cls);
        WriteSingleFileClassEnums(writer, depth, scope, cls);
        WriteSingleFileClassUsingDeclarations(writer, depth, cls);

        // Emit nested classes as peer H{depth+2} sections with a parent-context note, each
        // specialization of a member class template right after its primary template
        var classScope = CppEmitter.Qualify(scope, cls.Name);
        foreach (var nested in CppEmitter.OrderClasses(cls.NestedClasses))
        {
            WriteSingleFileClassSection(writer, depth, classScope, nested, cls.Name);
        }
    }

    /// <summary>
    ///     Emits the compact member bullet list and H{depth+3} sections for each visible
    ///     constructor, method, and field of a class.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Qualified name of the scope enclosing the class: its namespace, or its enclosing class for a nested class.</param>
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
            var (displayName, memberSummary) = GetMemberDisplayAndSummary(member);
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
    /// <param name="nsDisplay">Qualified name of the scope enclosing the class: its namespace, or its enclosing class for a nested class.</param>
    /// <param name="cls">The class whose type aliases to emit.</param>
    private static void WriteSingleFileClassTypeAliases(IMarkdownWriter writer, int depth, string nsDisplay, CppClass cls)
    {
        var classScope = string.IsNullOrEmpty(nsDisplay) ? cls.Name : $"{nsDisplay}::{cls.Name}";
        foreach (var alias in cls.TypeAliases.OrderBy(a => a.Name, StringComparer.Ordinal))
        {
            writer.WriteHeading(depth + 3, MarkdownEscaper.Escape(alias.Name));
            var aliasQualifiedName = $"{classScope}::{alias.Name}";
            writer.WriteSignature("cpp", $"// {aliasQualifiedName}\n{CppEmitter.BuildTypeAliasDeclaration(alias)};");
            CppEmitter.WriteDocumentation(writer, alias.Doc, InlineLayout with { TemplateParams = alias.TemplateParams });
        }
    }

    /// <summary>
    ///     Emits the public nested enums of a class as H{depth+3} sub-entries, each with its signature, summary,
    ///     and values table, below the class-scoped type aliases.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="scope">The qualified name of the scope enclosing the class.</param>
    /// <param name="cls">The class whose nested enums to emit.</param>
    private void WriteSingleFileClassEnums(IMarkdownWriter writer, int depth, string scope, CppClass cls)
    {
        var classScope = CppEmitter.Qualify(scope, cls.Name);
        foreach (var en in cls.Enums.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            WriteSingleFileEnumSection(writer, depth + 3, classScope, en);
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
            .Select(u => new[] { MarkdownEscaper.CodeSpan(u.Declaration), CppEmitter.GetSummary(u.Doc) ?? CppEmitter.NoDescriptionPlaceholder })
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
        // Show parameter types and qualifiers in the heading so overloads are distinguishable
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(CppEmitter.BuildOverloadLabel(fn)));

        // Signature as fenced code block, declaring the namespace-qualified name (valid C++ outside the
        // namespace) with the shared builder so defaults, "...", and declarators match every other page
        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? fn.Name : $"{nsDisplay}::{fn.Name}";
        writer.WriteSignature("cpp", CppEmitter.BuildFunctionDeclaration(fn, qualifiedName));
        CppEmitter.WriteDocumentation(
            writer,
            fn.Doc,
            InlineLayout with { TemplateParams = fn.TemplateParams, Function = fn, Deprecation = fn.DeprecationMessage });
    }

    /// <summary>
    ///     Emits a section for a single C++ enum at a namespace (H{depth+2}) or in a class (H{depth+3}): its
    ///     signature, documentation, and values table, as on the gradual-disclosure enum page.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="level">The heading level of the section.</param>
    /// <param name="scope">The qualified name of the enclosing namespace or class.</param>
    /// <param name="en">The enum to emit.</param>
    private void WriteSingleFileEnumSection(IMarkdownWriter writer, int level, string scope, CppEnum en)
    {
        writer.WriteHeading(level, MarkdownEscaper.Escape(en.Name));
        writer.WriteSignature("cpp", CppEmitter.BuildEnumSignature(en, CppEmitter.Qualify(scope, en.Name), _emitter.GetIncludePathOrNull(en.Location)));
        CppEmitter.WriteDocumentation(writer, en.Doc, InlineLayout with { Deprecation = en.DeprecationMessage });

        if (en.Values.Count > 0)
        {
            writer.WriteTable(CppEmitter.EnumValueHeaders, en.Values.Select(CppEmitter.BuildEnumValueRow));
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
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(alias.Name));

        // using declaration as a fenced code block — mirrors the gradual-disclosure alias page
        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? alias.Name : $"{nsDisplay}::{alias.Name}";
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildTypeAliasDeclaration(alias)};");

        CppEmitter.WriteDocumentation(writer, alias.Doc, InlineLayout with { TemplateParams = alias.TemplateParams });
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
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(concept.Name));

        // Concept declaration as a fenced code block — mirrors the gradual-disclosure concept page
        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? concept.Name : $"{nsDisplay}::{concept.Name}";
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildConceptDeclaration(concept)}");

        CppEmitter.WriteDocumentation(writer, concept.Doc, InlineLayout with { TemplateParams = concept.TemplateParams });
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
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(variable.Name));

        var qualifiedName = string.IsNullOrEmpty(nsDisplay) ? variable.Name : $"{nsDisplay}::{variable.Name}";
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{CppEmitter.BuildVariableDeclaration(variable)}");

        CppEmitter.WriteDocumentation(
            writer,
            variable.Doc,
            InlineLayout with { TemplateParams = variable.TemplateParams, Deprecation = variable.DeprecationMessage });
    }

    /// <summary>
    ///     Emits an H{depth+3} section for a single class member (constructor, method, or field).
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="depth">Heading depth offset from the library-level heading.</param>
    /// <param name="nsDisplay">Qualified name of the scope enclosing the class: its namespace, or its enclosing class for a nested class.</param>
    /// <param name="member">The member to emit; either <see cref="CppFunction"/> or <see cref="CppField"/>.</param>
    /// <param name="className">The declaring class name, used to build qualified names.</param>
    private static void WriteSingleFileMemberSection(
        IMarkdownWriter writer,
        int depth,
        string nsDisplay,
        object member,
        string className)
    {
        var (displayName, _) = GetMemberDisplayAndSummary(member);
        writer.WriteHeading(depth + 3, displayName);

        switch (member)
        {
            case CppFunction fn:
                WriteSingleFileFunctionMemberBody(writer, nsDisplay, className, fn);
                break;

            case CppField field:
                WriteSingleFileFieldMemberBody(writer, nsDisplay, className, field);
                break;
        }
    }

    /// <summary>
    ///     Emits the signature and the documentation (with parameters and returns) of a single
    ///     function/method member section.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="nsDisplay">Qualified name of the scope enclosing the class: its namespace, or its enclosing class for a nested class.</param>
    /// <param name="className">The declaring class name, used to build the qualified name comment.</param>
    /// <param name="fn">The function/method to emit.</param>
    private static void WriteSingleFileFunctionMemberBody(
        IMarkdownWriter writer,
        string nsDisplay,
        string className,
        CppFunction fn)
    {
        // Build fully-qualified comment + unqualified signature — matches gradual page style; a member
        // function template shows its template header on the line before the signature
        var qualifiedName = string.IsNullOrEmpty(nsDisplay)
            ? $"{className}::{fn.Name}"
            : $"{nsDisplay}::{className}::{fn.Name}";
        var fnSig = CppEmitter.BuildFunctionDeclaration(fn);
        writer.WriteSignature("cpp", $"// {qualifiedName}\n{fnSig}");
        CppEmitter.WriteDocumentation(
            writer,
            fn.Doc,
            InlineLayout with { TemplateParams = fn.TemplateParams, Function = fn, Deprecation = fn.DeprecationMessage });
    }

    /// <summary>
    ///     Emits the declaration and the documentation of a single field member section.
    /// </summary>
    /// <param name="writer">Markdown writer to write to.</param>
    /// <param name="nsDisplay">Qualified name of the scope enclosing the class: its namespace, or its enclosing class for a nested class.</param>
    /// <param name="className">The declaring class name, used to build the qualified name comment.</param>
    /// <param name="field">The field to emit.</param>
    private static void WriteSingleFileFieldMemberBody(
        IMarkdownWriter writer,
        string nsDisplay,
        string className,
        CppField field)
    {
        // Build fully-qualified comment + field declaration — matches gradual page style
        var qualifiedFieldName = string.IsNullOrEmpty(nsDisplay)
            ? $"{className}::{field.Name}"
            : $"{nsDisplay}::{className}::{field.Name}";
        // The name goes inside the declarator, and a literal value of a constexpr/literal-initialized
        // constant is appended so readers can see compile-time values without opening the header
        writer.WriteSignature("cpp", $"// {qualifiedFieldName}\n{CppEmitter.BuildFieldDeclaration(field)}");
        CppEmitter.WriteDocumentation(writer, field.Doc, InlineLayout with { Deprecation = field.DeprecationMessage });
    }

    /// <summary>
    ///     Returns the display name and one-line summary for a class member.
    /// </summary>
    /// <remarks>
    ///     A function is shown with its overload label (see <see cref="CppEmitter.BuildOverloadLabel"/>), so
    ///     overloads that differ only in their qualifiers get distinct headings and anchors.
    /// </remarks>
    /// <param name="member">The member object; either <see cref="CppFunction"/> or <see cref="CppField"/>.</param>
    /// <returns>
    ///     A tuple of (DisplayName, Summary) for use in headings and bullet lists. The display name is
    ///     Markdown-escaped, so a <c>*</c> or <c>&lt;</c> of the signature renders literally; the summary
    ///     is doc-comment Markdown and is returned as written.
    /// </returns>
    private static (string DisplayName, string Summary) GetMemberDisplayAndSummary(object member)
    {
        switch (member)
        {
            case CppFunction fn:
                return (MarkdownEscaper.Escape(CppEmitter.BuildOverloadLabel(fn)), CppEmitter.GetSummary(fn.Doc) ?? CppEmitter.NoDescriptionPlaceholder);

            case CppField field:
                return (MarkdownEscaper.Escape(field.Name), CppEmitter.GetSummary(field.Doc) ?? CppEmitter.NoDescriptionPlaceholder);

            default:
                return (string.Empty, CppEmitter.NoDescriptionPlaceholder);
        }
    }
}
