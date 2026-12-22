using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using ApiMark.Core;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ApiMark.DotNet;

/// <summary>
///     Emitter that holds pre-parsed .NET assembly data and can write the Markdown
///     documentation tree in either gradual-disclosure or single-file format.
/// </summary>
/// <remarks>
///     Created exclusively by <see cref="DotNetGenerator.Parse"/>.
/// </remarks>
internal sealed class DotNetEmitter : IApiEmitter
{
    /// <summary>Column header label used in all generated Markdown tables for the description column.</summary>
    internal const string DescriptionColumnHeader = "Description";

    /// <summary>Placeholder emitted in description cells and paragraphs when no XML doc summary is available.</summary>
    internal const string NoDescriptionPlaceholder = "*No description provided.*";

    /// <summary>
    ///     Builds the <c>**See also:**</c> paragraph that closes a documented type, member, extension
    ///     block, or namespace: the rendered <c>&lt;seealso&gt;</c> references (see
    ///     <see cref="XmlDocReader.GetSeeAlso(string)"/>) separated by commas.
    /// </summary>
    /// <remarks>
    ///     A paragraph rather than a heading, so it adds no heading id and leaves every computed page
    ///     anchor unchanged.
    /// </remarks>
    /// <param name="references">The rendered references, in document order.</param>
    /// <returns>The paragraph, or <see langword="null"/> when there are no references.</returns>
    internal static string? FormatSeeAlso(IReadOnlyList<string> references) =>
        references.Count == 0 ? null : "**See also:** " + string.Join(", ", references);

    /// <summary>
    ///     Builds the <c>**Value:**</c> paragraph of a property or indexer from its <c>&lt;value&gt;</c>
    ///     text (see <see cref="XmlDocReader.GetValue(string)"/>), written where a method writes
    ///     <c>**Returns:**</c>.
    /// </summary>
    /// <param name="member">The member being documented.</param>
    /// <param name="value">The rendered <c>&lt;value&gt;</c> text, or <see langword="null"/>.</param>
    /// <returns>The paragraph, or <see langword="null"/> when the member is not a property or has no value text.</returns>
    internal static string? FormatValue(IMemberDefinition member, string? value) =>
        member is PropertyDefinition && !string.IsNullOrEmpty(value) ? "**Value:** " + value : null;

    /// <summary>
    ///     Builds the <c>**Returns:**</c> paragraph of a method or delegate from its <c>&lt;returns&gt;</c> text.
    /// </summary>
    /// <param name="returns">The rendered <c>&lt;returns&gt;</c> text, or <see langword="null"/>.</param>
    /// <returns>The paragraph, or <see langword="null"/> when there is no text.</returns>
    internal static string? FormatReturns(string? returns) =>
        string.IsNullOrEmpty(returns) ? null : "**Returns:** " + returns;

