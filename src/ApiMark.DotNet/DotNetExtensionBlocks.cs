// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Mono.Cecil;

namespace ApiMark.DotNet;

/// <summary>
///     One C# 14 extension block (<c>extension&lt;T&gt;(Receiver r) { ... }</c>) as the compiler stores it in
///     metadata: the static class that declares it, the grouping and marker types the compiler generates for
///     it, the marker method that carries the receiver parameter, and the documentable extension members.
/// </summary>
/// <param name="Container">The static class that declares the block (and holds the implementation methods).</param>
/// <param name="GroupingType">
///     The compiler-generated grouping type (<c>&lt;G&gt;$…</c>) that declares the block's skeleton members;
///     its generic parameters are named <c>$T0</c>, <c>$T1</c>, … and may be shared by several blocks.
/// </param>
/// <param name="MarkerType">
///     The compiler-generated marker type (<c>&lt;M&gt;$…</c>) of this block, nested in
///     <paramref name="GroupingType"/>; its generic parameters carry the block's source names and constraints,
///     and its XML documentation ID is the one the compiler writes the block's doc comment under.
/// </param>
/// <param name="MarkerMethod">
///     The static <c>&lt;Extension&gt;$</c> method of <paramref name="MarkerType"/>; its single parameter is the
///     receiver with its name (empty when unnamed), <c>ref</c> kind, nullability, and attributes.
/// </param>
/// <param name="Members">
///     The block's documentable members in metadata order: skeleton properties and skeleton methods that are
///     not property accessors (operators included), each declared on <paramref name="GroupingType"/>.
/// </param>
internal sealed record ExtensionBlock(
    TypeDefinition Container,
    TypeDefinition GroupingType,
    TypeDefinition MarkerType,
    MethodDefinition MarkerMethod,
    IReadOnlyList<IMemberDefinition> Members)
{
    /// <summary>Gets the receiver parameter of the block (the single parameter of <see cref="MarkerMethod"/>).</summary>
    internal ParameterDefinition Receiver => MarkerMethod.Parameters[0];

    /// <summary>
    ///     Gets a value indicating whether the receiver has a name; an unnamed receiver
    ///     (<c>extension(Receiver)</c>) is allowed only for blocks that declare static members alone.
    /// </summary>
    internal bool HasNamedReceiver => !string.IsNullOrEmpty(Receiver.Name);
}

/// <summary>
///     Recognizes the C# 14 extension blocks of a module in its compiled metadata and links each extension
///     member to the compiler-generated implementation method that callers invoke.
/// </summary>
/// <remarks>
///     <para>
///         The compiler stores an extension block as three pieces of metadata, none of which links to the
///         others by reference: a nested, special-name, sealed <em>grouping</em> type with
///         <c>[Extension]</c> that declares body-less <em>skeleton</em> members (each with
///         <c>ExtensionMarkerAttribute("&lt;M&gt;$…")</c> naming its block); one nested special-name, static
///         <em>marker</em> type per block whose single static <c>&lt;Extension&gt;$</c> method carries the
///         receiver parameter; and, on the static class, one static <em>implementation</em> method per
///         skeleton method or accessor, with the block's type parameters first and the receiver as first
///         parameter of an instance member. The documentation the author wrote is attached to the skeleton
///         members (and to the marker type for the block), so the skeletons are what ApiMark documents, and the
///         implementation methods, which only carry an <c>&lt;inheritdoc&gt;</c> to their skeleton, are never
///         listed as members of the static class.
///     </para>
///     <para>
///         Detection is structural (type flags, the <c>ExtensionAttribute</c>, the marker method shape, and the
///         <c>ExtensionMarkerAttribute</c> full name) and never relies on the unspeakable <c>&lt;G&gt;$</c> and
///         <c>&lt;M&gt;$</c> name prefixes. An implementation is matched to its skeleton by computing the
///         implementation's XML documentation ID from the skeleton (see
///         <see cref="BuildImplementationId"/>); anything that does not match keeps today's behavior (an
///         unmatched implementation stays a plain method, a skeleton without implementation is still
///         documented).
///     </para>
///     <para>
///         The skeleton signatures of a generic block refer to the grouping type's normalized <c>$T0</c>
///         parameters, which several blocks can share under different source names. When a module is first
///         analyzed, every skeleton signature is rebound to its own marker type's identically positioned
///         parameters (see <see cref="Rebind"/>), so every signature builder renders the source names
///         (<c>Func&lt;T, TResult&gt;</c>, <c>TItem?</c>) while XML documentation IDs, which are positional,
///         stay unchanged. This is the only change ApiMark makes to a loaded module; it builds new type
///         references instead of changing shared ones, touches only skeleton members, and is done once per
///         module under a lock, so the analysis is thread-safe and idempotent.
///     </para>
/// </remarks>
internal sealed partial class DotNetExtensionBlocks
{
    /// <summary>Full name of the attribute the compiler places on extension containers, grouping types, and classic extension methods.</summary>
    private const string ExtensionAttributeFullName = "System.Runtime.CompilerServices.ExtensionAttribute";

