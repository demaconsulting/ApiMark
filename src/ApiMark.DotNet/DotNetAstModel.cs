// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Text.RegularExpressions;
using ApiMark.Core;
using Mono.Cecil;

namespace ApiMark.DotNet;

/// <summary>
///     Bundles the per-type-page writing context that is constant across all member
///     pages generated for a single type. Used to reduce parameter counts on the
///     helper methods that emit individual member pages and table rows.
/// </summary>
/// <param name="Factory">Factory for creating per-file Markdown writers.</param>
/// <param name="NamespaceName">Full namespace name of the type being documented.</param>
/// <param name="NamespaceFolderPath">Pre-computed file-system folder path for the namespace.</param>
/// <param name="Type">Type definition whose pages are being generated.</param>
/// <param name="XmlDocs">Documentation index for member-level lookups.</param>
/// <param name="Resolver">Type link resolver for table cell generation.</param>
/// <param name="LinkContext">
///     Cross-reference resolution context for <c>&lt;see cref&gt;</c>/<c>&lt;seealso cref&gt;</c>
///     linking, scoped to this type's own page folder (<see cref="NamespaceFolderPath"/>). Member
///     pages living in a deeper folder derive their own context from this one via a
///     <see langword="with"/> expression overriding <see cref="CrefLinkContext.CurrentFolder"/>.
/// </param>
/// <param name="Visibility">Visibility tier used to hide non-visible property accessors in signatures.</param>
internal sealed record TypePageWriteContext(
    IMarkdownWriterFactory Factory,
    string NamespaceName,
    string NamespaceFolderPath,
    TypeDefinition Type,
    XmlDocReader XmlDocs,
    TypeLinkResolver Resolver,
    CrefLinkContext LinkContext,
    ApiVisibility Visibility = ApiVisibility.All);

/// <summary>
///     Bundles the per-method documentation writing context passed to
///     <see cref="DotNetEmitterGradualDisclosure"/> so that callers do not need to
///     thread six constant parameters through each call site.
/// </summary>
/// <param name="NamespaceName">Namespace of the type that owns the method.</param>
/// <param name="XmlDocs">Documentation index for member-level lookups.</param>
/// <param name="Resolver">Type link resolver for table cell generation.</param>
/// <param name="CurrentFolder">Folder path of the containing Markdown file, relative to the documentation output root.</param>
/// <param name="ExternalTypes">Mutable accumulator for external type references found during table cell generation.</param>
/// <param name="LinkContext">Cross-reference resolution context for <c>&lt;see cref&gt;</c>/<c>&lt;seealso cref&gt;</c> linking, scoped to <see cref="CurrentFolder"/>.</param>
/// <param name="Visibility">Visibility tier used to hide non-visible property accessors in signatures.</param>
internal sealed record MethodDocContext(
    string NamespaceName,
    XmlDocReader XmlDocs,
    TypeLinkResolver Resolver,
    string CurrentFolder,
    ISet<ExternalTypeInfo> ExternalTypes,
    CrefLinkContext LinkContext,
    ApiVisibility Visibility = ApiVisibility.All);