    /// <summary>
    ///     Writes <paramref name="text"/> as a paragraph, or nothing when it is <see langword="null"/>
    ///     or empty (for example the <c>**See also:**</c> line of a member without <c>&lt;seealso&gt;</c>).
    /// </summary>
    /// <remarks>Shared by the gradual-disclosure and single-file emitters.</remarks>
    /// <param name="writer">The Markdown writer to emit into.</param>
    /// <param name="text">The paragraph text, or <see langword="null"/>.</param>
    internal static void WriteOptionalParagraph(IMarkdownWriter writer, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            writer.WriteParagraph(text);
        }
    }

    /// <summary>
    ///     Writes the table of the exceptions a member or delegate documents with
    ///     <c>&lt;exception&gt;</c>, or nothing when it documents none.
    /// </summary>
    /// <remarks>Shared by the gradual-disclosure and single-file emitters.</remarks>
    /// <param name="writer">The Markdown writer to emit into.</param>
    /// <param name="exceptions">The documented exceptions (see <see cref="XmlDocReader.GetExceptionDetails"/>).</param>
    internal static void WriteExceptionTable(IMarkdownWriter writer, IReadOnlyList<(string Type, string? Description)> exceptions)
    {
        if (exceptions.Count > 0)
        {
            writer.WriteTable(
                ["Exception", DescriptionColumnHeader],
                exceptions.Select(e => new[] { e.Type, e.Description ?? string.Empty }));
        }
    }

    /// <summary>The .NET metadata method name used for all instance constructors.</summary>
    internal const string ConstructorMethodName = ".ctor";

    /// <summary>The .NET metadata method name used for the static constructor (type initializer).</summary>
    internal const string StaticConstructorMethodName = ".cctor";

    /// <summary>The C# <c>public</c> accessibility keyword.</summary>
    private const string PublicKeyword = "public";

    /// <summary>Full name of the attribute the C# compiler places on a <c>ref readonly</c> return value or an <c>in</c> parameter.</summary>
    private const string IsReadOnlyAttributeName = "System.Runtime.CompilerServices.IsReadOnlyAttribute";

    /// <summary>Full name of the attribute the C# compiler places on a <c>ref readonly</c> parameter.</summary>
    private const string RequiresLocationAttributeName = "System.Runtime.CompilerServices.RequiresLocationAttribute";

    /// <summary>Full name of the attribute the C# compiler places on a parameter declared <c>scoped</c> (C# 11).</summary>
    private const string ScopedRefAttributeName = "System.Runtime.CompilerServices.ScopedRefAttribute";

    /// <summary>
    ///     The <c>AllowByRefLike</c> flag (<c>0x0020</c>) of <see cref="GenericParameterAttributes"/>, which the
    ///     compiler sets for <c>allows ref struct</c> (C# 13, .NET 9). Mono.Cecil does not name it.
    /// </summary>
    private const GenericParameterAttributes AllowByRefLikeFlag = (GenericParameterAttributes)0x0020;

    /// <summary>
    ///     Name of the entry-point type that the Microsoft.NET.Test.Sdk package generates (in the global
    ///     namespace) for every test project; see <see cref="IsToolGeneratedEntryPoint"/>.
    /// </summary>
    private const string TestSdkEntryPointTypeName = "AutoGeneratedProgram";

    /// <summary>Full name of the attribute that marks a member obsolete.</summary>
    private const string ObsoleteAttributeFullName = "System.ObsoleteAttribute";

    /// <summary>Full name of the attribute the compiler adds to members that older compilers must not consume.</summary>
    private const string CompilerFeatureRequiredAttributeFullName = "System.Runtime.CompilerServices.CompilerFeatureRequiredAttribute";

    /// <summary>Feature name the compiler records on constructors of types with <c>required</c> members.</summary>
    private const string RequiredMembersFeatureName = "RequiredMembers";

    /// <summary>
    ///     The fixed message of the <c>[Obsolete(..., true)]</c> the compiler adds to constructors of
    ///     types with <c>required</c> members; see <see cref="IsObsolete"/>.
    /// </summary>
    private const string RequiredMembersObsoleteMessage =
        "Constructors of types with required members are not supported in this version of your compiler.";

    /// <summary>
    ///     The fixed message of the <c>[Obsolete(..., true)]</c> the compiler adds to every <c>ref struct</c>;
    ///     see <see cref="IsObsolete"/>.
    /// </summary>
    private const string RefStructObsoleteMessage =
        "Types with embedded references are not supported in this version of your compiler.";

    /// <summary>Full name of the attribute the compiler places on every <c>ref struct</c>.</summary>
    private const string IsByRefLikeAttributeFullName = "System.Runtime.CompilerServices.IsByRefLikeAttribute";

    /// <summary>Full name of the attribute the compiler places on a <c>required</c> property or field.</summary>
    private const string RequiredMemberAttributeFullName = "System.Runtime.CompilerServices.RequiredMemberAttribute";

    /// <summary>
    ///     The full names of the assemblies that failed to load, per module whose references name them;
    ///     see <see cref="TryResolveReference{T}"/>.
    /// </summary>
    /// <remarks>
    ///     Keyed weakly by the referencing module, so a record lives exactly as long as its parsed
    ///     assembly and the reference paths of one run never affect another. The dictionary is used as a
    ///     thread-safe set (its values are unused).
    /// </remarks>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModuleDefinition, ConcurrentDictionary<string, byte>> UnresolvableAssemblies = new();

    /// <summary>Full name of the attribute that declares a constructor sets all <c>required</c> members.</summary>
    private const string SetsRequiredMembersAttributeFullName = "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute";

    /// <summary>Full name of the attribute the compiler places on a covariant-return override (C# 9).</summary>
    private const string PreserveBaseOverridesAttributeName = "System.Runtime.CompilerServices.PreserveBaseOverridesAttribute";

    /// <summary>Full name of the attribute the compiler places on a <c>fixed</c> size buffer field.</summary>
    private const string FixedBufferAttributeName = "System.Runtime.CompilerServices.FixedBufferAttribute";

    /// <summary>Full name of the attribute the compiler uses for a <c>decimal</c> constant or default value.</summary>
    private const string DecimalConstantAttributeName = "System.Runtime.CompilerServices.DecimalConstantAttribute";

    /// <summary>Full name of the required modifier the compiler places on the type of a <c>volatile</c> field.</summary>
    private const string IsVolatileModifierName = "System.Runtime.CompilerServices.IsVolatile";

    /// <summary>Full name of the attribute that marks an enum as a set of flags.</summary>
    internal const string FlagsAttributeName = "System.FlagsAttribute";

    /// <summary>The metadata name of a finalizer, which C# declares as <c>~Type()</c>.</summary>
    private const string FinalizerMethodName = "Finalize";

    /// <summary>Gets the pre-parsed assembly data used during emit.</summary>
    internal DotNetAstModel Model { get; }

    /// <summary>Initializes a new <see cref="DotNetEmitter"/> with pre-parsed assembly data.</summary>
    /// <param name="model">Pre-parsed assembly data; ownership is transferred to this emitter.</param>
    internal DotNetEmitter(DotNetAstModel model)
    {
        Model = model;
    }

    /// <summary>
    ///     Emits the complete Markdown documentation tree in the format specified by
    ///     <paramref name="config"/>.
    /// </summary>
    /// <remarks>
    ///     Known limitation: this disposes <see cref="DotNetAstModel.Assembly"/> and
    ///     <see cref="DotNetAstModel.AssemblyResolver"/> once this call completes (whether
    ///     normally or by throwing), which makes each <see cref="DotNetEmitter"/> instance
    ///     effectively single-use — a second call on the same instance would operate on an
    ///     already-disposed assembly/resolver. This is narrower than <see cref="IApiEmitter"/>'s
    ///     documented intent that the same parsed data can drive multiple output formats without
    ///     re-parsing. It is an accepted, pre-existing tradeoff (the assembly disposal predates
    ///     cross-assembly <c>&lt;inheritdoc/&gt;</c> support; the resolver was simply added to the
    ///     same disposal scope): the only current caller (<c>ApiMark.Tool</c>'s <c>Program.Main</c>)
    ///     invokes <see cref="Emit"/> exactly once per parsed model, and eagerly releasing the
    ///     Mono.Cecil-held file handles as soon as emit completes is preferable to holding them
    ///     open for the remaining process lifetime on the chance a second format is requested.
    /// </remarks>
    /// <param name="factory">Factory for creating per-file Markdown writers. Must not be null.</param>
    /// <param name="config">Output configuration controlling format and heading depth. Must not be null.</param>
    /// <param name="context">Output channel for informational and error messages. Must not be null.</param>
    public void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(context);

        // Dispose the assembly and its Mono.Cecil assembly resolver after emit regardless of
        // success or failure — the resolver may still be consulted for lazy metadata resolution
        // for as long as the assembly is alive, so both must share the same disposal scope.
        using (Model.Assembly)
        using (Model.AssemblyResolver)
        {
            if (config.Format == OutputFormat.SingleFile)
            {
                new DotNetEmitterSingleFile(this, Model).Emit(factory, config, context);
            }
            else
            {
                new DotNetEmitterGradualDisclosure(this, Model).Emit(factory, config, context);
            }
        }
    }

    // =========================================================================
    // Namespace path helpers
    // =========================================================================

    /// <summary>
    ///     Folder and short name used for the synthetic page that documents types declared
    ///     without a namespace.
    /// </summary>
    internal const string GlobalNamespaceFolder = "global-namespace";

    /// <summary>
    ///     Display name used for the global namespace in headings, breadcrumbs, and links.
    /// </summary>
    internal const string GlobalNamespaceDisplayName = "(global namespace)";

    /// <summary>
    ///     Returns the display name for a namespace, mapping the empty (global) namespace
    ///     to <see cref="GlobalNamespaceDisplayName"/>.
    /// </summary>
    /// <param name="namespaceName">The namespace name, possibly empty.</param>
    /// <returns>The display name.</returns>
    internal static string GetNamespaceDisplayName(string namespaceName) =>
        namespaceName.Length == 0 ? GlobalNamespaceDisplayName : namespaceName;

    /// <summary>
    ///     Computes the file-system folder path for a namespace, treating the root namespace as atomic.
    ///     The empty (global) namespace maps to <see cref="GlobalNamespaceFolder"/>.
    /// </summary>
    /// <param name="namespaceName">The full namespace name.</param>
    /// <param name="rootNamespaces">All root namespaces identified in the assembly.</param>
    /// <returns>
    ///     The folder path string. For a root namespace the entire dotted name is the path segment
    ///     (e.g. <c>ApiMark.DotNet.Fixtures</c>). For a child namespace the root prefix is kept
    ///     and subsequent segments use forward slashes
    ///     (e.g. <c>ApiMark.DotNet.Fixtures/Inner</c>).
    /// </returns>
    internal static string GetNamespaceFolderPath(string namespaceName, IReadOnlyList<string> rootNamespaces)
    {
        // The approved name map of the documented assembly is the single source of truth.
        var approved = DotNetNames.Find(rootNamespaces)?.TryGetNamespacePath(namespaceName);
        if (approved != null)
        {
            return approved;
        }

        // Predictable fallback for namespaces without an approved name (for example namespaces of an
        // external assembly): the same rules, but without collision resolution.
        if (namespaceName.Length == 0)
        {
            return GlobalNamespaceFolder;
        }

        var root = rootNamespaces.FirstOrDefault(r =>
            string.Equals(r, namespaceName, StringComparison.Ordinal) ||
            namespaceName.StartsWith(r + ".", StringComparison.Ordinal)) ?? namespaceName;

        var rootSegment = FileNameRules.Escape(root, out _);
        if (string.Equals(rootSegment, "api", StringComparison.OrdinalIgnoreCase))
        {
            rootSegment += "-2"; // same displacement the name registry applies to the reserved api page
        }

        var segments = new List<string> { rootSegment };
        if (namespaceName.Length > root.Length)
        {
            segments.AddRange(namespaceName[(root.Length + 1)..].Split('.').Select(s => FileNameRules.Escape(s, out _)));
        }

        return string.Join('/', segments);
    }

    /// <summary>
    ///     Returns all immediate child namespaces of <paramref name="parent"/> from the given set.
    ///     A namespace N is an immediate child when it starts with <c>parent.</c> and the
    ///     remaining portion contains no further dots.
    /// </summary>
    /// <param name="parent">The parent namespace name.</param>
    /// <param name="allNamespaces">All namespace names to search.</param>
    /// <returns>An enumerable of immediate child namespace names.</returns>
    internal static IEnumerable<string> GetImmediateChildNamespaces(string parent, IReadOnlyList<string> allNamespaces)
    {
        // The global namespace is a sibling root, never a parent of other namespaces.
        if (parent.Length == 0)
        {
            return [];
        }

        var prefix = parent + ".";
        return allNamespaces.Where(n =>
            n.StartsWith(prefix, StringComparison.Ordinal) &&
            !n.Substring(prefix.Length).Contains('.'));
    }

    /// <summary>
    ///     Splits a forward-slash-delimited folder path into a parent subfolder and a short name.
    /// </summary>
    /// <param name="path">The full folder path (e.g. <c>ApiMark.DotNet.Fixtures/Inner</c>).</param>
    /// <param name="subFolder">
    ///     The portion before the last slash, or an empty string when there is no slash.
    /// </param>
    /// <param name="shortName">The portion after the last slash, or the whole string when there is no slash.</param>
    internal static void SplitPath(string path, out string subFolder, out string shortName)
    {
        var lastSlash = path.LastIndexOf('/');
        if (lastSlash < 0)
        {
            subFolder = string.Empty;
            shortName = path;
        }
        else
        {
            subFolder = path.Substring(0, lastSlash);
            shortName = path.Substring(lastSlash + 1);
        }
    }

    // =========================================================================
    // Assembly description resolution
    // =========================================================================

    /// <summary>
    ///     Resolves the introductory description paragraph for the assembly, preferring an
    ///     explicitly-supplied <paramref name="libraryDescription"/> over the compiled
    ///     <see cref="System.Reflection.AssemblyDescriptionAttribute"/>, which is used as a
    ///     fallback only when <paramref name="libraryDescription"/> is <see langword="null"/>,
    ///     empty, or consists only of whitespace.
    /// </summary>
    /// <param name="assembly">The assembly whose compiled attributes are consulted as a fallback.</param>
    /// <param name="libraryDescription">
    ///     The explicitly-supplied <see cref="DotNetGeneratorOptions.LibraryDescription"/> option
    ///     value, or <see langword="null"/> when not supplied.
    /// </param>
    /// <returns>
    ///     The resolved description, or <see langword="null"/> when neither
    ///     <paramref name="libraryDescription"/> nor the compiled attribute supplies one.
    /// </returns>
    internal static string? GetAssemblyDescription(AssemblyDefinition assembly, string? libraryDescription)
    {
        if (!string.IsNullOrWhiteSpace(libraryDescription))
        {
            return libraryDescription;
        }

        return assembly.CustomAttributes
            .FirstOrDefault(a => a.AttributeType.FullName == "System.Reflection.AssemblyDescriptionAttribute")
            ?.ConstructorArguments.FirstOrDefault().Value as string;
    }

    // =========================================================================
    // Visibility filtering
    // =========================================================================

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="type"/> has its own documentation page: a top-level
    ///     type that the generator listed in <see cref="DotNetAstModel.ByNamespace"/>, or a nested type
    ///     that <see cref="GetVisibleNestedTypes"/> lists and whose whole declaring chain is documented.
    /// </summary>
    /// <remarks>
    ///     The top-level answer reads the generator's own page list rather than re-deriving a rule, so
    ///     every type the generator leaves out has no page here either, at every tier: a
    ///     compiler-generated type (left out like a nested one, see <see cref="GetVisibleNestedTypes"/>),
    ///     a <c>NamespaceDoc</c> carrier, an obsolete type when obsolete APIs are not included, and a type
    ///     matched by an exclude pattern. A second rule that let any of them through gave the "Inherited
    ///     from" heading of a derived type a link to a page that is never written.
    /// </remarks>
    /// <param name="type">The type to test.</param>
    /// <returns><c>true</c> when the type is emitted as a page.</returns>
    internal bool IsTypeDocumented(TypeDefinition type)
    {
        if (!type.IsNested)
        {
            return Model.ByNamespace.TryGetValue(type.Namespace, out var types) && types.Contains(type);
        }

        return GetVisibleNestedTypes(type.DeclaringType).Contains(type) && IsTypeDocumented(type.DeclaringType);
    }

    /// <summary>
    ///     Returns the nested types of <paramref name="type"/> that are documented: visible at the tier in
    ///     <see cref="DotNetAstModel.Options"/>, not obsolete unless obsolete APIs are included, and not
    ///     matched by an exclude pattern, ordered by name.
    /// </summary>
    /// <remarks>
    ///     Nested-type visibility is tested with the <c>IsNested*</c> flags rather than the
    ///     top-level <c>IsPublic</c> flag because Cecil assigns separate flags to each
    ///     nested-access level. Ordering by name ensures deterministic output regardless of
    ///     metadata table order. Compiler-generated nested types (closures, state machines,
    ///     the cached-lambda class, etc.) are always excluded, even at <see cref="ApiVisibility.All"/>:
    ///     they are implementation details with no source-level documentation, and several of
    ///     their names contain characters (<c>&lt;</c>, <c>&gt;</c>, <c>|</c>) that are invalid in
    ///     Windows file paths. The obsolete and exclude-pattern filters are the ones the generator applies
    ///     to top-level types and <see cref="DocumentationCoverageChecker"/> applies at every nesting level,
    ///     so the documented output and the coverage check agree; a nested ref struct that only the compiler
    ///     marks obsolete stays documented (see <see cref="IsObsolete"/>). A nested type left out here takes
    ///     its own nested types with it, because none of them is reached. Every page, Nested Types row,
    ///     "Inherited from" link, and type or <c>cref</c> link derives from this list (through
    ///     <see cref="IsTypeDocumented"/> and the generator's emitted-type index).
    /// </remarks>
    /// <param name="type">The declaring type whose nested types are to be filtered.</param>
    /// <returns>
    ///     An ordered enumerable of nested <see cref="TypeDefinition"/> instances that pass
    ///     the visibility, obsolete, and exclude-pattern filters.
    /// </returns>
    internal IEnumerable<TypeDefinition> GetVisibleNestedTypes(TypeDefinition type)
    {
        return type.NestedTypes
            .Where(t => !IsCompilerGenerated(t))
            .Where(t => Model.Options.Visibility switch
            {
                ApiVisibility.Public => t.IsNestedPublic,
                ApiVisibility.PublicAndProtected => t.IsNestedPublic || t.IsNestedFamily || t.IsNestedFamilyOrAssembly,
                ApiVisibility.All => true,
                _ => t.IsNestedPublic,
            })
            .Where(t => Model.Options.IncludeObsolete || !IsObsolete(t))
            .Where(t => !DotNetGenerator.IsExcluded(t, Model.ExcludePatterns))
            .OrderBy(t => t.Name, StringComparer.Ordinal);
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="member"/> satisfies the visibility
    ///     setting in <see cref="DotNetAstModel.Options"/>.
    /// </summary>
    /// <remarks>Applies the shared tier rule of <see cref="IsMemberVisibleAtTier"/> at the emission tier.</remarks>
    /// <param name="member">The member to test.</param>
    /// <returns><c>true</c> when the member is visible under the current visibility setting.</returns>
    internal bool IsMemberVisible(IMemberDefinition member) =>
        IsMemberVisibleAtTier(member, Model.Options.Visibility);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="member"/> is part of the API documented at
    ///     visibility <paramref name="tier"/>.
    /// </summary>
    /// <remarks>
    ///     The single member-visibility rule shared by the emitters (through <see cref="IsMemberVisible"/>)
    ///     and by <see cref="DocumentationCoverageChecker"/>, so a member is documented exactly when its
    ///     documentation is required. <see cref="ApiVisibility.All"/> includes every member;
    ///     <see cref="ApiVisibility.Public"/> requires a public member and
    ///     <see cref="ApiVisibility.PublicAndProtected"/> also accepts <c>protected</c> and
    ///     <c>protected internal</c>. An explicit interface implementation is private in metadata, but
    ///     a caller reaches it through the interface, so its visibility is that of the implemented
    ///     interface member instead (see <see cref="IsExplicitImplementationVisibleAtTier"/>). Reads only
    ///     metadata, but may load an interface's assembly through the module's assembly resolver.
    /// </remarks>
    /// <param name="member">The member to test.</param>
    /// <param name="tier">The visibility tier.</param>
    /// <returns><see langword="true"/> when the member is visible at <paramref name="tier"/>.</returns>
    internal static bool IsMemberVisibleAtTier(IMemberDefinition member, ApiVisibility tier)
    {
        // Every member is part of the All tier
        if (tier == ApiVisibility.All)
        {
            return true;
        }

        // An explicit implementation takes its visibility from the interface member it implements
        if (GetExplicitInterface(member) is { } explicitInterface)
        {
            return IsExplicitImplementationVisibleAtTier(member, explicitInterface, tier);
        }

        return tier == ApiVisibility.PublicAndProtected ? IsMemberPublicOrProtected(member) : IsMemberPublic(member);
    }

    /// <summary>
    ///     Returns <see langword="true"/> when the explicit implementation <paramref name="member"/> of
    ///     <paramref name="explicitInterface"/> is visible at <paramref name="tier"/> (not
    ///     <see cref="ApiVisibility.All"/>).
    /// </summary>
    /// <remarks>
    ///     The implementation is visible exactly when a caller of the documented API can reach the member
    ///     it implements: the interface type, its type arguments, and each type it is nested in must be
    ///     visible at the tier (see <see cref="IsTypeVisibleAtTier"/>), and so must the interface member
    ///     itself, which a C# 8 interface can declare <c>protected</c>, <c>protected internal</c>,
    ///     <c>private protected</c>, or <c>internal</c>. When the interface member cannot be resolved
    ///     (its assembly is not found; supply it with <c>--reference-paths</c>), it is taken to be
    ///     public, as almost every interface member is.
    /// </remarks>
    /// <param name="member">The explicit implementation.</param>
    /// <param name="explicitInterface">The interface it implements.</param>
    /// <param name="tier">The visibility tier, <see cref="ApiVisibility.Public"/> or <see cref="ApiVisibility.PublicAndProtected"/>.</param>
    /// <returns><see langword="true"/> when the implementation is visible at <paramref name="tier"/>.</returns>
    private static bool IsExplicitImplementationVisibleAtTier(IMemberDefinition member, TypeReference explicitInterface, ApiVisibility tier)
    {
        if (!IsTypeVisibleAtTier(explicitInterface, tier))
        {
            return false;
        }

        var implemented = TryResolveImplementedMethod(GetRepresentativeMethod(member));
        return implemented == null ||
               (tier == ApiVisibility.PublicAndProtected ? IsMethodPublicOrProtected(implemented) : implemented.IsPublic);
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="type"/> is visible at <paramref name="tier"/>:
    ///     the type, each type it is nested in, and every type argument it is built from.
    /// </summary>
    /// <remarks>
    ///     <see cref="ApiVisibility.Public"/> requires a public top-level type and a public type at every
    ///     nesting level; <see cref="ApiVisibility.PublicAndProtected"/> also accepts a nesting level that
    ///     is <c>protected</c> or <c>protected internal</c>, as the member rule does
    ///     (<c>private protected</c>, <c>internal</c>, and <c>private</c> never count below
    ///     <see cref="ApiVisibility.All"/>). A generic instance is visible when its open type and all of its
    ///     type arguments are (<c>IEquatable&lt;InternalType&gt;</c> is not); arrays, pointers, by-reference
    ///     types, and modifiers follow their element type; a function pointer follows its return and
    ///     parameter types; a generic parameter is always visible. A type of another assembly is judged
    ///     the same way once resolved; a type that cannot be resolved (its assembly is not found) is taken
    ///     to be visible, because only public types of another assembly can normally be referenced.
    ///     Reads only metadata, but may load a type's assembly through the module's assembly resolver.
    /// </remarks>
    /// <param name="type">The type to test.</param>
    /// <param name="tier">The visibility tier.</param>
    /// <returns><see langword="true"/> when the type is visible at <paramref name="tier"/>.</returns>
    internal static bool IsTypeVisibleAtTier(TypeReference type, ApiVisibility tier) => type switch
    {
        _ when tier == ApiVisibility.All => true,
        GenericParameter => true,
        GenericInstanceType generic =>
            IsTypeVisibleAtTier(generic.ElementType, tier) && generic.GenericArguments.All(a => IsTypeVisibleAtTier(a, tier)),
        FunctionPointerType functionPointer =>
            IsTypeVisibleAtTier(functionPointer.ReturnType, tier) && functionPointer.Parameters.All(p => IsTypeVisibleAtTier(p.ParameterType, tier)),
        TypeSpecification specification => IsTypeVisibleAtTier(specification.ElementType, tier),
        _ => TryResolve(type) is not { } definition || IsDeclaringChainVisibleAtTier(definition, tier),
    };

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="type"/> and every type it is nested in are
    ///     accessible at <paramref name="tier"/> (see <see cref="IsTypeVisibleAtTier"/>).
    /// </summary>
    /// <param name="type">The resolved type definition.</param>
    /// <param name="tier">The visibility tier, <see cref="ApiVisibility.Public"/> or <see cref="ApiVisibility.PublicAndProtected"/>.</param>
    /// <returns><see langword="true"/> when the whole declaring chain is accessible.</returns>
    private static bool IsDeclaringChainVisibleAtTier(TypeDefinition type, ApiVisibility tier)
    {
        var accessible = type switch
        {
            { IsNested: false } => type.IsPublic,
            _ when tier == ApiVisibility.PublicAndProtected => type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamilyOrAssembly,
            _ => type.IsNestedPublic,
        };

        return accessible && (type.DeclaringType == null || IsDeclaringChainVisibleAtTier(type.DeclaringType, tier));
    }

    /// <summary>
    ///     Returns the method that carries the interface implementation of a member: the method itself,
    ///     a property's getter (or setter), or an event's add accessor.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns>The representative method, or <see langword="null"/> for a member without one.</returns>
    private static MethodDefinition? GetRepresentativeMethod(IMemberDefinition member) => member switch
    {
        MethodDefinition method => method,
        PropertyDefinition property => property.GetMethod ?? property.SetMethod,
        EventDefinition evt => evt.AddMethod,
        _ => null,
    };

    /// <summary>
    ///     Resolves the interface method that <paramref name="method"/> explicitly implements, or returns
    ///     <see langword="null"/> when it implements none or the interface's assembly cannot be loaded.
    /// </summary>
    /// <remarks>
    ///     Goes through <see cref="TryResolveReference{T}"/>, so an interface whose assembly is already
    ///     known to be missing is not looked up again.
    /// </remarks>
    /// <param name="method">The implementing method (an explicit implementation or one of its accessors).</param>
    /// <returns>The implemented interface method, or <see langword="null"/>.</returns>
    private static MethodDefinition? TryResolveImplementedMethod(MethodDefinition? method)
    {
        if (method is not { HasOverrides: true })
        {
            return null;
        }

        var implemented = method.Overrides[0];
        return TryResolveReference(implemented, () => implemented.Resolve());
    }

    /// <summary>Returns <c>true</c> when <paramref name="member"/> is publicly accessible.</summary>
    /// <param name="member">The member to test.</param>
    /// <returns><c>true</c> when the member is public.</returns>
    internal static bool IsMemberPublic(IMemberDefinition member) => member switch
    {
        MethodDefinition m => m.IsPublic,
        PropertyDefinition p => (p.GetMethod?.IsPublic ?? false) || (p.SetMethod?.IsPublic ?? false),
        FieldDefinition f => f.IsPublic,
        EventDefinition e => e.AddMethod?.IsPublic ?? false,
        _ => false,
    };

    /// <summary>Returns <c>true</c> when <paramref name="member"/> is public or protected.</summary>
    /// <param name="member">The member to test.</param>
    /// <returns><c>true</c> when the member is public or protected.</returns>
    internal static bool IsMemberPublicOrProtected(IMemberDefinition member) => member switch
    {
        MethodDefinition m => IsMethodPublicOrProtected(m),
        PropertyDefinition p => IsPropertyPublicOrProtected(p),
        FieldDefinition f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly,
        EventDefinition e => IsEventAddMethodPublicOrProtected(e),
        _ => false,
    };

    /// <summary>Returns <c>true</c> when <paramref name="method"/> is public, family, or family-or-assembly accessible.</summary>
    /// <param name="method">The method to inspect, or <see langword="null"/>.</param>
    /// <returns><c>true</c> when <paramref name="method"/> is not <see langword="null"/> and is public or protected.</returns>
    private static bool IsMethodPublicOrProtected(MethodDefinition? method)
    {
        if (method is null)
        {
            return false;
        }

        var isPublic = method.IsPublic;
        var isFamily = method.IsFamily;
        var isFamilyOrAssembly = method.IsFamilyOrAssembly;
        return isPublic || isFamily || isFamilyOrAssembly;
    }

    /// <summary>Returns <c>true</c> when <paramref name="e"/>'s add-accessor is public or protected.</summary>
    /// <param name="e">The event to inspect.</param>
    /// <returns><c>true</c> when the add-accessor is public, family, or family-or-assembly accessible.</returns>
    private static bool IsEventAddMethodPublicOrProtected(EventDefinition e) =>
        IsMethodPublicOrProtected(e.AddMethod);

    /// <summary>Returns <c>true</c> when <paramref name="p"/> has a public or protected getter or setter.</summary>
    /// <param name="p">The property to inspect.</param>
    /// <returns><c>true</c> when at least one accessor is publicly or protected-family accessible.</returns>
    internal static bool IsPropertyPublicOrProtected(PropertyDefinition p)
    {
        var getterVisible = IsMethodPublicOrProtected(p.GetMethod);
        var setterVisible = IsMethodPublicOrProtected(p.SetMethod);
        return getterVisible || setterVisible;
    }

    /// <summary>
    ///     Enumerates all members of <paramref name="type"/> that pass the current visibility,
    ///     obsolete, and compiler-generated filters.
    /// </summary>
    /// <param name="type">The type whose members to inspect.</param>
    /// <returns>An enumerable of visible member definitions.</returns>
    internal IEnumerable<IMemberDefinition> GetVisibleMembers(TypeDefinition type) =>
        GetCandidateMembers(type).Where(ShouldIncludeMember);

    /// <summary>
    ///     Enumerates all structurally-eligible members of <paramref name="type"/> — i.e. those
    ///     that pass the same compiler-generated/special-name structural filters as
    ///     <see cref="GetVisibleMembers"/> — without applying any visibility or obsolete
    ///     filtering.
    /// </summary>
    /// <remarks>
    ///     Extracted from <see cref="GetVisibleMembers"/> so that
    ///     <c>DotNetEmitterGradualDisclosure.BuildMemberPageIndex</c> can apply its own
    ///     caller-supplied <c>isMemberEmitted</c> predicate (needed because it is invoked before
    ///     the owning <see cref="DotNetEmitter"/> instance's visibility rules have a public,
    ///     type-agnostic callable surface in some call paths) without duplicating the structural
    ///     filtering rules in a second, drift-prone copy.
    ///     <para>
    ///         The compiler-generated implementation methods of C# 14 extension members (see
    ///         <see cref="DotNetExtensionBlocks"/>) are left out: an extension member is documented once, from
    ///         its declaration in the extension block (see <see cref="GetExtensionCandidateMembers"/>), never as
    ///         the static method the compiler turns it into. Classic <c>this</c>-parameter extension methods are
    ///         ordinary candidates.
    ///     </para>
    ///     <para>
    ///         Compiler-generated methods are left out, except the public API the compiler synthesizes for a
    ///         record that C# code calls directly (see <see cref="IsListedRecordSynthesizedMember"/>), so the
    ///         page writer, the cref-link index, the name registry, the single-file output, and the
    ///         inherited-members table all list the same record members.
    ///     </para>
    /// </remarks>
    /// <param name="type">The type whose candidate members to inspect.</param>
    /// <returns>An enumerable of structurally-eligible member definitions, unfiltered by visibility.</returns>
    internal static IEnumerable<IMemberDefinition> GetCandidateMembers(TypeDefinition type)
    {
        // Methods: exclude special-name accessors (property getters/setters, event add/remove)
        // but always include constructors, leave out compiler-generated methods other than the
        // listed record members, and leave out the implementation methods of extension members
        var extensionBlocks = DotNetExtensionBlocks.ForContainer(type);
        foreach (var method in type.Methods
            .Where(m => !IsSpecialNameNonConstructor(m) &&
                        (!IsCompilerGenerated(m) || IsListedRecordSynthesizedMember(m)) &&
                        !(extensionBlocks?.IsImplementation(m) ?? false)))
        {
            yield return method;
        }

        // Properties: skip compiler-generated properties such as a record's synthesized
        // `EqualityContract` (used by the generated `Equals` to distinguish types in an
        // inheritance hierarchy), a protected hook of the record pattern that C# code never
        // reads and that has no source line to attach a <summary> to
        foreach (var prop in type.Properties.Where(p => !IsCompilerGenerated(p)))
        {
            yield return prop;
        }

        // Fields: skip compiler-generated backing fields (names contain angle brackets) and
        // the compiler-generated enum backing field named "value__" that does not appear
        // in source and has no meaningful documentation
        foreach (var field in type.Fields
            .Where(f => f.Name != "value__" && !IsCompilerGeneratedField(f)))
        {
            yield return field;
        }

        foreach (var evt in type.Events)
        {
            yield return evt;
        }
    }

    /// <summary>Returns <c>true</c> when <paramref name="member"/> passes both visibility and obsolete filters.</summary>
    /// <param name="member">The member to evaluate.</param>
    /// <returns><c>true</c> when the member is visible and not filtered out by the obsolete setting.</returns>
    internal bool ShouldIncludeMember(IMemberDefinition member) =>
        IsMemberVisible(member) && (Model.Options.IncludeObsolete || !IsObsolete(member));

    // =========================================================================
    // C# 14 extension members
    // =========================================================================

    /// <summary>
    ///     Enumerates the documentable members of every C# 14 extension block declared by
    ///     <paramref name="type"/> (skeleton properties and methods, operators included; see
    ///     <see cref="DotNetExtensionBlocks"/>), without any visibility or obsolete filtering.
    /// </summary>
    /// <remarks>
    ///     The counterpart of <see cref="GetCandidateMembers"/> for extension members: the page writer, the
    ///     cref-link index, and the name registry each take the union of both, so they allocate the pages of a
    ///     static class's own members and of its extension members together. Empty for every type that
    ///     declares no extension block. Pure apart from the one-time module analysis; thread-safe.
    /// </remarks>
    /// <param name="type">The type whose extension members to enumerate.</param>
    /// <returns>The extension members in block order, then metadata order.</returns>
    internal static IEnumerable<IMemberDefinition> GetExtensionCandidateMembers(TypeDefinition type) =>
        DotNetExtensionBlocks.ForContainer(type)?.GetBlocks(type).SelectMany(b => b.Members) ?? [];

    /// <summary>
    ///     Returns the extension blocks of <paramref name="type"/> that have at least one member passing
    ///     <see cref="ShouldIncludeMember"/>, each with only those members.
    /// </summary>
    /// <param name="type">The static class whose blocks to list.</param>
    /// <returns>The visible blocks in display order; empty when there are none.</returns>
    internal IReadOnlyList<ExtensionBlock> GetVisibleExtensionBlocks(TypeDefinition type) =>
        DotNetExtensionBlocks.ForContainer(type)?.GetBlocks(type)
            .Select(b => b with { Members = b.Members.Where(ShouldIncludeMember).ToList() })
            .Where(b => b.Members.Count > 0)
            .ToList() ?? [];

    /// <summary>
    ///     Returns <see langword="true"/> and the declaring block when <paramref name="member"/> is a member
    ///     (or property accessor) of a C# 14 extension block.
    /// </summary>
    /// <param name="member">The member to test.</param>
    /// <param name="block">The declaring block, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an extension member.</returns>
    internal static bool TryGetExtensionBlock(IMemberDefinition member, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ExtensionBlock? block)
    {
        block = DotNetExtensionBlocks.FindBlock(member);
        return block != null;
    }

    /// <summary>
    ///     Returns the type whose documentation shows <paramref name="member"/>: the static class that declares
    ///     the extension block for an extension member, and the declaring type for every other member.
    /// </summary>
    /// <remarks>
    ///     An extension member is declared, in metadata, on a compiler-generated grouping type that is never
    ///     documented; every page, label, and coverage entry names the static class instead.
    /// </remarks>
    /// <param name="member">The member.</param>
    /// <returns>The documenting type.</returns>
    internal static TypeDefinition GetDocumentingType(IMemberDefinition member) =>
        TryGetExtensionBlock(member, out var block) ? block.Container : member.DeclaringType;

    /// <summary>Returns the namespace of the outermost type that encloses <paramref name="type"/> (or of the type itself).</summary>
    /// <remarks>Metadata gives a nested type no namespace of its own; this is the namespace its source declares it in.</remarks>
    /// <param name="type">The type.</param>
    /// <returns>The namespace, empty for the global namespace.</returns>
    internal static string GetTopLevelNamespace(TypeDefinition type)
    {
        var outermost = type;
        while (outermost.DeclaringType != null)
        {
            outermost = outermost.DeclaringType;
        }

        return outermost.Namespace;
    }

    /// <summary>
    ///     Builds the C# declaration of an extension block as written in source, for example
    ///     <c>extension(ExtensionReceiver receiver)</c>, <c>extension&lt;T&gt;(List&lt;T&gt; list) where T : class</c>,
    ///     <c>extension(ref int number)</c>, or <c>extension(ExtensionReceiver)</c> for an unnamed receiver.
    /// </summary>
    /// <remarks>
    ///     The type parameters, their constraints, and the receiver (with its <c>ref</c>/<c>in</c>/<c>scoped</c>
    ///     keywords and nullable annotations) are read from the block's marker type and method, which carry the
    ///     source names; the shared <see cref="FormatParameter"/> and <see cref="BuildGenericConstraints"/> keep
    ///     the spelling identical to every other signature. Used as the block heading (without constraints), in
    ///     the block's signature block, and around every extension member's signature; the signature forms (with
    ///     constraints) also show the receiver's contract attributes, the heading form does not. Pure and thread-safe.
    /// </remarks>
    /// <param name="block">The extension block.</param>
    /// <param name="contextNamespace">Used to simplify the receiver and constraint type names.</param>
    /// <param name="includeConstraints">Whether to append the <c>where</c> clauses.</param>
    /// <returns>The declaration text, raw (not Markdown-escaped).</returns>
    internal static string BuildExtensionDeclaration(ExtensionBlock block, string contextNamespace, bool includeConstraints)
    {
        var typeParameters = block.MarkerType.HasGenericParameters
            ? $"<{string.Join(", ", block.MarkerType.GenericParameters.Select(p => p.Name))}>"
            : string.Empty;
        var receiver = FormatParameter(block.Receiver, block.MarkerMethod, contextNamespace, includeName: block.HasNamedReceiver, includeDefault: false, includeAttributes: includeConstraints);
        var constraints = includeConstraints ? BuildGenericConstraints(block.MarkerType.GenericParameters, contextNamespace) : string.Empty;
        return $"extension{typeParameters}({receiver}){constraints}";
    }

    /// <summary>
    ///     Builds the receiver part of an extension member's display name, written like the C# cref syntax
    ///     for extension members: <c>extension(ExtensionReceiver)</c>, <c>extension&lt;T&gt;(IEnumerable&lt;T&gt;)</c>,
    ///     <c>extension(ref int)</c>, <c>extension(string?)</c>.
    /// </summary>
    /// <remarks>
    ///     The receiver is written without its name and the block without constraints, so two blocks that
    ///     extend the same type read alike, as they do in C# and in the compiler's CS1591 message
    ///     (<c>E.extension(R).M()</c>). Pure and thread-safe.
    /// </remarks>
    /// <param name="block">The extension block.</param>
    /// <returns>The receiver display text, raw (not Markdown-escaped).</returns>
    internal static string BuildExtensionReceiverDisplay(ExtensionBlock block)
    {
        var contextNamespace = GetTopLevelNamespace(block.Container);
        var typeParameters = block.MarkerType.HasGenericParameters
            ? $"<{string.Join(", ", block.MarkerType.GenericParameters.Select(p => p.Name))}>"
            : string.Empty;
        var receiver = FormatParameter(block.Receiver, block.MarkerMethod, contextNamespace, includeName: false, includeDefault: false);
        return $"extension{typeParameters}({receiver})";
    }

    /// <summary>Returns the display prefix (<c>extension(R).</c>) of an extension member, or an empty string for every other member.</summary>
    /// <param name="member">The member to name.</param>
    /// <returns>The prefix including its trailing dot, or <see cref="string.Empty"/>.</returns>
    private static string GetExtensionDisplayPrefix(IMemberDefinition member) =>
        TryGetExtensionBlock(member, out var block) ? BuildExtensionReceiverDisplay(block) + "." : string.Empty;

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="member"/> is static: a static method, or a
    ///     property or event whose accessors are static.
    /// </summary>
    /// <param name="member">The member to test.</param>
    /// <returns><see langword="true"/> for a static member.</returns>
    private static bool IsStaticMember(IMemberDefinition member) => member switch
    {
        MethodDefinition method => method.IsStatic,
        PropertyDefinition property => (property.GetMethod ?? property.SetMethod)?.IsStatic ?? false,
        EventDefinition evt => evt.AddMethod?.IsStatic ?? false,
        _ => false,
    };

    /// <summary>
    ///     Returns the block whose receiver an extension member's page documents: the block of an
    ///     <em>instance</em> extension member with a named receiver, or <see langword="null"/> for a static
    ///     extension member and for every other member.
    /// </summary>
    /// <remarks>
    ///     Only an instance member operates on the receiver, so only its page shows the Receiver table (the
    ///     receiver's name, type, and the block's <c>&lt;param&gt;</c> text), as the language specification asks
    ///     documentation tools to copy the block's parameter documentation to instance members.
    /// </remarks>
    /// <param name="member">The member being documented.</param>
    /// <returns>The block, or <see langword="null"/>.</returns>
    internal static ExtensionBlock? GetExtensionReceiverBlock(IMemberDefinition member) =>
        TryGetExtensionBlock(member, out var block) && block.HasNamedReceiver && !IsStaticMember(member) ? block : null;

    /// <summary>Column headers of the table that documents the receiver of an extension block or member.</summary>
    internal static readonly string[] ReceiverTableHeaders = ["Receiver", "Type", DescriptionColumnHeader];

    /// <summary>
    ///     Builds the single row of a Receiver table: the receiver's name, its type (with its <c>ref</c> kind),
    ///     and the block's <c>&lt;param&gt;</c> description or the no-description placeholder.
    /// </summary>
    /// <param name="block">The extension block; its receiver must be named.</param>
    /// <param name="xmlDocs">The XML documentation index.</param>
    /// <param name="linkContext">Optional cref link context.</param>
    /// <param name="linkifyType">
    ///     Renders the receiver type with its nullability cursor; the gradual-disclosure emitter links it and
    ///     records external types, the single-file emitter writes plain text.
    /// </param>
    /// <returns>The row cells.</returns>
    internal static string[] BuildReceiverRow(
        ExtensionBlock block,
        XmlDocReader xmlDocs,
        CrefLinkContext? linkContext,
        Func<TypeReference, NullabilityCursor, string> linkifyType)
    {
        var receiver = block.Receiver;
        var description = xmlDocs.GetParams(BuildTypeId(block.MarkerType), linkContext)
            .FirstOrDefault(p => p.Name == receiver.Name).Description;
        var type = GetRefKindKeyword(receiver) + linkifyType(receiver.ParameterType, CreateNullability(receiver.CustomAttributes, block.MarkerMethod));
        return [EscapeMarkdownHeading(receiver.Name), type, string.IsNullOrEmpty(description) ? NoDescriptionPlaceholder : description];
    }

    /// <summary>
    ///     Builds the type-parameter rows of a member page: for an extension member the type parameters of its
    ///     block (documented by the block's <c>&lt;typeparam&gt;</c>), then those of a generic method (documented
    ///     by its own).
    /// </summary>
    /// <remarks>
    ///     Shared by both emitters, so a member of a generic block shows the block's <c>T</c> on its page in
    ///     every format. For every member that is not an extension member the rows are exactly the method's
    ///     own type parameters, as before.
    /// </remarks>
    /// <param name="member">The member being documented.</param>
    /// <param name="xmlDocs">The XML documentation index.</param>
    /// <param name="linkContext">Optional cref link context.</param>
    /// <returns>The rows; empty when the member has no type parameters.</returns>
    internal static List<string[]> BuildMemberTypeParameterRows(IMemberDefinition member, XmlDocReader xmlDocs, CrefLinkContext? linkContext)
    {
        var rows = new List<string[]>();
        if (TryGetExtensionBlock(member, out var block) && block.MarkerType.HasGenericParameters)
        {
            rows.AddRange(BuildTypeParameterRows(
                block.MarkerType.GenericParameters,
                xmlDocs.GetTypeParameters(BuildTypeId(block.MarkerType), linkContext)));
        }

        if (member is MethodDefinition { HasGenericParameters: true } method)
        {
            rows.AddRange(BuildTypeParameterRows(
                method.GenericParameters,
                xmlDocs.GetTypeParameters(BuildMemberId(method), linkContext)));
        }

        return rows;
    }

    /// <summary>A member name and kind listed in an "Inherited Members" table.</summary>
    /// <param name="Name">The member name (overloads collapse to one entry).</param>
    /// <param name="Kind">The member kind label (<c>Property</c>, <c>Method</c>, <c>Field</c> or <c>Event</c>).</param>
    internal sealed record InheritedMember(string Name, string Kind);

    /// <summary>The members one base type or base interface contributes to a derived type.</summary>
    /// <param name="DeclaringType">The base type reference exactly as <paramref name="Owner"/> names it.</param>
    /// <param name="Members">The inherited members, ordered by kind then name; empty when unresolved.</param>
    /// <param name="IsUnresolved">
    ///     <see langword="true"/> when the base type's assembly could not be resolved, so its members are unknown.
    /// </param>
    /// <param name="Owner">
    ///     The type whose metadata names <paramref name="DeclaringType"/>: the class whose base class it is, or
    ///     the interface whose interface list holds it. Its metadata carries the nullable annotations of the
    ///     reference's type arguments (see <see cref="CreateInheritedDeclaringTypeNullability"/>).
    /// </param>
    internal sealed record InheritedMemberGroup(TypeReference DeclaringType, IReadOnlyList<InheritedMember> Members, bool IsUnresolved, TypeDefinition Owner);

    /// <summary>
    ///     Creates the nullable flag cursor for the base type that <paramref name="group"/> is inherited
    ///     from, read from the metadata of the type that names it.
    /// </summary>
    /// <remarks>
    ///     A base class reference carries no flags of its own: the compiler writes them on the class that
    ///     names it (see <see cref="CreateBaseTypeNullability"/>), and those of a base interface on the
    ///     naming interface's entry for it (see <see cref="CreateInterfaceNullability"/>). Using the owner
    ///     recorded at each step of the walk, rather than the documented type, keeps the annotations right
    ///     for a base of a base (<c>Base&lt;string?&gt;</c> named by an intermediate class). Reads only
    ///     metadata; returns a new cursor on every call, since rendering consumes it.
    /// </remarks>
    /// <param name="group">The inherited-member group whose declaring type is rendered.</param>
    /// <returns>A new cursor positioned at the declaring type, or <see langword="null"/> when no flags are known.</returns>
    internal static NullabilityCursor? CreateInheritedDeclaringTypeNullability(InheritedMemberGroup group) =>
        group.Owner.IsInterface
            ? CreateInterfaceNullability(group.Owner, group.DeclaringType)
            : CreateBaseTypeNullability(group.Owner);

    /// <summary>
    ///     Collects the members <paramref name="type"/> inherits from its base classes (or, for an
    ///     interface, its base interfaces), grouped by declaring type nearest-first.
    /// </summary>
    /// <remarks>
    ///     Inherited members are display-only: they get no page of their own and are deliberately
    ///     never added to the member-page index, the cref link indices or documentation coverage.
    ///     Excluded are constructors, operators, members hidden or overridden by a more-derived type
    ///     (matched by name plus parameter types, or by name alone for properties, fields and events),
    ///     compiler-generated members, members not visible at the configured tier and obsolete members
    ///     when obsolete members are not included. <c>System.Object</c> and the implicit
    ///     <c>ValueType</c>/<c>Enum</c>/<c>MulticastDelegate</c> roots are never listed. A base type
    ///     whose assembly cannot be resolved ends the walk and is reported as unresolved.
    /// </remarks>
    /// <param name="type">The derived type.</param>
    /// <returns>The non-empty inherited-member groups, plus any unresolved base.</returns>
    internal IReadOnlyList<InheritedMemberGroup> CollectInheritedMembers(TypeDefinition type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        AddMemberSignatures(type, seen);
        var groups = new List<InheritedMemberGroup>();

        if (type.IsInterface)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            CollectInterfaceMembers(type, seen, visited, groups);
            return groups;
        }

        // Walk the base class chain; each base reference is named by the previous type (its owner)
        var owner = type;
        var baseRef = type.BaseType;
        while (baseRef != null && !IsImplicitRootType(baseRef))
        {
            var baseDef = TryResolve(baseRef);
            if (baseDef == null)
            {
                groups.Add(new InheritedMemberGroup(baseRef, Array.Empty<InheritedMember>(), IsUnresolved: true, owner));
                break;
            }

            AddInheritedGroup(baseRef, baseDef, owner, seen, groups);
            owner = baseDef;
            baseRef = baseDef.BaseType;
        }

        return groups;
    }

    /// <summary>Recursively collects the members of every interface <paramref name="type"/> extends.</summary>
    /// <param name="type">The interface (or derived interface) whose base interfaces to walk; it names each of them.</param>
    /// <param name="seen">Signatures already declared by more-derived types.</param>
    /// <param name="visited">Full names of interfaces already processed.</param>
    /// <param name="groups">The accumulator receiving one group per base interface.</param>
    private void CollectInterfaceMembers(TypeDefinition type, HashSet<string> seen, HashSet<string> visited, List<InheritedMemberGroup> groups)
    {
        foreach (var implemented in type.Interfaces.Select(i => i.InterfaceType))
        {
            if (!visited.Add(implemented.FullName))
            {
                continue;
            }

            var baseDef = TryResolve(implemented);
            if (baseDef == null)
            {
                groups.Add(new InheritedMemberGroup(implemented, Array.Empty<InheritedMember>(), IsUnresolved: true, type));
                continue;
            }

            AddInheritedGroup(implemented, baseDef, type, seen, groups);
            CollectInterfaceMembers(baseDef, seen, visited, groups);
        }
    }

    /// <summary>Adds the visible, not-hidden members of <paramref name="baseDef"/> as one group, then records all its signatures.</summary>
    /// <param name="baseRef">The base type reference as named by <paramref name="owner"/>.</param>
    /// <param name="baseDef">The resolved base type definition.</param>
    /// <param name="owner">The type that names <paramref name="baseRef"/> (see <see cref="InheritedMemberGroup.Owner"/>).</param>
    /// <param name="seen">Signatures already declared by more-derived types; updated in place.</param>
    /// <param name="groups">The accumulator receiving the group when it has members.</param>
    private void AddInheritedGroup(TypeReference baseRef, TypeDefinition baseDef, TypeDefinition owner, HashSet<string> seen, List<InheritedMemberGroup> groups)
    {
        var members = GetCandidateMembers(baseDef)
            .Where(m => !(m is MethodDefinition method && (method.IsConstructor || IsOperator(method) || method.Name == "Finalize")))
            .Where(m => !IsHiddenInheritedRecordMember(baseDef, m))
            .Where(IsInheritableAtTier)
            .Where(m => Model.Options.IncludeObsolete || !IsObsolete(m))
            .Where(m => !seen.Contains(GetMemberSignatureKey(m)))
            .Select(m => new InheritedMember(m.Name, GetMemberKindName(m)))
            .Distinct()
            .OrderBy(m => KindRank(m.Kind))
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();

        AddMemberSignatures(baseDef, seen);
        if (members.Count > 0)
        {
            groups.Add(new InheritedMemberGroup(baseRef, members, IsUnresolved: false, owner));
        }
    }

    /// <summary>
    ///     Returns <see langword="true"/> when a base member is inherited and visible at the configured tier.
    ///     At <see cref="ApiVisibility.All"/> every non-private member qualifies (private members are never inherited).
    /// </summary>
    /// <param name="member">The base-type member.</param>
    /// <returns><see langword="true"/> when the member should be listed.</returns>
    private bool IsInheritableAtTier(IMemberDefinition member) => Model.Options.Visibility switch
    {
        ApiVisibility.Public => IsMemberPublic(member),
        ApiVisibility.PublicAndProtected => IsMemberPublicOrProtected(member),
        _ => !IsMemberPrivate(member),
    };

    /// <summary>Returns <see langword="true"/> when every accessor of <paramref name="member"/> is private.</summary>
    /// <param name="member">The member to test.</param>
    /// <returns><see langword="true"/> for private members.</returns>
    private static bool IsMemberPrivate(IMemberDefinition member) => member switch
    {
        MethodDefinition m => m.IsPrivate,
        PropertyDefinition p => (p.GetMethod?.IsPrivate ?? true) && (p.SetMethod?.IsPrivate ?? true),
        FieldDefinition f => f.IsPrivate,
        EventDefinition e => e.AddMethod?.IsPrivate ?? true,
        _ => true,
    };

    /// <summary>Returns <see langword="true"/> for the implicit roots that are never listed as a base.</summary>
    /// <param name="type">The base type reference.</param>
    /// <returns><see langword="true"/> for Object, ValueType, Enum and MulticastDelegate.</returns>
    private static bool IsImplicitRootType(TypeReference type) =>
        type.FullName is "System.Object" or "System.ValueType" or "System.Enum" or "System.MulticastDelegate";

    /// <summary>
    ///     Returns <see langword="true"/> for a base record's member that the inherited-members table leaves
    ///     out: a member the compiler synthesized for the record, other than its <c>Deconstruct</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every member the compiler synthesizes for a record carries <c>CompilerGeneratedAttribute</c> and
    ///         no user-declared member does, so the attribute (not the member name) decides. Only the listed
    ///         synthesized members (see <see cref="IsListedRecordSynthesizedMember"/>) reach this predicate, and
    ///         the operators are removed before it, so in practice it hides the base record's <c>Equals(Base)</c>:
    ///         a derived record overrides it, but when the base is a constructed generic record the derived
    ///         override names <c>Equals(Base&lt;int&gt;)</c> and the signature check misses it. The base's
    ///         synthesized <c>Deconstruct</c> stays callable on the derived record with the base's positional
    ///         parameters and is listed like any other inherited method.
    ///     </para>
    ///     <para>
    ///         A user-declared member of a base record, such as an <c>Equals(string)</c>, <c>PrintMembers</c>,
    ///         <c>Deconstruct</c> or <c>ToString(string)</c> overload, is not compiler-generated and is listed
    ///         like any other inherited member unless the derived record overrides or hides it. Reads only
    ///         metadata; thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="declaringType">The type that declares the member.</param>
    /// <param name="member">The member to test.</param>
    /// <returns><see langword="true"/> for synthesized record members other than <c>Deconstruct</c>.</returns>
    private static bool IsHiddenInheritedRecordMember(TypeDefinition declaringType, IMemberDefinition member) =>
        IsRecordType(declaringType) &&
        IsCompilerGenerated(member) &&
        !(member is MethodDefinition method && GetListedRecordMember(method) == ListedRecordMember.Deconstruct);

    /// <summary>Records the signature key of every member declared on <paramref name="type"/>, whatever its visibility.</summary>
    /// <param name="type">The type whose members to record.</param>
    /// <param name="seen">The set to add to.</param>
    private static void AddMemberSignatures(TypeDefinition type, HashSet<string> seen)
    {
        foreach (var method in type.Methods)
        {
            seen.Add(GetMemberSignatureKey(method));
        }

        foreach (var property in type.Properties)
        {
            seen.Add(GetMemberSignatureKey(property));
        }

        foreach (var field in type.Fields)
        {
            seen.Add(GetMemberSignatureKey(field));
        }

        foreach (var evt in type.Events)
        {
            seen.Add(GetMemberSignatureKey(evt));
        }
    }

    /// <summary>Builds the key used to decide whether a member is overridden or hidden by a more-derived type.</summary>
    /// <param name="member">The member.</param>
    /// <returns>Name plus parameter types for methods; the bare name for properties, fields and events.</returns>
    private static string GetMemberSignatureKey(IMemberDefinition member) => member is MethodDefinition method
        ? $"M:{method.Name}({string.Join(",", method.Parameters.Select(p => GetSignatureTypeName(p.ParameterType)))})"
        : $"N:{member.Name}";

    /// <summary>Returns the kind label of <paramref name="member"/> for an inherited-members table.</summary>
    /// <param name="member">The member.</param>
    /// <returns><c>Property</c>, <c>Field</c>, <c>Event</c> or <c>Method</c>.</returns>
    private static string GetMemberKindName(IMemberDefinition member) => member switch
    {
        PropertyDefinition => "Property",
        FieldDefinition => "Field",
        EventDefinition => "Event",
        _ => "Method",
    };

    /// <summary>Orders member kinds the way the type page orders its own tables (properties, methods, fields, events).</summary>
    /// <param name="kind">The kind label.</param>
    /// <returns>The sort rank.</returns>
    private static int KindRank(string kind) => kind switch
    {
        "Property" => 0,
        "Method" => 1,
        "Field" => 2,
        _ => 3,
    };

    // =========================================================================
    // Member kind / name helpers
    // =========================================================================

    /// <summary>Returns <c>true</c> when <paramref name="method"/> is a C# user-defined operator overload.</summary>
    /// <remarks>
    ///     Covers special-name <c>op_</c> methods and explicit implementations of interface operators
    ///     (generic math, such as <c>IAdditionOperators&lt;V, V, V&gt;.operator checked +</c>), which the
    ///     compiler emits without the special-name flag under a dotted metadata name. An explicit
    ///     implementation counts only when its simple name is a C# operator (see
    ///     <see cref="IsCSharpOperatorName"/>), so Visual Basic-only operator names stay methods, and
    ///     only when the interface member it implements is an operator (see
    ///     <see cref="ImplementsInterfaceOperator"/>), so an ordinary interface method that happens to
    ///     be named <c>op_Addition</c> stays a method.
    /// </remarks>
    /// <param name="method">The method to test.</param>
    /// <returns><c>true</c> for an operator overload or an explicit implementation of an interface operator.</returns>
    internal static bool IsOperator(MethodDefinition method) =>
        (method.IsSpecialName && method.Name.StartsWith("op_", StringComparison.Ordinal)) ||
        (GetExplicitInterface(method) != null &&
         IsCSharpOperatorName(GetSimpleMemberName(method)) &&
         ImplementsInterfaceOperator(method));

    /// <summary>
    ///     Returns <see langword="false"/> when the interface member that <paramref name="method"/>
    ///     explicitly implements resolves and is not an operator (a special-name method).
    /// </summary>
    /// <remarks>
    ///     The explicit implementation itself never carries the special-name flag, so its name alone
    ///     cannot tell an interface operator from an ordinary interface method named like one
    ///     (<c>int op_Addition(int, int)</c>, legal in C#). The implemented interface member can. When
    ///     its assembly cannot be loaded (for example <c>System.Runtime</c> without
    ///     <c>--reference-paths</c>), the name decides, which is right for every interface C# code
    ///     can declare an operator in. Reads only metadata, but may load the interface's assembly through
    ///     the module's assembly resolver.
    /// </remarks>
    /// <param name="method">An explicit interface implementation (it has at least one override).</param>
    /// <returns>
    ///     <see langword="true"/> when the implemented member is a special-name method or cannot be
    ///     resolved; <see langword="false"/> when it resolves to an ordinary method.
    /// </returns>
    private static bool ImplementsInterfaceOperator(MethodDefinition method) =>
        TryResolveImplementedMethod(method)?.IsSpecialName ?? true;

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="ilName"/> is the IL name of an operator C#
    ///     can declare: a conversion or a name <see cref="GetOperatorSymbol"/> maps to a symbol.
    /// </summary>
    /// <param name="ilName">The simple IL method name, for example <c>op_CheckedAddition</c>.</param>
    /// <returns><see langword="true"/> for a C# operator name.</returns>
    private static bool IsCSharpOperatorName(string ilName) =>
        IsConversionOperatorName(ilName) || GetOperatorSymbol(ilName) != ilName;

    /// <summary>
    ///     Returns the interface whose member <paramref name="member"/> explicitly implements, or
    ///     <see langword="null"/> for every other member.
    /// </summary>
    /// <remarks>
    ///     An explicit implementation has a dotted metadata name (<c>Ns.IFoo&lt;System.Int32&gt;.Bar</c>)
    ///     and a method-implementation override naming the interface member. The override alone is not
    ///     enough: an implicit implementation of a static abstract member (a public <c>op_Addition</c>)
    ///     also carries one, but keeps its plain name. Pure and thread-safe.
    /// </remarks>
    /// <param name="member">The member to inspect; accessors are read for properties and events.</param>
    /// <returns>The implemented interface (possibly a constructed generic type), or <see langword="null"/>.</returns>
    internal static TypeReference? GetExplicitInterface(IMemberDefinition member) =>
        DotNetNames.LastTopLevelDot(member.Name) <= 0 ? null : DotNetNames.ExplicitInterface(member);

    /// <summary>
    ///     Returns the member's name without the interface prefix of an explicit implementation
    ///     (<c>Bar</c> for <c>Ns.IFoo.Bar</c>); other names are returned unchanged.
    /// </summary>
    /// <param name="member">The member to name.</param>
    /// <returns>The simple member name.</returns>
    internal static string GetSimpleMemberName(IMemberDefinition member) =>
        GetExplicitInterface(member) == null ? member.Name : member.Name[(DotNetNames.LastTopLevelDot(member.Name) + 1)..];

    /// <summary>
    ///     Returns the C# display of the interface an explicit implementation implements, relative to
    ///     the declaring type's namespace (<c>IAdditionOperators&lt;Vector, Vector, Vector&gt;</c>), or
    ///     <see langword="null"/> when <paramref name="member"/> is not an explicit implementation.
    /// </summary>
    /// <remarks>
    ///     The interface reference an explicit implementation names carries no nullable annotations
    ///     (neither its metadata name nor its override does), so the annotations are read from the
    ///     declaring type's own implementation entry for that interface (see
    ///     <see cref="CreateInterfaceNullability"/>), giving <c>IEquatable&lt;Foo?&gt;</c> as declared.
    ///     Every heading, row, signature, and cref label of an explicit member uses this name.
    /// </remarks>
    /// <param name="member">The member to inspect.</param>
    /// <returns>The interface display name, or <see langword="null"/>.</returns>
    internal static string? GetExplicitInterfaceDisplayName(IMemberDefinition member)
    {
        var explicitInterface = GetExplicitInterface(member);
        return explicitInterface == null
            ? null
            : TypeNameSimplifier.Simplify(
                explicitInterface,
                member.DeclaringType.Namespace,
                CreateInterfaceNullability(member.DeclaringType, explicitInterface));
    }

    /// <summary>
    ///     Returns the C# name of a member as it is declared: <c>IFoo.Bar</c> for an explicit
    ///     implementation and the plain name otherwise.
    /// </summary>
    /// <param name="member">The member to name.</param>
    /// <returns>The declared name, without parameters.</returns>
    private static string GetDeclaredMemberName(IMemberDefinition member)
    {
        var explicitInterface = GetExplicitInterfaceDisplayName(member);
        return explicitInterface == null ? member.Name : $"{explicitInterface}.{GetSimpleMemberName(member)}";
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="method"/> is a special-name method that is neither a
    ///     constructor written in source nor an operator: a property or event accessor, or a static
    ///     constructor the compiler synthesized for static field initializers.
    /// </summary>
    /// <remarks>
    ///     A static constructor declared in source (see <see cref="IsDeclaredStaticConstructor"/>) is a
    ///     candidate member like an instance constructor, so it is listed with the constructors and
    ///     coverage-checked. It is always private, so only the <see cref="ApiVisibility.All"/> tier
    ///     shows it. The synthesized one has no source to document and is never listed.
    /// </remarks>
    /// <param name="method">The method to test.</param>
    /// <returns>
    ///     <c>true</c> for property getters/setters, event add/remove methods, and a synthesized static
    ///     constructor; otherwise <c>false</c>.
    /// </returns>
    internal static bool IsSpecialNameNonConstructor(MethodDefinition method) =>
        method.IsSpecialName && method.Name != ConstructorMethodName && !IsOperator(method) && !IsDeclaredStaticConstructor(method);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="method"/> is a static constructor
    ///     (<see cref="StaticConstructorMethodName"/>) written in source.
    /// </summary>
    /// <remarks>
    ///     The C# compiler marks a type <c>beforefieldinit</c> exactly when it declares no static
    ///     constructor, so a static constructor in a type without that flag was written in source; in a
    ///     type with it, the static constructor only runs the static field initializers and was
    ///     synthesized by the compiler.
    /// </remarks>
    /// <param name="method">The method to test.</param>
    /// <returns><see langword="true"/> for a static constructor declared in source.</returns>
    internal static bool IsDeclaredStaticConstructor(MethodDefinition method) =>
        method.Name == StaticConstructorMethodName && method.IsStatic && !method.DeclaringType.IsBeforeFieldInit;

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="member"/> is an instance or static
    ///     constructor, the members listed in a type's Constructors table.
    /// </summary>
    /// <param name="member">The member to test.</param>
    /// <returns><see langword="true"/> for a constructor.</returns>
    internal static bool IsConstructorMember(IMemberDefinition member) =>
        member is MethodDefinition { Name: ConstructorMethodName or StaticConstructorMethodName };

    /// <summary>
    ///     Returns the sort key that lists instance constructors first, then the static constructor,
    ///     then every other member.
    /// </summary>
    /// <param name="member">The member to order.</param>
    /// <returns><c>0</c> for an instance constructor, <c>1</c> for a static constructor, otherwise <c>2</c>.</returns>
    internal static int GetConstructorOrder(IMemberDefinition member) => member switch
    {
        MethodDefinition { Name: ConstructorMethodName } => 0,
        MethodDefinition { Name: StaticConstructorMethodName } => 1,
        _ => 2,
    };

    /// <summary>
    ///     Orders the members of a type (or of a C# 14 extension block) the way its page and its section
    ///     list them: instance constructors, then the static constructor (see
    ///     <see cref="GetConstructorOrder"/>), then every other member by the name it is shown with,
    ///     compared by ordinal value.
    /// </summary>
    /// <remarks>
    ///     The name compared is the member's C# name as declared, without parameters (see
    ///     <see cref="GetDeclaredMemberName"/>), which is the start of its heading and table row: an
    ///     explicit interface implementation sorts as <c>IJsonLineInfo.LineNumber</c>, where its rows show
    ///     it, not under its metadata name <c>Newtonsoft.Json.IJsonLineInfo.LineNumber</c>; every other
    ///     member's declared name is its metadata name. Members whose shown names tie (explicit
    ///     implementations of two interfaces that read alike) fall back to the metadata name, so the order
    ///     never depends on the order the assembly lists them in. Ordinal comparison keeps the order
    ///     independent of the machine's culture. Shared by every emitter path that lists, allocates pages
    ///     for, or links to a type's members, so they always agree. Reads only metadata; thread-safe.
    /// </remarks>
    /// <typeparam name="TMember">The member type.</typeparam>
    /// <param name="members">The members to order.</param>
    /// <returns>The members in listing order.</returns>
    internal static IOrderedEnumerable<TMember> OrderMembers<TMember>(IEnumerable<TMember> members)
        where TMember : IMemberDefinition =>
        members
            .OrderBy(m => GetConstructorOrder(m))
            .ThenBy(m => GetDeclaredMemberName(m), StringComparer.Ordinal)
            .ThenBy(m => m.Name, StringComparer.Ordinal);

    /// <summary>Returns <c>true</c> when <paramref name="field"/> is a compiler-generated backing field.</summary>
    /// <remarks>
    ///     Auto-property and primary-constructor-property backing fields are named with angle
    ///     brackets (e.g. <c>&lt;X&gt;k__BackingField</c>) and are caught by the name check alone.
    ///     A field-like event's compiler-generated backing field, however, is named exactly like
    ///     the event itself (no angle brackets) and is only distinguishable by carrying
    ///     <c>CompilerGeneratedAttribute</c> — checked here via <see cref="IsCompilerGenerated(ICustomAttributeProvider)"/>
    ///     — which is why both checks are needed.
    /// </remarks>
    /// <param name="field">The field to test.</param>
    /// <returns>
    ///     <c>true</c> when the field name contains angle brackets, or the field carries
    ///     <c>CompilerGeneratedAttribute</c> (e.g. a field-like event's backing field).
    /// </returns>
    internal static bool IsCompilerGeneratedField(FieldDefinition field) =>
        field.Name.Contains('<') || field.Name.Contains('>') || IsCompilerGenerated((ICustomAttributeProvider)field);

    /// <summary>Returns the display name for a member as it should appear in documentation tables.</summary>
    /// <remarks>
    ///     An explicit interface implementation is named as declared in C#, with the interface before
    ///     the member name (<c>IGenericSource&lt;int&gt;.Current</c>); an indexer keeps its metadata name
    ///     (<c>Item</c>, or the name <c>IndexerNameAttribute</c> gives it) followed by its parameter types in
    ///     brackets (<c>Item[int]</c>, <c>Item[string, int]</c>, <c>IIndexerSource.Item[int]</c>; see
    ///     <see cref="BuildIndexerParameterSuffix"/>), so the overloads of an indexer are told apart in
    ///     headings, rows, cref labels, and coverage reports as method overloads are. A C# 14 extension member
    ///     is prefixed with its receiver (<c>extension(ExtensionReceiver).Doubled</c>; see
    ///     <see cref="BuildExtensionReceiverDisplay"/>).
    /// </remarks>
    /// <param name="member">The member whose display name to compute.</param>
    /// <returns>The display name string (constructor uses the declaring type's simple name).</returns>
    internal static string GetMemberDisplayName(IMemberDefinition member)
    {
        return member switch
        {
            MethodDefinition m => BuildMethodDisplayName(m),
            PropertyDefinition p => GetExtensionDisplayPrefix(p) + GetDeclaredMemberName(p) + BuildIndexerParameterSuffix(p),
            EventDefinition => GetExtensionDisplayPrefix(member) + GetDeclaredMemberName(member),
            _ => member.Name,
        };
    }

    /// <summary>
    ///     Returns an indexer's parameter types in brackets exactly as the indexer's display name shows them
    ///     (<c>[int]</c>, <c>[string, int]</c>), or an empty string for a property without parameters.
    /// </summary>
    /// <remarks>
    ///     Each parameter goes through <see cref="FormatParameter"/> without its name or default value, with
    ///     the nullable context of the accessor the signature uses, so the bracket list spells every type
    ///     as the signature's <c>this[...]</c> does, as <see cref="BuildParameterTypeList"/> does for a
    ///     method heading. Pure and thread-safe; the result contains raw angle brackets.
    /// </remarks>
    /// <param name="property">The property to inspect.</param>
    /// <returns>The bracketed parameter type list, or <see cref="string.Empty"/>.</returns>
    private static string BuildIndexerParameterSuffix(PropertyDefinition property)
    {
        if (!property.HasParameters)
        {
            return string.Empty;
        }

        var accessor = MostPermissiveAccessor(property.GetMethod, property.SetMethod);
        var contextNamespace = GetDocumentingType(property).Namespace;
        var types = property.Parameters.Select(p =>
            FormatParameter(p, accessor, contextNamespace, includeName: false, includeDefault: false));
        return $"[{string.Join(", ", types)}]";
    }

    /// <summary>
    ///     Returns the <see cref="TypeReference"/> representing the type of a member, used to
    ///     linkify the type column in documentation tables.
    /// </summary>
    /// <remarks>
    ///     Constructors have no meaningful return type and return <see langword="null"/> so that
    ///     callers can omit the type column from constructor rows. A <c>fixed</c> size buffer returns its
    ///     declared element type (see <see cref="TryGetFixedBuffer"/>), never its compiler-generated buffer type.
    /// </remarks>
    /// <param name="member">The member whose type reference to retrieve.</param>
    /// <returns>
    ///     The type reference for properties, fields, events, and non-constructor methods;
    ///     <see langword="null"/> for constructors and unrecognized member kinds.
    /// </returns>
    internal static TypeReference? GetMemberTypeRef(IMemberDefinition member) => member switch
    {
        MethodDefinition m when IsConstructorMember(m) => null,
        MethodDefinition m => m.ReturnType,
        PropertyDefinition p => p.PropertyType,
        FieldDefinition f when TryGetFixedBuffer(f, out var elementType, out _) => elementType,
        FieldDefinition f => f.FieldType,
        EventDefinition e => e.EventType,
        _ => null,
    };

    /// <summary>
    ///     Returns the C# <c>ref </c> or <c>ref readonly </c> keyword that precedes the type of
    ///     <paramref name="member"/> (the type of <see cref="GetMemberTypeRef"/>) when the member
    ///     returns or holds a reference, or an empty string otherwise.
    /// </summary>
    /// <remarks>
    ///     The member's type reference is a by-reference type for a <c>ref</c> return or a <c>ref</c>
    ///     field, which the type name renderers unwrap to its element type, so the keyword must be
    ///     written separately or a <c>ref int</c> member reads as a plain <c>int</c>. A method's keyword
    ///     comes from its return value and a property's from its getter (a <c>ref</c> property has only
    ///     a getter), both through <see cref="GetReturnRefKeyword"/>; a field's comes from the field
    ///     itself through <see cref="GetFieldRefKeyword"/>, and a <c>fixed</c> size buffer's is <c>fixed </c>,
    ///     so its row reads <c>fixed byte</c>. Constructors, events, and properties without
    ///     a getter have none. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="member">The member whose type is being rendered.</param>
    /// <returns>The literal <c>"ref "</c> or <c>"ref readonly "</c>, or <see cref="string.Empty"/>.</returns>
    internal static string GetMemberTypeRefKeyword(IMemberDefinition member) => member switch
    {
        MethodDefinition m when !IsConstructorMember(m) => GetReturnRefKeyword(m.MethodReturnType),
        PropertyDefinition { GetMethod: { } getter } => GetReturnRefKeyword(getter.MethodReturnType),
        FieldDefinition f when TryGetFixedBuffer(f, out _, out _) => "fixed ",
        FieldDefinition f => GetFieldRefKeyword(f),
        _ => string.Empty,
    };

    /// <summary>
    ///     Returns the file-system-safe name used to form the member page path.
    ///     Constructors use the declaring type name; all others use the member name directly.
    /// </summary>
    /// <param name="member">The member whose file name to compute.</param>
    /// <param name="declaringType">The type that declares <paramref name="member"/>.</param>
    /// <returns>A string suitable for use as a file name (without extension).</returns>
    internal static string GetSanitizedMemberFileName(IMemberDefinition member, TypeDefinition declaringType)
    {
        // The approved name comes from the module's name map and is escaped exactly once there.
        // An unregistered member falls back to the predictable escaped name.
        return DotNetNames.For(declaringType.Module).TryGetMemberName(member, declaringType)
            ?? FileNameRules.Escape(DotNetNames.RawMemberName(member, declaringType), out _);
    }

    /// <summary>The file name (without extension) of a type's shared operators page.</summary>
    internal const string OperatorsPageName = "operators";

    /// <summary>
    ///     Returns the file name (without extension) of the page, and of the folder, of a type.
    /// </summary>
    /// <remarks>
    ///     The name is read from the module's approved name map (see <see cref="DotNetNames"/>), so it
    ///     is collision-free and independent of the visibility filter. A type of another assembly gets
    ///     its predictable name: the escaped name with the generic arity in braces (<c>Foo{2}</c>).
    /// </remarks>
    /// <param name="type">The type (or type reference) to name.</param>
    /// <returns>A legal, deterministic file name without extension.</returns>
    internal static string GetTypeFileName(TypeReference type)
    {
        if (type is not TypeDefinition definition)
        {
            if (type.Scope is not ModuleDefinition || type.GetElementType() is not TypeReference element ||
                !TryResolveLocal(element, out var local))
            {
                return DotNetNames.PredictableTypeName(type.Name);
            }

            definition = local!;
        }

        return DotNetNames.For(definition.Module).TryGetTypeName(definition)
            ?? DotNetNames.PredictableTypeName(definition.Name);
    }

    /// <summary>Resolves an intra-assembly type reference to its definition without throwing.</summary>
    /// <param name="reference">The reference to resolve.</param>
    /// <param name="definition">The resolved definition when successful.</param>
    /// <returns><see langword="true"/> when resolved.</returns>
    private static bool TryResolveLocal(TypeReference reference, out TypeDefinition? definition)
    {
        try
        {
            definition = reference.Resolve();
        }
        catch (AssemblyResolutionException)
        {
            definition = null;
        }

        return definition != null;
    }

    // =========================================================================
    // XML doc identifiers
    // =========================================================================

    /// <summary>Builds the XML doc member identifier for a type (e.g. <c>T:Namespace.TypeName</c>).</summary>
    /// <param name="type">The type definition.</param>
    /// <returns>The XML doc member identifier string.</returns>
    internal static string BuildTypeId(TypeDefinition type) =>
        $"T:{type.FullName.Replace('/', '.')}";

    /// <summary>
    ///     Converts a Mono.Cecil fully-qualified type name to the XML doc member ID encoding.
    /// </summary>
    /// <remarks>
    ///     Cecil encodes generic instantiations as <c>TypeName`N&lt;Arg1,Arg2&gt;</c>.
    ///     XML doc IDs require <c>TypeName{Arg1,Arg2}</c> — the arity backtick suffix is
    ///     removed and angle brackets are replaced with curly braces. Nested-type separators
    ///     (<c>/</c>) are also normalized to <c>.</c>.
    ///     Cecil also encodes byref parameters (<c>ref</c>/<c>out</c>/<c>in</c>) with a
    ///     trailing <c>&amp;</c>, whereas XML doc IDs use a trailing <c>@</c>. Since byref
    ///     only ever appears as the outermost modifier, this substitution is applied last.
    /// </remarks>
    /// <param name="cecilFullName">The <see cref="Mono.Cecil.TypeReference.FullName"/> value to convert.</param>
    /// <returns>The XML doc parameter type encoding.</returns>
    internal static string ToXmlDocTypeName(string cecilFullName)
    {
        // Preserved as a pure-string overload for callers (and tests) that only have a
        // FullName available. Prefer ToXmlDocTypeName(TypeReference) when the Cecil object
        // is available: it correctly resolves generic parameters to their positional XML
        // doc notation (`0, ``0), which cannot be recovered from FullName alone (it is just
        // the source parameter name, e.g. "T").
        var isByRef = cecilFullName.EndsWith('&');
        var name = isByRef ? cecilFullName[..^1] : cecilFullName;

        var sb = new StringBuilder(name.Length);
        var pos = 0;
        while (pos < name.Length)
        {
            var c = name[pos];
            switch (c)
            {
                case '/':
                    sb.Append('.');
                    pos++;
                    break;
                case '`':
                    // Skip the backtick and any following arity digits — not part of the XML doc type name
                    pos++;
                    while (pos < name.Length && char.IsDigit(name[pos]))
                    {
                        pos++;
                    }

                    break;
                case '<':
                    sb.Append('{');
                    pos++;
                    break;
                case '>':
                    sb.Append('}');
                    pos++;
                    break;
                default:
                    sb.Append(c);
                    pos++;
                    break;
            }
        }

        if (isByRef)
        {
            sb.Append('@');
        }

        return sb.ToString();
    }

    /// <summary>
    ///     Converts a Mono.Cecil <see cref="TypeReference"/> to the XML doc member ID encoding.
    /// </summary>
    /// <remarks>
    ///     Unlike the <see cref="ToXmlDocTypeName(string)"/> string overload, this overload
    ///     operates on the live Cecil object graph so it can correctly resolve generic
    ///     parameters (e.g. a method's own <c>T</c> parameter, or <c>T</c> nested inside a
    ///     generic instantiation such as <c>List&lt;T&gt;</c>) to their XML doc positional
    ///     notation — <c>`N</c> for a type's own generic parameter at position <c>N</c>, and
    ///     <c>``N</c> for a generic method's own parameter at position <c>N</c>. A generic
    ///     parameter's <see cref="TypeReference.FullName"/> is just its source name (e.g. "T"),
    ///     which carries no positional information, so this cannot be done from a string alone.
    ///     A generic instantiation is written with each declaring-type segment's own arguments
    ///     after its own name (<c>Ns.Outer{`0}.Inner{`1}</c>), as the compiler writes it, rather
    ///     than Cecil's flattened list on the innermost type (see
    ///     <see cref="BuildGenericInstanceXmlDocName"/>). A function pointer type is written as
    ///     nothing, exactly as the C# compiler writes it into the XML documentation file (Roslyn's
    ///     <c>=FUNC:</c> form is an IDE API format, never used there); the array, by-reference, and
    ///     pointer decorations around it are kept (<c>[]</c>, <c>@</c>, <c>*</c>).
    /// </remarks>
    /// <param name="typeRef">The Cecil type reference to convert.</param>
    /// <returns>The XML doc parameter type encoding.</returns>
    internal static string ToXmlDocTypeName(TypeReference typeRef)
    {
        switch (typeRef)
        {
            // Custom modifiers (modreq/modopt): the C# compiler does not encode them in XML doc
            // member IDs — an `in` parameter of a virtual method is emitted as
            // `T& modreq(InAttribute)` but documented as `T@` — so they are dropped here and
            // only the modified type contributes to the ID
            case IModifierType modifierType:
                return ToXmlDocTypeName(modifierType.ElementType);

            // Byref (ref/out/in parameters): recurse on the element type, then append the
            // trailing XML doc byref marker (only ever the outermost modifier)
            case ByReferenceType byReferenceType:
                return $"{ToXmlDocTypeName(byReferenceType.ElementType)}@";

            // Generic parameter: XML doc IDs identify these positionally rather than by name,
            // since the source name is not necessarily unique/stable across assemblies
            case GenericParameter genericParameter:
                var prefix = genericParameter.DeclaringMethod != null ? "``" : "`";
                return $"{prefix}{genericParameter.Position}";

            // Generic instantiation (e.g. List<T>, IReadOnlyDictionary<TKey, TValue>, or a
            // constructed nested type such as Outer<T>.Inner<U>): each type argument is converted
            // recursively so a generic parameter nested inside one is also resolved positionally,
            // and the arguments are attached to the declaring-type segments that own them
            case GenericInstanceType genericInstanceType:
                return BuildGenericInstanceXmlDocName(genericInstanceType);

            // Array: recurse into the element type so a generic parameter used as an array
            // element (e.g. T[] in a method of a generic type, or an array nested inside a
            // generic instantiation such as List<T[]>) is also resolved positionally. XML doc
            // IDs encode a single-dimension array as a bare "[]" suffix, and a multi-dimensional
            // array as "[0:,0:,...]" — one "0:" per dimension.
            case ArrayType arrayType:
                var dimensions = arrayType.Rank == 1
                    ? string.Empty
                    : string.Join(",", Enumerable.Repeat("0:", arrayType.Rank));
                return $"{ToXmlDocTypeName(arrayType.ElementType)}[{dimensions}]";

            // Pointer: recurse into the pointed-at type so a pointer to a generic parameter is
            // written positionally (`0*), as the compiler writes it, rather than by name (T*)
            case PointerType pointerType:
                return $"{ToXmlDocTypeName(pointerType.ElementType)}*";

            // Function pointer: the C# compiler writes nothing at all for a function pointer type
            // (M:T.M(,,), and M:T.Store([],@,*) for an array, by-reference, and pointer of one); the
            // "=FUNC:" form belongs to Roslyn's IDE API and never appears in a documentation file.
            // Overloads that differ only in their function pointer types therefore share one ID
            case FunctionPointerType:
                return string.Empty;

            default:
                return ToXmlDocTypeName(typeRef.FullName);
        }
    }

    /// <summary>
    ///     Converts a Mono.Cecil generic instantiation to the XML doc member ID encoding, attaching
    ///     each type argument to the declaring-type segment that owns it.
    /// </summary>
    /// <remarks>
    ///     Cecil lists every type argument of a constructed nested type in one flattened list on
    ///     the innermost type (<c>Outer`1/Inner`1&lt;A,B&gt;</c>), but the compiler writes each
    ///     type's own arguments after its own name (<c>Ns.Outer{A}.Inner{B}</c>, and
    ///     <c>Ns.Outer{A}.Plain</c> for a non-generic type nested in a generic one); a member ID
    ///     built from the flattened form would never match the documentation file. The arguments
    ///     are therefore handed out outermost type first, each segment taking as many as the
    ///     <c>`N</c> arity of its own name, and segments of arity zero get no braces. A
    ///     non-nested instantiation (<c>List`1&lt;T&gt;</c>) has one segment and yields
    ///     <c>System.Collections.Generic.List{T}</c>. When the segment arities do not add up to the
    ///     argument count (metadata the compiler would not produce), the flattened form is returned
    ///     instead so the conversion never fails. The split is
    ///     <see cref="TypeNameSimplifier.SplitNestedGenericArguments"/>, shared with the display and
    ///     link text so all three agree. Stateless and thread-safe.
    /// </remarks>
    /// <param name="genericInstanceType">The generic instantiation to convert; must not be <see langword="null"/>.</param>
    /// <returns>The XML doc type encoding, for example <c>Ns.Outer{`0}.Inner{`1}</c>.</returns>
    private static string BuildGenericInstanceXmlDocName(GenericInstanceType genericInstanceType)
    {
        var arguments = genericInstanceType.GenericArguments.Select(ToXmlDocTypeName).ToList();
        var segments = TypeNameSimplifier.SplitNestedGenericArguments(genericInstanceType);
        if (segments == null)
        {
            // Unexpected metadata: keep the flattened form rather than misattribute arguments
            return $"{ToXmlDocTypeName(genericInstanceType.ElementType.FullName)}{{{string.Join(",", arguments)}}}";
        }

        // Write the namespace once, then every segment with the arguments it owns
        var outermostNamespace = segments[0].Segment.Namespace;
        var prefix = string.IsNullOrEmpty(outermostNamespace) ? string.Empty : outermostNamespace + ".";
        return prefix + string.Join(".", segments.Select(s =>
            TypeNameSimplifier.FormatSegment(StripArity(s.Segment.Name), arguments.GetRange(s.Start, s.Count), "{", ",", "}")));
    }

    /// <summary>Builds the XML doc member identifier for an arbitrary member.</summary>
    /// <remarks>
    ///     The member name part of a method, property, or event goes through
    ///     <see cref="EscapeMetadataMemberName"/>, so an explicit interface implementation gets the
    ///     compiler's ID (<c>M:Ns.C.Ns#IFoo#Bar</c>); an ordinary name is unchanged.
    /// </remarks>
    /// <param name="member">The member definition.</param>
    /// <returns>The XML doc member identifier string.</returns>
    internal static string BuildMemberId(IMemberDefinition member) => member switch
    {
        MethodDefinition m => BuildMethodId(m),
        PropertyDefinition p => BuildPropertyId(p),
        FieldDefinition f => $"F:{f.DeclaringType.FullName.Replace('/', '.')}.{f.Name}",
        EventDefinition e => $"E:{e.DeclaringType.FullName.Replace('/', '.')}.{EscapeMetadataMemberName(e.Name)}",
        _ => string.Empty,
    };

    /// <summary>
    ///     Escapes a member's metadata name the way the C# compiler does in XML documentation IDs.
    /// </summary>
    /// <remarks>
    ///     An explicit interface implementation's metadata name is the interface's display name
    ///     followed by the member name (<c>Ns.IG&lt;System.Int32,System.String&gt;.M</c>). The compiler
    ///     writes it into the ID with any <c>alias::</c> qualifier dropped and <c>.</c>, <c>&lt;</c>,
    ///     and <c>&gt;</c> replaced by <c>#</c>, <c>{</c>, and <c>}</c>
    ///     (<c>Ns#IG{System#Int32,System#String}#M</c>); everything else (commas, <c>?</c>, array ranks,
    ///     <c>nint</c>, type-parameter names) is kept as the compiler wrote it. The ID is therefore built
    ///     from the metadata name, never rebuilt from the implemented interface, whose reference would
    ///     read differently (<c>System.IntPtr</c> for <c>nint</c>, positional <c>`0</c> for <c>T</c>).
    ///     A name without those characters, which covers every member that is not an explicit
    ///     implementation, is returned unchanged. Stateless and thread-safe.
    /// </remarks>
    /// <param name="metadataName">The member's metadata name.</param>
    /// <returns>The escaped name for the member ID.</returns>
    internal static string EscapeMetadataMemberName(string metadataName)
    {
        // Drop everything up to the first "::", as the compiler does: only a leading alias
        // qualifier (global::, extern alias) can contain it
        var aliasEnd = metadataName.IndexOf("::", StringComparison.Ordinal);
        var name = aliasEnd >= 0 ? metadataName[(aliasEnd + 2)..] : metadataName;
        return name.Replace('.', '#').Replace('<', '{').Replace('>', '}');
    }

    /// <summary>
    ///     Builds the XML doc member identifier for a property, including an indexer's
    ///     parameter type list when present (e.g. <c>P:Namespace.Type.Item(System.Int32)</c>).
    /// </summary>
    /// <param name="property">The property definition.</param>
    /// <returns>The XML doc member identifier string.</returns>
    private static string BuildPropertyId(PropertyDefinition property)
    {
        var typeName = property.DeclaringType.FullName.Replace('/', '.');
        var propertyName = EscapeMetadataMemberName(property.Name);

        if (!property.HasParameters)
        {
            return $"P:{typeName}.{propertyName}";
        }

        var paramList = string.Join(",", property.Parameters.Select(p => ToXmlDocTypeName(p.ParameterType)));
        return $"P:{typeName}.{propertyName}({paramList})";
    }

    /// <summary>
    ///     Returns the XML doc member name the compiler writes for a constructor's metadata name:
    ///     <c>#ctor</c> for an instance constructor (<see cref="ConstructorMethodName"/>) and
    ///     <c>#cctor</c> for a static constructor (<see cref="StaticConstructorMethodName"/>).
    /// </summary>
    /// <remarks>
    ///     The single mapping shared by every method doc-ID builder (<see cref="BuildMethodId"/> and
    ///     <see cref="DotNetGenerator.BuildMethodIdFromReference"/>), so each names a constructor
    ///     exactly as the compiler does (<c>M:Ns.T.#ctor</c>, <c>M:Ns.T.#cctor</c>). Pure and
    ///     thread-safe.
    /// </remarks>
    /// <param name="metadataName">The method's metadata name.</param>
    /// <returns>
    ///     The constructor's XML doc member name, or <see langword="null"/> when
    ///     <paramref name="metadataName"/> does not name a constructor.
    /// </returns>
    internal static string? GetXmlDocConstructorName(string metadataName) => metadataName switch
    {
        ConstructorMethodName => "#ctor",
        StaticConstructorMethodName => "#cctor",
        _ => null,
    };

    /// <summary>Builds the XML doc member identifier for a method, including parameter type list when present.</summary>
    /// <remarks>
    ///     A conversion operator (<c>op_Implicit</c>, <c>op_Explicit</c>, or the checked
    ///     <c>op_CheckedExplicit</c>; see <see cref="IsConversionOperatorName"/>) also carries a
    ///     <c>~TargetType</c> suffix, as the compiler writes it, so its documentation is found. The
    ///     check uses the full metadata name, so an explicit implementation of an interface conversion
    ///     (<c>Ns.IConv&lt;Ns.C&gt;.op_Implicit</c>) gets no suffix — exactly as the compiler writes its ID.
    ///     An instance constructor is named <c>#ctor</c> and a static constructor <c>#cctor</c>, as the
    ///     compiler writes them (see <see cref="GetXmlDocConstructorName"/>); any other method name is
    ///     escaped by <see cref="EscapeMetadataMemberName"/> for explicit
    ///     implementations. A function pointer parameter or conversion target is written as nothing
    ///     (<c>M:T.Invoke(,,)</c>, <c>M:T.op_Explicit(T)~</c>), as the compiler writes it (see
    ///     <see cref="ToXmlDocTypeName(TypeReference)"/>).
    /// </remarks>
    /// <param name="method">The method definition.</param>
    /// <returns>The XML doc member identifier string.</returns>
    internal static string BuildMethodId(MethodDefinition method)
    {
        var typeName = method.DeclaringType.FullName.Replace('/', '.');

        // XML doc format uses #ctor and #cctor for the instance and static constructors; IL
        // metadata uses .ctor and .cctor. Every other name is escaped for explicit implementations
        var methodName = GetXmlDocConstructorName(method.Name) ?? EscapeMetadataMemberName(method.Name);

        // XML doc IDs encode a generic method's own type-parameter count as a double-backtick
        // arity suffix on the method name (e.g. M:Type.Method``1(...)) — distinct from the
        // single-backtick arity on a generic *type* name. Without this, a generic method's ID
        // collides with (or is indistinguishable from) a non-generic overload of the same name.
        var genericArity = method.HasGenericParameters ? $"``{method.GenericParameters.Count}" : string.Empty;

        // XML doc format includes parenthesized parameter list only when parameters exist
        if (!method.HasParameters)
        {
            return $"M:{typeName}.{methodName}{genericArity}";
        }

        // Normalize nested-type separators: Cecil uses '/' in FullName (e.g. Outer/Inner)
        // but XML doc IDs always use '.' (e.g. Outer.Inner). Generic instantiations use
        // angle brackets in Cecil (e.g. IEnumerable`1<T>) but curly braces in XML doc IDs
        // (e.g. IEnumerable{T}) — ToXmlDocTypeName handles both transformations. The
        // TypeReference overload is used (rather than the FullName string) so that a
        // parameter referencing the method's own generic parameter (e.g. T in a param of
        // T Identity(T value)) resolves to its XML doc positional notation (``0).
        var paramList = string.Join(",", method.Parameters.Select(p => ToXmlDocTypeName(p.ParameterType)));

        // Conversion operators (including the checked explicit conversion) carry a ~ReturnType
        // suffix in the XML doc member ID (e.g. M:Type.op_Implicit(SourceType)~TargetType) that
        // distinguishes overloads with the same source type but different target types
        if (IsConversionOperatorName(method.Name))
        {
            // Normalize nested-type separators: Cecil uses '/' in FullName (e.g. OuterClass/Inner)
            // but XML doc IDs always use '.' (e.g. OuterClass.Inner)
            return $"M:{typeName}.{methodName}{genericArity}({paramList})~{ToXmlDocTypeName(method.ReturnType)}";
        }

        return $"M:{typeName}.{methodName}{genericArity}({paramList})";
    }

    // =========================================================================
    // Signature builders
    // =========================================================================

    /// <summary>Returns <see langword="true"/> when <paramref name="type"/> is a delegate type.</summary>
    /// <remarks>
    ///     The C# compiler compiles every <c>delegate</c> declaration into a sealed class that
    ///     inherits <c>System.MulticastDelegate</c>. Testing the base type name is therefore the
    ///     reliable way to detect delegates from compiled metadata.
    /// </remarks>
    /// <param name="type">The type to test.</param>
    /// <returns>
    ///     <see langword="true"/> when <paramref name="type"/> derives directly from
    ///     <c>System.MulticastDelegate</c>.
    /// </returns>
    internal static bool IsDelegate(TypeDefinition type) =>
        type.BaseType?.FullName == "System.MulticastDelegate";

    /// <summary>
    ///     Builds the source-level <c>public delegate</c> signature for a delegate type,
    ///     derived from the compiler-injected <c>Invoke</c> method's return type and parameters.
    /// </summary>
    /// <remarks>
    ///     The C# compiler injects three methods into every delegate type: <c>Invoke</c>,
    ///     <c>BeginInvoke</c>, and <c>EndInvoke</c>. <c>Invoke</c> carries the exact signature
    ///     the developer wrote in source, so it is used here to reconstruct the canonical
    ///     <c>public delegate ReturnType Name(params)</c> form. The attributes of the caller's contract on
    ///     <c>Invoke</c>'s return value precede it on <c>[return: ...]</c> lines and those of its parameters are
    ///     written inline (see <see cref="DotNetSignatureAttributes"/>).
    /// </remarks>
    /// <param name="type">The delegate type (must satisfy <see cref="IsDelegate"/>).</param>
    /// <param name="contextNamespace">Used to simplify type names in the signature.</param>
    /// <returns>A string of the form <c>public delegate void ServiceEvent(DateTime timestamp, ...)</c>.</returns>
    internal static string BuildDelegateSignature(TypeDefinition type, string contextNamespace)
    {
        var invoke = GetDelegateInvoke(type);
        if (invoke == null)
        {
            // Malformed delegate — fall back to a void declaration without parameters
            return $"public delegate void {StripArity(type.Name)}()";
        }

        var returnType = TypeNameSimplifier.Simplify(
            invoke.ReturnType,
            contextNamespace,
            CreateNullability(invoke.MethodReturnType.CustomAttributes, invoke));
        var name = BuildTypeDeclarationName(type);

        var parameters = string.Join(", ", invoke.Parameters.Select(p =>
            FormatParameter(p, invoke, contextNamespace, includeName: true, includeDefault: false, includeAttributes: true)));

        // The return-value attributes of a delegate are those of its Invoke method, as in source
        var returnAttributes = DotNetSignatureAttributes.BuildReturnAttributeLines(invoke.MethodReturnType, contextNamespace);
        var constraints = BuildGenericConstraints(GetOwnGenericParameters(type), contextNamespace);
        return $"{returnAttributes}public delegate {GetReturnRefKeyword(invoke.MethodReturnType)}{returnType} {name}({parameters}){constraints}";
    }

    /// <summary>Determines whether a type was declared with the C# <c>record</c> or <c>record struct</c> keyword.</summary>
    /// <remarks>
    ///     Record classes always carry a compiler-synthesized <c>&lt;Clone&gt;$</c> method. Record structs
    ///     have no clone method but synthesize a <c>PrintMembers(StringBuilder)</c> method instead.
    /// </remarks>
    /// <param name="type">The type definition to test.</param>
    /// <returns><see langword="true"/> when the type is a record; otherwise <see langword="false"/>.</returns>
    internal static bool IsRecordType(TypeDefinition type) =>
        !type.IsInterface && !type.IsEnum &&
        (type.IsValueType
            ? type.Methods.Any(m => m.Name == "PrintMembers" && m.Parameters.Count == 1 &&
                                    m.Parameters[0].ParameterType.FullName == "System.Text.StringBuilder")
            : type.Methods.Any(m => m.Name == "<Clone>$"));

    /// <summary>Determines whether a type carries a custom attribute with the given simple name.</summary>
    /// <param name="type">The type definition to inspect.</param>
    /// <param name="attributeName">The attribute type name, without namespace.</param>
    /// <returns><see langword="true"/> when the attribute is present.</returns>
    private static bool HasAttributeNamed(TypeDefinition type, string attributeName) =>
        type.CustomAttributes.Any(a => a.AttributeType.Name == attributeName);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="method"/> is the positional (primary)
    ///     constructor of a record: a parameterized instance constructor of a record that itself
    ///     declares a compiler-generated <c>Deconstruct</c> matching the constructor's parameters.
    /// </summary>
    /// <remarks>
    ///     For every positional record (record class or record struct, derived or not) the compiler
    ///     synthesizes an instance <c>Deconstruct</c> carrying <c>CompilerGeneratedAttribute</c>, with
    ///     one <c>out</c> parameter per positional parameter, in order, with the same name and type.
    ///     That method is the signal: the constructor qualifies only when the record declares (not
    ///     inherits) such a <c>Deconstruct</c> whose parameters match the constructor's by name and
    ///     type. A hand-written constructor of a non-positional record derived from a positional one
    ///     (<c>record Derived : Base { public Derived(int X) : base(X) { } }</c>) does not qualify, even
    ///     though its parameter names match inherited properties, because <c>Derived</c> declares no
    ///     <c>Deconstruct</c> of its own; neither does a hand-written <c>Deconstruct</c>, which carries
    ///     no <c>CompilerGeneratedAttribute</c>, nor the synthesized copy constructor. A positional
    ///     record whose author declares the <c>Deconstruct</c> the compiler would synthesize gets none
    ///     synthesized, so its primary constructor is not recognized and keeps its copied summary.
    ///     Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="method">The method to test.</param>
    /// <returns><see langword="true"/> for a record primary constructor.</returns>
    internal static bool IsRecordPrimaryConstructor(MethodDefinition method)
    {
        var type = method.DeclaringType;
        if (method.Name != ConstructorMethodName || method.IsStatic || !method.HasParameters || !IsRecordType(type))
        {
            return false;
        }

        return type.Methods.Any(deconstruct => IsPositionalDeconstructOf(deconstruct, method));
    }

    /// <summary>
    ///     Determines whether <paramref name="deconstruct"/> is the compiler-synthesized positional
    ///     <c>Deconstruct</c> of a record whose positional parameters are those of
    ///     <paramref name="constructor"/>.
    /// </summary>
    /// <param name="deconstruct">The candidate method, declared by the record itself.</param>
    /// <param name="constructor">The constructor whose parameters must match, in order.</param>
    /// <returns>
    ///     <see langword="true"/> when the candidate is a compiler-generated instance <c>Deconstruct</c> whose
    ///     parameters are all <c>out</c> and match the constructor's parameters in count, order, name, and type.
    /// </returns>
    private static bool IsPositionalDeconstructOf(MethodDefinition deconstruct, MethodDefinition constructor) =>
        deconstruct.Name == "Deconstruct" &&
        !deconstruct.IsStatic &&
        IsCompilerGenerated(deconstruct) &&
        deconstruct.Parameters.Count == constructor.Parameters.Count &&
        deconstruct.Parameters.Zip(constructor.Parameters).All(pair =>
            pair.First.IsOut &&
            pair.First.ParameterType is ByReferenceType byRef &&
            pair.First.Name == pair.Second.Name &&
            byRef.ElementType.FullName == StripByReference(pair.Second.ParameterType).FullName);

    /// <summary>
    ///     Returns the element type of a by-reference type (an <c>in</c> positional parameter), or the
    ///     type itself otherwise.
    /// </summary>
    /// <param name="type">The parameter type.</param>
    /// <returns>The type without its by-reference wrapper.</returns>
    private static TypeReference StripByReference(TypeReference type) =>
        type is ByReferenceType byRef ? byRef.ElementType : type;

    /// <summary>The record members the C# compiler synthesizes that the documentation lists.</summary>
    private enum ListedRecordMember
    {
        /// <summary>Not a listed synthesized record member.</summary>
        None,

        /// <summary>The <c>Deconstruct</c> method of a positional record.</summary>
        Deconstruct,

        /// <summary>The strongly typed <c>Equals(T)</c> of the record itself.</summary>
        EqualsSelf,

        /// <summary>The equality operator <c>==</c>.</summary>
        Equality,

        /// <summary>The inequality operator <c>!=</c>.</summary>
        Inequality,
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="member"/> is public API the C# compiler
    ///     synthesizes for a record and C# code calls directly: <c>Deconstruct</c> of a positional record,
    ///     <c>Equals(T)</c> where <c>T</c> is the record itself, and the <c>==</c> and <c>!=</c> operators.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every member the compiler synthesizes for a record carries <c>CompilerGeneratedAttribute</c>,
    ///         which otherwise hides a member from the documentation. These four are listed because callers
    ///         use them by name (<c>var (x, y) = point;</c>, <c>a == b</c>, <c>a.Equals(b)</c>). The other
    ///         synthesized members stay hidden by rule: <c>&lt;Clone&gt;$</c> (an unspeakable name C# code
    ///         cannot call), the copy constructor (used only by <c>with</c> expressions), <c>EqualityContract</c>
    ///         and <c>PrintMembers</c> (protected hooks of the record pattern that C# code never calls), the
    ///         <c>ToString</c>, <c>GetHashCode</c>, and <c>Equals(object)</c> overrides (the same contract as
    ///         the <see cref="object"/> members they override), and a derived record's <c>Equals(Base)</c>
    ///         override (sealed, and the same contract as the base record's <c>Equals</c>).
    ///     </para>
    ///     <para>
    ///         A user-declared member is not compiler-generated and is listed like any other member, so this
    ///         predicate never needs to recognize one. The members stay <c>CompilerGeneratedAttribute</c>
    ///         members for <c>--enforce-docs</c>, which never reports them, because C# offers no place to
    ///         document them; <see cref="GetMemberSummary"/> describes them, and
    ///         <see cref="GetParameterDescription"/> their parameters, with a standard sentence. Reads
    ///         only metadata; thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="member">The member to test.</param>
    /// <returns><see langword="true"/> for a listed synthesized record member.</returns>
    internal static bool IsListedRecordSynthesizedMember(IMemberDefinition member) =>
        member is MethodDefinition method && GetListedRecordMember(method) != ListedRecordMember.None;

    /// <summary>
    ///     Classifies <paramref name="method"/> as one of the synthesized record members the documentation
    ///     lists (see <see cref="IsListedRecordSynthesizedMember"/>).
    /// </summary>
    /// <param name="method">The method to classify.</param>
    /// <returns>The listed member kind, or <see cref="ListedRecordMember.None"/>.</returns>
    private static ListedRecordMember GetListedRecordMember(MethodDefinition method)
    {
        // Only compiler-generated members of a record qualify; a user-declared member is listed anyway
        if (!IsCompilerGenerated(method) || !IsRecordType(method.DeclaringType))
        {
            return ListedRecordMember.None;
        }

        return method.Name switch
        {
            "Deconstruct" when !method.IsStatic => ListedRecordMember.Deconstruct,
            "Equals" when !method.IsStatic && IsSelfTypedParameter(method) => ListedRecordMember.EqualsSelf,
            "op_Equality" when method.IsStatic => ListedRecordMember.Equality,
            "op_Inequality" when method.IsStatic => ListedRecordMember.Inequality,
            _ => ListedRecordMember.None,
        };
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="method"/> has exactly one parameter whose type
    ///     is the declaring type itself, telling a record's <c>Equals(T)</c> from its <c>Equals(object)</c>
    ///     and from a derived record's <c>Equals(Base)</c> override.
    /// </summary>
    /// <param name="method">The method to test.</param>
    /// <returns><see langword="true"/> for a single parameter of the declaring type.</returns>
    private static bool IsSelfTypedParameter(MethodDefinition method) =>
        method.Parameters.Count == 1 &&
        method.Parameters[0].ParameterType.GetElementType().FullName == method.DeclaringType.FullName;

    /// <summary>
    ///     Builds the standard one-sentence description of a listed synthesized record member (see
    ///     <see cref="IsListedRecordSynthesizedMember"/>), or returns <see langword="null"/> for every other
    ///     method.
    /// </summary>
    /// <remarks>
    ///     C# offers no place to attach a <c>&lt;summary&gt;</c> to a member the compiler synthesizes, so
    ///     without a standard sentence it would always show the no-description placeholder. The keyword
    ///     follows the declared kind: <c>record</c> or <c>record struct</c>. The type name comes from
    ///     <see cref="BuildTypeDisplayName"/> inside a code span, so its angle brackets need no escaping.
    /// </remarks>
    /// <param name="method">The method to describe.</param>
    /// <returns>The description, or <see langword="null"/>.</returns>
    private static string? BuildRecordMemberSummary(MethodDefinition method)
    {
        var type = method.DeclaringType;
        var keyword = type.IsValueType ? "record struct" : "record";
        var name = $"`{BuildTypeDisplayName(type)}`";
        return GetListedRecordMember(method) switch
        {
            ListedRecordMember.Deconstruct => $"Deconstructs the {name} {keyword} into its positional parameters.",
            ListedRecordMember.EqualsSelf => $"Returns whether this {name} {keyword} and `other` have equal values.",
            ListedRecordMember.Equality => $"Returns whether two {name} {keyword}s have equal values.",
            ListedRecordMember.Inequality => $"Returns whether two {name} {keyword}s have different values.",
            _ => null,
        };
    }

    /// <summary>
    ///     Returns the description to show in the Parameters table for <paramref name="parameter"/> of
    ///     <paramref name="member"/>: the member's own <c>&lt;param&gt;</c> text, else the standard sentence
    ///     of a listed synthesized record member's parameter, else the no-description placeholder.
    /// </summary>
    /// <remarks>
    ///     Both Parameters table renderings (gradual-disclosure and single-file) call this one helper so they
    ///     can never disagree. A documented <c>&lt;param&gt;</c> always wins; only a user-declared member can
    ///     carry one, and a user-declared member is never a synthesized member. The standard sentence (see
    ///     <see cref="BuildRecordParameterDescription"/>) exists because C# offers no place to document the
    ///     parameters of a member the compiler synthesizes. Pure apart from resolving base types; thread-safe.
    /// </remarks>
    /// <param name="member">The method or indexer that declares <paramref name="parameter"/>.</param>
    /// <param name="parameter">The parameter to describe.</param>
    /// <param name="paramDocs">The <c>&lt;param&gt;</c> entries of <paramref name="member"/>, possibly empty.</param>
    /// <returns>The description; never <see langword="null"/>.</returns>
    internal static string GetParameterDescription(
        IMemberDefinition member,
        ParameterDefinition parameter,
        IReadOnlyList<(string Name, string? Description)> paramDocs) =>
        paramDocs.FirstOrDefault(pd => pd.Name == parameter.Name).Description
        ?? (member is MethodDefinition method ? BuildRecordParameterDescription(method, parameter) : null)
        ?? NoDescriptionPlaceholder;

    /// <summary>
    ///     Builds the standard one-sentence description of a parameter of a listed synthesized record member
    ///     (see <see cref="IsListedRecordSynthesizedMember"/>), or returns <see langword="null"/> for a
    ///     parameter of any other method.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Each <c>out</c> parameter of the synthesized <c>Deconstruct</c> is named after its positional
    ///         parameter, which is also the name of the member that backs it, so the sentence reads "When this
    ///         method returns, contains the value of the <c>X</c> property." (<c>field</c> when the record or a
    ///         base type declares a field of that name; see <see cref="IsFieldBacked"/>). <c>Equals(T)</c>'s
    ///         parameter is "The <c>Point</c> record to compare with this record." and the operators' parameters
    ///         are "The first/second <c>Point</c> record to compare." (<c>record struct</c> for a record struct).
    ///     </para>
    ///     <para>
    ///         The record's primary-constructor <c>&lt;param&gt;</c> text is deliberately not reused for a
    ///         <c>Deconstruct</c> parameter: it describes a constructor input rather than an output, and the
    ///         standard sentence keeps the result independent of whether the record documents its parameters.
    ///     </para>
    /// </remarks>
    /// <param name="method">The method that declares <paramref name="parameter"/>.</param>
    /// <param name="parameter">The parameter to describe.</param>
    /// <returns>The description, or <see langword="null"/>.</returns>
    private static string? BuildRecordParameterDescription(MethodDefinition method, ParameterDefinition parameter)
    {
        var type = method.DeclaringType;
        var keyword = type.IsValueType ? "record struct" : "record";
        var name = $"`{BuildTypeDisplayName(type)}`";
        return GetListedRecordMember(method) switch
        {
            ListedRecordMember.Deconstruct =>
                $"When this method returns, contains the value of the `{parameter.Name}` {(IsFieldBacked(type, parameter.Name) ? "field" : "property")}.",
            ListedRecordMember.EqualsSelf => $"The {name} {keyword} to compare with this {keyword}.",
            ListedRecordMember.Equality or ListedRecordMember.Inequality =>
                $"The {(parameter.Index == 0 ? "first" : "second")} {name} {keyword} to compare.",
            _ => null,
        };
    }

    /// <summary>
    ///     Returns <see langword="true"/> when the member named <paramref name="name"/> that backs a positional
    ///     record parameter is a field: the nearest type of the inheritance chain, starting at
    ///     <paramref name="type"/>, that declares a property or field of that name declares a field.
    /// </summary>
    /// <remarks>
    ///     A positional parameter is normally backed by a property (synthesized, user-declared, or inherited
    ///     from a base record), but C# also accepts a user-declared field of the same name. A property's
    ///     compiler-generated backing field has an unspeakable name, so it never matches. A base type that
    ///     cannot be resolved ends the search with <see langword="false"/>, so the wording falls back to
    ///     <c>property</c>.
    /// </remarks>
    /// <param name="type">The type to search first, or <see langword="null"/> to end the search.</param>
    /// <param name="name">The positional parameter name.</param>
    /// <returns><see langword="true"/> when a field backs the parameter.</returns>
    private static bool IsFieldBacked(TypeDefinition? type, string name) =>
        type != null &&
        !type.Properties.Any(p => p.Name == name) &&
        (type.Fields.Any(f => f.Name == name) || IsFieldBacked(type.BaseType is { } baseRef ? TryResolve(baseRef) : null, name));

    /// <summary>
    ///     Returns the summary to show for <paramref name="member"/>, replacing the type summary
    ///     that the C# compiler copies onto a record's primary constructor with a constructor-specific
    ///     sentence, describing an undocumented compiler-generated parameterless constructor with a
    ///     standard sentence, and otherwise delegating to <see cref="XmlDocReader"/> (including the
    ///     unresolved-<c>&lt;inheritdoc /&gt;</c> placeholder).
    /// </summary>
    /// <remarks>
    ///     C# offers no place to attach a <c>&lt;summary&gt;</c> to the parameterless constructor the
    ///     compiler adds to a class or record that declares none, so without help it would always show
    ///     the no-description placeholder. When the member has no summary of its own and
    ///     <see cref="IsImplicitDefaultConstructor"/> identifies it from the debug symbols, the result is
    ///     "Initializes a new instance of the <c>Type</c> class with default values." (<c>record</c>
    ///     for a record). That predicate is the same one that exempts the constructor from
    ///     <c>--enforce-docs</c>, so the two can never disagree; without symbols it returns
    ///     <see langword="false"/>, and an implicit constructor keeps the placeholder because its IL
    ///     cannot be told apart from an empty hand-written constructor. A hand-written undocumented
    ///     constructor keeps the placeholder (see <see cref="IsImplicitDefaultConstructor"/> for the
    ///     one <c>#line hidden</c> exception). A listed synthesized record member (see
    ///     <see cref="IsListedRecordSynthesizedMember"/>) without documentation is described the same way
    ///     (see <see cref="BuildRecordMemberSummary"/>). Pure apart from reading the documentation index.
    /// </remarks>
    /// <param name="member">The member whose summary to produce.</param>
    /// <param name="xmlDocs">The XML documentation index.</param>
    /// <param name="linkContext">Optional cref link context.</param>
    /// <param name="multiLine"><see langword="true"/> for page-body rendering; <see langword="false"/> for table cells.</param>
    /// <returns>The summary text, or <see langword="null"/> when none is available.</returns>
    internal static string? GetMemberSummary(IMemberDefinition member, XmlDocReader xmlDocs, CrefLinkContext? linkContext, bool multiLine)
    {
        var memberId = BuildMemberId(member);
        if (member is MethodDefinition method && IsRecordPrimaryConstructor(method))
        {
            // The compiler copies the type summary text verbatim onto the primary constructor;
            // an explicit constructor summary that differs is preserved.
            var typeId = BuildTypeId(method.DeclaringType);
            var ctorSummary = xmlDocs.GetSummary(memberId, linkContext);
            if (!string.IsNullOrEmpty(ctorSummary) && ctorSummary == xmlDocs.GetSummary(typeId, linkContext))
            {
                var keyword = method.DeclaringType.IsValueType ? "record struct" : "record";
                return $"Initializes a new instance of the `{BuildTypeDisplayName(method.DeclaringType)}` {keyword}.";
            }
        }

        var summary = multiLine
            ? xmlDocs.GetEffectiveSummaryMarkdown(memberId, linkContext)
            : xmlDocs.GetEffectiveSummary(memberId, linkContext);

        // A compiler-generated parameterless constructor or a listed synthesized record member has
        // no source to document; describe it rather than show the placeholder (documented summaries
        // always win)
        if (!string.IsNullOrEmpty(summary) || member is not MethodDefinition undocumented)
        {
            return summary;
        }

        return IsImplicitDefaultConstructor(undocumented)
            ? BuildImplicitConstructorSummary(undocumented.DeclaringType)
            : BuildRecordMemberSummary(undocumented) ?? summary;
    }

    /// <summary>
    ///     Builds the standard description of a compiler-generated parameterless constructor, for
    ///     example "Initializes a new instance of the <c>Options</c> class with default values.".
    /// </summary>
    /// <remarks>
    ///     The keyword follows the declared kind of the type: <c>record</c> for a record class and
    ///     <c>class</c> otherwise (including abstract, sealed, nested, and generic classes).
    ///     <see cref="IsImplicitDefaultConstructor"/> never accepts a struct or record struct
    ///     constructor, so no struct keyword is needed. The type name comes from
    ///     <see cref="BuildTypeDisplayName"/> (for example <c>Cache&lt;T&gt;</c>), inside a code span
    ///     so its angle brackets need no escaping.
    /// </remarks>
    /// <param name="type">The type that declares the constructor. Must not be <see langword="null"/>.</param>
    /// <returns>The one-sentence description.</returns>
    private static string BuildImplicitConstructorSummary(TypeDefinition type)
    {
        var keyword = IsRecordType(type) ? "record" : "class";
        return $"Initializes a new instance of the `{BuildTypeDisplayName(type)}` {keyword} with default values.";
    }

    /// <summary>Determines whether an interface reference is <c>IEquatable&lt;T&gt;</c> over the declaring type itself.</summary>
    /// <param name="interfaceType">The interface reference.</param>
    /// <param name="type">The declaring type.</param>
    /// <returns><see langword="true"/> for the implicit record equality interface.</returns>
    private static bool IsSelfEquatable(TypeReference interfaceType, TypeDefinition type) =>
        interfaceType is GenericInstanceType generic &&
        generic.ElementType.FullName == "System.IEquatable`1" &&
        generic.GenericArguments.Count == 1 &&
        generic.GenericArguments[0].GetElementType().FullName == type.FullName;

    /// <summary>Builds a human-readable C# declaration signature for a type definition.</summary>
    /// <remarks>
    ///     Base types <c>System.Object</c>, <c>System.ValueType</c>, <c>System.Enum</c>, and
    ///     <c>System.MulticastDelegate</c> are suppressed because they are implicit compiler-assigned
    ///     roots that carry no information for readers; showing them would add noise to every class,
    ///     struct, enum, and delegate signature. The <paramref name="contextNamespace"/> is forwarded
    ///     to <see cref="TypeNameSimplifier"/> so that types declared in the same namespace are
    ///     rendered without their namespace prefix, keeping signatures concise.
    ///     <para>
    ///         Delegate types are detected and dispatched to <see cref="BuildDelegateSignature"/>
    ///         before the class/struct/enum/interface switch so the output always shows the
    ///         source-level <c>delegate</c> keyword rather than <c>sealed class</c>.
    ///     </para>
    ///     <para>
    ///         Only interfaces visible at <paramref name="visibility"/> are listed (see
    ///         <see cref="IsTypeVisibleAtTier"/>), as Microsoft Learn lists them: an internal or
    ///         private interface, or one built from an internal type, is not part of the documented
    ///         API and has no page to read. The base class needs no such filter, because C# requires
    ///         it to be at least as accessible as the type (CS0060).
    ///     </para>
    ///     <para>
    ///         The type parameters keep their variance (<c>interface IVariant&lt;in TIn, out TOut&gt;</c>;
    ///         see <see cref="BuildTypeDeclarationName"/>), an enum shows its underlying type when it is not
    ///         <c>int</c> (<c>enum Color : byte</c>), and a <c>[Flags]</c> enum is preceded by a
    ///         <c>[Flags]</c> line, as in source. An obsolete type, delegates included, is preceded by its
    ///         <c>[Obsolete(...)]</c> line before any other (see <see cref="BuildObsoleteAttributeLine"/>).
    ///         The attributes of the caller's contract follow on their own lines, after <c>[Flags]</c> and
    ///         before the declaration (see <see cref="DotNetSignatureAttributes.BuildAttributeLines"/>).
    ///     </para>
    /// </remarks>
    /// <param name="type">The type definition to represent.</param>
    /// <param name="contextNamespace">Used to simplify base type and interface names in the signature.</param>
    /// <param name="visibility">The documentation tier that decides which interfaces are listed; <see cref="ApiVisibility.All"/> lists all of them.</param>
    /// <returns>
    ///     A string of the form <c>public class Name</c>, <c>public interface Name&lt;T&gt;</c>,
    ///     <c>public delegate void Name(params)</c>, or
    ///     <c>public class Name : BaseClass, IInterface</c> when direct inheritance is present.
    /// </returns>
    internal static string BuildTypeSignature(TypeDefinition type, string contextNamespace, ApiVisibility visibility = ApiVisibility.All)
    {
        // An obsolete type (documented only with --include-obsolete) says so on its own line first, and the
        // contract attributes follow (after [Flags] for an enum)
        var obsolete = BuildObsoleteAttributeLine(type);
        var attributes = DotNetSignatureAttributes.BuildAttributeLines(type, contextNamespace);

        // Delegates are compiled to sealed classes deriving from MulticastDelegate.
        // Detect them before the generic class/struct/enum/interface switch so that
        // the output shows the original source-level delegate syntax.
        if (IsDelegate(type))
        {
            return obsolete + attributes + BuildDelegateSignature(type, contextNamespace);
        }

        var isRecord = IsRecordType(type);
        var keyword = type switch
        {
            { IsInterface: true } => "interface",
            { IsEnum: true } => "enum",
            { IsValueType: true } => isRecord ? "record struct" : "struct",
            _ => isRecord ? "record" : "class",
        };

        var classModifier = GetTypeModifier(type, keyword);

        var name = BuildTypeDeclarationName(type);

        var bases = CollectTypeBases(type, isRecord, contextNamespace, visibility);
        if (bases.Count > 0)
        {
            name = $"{name} : {string.Join(", ", bases)}";
        }

        var constraints = BuildGenericConstraints(GetOwnGenericParameters(type), contextNamespace);
        var flags = type.IsEnum && HasAttribute(type, FlagsAttributeName) ? "[Flags]\n" : string.Empty;
        return $"{obsolete}{flags}{attributes}public {classModifier}{keyword} {name}{constraints}";
    }

    /// <summary>
    ///     Builds the name of a type as its declaration writes it: <see cref="BuildTypeDisplayName"/> with
    ///     the variance of each type parameter (<c>IVariant&lt;in TIn, out TOut&gt;</c>).
    /// </summary>
    /// <remarks>
    ///     Only the declaration signatures of types and delegates use it; headings, cross-reference
    ///     labels, and file names keep <see cref="BuildTypeDisplayName"/>, as C# names a type without
    ///     variance everywhere else.
    /// </remarks>
    /// <param name="type">The type to name.</param>
    /// <returns>The declaration name without Markdown escaping.</returns>
    internal static string BuildTypeDeclarationName(TypeDefinition type)
    {
        var name = StripArity(type.Name);
        var own = GetOwnGenericParameters(type);
        return own.Count > 0 ? $"{name}<{string.Join(", ", own.Select(FormatVariantTypeParameter))}>" : name;
    }

    /// <summary>Formats one type parameter with its variance keyword (<c>in T</c>, <c>out T</c>, or <c>T</c>).</summary>
    /// <param name="parameter">The generic parameter.</param>
    /// <returns>The parameter as declared.</returns>
    private static string FormatVariantTypeParameter(GenericParameter parameter)
    {
        if (parameter.IsContravariant)
        {
            return "in " + parameter.Name;
        }

        return parameter.IsCovariant ? "out " + parameter.Name : parameter.Name;
    }

    /// <summary>
    ///     Returns the generic parameters a type declares itself, excluding parameters it merely
    ///     inherits from its declaring type.
    /// </summary>
    /// <remarks>
    ///     The C# compiler gives a nested type the generic parameters of every enclosing generic type
    ///     in metadata, but only the final <c>N</c> parameters of a <c>Name`N</c> type are declared by
    ///     that type. The arity suffix of the metadata name is the authority for <c>N</c>.
    /// </remarks>
    /// <param name="type">The type whose own generic parameters to return.</param>
    /// <returns>The generic parameters declared by <paramref name="type"/>, in declaration order.</returns>
    internal static IReadOnlyList<GenericParameter> GetOwnGenericParameters(TypeDefinition type)
    {
        if (!type.HasGenericParameters)
        {
            return Array.Empty<GenericParameter>();
        }

        var tick = type.Name.IndexOf('`');
        if (tick < 0 || !int.TryParse(type.Name.AsSpan(tick + 1), out var arity))
        {
            return Array.Empty<GenericParameter>();
        }

        return type.GenericParameters.Skip(Math.Max(0, type.GenericParameters.Count - arity)).ToList();
    }

    /// <summary>
    ///     Builds the human-readable name of a type including its own generic parameter list
    ///     (for example <c>PropertyEditorRegistry&lt;TEditor&gt;</c>); non-generic types return their plain name.
    /// </summary>
    /// <remarks>
    ///     The result contains raw angle brackets. Callers writing it into a Markdown heading, link
    ///     text, or table cell must pass it through <see cref="EscapeMarkdownHeading"/>.
    /// </remarks>
    /// <param name="type">The type to name.</param>
    /// <returns>The display name without Markdown escaping.</returns>
    internal static string BuildTypeDisplayName(TypeDefinition type)
    {
        var name = StripArity(type.Name);
        var own = GetOwnGenericParameters(type);
        return own.Count > 0 ? $"{name}<{string.Join(", ", own.Select(p => p.Name))}>" : name;
    }

    /// <summary>Column headers of the table that documents generic type parameters.</summary>
    internal static readonly string[] TypeParameterTableHeaders = ["Type Parameter", DescriptionColumnHeader];

    /// <summary>
    ///     Builds the rows of a type-parameter table: one row per generic parameter in declaration
    ///     order, with the <c>&lt;typeparam&gt;</c> description or the no-description placeholder.
    /// </summary>
    /// <remarks>
    ///     The name cell is escaped (see <see cref="EscapeMarkdownHeading"/>) so a name such as
    ///     <c>_T</c> renders literally; the description is already Markdown.
    /// </remarks>
    /// <param name="parameters">The generic parameters to document.</param>
    /// <param name="docs">The documented type parameters (name, description) from the XML docs.</param>
    /// <returns>The table rows.</returns>
    internal static List<string[]> BuildTypeParameterRows(
        IEnumerable<GenericParameter> parameters,
        IReadOnlyList<(string Name, string? Description)> docs) =>
        parameters
            .Select(p => new[]
            {
                EscapeMarkdownHeading(p.Name),
                docs.FirstOrDefault(d => d.Name == p.Name).Description is { Length: > 0 } description
                    ? description
                    : NoDescriptionPlaceholder,
            })
            .ToList();

    /// <summary>
    ///     Escapes the Markdown-significant characters of raw API text so names such as
    ///     <c>List&lt;T&gt;</c>, <c>operator *(V, V)</c>, or <c>__Reset__()</c> are shown literally in
    ///     headings, breadcrumbs, link text, and table cells instead of becoming HTML tags or emphasis.
    /// </summary>
    /// <remarks>
    ///     Delegates to <see cref="MarkdownEscaper.EscapeCompact"/>, the shared Core escaping rule:
    ///     <c>\</c>, <c>`</c>, <c>*</c>, <c>&lt;</c>, <c>&gt;</c>, <c>~</c>, and <c>$</c> are always
    ///     escaped, a run of <c>_</c> unless it is between two letters or digits, <c>&amp;</c> before an
    ///     ASCII letter or <c>#</c>, where it could start a character reference, the first <c>#</c> of a
    ///     trailing run a heading would strip as its closing sequence, and <c>[</c> and <c>]</c> only where
    ///     they have no partner or would form a link, so <c>int[]</c> stays compact and the text stays
    ///     intact as a link label; line breaks become one space. Only backslashes are added, so the
    ///     GitHub heading id of the escaped text equals that of the raw text. Apply it exactly once,
    ///     to raw text; never to text that is already Markdown, and never to text placed in a code
    ///     span, where a backslash is literal.
    /// </remarks>
    /// <param name="text">The raw heading, crumb, link-text, or cell text. Must not be null.</param>
    /// <returns>The text as inline Markdown that renders as <paramref name="text"/>.</returns>
    internal static string EscapeMarkdownHeading(string text) => MarkdownEscaper.EscapeCompact(text);

    /// <summary>Determines the source-level modifier prefix (<c>static</c>, <c>abstract</c>, <c>sealed</c>, <c>readonly</c>, <c>ref</c>) for a type.</summary>
    /// <param name="type">The type definition to inspect.</param>
    /// <param name="keyword">The type keyword already selected for the declaration.</param>
    /// <returns>The modifier text including a trailing space, or <see cref="string.Empty"/>.</returns>
    private static string GetTypeModifier(TypeDefinition type, string keyword)
    {
        if (type.IsValueType && !type.IsEnum)
        {
            // Source-level struct modifiers are carried by compiler attributes rather than metadata flags
            var readOnly = HasAttributeNamed(type, "IsReadOnlyAttribute") ? "readonly " : string.Empty;
            var byRefLike = HasAttributeNamed(type, "IsByRefLikeAttribute") ? "ref " : string.Empty;
            return readOnly + byRefLike;
        }

        if (keyword is not ("class" or "record"))
        {
            return string.Empty;
        }

        if (type.IsAbstract && type.IsSealed)
        {
            return "static ";
        }

        if (type.IsAbstract)
        {
            return "abstract ";
        }

        return type.IsSealed ? "sealed " : string.Empty;
    }

    /// <summary>Collects the simplified direct base class and the implemented interfaces of a type.</summary>
    /// <remarks>
    ///     Each name keeps the nullable annotations of its type arguments as declared
    ///     (<c>NullableBase&lt;string?&gt;</c>, <c>IEquatable&lt;Foo?&gt;</c>): the compiler writes the base
    ///     class's flags on the type itself and each interface's flags on its implementation entry
    ///     (see <see cref="CreateBaseTypeNullability"/> and <see cref="CreateInterfaceNullability"/>).
    ///     An enum lists its underlying type instead (<c>enum Color : byte</c>), except the default
    ///     <c>int</c>, which C# leaves implicit.
    /// </remarks>
    /// <param name="type">The type definition to inspect.</param>
    /// <param name="isRecord">Whether the type is a record (hides the implicit self <c>IEquatable</c>).</param>
    /// <param name="contextNamespace">Used to simplify type names.</param>
    /// <param name="visibility">The documentation tier; interfaces not visible at it are left out.</param>
    /// <returns>The base type names in declaration order.</returns>
    private static List<string> CollectTypeBases(TypeDefinition type, bool isRecord, string contextNamespace, ApiVisibility visibility)
    {
        // An enum's only base is its underlying type, written when it is not the default int
        if (type.IsEnum)
        {
            var underlying = GetEnumUnderlyingType(type);
            return underlying == null || underlying.FullName == "System.Int32"
                ? []
                : [TypeNameSimplifier.Simplify(underlying, contextNamespace)];
        }

        // Collect the direct base class (excluding well-known root types) and the interfaces of
        // the type's own interface table (the interfaces it declares and their base interfaces,
        // not those implemented only through a base class) visible at the documentation tier, so
        // the signature shows inheritance at a glance without opening the source file
        var bases = new List<string>();
        if (type.BaseType != null)
        {
            var baseName = type.BaseType.FullName;

            // Skip the standard implicit base types that carry no information for readers
            if (baseName is not ("System.Object" or "System.ValueType" or "System.Enum" or "System.MulticastDelegate"))
            {
                bases.Add(TypeNameSimplifier.Simplify(type.BaseType, contextNamespace, CreateBaseTypeNullability(type)));
            }
        }

        // Include every interface of the type's interface table (the compiler also lists the
        // interfaces they inherit there, and metadata cannot tell which ones source spelled out).
        // A record implicitly implements IEquatable<Self>; hide it because source never spells it out.
        // An interface that is not visible at the documentation tier is not part of the documented API.
        var context = ResolveNullableContext(type);
        bases.AddRange(type.Interfaces
            .Where(i => !(isRecord && IsSelfEquatable(i.InterfaceType, type)))
            .Where(i => IsTypeVisibleAtTier(i.InterfaceType, visibility))
            .Select(i => TypeNameSimplifier.Simplify(
                i.InterfaceType,
                contextNamespace,
                NullabilityCursor.ForAttributes(i.CustomAttributes, context))));

        return bases;
    }

    /// <summary>
    ///     Returns the underlying integral type of an enum, read from its instance <c>value__</c> field, or
    ///     <see langword="null"/> when the field is missing.
    /// </summary>
    /// <param name="type">The enum type.</param>
    /// <returns>The underlying type (for example <c>System.Byte</c>), or <see langword="null"/>.</returns>
    internal static TypeReference? GetEnumUnderlyingType(TypeDefinition type) =>
        type.Fields.FirstOrDefault(f => !f.IsStatic && f.Name == "value__")?.FieldType;

    /// <summary>
    ///     Creates the nullable flag cursor for the base class of <paramref name="type"/>.
    /// </summary>
    /// <remarks>
    ///     The compiler writes the flags of a type's base class (<c>Base&lt;string?&gt;</c>) in the
    ///     <c>NullableAttribute</c> on the type definition itself, and its tuple element names in the
    ///     type's <c>TupleElementNamesAttribute</c>; positions without one inherit the type's own
    ///     <c>NullableContext</c> (see <see cref="ResolveNullableContext"/>). The base class position
    ///     itself is never annotated (its flag is 0). Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="type">The type whose base class is rendered.</param>
    /// <returns>A new cursor positioned at the base class.</returns>
    internal static NullabilityCursor CreateBaseTypeNullability(TypeDefinition type) =>
        NullabilityCursor.ForAttributes(type.CustomAttributes, ResolveNullableContext(type));

    /// <summary>
    ///     Creates the nullable flag cursor for an interface that <paramref name="type"/> implements, read
    ///     from the type's implementation entry for that interface, or <see langword="null"/> when the
    ///     type declares no such entry.
    /// </summary>
    /// <remarks>
    ///     The compiler writes every implemented interface in the type's interface table, each with its
    ///     own <c>NullableAttribute</c> (<c>IEquatable&lt;Foo?&gt;</c> has flags 0, 2). A reference to the
    ///     interface found elsewhere (the override of an explicit implementation) carries no flags, so
    ///     the entry is matched by full name, which ignores annotations. Positions without a flag
    ///     inherit the type's own <c>NullableContext</c>. Without a matching entry the name is shown
    ///     without annotations, as before. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="type">The implementing type.</param>
    /// <param name="implementedInterface">The interface, possibly a constructed generic type.</param>
    /// <returns>A new cursor positioned at the interface, or <see langword="null"/>.</returns>
    internal static NullabilityCursor? CreateInterfaceNullability(TypeDefinition type, TypeReference implementedInterface)
    {
        var implementation = type.Interfaces.FirstOrDefault(i => i.InterfaceType.FullName == implementedInterface.FullName);
        return implementation == null
            ? null
            : NullabilityCursor.ForAttributes(implementation.CustomAttributes, ResolveNullableContext(type));
    }

    /// <summary>Dispatches to the appropriate signature builder based on the runtime member type.</summary>
    /// <remarks>
    ///     An obsolete member (documented only with <c>--include-obsolete</c>) is preceded by its
    ///     <c>[Obsolete(...)]</c> line before any other line (see <see cref="BuildObsoleteAttributeLine"/>).
    ///     The attributes of the caller's contract follow, one per line: the member's own (a rebuilt
    ///     <c>[DllImport(...)]</c> first), then a method's <c>[return: ...]</c> lines (see
    ///     <see cref="DotNetSignatureAttributes"/>); a constructor's <c>[SetsRequiredMembers]</c> comes last.
    ///     Every line of a C# 14 extension member's declaration is indented inside its block.
    /// </remarks>
    /// <param name="member">The member to represent.</param>
    /// <param name="contextNamespace">Used to simplify type names in the signature.</param>
    /// <param name="visibility">Visibility tier used to hide accessors that are not visible (for example a private setter).</param>
    /// <returns>
    ///     A human-readable C# declaration signature string. A C# 14 extension member's declaration is wrapped
    ///     in its block, as in source:
    ///     <c>extension(ExtensionReceiver receiver)\n{\n    public int Doubled { get; }\n}</c>.
    /// </returns>
    internal static string BuildMemberSignature(IMemberDefinition member, string contextNamespace, ApiVisibility visibility = ApiVisibility.All)
    {
        var declaration = member switch
        {
            MethodDefinition m => BuildMethodSignature(m, contextNamespace),
            PropertyDefinition p => BuildPropertySignature(p, contextNamespace, visibility),
            FieldDefinition f => BuildFieldSignature(f, contextNamespace),
            EventDefinition e => BuildEventSignature(e, contextNamespace),
            _ => member.Name,
        };
        var attributes = DotNetSignatureAttributes.BuildAttributeLines(member, contextNamespace) +
            (member is MethodDefinition method ? DotNetSignatureAttributes.BuildReturnAttributeLines(method.MethodReturnType, contextNamespace) : string.Empty);
        var signature = BuildObsoleteAttributeLine(member) + attributes + declaration;

        // An extension member is only meaningful inside its block, which supplies the receiver
        if (!TryGetExtensionBlock(member, out var block))
        {
            return signature;
        }

        var body = string.Join("\n", signature.Split('\n').Select(line => "    " + line));
        return $"{BuildExtensionDeclaration(block, contextNamespace, includeConstraints: true)}\n{{\n{body}\n}}";
    }

    /// <summary>Returns the <c>params</c> keyword (with trailing space) for a parameter array parameter.</summary>
    /// <remarks>
    ///     Detects <c>System.ParamArrayAttribute</c> (<c>params T[]</c>) and the C# 13
    ///     <c>System.Runtime.CompilerServices.ParamCollectionAttribute</c> (<c>params</c> collections).
    /// </remarks>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <returns><c>"params "</c> when the parameter is a parameter array; otherwise an empty string.</returns>
    internal static string GetParamsKeyword(ParameterDefinition parameter) =>
        parameter.CustomAttributes.Any(a =>
            a.AttributeType.FullName == "System.ParamArrayAttribute" ||
            a.AttributeType.FullName == "System.Runtime.CompilerServices.ParamCollectionAttribute")
            ? "params "
            : string.Empty;

    /// <summary>
    ///     Formats one parameter exactly as it appears in a signature, heading, or overview row:
    ///     optional receiver (<c>this</c>), ref kind, <c>params</c>, nullable-aware type, optional name,
    ///     and optional default value.
    /// </summary>
    /// <remarks>
    ///     Single shared formatter used by every parameter-list builder so that signature blocks,
    ///     overload headings, and overview rows cannot drift apart. Only the signature builders set
    ///     <paramref name="includeAttributes"/>, so a parameter's contract attributes
    ///     (<c>[NotNullWhen(true)] out string? value</c>; see <see cref="DotNetSignatureAttributes"/>) appear in
    ///     signature blocks and never in headings, overview rows, or cross-reference labels.
    /// </remarks>
    /// <param name="parameter">The parameter to format.</param>
    /// <param name="owner">The method that owns the parameter (supplies the inherited nullable context).</param>
    /// <param name="contextNamespace">Used to simplify the type name.</param>
    /// <param name="includeName">Whether to append the parameter name.</param>
    /// <param name="includeDefault">Whether to append <c> = value</c> for a default (requires <paramref name="includeName"/>).</param>
    /// <param name="receiverPrefix">Prefix such as <c>"this "</c> for an extension method receiver.</param>
    /// <param name="includeAttributes">Whether to write the parameter's contract attributes before it, as in source.</param>
    /// <returns>The formatted parameter text.</returns>
    internal static string FormatParameter(
        ParameterDefinition parameter,
        MethodDefinition owner,
        string contextNamespace,
        bool includeName,
        bool includeDefault,
        string receiverPrefix = "",
        bool includeAttributes = false)
    {
        var type = TypeNameSimplifier.Simplify(
            parameter.ParameterType,
            contextNamespace,
            CreateNullability(parameter.CustomAttributes, owner));

        // Attributes precede every parameter modifier in C#: [NotNull] ref string? text
        var attributes = includeAttributes
            ? DotNetSignatureAttributes.BuildParameterAttributes(parameter, contextNamespace)
            : string.Empty;
        var text = $"{attributes}{receiverPrefix}{GetRefKindKeyword(parameter)}{GetParamsKeyword(parameter)}{type}";
        if (!includeName)
        {
            return text;
        }

        text = $"{text} {parameter.Name}";
        return includeDefault ? WithDefault(text, parameter) : text;
    }

    /// <summary>
    ///     Returns the C# inheritance modifier text (<c>virtual</c>, <c>override</c>, <c>abstract</c>,
    ///     <c>sealed override</c>, <c>abstract override</c>) for a method, with a leading space, or an
    ///     empty string when none applies.
    /// </summary>
    /// <remarks>
    ///     Instance interface members, constructors, and ordinary static methods never carry a modifier;
    ///     a C# 11 <c>static abstract</c> or <c>static virtual</c> interface member carries
    ///     <c>abstract</c> or <c>virtual</c> (shown after <c>static</c>). An override is recognized by
    ///     <see cref="IsOverride"/>, so a covariant-return override (a new slot in metadata) is still an
    ///     <c>override</c>. <c>new</c> is rendered separately by the signature builders via
    ///     <see cref="HidesBaseMember(TypeDefinition, MethodDefinition?, string, IReadOnlyList{string}?)"/>.
    ///     <c>sealed override</c> is shown whenever metadata marks the override final, also in a sealed
    ///     type: the compiler marks it final only for a source <c>sealed override</c>.
    /// </remarks>
    /// <param name="method">The method to inspect, or <see langword="null"/>.</param>
    /// <returns>The modifier text with a leading space, or <see cref="string.Empty"/>.</returns>
    internal static string GetInheritanceModifiers(MethodDefinition? method)
    {
        if (method == null || method.IsConstructor || !method.IsVirtual)
        {
            return string.Empty;
        }

        // Only a static interface member (C# 11) can be static and virtual
        if (method.IsStatic)
        {
            return GetStaticInterfaceModifier(method);
        }

        if (method.DeclaringType.IsInterface)
        {
            return string.Empty;
        }

        var isOverride = IsOverride(method);
        if (method.IsAbstract)
        {
            return isOverride ? " abstract override" : " abstract";
        }

        if (isOverride)
        {
            return method.IsFinal ? " sealed override" : " override";
        }

        // A final newslot virtual is an implicit interface implementation, not a source-level modifier
        return method.IsFinal ? string.Empty : " virtual";
    }

    /// <summary>
    ///     Returns <c>" abstract"</c> or <c>" virtual"</c> for a C# 11 static abstract or static virtual
    ///     interface member, and an empty string for every other static method.
    /// </summary>
    /// <param name="method">A static method.</param>
    /// <returns>The modifier text with a leading space, or <see cref="string.Empty"/>.</returns>
    private static string GetStaticInterfaceModifier(MethodDefinition method)
    {
        if (!method.DeclaringType.IsInterface || !method.IsVirtual)
        {
            return string.Empty;
        }

        return method.IsAbstract ? " abstract" : " virtual";
    }

    /// <summary>
    ///     Returns <see langword="true"/> when the virtual <paramref name="method"/> overrides a base-class
    ///     method, as a C# <c>override</c> does.
    /// </summary>
    /// <remarks>
    ///     An ordinary override reuses the base slot (it is not <c>newslot</c>). A C# 9 covariant-return
    ///     override needs a new slot, because its return type differs, so the compiler marks it with
    ///     <c>PreserveBaseOverridesAttribute</c> and an explicit <c>.override</c> of the base-class method;
    ///     either one identifies it. An explicit <c>.override</c> of an interface method is an interface
    ///     implementation, not an override; an <c>.override</c> whose declaring type cannot be resolved is
    ///     not counted. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="method">The method to inspect.</param>
    /// <returns><see langword="true"/> for a virtual method that overrides a base-class method.</returns>
    internal static bool IsOverride(MethodDefinition method) =>
        method.IsVirtual &&
        (!method.IsNewSlot ||
         HasAttribute(method, PreserveBaseOverridesAttributeName) ||
         method.Overrides.Any(o => TryResolve(o.DeclaringType) is { IsInterface: false }));

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="method"/> is a finalizer, which C# declares
    ///     as <c>~Type()</c> and compiles to a <c>protected override void Finalize()</c>.
    /// </summary>
    /// <remarks>
    ///     C# forbids overriding <c>Object.Finalize</c> directly (CS0249), so a parameterless,
    ///     non-generic, protected instance <c>void Finalize()</c> that overrides a base slot is always
    ///     a finalizer. Its file name and documentation ID stay those of <c>Finalize</c>. Reads only
    ///     metadata; thread-safe.
    /// </remarks>
    /// <param name="method">The method to inspect.</param>
    /// <returns><see langword="true"/> for a finalizer.</returns>
    internal static bool IsFinalizer(MethodDefinition method) =>
        method.Name == FinalizerMethodName &&
        !method.IsStatic &&
        method.IsFamily &&
        method.IsVirtual &&
        !method.IsNewSlot &&
        !method.HasParameters &&
        !method.HasGenericParameters &&
        method.ReturnType.FullName == "System.Void";

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="method"/> is a <c>readonly</c> member of a
    ///     struct that is not itself <c>readonly</c> (C# 8).
    /// </summary>
    /// <remarks>
    ///     The compiler marks a <c>readonly</c> method or accessor with <c>IsReadOnlyAttribute</c>. Every
    ///     member of a <c>readonly struct</c> is implicitly read-only and carries no marker, so the type's
    ///     own modifier says it all. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="method">The method or accessor to inspect.</param>
    /// <returns><see langword="true"/> when the member is declared <c>readonly</c>.</returns>
    internal static bool IsReadOnlyMember(MethodDefinition method) =>
        !method.IsStatic &&
        method.DeclaringType is { IsValueType: true, IsEnum: false } type &&
        !HasAttribute(type, IsReadOnlyAttributeName) &&
        HasAttribute(method, IsReadOnlyAttributeName);

    /// <summary>
    ///     Returns <see langword="true"/> when the property or event accessor <paramref name="accessor"/>
    ///     is declared <c>readonly</c> in source.
    /// </summary>
    /// <remarks>
    ///     The getter of an auto-implemented property is implicitly read-only: the compiler marks it
    ///     <c>readonly</c> and <c>[CompilerGenerated]</c>, exactly as it marks an auto accessor written
    ///     <c>readonly get;</c>, so a compiler-generated accessor is never shown <c>readonly</c>.
    /// </remarks>
    /// <param name="accessor">The accessor, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an explicitly <c>readonly</c> accessor.</returns>
    private static bool IsExplicitReadOnlyAccessor(MethodDefinition? accessor) =>
        accessor != null && IsReadOnlyMember(accessor) && !IsCompilerGenerated(accessor);

    /// <summary>
    ///     Returns the accessibility word followed by a space for a member whose accessibility is not
    ///     <c>public</c> (for example <c>"protected "</c>), or an empty string for public members.
    /// </summary>
    /// <remarks>
    ///     Used to mark non-public members in overview rows, where no signature block is present. An
    ///     explicit interface implementation has no accessibility in C# (its metadata is
    ///     <c>private</c>), and neither has a finalizer (its metadata is <c>protected</c>) or a static
    ///     constructor (its metadata is <c>private</c>), so none of them gets a prefix.
    /// </remarks>
    /// <param name="member">The member to inspect.</param>
    /// <returns>The accessibility prefix, or <see cref="string.Empty"/> for public members, explicit implementations, finalizers, and static constructors.</returns>
    internal static string GetAccessibilityPrefix(IMemberDefinition member)
    {
        if (GetExplicitInterface(member) != null ||
            (member is MethodDefinition method && (IsFinalizer(method) || method.Name == StaticConstructorMethodName)))
        {
            return string.Empty;
        }

        var keyword = member switch
        {
            MethodDefinition m => GetAccessibilityKeyword(m),
            PropertyDefinition p => GetAccessibilityKeyword(MostPermissiveAccessor(p.GetMethod, p.SetMethod)),
            FieldDefinition f => GetAccessibilityKeyword(f),
            EventDefinition e => GetAccessibilityKeyword(e),
            _ => PublicKeyword,
        };
        return keyword == PublicKeyword ? string.Empty : keyword + " ";
    }

    /// <summary>Builds a human-readable C# method declaration signature.</summary>
    /// <remarks>
    ///     An explicit interface implementation is written as declared in C#: no accessibility, no
    ///     inheritance modifiers or constraints, and the interface before the name
    ///     (<c>T IGenericSource&lt;int&gt;.GetItem()</c>). A finalizer is written <c>~Type()</c> (see
    ///     <see cref="IsFinalizer"/>), a static constructor is written <c>static Type()</c>, and a
    ///     <c>readonly</c> member of a non-readonly struct keeps its
    ///     <c>readonly</c> modifier (see <see cref="IsReadOnlyMember"/>).
    /// </remarks>
    /// <param name="method">The method definition.</param>
    /// <param name="contextNamespace">Used to simplify type names in parameters and return type.</param>
    /// <returns>The method signature string.</returns>
    internal static string BuildMethodSignature(MethodDefinition method, string contextNamespace)
    {
        if (IsOperator(method))
        {
            return BuildOperatorSignature(method, contextNamespace);
        }

        // A finalizer is declared ~Type(), without accessibility, modifiers, or return type
        if (IsFinalizer(method))
        {
            return $"~{StripArity(method.DeclaringType.Name)}()";
        }

        // A static constructor is declared static Type(), without accessibility or parameters
        if (method.Name == StaticConstructorMethodName)
        {
            return $"static {StripArity(method.DeclaringType.Name)}()";
        }

        var returnType = TypeNameSimplifier.Simplify(
            method.ReturnType,
            contextNamespace,
            CreateNullability(method.MethodReturnType.CustomAttributes, method));
        var isExtensionMethod = IsExtensionMethod(method);

        // Use the declaring type name for constructors rather than ConstructorMethodName
        var name = method.Name == ConstructorMethodName
            ? StripArity(method.DeclaringType.Name)
            : method.Name;

        var parameters = string.Join(", ", method.Parameters.Select((p, index) =>
            FormatParameter(p, method, contextNamespace, includeName: true, includeDefault: true, isExtensionMethod && index == 0 ? "this " : string.Empty, includeAttributes: true)));

        var accessibility = GetAccessibilityKeyword(method);
        var staticModifier = method.IsStatic && method.Name != ConstructorMethodName ? " static" : string.Empty;
        if (method.Name == ConstructorMethodName)
        {
            // [SetsRequiredMembers] changes how the constructor is called (no object initializer
            // for the required members is needed), so it is shown as in C# source
            var setsRequiredMembers = HasAttribute(method, SetsRequiredMembersAttributeFullName) ? "[SetsRequiredMembers]\n" : string.Empty;
            return $"{setsRequiredMembers}{accessibility} {name}({parameters})";
        }

        var typeParameters = method.HasGenericParameters
            ? $"<{string.Join(", ", method.GenericParameters.Select(p => p.Name))}>"
            : string.Empty;

        // An explicit implementation is declared without accessibility or modifiers (other than
        // static and readonly) and inherits its constraints, which C# does not let it restate
        var readOnlyModifier = IsReadOnlyMember(method) ? "readonly " : string.Empty;
        if (GetExplicitInterface(method) != null)
        {
            var explicitStatic = method.IsStatic ? "static " : string.Empty;
            return $"{explicitStatic}{readOnlyModifier}{GetReturnRefKeyword(method.MethodReturnType)}{returnType} {GetDeclaredMemberName(method)}{typeParameters}({parameters})";
        }

        var constraints = BuildGenericConstraints(method.GenericParameters, contextNamespace);
        var newModifier = !method.IsSpecialName && HidesBaseMember(method.DeclaringType, method, method.Name, method.Parameters.Select(p => GetSignatureTypeName(p.ParameterType)).ToList()) ? " new" : string.Empty;
        return $"{accessibility}{newModifier}{staticModifier}{GetInheritanceModifiers(method)} {readOnlyModifier}{GetReturnRefKeyword(method.MethodReturnType)}{returnType} {name}{typeParameters}({parameters}){constraints}";
    }

    /// <summary>Builds the C# <c>where</c> clauses for a list of generic parameters.</summary>
    /// <remarks>
    ///     The order follows C# rules: <c>class</c>/<c>struct</c>/<c>unmanaged</c>/<c>notnull</c> first, then type
    ///     constraints, then <c>new()</c>, and last the C# 13 anti-constraint <c>allows ref struct</c>. The implicit
    ///     <c>System.ValueType</c> constraint emitted by the compiler for <c>struct</c> is not shown separately.
    ///     Parameters with no constraints produce nothing.
    /// </remarks>
    /// <param name="parameters">The generic parameters of a method.</param>
    /// <param name="contextNamespace">Used to simplify constraint type names.</param>
    /// <returns>A string beginning with a space per clause, or <see cref="string.Empty"/> when unconstrained.</returns>
    internal static string BuildGenericConstraints(IEnumerable<GenericParameter> parameters, string contextNamespace)
    {
        var builder = new StringBuilder();
        foreach (var parameter in parameters)
        {
            var isUnmanaged = IsUnmanagedConstrained(parameter);
            var parts = new List<string>();
            var primaryConstraint = GetPrimaryConstraintKeyword(parameter, isUnmanaged);
            if (primaryConstraint != null)
            {
                parts.Add(primaryConstraint);
            }

            var nullableContext = parameter.Owner is IMemberDefinition constraintOwner ? ResolveNullableContext(constraintOwner) : (byte)0;
            parts.AddRange(parameter.Constraints
                .Where(c => !(GetConstraintTypeName(c.ConstraintType) == "System.ValueType"
                    && (parameter.HasNotNullableValueTypeConstraint || isUnmanaged)))
                .Select(c => TypeNameSimplifier.Simplify(
                    c.ConstraintType,
                    contextNamespace,
                    NullabilityCursor.ForAttributes(c.CustomAttributes, nullableContext))));

            if (parameter.HasDefaultConstructorConstraint && !parameter.HasNotNullableValueTypeConstraint && !isUnmanaged)
            {
                parts.Add("new()");
            }

            // C# requires the anti-constraint last; it widens the accepted type arguments to ref structs
            if (AllowsByRefLike(parameter))
            {
                parts.Add("allows ref struct");
            }

            if (parts.Count > 0)
            {
                builder.Append($" where {parameter.Name} : {string.Join(", ", parts)}");
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Determines whether a generic parameter carries the C# 13 anti-constraint <c>allows ref struct</c>.
    /// </summary>
    /// <remarks>
    ///     The anti-constraint is part of the caller's contract (a <c>Span&lt;T&gt;</c> or other ref struct is an
    ///     accepted type argument), so it is shown like a constraint. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="parameter">The generic parameter to inspect.</param>
    /// <returns><see langword="true"/> when the parameter accepts ref struct type arguments.</returns>
    private static bool AllowsByRefLike(GenericParameter parameter) =>
        (parameter.Attributes & AllowByRefLikeFlag) != 0;

    /// <summary>Determines whether a generic parameter carries the C# <c>unmanaged</c> constraint.</summary>
    /// <param name="parameter">The generic parameter to inspect.</param>
    /// <returns><see langword="true"/> when the parameter is constrained to <c>unmanaged</c>.</returns>
    private static bool IsUnmanagedConstrained(GenericParameter parameter) =>
        parameter.CustomAttributes.Any(a => a.AttributeType.Name == "IsUnmanagedAttribute")
        || parameter.Constraints.Any(c =>
            c.ConstraintType is RequiredModifierType { ModifierType.Name: "IsUnmanagedAttribute" }
            || c.CustomAttributes.Any(a => a.AttributeType.Name == "IsUnmanagedAttribute"));

    /// <summary>Returns the leading special constraint keyword (<c>unmanaged</c>, <c>struct</c>, <c>class</c>, <c>notnull</c>) for a generic parameter.</summary>
    /// <param name="parameter">The generic parameter to inspect.</param>
    /// <param name="isUnmanaged">Whether the parameter is already known to be <c>unmanaged</c>-constrained.</param>
    /// <returns>The keyword, or <see langword="null"/> when none applies.</returns>
    private static string? GetPrimaryConstraintKeyword(GenericParameter parameter, bool isUnmanaged)
    {
        if (isUnmanaged)
        {
            return "unmanaged";
        }

        if (parameter.HasNotNullableValueTypeConstraint)
        {
            return "struct";
        }

        if (parameter.HasReferenceTypeConstraint)
        {
            return IsNullableClassConstraint(parameter) ? "class?" : "class";
        }

        return IsNotNullConstrained(parameter) ? "notnull" : null;
    }

    /// <summary>Returns <see langword="true"/> when a <c>class</c>-constrained parameter is annotated nullable (<c>class?</c>).</summary>
    /// <param name="parameter">The generic parameter to inspect.</param>
    /// <returns><see langword="true"/> for <c>class?</c>.</returns>
    private static bool IsNullableClassConstraint(GenericParameter parameter)
    {
        var attribute = parameter.CustomAttributes.FirstOrDefault(
            a => a.AttributeType.FullName == "System.Runtime.CompilerServices.NullableAttribute");
        if (attribute is { ConstructorArguments.Count: > 0 } && attribute.ConstructorArguments[0].Value is byte annotated)
        {
            return annotated == 2;
        }

        return parameter.Owner is IMemberDefinition owner && ResolveNullableContext(owner) == 2;
    }

    /// <summary>Returns the full name of a constraint type, looking through a required-modifier wrapper.</summary>
    /// <param name="constraint">The constraint type.</param>
    /// <returns>The full type name.</returns>
    private static string GetConstraintTypeName(TypeReference constraint) =>
        constraint is RequiredModifierType modifier ? modifier.ElementType.FullName : constraint.FullName;

    /// <summary>
    ///     Returns <see langword="true"/> when a generic parameter carries the C# <c>notnull</c> constraint.
    /// </summary>
    /// <remarks>
    ///     The compiler encodes <c>notnull</c> as an effective nullable annotation of <c>1</c> (not annotated)
    ///     on a type parameter that has no <c>class</c>, <c>struct</c>, <c>unmanaged</c>, or type constraint.
    ///     The annotation is read from the parameter's own <c>NullableAttribute</c>, falling back to the
    ///     inherited <c>NullableContext</c> of the owning method or type.
    /// </remarks>
    /// <param name="parameter">The generic parameter to inspect.</param>
    /// <returns><see langword="true"/> when the parameter is constrained to <c>notnull</c>.</returns>
    private static bool IsNotNullConstrained(GenericParameter parameter)
    {
        var hasTypeConstraint = parameter.Constraints.Any(c =>
            (c.ConstraintType is RequiredModifierType modifier ? modifier.ElementType.FullName : c.ConstraintType.FullName)
            != "System.Object");
        if (hasTypeConstraint)
        {
            return false;
        }

        var attribute = parameter.CustomAttributes.FirstOrDefault(
            a => a.AttributeType.FullName == "System.Runtime.CompilerServices.NullableAttribute");
        if (attribute is { ConstructorArguments.Count: > 0 } && attribute.ConstructorArguments[0].Value is byte annotated)
        {
            return annotated == 1;
        }

        return parameter.Owner is IMemberDefinition owner && ResolveNullableContext(owner) == 1;
    }

    /// <summary>
    ///     Removes every custom modifier (<c>modreq</c>/<c>modopt</c>) wrapped around
    ///     <paramref name="typeRef"/>, returning the modified type itself.
    /// </summary>
    /// <remarks>
    ///     The C# compiler wraps some signature types in custom modifiers that carry no meaning for a
    ///     reader of the API: an <c>in</c> or <c>ref readonly</c> parameter or return of a virtual,
    ///     abstract, or interface member is emitted as <c>T&amp; modreq(InAttribute)</c>, an
    ///     init-only setter returns <c>void modreq(IsExternalInit)</c>, and a <c>volatile</c> field is
    ///     typed <c>T modreq(IsVolatile)</c>. Mono.Cecil represents each modifier as an
    ///     <see cref="IModifierType"/> wrapper, so any check for a by-reference type (or any rendering
    ///     of the type name) must first look through these wrappers. Pure and thread-safe.
    /// </remarks>
    /// <param name="typeRef">The possibly-modified type reference. Must not be <see langword="null"/>.</param>
    /// <returns>The innermost non-modifier type, or <paramref name="typeRef"/> itself when it is not modified.</returns>
    internal static TypeReference StripCustomModifiers(TypeReference typeRef)
    {
        // Modifiers may stack (e.g. a modopt wrapping a modreq), so unwrap until none remain
        while (typeRef is IModifierType modifierType)
        {
            typeRef = modifierType.ElementType;
        }

        return typeRef;
    }

    /// <summary>
    ///     Returns the name used to compare a parameter type across method signatures: the type's
    ///     <see cref="TypeReference.FullName"/> with any custom modifiers removed.
    /// </summary>
    /// <remarks>
    ///     The compiler emits <c>modreq(InAttribute)</c> on <c>in</c>/<c>ref readonly</c> parameters only
    ///     for virtual, abstract, and interface members, so a non-virtual <c>new void M(in T)</c> that hides
    ///     a base <c>virtual void M(in T)</c> has a raw <c>FullName</c> of <c>T&amp;</c> while the base has
    ///     <c>T&amp; modreq(...)</c>. C# treats both as the same signature, so hiding and override detection
    ///     must compare the modifier-free names. Pure and thread-safe.
    /// </remarks>
    /// <param name="parameterType">The parameter type to name. Must not be <see langword="null"/>.</param>
    /// <returns>The modifier-free full type name.</returns>
    internal static string GetSignatureTypeName(TypeReference parameterType) =>
        StripCustomModifiers(parameterType).FullName;

    /// <summary>
    ///     Returns the C# <c>ref </c> or <c>ref readonly </c> keyword when a method or delegate returns
    ///     by reference, or an empty string for an ordinary by-value return.
    /// </summary>
    /// <remarks>
    ///     Mono.Cecil represents a <c>ref</c> return with a <see cref="Mono.Cecil.ByReferenceType"/>
    ///     return type, the same representation used for byref parameters (see
    ///     <see cref="GetRefKindKeyword"/>). For a virtual, abstract, or interface member the compiler
    ///     additionally wraps a <c>ref readonly</c> return in a <c>modreq(InAttribute)</c> custom
    ///     modifier, which is looked through via <see cref="StripCustomModifiers"/>. A
    ///     <c>ref readonly</c> return is recognized by the <c>IsReadOnlyAttribute</c> the compiler
    ///     always places on the return value. Unlike parameters, <c>out</c>/<c>in</c> do not apply
    ///     to return values.
    /// </remarks>
    /// <param name="returnType">The method's return-value metadata (type and return attributes).</param>
    /// <returns>The literal <c>"ref "</c> or <c>"ref readonly "</c>, or <see cref="string.Empty"/>.</returns>
    internal static string GetReturnRefKeyword(MethodReturnType returnType)
    {
        if (StripCustomModifiers(returnType.ReturnType) is not ByReferenceType)
        {
            return string.Empty;
        }

        return HasAttribute(returnType, IsReadOnlyAttributeName) ? "ref readonly " : "ref ";
    }

    /// <summary>
    ///     Returns the C# <c>ref </c> or <c>ref readonly </c> keyword when a field of a <c>ref struct</c>
    ///     holds a reference (C# 11), or an empty string for an ordinary field.
    /// </summary>
    /// <remarks>
    ///     A <c>ref</c> field has a <see cref="Mono.Cecil.ByReferenceType"/> field type, like a
    ///     <c>ref</c> return, and the compiler marks a <c>ref readonly</c> field with
    ///     <c>IsReadOnlyAttribute</c> on the field itself. The other <c>readonly</c> (a reference that
    ///     cannot be reassigned, as in <c>readonly ref int</c>) is the field's <c>IsInitOnly</c> flag and is
    ///     written with the other field modifiers by <see cref="BuildFieldSignature"/>, so it is not part
    ///     of this keyword. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="field">The field definition to inspect.</param>
    /// <returns>The literal <c>"ref "</c> or <c>"ref readonly "</c>, or <see cref="string.Empty"/>.</returns>
    internal static string GetFieldRefKeyword(FieldDefinition field)
    {
        if (StripCustomModifiers(field.FieldType) is not ByReferenceType)
        {
            return string.Empty;
        }

        return HasAttribute(field, IsReadOnlyAttributeName) ? "ref readonly " : "ref ";
    }

    /// <summary>
    ///     Returns the C# reference-kind keyword (<c>out </c>, <c>in </c>, <c>ref readonly </c>, or
    ///     <c>ref </c>) for a byref parameter, or an empty string for an ordinary by-value parameter,
    ///     preceded by <c>scoped </c> when the parameter is declared <c>scoped</c> and is not a
    ///     <c>params</c> parameter.
    /// </summary>
    /// <remarks>
    ///     Mono.Cecil represents any <c>ref</c>/<c>out</c>/<c>in</c>/<c>ref readonly</c> parameter
    ///     with a <see cref="Mono.Cecil.ByReferenceType"/> parameter type — wrapped in a
    ///     <c>modreq(InAttribute)</c> custom modifier for <c>in</c>/<c>ref readonly</c> parameters of
    ///     virtual, abstract, and interface members, which is looked through via
    ///     <see cref="StripCustomModifiers"/>. The specific keyword is recovered from the
    ///     <see cref="ParameterDefinition.IsOut"/> / <see cref="ParameterDefinition.IsIn"/> flags
    ///     set by the C# compiler (<c>out</c> sets <c>Out</c>, <c>in</c> and <c>ref readonly</c> set
    ///     <c>In</c>, and plain <c>ref</c> sets neither) together with the <c>RequiresLocationAttribute</c>
    ///     that distinguishes a <c>ref readonly</c> parameter from an <c>in</c> parameter. The C# 11
    ///     <c>scoped</c> modifier (<c>scoped ref int</c>, <c>scoped Span&lt;int&gt;</c>) is part of the
    ///     caller's ref-safety contract; the compiler records it only as <c>ScopedRefAttribute</c>, and it
    ///     does not change the documentation ID. A C# 13 <c>params</c> span (<c>params ReadOnlySpan&lt;int&gt;</c>,
    ///     <c>params Span&lt;T&gt;</c>) is implicitly scoped, so the compiler emits <c>ScopedRefAttribute</c>
    ///     for it as well, and an explicit <c>params scoped</c> produces identical metadata. Because
    ///     <c>scoped params</c> is not valid C# (CS9350), <c>scoped</c> is omitted whenever
    ///     <see cref="GetParamsKeyword"/> reports a <c>params</c> parameter, and such a parameter is
    ///     rendered as plain <c>params</c>. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="parameter">The parameter definition to inspect.</param>
    /// <returns>The keywords including a trailing space, or <see cref="string.Empty"/>.</returns>
    internal static string GetRefKindKeyword(ParameterDefinition parameter)
    {
        // A params parameter is never by-reference, and its ScopedRefAttribute only records the
        // implicit scoping of a params span, so the scoped keyword is written for non-params only
        var scoped = HasAttribute(parameter, ScopedRefAttributeName) && GetParamsKeyword(parameter).Length == 0
            ? "scoped "
            : string.Empty;
        if (StripCustomModifiers(parameter.ParameterType) is not ByReferenceType)
        {
            return scoped;
        }

        if (parameter.IsOut)
        {
            return scoped + "out ";
        }

        if (HasAttribute(parameter, RequiresLocationAttributeName))
        {
            return scoped + "ref readonly ";
        }

        return scoped + (parameter.IsIn ? "in " : "ref ");
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="provider"/> carries an attribute with the given full name.</summary>
    /// <param name="provider">The metadata element to inspect.</param>
    /// <param name="attributeFullName">The namespace-qualified attribute type name.</param>
    /// <returns><see langword="true"/> when a matching attribute is present.</returns>
    internal static bool HasAttribute(ICustomAttributeProvider provider, string attributeFullName) =>
        provider.HasCustomAttributes &&
        provider.CustomAttributes.Any(a => a.AttributeType.FullName == attributeFullName);

    /// <summary>
    ///     Renders the default value of an optional parameter as C#-like source text, or returns
    ///     <see langword="null"/> when the parameter has no default value.
    /// </summary>
    /// <remarks>
    ///     Resolution order: a metadata constant (<see cref="ParameterDefinition.HasConstant"/>);
    ///     then <c>[DecimalConstant]</c> / <c>[DateTimeConstant]</c> (which C# uses for
    ///     <see cref="decimal"/> and <see cref="DateTime"/> defaults); then
    ///     <c>[DefaultParameterValue]</c>; otherwise <c>default</c> for any other optional
    ///     parameter. A <see langword="null"/> constant on a non-nullable value-type parameter
    ///     renders as <c>default</c>; on a reference type or <c>Nullable&lt;T&gt;</c> as <c>null</c>.
    ///     Enum constants render as <c>EnumType.Member</c> when a matching literal exists, else
    ///     <c>(EnumType)n</c>.
    /// </remarks>
    /// <param name="parameter">The parameter definition to inspect.</param>
    /// <returns>The default value text, or <see langword="null"/> when there is none.</returns>
    internal static string? FormatParameterDefault(ParameterDefinition parameter)
    {
        if (parameter.HasConstant)
        {
            return FormatParameterConstant(parameter.ParameterType, parameter.Constant);
        }

        if (!parameter.IsOptional)
        {
            return null;
        }

        foreach (var attribute in parameter.CustomAttributes)
        {
            var formatted = TryFormatDefaultFromAttribute(parameter, attribute);
            if (formatted != null)
            {
                return formatted;
            }
        }

        return "default";
    }

    /// <summary>Renders an optional parameter's default from a single well-known default-value attribute.</summary>
    /// <param name="parameter">The parameter the attribute is applied to.</param>
    /// <param name="attribute">The custom attribute to inspect.</param>
    /// <returns>The default value text, or <see langword="null"/> when the attribute is not a recognized default-value attribute.</returns>
    private static string? TryFormatDefaultFromAttribute(ParameterDefinition parameter, CustomAttribute attribute)
    {
        var attributeName = attribute.AttributeType.FullName;
        var args = attribute.ConstructorArguments;
        if (attributeName == "System.Runtime.CompilerServices.DecimalConstantAttribute" && args.Count == 5)
        {
            return FormatDecimalConstantAttribute(args);
        }

        if (attributeName == "System.Runtime.CompilerServices.DateTimeConstantAttribute" && args.Count == 1)
        {
            return $"new DateTime({Convert.ToString(args[0].Value, CultureInfo.InvariantCulture)})";
        }

        if (attributeName == "System.Runtime.InteropServices.DefaultParameterValueAttribute" && args.Count == 1)
        {
            var argument = args[0].Value;
            return FormatParameterConstant(parameter.ParameterType, argument is CustomAttributeArgument nested ? nested.Value : argument);
        }

        return null;
    }

    /// <summary>Renders the arguments of a <c>[DecimalConstant]</c> attribute as a C# decimal literal (for example <c>1.25m</c>).</summary>
    /// <param name="args">The five constructor arguments (scale, sign, hi, mid, lo).</param>
    /// <returns>The decimal text, or <c>default</c> when the attribute is malformed.</returns>
    private static string FormatDecimalConstantAttribute(Mono.Collections.Generic.Collection<CustomAttributeArgument> args)
    {
        try
        {
            // Constructor arguments are (scale, sign, hi, mid, lo); hi/mid/lo are uint or int
            // depending on the overload, so convert by bit pattern rather than by value
            var value = new decimal(
                ToInt32Bits(args[4].Value),
                ToInt32Bits(args[3].Value),
                ToInt32Bits(args[2].Value),
                Convert.ToByte(args[1].Value, CultureInfo.InvariantCulture) != 0,
                Convert.ToByte(args[0].Value, CultureInfo.InvariantCulture));
            return value.ToString(CultureInfo.InvariantCulture) + "m";
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentException or InvalidCastException or FormatException)
        {
            // A malformed attribute cannot be rendered; fall through to the generic default marker
            return "default";
        }
    }

    /// <summary>Converts a boxed 32-bit integer attribute argument (<c>int</c> or <c>uint</c>) to its 32-bit pattern.</summary>
    /// <param name="value">The boxed argument value.</param>
    /// <returns>The value reinterpreted as a signed 32-bit integer.</returns>
    private static int ToInt32Bits(object? value) => value switch
    {
        uint u => unchecked((int)u),
        int i => i,
        _ => unchecked((int)Convert.ToInt64(value, CultureInfo.InvariantCulture)),
    };

    /// <summary>Renders a parameter's constant default value in the context of the parameter type.</summary>
    /// <param name="parameterType">The declared parameter type.</param>
    /// <param name="value">The constant value, which may be <see langword="null"/>.</param>
    /// <returns>The rendered default value text.</returns>
    private static string FormatParameterConstant(TypeReference parameterType, object? value)
    {
        var unmodified = StripCustomModifiers(parameterType);
        var type = unmodified is ByReferenceType byRef ? byRef.ElementType : unmodified;

        if (value == null)
        {
            // A null constant on a non-nullable value type is the compiler encoding of default(T)
            return type.IsValueType && !IsNullableValueType(type) ? "default" : "null";
        }

        if (type.IsValueType && !IsNullableValueType(type) && !type.IsPrimitive && TryResolve(type) is { IsEnum: true } enumType)
        {
            return EnumLiteral(type, enumType, value);
        }

        if (IsNullableValueType(type) && type is GenericInstanceType nullable &&
            TryResolve(nullable.GenericArguments[0]) is { IsEnum: true } innerEnum)
        {
            return EnumLiteral(nullable.GenericArguments[0], innerEnum, value);
        }

        return FormatConstantValue(value, type);
    }

    /// <summary>Resolves a type reference to its definition, returning <see langword="null"/> when resolution fails.</summary>
    /// <remarks>
    ///     Goes through <see cref="TryResolveReference{T}"/>, so a type whose assembly is already known to be
    ///     missing is not looked up again.
    /// </remarks>
    /// <param name="type">The type reference to resolve.</param>
    /// <returns>The type definition, or <see langword="null"/> when it cannot be resolved.</returns>
    internal static TypeDefinition? TryResolve(TypeReference type) =>
        TryResolveReference(type, () => type.Resolve());

    /// <summary>
    ///     Resolves <paramref name="reference"/> with <paramref name="resolve"/>, returning
    ///     <see langword="null"/> when the assembly that defines it cannot be loaded, and remembers that
    ///     assembly so a later reference into it is answered without asking the resolver again.
    /// </summary>
    /// <remarks>
    ///     The assembly resolver probes the file system and then throws
    ///     <see cref="AssemblyResolutionException"/> each time it is asked for a missing assembly. The
    ///     visibility rule (<see cref="IsMemberVisibleAtTier"/>) resolves the interface of every explicit
    ///     implementation on every call, so without this record an interface from an assembly not
    ///     supplied with <c>--reference-paths</c> cost a probe and an exception per member and per call.
    ///     The record is kept per referencing module (see <see cref="UnresolvableAssemblies"/>), and a
    ///     reference is skipped only when its own assembly failed; a type forwarded to a missing assembly
    ///     is still looked up each time, which is rare and only slower. Thread-safe.
    /// </remarks>
    /// <typeparam name="T">The definition type the reference resolves to.</typeparam>
    /// <param name="reference">The type or member reference to resolve.</param>
    /// <param name="resolve">The resolution call, which may throw <see cref="AssemblyResolutionException"/>.</param>
    /// <returns>The definition, or <see langword="null"/> when its assembly cannot be loaded.</returns>
    private static T? TryResolveReference<T>(MemberReference reference, Func<T?> resolve)
        where T : class
    {
        // Answer at once for a reference into an assembly that already failed to load
        var failed = reference.Module is { } module ? UnresolvableAssemblies.GetOrCreateValue(module) : null;
        var scope = (reference as TypeReference ?? reference.DeclaringType)?.Scope as AssemblyNameReference;
        if (failed != null && scope != null && failed.ContainsKey(scope.FullName))
        {
            return null;
        }

        try
        {
            return resolve();
        }
        catch (AssemblyResolutionException ex)
        {
            // Record the assembly that is missing, which for a forwarded type is not the reference's own
            failed?.TryAdd(ex.AssemblyReference.FullName, 0);
            return null;
        }
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="type"/> is <c>System.Nullable&lt;T&gt;</c>.</summary>
    /// <param name="type">The type to test.</param>
    /// <returns><see langword="true"/> for a closed <c>Nullable&lt;T&gt;</c>.</returns>
    private static bool IsNullableValueType(TypeReference type) =>
        type is GenericInstanceType { ElementType.FullName: "System.Nullable`1" };

    /// <summary>
    ///     Renders an enum constant as <c>EnumType.Member</c>, or as a cast <c>(EnumType)n</c> (see
    ///     <see cref="EnumCast"/>) when no literal matches.
    /// </summary>
    /// <param name="typeRef">The enum type reference, used for the display name.</param>
    /// <param name="enumType">The resolved enum definition.</param>
    /// <param name="value">The underlying primitive value.</param>
    /// <returns>The rendered enum value text.</returns>
    internal static string EnumLiteral(TypeReference typeRef, TypeDefinition enumType, object value)
    {
        var displayName = StripArity(typeRef.Name);
        var text = Convert.ToString(value, CultureInfo.InvariantCulture);
        foreach (var field in enumType.Fields)
        {
            if (field.IsLiteral && field.HasConstant &&
                Convert.ToString(field.Constant, CultureInfo.InvariantCulture) == text)
            {
                return $"{displayName}.{field.Name}";
            }
        }

        return EnumCast(displayName, text);
    }

    /// <summary>
    ///     Writes a cast of a numeric value to an enum type, <c>(EnumType)n</c>, with a negative value in
    ///     parentheses, <c>(EnumType)(-1)</c>, as C# requires.
    /// </summary>
    /// <param name="displayName">The enum type display name.</param>
    /// <param name="valueText">The numeric value text.</param>
    /// <returns>The cast text.</returns>
    internal static string EnumCast(string displayName, string? valueText) =>
        valueText != null && valueText.StartsWith('-')
            ? $"({displayName})({valueText})"
            : $"({displayName}){valueText}";

    /// <summary>
    ///     Appends <c> = value</c> to a rendered parameter declaration when the parameter has a default value.
    /// </summary>
    /// <param name="declaration">The rendered declaration, for example <c>bool indented</c>.</param>
    /// <param name="parameter">The parameter definition.</param>
    /// <returns>The declaration with its default value appended, when one exists.</returns>
    internal static string WithDefault(string declaration, ParameterDefinition parameter)
    {
        var defaultValue = FormatParameterDefault(parameter);
        return defaultValue == null ? declaration : $"{declaration} = {defaultValue}";
    }

    /// <summary>Builds a human-readable C# property declaration signature.</summary>
    /// <remarks>
    ///     An indexer is written <c>this[int index]</c> with its parameters, as declared, rather than by
    ///     its metadata name <c>Item</c>. An explicit interface implementation is written without
    ///     accessibility or inheritance modifiers and with the interface before the name
    ///     (<c>int IIndexerSource.this[int index] { get; set; }</c>).
    /// </remarks>
    /// <param name="prop">The property definition.</param>
    /// <param name="contextNamespace">Used to simplify the property type name.</param>
    /// <param name="visibility">Visibility tier used to hide accessors that are not visible.</param>
    /// <returns>The property signature string.</returns>
    internal static string BuildPropertySignature(PropertyDefinition prop, string contextNamespace, ApiVisibility visibility = ApiVisibility.All)
    {
        // A ref property's type is a by-reference type that the simplifier unwraps, so its keyword is written here
        var typeName = GetMemberTypeRefKeyword(prop) + TypeNameSimplifier.Simplify(
            prop.PropertyType,
            contextNamespace,
            CreateNullability(prop.CustomAttributes, prop));
        var governing = MostPermissiveAccessor(prop.GetMethod, prop.SetMethod);

        // PropertyDefinition has no IsStatic of its own — whether it is static is determined by
        // its accessor methods, which always agree for a given property.
        var isStatic = prop.GetMethod?.IsStatic ?? prop.SetMethod?.IsStatic ?? false;
        var accessors = BuildPropertyAccessors(prop, visibility);
        var name = BuildPropertyDeclaredName(prop, governing, contextNamespace);
        var readOnlyModifier = IsReadOnlyProperty(prop, visibility) ? "readonly " : string.Empty;
        if (GetExplicitInterface(prop) != null)
        {
            return $"{(isStatic ? "static " : string.Empty)}{readOnlyModifier}{typeName} {name} {{ {accessors} }}";
        }

        var accessibility = GetAccessibilityKeyword(governing);
        var staticModifier = isStatic ? " static" : string.Empty;
        var newModifier = HidesBaseMember(prop.DeclaringType, governing, prop.Name, null) ? " new" : string.Empty;
        var requiredModifier = IsRequiredMember(prop) ? " required" : string.Empty;
        return $"{accessibility}{newModifier}{staticModifier}{GetInheritanceModifiers(governing)}{requiredModifier} {readOnlyModifier}{typeName} {name} {{ {accessors} }}";
    }

    /// <summary>
    ///     Returns the accessors of <paramref name="prop"/> its signature shows at
    ///     <paramref name="visibility"/>, getter first.
    /// </summary>
    /// <remarks>
    ///     The accessors of an explicit implementation are private in metadata, yet they are as
    ///     visible as the implementation itself, which is only documented when the tier shows it.
    /// </remarks>
    /// <param name="prop">The property definition.</param>
    /// <param name="visibility">The visibility tier.</param>
    /// <returns>The rendered accessors.</returns>
    private static List<MethodDefinition> GetRenderedAccessors(PropertyDefinition prop, ApiVisibility visibility)
    {
        var isExplicit = GetExplicitInterface(prop) != null;
        return new[] { prop.GetMethod, prop.SetMethod }
            .OfType<MethodDefinition>()
            .Where(a => isExplicit || IsAccessorVisible(a, visibility))
            .ToList();
    }

    /// <summary>
    ///     Returns <see langword="true"/> when every accessor the property signature shows is declared
    ///     <c>readonly</c>, so the signature writes one property-level <c>readonly</c>
    ///     (<c>public readonly int Length { get; }</c>) instead of one per accessor.
    /// </summary>
    /// <param name="prop">The property definition.</param>
    /// <param name="visibility">The visibility tier.</param>
    /// <returns><see langword="true"/> for a <c>readonly</c> property.</returns>
    private static bool IsReadOnlyProperty(PropertyDefinition prop, ApiVisibility visibility)
    {
        var accessors = GetRenderedAccessors(prop, visibility);
        return accessors.Count > 0 && accessors.All(IsExplicitReadOnlyAccessor);
    }

    /// <summary>
    ///     Returns the declared name of a property in its signature: the property name, or for an
    ///     indexer <c>this[...]</c> with its named parameters, prefixed by the interface for an
    ///     explicit implementation.
    /// </summary>
    /// <param name="prop">The property definition.</param>
    /// <param name="accessor">The accessor that owns the index parameters' nullable context.</param>
    /// <param name="contextNamespace">Used to simplify parameter type names.</param>
    /// <returns>The declared name, for example <c>Count</c>, <c>this[int index]</c>, or <c>IFoo.this[int index]</c>.</returns>
    private static string BuildPropertyDeclaredName(PropertyDefinition prop, MethodDefinition accessor, string contextNamespace)
    {
        var explicitInterface = GetExplicitInterfaceDisplayName(prop);
        var interfacePrefix = explicitInterface == null ? string.Empty : explicitInterface + ".";
        if (!prop.HasParameters)
        {
            return interfacePrefix + GetSimpleMemberName(prop);
        }

        var parameters = string.Join(", ", prop.Parameters.Select(p =>
            FormatParameter(p, accessor, contextNamespace, includeName: true, includeDefault: true, includeAttributes: true)));
        return $"{interfacePrefix}this[{parameters}]";
    }

    /// <summary>
    ///     Returns the parameters a member's Parameters table documents, together with the member
    ///     whose nullable context annotates them: a method's own parameters, an indexer's index
    ///     parameters with the accessor its signature uses (see <see cref="BuildPropertySignature"/>),
    ///     or a delegate type's parameters with its <c>Invoke</c> method (see <see cref="BuildDelegateSignature"/>).
    /// </summary>
    /// <remarks>
    ///     Exists so the gradual-disclosure and single-file emitters list an indexer's and a delegate's
    ///     <c>&lt;param&gt;</c> descriptions exactly as they list a method's; without it an indexer page
    ///     showed the index parameters in its signature but dropped their descriptions. A delegate's
    ///     <c>&lt;param&gt;</c> elements are written on the type's own entry (<c>T:</c>). Pure and
    ///     thread-safe.
    /// </remarks>
    /// <param name="member">The member (or delegate type) being documented.</param>
    /// <returns>
    ///     The parameters (empty for fields, events, ordinary properties, other types, and parameterless
    ///     methods and delegates) and the nullable-context owner (<paramref name="member"/> itself when the
    ///     list is empty).
    /// </returns>
    internal static (IList<ParameterDefinition> Parameters, IMemberDefinition NullableOwner) GetDocumentedParameters(IMemberDefinition member) =>
        member switch
        {
            MethodDefinition { HasParameters: true } method => (method.Parameters, method),
            PropertyDefinition { HasParameters: true } indexer => (indexer.Parameters, MostPermissiveAccessor(indexer.GetMethod, indexer.SetMethod)),
            TypeDefinition type when GetDelegateInvoke(type) is { HasParameters: true } invoke => (invoke.Parameters, invoke),
            _ => ([], member),
        };

    /// <summary>
    ///     Returns the <c>Invoke</c> method that carries a delegate type's signature, or
    ///     <see langword="null"/> when <paramref name="type"/> is not a delegate (or is malformed).
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns>The <c>Invoke</c> method, or <see langword="null"/>.</returns>
    internal static MethodDefinition? GetDelegateInvoke(TypeDefinition type) =>
        IsDelegate(type) ? type.Methods.FirstOrDefault(m => m.Name == "Invoke") : null;

    /// <summary>Builds the accessor portion of a property signature (e.g. <c>get; internal set;</c> or <c>get; init;</c> for init-only setters).</summary>
    /// <remarks>
    ///     The property-level accessibility is determined by the more permissive of the get and set
    ///     accessors (or the single accessor when only one exists). An individual accessor is prefixed
    ///     with its own accessibility keyword only when it is strictly less permissive than the
    ///     property-level keyword (e.g., <c>protected { get; private set; }</c>). A property where
    ///     both accessors share the same accessibility as the property itself renders without per-accessor
    ///     prefixes (e.g., <c>protected { get; set; }</c>). An accessor that is not visible at the configured
    ///     <paramref name="visibility"/> tier (for example a <c>private set</c> when documenting the public
    ///     API) is omitted entirely, since it is not part of the documented surface. The accessors of an
    ///     explicit interface implementation, private in metadata, are always shown: the implementation is
    ///     only documented at a tier where its interface member is visible (see
    ///     <see cref="IsMemberVisibleAtTier"/>), and then so are both of its accessors. An accessor declared
    ///     <c>readonly</c> in a non-readonly struct is written <c>readonly get;</c>, unless every shown
    ///     accessor is, when the property signature carries one <c>readonly</c> instead.
    /// </remarks>
    /// <param name="prop">The property definition.</param>
    /// <param name="visibility">The visibility tier controlling which accessors are rendered.</param>
    /// <returns>The accessor string to embed in the property signature.</returns>
    internal static string BuildPropertyAccessors(PropertyDefinition prop, ApiVisibility visibility = ApiVisibility.All)
    {
        // Determine the property-level accessibility from the most permissive accessor so that
        // a "public … { protected get; set; }" property renders as "public" — not "protected"
        var propertyAccessibility = GetAccessibilityKeyword(MostPermissiveAccessor(prop.GetMethod, prop.SetMethod));

        // A readonly accessor is marked on its own unless the whole property is readonly (C# 8)
        var isReadOnlyProperty = IsReadOnlyProperty(prop, visibility);
        return string.Join(" ", GetRenderedAccessors(prop, visibility).Select(accessor =>
        {
            var accessorKeyword = GetAccessibilityKeyword(accessor);
            var prefix = accessorKeyword != propertyAccessibility ? $"{accessorKeyword} " : string.Empty;
            var readOnly = !isReadOnlyProperty && IsExplicitReadOnlyAccessor(accessor) ? "readonly " : string.Empty;
            return $"{prefix}{readOnly}{GetAccessorKeyword(prop, accessor)};";
        }));
    }

    /// <summary>Returns the C# keyword of a property accessor: <c>get</c>, <c>set</c>, or <c>init</c>.</summary>
    /// <param name="prop">The property that owns the accessor.</param>
    /// <param name="accessor">The accessor.</param>
    /// <returns>The accessor keyword.</returns>
    private static string GetAccessorKeyword(PropertyDefinition prop, MethodDefinition accessor)
    {
        if (accessor == prop.GetMethod)
        {
            return "get";
        }

        return IsInitOnlySetter(accessor) ? "init" : "set";
    }

    /// <summary>Returns <see langword="true"/> when a property or event accessor is visible at <paramref name="visibility"/>.</summary>
    /// <param name="accessor">The accessor method.</param>
    /// <param name="visibility">The visibility tier.</param>
    /// <returns><see langword="true"/> when the accessor should be rendered.</returns>
    private static bool IsAccessorVisible(MethodDefinition accessor, ApiVisibility visibility) => visibility switch
    {
        ApiVisibility.All => true,
        ApiVisibility.PublicAndProtected => IsMethodPublicOrProtected(accessor),
        _ => accessor.IsPublic,
    };

    /// <summary>Returns <see langword="true"/> when the property setter is an init-only accessor (C# 9+).</summary>
    /// <param name="setMethod">The property set method to inspect.</param>
    /// <returns><see langword="true"/> when the setter carries a <c>modreq(IsExternalInit)</c> modifier.</returns>
    private static bool IsInitOnlySetter(MethodDefinition setMethod)
    {
        return setMethod.ReturnType is RequiredModifierType modreq &&
               modreq.ModifierType.FullName == "System.Runtime.CompilerServices.IsExternalInit";
    }

    /// <summary>Builds a human-readable C# field declaration signature.</summary>
    /// <remarks>
    ///     A <c>ref</c> field of a <c>ref struct</c> keeps its <c>ref</c> or <c>ref readonly</c> keyword
    ///     (see <see cref="GetFieldRefKeyword"/>) after the other modifiers, so a reference that cannot be
    ///     reassigned and points to read-only data reads <c>readonly ref readonly int X</c>, as in C#.
    ///     A <c>fixed</c> size buffer is written as declared (<c>public fixed byte Data[16]</c>) rather
    ///     than with its compiler-generated buffer type (see <see cref="TryGetFixedBuffer"/>), a
    ///     <c>volatile</c> field keeps its modifier (see <see cref="IsVolatile"/>), and a <c>const decimal</c>,
    ///     which metadata stores as a <c>static readonly</c> field with a <c>DecimalConstantAttribute</c>,
    ///     is written <c>const decimal Rate = 1.25m</c> (see <see cref="TryGetDecimalConstant"/>).
    /// </remarks>
    /// <param name="field">The field definition.</param>
    /// <param name="contextNamespace">Used to simplify the field type name.</param>
    /// <returns>The field signature string.</returns>
    internal static string BuildFieldSignature(FieldDefinition field, string contextNamespace)
    {
        var newModifier = HidesBaseMember(field) ? " new" : string.Empty;
        if (TryGetFixedBuffer(field, out var elementType, out var length))
        {
            var elementName = TypeNameSimplifier.Simplify(elementType, contextNamespace);
            return $"{GetAccessibilityKeyword(field)}{newModifier} fixed {elementName} {field.Name}[{length}]";
        }

        var typeName = GetFieldRefKeyword(field) + TypeNameSimplifier.Simplify(
            field.FieldType,
            contextNamespace,
            CreateNullability(field.CustomAttributes, field));

        var decimalConstant = TryGetDecimalConstant(field);
        var modifiers = decimalConstant != null ? "const" : GetFieldModifiers(field);
        var gap = modifiers.Length > 0 ? " " : string.Empty;
        var requiredModifier = IsRequiredMember(field) ? " required" : string.Empty;
        var signature = $"{GetAccessibilityKeyword(field)}{newModifier}{requiredModifier} {modifiers}{gap}{typeName} {field.Name}";

        // Append the compiler-folded constant value (if any) so readers can see literal
        // constants and enum member values without opening the implementation - Mono.Cecil
        // stores enum member values using the enum's underlying primitive type, so the same
        // formatter renders both plain const fields and enum members correctly
        if (decimalConstant != null)
        {
            return $"{signature} = {decimalConstant}";
        }

        return field.HasConstant ? $"{signature} = {FormatConstantValue(field.Constant, field.FieldType)}" : signature;
    }

    /// <summary>
    ///     Returns the C# modifiers of a field other than its accessibility (<c>const</c>,
    ///     <c>static readonly</c>, <c>static volatile</c>, <c>readonly</c>, <c>volatile</c>), or an empty string.
    /// </summary>
    /// <remarks>
    ///     Literals imply <c>static</c> in metadata, so they are tested first to avoid showing
    ///     <c>static const</c>. A <c>volatile</c> field cannot be <c>readonly</c> or <c>const</c>.
    /// </remarks>
    /// <param name="field">The field definition.</param>
    /// <returns>The modifiers separated by spaces, without leading or trailing space.</returns>
    private static string GetFieldModifiers(FieldDefinition field) => field switch
    {
        { IsLiteral: true } => "const",
        { IsStatic: true, IsInitOnly: true } => "static readonly",
        { IsInitOnly: true } => "readonly",
        { IsStatic: true } => IsVolatile(field) ? "static volatile" : "static",
        _ => IsVolatile(field) ? "volatile" : string.Empty,
    };

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="field"/> is declared <c>volatile</c>: its type
    ///     carries the <c>modreq(IsVolatile)</c> custom modifier.
    /// </summary>
    /// <param name="field">The field definition.</param>
    /// <returns><see langword="true"/> for a <c>volatile</c> field.</returns>
    internal static bool IsVolatile(FieldDefinition field)
    {
        for (var type = field.FieldType; type is IModifierType modified; type = modified.ElementType)
        {
            if (modified is RequiredModifierType { ModifierType.FullName: IsVolatileModifierName })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads the element type and length of a C# <c>fixed</c> size buffer field from its
    ///     <c>FixedBufferAttribute</c>.
    /// </summary>
    /// <remarks>
    ///     The compiler gives the field a generated struct type (<c>&lt;Data&gt;e__FixedBuffer</c>) and records
    ///     the declared element type and length in the attribute, which is the only place the
    ///     declaration can be recovered from. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="field">The field definition.</param>
    /// <param name="elementType">The declared element type (for example <c>byte</c>) when found.</param>
    /// <param name="length">The declared number of elements when found.</param>
    /// <returns><see langword="true"/> for a fixed size buffer.</returns>
    internal static bool TryGetFixedBuffer(FieldDefinition field, out TypeReference elementType, out int length)
    {
        var attribute = field.HasCustomAttributes
            ? field.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == FixedBufferAttributeName && a.ConstructorArguments.Count == 2)
            : null;
        if (attribute is { ConstructorArguments: [{ Value: TypeReference element }, { Value: int count }] })
        {
            elementType = element;
            length = count;
            return true;
        }

        elementType = field.FieldType;
        length = 0;
        return false;
    }

    /// <summary>
    ///     Returns the C# literal of a <c>const decimal</c> field (for example <c>1.25m</c>), or
    ///     <see langword="null"/> for every other field.
    /// </summary>
    /// <remarks>
    ///     Metadata cannot hold a <c>decimal</c> constant, so the compiler stores a <c>const decimal</c> as a
    ///     <c>static readonly</c> field carrying a <c>DecimalConstantAttribute</c> with the value; a plain
    ///     <c>static readonly decimal</c> field has no such attribute. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="field">The field definition.</param>
    /// <returns>The decimal literal, or <see langword="null"/>.</returns>
    internal static string? TryGetDecimalConstant(FieldDefinition field)
    {
        if (!field.IsStatic || !field.IsInitOnly || field.FieldType.FullName != "System.Decimal" || !field.HasCustomAttributes)
        {
            return null;
        }

        var attribute = field.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == DecimalConstantAttributeName && a.ConstructorArguments.Count == 5);
        return attribute == null ? null : FormatDecimalConstantAttribute(attribute.ConstructorArguments);
    }

    /// <summary>Renders a compile-time constant value (from <see cref="FieldDefinition.Constant"/>) as C#-like source text.</summary>
    /// <remarks>
    ///     Exists because <see cref="FieldDefinition.Constant"/> is a boxed CLR object whose
    ///     runtime type varies (string, char, bool, or one of the numeric primitives) and each
    ///     needs different literal syntax to read naturally as C# source in generated
    ///     documentation. When <paramref name="declaredType"/> (after unwrapping by-reference, custom
    ///     modifiers, and <c>Nullable&lt;T&gt;</c>) is <c>float</c>, <c>decimal</c>, <c>long</c>,
    ///     <c>uint</c>, or <c>ulong</c> itself, the C# type suffix (<c>f</c>, <c>m</c>, <c>L</c>, <c>u</c>,
    ///     <c>UL</c>) is appended, so the literal is valid C# of that type (<c>1.5f</c>, <c>5L</c>); an enum
    ///     member's value, whose declared type is the enum, never gets one. String and char literals
    ///     are escaped (see <see cref="EscapeControlCharacter"/>).
    /// </remarks>
    /// <param name="value">The boxed constant value, or <see langword="null"/> for a literal <see langword="null"/> constant.</param>
    /// <param name="declaredType">The declared type of the field or parameter, or <see langword="null"/> for no suffix.</param>
    /// <returns>The value rendered as C#-like literal source text.</returns>
    internal static string FormatConstantValue(object? value, TypeReference? declaredType = null)
    {
        return value switch
        {
            null => "null",
            string s => $"\"{EscapeStringLiteral(s)}\"",
            char c => $"'{EscapeCharLiteral(c)}'",
            bool b => b ? "true" : "false",
            double d when double.IsNaN(d) => "double.NaN",
            double d when double.IsPositiveInfinity(d) => "double.PositiveInfinity",
            double d when double.IsNegativeInfinity(d) => "double.NegativeInfinity",
            float f when float.IsNaN(f) => "float.NaN",
            float f when float.IsPositiveInfinity(f) => "float.PositiveInfinity",
            float f when float.IsNegativeInfinity(f) => "float.NegativeInfinity",
            _ => (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null") + GetLiteralSuffix(declaredType),
        };
    }

    /// <summary>
    ///     Returns the C# literal suffix for a numeric constant of <paramref name="declaredType"/>:
    ///     <c>f</c>, <c>m</c>, <c>L</c>, <c>u</c>, or <c>UL</c>, or an empty string when the type needs none.
    /// </summary>
    /// <param name="declaredType">The declared type, or <see langword="null"/>.</param>
    /// <returns>The suffix, or <see cref="string.Empty"/>.</returns>
    private static string GetLiteralSuffix(TypeReference? declaredType)
    {
        if (declaredType == null)
        {
            return string.Empty;
        }

        var type = StripCustomModifiers(declaredType);
        type = type is ByReferenceType byRef ? StripCustomModifiers(byRef.ElementType) : type;
        type = type is GenericInstanceType { ElementType.FullName: "System.Nullable`1" } nullable ? nullable.GenericArguments[0] : type;
        return type.FullName switch
        {
            "System.Single" => "f",
            "System.Decimal" => "m",
            "System.Int64" => "L",
            "System.UInt32" => "u",
            "System.UInt64" => "UL",
            _ => string.Empty,
        };
    }

    /// <summary>Escapes a string value for embedding in a double-quoted C# string literal.</summary>
    /// <remarks>
    ///     A valid surrogate pair is kept as it is; a lone surrogate, which no literal character can
    ///     spell, is written as a <c>\uXXXX</c> escape.
    /// </remarks>
    /// <param name="value">The raw string value.</param>
    /// <returns>The escaped text, excluding the surrounding quotes.</returns>
    private static string EscapeStringLiteral(string value)
    {
        var builder = new StringBuilder(value.Length);
        var i = 0;
        while (i < value.Length)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                builder.Append(c).Append(value[i + 1]);
                i += 2;
                continue;
            }

            builder.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                _ => EscapeControlCharacter(c),
            });
            i++;
        }

        return builder.ToString();
    }

    /// <summary>Escapes a char value for embedding in a single-quoted C# char literal.</summary>
    /// <param name="value">The raw char value.</param>
    /// <returns>The escaped text, excluding the surrounding quotes.</returns>
    private static string EscapeCharLiteral(char value)
    {
        return value switch
        {
            '\\' => "\\\\",
            '\'' => "\\'",
            _ => EscapeControlCharacter(value),
        };
    }

    /// <summary>
    ///     Escapes a single character for embedding in a C# string or char literal, handling the
    ///     named short escapes for common control characters and falling back to a <c>\uXXXX</c>
    ///     escape for any other non-printable control character (including <c>DEL</c> and the
    ///     Unicode C1 control range <c>U+0080</c>-<c>U+009F</c>, per <see cref="char.IsControl(char)"/>),
    ///     the line and paragraph separators <c>U+2028</c> and <c>U+2029</c> (line terminators that
    ///     C# does not allow in a literal and that would break a Markdown line), and a surrogate (the
    ///     caller keeps a valid surrogate pair), so that no raw control byte is ever embedded in
    ///     generated documentation text.
    /// </summary>
    /// <param name="value">The raw character to escape; the caller handles <c>\\</c> and the surrounding quote character.</param>
    /// <returns>The escaped text for <paramref name="value"/>, or the character itself when it needs no escaping.</returns>
    private static string EscapeControlCharacter(char value)
    {
        return value switch
        {
            '\0' => "\\0",
            '\a' => "\\a",
            '\b' => "\\b",
            '\f' => "\\f",
            '\n' => "\\n",
            '\r' => "\\r",
            '\t' => "\\t",
            '\v' => "\\v",
            _ when char.IsControl(value) || char.IsSurrogate(value) || value is '\u2028' or '\u2029' => $"\\u{(int)value:x4}",
            _ => value.ToString(),
        };
    }

    /// <summary>Builds a human-readable C# event declaration signature.</summary>
    /// <remarks>
    ///     An explicit interface implementation is written without accessibility or modifiers (other
    ///     than <c>static</c>) and with the interface before the name
    ///     (<c>event EventHandler IGenericSource&lt;int&gt;.Changed</c>).
    /// </remarks>
    /// <param name="evt">The event definition.</param>
    /// <param name="contextNamespace">Used to simplify the event type name.</param>
    /// <returns>The event signature string.</returns>
    internal static string BuildEventSignature(EventDefinition evt, string contextNamespace)
    {
        var typeName = TypeNameSimplifier.Simplify(
            evt.EventType,
            contextNamespace,
            CreateNullability(evt.CustomAttributes, evt));
        var isStatic = evt.AddMethod?.IsStatic ?? evt.RemoveMethod?.IsStatic ?? false;

        // A readonly event (C# 8, in a non-readonly struct) has both accessors marked readonly
        var readOnlyModifier = IsExplicitReadOnlyAccessor(evt.AddMethod) && IsExplicitReadOnlyAccessor(evt.RemoveMethod) ? "readonly " : string.Empty;
        if (GetExplicitInterface(evt) != null)
        {
            return $"{(isStatic ? "static " : string.Empty)}{readOnlyModifier}event {typeName} {GetDeclaredMemberName(evt)}";
        }

        var staticModifier = isStatic ? " static" : string.Empty;
        var newModifier = HidesBaseMember(evt.DeclaringType, evt.AddMethod ?? evt.RemoveMethod, evt.Name, null) ? " new" : string.Empty;
        return $"{GetAccessibilityKeyword(evt)}{newModifier}{staticModifier}{GetInheritanceModifiers(evt.AddMethod)} {readOnlyModifier}event {typeName} {evt.Name}";
    }

    /// <summary>
    ///     Determines whether a member would need the C# <c>new</c> modifier because it hides an
    ///     accessible base-class member of the same name (and, for methods, the same parameter types).
    /// </summary>
    /// <remarks>
    ///     Metadata does not record <c>new</c>, so this mirrors the compiler's CS0108 rule. Overrides
    ///     (including covariant-return overrides; see <see cref="IsOverride"/>) never hide. Base types
    ///     that cannot be resolved are skipped. A C# 14 extension member never
    ///     hides anything (C# forbids <c>new</c> on it), although its compiler-generated grouping type derives
    ///     from <c>object</c>, so a member named like an <c>object</c> member is not reported.
    /// </remarks>
    /// <param name="declaringType">The type declaring the member.</param>
    /// <param name="accessor">The member's method (or accessor), used to detect overrides; may be null.</param>
    /// <param name="name">The member name.</param>
    /// <param name="parameterTypes">Parameter type names (from <see cref="GetSignatureTypeName"/>) for methods; null for properties/events (match by name).</param>
    /// <returns><see langword="true"/> if the member hides a base member.</returns>
    internal static bool HidesBaseMember(TypeDefinition declaringType, MethodDefinition? accessor, string name, IReadOnlyList<string>? parameterTypes)
    {
        if (declaringType.IsInterface || declaringType.IsEnum || (accessor != null && IsOverride(accessor)) ||
            DotNetExtensionBlocks.IsExtensionArtifact(declaringType))
        {
            return false;
        }

        TypeDefinition? baseType;
        try
        {
            baseType = declaringType.BaseType?.Resolve();
        }
        catch (AssemblyResolutionException)
        {
            return false;
        }

        while (baseType != null)
        {
            if (DeclaresHiddenMember(baseType, declaringType, name, parameterTypes))
            {
                return true;
            }

            try
            {
                baseType = baseType.BaseType?.Resolve();
            }
            catch (AssemblyResolutionException)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Determines whether a field would need <c>new</c> because it hides an accessible base member of the same name.</summary>
    /// <param name="field">The field to test.</param>
    /// <returns><see langword="true"/> if the field hides a base member.</returns>
    internal static bool HidesBaseMember(FieldDefinition field) =>
        !field.IsSpecialName && !field.IsRuntimeSpecialName && !field.Name.StartsWith('<')
        && HidesBaseMember(field.DeclaringType, null, field.Name, null);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="baseType"/> declares a member that a member named
    ///     <paramref name="name"/> in <paramref name="derived"/> would hide (CS0108).
    /// </summary>
    /// <remarks>
    ///     A method hides base methods with identical parameter types and any non-method member with the same
    ///     name; every other member kind hides any accessible base member with the same name (method, field,
    ///     property or event). Private members are never hidden; members that are only
    ///     <c>internal</c>/<c>private protected</c> count only when both types share a module.
    /// </remarks>
    /// <param name="baseType">The candidate base type.</param>
    /// <param name="derived">The type declaring the hiding member.</param>
    /// <param name="name">The member name.</param>
    /// <param name="parameterTypes">Parameter type names (from <see cref="GetSignatureTypeName"/>) for methods; <see langword="null"/> for non-methods.</param>
    /// <returns><see langword="true"/> if a hidden member exists.</returns>
    private static bool DeclaresHiddenMember(TypeDefinition baseType, TypeDefinition derived, string name, IReadOnlyList<string>? parameterTypes)
    {
        var sameModule = baseType.Module == derived.Module;

        bool Accessible(bool isPrivate, bool isAssembly, bool isFamilyAndAssembly) =>
            !isPrivate && (sameModule || !(isAssembly || isFamilyAndAssembly));

        var methodMatch = baseType.Methods.Any(m => m.Name == name && !m.IsSpecialName && !m.IsConstructor
            && Accessible(m.IsPrivate, m.IsAssembly, m.IsFamilyAndAssembly)
            && (parameterTypes == null || m.Parameters.Select(p => GetSignatureTypeName(p.ParameterType)).SequenceEqual(parameterTypes)));

        return methodMatch
            || baseType.Fields.Any(f => f.Name == name && !f.IsSpecialName && !f.IsRuntimeSpecialName
                && Accessible(f.IsPrivate, f.IsAssembly, f.IsFamilyAndAssembly))
            || baseType.Properties.Any(p => p.Name == name && !IsPrivateProperty(p))
            || baseType.Events.Any(e => e.Name == name && !(e.AddMethod?.IsPrivate ?? true));
    }

    private static bool IsPrivateProperty(PropertyDefinition property) =>
        (property.GetMethod ?? property.SetMethod)?.IsPrivate ?? true;

    /// <summary>Returns the C# accessibility keyword for a method (e.g. <c>"public"</c> or <c>"protected"</c>).</summary>
    /// <param name="method">The method whose accessibility to report.</param>
    /// <returns>The lowercase C# accessibility keyword string.</returns>
    internal static string GetAccessibilityKeyword(MethodDefinition method) => method switch
    {
        { IsPublic: true } => PublicKeyword,
        { IsFamilyOrAssembly: true } => "protected internal",
        { IsFamily: true } => "protected",
        { IsAssembly: true } => "internal",
        _ => "private",
    };

    /// <summary>Returns the C# accessibility keyword for a field (e.g. <c>"public"</c> or <c>"protected"</c>).</summary>
    /// <remarks>
    ///     Mirrors <see cref="GetAccessibilityKeyword(MethodDefinition)"/> for fields so that
    ///     <see cref="BuildFieldSignature"/> can render the correct modifier rather than always
    ///     hard-coding <c>"public"</c>.
    /// </remarks>
    /// <param name="field">The field whose accessibility to report.</param>
    /// <returns>The lowercase C# accessibility keyword string.</returns>
    internal static string GetAccessibilityKeyword(FieldDefinition field) => field switch
    {
        { IsPublic: true } => PublicKeyword,
        { IsFamilyOrAssembly: true } => "protected internal",
        { IsFamily: true } => "protected",
        { IsAssembly: true } => "internal",
        _ => "private",
    };

    /// <summary>Returns the C# accessibility keyword for an event, derived from its add-accessor (e.g. <c>"public"</c> or <c>"protected"</c>).</summary>
    /// <remarks>
    ///     Mirrors <see cref="GetAccessibilityKeyword(MethodDefinition)"/> for events so that
    ///     <see cref="BuildEventSignature"/> can render the correct modifier rather than always
    ///     hard-coding <c>"public"</c>. The add-accessor's accessibility governs the event's
    ///     declared visibility.
    /// </remarks>
    /// <param name="evt">The event whose accessibility to report.</param>
    /// <returns>The lowercase C# accessibility keyword string, or <c>"private"</c> when no add-accessor is present.</returns>
    internal static string GetAccessibilityKeyword(EventDefinition evt) =>
        evt.AddMethod != null ? GetAccessibilityKeyword(evt.AddMethod) : "private";

    /// <summary>
    ///     Returns whichever of two optional method definitions has the higher (more permissive) accessibility.
    /// </summary>
    /// <remarks>
    ///     Used by <see cref="BuildPropertyAccessors"/> and <see cref="BuildPropertySignature"/> to derive
    ///     the property-level accessibility from its accessors. C# requires the property's declared
    ///     visibility to match the most permissive accessor; a <c>public { protected get; set; }</c>
    ///     property has <c>set</c> as the governing accessor (public), while <c>get</c> is less permissive
    ///     (protected) and therefore receives an explicit per-accessor prefix.
    /// </remarks>
    /// <param name="a">First accessor, or <see langword="null"/> when absent.</param>
    /// <param name="b">Second accessor, or <see langword="null"/> when absent.</param>
    /// <returns>
    ///     The accessor with the higher accessibility rank. Returns the non-null operand when one
    ///     is <see langword="null"/>; behavior is undefined when both are <see langword="null"/>.
    /// </returns>
    private static MethodDefinition MostPermissiveAccessor(MethodDefinition? a, MethodDefinition? b)
    {
        if (a == null)
        {
            return b!;
        }

        if (b == null)
        {
            return a;
        }

        // Return the accessor whose accessibility rank is higher (i.e., more permissive)
        return AccessibilityRank(a) >= AccessibilityRank(b) ? a : b;
    }

    /// <summary>
    ///     Returns an integer rank for a method's accessibility, where higher values are more permissive.
    /// </summary>
    /// <remarks>
    ///     Ordering mirrors the C# specification: public (5) &gt; protected internal (4) &gt;
    ///     internal (3) &gt; protected (2) &gt; private protected (1) &gt; private (0).
    ///     Used exclusively by <see cref="MostPermissiveAccessor"/> to select the governing
    ///     accessor for a property.
    /// </remarks>
    /// <param name="method">The method whose accessibility rank to compute.</param>
    /// <returns>An integer rank in [0, 5] where 5 is most permissive (public).</returns>
    private static int AccessibilityRank(MethodDefinition method) => method switch
    {
        { IsPublic: true } => 5,
        { IsFamilyOrAssembly: true } => 4,
        { IsAssembly: true } => 3,
        { IsFamily: true } => 2,
        { IsFamilyAndAssembly: true } => 1,
        _ => 0,
    };

    /// <summary>
    ///     Builds the full display name for a method overload, including the simplified parameter
    ///     type list in parentheses (e.g. <c>Process(int, string)</c> or <c>TryGet(string, out int)</c>).
    /// </summary>
    /// <remarks>
    ///     This is the overload heading. <c>XmlDocReader</c> also uses it, after the declaring
    ///     type's display name, for the label of a <c>&lt;see cref&gt;</c> that resolves to a method
    ///     of the documented assembly, so a cross-reference label can never spell an operator name
    ///     or a parameter differently from the heading it points at. A C# 14 extension member is
    ///     prefixed with its receiver (<c>extension(ExtensionReceiver).Add(int)</c>; see
    ///     <see cref="BuildExtensionReceiverDisplay"/>), so its heading, cref label, and coverage report
    ///     name it as the compiler does.
    /// </remarks>
    /// <param name="method">The method definition to build a display name for.</param>
    /// <returns>A human-readable method name including parenthesized parameter types.</returns>
    internal static string BuildMethodDisplayName(MethodDefinition method)
    {
        var baseName = GetMethodGroupName(method);
        if (method.HasGenericParameters)
        {
            baseName = $"{baseName}<{string.Join(", ", method.GenericParameters.Select(p => p.Name))}>";
        }

        return $"{GetExtensionDisplayPrefix(method)}{baseName}({BuildParameterTypeList(method)})";
    }

    /// <summary>
    ///     Builds the comma-separated parameter type list of a method exactly as its overload heading
    ///     shows it (for example <c>out SampleClass?, in Event, params int[], int?</c>), without the
    ///     surrounding parentheses.
    /// </summary>
    /// <remarks>
    ///     Used by <see cref="BuildMethodDisplayName"/>, the overload heading that <c>XmlDocReader</c>
    ///     also uses for the label of a <c>&lt;see cref&gt;</c> that resolves to a method of the
    ///     documented assembly, so a cross-reference label can never spell a parameter differently
    ///     from the heading it points at. Each parameter goes through <see cref="FormatParameter"/> without
    ///     its name or default value: reference-kind keyword (<c>out</c>, <c>ref</c>, <c>in</c>,
    ///     <c>ref readonly</c>), <c>params</c>, and nullable value and reference annotations. An
    ///     extension method's receiver carries no <c>this</c>, matching the heading. The type names are
    ///     simplified against the namespace of the documenting type (see <see cref="GetDocumentingType"/>),
    ///     which for an extension member is the static class, not the compiler's grouping type. Pure and
    ///     thread-safe; the result contains raw angle brackets.
    /// </remarks>
    /// <param name="method">The method whose parameters to format. Must not be <see langword="null"/>.</param>
    /// <returns>The parameter types separated by <c>", "</c>; empty for a parameterless method.</returns>
    internal static string BuildParameterTypeList(MethodDefinition method) =>
        string.Join(", ", method.Parameters.Select(p =>
            FormatParameter(p, method, GetDocumentingType(method).Namespace, includeName: false, includeDefault: false)));

    /// <summary>
    ///     Builds the overview-row label for a method: the accessibility marker for non-public members
    ///     followed by the method name and its full parameter list including names, <c>params</c>,
    ///     nullability, and default values (e.g. <c>Add(string text, string? id = null)</c>).
    /// </summary>
    /// <remarks>
    ///     Uses the same <see cref="FormatParameter"/> as the signature block, so the row and the
    ///     signature can never disagree on a parameter's spelling. An extension member's row has no receiver
    ///     prefix (the row is listed under its block) but a <c>static</c> marker when the member is static
    ///     (see <see cref="GetMemberRowName"/>).
    /// </remarks>
    /// <param name="method">The method definition.</param>
    /// <returns>The row label text (without any Markdown link syntax).</returns>
    internal static string BuildMethodRowName(MethodDefinition method)
    {
        var baseName = GetMethodGroupName(method);
        if (method.HasGenericParameters)
        {
            baseName = $"{baseName}<{string.Join(", ", method.GenericParameters.Select(p => p.Name))}>";
        }

        var isExtensionMethod = IsExtensionMethod(method);
        var parameters = string.Join(", ", method.Parameters.Select((p, index) =>
            FormatParameter(p, method, GetDocumentingType(method).Namespace, includeName: true, includeDefault: true, isExtensionMethod && index == 0 ? "this " : string.Empty)));
        return $"{GetAccessibilityPrefix(method)}{GetExtensionStaticMarker(method)}{baseName}({parameters})";
    }

    /// <summary>
    ///     Returns <c>"static "</c> for a static C# 14 extension member that is not an operator, and an empty
    ///     string for every other member.
    /// </summary>
    /// <remarks>
    ///     A block's members are listed together under the block, where a static member (called on the
    ///     receiver type, <c>ExtensionReceiver.Create(1)</c>) must be told apart from an instance member
    ///     (called on a receiver value); an operator is always static and needs no marker. Ordinary members
    ///     are listed as before, without the marker.
    /// </remarks>
    /// <param name="member">The member being labeled.</param>
    /// <returns>The marker with its trailing space, or <see cref="string.Empty"/>.</returns>
    private static string GetExtensionStaticMarker(IMemberDefinition member) =>
        TryGetExtensionBlock(member, out _) && IsStaticMember(member) && !(member is MethodDefinition method && IsOperator(method))
            ? "static "
            : string.Empty;

    /// <summary>
    ///     Returns the label used for a member in an overview table or bullet list: methods use
    ///     <see cref="BuildMethodRowName"/>; other members use their name, prefixed with the accessibility
    ///     word when they are not public.
    /// </summary>
    /// <remarks>
    ///     A C# 14 extension member is listed under its block, so its label has no receiver prefix; a static
    ///     extension property is marked <c>static</c> like a static extension method (see
    ///     <see cref="GetExtensionStaticMarker"/>).
    /// </remarks>
    /// <param name="member">The member to label.</param>
    /// <returns>The row label text.</returns>
    internal static string GetMemberRowName(IMemberDefinition member)
    {
        if (member is MethodDefinition method)
        {
            return BuildMethodRowName(method);
        }

        return TryGetExtensionBlock(member, out _)
            ? GetAccessibilityPrefix(member) + GetExtensionStaticMarker(member) + GetDeclaredMemberName(member)
            : GetAccessibilityPrefix(member) + GetMemberDisplayName(member);
    }

    /// <summary>
    ///     Returns the sanitized file name (without extension) for a method's dedicated detail page.
    ///     Constructors use the declaring type's simple name; all other methods use the method name.
    /// </summary>
    /// <param name="method">The method whose file name to compute.</param>
    /// <param name="declaringType">The type that declares the method; used to strip arity from constructor file names.</param>
    /// <returns>A filesystem-safe name string suitable for use as a Markdown file name.</returns>
    internal static string BuildMethodFileName(MethodDefinition method, TypeDefinition declaringType)
    {
        return GetSanitizedMemberFileName(method, declaringType);
    }

    /// <summary>
    ///     Builds the group-level display name for a method, optionally appending an overload count
    ///     suffix when a type page's member table lists multiple overloads under one row.
    /// </summary>
    /// <param name="method">The representative method for the overload group.</param>
    /// <param name="overloadCount">
    ///     The total number of overloads in the group. When greater than one, the suffix
    ///     <c>({count} overloads)</c> is appended to the base name.
    /// </param>
    /// <returns>A human-readable group display name string.</returns>
    internal static string GetMethodGroupDisplayName(MethodDefinition method, int overloadCount)
    {
        var baseName = GetMethodGroupName(method);
        return overloadCount > 1 ? $"{baseName} ({overloadCount} overloads)" : baseName;
    }

    /// <summary>
    ///     Returns the base display name for a method as it appears in documentation headings and
    ///     type page member rows: the declaring type's simple name for constructors (<c>static Type</c> for a
    ///     static constructor), <c>~Type</c> for a
    ///     finalizer (see <see cref="IsFinalizer"/>), the C# operator
    ///     name for operator methods, and the method name for all other methods, written
    ///     <c>IFoo.Bar</c> for an explicit interface implementation.
    /// </summary>
    /// <param name="method">The method definition to name.</param>
    /// <returns>A human-readable base name string (no parameter list).</returns>
    internal static string GetMethodGroupName(MethodDefinition method)
    {
        if (method.Name == ConstructorMethodName)
        {
            return StripArity(method.DeclaringType.Name);
        }

        if (method.Name == StaticConstructorMethodName)
        {
            return "static " + StripArity(method.DeclaringType.Name);
        }

        if (IsFinalizer(method))
        {
            return "~" + StripArity(method.DeclaringType.Name);
        }

        if (IsOperator(method))
        {
            return GetOperatorCSharpName(method);
        }

        return GetDeclaredMemberName(method);
    }

    /// <summary>
    ///     Returns the C# source-level name for an operator method, suitable for use as a heading
    ///     and display name in documentation (e.g. <c>operator +</c>, <c>operator checked +</c>, or
    ///     <c>implicit operator double</c>).
    /// </summary>
    /// <remarks>
    ///     An explicit implementation of an interface operator puts the interface before the
    ///     <c>operator</c> keyword, as declared in C#:
    ///     <c>IAdditionOperators&lt;V, V, V&gt;.operator checked +</c> and
    ///     <c>implicit IConvertibleShape&lt;C&gt;.operator C</c>. A conversion's target type keeps the nullable
    ///     annotations its signature shows (<c>implicit operator string?</c>, <c>explicit operator List&lt;string?&gt;</c>),
    ///     so the heading, cref label, and signature of one operator never disagree.
    /// </remarks>
    /// <param name="method">The operator method. Must satisfy <see cref="IsOperator"/>.</param>
    /// <returns>
    ///     For conversion operators, returns <c>implicit operator {ReturnType}</c>,
    ///     <c>explicit operator {ReturnType}</c>, or <c>explicit operator checked {ReturnType}</c>
    ///     (see <see cref="GetConversionOperatorKeywords"/>). For all others, returns
    ///     <c>operator {symbol}</c> (see <see cref="GetOperatorSymbol"/>). For an explicit
    ///     implementation, the interface and a dot precede <c>operator</c>:
    ///     <c>{Interface}.operator {symbol}</c>, or <c>implicit {Interface}.operator {ReturnType}</c>
    ///     for a conversion (likewise <c>explicit {Interface}.operator {ReturnType}</c> and
    ///     <c>explicit {Interface}.operator checked {ReturnType}</c>).
    /// </returns>
    internal static string GetOperatorCSharpName(MethodDefinition method)
    {
        var simpleName = GetSimpleMemberName(method);
        var explicitInterface = GetExplicitInterfaceDisplayName(method);
        var interfacePrefix = explicitInterface == null ? string.Empty : explicitInterface + ".";

        // Conversion operators are named by their target type, like their declarations, with the
        // nullable annotations the signature shows (implicit operator string?)
        var conversionKeywords = SplitConversionOperatorKeywords(simpleName);
        if (conversionKeywords != null)
        {
            var returnType = TypeNameSimplifier.Simplify(method.ReturnType, method.DeclaringType.Namespace, CreateNullability(method.MethodReturnType.CustomAttributes, method));
            return $"{conversionKeywords.Value.Direction} {interfacePrefix}{conversionKeywords.Value.Operator} {returnType}";
        }

        return $"{interfacePrefix}operator {GetOperatorSymbol(simpleName)}";
    }

    /// <summary>
    ///     Splits the conversion keywords of <paramref name="ilName"/> into the direction keyword
    ///     (<c>implicit</c> or <c>explicit</c>) and the operator keywords (<c>operator</c> or
    ///     <c>operator checked</c>), between which an explicit implementation puts its interface.
    /// </summary>
    /// <param name="ilName">The simple IL method name.</param>
    /// <returns>The two parts, or <see langword="null"/> when the name is not a conversion operator.</returns>
    private static (string Direction, string Operator)? SplitConversionOperatorKeywords(string ilName)
    {
        var keywords = GetConversionOperatorKeywords(ilName);
        if (keywords == null)
        {
            return null;
        }

        var space = keywords.IndexOf(' ');
        return (keywords[..space], keywords[(space + 1)..]);
    }

    /// <summary>
    ///     Returns the C# keywords that introduce a conversion operator's declaration
    ///     (<c>implicit operator</c>, <c>explicit operator</c>, or <c>explicit operator checked</c>),
    ///     or <see langword="null"/> when <paramref name="ilName"/> does not name a conversion operator.
    /// </summary>
    /// <remarks>
    ///     The single source of conversion-operator naming shared by headings
    ///     (<see cref="GetOperatorCSharpName"/>), signatures (<see cref="BuildOperatorSignature"/>),
    ///     and the identifier-based labels of crefs that cannot be resolved, so a checked conversion
    ///     (C# 11 <c>op_CheckedExplicit</c>) reads the same everywhere and never collides with its
    ///     unchecked counterpart. Pure and thread-safe.
    /// </remarks>
    /// <param name="ilName">The IL method name (for example <c>op_Explicit</c>). Must not be null.</param>
    /// <returns>The conversion keywords, or <see langword="null"/> for every other name.</returns>
    internal static string? GetConversionOperatorKeywords(string ilName) => ilName switch
    {
        "op_Implicit" => "implicit operator",
        "op_Explicit" => "explicit operator",
        "op_CheckedExplicit" => "explicit operator checked",
        _ => null,
    };

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="name"/> is the IL name of a conversion
    ///     operator (<c>op_Implicit</c>, <c>op_Explicit</c>, or <c>op_CheckedExplicit</c>).
    /// </summary>
    /// <remarks>
    ///     Conversion operators are the only methods whose XML doc member ID carries a
    ///     <c>~TargetType</c> suffix; both ID builders (<see cref="BuildMethodId"/>, which
    ///     <see cref="BuildMemberId"/> delegates to for methods, and
    ///     <c>DotNetGenerator.BuildMethodIdFromReference</c>) use this test so their IDs always agree.
    ///     Pure and thread-safe.
    /// </remarks>
    /// <param name="name">The IL method name. Must not be null.</param>
    /// <returns><see langword="true"/> for a conversion operator name; otherwise <see langword="false"/>.</returns>
    internal static bool IsConversionOperatorName(string name) => GetConversionOperatorKeywords(name) != null;

    /// <summary>
    ///     Maps an IL operator method name (e.g. <c>op_Addition</c>) to its C# source-level
    ///     symbol (e.g. <c>+</c>). Returns the IL name unchanged when no mapping is defined.
    /// </summary>
    /// <remarks>
    ///     Covers every C# operator name: the classic operators, the C# 11 checked operators
    ///     (rendered with the <c>checked</c> keyword, e.g. <c>checked +</c>) and unsigned right shift
    ///     (<c>&gt;&gt;&gt;</c>), and the C# 14 instance compound-assignment, increment, and decrement
    ///     operators (e.g. <c>+=</c>, <c>checked ++</c>). Conversion operators are named by
    ///     <see cref="GetConversionOperatorKeywords"/> instead. Names with no C# syntax (the
    ///     Visual Basic-only <c>op_Concatenate</c>, <c>op_Exponent</c>, <c>op_IntegerDivision</c>,
    ///     <c>op_Like</c>, and similar) are deliberately left unmapped, so callers can tell them apart
    ///     from C# operators. Pure and thread-safe.
    /// </remarks>
    /// <param name="ilName">The IL operator method name.</param>
    /// <returns>The C# symbol string, or <paramref name="ilName"/> when unmapped.</returns>
    internal static string GetOperatorSymbol(string ilName) => ilName switch
    {
        // Classic static operators
        "op_Addition" => "+",
        "op_Subtraction" => "-",
        "op_Multiply" => "*",
        "op_Division" => "/",
        "op_Modulus" => "%",
        "op_BitwiseAnd" => "&",
        "op_BitwiseOr" => "|",
        "op_ExclusiveOr" => "^",
        "op_LeftShift" => "<<",
        "op_RightShift" => ">>",
        "op_Equality" => "==",
        "op_Inequality" => "!=",
        "op_LessThan" => "<",
        "op_GreaterThan" => ">",
        "op_LessThanOrEqual" => "<=",
        "op_GreaterThanOrEqual" => ">=",
        "op_UnaryNegation" => "-",
        "op_UnaryPlus" => "+",
        "op_Increment" => "++",
        "op_Decrement" => "--",
        "op_OnesComplement" => "~",
        "op_LogicalNot" => "!",
        "op_True" => "true",
        "op_False" => "false",

        // C# 11 unsigned right shift and checked static operators
        "op_UnsignedRightShift" => ">>>",
        "op_CheckedAddition" => "checked +",
        "op_CheckedSubtraction" => "checked -",
        "op_CheckedMultiply" => "checked *",
        "op_CheckedDivision" => "checked /",
        "op_CheckedUnaryNegation" => "checked -",
        "op_CheckedIncrement" => "checked ++",
        "op_CheckedDecrement" => "checked --",

        // C# 14 instance compound-assignment, increment, and decrement operators
        "op_AdditionAssignment" => "+=",
        "op_SubtractionAssignment" => "-=",
        "op_MultiplicationAssignment" => "*=",
        "op_DivisionAssignment" => "/=",
        "op_ModulusAssignment" => "%=",
        "op_BitwiseAndAssignment" => "&=",
        "op_BitwiseOrAssignment" => "|=",
        "op_ExclusiveOrAssignment" => "^=",
        "op_LeftShiftAssignment" => "<<=",
        "op_RightShiftAssignment" => ">>=",
        "op_UnsignedRightShiftAssignment" => ">>>=",
        "op_IncrementAssignment" => "++",
        "op_DecrementAssignment" => "--",
        "op_CheckedAdditionAssignment" => "checked +=",
        "op_CheckedSubtractionAssignment" => "checked -=",
        "op_CheckedMultiplicationAssignment" => "checked *=",
        "op_CheckedDivisionAssignment" => "checked /=",
        "op_CheckedIncrementAssignment" => "checked ++",
        "op_CheckedDecrementAssignment" => "checked --",

        _ => ilName,
    };

    /// <summary>Builds a C# operator declaration signature for an operator method.</summary>
    /// <remarks>
    ///     Static operators render the <c>static</c> modifier, followed by <c>abstract</c> or
    ///     <c>virtual</c> for a C# 11 static abstract or static virtual interface operator
    ///     (<c>public static abstract TSelf operator +(TSelf left, TSelf right)</c>). The C# 14 instance operators
    ///     (compound assignment such as <c>+=</c>, and instance <c>++</c>/<c>--</c>) are instance
    ///     methods, so they render no <c>static</c> but the method's inheritance modifiers
    ///     (<see cref="GetInheritanceModifiers"/>), exactly as the declaration spells them. An explicit
    ///     implementation of an interface operator has no accessibility or inheritance modifiers and
    ///     names its interface before the <c>operator</c> keyword
    ///     (<c>static V IAdditionOperators&lt;V, V, V&gt;.operator checked +(V left, V right)</c>,
    ///     <c>static implicit IConv&lt;C&gt;.operator C(int value)</c>).
    /// </remarks>
    /// <param name="method">The operator method. Must satisfy <see cref="IsOperator"/>.</param>
    /// <param name="contextNamespace">Used to simplify type names in parameters and return type.</param>
    /// <returns>
    ///     For conversion operators: <c>public static implicit operator T(U v)</c> (or
    ///     <c>explicit operator</c>, <c>explicit operator checked</c>).
    ///     For static operators: <c>public static T operator +(T left, T right)</c>.
    ///     For instance operators: <c>public void operator +=(T value)</c>.
    ///     For explicit implementations, no accessibility and the interface before <c>operator</c>:
    ///     <c>static T IFoo&lt;T&gt;.operator +(T left, T right)</c> or
    ///     <c>static implicit IConv&lt;T&gt;.operator T(U v)</c>.
    /// </returns>
    internal static string BuildOperatorSignature(MethodDefinition method, string contextNamespace)
    {
        var returnType = TypeNameSimplifier.Simplify(
            method.ReturnType,
            contextNamespace,
            CreateNullability(method.MethodReturnType.CustomAttributes, method));
        var parameters = string.Join(", ", method.Parameters.Select(p =>
            FormatParameter(p, method, contextNamespace, includeName: true, includeDefault: true, includeAttributes: true)));
        var simpleName = GetSimpleMemberName(method);

        // An explicit implementation has no accessibility or inheritance modifiers in C#, and names
        // its interface before the operator keyword
        var explicitInterface = GetExplicitInterfaceDisplayName(method);
        var accessibility = explicitInterface == null ? GetAccessibilityKeyword(method) + " " : string.Empty;
        var interfacePrefix = explicitInterface == null ? string.Empty : explicitInterface + ".";

        // A static abstract or static virtual interface operator (C# 11) shows its modifier after static
        var staticModifiers = explicitInterface == null ? "static" + GetInheritanceModifiers(method) : "static";

        // Conversion operators put the target type where the operator symbol would go
        var conversionKeywords = SplitConversionOperatorKeywords(simpleName);
        if (conversionKeywords != null)
        {
            return $"{accessibility}{staticModifiers} {conversionKeywords.Value.Direction} {interfacePrefix}{conversionKeywords.Value.Operator} {returnType}({parameters})";
        }

        // Instance operators (C# 14) carry inheritance modifiers instead of static
        var modifiers = method.IsStatic ? staticModifiers + " " : ExplicitOrInheritanceModifiers(method, explicitInterface);
        return $"{accessibility}{modifiers}{returnType} {interfacePrefix}operator {GetOperatorSymbol(simpleName)}({parameters})";
    }

    /// <summary>
    ///     Returns the inheritance modifiers of an instance member followed by a space, or nothing for
    ///     an explicit interface implementation, which C# declares without modifiers.
    /// </summary>
    /// <param name="method">The member's method or accessor.</param>
    /// <param name="explicitInterface">The explicit interface display name, or <see langword="null"/>.</param>
    /// <returns>The modifier text with a trailing space, or <see cref="string.Empty"/>.</returns>
    private static string ExplicitOrInheritanceModifiers(MethodDefinition? method, string? explicitInterface)
    {
        var modifiers = explicitInterface == null ? GetInheritanceModifiers(method) : string.Empty;
        return modifiers.Length == 0 ? string.Empty : modifiers.TrimStart() + " ";
    }

    /// <summary>
    ///     Returns the readable word that stands for an operator in its anchor
    ///     (<c>plus</c>, <c>multiply</c>, <c>checked-plus</c>, <c>plus-assign</c>), so operators that
    ///     differ only in their symbol get distinct anchors.
    /// </summary>
    /// <remarks>
    ///     A heading anchor drops every symbol, so <c>operator +(V, V)</c> and <c>operator *(V, V)</c>
    ///     would otherwise share one anchor. Every C# operator name maps to its own token: unary and
    ///     binary forms (<c>negate</c>/<c>minus</c>, <c>unary-plus</c>/<c>plus</c>) and the static and
    ///     C# 14 instance increment and decrement (<c>increment</c>/<c>increment-assign</c>) differ.
    ///     Any other name (a Visual Basic-only operator) maps to its lower-case name without
    ///     <c>op_</c>. Conversions are named by their heading text instead (see
    ///     <see cref="BuildOperatorAnchorText"/>). Pure and thread-safe.
    /// </remarks>
    /// <param name="ilName">The simple IL operator name, for example <c>op_Addition</c>.</param>
    /// <returns>The anchor token.</returns>
    internal static string GetOperatorAnchorToken(string ilName) => ilName switch
    {
        // Classic static operators
        "op_Addition" => "plus",
        "op_Subtraction" => "minus",
        "op_Multiply" => "multiply",
        "op_Division" => "divide",
        "op_Modulus" => "modulus",
        "op_BitwiseAnd" => "bitwise-and",
        "op_BitwiseOr" => "bitwise-or",
        "op_ExclusiveOr" => "xor",
        "op_LeftShift" => "left-shift",
        "op_RightShift" => "right-shift",
        "op_Equality" => "equals",
        "op_Inequality" => "not-equals",
        "op_LessThan" => "less-than",
        "op_GreaterThan" => "greater-than",
        "op_LessThanOrEqual" => "less-than-or-equal",
        "op_GreaterThanOrEqual" => "greater-than-or-equal",
        "op_UnaryNegation" => "negate",
        "op_UnaryPlus" => "unary-plus",
        "op_Increment" => "increment",
        "op_Decrement" => "decrement",
        "op_OnesComplement" => "complement",
        "op_LogicalNot" => "not",
        "op_True" => "true",
        "op_False" => "false",

        // C# 11 unsigned right shift and checked static operators
        "op_UnsignedRightShift" => "unsigned-right-shift",
        "op_CheckedAddition" => "checked-plus",
        "op_CheckedSubtraction" => "checked-minus",
        "op_CheckedMultiply" => "checked-multiply",
        "op_CheckedDivision" => "checked-divide",
        "op_CheckedUnaryNegation" => "checked-negate",
        "op_CheckedIncrement" => "checked-increment",
        "op_CheckedDecrement" => "checked-decrement",

        // C# 14 instance compound-assignment, increment, and decrement operators
        "op_AdditionAssignment" => "plus-assign",
        "op_SubtractionAssignment" => "minus-assign",
        "op_MultiplicationAssignment" => "multiply-assign",
        "op_DivisionAssignment" => "divide-assign",
        "op_ModulusAssignment" => "modulus-assign",
        "op_BitwiseAndAssignment" => "bitwise-and-assign",
        "op_BitwiseOrAssignment" => "bitwise-or-assign",
        "op_ExclusiveOrAssignment" => "xor-assign",
        "op_LeftShiftAssignment" => "left-shift-assign",
        "op_RightShiftAssignment" => "right-shift-assign",
        "op_UnsignedRightShiftAssignment" => "unsigned-right-shift-assign",
        "op_IncrementAssignment" => "increment-assign",
        "op_DecrementAssignment" => "decrement-assign",
        "op_CheckedAdditionAssignment" => "checked-plus-assign",
        "op_CheckedSubtractionAssignment" => "checked-minus-assign",
        "op_CheckedMultiplicationAssignment" => "checked-multiply-assign",
        "op_CheckedDivisionAssignment" => "checked-divide-assign",
        "op_CheckedIncrementAssignment" => "checked-increment-assign",
        "op_CheckedDecrementAssignment" => "checked-decrement-assign",

        _ => (ilName.StartsWith("op_", StringComparison.Ordinal) ? ilName[3..] : ilName).ToLowerInvariant(),
    };

    /// <summary>
    ///     Builds the text an operator's anchor is made from: the explicit interface (if any), the word
    ///     <c>operator</c>, the operator's token (<see cref="GetOperatorAnchorToken"/>), and the
    ///     parameter types, separated by spaces (<c>operator plus Vector, Vector</c>).
    /// </summary>
    /// <remarks>
    ///     A conversion is spelled like its heading with spaces instead of punctuation
    ///     (<c>implicit operator double Money</c>, and <c>implicit IConv&lt;C&gt; operator C int</c> for an
    ///     explicit implementation). The anchor is the heading slug of this text
    ///     (<c>operator-plus-vector-vector</c>), so it reads like the heading and names the operator.
    ///     Two operators that differ only in punctuation of their parameter types (<c>int</c> and
    ///     <c>int[]</c>) still share the text; the page numbers such repeats.
    /// </remarks>
    /// <param name="method">The operator method. Must satisfy <see cref="IsOperator"/>.</param>
    /// <returns>The anchor text, not yet slugged.</returns>
    internal static string BuildOperatorAnchorText(MethodDefinition method)
    {
        var simpleName = GetSimpleMemberName(method);
        var explicitInterface = GetExplicitInterfaceDisplayName(method);
        var interfacePrefix = explicitInterface == null ? string.Empty : explicitInterface + " ";
        var conversionKeywords = SplitConversionOperatorKeywords(simpleName);
        var name = conversionKeywords == null
            ? $"{interfacePrefix}operator {GetOperatorAnchorToken(simpleName)}"
            : $"{conversionKeywords.Value.Direction} {interfacePrefix}{conversionKeywords.Value.Operator} {TypeNameSimplifier.Simplify(method.ReturnType, method.DeclaringType.Namespace, CreateNullability(method.MethodReturnType.CustomAttributes, method))}";
        var parameters = BuildParameterTypeList(method);
        return parameters.Length == 0 ? name : $"{name} {parameters}";
    }

    // =========================================================================
    // Nullable / compiler attribute helpers
    // =========================================================================

    /// <summary>
    ///     Creates a <see cref="NullabilityCursor"/> for a member's primary type (return type,
    ///     property type, field type, or event type).
    /// </summary>
    /// <param name="member">The member whose primary type's nullability to read.</param>
    /// <returns>A new cursor positioned at the outermost type.</returns>
    internal static NullabilityCursor CreateMemberTypeNullability(IMemberDefinition member) => member switch
    {
        MethodDefinition m => CreateNullability(m.MethodReturnType.CustomAttributes, m),
        PropertyDefinition p => CreateNullability(p.CustomAttributes, p),
        FieldDefinition f => CreateNullability(f.CustomAttributes, f),
        EventDefinition e => CreateNullability(e.CustomAttributes, e),
        _ => NullabilityCursor.ForOutermostFlag(false),
    };

    /// <summary>
    ///     Creates a <see cref="NullabilityCursor"/> for a type position owned by <paramref name="owner"/>,
    ///     combining the position's own <c>NullableAttribute</c> with the inherited
    ///     <c>NullableContext</c>.
    /// </summary>
    /// <param name="attributes">The attributes carrying the position's <c>NullableAttribute</c> (the member,
    /// its return parameter, or the parameter).</param>
    /// <param name="owner">The member that owns the type position.</param>
    /// <returns>A new cursor positioned at the outermost type.</returns>
    internal static NullabilityCursor CreateNullability(IEnumerable<CustomAttribute> attributes, IMemberDefinition owner) =>
        NullabilityCursor.ForAttributes(attributes, ResolveNullableContext(owner));

    /// <summary>
    ///     Resolves the inherited <c>NullableContext</c> byte for <paramref name="owner"/>: the method's
    ///     own attribute (methods only), then the declaring type, each enclosing type, and finally the
    ///     module and assembly (defensively), defaulting to 0 (oblivious).
    /// </summary>
    /// <param name="owner">The member whose context to resolve.</param>
    /// <returns>The context byte: 0 oblivious, 1 not annotated, 2 annotated.</returns>
    internal static byte ResolveNullableContext(IMemberDefinition owner)
    {
        if (owner is MethodDefinition method && TryGetNullableContext(method.CustomAttributes, out var methodContext))
        {
            return methodContext;
        }

        for (var type = owner as TypeDefinition ?? owner.DeclaringType; type != null; type = type.DeclaringType)
        {
            if (TryGetNullableContext(type.CustomAttributes, out var typeContext))
            {
                return typeContext;
            }
        }

        var module = (owner as TypeDefinition ?? owner.DeclaringType)?.Module;
        if (module != null)
        {
            if (TryGetNullableContext(module.CustomAttributes, out var moduleContext))
            {
                return moduleContext;
            }

            if (module.Assembly != null && TryGetNullableContext(module.Assembly.CustomAttributes, out var assemblyContext))
            {
                return assemblyContext;
            }
        }

        return 0;
    }

    /// <summary>Reads a <c>NullableContextAttribute</c> byte from <paramref name="attributes"/>.</summary>
    /// <param name="attributes">The attributes to search.</param>
    /// <param name="context">The context byte when found.</param>
    /// <returns><see langword="true"/> when the attribute is present.</returns>
    private static bool TryGetNullableContext(IEnumerable<CustomAttribute> attributes, out byte context)
    {
        var attribute = attributes.FirstOrDefault(
            a => a.AttributeType.FullName == "System.Runtime.CompilerServices.NullableContextAttribute");
        if (attribute != null && attribute.ConstructorArguments.Count > 0 && attribute.ConstructorArguments[0].Value is byte b)
        {
            context = b;
            return true;
        }

        context = 0;
        return false;
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="method"/> is an extension method
    ///     (static and carries <c>ExtensionAttribute</c>).
    /// </summary>
    /// <param name="method">The method definition to inspect.</param>
    /// <returns><c>true</c> when the method is an extension method.</returns>
    internal static bool IsExtensionMethod(MethodDefinition method) =>
        method.IsStatic && method.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == "System.Runtime.CompilerServices.ExtensionAttribute");

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="provider"/> carries a
    ///     <c>CompilerGeneratedAttribute</c>, indicating it was synthesized by the compiler.
    /// </summary>
    /// <param name="provider">The metadata element to inspect.</param>
    /// <returns><c>true</c> when the element is compiler-generated.</returns>
    internal static bool IsCompilerGenerated(ICustomAttributeProvider provider) =>
        provider.CustomAttributes.Any(a =>
            a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="type"/> was synthesized by the compiler or the
    ///     build tooling rather than written by the developer, so it must never be documented.
    /// </summary>
    /// <remarks>
    ///     A type qualifies when its name contains angle brackets (closures, state machines,
    ///     cached-lambda classes such as <c>&lt;&gt;c</c>), when it carries
    ///     <c>CompilerGeneratedAttribute</c>, when it is a tool-generated program entry point
    ///     (see <see cref="IsToolGeneratedEntryPoint"/>), or when it has the structure of a C# 14 extension
    ///     grouping or marker type (see <see cref="DotNetExtensionBlocks.IsExtensionArtifact"/>), whose members
    ///     are documented on the static class instead.
    /// </remarks>
    /// <param name="type">The type definition to inspect.</param>
    /// <returns><c>true</c> when the type is compiler- or tool-generated.</returns>
    internal static bool IsCompilerGenerated(TypeDefinition type) =>
        type.Name.Contains('<') || type.Name.Contains('>') ||
        IsCompilerGenerated((ICustomAttributeProvider)type) ||
        IsToolGeneratedEntryPoint(type) ||
        DotNetExtensionBlocks.IsExtensionArtifact(type);

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="type"/> declares its module's entry point and was
    ///     generated by the build tooling rather than written by the developer.
    /// </summary>
    /// <remarks>
    ///     Test projects receive an SDK-generated entry point: Microsoft.NET.Test.Sdk compiles an
    ///     internal <c>AutoGeneratedProgram</c> class into the global namespace of every test
    ///     assembly. That class carries only <c>ExcludeFromCodeCoverageAttribute</c> — neither
    ///     <c>CompilerGeneratedAttribute</c> nor <c>GeneratedCodeAttribute</c> — so it cannot be
    ///     recognized by its attributes alone, and <c>ExcludeFromCodeCoverageAttribute</c> is too
    ///     common on hand-written types to serve as a signal. The rule is therefore restricted to
    ///     the one type that holds the module entry point, which every assembly has at most once,
    ///     and accepts it when either:
    ///     <list type="bullet">
    ///         <item>it is the top-level <c>AutoGeneratedProgram</c> class in the global namespace
    ///         (the fixed name and location the Test SDK uses), or</item>
    ///         <item>it carries <c>GeneratedCodeAttribute</c> (the standard marker for tool-generated
    ///         source, used by other entry-point generators).</item>
    ///     </list>
    ///     A developer's own <c>Program</c> class, any other type in the assembly, and every type of a
    ///     library (which has no entry point) are never matched. Pure and thread-safe.
    /// </remarks>
    /// <param name="type">The type definition to inspect.</param>
    /// <returns><c>true</c> when the type is a tool-generated entry-point type.</returns>
    internal static bool IsToolGeneratedEntryPoint(TypeDefinition type)
    {
        // Only the single type declaring the module entry point can be a generated entry point
        var entryPoint = type.Module?.EntryPoint;
        if (entryPoint == null || !ReferenceEquals(entryPoint.DeclaringType, type))
        {
            return false;
        }

        // Accept the Test SDK's well-known global-namespace program, or any tool-marked entry point
        var isTestSdkProgram = !type.IsNested &&
                               string.IsNullOrEmpty(type.Namespace) &&
                               type.Name == TestSdkEntryPointTypeName;
        return isTestSdkProgram || IsGeneratedCode(type);
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="provider"/> carries a
    ///     <c>System.CodeDom.Compiler.GeneratedCodeAttribute</c>, indicating it was produced by a
    ///     source generator (e.g. the <c>[GeneratedRegex]</c> partial-method generator) rather than
    ///     hand-written.
    /// </summary>
    /// <remarks>
    ///     Unlike <see cref="IsCompilerGenerated(ICustomAttributeProvider)"/>, source-generator
    ///     output carries <c>GeneratedCodeAttribute</c>, not <c>CompilerGeneratedAttribute</c>, and
    ///     is a real, user-visible, callable API member rather than an internal implementation
    ///     detail — so it is not filtered out of enumeration the way compiler-generated members are.
    ///     It is used instead to relax the documentation-coverage check: the regex source generator
    ///     attaches its own <c>&lt;remarks&gt;</c> (a plain-language explanation of the pattern) to
    ///     the generated partial-method implementation, which silently replaces any hand-written
    ///     <c>&lt;summary&gt;</c> written on the partial method's defining declaration in the
    ///     compiled XML documentation — so a <c>&lt;remarks&gt;</c> is accepted as documentation for
    ///     these members instead of requiring a <c>&lt;summary&gt;</c>.
    /// </remarks>
    /// <param name="provider">The metadata element to inspect.</param>
    /// <returns><c>true</c> when the element carries <c>GeneratedCodeAttribute</c>.</returns>
    internal static bool IsGeneratedCode(ICustomAttributeProvider provider) =>
        provider.CustomAttributes.Any(a =>
            a.AttributeType.FullName == "System.CodeDom.Compiler.GeneratedCodeAttribute");

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="method"/> is the compiler-synthesized implicit
    ///     parameterless constructor the C# compiler emits for a type that declares no constructor
    ///     of its own.
    /// </summary>
    /// <remarks>
    ///     Unlike other compiler-generated members, the implicit default constructor does not carry
    ///     <c>CompilerGeneratedAttribute</c>, and its IL body can be identical to an explicit, empty
    ///     parameterless constructor, so neither
    ///     <see cref="IsCompilerGenerated(ICustomAttributeProvider)"/> nor a plain IL-shape check can
    ///     distinguish the two. The available signal is debug-symbol sequence points. Field and
    ///     auto-property initializers (e.g. <c>public string Host { get; } = "x";</c>) run inside
    ///     every constructor, implicit or explicit, and each contributes one sequence point spanning
    ///     the whole initializer, at the initializer's source location. Whatever the initializer
    ///     expression is (a <c>switch</c> expression, a lambda, <c>?:</c>, <c>??</c>, a collection
    ///     expression), every extra point it emits lies inside that span in the same document, and
    ///     lambda bodies move to separate methods. So the outermost visible points of an implicit
    ///     constructor are its visible initializers, and the IL between one outermost point and the
    ///     next contains at least one store to a field of the declaring type (<c>stfld</c>, or
    ///     <c>ldflda</c> for the <c>initobj</c> a Debug build emits for <c>= default</c>): its own
    ///     store, plus the store of any initializer under <c>#line hidden</c> next to it, and any
    ///     store an object initializer makes to another instance of the same type. A
    ///     hand-written class constructor with a visible signature adds an outermost point of its
    ///     own for its signature and base or <c>this</c> call, and its body's braces or expression
    ///     add more after that call. The call's range stores no field of the type unless an
    ///     argument's object initializer sets one on another instance (the arguments cannot
    ///     reference <c>this</c>), and even then the body's points follow that store. The method
    ///     therefore partitions the IL at the outermost visible points (the first range starting
    ///     at offset 0) and accepts the constructor only when every range holds at least one store
    ///     and no sequence point follows the last store.
    ///     That last condition rejects a constructor wholly under <c>#line hidden</c> in a type
    ///     with visible initializers, whose hidden base-call and brace points follow the last
    ///     store; hidden points between initializers (such as the closure allocation for a pattern
    ///     variable that a lambda captures) are allowed. A constructor with no visible point is
    ///     accepted only when it has no sequence points at all, which is the case for the implicit
    ///     constructor of a type whose instance initializers are all under <c>#line hidden</c>.
    ///     <para>
    ///     Before any of the sequence-point checks, the IL must call a constructor of the base
    ///     class, and every own-field store must come before that call: C# runs field initializers
    ///     before the base call and a constructor body after it, and the implicit constructor has
    ///     no body. This rejects a constructor that chains with <c>: this(...)</c> (it never calls
    ///     the base constructor) and a hand-written body that stores a field even when
    ///     <c>#line hidden</c> hides the signature and base call, where the hidden base-call point
    ///     would otherwise join the previous initializer's range. It is also why a range may hold
    ///     several stores: a hand-written statement that stores several fields runs after the base
    ///     call.
    ///     </para>
    ///     <para>
    ///     A struct or record struct is always rejected: C# never synthesizes its parameterless
    ///     constructor, and a struct constructor makes no base call, so a hand-written
    ///     <c>public S() => X = 1;</c> would otherwise look like one initializer. This requires debug
    ///     information (a portable, embedded, or Windows PDB) to have been loaded for the module
    ///     (see <c>DotNetGenerator</c>'s use of <c>ReaderParameters.ReadSymbols</c>); when no symbols
    ///     are available, <see cref="ModuleDefinition.HasSymbols"/> is <see langword="false"/> and
    ///     this method conservatively returns <see langword="false"/>, since every method in an
    ///     unsymbolized module reports zero sequence points. A bodyless method (a reference-assembly
    ///     stub or an <c>extern</c> constructor) is never classified as implicit, because the
    ///     compiler-synthesized constructor always has an IL body.
    ///     </para>
    ///     <para>
    ///     Known limitation: a hand-written constructor is accepted only when it is entirely under
    ///     <c>#line hidden</c> in a class or record with no visible instance field or property
    ///     initializers, calls a base class constructor (implicitly or with <c>: base(...)</c>),
    ///     and its body directly writes, or takes the address of, no instance field declared by
    ///     its own type (taking an address includes calling a method on a struct-typed field or
    ///     passing the field by <c>ref</c>; writes to static or inherited fields, or made through a
    ///     property setter, a called method or a lambda, do not count). In IL terms, no
    ///     <c>stfld</c> or <c>ldflda</c> of an instance field of the declaring type follows the
    ///     base call; a static field store is not counted, and the separate methods of lambdas and
    ///     called methods are not scanned. Such a constructor has no sequence points, exactly like
    ///     an implicit constructor. A parameterless primary constructor (<c>class Foo()</c>) is
    ///     written in source and is classified as hand-written.
    ///     </para>
    ///     <para>
    ///     Consumed by <c>DocumentationCoverageChecker</c> (to exempt the constructor from
    ///     <c>--enforce-docs</c>) and by <see cref="GetMemberSummary"/> (to describe it with a
    ///     standard sentence instead of the no-description placeholder); sharing one predicate keeps
    ///     the two decisions identical. Pure apart from resolving field declaring types; never
    ///     throws for an unresolvable external field.
    ///     </para>
    /// </remarks>
    /// <param name="method">The constructor method definition to inspect.</param>
    /// <returns>
    ///     <c>true</c> when <paramref name="method"/> is an instance, parameterless constructor of a
    ///     class or record believed to be the compiler-synthesized implicit default constructor.
    /// </returns>
    internal static bool IsImplicitDefaultConstructor(MethodDefinition method)
    {
        if (method.Name != ConstructorMethodName || method.IsStatic || method.HasParameters)
        {
            return false;
        }

        if (method.DeclaringType.IsValueType)
        {
            // C# never synthesizes a parameterless constructor for a struct or record struct
            // (one in metadata was always written in source), and a struct constructor makes no
            // base call, so it lacks the zero-store base-call sequence point that rejects a
            // hand-written class constructor below
            return false;
        }

        if (method.DeclaringType.Module is not { HasSymbols: true })
        {
            return false;
        }

        if (!method.HasBody)
        {
            // A compiler-synthesized implicit default constructor always has an IL body (at
            // minimum, a call to the base class constructor), so a bodyless method - e.g. a
            // metadata-only/reference-assembly stub, or an `extern`/P/Invoke-declared
            // constructor - can never be one, regardless of how many sequence points it reports.
            return false;
        }

        // Collect every sequence point in IL order, and the offsets of the instructions that
        // initialize a field of the declaring type
        var allPoints = method.DebugInformation?.SequencePoints
            .OrderBy(point => point.Offset)
            .ToList() ?? [];
        var visiblePoints = allPoints.Where(point => !point.IsHidden).ToList();
        var initializationOffsets = GetFieldInitializationOffsets(method);

        // The implicit constructor runs every field initializer and then calls the base class
        // constructor, and nothing else. A constructor that never calls the base constructor
        // (one chaining with `: this(...)`) is hand-written, and so is one that stores an own
        // field after that call, which only a hand-written body can do. This holds whatever
        // `#line` directives hide
        var baseCallOffset = GetBaseConstructorCallOffset(method);
        if (baseCallOffset is not int callOffset ||
            initializationOffsets.Exists(offset => offset > callOffset))
        {
            return false;
        }

        // With no visible point there is nothing to map to initializers. A constructor with no
        // sequence points at all is the implicit one of a type whose initializers (if any) are
        // all under `#line hidden`; the base-call rule above has already rejected one that
        // stores an own field after the base call
        if (visiblePoints.Count == 0)
        {
            return allPoints.Count == 0;
        }

        // Every extra point an initializer emits (switch arms, the switch itself, join
        // duplicates) lies inside the initializer's own span, so the outermost visible points
        // are the initializers of an implicit constructor; a hand-written class constructor with
        // a visible signature adds an outermost point for its base or this call, followed by
        // the points of its body
        var outermostPoints = visiblePoints
            .Where(point => !visiblePoints.Exists(other => !ReferenceEquals(point, other) && IsNestedIn(point, other)))
            .ToList();

        // Partition the IL at the outermost points (the first range starting at offset 0, so
        // leading hidden code belongs to the first initializer) and require each range to hold
        // at least one own-field store. A range can hold several: the store of an initializer
        // under `#line hidden` joins the neighboring visible initializer's range, and an object
        // initializer can set a field of another instance of the type. Several stores cannot
        // be a hand-written body, because the base-call rule above puts every store before the
        // base call
        for (var index = 0; index < outermostPoints.Count; index++)
        {
            var rangeStart = index == 0 ? 0 : outermostPoints[index].Offset;
            var rangeEnd = index + 1 < outermostPoints.Count
                ? outermostPoints[index + 1].Offset
                : int.MaxValue;

            if (!HasInitializationInRange(rangeStart, rangeEnd, initializationOffsets))
            {
                return false;
            }
        }

        // No sequence point may follow the last initializer: a hand-written constructor under
        // `#line hidden` leaves only hidden base-call and brace points there. Hidden points
        // between initializers are allowed, because one initializer's setup (such as allocating
        // the closure for a pattern variable a lambda captures) can come before the next
        // initializer's own point. Every range above holds a store, so the list is not empty
        var lastInitializationOffset = initializationOffsets[^1];
        return !allPoints.Exists(point => point.Offset > lastInitializationOffset);
    }

    /// <summary>
    ///     Returns the IL offsets of the instructions in <paramref name="method"/> that initialize a
    ///     field declared by the method's own type: a <c>stfld</c>, or a <c>ldflda</c> (the address
    ///     load that precedes the <c>initobj</c> of a <c>= default</c> initializer).
    /// </summary>
    /// <remarks>
    ///     Exists for <see cref="IsImplicitDefaultConstructor"/>, which must find the store of every
    ///     field or property initializer. A Debug build compiles <c>= default</c> on a generic or
    ///     struct-typed field to <c>ldarg.0; ldflda F; initobj T</c>, with no <c>stfld</c>, so
    ///     counting only <c>stfld</c> would miss it. An initializer cannot reference <c>this</c>, so in
    ///     an implicit constructor a <c>ldflda</c> of an own field only appears as such a write. A
    ///     <c>ldflda</c> in a hand-written body (for example, to call a method on a struct-typed
    ///     field) is counted too, so the caller's base-call rule rejects that body. Only instance
    ///     fields are seen, because a static field is written with a different opcode. Fields of a
    ///     generic type are referenced through the generic instance, so they are compared by
    ///     resolved definition (see <see cref="IsFieldOfDeclaringType"/>). Pure; never throws.
    /// </remarks>
    /// <param name="method">The constructor to scan. Must have an IL body.</param>
    /// <returns>The offsets in IL order; empty when the method initializes no own field.</returns>
    private static List<int> GetFieldInitializationOffsets(MethodDefinition method) =>
        method.Body.Instructions
            .Where(instruction =>
                (instruction.OpCode.Code == Code.Stfld || instruction.OpCode.Code == Code.Ldflda) &&
                instruction.Operand is FieldReference field &&
                IsFieldOfDeclaringType(field, method.DeclaringType))
            .Select(instruction => instruction.Offset)
            .ToList();

    /// <summary>
    ///     Returns the IL offset of the first <c>call</c> in <paramref name="method"/> to a
    ///     constructor of the declaring type's base class, or <see langword="null"/> when there is
    ///     none.
    /// </summary>
    /// <remarks>
    ///     Exists for <see cref="IsImplicitDefaultConstructor"/>, which requires every own-field
    ///     store to come before this call. In a class constructor, a <c>call</c> (rather than an
    ///     object creation) of a base class constructor only appears as the base-constructor call on
    ///     <c>this</c>, because the base of a class is never a value type. A <c>: this(...)</c>
    ///     call targets the declaring type itself, so it does not match. The callee's declaring
    ///     type is compared by the full name of its generic type definition (a generic base such as
    ///     <c>Base&lt;T&gt;</c> is referenced through a generic instance on both sides). The names
    ///     are compared instead of resolving the references, so an external base type that was not
    ///     supplied through <c>ReferencePaths</c> cannot make this method throw. Pure; never throws.
    /// </remarks>
    /// <param name="method">The constructor to scan. Must have an IL body.</param>
    /// <returns>The offset of the base-constructor call; <see langword="null"/> when there is none.</returns>
    private static int? GetBaseConstructorCallOffset(MethodDefinition method)
    {
        // System.Object, interfaces, and the <Module> type have no base type, so no constructor
        // of theirs is the implicit one of a class
        if (method.DeclaringType.BaseType is not { } baseType)
        {
            return null;
        }

        var baseTypeName = baseType.GetElementType().FullName;
        return method.Body.Instructions
            .FirstOrDefault(instruction =>
                instruction.OpCode.Code == Code.Call &&
                instruction.Operand is MethodReference { Name: ConstructorMethodName } callee &&
                string.Equals(callee.DeclaringType?.GetElementType().FullName, baseTypeName, StringComparison.Ordinal))
            ?.Offset;
    }

    /// <summary>
    ///     Returns <see langword="true"/> when the IL range from <paramref name="rangeStart"/>
    ///     (inclusive) to <paramref name="rangeEnd"/> (exclusive) holds at least one own-field
    ///     initialization.
    /// </summary>
    /// <remarks>
    ///     Exists for <see cref="IsImplicitDefaultConstructor"/>: each range there starts at an
    ///     outermost sequence point, and the range of a field or property initializer holds its
    ///     store. A range with no store is a hand-written constructor's base call, body, or brace.
    ///     A range can hold more than one store: the store of an initializer under
    ///     <c>#line hidden</c> joins the range of the neighboring visible initializer, and an
    ///     object initializer can set a field of another instance of the same type. A hand-written
    ///     statement that stores several fields (for example <c>(A, B) = (1, 2);</c>) runs after
    ///     the base call and is rejected by the caller's base-call rule. Pure.
    /// </remarks>
    /// <param name="rangeStart">The first IL offset of the range.</param>
    /// <param name="rangeEnd">The IL offset just past the range; <see cref="int.MaxValue"/> for the last range.</param>
    /// <param name="initializationOffsets">The offsets from <see cref="GetFieldInitializationOffsets"/>.</param>
    /// <returns><see langword="true"/> when the range holds at least one store.</returns>
    private static bool HasInitializationInRange(int rangeStart, int rangeEnd, List<int> initializationOffsets) =>
        initializationOffsets.Exists(offset => offset >= rangeStart && offset < rangeEnd);

    /// <summary>
    ///     Returns <see langword="true"/> when the source span of <paramref name="inner"/> lies
    ///     inside the source span of <paramref name="outer"/> in the same document.
    /// </summary>
    /// <remarks>
    ///     Exists for <see cref="IsImplicitDefaultConstructor"/>, to drop the extra points that a
    ///     field initializer emits inside its own span (for example one per <c>switch</c> arm).
    ///     Documents are compared by URL, because the parts of a partial class live in different
    ///     files whose spans must never be compared with each other. Spans are compared by line,
    ///     then column, at both ends. When two points have the same span (a Debug build repeats a
    ///     <c>switch</c> expression's point at its join), the one at the later IL offset counts as
    ///     nested, so exactly one of them stays outermost. Both points must be visible (not
    ///     hidden). Pure.
    /// </remarks>
    /// <param name="inner">The candidate nested point.</param>
    /// <param name="outer">The candidate enclosing point.</param>
    /// <returns><see langword="true"/> when <paramref name="inner"/> is nested in <paramref name="outer"/>.</returns>
    private static bool IsNestedIn(SequencePoint inner, SequencePoint outer)
    {
        // Spans in different documents never nest
        if (!string.Equals(inner.Document?.Url, outer.Document?.Url, StringComparison.Ordinal))
        {
            return false;
        }

        // The outer span must start at or before, and end at or after, the inner span
        var startsWithin = outer.StartLine < inner.StartLine ||
            (outer.StartLine == inner.StartLine && outer.StartColumn <= inner.StartColumn);
        var endsWithin = outer.EndLine > inner.EndLine ||
            (outer.EndLine == inner.EndLine && outer.EndColumn >= inner.EndColumn);
        if (!startsWithin || !endsWithin)
        {
            return false;
        }

        // Identical spans: the later point is the nested duplicate
        var sameSpan = outer.StartLine == inner.StartLine && outer.StartColumn == inner.StartColumn &&
            outer.EndLine == inner.EndLine && outer.EndColumn == inner.EndColumn;
        return !sameSpan || outer.Offset < inner.Offset;
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="field"/> is declared by
    ///     <paramref name="declaringType"/> itself, resolving the field's declaring-type
    ///     reference only when a direct reference-equality check does not already confirm it.
    /// </summary>
    /// <remarks>
    ///     <see cref="MemberReference.Resolve"/> throws <see cref="AssemblyResolutionException"/>
    ///     when the declaring-type reference points at an external assembly that was not supplied
    ///     via <c>ReferencePaths</c> — a supported, deliberately tolerated scenario elsewhere in
    ///     this generator (see <see cref="DotNetGenerator"/>'s base-type resolution). A protected
    ///     field inherited from such an unresolved external base type is a realistic case for a
    ///     parameterless constructor to store, so resolution failures here are caught and treated
    ///     as "not a field of <paramref name="declaringType"/>" rather than allowed to propagate and
    ///     abort documentation-coverage checking.
    /// </remarks>
    /// <param name="field">The field reference targeted by a <c>stfld</c> or <c>ldflda</c> instruction.</param>
    /// <param name="declaringType">The constructor's declaring type.</param>
    /// <returns>
    ///     <c>true</c> when <paramref name="field"/> is declared by <paramref name="declaringType"/>.
    /// </returns>
    private static bool IsFieldOfDeclaringType(FieldReference field, TypeDefinition declaringType)
    {
        if (field.DeclaringType == declaringType)
        {
            return true;
        }

        try
        {
            return field.DeclaringType.Resolve() == declaringType;
        }
        catch (AssemblyResolutionException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="type"/> is a <c>NamespaceDoc</c>
    ///     carrier — an internal static class used to attach XML documentation to a namespace.
    /// </summary>
    /// <param name="type">The type definition to inspect.</param>
    /// <returns><c>true</c> when the type is a namespace documentation carrier.</returns>
    internal static bool IsNamespaceDocCarrier(TypeDefinition type) =>
        type.Name == "NamespaceDoc" && type.IsClass && type.IsAbstract && type.IsSealed && type.IsNotPublic;

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="provider"/> is marked obsolete by an
    ///     <c>ObsoleteAttribute</c> from the source (the compiler's protections of <c>required</c>-members
    ///     constructors and of <c>ref struct</c> types do not count).
    /// </summary>
    /// <remarks>
    ///     The C# compiler keeps older compilers from consuming two kinds of element by marking them
    ///     <c>[Obsolete(message, true)]</c> with a fixed message. Both are the normal way to use the API, so
    ///     they are not obsolete for documentation purposes, and an element whose only
    ///     <c>ObsoleteAttribute</c> is such a compiler marker is reported as not obsolete:
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 An instance constructor of a type with <c>required</c> members carries
    ///                 <c>RequiredMembersObsoleteMessage</c> together with
    ///                 <c>[CompilerFeatureRequired("RequiredMembers")]</c>; see
    ///                 <see cref="IsRequiredMembersConstructorMarker"/>.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 Every <c>ref struct</c> carries <c>RefStructObsoleteMessage</c>; see
    ///                 <see cref="IsRefStructMarker"/>.
    ///             </description>
    ///         </item>
    ///     </list>
    ///     When the source declares its own <c>[Obsolete]</c> the compiler omits its marker (but still adds
    ///     any feature marker), so the user attribute keeps the element obsolete. The one case that cannot
    ///     be told apart is a user attribute with exactly the compiler's message and <c>error: true</c>.
    ///     Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="provider">The metadata element to inspect.</param>
    /// <returns><c>true</c> when the element is marked obsolete.</returns>
    internal static bool IsObsolete(ICustomAttributeProvider provider) =>
        FindSourceObsoleteAttribute(provider) != null;

    /// <summary>
    ///     Returns the <c>ObsoleteAttribute</c> the source applies to <paramref name="provider"/>, or
    ///     <see langword="null"/> when it has none or only a compiler protection marker.
    /// </summary>
    /// <remarks>
    ///     The single place that tells a source <c>[Obsolete]</c> from the compiler's markers (see
    ///     <see cref="IsObsolete"/>), so the obsolete filter and the <c>[Obsolete]</c> line of a signature
    ///     (see <see cref="BuildObsoleteAttributeLine"/>) always agree. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="provider">The metadata element to inspect.</param>
    /// <returns>The source attribute, or <see langword="null"/>.</returns>
    private static CustomAttribute? FindSourceObsoleteAttribute(ICustomAttributeProvider provider)
    {
        var obsoleteAttributes = provider.CustomAttributes
            .Where(a => a.AttributeType.FullName == ObsoleteAttributeFullName)
            .ToList();
        var source = obsoleteAttributes
            .FirstOrDefault(a => !IsRequiredMembersConstructorMarker(provider, a) && !IsRefStructMarker(provider, a));

        // The compiler adds at most one marker, so an element with several ObsoleteAttributes is obsolete
        // even when each has the marker form
        return source ?? (obsoleteAttributes.Count > 1 ? obsoleteAttributes[0] : null);
    }

    /// <summary>
    ///     Builds the <c>[Obsolete]</c> line that precedes the declaration of an obsolete type or member in
    ///     its signature, as in source, or returns an empty string when the element is not obsolete.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         An obsolete element is only documented with <c>--include-obsolete</c>, and its page must then
    ///         say that it is obsolete: the line repeats the source attribute with its arguments
    ///         (<c>[Obsolete]</c>, <c>[Obsolete("Use Next.")]</c>, <c>[Obsolete("Gone.", true)]</c>, plus the
    ///         named <c>DiagnosticId</c> and <c>UrlFormat</c> arguments), each value written as a C# literal
    ///         (see <see cref="FormatConstantValue"/>), so a message with quotes, backslashes, or line breaks
    ///         is escaped as in a C# string literal.
    ///     </para>
    ///     <para>
    ///         The compiler's protection markers on <c>required</c>-members constructors and <c>ref struct</c>
    ///         types are never shown (see <see cref="FindSourceObsoleteAttribute"/>): they are the normal way
    ///         to use the API. Reads only metadata; thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="provider">The type or member being declared.</param>
    /// <returns>The attribute followed by a line feed, or <see cref="string.Empty"/>.</returns>
    internal static string BuildObsoleteAttributeLine(ICustomAttributeProvider provider)
    {
        var obsolete = FindSourceObsoleteAttribute(provider);
        if (obsolete == null)
        {
            return string.Empty;
        }

        // Positional arguments first, then the named properties, as C# requires
        var arguments = obsolete.ConstructorArguments
            .Select(a => FormatConstantValue(a.Value, a.Type))
            .Concat(obsolete.Properties.Select(p => $"{p.Name} = {FormatConstantValue(p.Argument.Value, p.Argument.Type)}"))
            .ToList();
        return arguments.Count == 0 ? "[Obsolete]\n" : $"[Obsolete({string.Join(", ", arguments)})]\n";
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="obsolete"/> is <c>[Obsolete(message, true)]</c>,
    ///     the form of the compiler's protection markers.
    /// </summary>
    /// <param name="obsolete">The <c>ObsoleteAttribute</c> to inspect.</param>
    /// <param name="message">The compiler's fixed message for the marker.</param>
    /// <returns><see langword="true"/> when the attribute has exactly that message and <c>error: true</c>.</returns>
    private static bool IsCompilerObsoleteForm(CustomAttribute obsolete, string message) =>
        obsolete.ConstructorArguments.Count == 2 &&
        obsolete.ConstructorArguments[0].Value is string text &&
        text == message &&
        obsolete.ConstructorArguments[1].Value is true;

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="obsolete"/> is the compiler's
    ///     <c>ref struct</c> protection on a type rather than a source-level <c>[Obsolete]</c>.
    /// </summary>
    /// <remarks>
    ///     Requires a type with <c>IsByRefLikeAttribute</c> (the compiler's mark of a <c>ref struct</c>)
    ///     and the compiler's fixed message with <c>error: true</c>. The compiler also adds
    ///     <c>[CompilerFeatureRequired("RefStructs")]</c> when the target framework defines that attribute,
    ///     which netstandard2.0 does not, so the feature marker is accepted but not required.
    /// </remarks>
    /// <param name="provider">The element that carries <paramref name="obsolete"/>.</param>
    /// <param name="obsolete">An <c>ObsoleteAttribute</c> of the element.</param>
    /// <returns><see langword="true"/> when the attribute is the compiler marker.</returns>
    private static bool IsRefStructMarker(ICustomAttributeProvider provider, CustomAttribute obsolete) =>
        provider is TypeDefinition type &&
        HasAttribute(type, IsByRefLikeAttributeFullName) &&
        IsCompilerObsoleteForm(obsolete, RefStructObsoleteMessage);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="obsolete"/> is the compiler's
    ///     <c>required</c>-members protection on an instance constructor rather than a source-level
    ///     <c>[Obsolete]</c>.
    /// </summary>
    /// <remarks>
    ///     Requires all of: an instance constructor, the compiler's fixed message with
    ///     <c>error: true</c>, and <c>[CompilerFeatureRequired("RequiredMembers")]</c> on the same
    ///     constructor — the message alone would also match a hand-written attribute on any member.
    /// </remarks>
    /// <param name="provider">The element that carries <paramref name="obsolete"/>.</param>
    /// <param name="obsolete">An <c>ObsoleteAttribute</c> of the element.</param>
    /// <returns><see langword="true"/> when the attribute is the compiler marker.</returns>
    private static bool IsRequiredMembersConstructorMarker(ICustomAttributeProvider provider, CustomAttribute obsolete) =>
        provider is MethodDefinition { IsConstructor: true, IsStatic: false } &&
        IsCompilerObsoleteForm(obsolete, RequiredMembersObsoleteMessage) &&
        HasCompilerFeatureRequired(provider, RequiredMembersFeatureName);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="provider"/> carries
    ///     <c>[CompilerFeatureRequired(feature)]</c>, the marker the compiler adds to members that
    ///     older compilers must not consume.
    /// </summary>
    /// <param name="provider">The metadata element to inspect.</param>
    /// <param name="feature">The compiler feature name, for example <c>RequiredMembers</c>.</param>
    /// <returns><see langword="true"/> when the feature marker is present.</returns>
    private static bool HasCompilerFeatureRequired(ICustomAttributeProvider provider, string feature) =>
        provider.CustomAttributes.Any(a =>
            a.AttributeType.FullName == CompilerFeatureRequiredAttributeFullName &&
            a.ConstructorArguments.Count == 1 &&
            a.ConstructorArguments[0].Value is string name &&
            name == feature);

    /// <summary>
    ///     Returns <see langword="true"/> when a property or field is declared <c>required</c>
    ///     (the compiler marks it with <c>RequiredMemberAttribute</c>).
    /// </summary>
    /// <param name="member">The property or field to inspect.</param>
    /// <returns><see langword="true"/> when the member is a required member.</returns>
    private static bool IsRequiredMember(ICustomAttributeProvider member) =>
        HasAttribute(member, RequiredMemberAttributeFullName);

    // =========================================================================
    // Name formatting helpers
    // =========================================================================

    /// <summary>Removes the generic arity suffix (e.g. <c>`1</c>) from a type name.</summary>
    /// <param name="name">The raw type name that may contain a backtick arity suffix.</param>
    /// <returns>The name without the arity suffix.</returns>
    internal static string StripArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick >= 0 ? name.Substring(0, tick) : name;
    }

    /// <summary>
    ///     Converts the IL backtick arity suffix to the brace notation used in generated file names.
    ///     For example, <c>Foo`2</c> becomes <c>Foo{2}</c>; <c>Foo</c> is unchanged.
    /// </summary>
    /// <param name="name">The raw IL type name that may contain a backtick arity suffix.</param>
    /// <returns>The name with the arity in braces.</returns>
    internal static string FlattenArity(string name) => DotNetNames.ArityBraces(name);
}