    /// <summary>
    ///     Full name of the attribute that names the marker type of a skeleton member. The language
    ///     specification calls it <c>ExtensionMarkerNameAttribute</c>, but the compilers emit this name
    ///     (an internal copy is embedded in assemblies built for frameworks that lack it).
    /// </summary>
    private const string ExtensionMarkerAttributeFullName = "System.Runtime.CompilerServices.ExtensionMarkerAttribute";

    /// <summary>Name of the marker method that carries the receiver parameter of a block.</summary>
    private const string MarkerMethodName = "<Extension>$";

    /// <summary>Per-module analysis results, kept exactly as long as the module itself.</summary>
    private static readonly ConditionalWeakTable<ModuleDefinition, DotNetExtensionBlocks> Cache = new();

    /// <summary>Serializes the analysis (and the one-time rebinding) of each module.</summary>
    private static readonly Lock CacheLock = new();

    /// <summary>An empty block list, returned for a type that declares no extension block.</summary>
    private static readonly IReadOnlyList<ExtensionBlock> NoBlocks = [];

    /// <summary>An empty implementation list, returned for a member that is not an extension member.</summary>
    private static readonly IReadOnlyList<MethodDefinition> NoImplementations = [];

    /// <summary>The blocks of each container, in display order.</summary>
    private readonly Dictionary<TypeDefinition, IReadOnlyList<ExtensionBlock>> _blocksByContainer = [];

    /// <summary>The block of every skeleton member and skeleton accessor.</summary>
    private readonly Dictionary<IMemberDefinition, ExtensionBlock> _blockByMember = [];

    /// <summary>The implementation methods of every documentable extension member.</summary>
    private readonly Dictionary<IMemberDefinition, IReadOnlyList<MethodDefinition>> _implementationsByMember = [];

    /// <summary>Every implementation method matched to a skeleton.</summary>
    private readonly HashSet<MethodDefinition> _implementations = [];

    /// <summary>Initializes a new, empty instance; populated only by <see cref="Build"/>.</summary>
    private DotNetExtensionBlocks()
    {
    }

    /// <summary>
    ///     Returns the extension blocks of <paramref name="module"/>, analyzing the module (and rebinding its
    ///     generic skeleton signatures) on first use.
    /// </summary>
    /// <remarks>
    ///     Every caller of a module gets the same instance, so the one-time rebinding is applied before any
    ///     signature of a skeleton member is read through this class. <c>DotNetGenerator.Parse</c> calls it right
    ///     after reading the assembly, so the analysis order never depends on which consumer runs first.
    ///     Thread-safe.
    /// </remarks>
    /// <param name="module">The module to analyze. Must not be <see langword="null"/>.</param>
    /// <returns>The analysis of <paramref name="module"/>.</returns>
    internal static DotNetExtensionBlocks For(ModuleDefinition module)
    {
        lock (CacheLock)
        {
            return Cache.GetValue(module, Build);
        }
    }