/// <summary>
///     Bundles the namespace-level documentation sourced from a NamespaceDoc carrier
///     class, identifying which carrier's summary, remarks, and example parts win (per
///     the "first non-empty wins" rule) without pre-rendering their text, so callers can
///     re-fetch the text on demand through an optional <see cref="CrefLinkContext"/> and
///     get cross-reference linking in namespace prose the same way type pages do.
/// </summary>
/// <param name="SummaryMemberId">
///     XML-doc identifier of the carrier whose summary should be used, or <c>null</c>
///     when no carrier has a non-empty summary.
/// </param>
/// <param name="RemarksMemberId">
///     XML-doc identifier of the carrier whose remarks should be used, or <c>null</c>
///     when no carrier has non-empty remarks.
/// </param>
/// <param name="ExampleMemberId">
///     XML-doc identifier of the carrier whose example parts should be used, or
///     <c>null</c> when no carrier has a non-empty <c>&lt;example&gt;</c>.
/// </param>
/// <param name="SeeAlsoMemberId">
///     XML-doc identifier of the carrier whose <c>&lt;seealso&gt;</c> references should be used, or
///     <c>null</c> when no carrier has any.
/// </param>
internal sealed record NamespaceDescription(
    string? SummaryMemberId,
    string? RemarksMemberId,
    string? ExampleMemberId,
    string? SeeAlsoMemberId = null)
{
    /// <summary>
    ///     Fetches the namespace summary text, optionally resolving <c>&lt;see cref&gt;</c>
    ///     references to Markdown links via <paramref name="linkContext"/>.
    /// </summary>
    /// <param name="xmlDocs">Documentation index to read the summary from.</param>
    /// <param name="linkContext">
    ///     Optional cross-reference linking context; <c>null</c> produces no links (code spans
    ///     only), while <paramref name="xmlDocs"/> still labels method <c>cref</c>s from the
    ///     documented assembly's metadata when it was built with a <see cref="CrefTargetResolver"/>.
    /// </param>
    /// <returns>The summary text, or <c>null</c> when no carrier supplied one.</returns>
    internal string? GetSummary(XmlDocReader xmlDocs, CrefLinkContext? linkContext = null) =>
        SummaryMemberId is { } id ? xmlDocs.GetSummary(id, linkContext) : null;

    /// <summary>
    ///     Fetches the namespace remarks text, optionally resolving <c>&lt;see cref&gt;</c>
    ///     references to Markdown links via <paramref name="linkContext"/>.
    /// </summary>
    /// <param name="xmlDocs">Documentation index to read the remarks from.</param>
    /// <param name="linkContext">
    ///     Optional cross-reference linking context; <c>null</c> produces no links (code spans
    ///     only), while <paramref name="xmlDocs"/> still labels method <c>cref</c>s from the
    ///     documented assembly's metadata when it was built with a <see cref="CrefTargetResolver"/>.
    /// </param>
    /// <returns>The remarks text, or <c>null</c> when no carrier supplied any.</returns>
    internal string? GetRemarks(XmlDocReader xmlDocs, CrefLinkContext? linkContext = null) =>
        RemarksMemberId is { } id ? xmlDocs.GetRemarks(id, linkContext) : null;

    /// <summary>
    ///     Fetches the namespace's structured example parts, optionally resolving
    ///     <c>&lt;see cref&gt;</c> references to Markdown links via <paramref name="linkContext"/>.
    /// </summary>
    /// <param name="xmlDocs">Documentation index to read the example parts from.</param>
    /// <param name="linkContext">
    ///     Optional cross-reference linking context; <c>null</c> produces no links (code spans
    ///     only), while <paramref name="xmlDocs"/> still labels method <c>cref</c>s from the
    ///     documented assembly's metadata when it was built with a <see cref="CrefTargetResolver"/>.
    /// </param>
    /// <returns>
    ///     The example parts as (IsCode, Content, Language) triples, or empty when no carrier
    ///     supplied an example. Prose parts carry an empty <c>Language</c>.
    /// </returns>
    internal IReadOnlyList<(bool IsCode, string Content, string Language)> GetExampleParts(XmlDocReader xmlDocs, CrefLinkContext? linkContext = null) =>
        ExampleMemberId is { } id ? xmlDocs.GetExampleBlocks(id, linkContext) : [];

    /// <summary>
    ///     Fetches the namespace's rendered <c>&lt;seealso&gt;</c> references, optionally resolving
    ///     <c>cref</c> references to Markdown links via <paramref name="linkContext"/>.
    /// </summary>
    /// <param name="xmlDocs">Documentation index to read the references from.</param>
    /// <param name="linkContext">Optional cross-reference linking context; <c>null</c> produces no links.</param>
    /// <returns>The references, or empty when no carrier supplied any.</returns>
    internal IReadOnlyList<string> GetSeeAlso(XmlDocReader xmlDocs, CrefLinkContext? linkContext = null) =>
        SeeAlsoMemberId is { } id ? xmlDocs.GetSeeAlso(id, linkContext) : [];
}

/// <summary>
///     Bundles the per-assembly namespace documentation context that is constant
///     across all namespace page writes in a single generation run.
/// </summary>
/// <param name="AllNamespaces">All namespace names present in the assembly, in ordinal order.</param>
/// <param name="ByNamespace">Visible types grouped by their namespace name.</param>
/// <param name="RootNamespaces">Root namespaces identified during parse.</param>
/// <param name="NamespaceDescriptions">Optional namespace descriptions sourced from NamespaceDoc carriers.</param>
/// <param name="NamespaceFiles">Namespace texts from Markdown files, by namespace; never for a namespace with a carrier.</param>
/// <param name="XmlDocs">Documentation index for namespace-level lookups.</param>
/// <param name="Resolver">Type link resolver for namespace page table cells.</param>
internal sealed record NamespaceDocContext(
    IReadOnlyList<string> AllNamespaces,
    IReadOnlyDictionary<string, IReadOnlyList<TypeDefinition>> ByNamespace,
    IReadOnlyList<string> RootNamespaces,
    IReadOnlyDictionary<string, NamespaceDescription> NamespaceDescriptions,
    IReadOnlyDictionary<string, MarkdownFragment> NamespaceFiles,
    XmlDocReader XmlDocs,
    TypeLinkResolver Resolver);