    /// <summary>
    ///     Returns the analysis of the module of <paramref name="type"/> when the type can declare extension
    ///     blocks (a top-level static class of a module), or <see langword="null"/> otherwise.
    /// </summary>
    /// <remarks>
    ///     A cheap pre-check for hot paths such as member enumeration: C# declares extension blocks only in
    ///     non-generic, non-nested static classes (abstract and sealed in metadata), so every other type is
    ///     answered without consulting the per-module cache.
    /// </remarks>
    /// <param name="type">The type that may declare extension blocks.</param>
    /// <returns>The module's analysis, or <see langword="null"/> when <paramref name="type"/> cannot declare blocks.</returns>
    internal static DotNetExtensionBlocks? ForContainer(TypeDefinition type) =>
        type is { IsNested: false, IsAbstract: true, IsSealed: true, Module: { } module } ? For(module) : null;

    /// <summary>
    ///     Returns the extension block that declares <paramref name="member"/> (a skeleton property, method,
    ///     or property accessor), or <see langword="null"/> for every other member.
    /// </summary>
    /// <param name="member">The member to look up.</param>
    /// <returns>The declaring block, or <see langword="null"/>.</returns>
    internal static ExtensionBlock? FindBlock(IMemberDefinition member) =>
        member.DeclaringType is { IsNested: true, IsSpecialName: true, Module: { } module } &&
        For(module)._blockByMember.TryGetValue(member, out var block)
            ? block
            : null;

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="type"/> has the structure of a compiler-generated
    ///     extension grouping or marker type, which is never documented as a type.
    /// </summary>
    /// <remarks>
    ///     Purely structural and independent of the per-module analysis, so it is safe to call from type
    ///     filters that run before (or during) the analysis. Today's compilers also give these types
    ///     unspeakable names that the compiler-generated type filter already hides; this check keeps them
    ///     hidden if that ever changes.
    /// </remarks>
    /// <param name="type">The type to test.</param>
    /// <returns><see langword="true"/> for a grouping or marker type.</returns>
    internal static bool IsExtensionArtifact(TypeDefinition type) =>
        IsGroupingCandidate(type) ||
        (IsMarkerCandidate(type) && type.DeclaringType is { } grouping && IsGroupingCandidate(grouping));

    /// <summary>
    ///     Returns <see langword="true"/> when a type-name segment of an XML documentation ID names a
    ///     compiler-generated extension grouping or marker type (it starts with <c>&lt;</c> and contains
    ///     <c>&gt;$</c>, as in <c>&lt;G&gt;$4AA5…</c> and <c>&lt;M&gt;$D9D2…</c>).
    /// </summary>
    /// <remarks>
    ///     Used only for IDs of other assemblies, whose metadata is not loaded, to drop the segment from cref
    ///     labels and link paths; no C# type name can contain <c>&lt;</c>, so no real type is ever matched.
    /// </remarks>
    /// <param name="segment">One dot-separated segment of a documentation ID.</param>
    /// <returns><see langword="true"/> for an extension grouping or marker segment.</returns>
    internal static bool IsExtensionArtifactSegment(string segment) =>
        segment.StartsWith('<') && segment.Contains(">$", StringComparison.Ordinal);

    /// <summary>Returns the extension blocks declared by <paramref name="container"/>, in display order.</summary>
    /// <remarks>
    ///     The order is ordinal by the block's declaration text (<c>extension&lt;T&gt;(IEnumerable&lt;T&gt; source)</c>,
    ///     as <see cref="DotNetEmitter.BuildExtensionDeclaration"/> writes it without constraints) and then by
    ///     marker name, so it never depends on metadata order.
    /// </remarks>
    /// <param name="container">The static class.</param>
    /// <returns>The blocks; empty when the type declares none.</returns>
    internal IReadOnlyList<ExtensionBlock> GetBlocks(TypeDefinition container) =>
        _blocksByContainer.TryGetValue(container, out var blocks) ? blocks : NoBlocks;

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="method"/> is the compiler-generated
    ///     implementation of an extension member (or of an extension property accessor).
    /// </summary>
    /// <param name="method">A method of a static class.</param>
    /// <returns><see langword="true"/> for an implementation method.</returns>
    internal bool IsImplementation(MethodDefinition method) => _implementations.Contains(method);

    /// <summary>
    ///     Returns the implementation methods of an extension member: the one implementation of a method, or
    ///     the getter and setter implementations of a property (those that exist).
    /// </summary>
    /// <remarks>
    ///     Their XML documentation IDs are the ones a <c>&lt;see cref&gt;</c> written in static-call syntax
    ///     (<c>E.M(R, int)</c>, <c>E.get_P(R)</c>) compiles to, so the cref-link index maps them to the
    ///     extension member's page.
    /// </remarks>
    /// <param name="member">A documentable extension member.</param>
    /// <returns>The matched implementation methods; empty when none was matched.</returns>
    internal IReadOnlyList<MethodDefinition> GetImplementations(IMemberDefinition member) =>
        _implementationsByMember.TryGetValue(member, out var implementations) ? implementations : NoImplementations;

    /// <summary>
    ///     Computes the XML documentation ID of the implementation method of a skeleton method (or accessor).
    /// </summary>
    /// <remarks>
    ///     The implementation is declared on the container with the block's <c>n</c> type parameters
    ///     followed by the member's <c>m</c> own, and, for an instance member, the receiver as first
    ///     parameter. In the skeleton's parameter types a block type parameter is written <c>`k</c> and a member
    ///     type parameter <c>``k</c>; in the implementation's they become <c>``k</c> and <c>``(k+n)</c>. The
    ///     receiver type comes from the marker method, whose type parameters are the marker type's
    ///     (<c>`k</c>, rewritten the same way). Backticks left by <see cref="DotNetEmitter.ToXmlDocTypeName(TypeReference)"/>
    ///     are always generic-parameter positions (arity suffixes are removed), so the rewrite is exact. The
    ///     result is <c>M:{Container}.{name}[``(n+m)][({receiver,}{parameters})][~{ReturnType}]</c>, the ID the
    ///     compiler writes: a conversion operator (see <see cref="DotNetEmitter.IsConversionOperatorName"/>)
    ///     gets the <c>~{ReturnType}</c> suffix <see cref="DotNetEmitter.BuildMethodId"/> writes, rewritten like
    ///     the parameters. C# 14 compilers reject conversion operators in extension blocks (CS9282), so the
    ///     suffix is defensive: it keeps this rule aligned with <see cref="DotNetEmitter.BuildMethodId"/>.
    /// </remarks>
    /// <param name="block">The block that declares <paramref name="skeleton"/>.</param>
    /// <param name="skeleton">A skeleton method or accessor of the block.</param>
    /// <returns>The implementation's XML documentation ID.</returns>
    internal static string BuildImplementationId(ExtensionBlock block, MethodDefinition skeleton)
    {
        var blockArity = block.GroupingType.GenericParameters.Count;
        string Rewrite(string xmlDocType) => GenericPositionPattern().Replace(
            xmlDocType,
            match => match.Groups[1].Value.Length == 2
                ? $"``{int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) + blockArity}"
                : $"``{match.Groups[2].Value}");

        // Receiver first (instance members only), then the member's own parameters
        var parameters = new List<string>();
        if (!skeleton.IsStatic)
        {
            parameters.Add(Rewrite(DotNetEmitter.ToXmlDocTypeName(block.Receiver.ParameterType)));
        }

        parameters.AddRange(skeleton.Parameters.Select(p => Rewrite(DotNetEmitter.ToXmlDocTypeName(p.ParameterType))));

        var arity = blockArity + skeleton.GenericParameters.Count;
        var aritySuffix = arity > 0 ? $"``{arity}" : string.Empty;
        var parameterList = parameters.Count > 0 ? $"({string.Join(",", parameters)})" : string.Empty;
        var container = block.Container.FullName.Replace('/', '.');
        var id = $"M:{container}.{DotNetEmitter.EscapeMetadataMemberName(skeleton.Name)}{aritySuffix}{parameterList}";

        // A conversion operator's ID carries its return type, exactly as BuildMethodId writes it
        return DotNetEmitter.IsConversionOperatorName(skeleton.Name)
            ? $"{id}~{Rewrite(DotNetEmitter.ToXmlDocTypeName(skeleton.ReturnType))}"
            : id;
    }