/// <summary>
///     Bundles all constructor arguments for <see cref="DotNetAstModel"/> so that the parsed
///     assembly data produced by <see cref="DotNetGenerator.Parse"/> can be passed as a single
///     value rather than as individual parameters.
/// </summary>
/// <param name="Assembly">Assembly definition; ownership is transferred to the model.</param>
/// <param name="AssemblyResolver">
///     Mono.Cecil assembly resolver used to resolve externally referenced assemblies during
///     inheritance analysis and lazy metadata resolution; ownership is transferred to the model
///     so it can be disposed together with <paramref name="Assembly"/> once emit completes.
/// </param>
/// <param name="XmlDocs">Pre-built XML documentation reader.</param>
/// <param name="AllNamespaces">All namespace names in ordinal order.</param>
/// <param name="ByNamespace">Visible types grouped by namespace.</param>
/// <param name="RootNamespaces">Root namespaces identified during parse.</param>
/// <param name="NamespaceDescriptions">Namespace descriptions from NamespaceDoc carriers.</param>
/// <param name="NamespaceFiles">
///     Namespace texts from Markdown files (<see cref="DotNetGeneratorOptions.NamespaceDocs"/>), by
///     namespace; only namespaces that get a page and have no NamespaceDoc carrier.
/// </param>
/// <param name="Resolver">Type link resolver for gradual-disclosure output.</param>
/// <param name="Options">Generator configuration options.</param>
/// <param name="CrefTargets">
///     The <c>cref</c>-target index over <paramref name="Assembly"/>, built once by
///     <see cref="DotNetGenerator.Parse"/> and shared with <paramref name="XmlDocs"/> so the
///     assembly is indexed only once per run.
/// </param>
/// <param name="ExcludePatterns">
///     The exclude patterns of <paramref name="Options"/>, compiled once by <see cref="DotNetGenerator.Parse"/>
///     (see <see cref="DotNetGenerator.CompileExcludePatterns"/>) so the emitter can apply them to nested types
///     without recompiling them per call.
/// </param>
internal sealed record DotNetAstModelArgs(
    AssemblyDefinition Assembly,
    IAssemblyResolver AssemblyResolver,
    XmlDocReader XmlDocs,
    IReadOnlyList<string> AllNamespaces,
    IReadOnlyDictionary<string, IReadOnlyList<TypeDefinition>> ByNamespace,
    IReadOnlyList<string> RootNamespaces,
    IReadOnlyDictionary<string, NamespaceDescription> NamespaceDescriptions,
    IReadOnlyDictionary<string, MarkdownFragment> NamespaceFiles,
    TypeLinkResolver Resolver,
    DotNetGeneratorOptions Options,
    CrefTargetResolver CrefTargets,
    IReadOnlyList<Regex> ExcludePatterns);

/// <summary>
///     Holds all pre-parsed .NET assembly data needed during the emit phase.
/// </summary>
/// <remarks>
///     Created exclusively by <see cref="DotNetGenerator.Parse"/> and passed to
///     <see cref="DotNetEmitter"/>. All properties are read-only after construction.
/// </remarks>
internal sealed class DotNetAstModel
{
    /// <summary>
    ///     Initializes a new <see cref="DotNetAstModel"/> with all data required for emission.
    /// </summary>
    /// <param name="args">Bundled constructor arguments; see <see cref="DotNetAstModelArgs"/>.</param>
    internal DotNetAstModel(DotNetAstModelArgs args)
    {
        Assembly = args.Assembly;
        AssemblyResolver = args.AssemblyResolver;
        XmlDocs = args.XmlDocs;
        AllNamespaces = args.AllNamespaces;
        ByNamespace = args.ByNamespace;
        RootNamespaces = args.RootNamespaces;
        NamespaceDescriptions = args.NamespaceDescriptions;
        NamespaceFiles = args.NamespaceFiles;
        Resolver = args.Resolver;
        Options = args.Options;

        // Visibility-agnostic — needs only the assembly, so the generator builds it before this
        // model exists (unlike MemberPageIndex below) and shares the same instance with XmlDocs,
        // which uses it for cref label text, so the assembly is indexed only once.
        CrefTargets = args.CrefTargets;
        ExcludePatterns = args.ExcludePatterns;
    }

    /// <summary>Gets the assembly definition held open for the duration of emit.</summary>
    internal AssemblyDefinition Assembly { get; }

    /// <summary>
    ///     Gets the Mono.Cecil assembly resolver used to resolve externally referenced assemblies;
    ///     held open for the duration of emit and disposed together with <see cref="Assembly"/>.
    /// </summary>
    internal IAssemblyResolver AssemblyResolver { get; }