    /// <summary>Matches a generic-parameter position in an XML documentation type name (<c>`0</c> or <c>``0</c>).</summary>
    /// <returns>The compiled pattern.</returns>
    [GeneratedRegex("(``|`)([0-9]+)")]
    private static partial Regex GenericPositionPattern();

    /// <summary>Analyzes every type of <paramref name="module"/>.</summary>
    /// <param name="module">The module to analyze.</param>
    /// <returns>The populated analysis.</returns>
    private static DotNetExtensionBlocks Build(ModuleDefinition module)
    {
        var result = new DotNetExtensionBlocks();
        var blocksByContainer = new Dictionary<TypeDefinition, List<ExtensionBlock>>();
        foreach (var grouping in module.GetTypes().Where(IsGroupingCandidate).ToList())
        {
            var container = grouping.DeclaringType;
            if (!blocksByContainer.TryGetValue(container, out var containerBlocks))
            {
                containerBlocks = [];
                blocksByContainer[container] = containerBlocks;
            }

            containerBlocks.AddRange(result.AnalyzeGrouping(container, grouping));
        }

        // Order each container's blocks by their declaration text, then by marker name
        foreach (var (container, blocks) in blocksByContainer.Where(entry => entry.Value.Count > 0))
        {
            var ns = DotNetEmitter.GetTopLevelNamespace(container);
            result._blocksByContainer[container] = blocks
                .OrderBy(b => DotNetEmitter.BuildExtensionDeclaration(b, ns, includeConstraints: false), StringComparer.Ordinal)
                .ThenBy(b => b.MarkerType.Name, StringComparer.Ordinal)
                .ToList();
        }

        return result;
    }

    /// <summary>
    ///     Analyzes one grouping type: finds its marker types, assigns each skeleton member to its block,
    ///     rebinds the generic skeleton signatures, and matches the implementation methods.
    /// </summary>
    /// <param name="container">The static class declaring the grouping type.</param>
    /// <param name="grouping">The grouping type candidate.</param>
    /// <returns>The blocks of the grouping type; empty when it has no marker type.</returns>
    private List<ExtensionBlock> AnalyzeGrouping(TypeDefinition container, TypeDefinition grouping)
    {
        // A grouping type holds one marker type per block; anything else is not an extension grouping
        var markers = new Dictionary<string, (TypeDefinition Marker, MethodDefinition Method)>(StringComparer.Ordinal);
        var markerMethods = grouping.NestedTypes
            .Where(IsMarkerCandidate)
            .Select(TryGetMarkerMethod)
            .OfType<MethodDefinition>();
        foreach (var markerMethod in markerMethods)
        {
            markers[markerMethod.DeclaringType.Name] = (markerMethod.DeclaringType, markerMethod);
        }

        if (markers.Count == 0)
        {
            return [];
        }

        // Assign every skeleton property and method to the marker its ExtensionMarkerAttribute names
        var accessors = grouping.Properties
            .SelectMany(p => new[] { p.GetMethod, p.SetMethod })
            .Where(a => a != null)
            .ToHashSet();
        var propertiesByMarker = grouping.Properties.ToLookup(
            p => GetMarkerName(p) ?? GetMarkerName(p.GetMethod) ?? GetMarkerName(p.SetMethod),
            StringComparer.Ordinal);
        var methodsByMarker = grouping.Methods
            .Where(m => !accessors.Contains(m))
            .ToLookup(m => GetMarkerName(m), StringComparer.Ordinal);
        var skeletonsByMarker = markers.Keys.ToDictionary(
            k => k,
            k => propertiesByMarker[k].Concat<IMemberDefinition>(methodsByMarker[k]).ToList(),
            StringComparer.Ordinal);

        // Index the container's static methods by documentation ID, the key implementations are matched by
        var containerMethods = new Dictionary<string, MethodDefinition>(StringComparer.Ordinal);
        foreach (var method in container.Methods.Where(m => m.IsStatic))
        {
            containerMethods.TryAdd(DotNetEmitter.BuildMemberId(method), method);
        }

        var blocks = new List<ExtensionBlock>();
        foreach (var (markerName, (marker, markerMethod)) in markers)
        {
            var block = new ExtensionBlock(container, grouping, marker, markerMethod, skeletonsByMarker[markerName]);
            blocks.Add(block);
            foreach (var member in block.Members)
            {
                RegisterMember(block, member, containerMethods);
            }
        }

        return blocks;
    }

    /// <summary>
    ///     Records the block of a skeleton member (and of its accessors), rebinds its signature to the
    ///     block's type parameters, and records its matched implementation methods.
    /// </summary>
    /// <param name="block">The block declaring the member.</param>
    /// <param name="member">A documentable skeleton property or method.</param>
    /// <param name="containerMethods">The container's static methods keyed by documentation ID.</param>
    private void RegisterMember(ExtensionBlock block, IMemberDefinition member, Dictionary<string, MethodDefinition> containerMethods)
    {
        _blockByMember[member] = block;
        var skeletonMethods = member switch
        {
            PropertyDefinition property => new[] { property.GetMethod, property.SetMethod }.OfType<MethodDefinition>().ToList(),
            MethodDefinition method => [method],
            _ => [],
        };

        // Rebind first: positions are unchanged, so the implementation IDs are the same either way
        if (member is PropertyDefinition skeletonProperty)
        {
            skeletonProperty.PropertyType = Rebind(skeletonProperty.PropertyType, block);
        }

        foreach (var skeleton in skeletonMethods)
        {
            _blockByMember[skeleton] = block;
            RebindMethod(skeleton, block);
        }

        // Match each skeleton method or accessor to the implementation the compiler generated for it
        var implementations = skeletonMethods
            .Select(skeleton => containerMethods.GetValueOrDefault(BuildImplementationId(block, skeleton)))
            .OfType<MethodDefinition>()
            .ToList();
        _implementationsByMember[member] = implementations;
        _implementations.UnionWith(implementations);
    }

    /// <summary>
    ///     Rebinds the return type, parameter types, and generic-parameter constraints of a skeleton method to
    ///     the block's own type parameters (see <see cref="Rebind"/>).
    /// </summary>
    /// <param name="method">The skeleton method or accessor.</param>
    /// <param name="block">The block declaring it.</param>
    private static void RebindMethod(MethodDefinition method, ExtensionBlock block)
    {
        if (!block.GroupingType.HasGenericParameters)
        {
            return;
        }

        method.ReturnType = Rebind(method.ReturnType, block);
        foreach (var parameter in method.Parameters)
        {
            parameter.ParameterType = Rebind(parameter.ParameterType, block);
        }

        foreach (var constraint in method.GenericParameters.SelectMany(p => p.Constraints))
        {
            constraint.ConstraintType = Rebind(constraint.ConstraintType, block);
        }
    }