    /// <summary>Gets the XML documentation reader for member-level lookups.</summary>
    internal XmlDocReader XmlDocs { get; }

    /// <summary>Gets all namespace names present in the assembly, in ordinal order.</summary>
    internal IReadOnlyList<string> AllNamespaces { get; }

    /// <summary>Gets the visible types grouped by their namespace name.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<TypeDefinition>> ByNamespace { get; }

    /// <summary>Gets the root namespaces identified in the assembly.</summary>
    internal IReadOnlyList<string> RootNamespaces { get; }

    /// <summary>Gets the optional namespace descriptions sourced from NamespaceDoc carriers.</summary>
    internal IReadOnlyDictionary<string, NamespaceDescription> NamespaceDescriptions { get; }

    /// <summary>
    ///     Gets the namespace texts from Markdown files, by namespace. A namespace is in at most one of
    ///     this and <see cref="NamespaceDescriptions"/>.
    /// </summary>
    internal IReadOnlyDictionary<string, MarkdownFragment> NamespaceFiles { get; }

    /// <summary>Gets the type link resolver for gradual-disclosure output.</summary>
    internal TypeLinkResolver Resolver { get; }

    /// <summary>Gets the generator configuration options.</summary>
    internal DotNetGeneratorOptions Options { get; }

    /// <summary>
    ///     Gets the compiled exclude patterns of <see cref="Options"/>, which the emitter applies to nested
    ///     types exactly as the generator applies them to top-level types (see
    ///     <see cref="DotNetGenerator.IsExcluded"/>).
    /// </summary>
    internal IReadOnlyList<Regex> ExcludePatterns { get; }

    /// <summary>
    ///     Gets the <c>cref</c>-target resolution index for this assembly, used to resolve a raw
    ///     <c>&lt;see cref&gt;</c>/<c>&lt;seealso cref&gt;</c> value to the type or member it
    ///     names when that symbol is declared in this assembly. The same instance is shared with
    ///     <see cref="XmlDocs"/>, which uses it for cref label text.
    /// </summary>
    internal CrefTargetResolver CrefTargets { get; }

    /// <summary>
    ///     Gets the global member-to-page index used by <see cref="TypeLinkResolver.LinkifyResolvedMember"/>
    ///     to resolve a member <c>cref</c> target to its gradual-disclosure page path. Empty until
    ///     <see cref="SetMemberPageIndex"/> is called.
    /// </summary>
    /// <remarks>
    ///     Unlike <see cref="CrefTargets"/>, this cannot be supplied when the model is constructed:
    ///     it depends on visibility rules that are instance methods on <see cref="DotNetEmitter"/>,
    ///     which is constructed from this model (and therefore does not yet exist while this
    ///     constructor runs). <c>DotNetGenerator.Parse</c> instead calls <see cref="SetMemberPageIndex"/>
    ///     once, immediately after constructing the <see cref="DotNetEmitter"/> that owns this model.
    /// </remarks>
    internal IReadOnlyDictionary<string, string> MemberPageIndex { get; private set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    ///     Gets the set of XML-doc type identifiers (see <see cref="DotNetEmitter.BuildTypeId"/>)
    ///     for every type that will actually be emitted as a page in gradual-disclosure mode
    ///     (top-level visible types plus all of their visible nested types, transitively). Empty
    ///     until <see cref="SetMemberPageIndex"/> is called.
    /// </summary>
    internal IReadOnlySet<string> EmittedTypeIds { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    ///     Sets <see cref="MemberPageIndex"/> and <see cref="EmittedTypeIds"/>. Called exactly
    ///     once, by <c>DotNetGenerator.Parse</c>, after the owning <see cref="DotNetEmitter"/> has
    ///     been constructed.
    /// </summary>
    /// <param name="memberPageIndex">The computed member-to-page index.</param>
    /// <param name="emittedTypeIds">The computed set of emitted type identifiers.</param>
    /// <exception cref="InvalidOperationException">Thrown when called more than once.</exception>
    internal void SetMemberPageIndex(
        IReadOnlyDictionary<string, string> memberPageIndex,
        IReadOnlySet<string> emittedTypeIds)
    {
        // Enforce the documented call-once contract so a second call cannot silently replace the index
        if (_memberPageIndexSet)
        {
            throw new InvalidOperationException("SetMemberPageIndex has already been called.");
        }

        _memberPageIndexSet = true;
        MemberPageIndex = memberPageIndex;
        EmittedTypeIds = emittedTypeIds;
    }

    /// <summary>Tracks whether <see cref="SetMemberPageIndex"/> has already been called.</summary>
    private bool _memberPageIndexSet;
}