    /// <summary>
    ///     Returns <paramref name="type"/> with every type parameter of the block's grouping type replaced by
    ///     the block marker type's parameter at the same position.
    /// </summary>
    /// <remarks>
    ///     Builds new type references for every changed composite (generic instance, array, by-reference,
    ///     pointer, modifier) and returns the original reference when nothing changes, so references shared
    ///     with other members are never modified. A function pointer is left unchanged: C# writes nothing for
    ///     it in documentation IDs, and a skeleton signature with one is not produced in practice. Positions
    ///     are kept, so <see cref="DotNetEmitter.ToXmlDocTypeName(TypeReference)"/> gives the same text before
    ///     and after.
    /// </remarks>
    /// <param name="type">The type reference to rebind.</param>
    /// <param name="block">The block whose marker type supplies the parameters.</param>
    /// <returns>The rebound reference, or <paramref name="type"/> itself when it needs no change.</returns>
    private static TypeReference Rebind(TypeReference type, ExtensionBlock block)
    {
        TypeReference RebindElement(TypeSpecification specification) => Rebind(specification.ElementType, block);

        switch (type)
        {
            case GenericParameter { Type: GenericParameterType.Type } parameter
                when ReferenceEquals(parameter.Owner, block.GroupingType) && parameter.Position < block.MarkerType.GenericParameters.Count:
                return block.MarkerType.GenericParameters[parameter.Position];

            case GenericInstanceType instance:
                var arguments = instance.GenericArguments.Select(a => Rebind(a, block)).ToList();
                if (arguments.SequenceEqual(instance.GenericArguments))
                {
                    return type;
                }

                var rebuilt = new GenericInstanceType(instance.ElementType);
                foreach (var argument in arguments)
                {
                    rebuilt.GenericArguments.Add(argument);
                }

                return rebuilt;

            case ArrayType array when RebindElement(array) is var element && element != array.ElementType:
                var rebuiltArray = new ArrayType(element);
                rebuiltArray.Dimensions.Clear();
                foreach (var dimension in array.Dimensions)
                {
                    rebuiltArray.Dimensions.Add(dimension);
                }

                return rebuiltArray;

            case ByReferenceType byReference when RebindElement(byReference) is var element && element != byReference.ElementType:
                return new ByReferenceType(element);

            case PointerType pointer when RebindElement(pointer) is var element && element != pointer.ElementType:
                return new PointerType(element);

            case RequiredModifierType required when RebindElement(required) is var element && element != required.ElementType:
                return new RequiredModifierType(required.ModifierType, element);

            case OptionalModifierType optional when RebindElement(optional) is var element && element != optional.ElementType:
                return new OptionalModifierType(optional.ModifierType, element);

            default:
                return type;
        }
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="type"/> has the shape of an extension grouping
    ///     type: nested, special-name, sealed, and carrying <c>ExtensionAttribute</c>.
    /// </summary>
    /// <param name="type">The type to test.</param>
    /// <returns><see langword="true"/> for a grouping-type candidate.</returns>
    private static bool IsGroupingCandidate(TypeDefinition type) =>
        type is { IsNested: true, IsSpecialName: true, IsSealed: true, IsInterface: false } &&
        type.CustomAttributes.Any(a => a.AttributeType.FullName == ExtensionAttributeFullName);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="type"/> has the shape of an extension marker
    ///     type: nested, special-name, abstract and sealed (static).
    /// </summary>
    /// <param name="type">The type to test.</param>
    /// <returns><see langword="true"/> for a marker-type candidate.</returns>
    private static bool IsMarkerCandidate(TypeDefinition type) =>
        type is { IsNested: true, IsSpecialName: true, IsAbstract: true, IsSealed: true, IsInterface: false };

    /// <summary>
    ///     Returns the single static <c>&lt;Extension&gt;$</c> method with exactly one parameter of a marker
    ///     candidate, or <see langword="null"/> when the type does not have exactly one.
    /// </summary>
    /// <param name="marker">The marker-type candidate.</param>
    /// <returns>The marker method, or <see langword="null"/>.</returns>
    private static MethodDefinition? TryGetMarkerMethod(TypeDefinition marker)
    {
        var methods = marker.Methods
            .Where(m => m.IsStatic && m.Name == MarkerMethodName && m.Parameters.Count == 1)
            .Take(2)
            .ToList();
        return methods.Count == 1 ? methods[0] : null;
    }

    /// <summary>Returns the marker type name a skeleton member's <c>ExtensionMarkerAttribute</c> names, if any.</summary>
    /// <param name="provider">The skeleton member or accessor, or <see langword="null"/>.</param>
    /// <returns>The marker type name, or <see langword="null"/> when the attribute is absent or malformed.</returns>
    private static string? GetMarkerName(ICustomAttributeProvider? provider) =>
        provider?.CustomAttributes
            .FirstOrDefault(a => a.AttributeType.FullName == ExtensionMarkerAttributeFullName)
            ?.ConstructorArguments.FirstOrDefault().Value as string;
}
