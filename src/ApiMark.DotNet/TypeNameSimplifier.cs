// cspell:ignore Conv

using System.Runtime.CompilerServices;
using System.Text;
using Mono.Cecil;

namespace ApiMark.DotNet;

/// <summary>
///     The transform flags one type position consumed from a <see cref="NullabilityCursor"/>: its
///     nullable flag, whether it is <c>dynamic</c>, and whether it is a native integer.
/// </summary>
/// <param name="NullableFlag">The nullable flag (0 oblivious, 1 not annotated, 2 annotated).</param>
/// <param name="IsDynamic">Whether the position's <c>DynamicAttribute</c> flag is set.</param>
/// <param name="IsNativeInteger">Whether the position's <c>NativeIntegerAttribute</c> flag is set.</param>
internal readonly record struct TypePosition(byte NullableFlag, bool IsDynamic, bool IsNativeInteger);

/// <summary>Stateless helper that converts Mono.Cecil <see cref="TypeReference"/> instances to readable C# type names.</summary>
public static class TypeNameSimplifier
{
    /// <summary>C# primitive aliases keyed by full CLR name.</summary>
    private static readonly Dictionary<string, string> Primitives = new(StringComparer.Ordinal)
    {
        ["System.Boolean"] = "bool",
        ["System.Byte"] = "byte",
        ["System.SByte"] = "sbyte",
        ["System.Int16"] = "short",
        ["System.UInt16"] = "ushort",
        ["System.Int32"] = "int",
        ["System.UInt32"] = "uint",
        ["System.Int64"] = "long",
        ["System.UInt64"] = "ulong",
        ["System.Single"] = "float",
        ["System.Double"] = "double",
        ["System.Decimal"] = "decimal",
        ["System.Char"] = "char",
        ["System.String"] = "string",
        ["System.Object"] = "object",
        ["System.Void"] = "void",
    };

    /// <summary>Namespaces whose prefix is stripped when displaying generic or plain types.</summary>
    private static readonly HashSet<string> WellKnownNamespaces = new(StringComparer.Ordinal)
    {
        "System.Collections.Generic",
        "System.Threading.Tasks",
    };

    /// <summary>
    ///     The name prefix of the calling convention types (<c>CallConvCdecl</c>,
    ///     <c>CallConvSuppressGCTransition</c>) that a function pointer's return type carries as
    ///     modifiers; the rest of the name is the convention C# writes (<c>Cdecl</c>).
    /// </summary>
    private const string CallingConventionPrefix = "CallConv";

    /// <summary>The full name of <c>System.Object</c>, which a set dynamic flag shows as <c>dynamic</c>.</summary>
    private const string ObjectFullName = "System.Object";

    /// <summary>The full name of <c>System.IntPtr</c>, which C# writes <c>nint</c> where it is a native integer.</summary>
    private const string IntPtrFullName = "System.IntPtr";

    /// <summary>The full name of <c>System.UIntPtr</c>, which C# writes <c>nuint</c> where it is a native integer.</summary>
    private const string UIntPtrFullName = "System.UIntPtr";

    /// <summary>
    ///     Per-module answer of <see cref="SupportsNumericIntPtr"/>, computed once per documented module
    ///     and released with it.
    /// </summary>
    private static readonly ConditionalWeakTable<ModuleDefinition, StrongBox<bool>> NumericIntPtrSupport = new();

    /// <summary>
    ///     Converts <paramref name="typeRef"/> to a human-readable C# type name, stripping well-known
    ///     namespaces and the <paramref name="contextNamespace"/> prefix where applicable.
    /// </summary>
    /// <remarks>
    ///     Exists to make generated Markdown signatures readable to C# developers — raw Mono.Cecil type
    ///     names include CLR full names and generic arity suffixes that are unfamiliar in documentation.
    ///     Thirteen simplification rules (numbered 0 through 12) are applied: (0) byref parameter type
    ///     unwrapping (the <c>ref</c>/<c>out</c>/<c>in</c> keyword itself is the caller's responsibility —
    ///     see <see cref="DotNetEmitter.GetRefKindKeyword"/>), (1) C# primitive aliases, (2) array bracket
    ///     notation with the rank specifiers in C# order, outermost array first (<c>int[][,]</c> is an
    ///     array of two-dimensional arrays; see <see cref="BuildArray"/>), (3) Nullable&lt;T&gt; → T?,
    ///     (4) well-known namespace stripping, (5) context namespace
    ///     prefix stripping, (6) recursive generic argument simplification, (7) a per-position nullable
    ///     reference <c>?</c> suffix driven by a <see cref="NullabilityCursor"/>, (8) each type's own
    ///     arguments on a constructed type nested in a generic type (<c>Outer&lt;int&gt;.Inner&lt;string&gt;</c>),
    ///     (9) <c>*</c> after the pointed-at type of a pointer, (10) a function pointer type in
    ///     C# syntax (<c>delegate* unmanaged[Cdecl]&lt;int, void&gt;</c>; see
    ///     <see cref="BuildFunctionPointer"/>), (11) <c>dynamic</c> for a <c>System.Object</c> position
    ///     whose <c>DynamicAttribute</c> flag is set, and (12) <c>nint</c>/<c>nuint</c> for a
    ///     <c>System.IntPtr</c>/<c>System.UIntPtr</c> position that is a native integer (see
    ///     <see cref="GetKeyword"/>). This overload builds a
    ///     cursor that annotates only the outermost position. Stateless and thread-safe; no shared mutable
    ///     state is modified during the call.
    /// </remarks>
    /// <param name="typeRef">The Mono.Cecil type reference to simplify.</param>
    /// <param name="contextNamespace">The namespace of the type that owns this reference, used for prefix stripping.</param>
    /// <param name="isNullableAnnotated">
    ///     When <see langword="true"/>, the member carrying this type reference has a
    ///     <c>NullableAttribute(2)</c> annotation (i.e. the C# 8+ nullable reference type <c>?</c>
    ///     suffix). This information cannot be derived from <paramref name="typeRef"/> alone because
    ///     Mono.Cecil stores nullable annotations on the containing member, not on the type reference
    ///     itself. Callers that inspect member custom attributes should pass <see langword="true"/>
    ///     when byte value 2 is found.
    /// </param>
    /// <returns>A simplified, human-readable C# type name.</returns>
    public static string Simplify(TypeReference typeRef, string contextNamespace, bool isNullableAnnotated = false) =>
        Simplify(typeRef, contextNamespace, NullabilityCursor.ForOutermostFlag(isNullableAnnotated));

    /// <summary>
    ///     Converts <paramref name="typeRef"/> to a human-readable C# type name, applying a per-type
    ///     nullable-reference annotation to every position of the type tree (outer type, array
    ///     elements, and generic arguments) in the order the C# compiler encodes them.
    /// </summary>
    /// <param name="typeRef">The Mono.Cecil type reference to simplify.</param>
    /// <param name="contextNamespace">The namespace of the type that owns this reference, used for prefix stripping.</param>
    /// <param name="nullability">
    ///     The cursor over the nullable flags for the member carrying the type, or
    ///     <see langword="null"/> for a type with no nullable annotations.
    /// </param>
    /// <returns>A simplified, human-readable C# type name.</returns>
    internal static string Simplify(TypeReference typeRef, string contextNamespace, NullabilityCursor? nullability) =>
        SimplifyCore(typeRef, contextNamespace, nullability);

    /// <summary>
    ///     Returns <see langword="true"/> when a type position with nullable <paramref name="flag"/>
    ///     is a nullable reference type that should render with a trailing <c>?</c>.
    /// </summary>
    /// <remarks>
    ///     Value types (including <see langword="struct"/>-constrained type parameters) never render
    ///     the reference-type <c>?</c> suffix: a nullable value type is expressed as
    ///     <c>Nullable&lt;T&gt;</c> instead, and a context-inherited flag of 2 must not leak onto them.
    ///     A function pointer is never annotated either: C# has no nullable function pointer type.
    /// </remarks>
    /// <param name="typeRef">The type at this position.</param>
    /// <param name="flag">The nullable flag consumed for the position (2 means annotated).</param>
    /// <returns><see langword="true"/> when a <c>?</c> suffix applies.</returns>
    internal static bool IsAnnotated(TypeReference typeRef, byte flag) =>
        flag == 2 &&
        !typeRef.IsValueType &&
        typeRef is not FunctionPointerType &&
        typeRef.FullName != "System.Void" &&
        !(typeRef is GenericParameter { HasNotNullableValueTypeConstraint: true });

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="typeRef"/> is a constructed
    ///     <c>System.ValueTuple</c> type with one to eight type arguments, i.e. a C# tuple type
    ///     (a one-argument instance only occurs as the <c>TRest</c> tail of a larger tuple).
    /// </summary>
    /// <param name="typeRef">The type reference to test.</param>
    /// <returns><see langword="true"/> for a C# tuple type.</returns>
    internal static bool IsTupleType(TypeReference typeRef) =>
        typeRef is GenericInstanceType { GenericArguments.Count: >= 1 and <= 8 } git &&
        git.ElementType.Namespace == "System" &&
        git.ElementType.Name.StartsWith("ValueTuple`", StringComparison.Ordinal);

    /// <summary>
    ///     Returns <see langword="true"/> when the compiler encodes a nullable flag for the type position.
    /// </summary>
    /// <remarks>
    ///     Roslyn omits flags for non-generic value types (<c>int</c>, enums, plain structs, and
    ///     <c>void</c>, which Mono.Cecil does not mark as a value type) and for
    ///     <c>Nullable&lt;T&gt;</c> itself; reference types, type parameters, generic value types
    ///     (such as <c>ValueTuple&lt;,&gt;</c>), and function pointers each take one flag. A function
    ///     pointer's flag is always 0 and is followed by the flags of its return type and then of
    ///     each parameter (see <see cref="BuildFunctionPointer"/>), so a <c>void</c> return there
    ///     must take none, or every later flag would be read one position early.
    /// </remarks>
    /// <param name="typeRef">The type at this position.</param>
    /// <returns><see langword="true"/> when the position consumes a flag.</returns>
    internal static bool ConsumesNullableFlag(TypeReference typeRef) =>
        typeRef switch
        {
            GenericParameter or FunctionPointerType => true,
            GenericInstanceType git => !git.ElementType.FullName.StartsWith("System.Nullable`1", StringComparison.Ordinal),
            _ => !typeRef.IsValueType && typeRef.FullName != "System.Void",
        };

    /// <summary>
    ///     Consumes the transform flags of one type position (any position other than a by-reference,
    ///     custom-modifier, or pointer wrapper; see <see cref="EnterWrapper"/>) from
    ///     <paramref name="cursor"/>, each flag stream by its own compiler rule.
    /// </summary>
    /// <remarks>
    ///     The C# compiler encodes three independent flag streams over the same pre-order walk of a
    ///     type, and each advances at different nodes, so reading one with another's rule would shift
    ///     every later flag:
    ///     <list type="bullet">
    ///       <item><description>
    ///         <c>NullableAttribute</c>: one flag per position that <see cref="ConsumesNullableFlag"/> accepts
    ///         (not for non-generic value types, <c>void</c>, or <c>Nullable&lt;T&gt;</c> itself).
    ///       </description></item>
    ///       <item><description>
    ///         <c>DynamicAttribute</c>: one flag for every position, value types and <c>Nullable&lt;T&gt;</c>
    ///         included (a constructed type takes one for its own name, none for its containing types),
    ///         and one for every wrapper (see <see cref="EnterWrapper"/>).
    ///       </description></item>
    ///       <item><description>
    ///         <c>NativeIntegerAttribute</c>: one flag for each <c>System.IntPtr</c> or <c>System.UIntPtr</c>
    ///         position only.
    ///       </description></item>
    ///     </list>
    ///     Shared by <see cref="SimplifyCore"/> and <see cref="TypeLinkResolver"/> so the display name and
    ///     the link text can never read the flags differently. Thread-safe for distinct cursors.
    /// </remarks>
    /// <param name="typeRef">The type at this position (not a wrapper).</param>
    /// <param name="cursor">The cursor of the member carrying the type, or <see langword="null"/> for none.</param>
    /// <returns>The flags of the position; all clear when <paramref name="cursor"/> is <see langword="null"/>.</returns>
    internal static TypePosition EnterPosition(TypeReference typeRef, NullabilityCursor? cursor)
    {
        if (cursor == null)
        {
            return default;
        }

        // Read the streams in a fixed order; each one advances only where its own rule says so
        var nullableFlag = ConsumesNullableFlag(typeRef) ? cursor.Next() : (byte)0;
        var isDynamic = cursor.NextDynamic();
        var isNativeInteger = IsNativeIntegerCandidate(typeRef) && cursor.NextNativeInteger();
        return new TypePosition(nullableFlag, isDynamic, isNativeInteger);
    }

    /// <summary>
    ///     Consumes the transform flags of a by-reference, custom-modifier, or pointer wrapper: one
    ///     <c>DynamicAttribute</c> flag (always clear) and nothing from the other streams.
    /// </summary>
    /// <param name="cursor">The cursor of the member carrying the type, or <see langword="null"/>.</param>
    internal static void EnterWrapper(NullabilityCursor? cursor) => cursor?.SkipDynamic(1);

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="typeRef"/> is <c>System.IntPtr</c> or
    ///     <c>System.UIntPtr</c>, the only positions that take a <c>NativeIntegerAttribute</c> flag.
    /// </summary>
    /// <param name="typeRef">The type at a position.</param>
    /// <returns><see langword="true"/> for a native integer candidate.</returns>
    private static bool IsNativeIntegerCandidate(TypeReference typeRef) =>
        typeRef is not TypeSpecification &&
        typeRef.FullName is IntPtrFullName or UIntPtrFullName;

    /// <summary>
    ///     Returns the C# keyword that names the type at a position, or <see langword="null"/> when the
    ///     type has none.
    /// </summary>
    /// <remarks>
    ///     <c>System.Object</c> with a set dynamic flag is <c>dynamic</c>. <c>System.IntPtr</c> and
    ///     <c>System.UIntPtr</c> are <c>nint</c> and <c>nuint</c> when the position's native integer
    ///     flag is set, or always when the module targets a runtime with numeric <c>IntPtr</c> (see
    ///     <see cref="SupportsNumericIntPtr"/>), where <c>nint</c> is merely the keyword of
    ///     <c>System.IntPtr</c>, as <c>int</c> is of <c>System.Int32</c>. Every other C# primitive is its
    ///     alias (<c>int</c>, <c>string</c>). A set dynamic flag on any other type is invalid metadata
    ///     and is ignored, as the compiler does. Reads only metadata; thread-safe.
    /// </remarks>
    /// <param name="typeRef">The type at the position (not a wrapper).</param>
    /// <param name="position">The flags the position consumed (see <see cref="EnterPosition"/>).</param>
    /// <returns>The keyword, or <see langword="null"/>.</returns>
    internal static string? GetKeyword(TypeReference typeRef, TypePosition position)
    {
        if (typeRef is TypeSpecification or GenericParameter)
        {
            return null;
        }

        var fullName = typeRef.FullName;
        if (fullName == ObjectFullName && position.IsDynamic)
        {
            return "dynamic";
        }

        if (fullName is IntPtrFullName or UIntPtrFullName)
        {
            if (!position.IsNativeInteger && !SupportsNumericIntPtr(typeRef.Module))
            {
                return null;
            }

            return fullName == IntPtrFullName ? "nint" : "nuint";
        }

        return Primitives.TryGetValue(fullName, out var alias) ? alias : null;
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="module"/> targets a runtime whose
    ///     <c>System.IntPtr</c> is numeric (.NET 7 or later), so C# writes every <c>System.IntPtr</c> as
    ///     <c>nint</c> and the compiler emits no <c>NativeIntegerAttribute</c>.
    /// </summary>
    /// <remarks>
    ///     Decided from the assembly's <c>TargetFrameworkAttribute</c>: <c>.NETCoreApp</c> version 7 or
    ///     later is numeric; any other framework (<c>.NETStandard</c>, <c>.NETFramework</c>) is not.
    ///     Without the attribute, the version of the referenced <c>System.Runtime</c> or
    ///     <c>System.Private.CoreLib</c> decides. No assembly is resolved. The answer is cached per
    ///     module. Thread-safe.
    /// </remarks>
    /// <param name="module">The module that references the type, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <c>nint</c> is the keyword of <c>System.IntPtr</c> in the module.</returns>
    internal static bool SupportsNumericIntPtr(ModuleDefinition? module) =>
        module != null && NumericIntPtrSupport.GetValue(module, m => new StrongBox<bool>(DetectNumericIntPtr(m))).Value;

    /// <summary>Computes <see cref="SupportsNumericIntPtr"/> for one module.</summary>
    /// <param name="module">The module to inspect.</param>
    /// <returns><see langword="true"/> when the module targets .NET 7 or later.</returns>
    private static bool DetectNumericIntPtr(ModuleDefinition module)
    {
        var targetFramework = module.Assembly?.CustomAttributes
            .FirstOrDefault(a => a.AttributeType.FullName == "System.Runtime.Versioning.TargetFrameworkAttribute")?
            .ConstructorArguments.Select(a => a.Value).OfType<string>().FirstOrDefault();
        if (targetFramework != null)
        {
            return IsNetCoreAppVersionAtLeast7(targetFramework);
        }

        return module.AssemblyReferences.Any(r =>
            r.Name is "System.Runtime" or "System.Private.CoreLib" && r.Version is { Major: >= 7 });
    }

    /// <summary>
    ///     Returns <see langword="true"/> when a target framework moniker such as
    ///     <c>.NETCoreApp,Version=v10.0</c> names .NET 7 or later.
    /// </summary>
    /// <param name="targetFramework">The <c>TargetFrameworkAttribute</c> value.</param>
    /// <returns><see langword="true"/> for <c>.NETCoreApp</c> version 7 or later.</returns>
    internal static bool IsNetCoreAppVersionAtLeast7(string targetFramework)
    {
        const string versionMarker = "Version=v";
        var parts = targetFramework.Split(',');
        if (parts[0].Trim() != ".NETCoreApp")
        {
            return false;
        }

        var versionPart = parts.Skip(1).Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith(versionMarker, StringComparison.Ordinal));
        return versionPart != null &&
               Version.TryParse(versionPart[versionMarker.Length..], out var version) &&
               version.Major >= 7;
    }

    /// <summary>
    ///     Renders an array type with its rank specifiers in C# order, outermost array first, for
    ///     example <c>int[][,]</c> for an array of two-dimensional arrays.
    /// </summary>
    /// <remarks>
    ///     Metadata nests an array of arrays element-first (<c>int[][,]</c> is a rank-1 array whose
    ///     element is a rank-2 array), while C# writes the outermost rank first. Following the C#
    ///     compiler's own display, the walk descends through element arrays that are not
    ///     nullable-annotated, consuming each level's transform flags in pre-order (see
    ///     <see cref="EnterPosition"/>), renders the first non-array element (or the first annotated
    ///     inner array, recursively with its own <c>?</c>), then appends the collected rank specifiers
    ///     outermost first and finally <paramref name="annotationSuffix"/>: <c>string?[]?[]</c> is an
    ///     array of nullable arrays of nullable strings. The array itself must already have consumed
    ///     its own flags. Shared by the display name (this class) and the link text
    ///     (<see cref="TypeLinkResolver"/>), which differ only in how the element type is rendered.
    /// </remarks>
    /// <param name="array">The outermost array type.</param>
    /// <param name="cursor">The cursor of the member carrying the type, or <see langword="null"/>.</param>
    /// <param name="renderElement">Renders the element type (consuming its flags from the same cursor).</param>
    /// <param name="annotationSuffix">The <c>?</c> of the outermost array, or empty.</param>
    /// <returns>The array text.</returns>
    internal static string BuildArray(
        ArrayType array,
        NullabilityCursor? cursor,
        Func<TypeReference, string> renderElement,
        string annotationSuffix)
    {
        var ranks = new StringBuilder(FormatRank(array.Rank));
        var element = array.ElementType;
        while (element is ArrayType inner)
        {
            // An annotated inner array is written on its own, with its own '?', before the outer ranks
            var position = EnterPosition(inner, cursor);
            if (IsAnnotated(inner, position.NullableFlag))
            {
                return BuildArray(inner, cursor, renderElement, "?") + ranks + annotationSuffix;
            }

            ranks.Append(FormatRank(inner.Rank));
            element = inner.ElementType;
        }

        return renderElement(element) + ranks + annotationSuffix;
    }

    /// <summary>Formats one rank specifier: <c>[]</c> for rank 1, <c>[,]</c> for rank 2, and so on.</summary>
    /// <param name="rank">The array rank.</param>
    /// <returns>The rank specifier.</returns>
    private static string FormatRank(int rank) => "[" + new string(',', Math.Max(0, rank - 1)) + "]";

    /// <summary>
    ///     Renders a C# tuple type as <c>(A, B)</c> or <c>(A a, B b)</c> when element names are
    ///     available, flattening the nested <c>TRest</c> encoding used for tuples of eight or more elements.
    /// </summary>
    /// <remarks>
    ///     The tuple type itself must already have consumed its own nullable flag. Element names are
    ///     read from the cursor up front (they precede nested tuple names in the compiler encoding);
    ///     element types are then rendered in order through <paramref name="renderElement"/>, which
    ///     consumes the nullable flags of each element, and of the <c>TRest</c> position, in pre-order.
    /// </remarks>
    /// <param name="tuple">The tuple type (see <see cref="IsTupleType"/>).</param>
    /// <param name="nullability">The cursor providing nullable flags and tuple element names, or <see langword="null"/>.</param>
    /// <param name="renderElement">Renders one element type (consuming its flags from the same cursor).</param>
    /// <param name="renderName">
    ///     Renders one element name, or <see langword="null"/> to write names as they are; a Markdown
    ///     caller passes an escaping function so a name such as <c>_id</c> renders literally.
    /// </param>
    /// <returns>The tuple text, for example <c>(int Id, string? Name)</c>.</returns>
    internal static string BuildTuple(
        GenericInstanceType tuple,
        NullabilityCursor? nullability,
        Func<TypeReference, string> renderElement,
        Func<string, string>? renderName = null)
    {
        var names = (nullability?.TakeTupleNames(CountTupleElements(tuple)) ?? Array.Empty<string?>())
            .Select(n => string.IsNullOrEmpty(n) || renderName == null ? n : renderName(n))
            .ToArray();
        var elements = new List<string>();
        var index = 0;
        AppendTupleElements(tuple, nullability, renderElement, names, ref index, elements);
        return "(" + string.Join(", ", elements) + ")";
    }

    /// <summary>Counts the flattened element count of a tuple, following the <c>TRest</c> nesting.</summary>
    /// <param name="tuple">The tuple type.</param>
    /// <returns>The total number of tuple elements.</returns>
    private static int CountTupleElements(GenericInstanceType tuple) =>
        tuple.GenericArguments.Count == 8 && IsTupleType(tuple.GenericArguments[7])
            ? 7 + CountTupleElements((GenericInstanceType)tuple.GenericArguments[7])
            : tuple.GenericArguments.Count;

    /// <summary>Appends the rendered elements of one tuple (and its <c>TRest</c> tail) to <paramref name="elements"/>.</summary>
    /// <param name="tuple">The tuple type.</param>
    /// <param name="nullability">The cursor for nullable flags.</param>
    /// <param name="renderElement">Element renderer.</param>
    /// <param name="names">Flattened element names.</param>
    /// <param name="index">Running index into <paramref name="names"/>.</param>
    /// <param name="elements">Destination list.</param>
    private static void AppendTupleElements(
        GenericInstanceType tuple,
        NullabilityCursor? nullability,
        Func<TypeReference, string> renderElement,
        string?[] names,
        ref int index,
        List<string> elements)
    {
        var arguments = tuple.GenericArguments;
        for (var i = 0; i < arguments.Count; i++)
        {
            if (i == 7 && arguments.Count == 8 && IsTupleType(arguments[7]))
            {
                // The TRest position consumes its own transform flags, then contributes its elements inline
                EnterPosition(arguments[7], nullability);
                AppendTupleElements((GenericInstanceType)arguments[7], nullability, renderElement, names, ref index, elements);
                continue;
            }

            var text = renderElement(arguments[i]);
            var name = index < names.Length ? names[index] : null;
            index++;
            elements.Add(string.IsNullOrEmpty(name) ? text : $"{text} {name}");
        }
    }

    /// <summary>
    ///     Renders a function pointer type in C# syntax, for example <c>delegate*&lt;int, void&gt;</c>,
    ///     <c>delegate* unmanaged[Cdecl, SuppressGCTransition]&lt;int, int&gt;</c>, or
    ///     <c>delegate*&lt;ref int, out string?, ref readonly int&gt;</c>.
    /// </summary>
    /// <remarks>
    ///     Shared by the display name (this class) and the link text (<see cref="TypeLinkResolver"/>),
    ///     which differ only in how each part type is rendered and whether the punctuation is
    ///     Markdown-escaped. The function pointer itself must already have consumed its own transform
    ///     flags. The compiler encodes the flags of the return type before those of the parameters,
    ///     so the return type is rendered first and the parameters next, in order, through
    ///     <paramref name="renderType"/>; the text is then assembled with the return type last, as
    ///     C# writes it. Before each slot is rendered, one dynamic flag is skipped for every custom
    ///     modifier and by-reference wrapper peeled from it (see <see cref="EnterWrapper"/>).
    ///     Reference kinds are read from the custom modifiers metadata uses for them,
    ///     since a function pointer's parameters have no parameter rows (see
    ///     <see cref="PeelFunctionPointerSlot"/>), and the calling convention from
    ///     <see cref="FormatCallingConvention"/>. The <c>managed</c> keyword is never shown: metadata
    ///     cannot tell <c>delegate* managed&lt;…&gt;</c> from <c>delegate*&lt;…&gt;</c>. Stateless apart
    ///     from the flags <paramref name="renderType"/> consumes; thread-safe for distinct cursors.
    /// </remarks>
    /// <param name="functionPointer">The function pointer type to render.</param>
    /// <param name="cursor">The cursor of the member carrying the type, or <see langword="null"/>.</param>
    /// <param name="renderType">
    ///     Renders one return or parameter type, after its reference-kind and calling-convention
    ///     modifiers have been removed (consuming its transform flags from <paramref name="cursor"/>).
    /// </param>
    /// <param name="escapeMarkdown">
    ///     <see langword="null"/> for plain text; for Markdown, the escaping function applied to the
    ///     calling convention names, and the punctuation is then written escaped (<c>\*</c>,
    ///     <c>\&lt;</c>, <c>\&gt;</c>) so the text renders literally.
    /// </param>
    /// <returns>The function pointer text.</returns>
    internal static string BuildFunctionPointer(
        FunctionPointerType functionPointer,
        NullabilityCursor? cursor,
        Func<TypeReference, string> renderType,
        Func<string, string>? escapeMarkdown = null)
    {
        // The return type first: its flags precede the parameters' in the compiler encoding
        var returnSlot = PeelFunctionPointerSlot(functionPointer.ReturnType, isReturn: true);
        cursor?.SkipDynamic(returnSlot.WrapperCount);
        var returnText = returnSlot.Prefix + renderType(returnSlot.Type);

        // Then every parameter, in order
        var parts = new List<string>(functionPointer.Parameters.Count + 1);
        foreach (var parameter in functionPointer.Parameters)
        {
            var slot = PeelFunctionPointerSlot(parameter.ParameterType, isReturn: false);
            cursor?.SkipDynamic(slot.WrapperCount);
            parts.Add(slot.Prefix + renderType(slot.Type));
        }

        parts.Add(returnText);

        // Assemble delegate*{convention}<parameters..., return>
        var convention = FormatCallingConvention(functionPointer.CallingConvention, returnSlot.CallingConventions, escapeMarkdown);
        return escapeMarkdown == null
            ? $"delegate*{convention}<{string.Join(", ", parts)}>"
            : $"delegate\\*{convention}\\<{string.Join(", ", parts)}\\>";
    }

    /// <summary>
    ///     Separates the return or one parameter of a function pointer into its C# reference-kind
    ///     prefix, the calling convention modifiers it carries, and the type to render.
    /// </summary>
    /// <remarks>
    ///     A function pointer has no parameter rows, so metadata encodes everything as custom
    ///     modifiers around a by-reference type: <c>out</c> is <c>modreq(OutAttribute)</c>, <c>in</c>
    ///     is <c>modreq(InAttribute)</c>, a <c>ref readonly</c> parameter is
    ///     <c>modopt(RequiresLocationAttribute)</c>, and a <c>ref readonly</c> return is
    ///     <c>modreq(InAttribute)</c>. The calling conventions of <c>unmanaged[A, B]</c> are
    ///     <c>modopt(CallConvA)</c> and <c>modopt(CallConvB)</c> on the return type, outermost first.
    ///     Modifiers are read in any order until the by-reference type (or the plain type) is reached;
    ///     any other modifier is dropped, as everywhere else in a signature. Pure and thread-safe.
    /// </remarks>
    /// <param name="type">The return or parameter type, with its modifiers.</param>
    /// <param name="isReturn">Whether <paramref name="type"/> is the return type (<c>in</c> then means <c>ref readonly</c>).</param>
    /// <returns>
    ///     The prefix (<c>"ref "</c>, <c>"out "</c>, <c>"in "</c>, <c>"ref readonly "</c>, or empty), the
    ///     calling convention names in source order without the <c>CallConv</c> prefix, the type
    ///     to render (the by-reference element type for a by-reference slot), and the number of
    ///     custom modifier and by-reference wrappers peeled (each takes one dynamic flag).
    /// </returns>
    private static (string Prefix, IReadOnlyList<string> CallingConventions, TypeReference Type, int WrapperCount) PeelFunctionPointerSlot(TypeReference type, bool isReturn)
    {
        // Read the modifiers outermost first until the by-reference or plain type is reached
        var conventions = new List<string>();
        var modifiers = new HashSet<string>(StringComparer.Ordinal);
        var wrapperCount = 0;
        while (type is IModifierType modified)
        {
            var modifier = modified.ModifierType;
            if (modified is OptionalModifierType && IsCallingConventionModifier(modifier))
            {
                conventions.Add(modifier.Name[CallingConventionPrefix.Length..]);
            }
            else
            {
                modifiers.Add(modifier.FullName);
            }

            wrapperCount++;
            type = modified.ElementType;
        }

        // A by-value slot has no prefix; a by-reference one is named by the modifiers it carried
        return type is ByReferenceType byReference
            ? (GetFunctionPointerRefPrefix(modifiers, isReturn), conventions, byReference.ElementType, wrapperCount + 1)
            : (string.Empty, conventions, type, wrapperCount);
    }

    /// <summary>
    ///     Returns the C# reference-kind keyword of a by-reference function pointer slot from the
    ///     full names of the custom modifiers around it.
    /// </summary>
    /// <param name="modifiers">The full names of the slot's non-calling-convention modifiers.</param>
    /// <param name="isReturn">Whether the slot is the return type (<c>InAttribute</c> then means <c>ref readonly</c>).</param>
    /// <returns><c>"out "</c>, <c>"in "</c>, <c>"ref readonly "</c>, or <c>"ref "</c>.</returns>
    private static string GetFunctionPointerRefPrefix(HashSet<string> modifiers, bool isReturn)
    {
        if (modifiers.Contains("System.Runtime.InteropServices.OutAttribute"))
        {
            return "out ";
        }

        if (modifiers.Contains("System.Runtime.InteropServices.InAttribute"))
        {
            return isReturn ? "ref readonly " : "in ";
        }

        return modifiers.Contains("System.Runtime.CompilerServices.RequiresLocationAttribute") ? "ref readonly " : "ref ";
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="modifier"/> is one of the
    ///     <c>System.Runtime.CompilerServices.CallConv*</c> types that name an unmanaged calling convention.
    /// </summary>
    /// <param name="modifier">The type of a custom modifier.</param>
    /// <returns><see langword="true"/> for a calling convention type.</returns>
    private static bool IsCallingConventionModifier(TypeReference modifier) =>
        modifier.Namespace == "System.Runtime.CompilerServices" &&
        modifier.Name.Length > CallingConventionPrefix.Length &&
        modifier.Name.StartsWith(CallingConventionPrefix, StringComparison.Ordinal);

    /// <summary>
    ///     Returns the calling convention text of a function pointer, with a leading space: empty for
    ///     a managed function pointer, <c>" unmanaged"</c>, or <c>" unmanaged[Cdecl, …]"</c>.
    /// </summary>
    /// <remarks>
    ///     <c>Default</c> is a managed function pointer, written with or without <c>managed</c> in
    ///     source; nothing is shown. A single <c>Cdecl</c>, <c>Stdcall</c>, <c>Thiscall</c>, or
    ///     <c>Fastcall</c> convention is stored in the calling convention itself; bare
    ///     <c>unmanaged</c> and any list of conventions are stored as <c>Unmanaged</c> plus the
    ///     <c>CallConv*</c> modifiers of the return type, which are listed after any convention the
    ///     calling convention itself names. Any other value, which only IL or C++/CLI can produce
    ///     (<c>VarArg</c>), is shown best effort as <c>unmanaged[VarArg]</c>.
    /// </remarks>
    /// <param name="callingConvention">The function pointer's calling convention.</param>
    /// <param name="modifierConventions">The calling convention names read from the return type's modifiers.</param>
    /// <param name="escapeMarkdown">The Markdown escaping function for the names, or <see langword="null"/> for plain text.</param>
    /// <returns>The calling convention text, with a leading space when not empty.</returns>
    private static string FormatCallingConvention(
        MethodCallingConvention callingConvention,
        IReadOnlyList<string> modifierConventions,
        Func<string, string>? escapeMarkdown)
    {
        // A managed function pointer shows no calling convention
        if (callingConvention == MethodCallingConvention.Default)
        {
            return string.Empty;
        }

        // The convention stored in the calling convention itself comes before the modifier list
        string[] stored = callingConvention switch
        {
            MethodCallingConvention.C => ["Cdecl"],
            MethodCallingConvention.StdCall => ["Stdcall"],
            MethodCallingConvention.ThisCall => ["Thiscall"],
            MethodCallingConvention.FastCall => ["Fastcall"],
            MethodCallingConvention.Unmanaged => [],
            _ => [callingConvention.ToString()],
        };

        var names = stored
            .Concat(modifierConventions)
            .Select(n => escapeMarkdown == null ? n : escapeMarkdown(n))
            .ToList();
        return names.Count == 0 ? " unmanaged" : $" unmanaged[{string.Join(", ", names)}]";
    }

    /// <summary>Applies Rules 0–12 to produce a simplified type name.</summary>
    /// <remarks>
    ///     Shared implementation behind both public/internal <c>Simplify</c> overloads. It recurses
    ///     through the type tree; a by-reference, custom-modifier, or pointer wrapper consumes only a
    ///     dynamic flag (see <see cref="EnterWrapper"/>), and every other position consumes its
    ///     transform flags in pre-order through <see cref="EnterPosition"/> (Rules 7, 11, and 12), so
    ///     the <c>?</c> suffix, <c>dynamic</c>, and <c>nint</c> are applied per position rather than as
    ///     a post-processing step.
    /// </remarks>
    /// <param name="typeRef">The Mono.Cecil type reference to simplify.</param>
    /// <param name="contextNamespace">The namespace of the enclosing type, used for prefix stripping.</param>
    /// <param name="nullability">The transform flag cursor, or <see langword="null"/> for no annotations.</param>
    /// <returns>A simplified C# type name including any nullable-reference <c>?</c> suffixes.</returns>
    private static string SimplifyCore(TypeReference typeRef, string contextNamespace, NullabilityCursor? nullability)
    {
        // Rule 0: byref parameter types (ref/out/in) — Cecil marks these with a trailing "&"
        // on the type name; the caller is responsible for rendering the ref/out/in keyword,
        // this rule only unwraps to the underlying element type for display purposes. Custom
        // modifiers (modreq/modopt, e.g. the modreq(InAttribute) wrapped around an `in`
        // parameter of a virtual member, or modreq(IsVolatile) on a volatile field) carry no
        // meaning for a reader and are unwrapped the same way. Each wrapper consumes one
        // (always clear) dynamic flag and no nullable flag.
        if (typeRef is ByReferenceType byRef)
        {
            EnterWrapper(nullability);
            return SimplifyCore(byRef.ElementType, contextNamespace, nullability);
        }

        if (typeRef is IModifierType modified)
        {
            EnterWrapper(nullability);
            return SimplifyCore(modified.ElementType, contextNamespace, nullability);
        }

        // Unsafe pointer types render as the pointed-at type followed by '*'. The compiler encodes
        // no nullable flag for the pointer itself (only for the pointed-at type, when it takes one)
        if (typeRef is PointerType pointer)
        {
            EnterWrapper(nullability);
            return SimplifyCore(pointer.ElementType, contextNamespace, nullability) + "*";
        }

        // Every other type position consumes its transform flags, in pre-order
        var position = EnterPosition(typeRef, nullability);
        var suffix = IsAnnotated(typeRef, position.NullableFlag) ? "?" : string.Empty;
        return SimplifyPosition(typeRef, contextNamespace, nullability, position, suffix);
    }

    /// <summary>Renders a type position whose own transform flags have already been consumed.</summary>
    /// <remarks>
    ///     The switch-expression arms are ordered by structural specificity: composite types (array,
    ///     nullable generic, generic instance) are tested before keywords and plain types to
    ///     ensure that, for example, <c>int?</c> (Nullable&lt;int&gt;) is handled by Rule 3 rather than
    ///     the keyword arm.
    /// </remarks>
    /// <param name="typeRef">The type at the position (not a wrapper).</param>
    /// <param name="contextNamespace">The namespace of the enclosing type, used for prefix stripping.</param>
    /// <param name="nullability">The transform flag cursor, positioned after the position's own flags.</param>
    /// <param name="position">The flags the position consumed.</param>
    /// <param name="suffix">The nullable-reference <c>?</c> of the position, or empty.</param>
    /// <returns>The simplified C# type name of the position.</returns>
    private static string SimplifyPosition(TypeReference typeRef, string contextNamespace, NullabilityCursor? nullability, TypePosition position, string suffix) =>
        typeRef switch
        {
            // Rule 2: array types render the element type, then the rank specifiers outermost first
            ArrayType arr
                => BuildArray(arr, nullability, e => SimplifyCore(e, contextNamespace, nullability), suffix),

            // Rule 3a: C# tuples render as (A a, B b) rather than ValueTuple<A, B>
            GenericInstanceType tuple when IsTupleType(tuple)
                => BuildTuple(tuple, nullability, e => SimplifyCore(e, contextNamespace, nullability)) + suffix,

            // Rule 10: function pointers render in C# syntax, delegate*<int, void>; the return type
            // and the parameters consume their own flags (never annotated itself, so no suffix)
            FunctionPointerType functionPointer
                => BuildFunctionPointer(functionPointer, nullability, t => SimplifyCore(t, contextNamespace, nullability)),

            // Rule 3: Nullable<T> is represented as T?
            GenericInstanceType { GenericArguments.Count: 1 } git
                when git.ElementType.FullName.StartsWith("System.Nullable", StringComparison.Ordinal)
                => SimplifyCore(git.GenericArguments[0], contextNamespace, nullability) + "?",

            // Rules 4 & 6: generic types — strip well-known namespace or context namespace, then list args
            GenericInstanceType git
                => BuildGenericName(git, contextNamespace, nullability) + suffix,

            // Rules 1, 11 & 12: C# keywords (primitive aliases, dynamic, nint, nuint)
            _ when GetKeyword(typeRef, position) is { } keyword
                => keyword + suffix,

            // Rule 5: plain named type — strip context namespace prefix when present
            { Namespace: var ns } when ns == contextNamespace
                => StripArity(typeRef.Name) + suffix,

            { Namespace: var ns } when !string.IsNullOrEmpty(ns) && !string.IsNullOrEmpty(contextNamespace) && typeRef.Scope is not AssemblyNameReference && ns.StartsWith(contextNamespace + ".", StringComparison.Ordinal)
                => $"{ns.Substring(contextNamespace.Length + 1)}.{StripArity(typeRef.Name)}{suffix}",

            // Rule 7 (remaining positions): plain type name plus the per-position nullable suffix
            _ => StripArity(typeRef.Name) + suffix,
        };

    /// <summary>Builds the simplified type name for a generic type instance.</summary>
    /// <remarks>
    ///     Extracted from <see cref="SimplifyCore"/> because generic instance handling requires
    ///     three distinct sub-decisions: (1) whether to strip the well-known namespace prefix
    ///     from the container type, (2) whether to apply context-namespace prefix stripping as
    ///     a fallback, and (3) recursive simplification of every type argument. Isolating these
    ///     steps in a named helper keeps <see cref="SimplifyCore"/> readable and avoids a deeply
    ///     nested conditional inside the switch expression. A constructed type nested in a generic
    ///     type renders as the C# chain <c>Outer&lt;int&gt;.Inner&lt;string&gt;</c> (see
    ///     <see cref="TryGetEnclosingGenericSegments"/>); the arguments are rendered first in their
    ///     flattened metadata order, so the nullable flags are consumed exactly as the compiler
    ///     encodes them, and then handed to the segments that own them.
    /// </remarks>
    /// <param name="git">The generic instance type to represent.</param>
    /// <param name="contextNamespace">The namespace of the enclosing type, used for prefix stripping.</param>
    /// <param name="nullability">The nullable flag cursor, positioned at the first generic argument.</param>
    /// <returns>A string of the form <c>Name&lt;Arg1, Arg2&gt;</c> or <c>Outer&lt;Arg1&gt;.Inner&lt;Arg2&gt;</c>.</returns>
    private static string BuildGenericName(GenericInstanceType git, string contextNamespace, NullabilityCursor? nullability)
    {
        var args = git.GenericArguments.Select(a => SimplifyCore(a, contextNamespace, nullability)).ToList();
        var segments = TryGetEnclosingGenericSegments(git);
        if (segments == null)
        {
            return $"{SimplifyContainerName(git.ElementType, contextNamespace)}<{string.Join(", ", args)}>";
        }

        // The outermost segment carries the namespace handling; inner segments are plain names
        return string.Join(".", segments.Select((s, i) =>
            FormatSegment(i == 0 ? SimplifyContainerName(s.Segment, contextNamespace) : StripArity(s.Segment.Name), args.GetRange(s.Start, s.Count), "<", ", ", ">")));
    }

    /// <summary>
    ///     Returns the display name of a generic container type: its short name for a well-known
    ///     namespace, otherwise its name relative to <paramref name="contextNamespace"/>, without arity.
    /// </summary>
    /// <param name="container">The open container type (or the outermost segment of a nested chain).</param>
    /// <param name="contextNamespace">The namespace of the enclosing type, used for prefix stripping.</param>
    /// <returns>The container name, for example <c>List</c> or <c>Inner.Box</c>.</returns>
    private static string SimplifyContainerName(TypeReference container, string contextNamespace) =>
        WellKnownNamespaces.Contains(container.Namespace)
            ? StripArity(container.Name)
            : StripArity(ApplyContextStrip(container, contextNamespace));

    /// <summary>
    ///     Formats one segment of a generic type name with its own type arguments, or the bare name
    ///     when the segment declares no type parameters.
    /// </summary>
    /// <param name="name">The segment name, already without arity.</param>
    /// <param name="arguments">The rendered arguments owned by the segment.</param>
    /// <param name="open">The opening bracket text (<c>&lt;</c>, an escaped form for Markdown, or <c>{</c> for an XML documentation ID).</param>
    /// <param name="separator">The text between two arguments (<c>", "</c> for display, <c>","</c> for an XML documentation ID).</param>
    /// <param name="close">The closing bracket text.</param>
    /// <returns>The segment text, for example <c>Outer&lt;int&gt;</c> or <c>Plain</c>.</returns>
    internal static string FormatSegment(string name, IReadOnlyList<string> arguments, string open, string separator, string close) =>
        arguments.Count == 0 ? name : $"{name}{open}{string.Join(separator, arguments)}{close}";

    /// <summary>
    ///     Splits the flattened type arguments of a constructed type among its declaring-type chain,
    ///     outermost type first, when at least one <em>enclosing</em> type owns an argument.
    /// </summary>
    /// <remarks>
    ///     Metadata lists every argument of a constructed nested type on the innermost type
    ///     (<c>Outer`1/Inner`1&lt;A,B&gt;</c>), but C# writes each type's own arguments after its own
    ///     name (<c>Outer&lt;A&gt;.Inner&lt;B&gt;</c>). Returns <see langword="null"/> — keep the
    ///     short single-segment form — for a non-nested type, a type nested only in non-generic types
    ///     (<c>Host.Inner&lt;B&gt;</c> stays <c>Inner&lt;B&gt;</c>), or metadata whose arities do not
    ///     add up (see <see cref="SplitNestedGenericArguments"/>).
    /// </remarks>
    /// <param name="git">The constructed type.</param>
    /// <returns>The segments, or <see langword="null"/> to keep the single-segment form.</returns>
    internal static IReadOnlyList<(TypeReference Segment, int Start, int Count)>? TryGetEnclosingGenericSegments(GenericInstanceType git)
    {
        var segments = SplitNestedGenericArguments(git);
        return segments != null && segments.Take(segments.Count - 1).Any(s => s.Count > 0) ? segments : null;
    }

    /// <summary>
    ///     Splits the flattened type arguments of a constructed type among its declaring-type chain,
    ///     outermost type first, each segment taking as many arguments as the <c>`N</c> arity of its
    ///     own metadata name.
    /// </summary>
    /// <remarks>
    ///     Shared by the display name (this class), the link text (<see cref="TypeLinkResolver"/>), and
    ///     the XML documentation ID (<see cref="DotNetEmitter.ToXmlDocTypeName(TypeReference)"/>) so
    ///     all three hand out arguments the same way. A nested type's generic parameters also include
    ///     copies of its enclosing types' parameters, so only the name suffix tells which arguments
    ///     belong to which segment. Stateless and thread-safe.
    /// </remarks>
    /// <param name="git">The constructed type.</param>
    /// <returns>
    ///     One entry per declaring-type segment (a non-nested type has one), giving the segment's open
    ///     type and its slice of <see cref="GenericInstanceType.GenericArguments"/>; or
    ///     <see langword="null"/> when the arities do not add up to the argument count (metadata
    ///     without <c>`N</c> markers), so callers can fall back to the flattened form.
    /// </returns>
    internal static IReadOnlyList<(TypeReference Segment, int Start, int Count)>? SplitNestedGenericArguments(GenericInstanceType git)
    {
        // Collect the declaring-type chain, outermost type first
        var chain = new List<TypeReference>();
        for (var type = git.ElementType; type != null; type = type.DeclaringType)
        {
            chain.Insert(0, type);
        }

        // Hand out the arguments in order, each segment taking its own arity
        var segments = new List<(TypeReference Segment, int Start, int Count)>(chain.Count);
        var next = 0;
        foreach (var segment in chain)
        {
            var count = GetOwnTypeArity(segment.Name);
            segments.Add((segment, next, count));
            next += count;
        }

        return next == git.GenericArguments.Count ? segments : null;
    }

    /// <summary>
    ///     Returns the number of type parameters a type declares itself, read from the <c>`N</c>
    ///     suffix of its metadata name (for example 1 for <c>Inner`1</c> and 0 for <c>Plain</c>).
    /// </summary>
    /// <remarks>A missing or non-numeric suffix counts as zero.</remarks>
    /// <param name="name">The metadata name of a single type (no namespace or declaring types).</param>
    /// <returns>The type's own generic arity; zero for a non-generic type.</returns>
    private static int GetOwnTypeArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick >= 0 && int.TryParse(name[(tick + 1)..], out var arity) && arity > 0 ? arity : 0;
    }

    /// <summary>Removes the generic arity suffix (e.g. <c>`1</c>) from a type name.</summary>
    /// <remarks>
    ///     Used wherever the arity count carries no meaning for human readers — for example, in
    ///     display names, external-type table entries, and type-page headings. The backtick and
    ///     following digit(s) are dropped entirely. Contrast with <see cref="FlattenArity"/>,
    ///     which replaces the backtick with a hyphen and keeps the digit so that file-system path
    ///     segments remain unique even when both <c>Foo</c> and <c>Foo&lt;T&gt;</c> exist.
    /// </remarks>
    /// <param name="name">The raw type name that may contain a backtick arity suffix.</param>
    /// <returns>The name without the arity suffix.</returns>
    internal static string StripArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick >= 0 ? name.Substring(0, tick) : name;
    }

    /// <summary>
    ///     Converts the IL backtick arity suffix to the brace notation used in generated file names.
    /// </summary>
    /// <remarks>
    ///     For example, <c>Foo`2</c> becomes <c>Foo{2}</c> and <c>Foo</c> is unchanged. Braces cannot
    ///     appear in a C# identifier, so <c>Foo{1}</c> never collides with a real type named <c>Foo1</c>,
    ///     and the arity keeps <c>Foo</c>, <c>Foo&lt;T&gt;</c> and <c>Foo&lt;T1, T2&gt;</c> distinct.
    /// </remarks>
    /// <param name="name">The raw IL type name that may contain a backtick arity suffix.</param>
    /// <returns>The name with the arity in braces.</returns>
    internal static string FlattenArity(string name) => DotNetNames.ArityBraces(name);

    /// <summary>
    ///     Returns the shortest unambiguous name for <paramref name="typeRef"/> relative to
    ///     <paramref name="contextNamespace"/>, stripping that namespace's prefix if present.
    /// </summary>
    /// <remarks>
    ///     Exists as a named helper to encapsulate the context-stripping logic that is shared
    ///     between the plain-type arm of <see cref="SimplifyCore"/> and the generic-container
    ///     name computation in <see cref="BuildGenericName"/>. Returning the raw type name when
    ///     no prefix matches avoids hiding a type behind an incorrect short name when the
    ///     namespace relationship is ambiguous.
    /// </remarks>
    /// <param name="typeRef">The type reference to shorten.</param>
    /// <param name="contextNamespace">The namespace of the enclosing type.</param>
    /// <returns>The shortest name that is unambiguous in the given context.</returns>
    private static string ApplyContextStrip(TypeReference typeRef, string contextNamespace)
    {
        var ns = typeRef.Namespace;

        if (string.IsNullOrEmpty(ns) || ns == contextNamespace)
        {
            return typeRef.Name;
        }

        // Types from another assembly are always shown by their short name: partially-qualifying
        // them against the context namespace ("External.Type") is misleading, because the reader
        // cannot tell that "External" is a namespace of a different assembly
        if (typeRef.Scope is AssemblyNameReference)
        {
            return typeRef.Name;
        }

        // The global (empty) context namespace has no prefix to strip
        if (!string.IsNullOrEmpty(contextNamespace) && ns.StartsWith(contextNamespace + ".", StringComparison.Ordinal))
        {
            return $"{ns.Substring(contextNamespace.Length + 1)}.{typeRef.Name}";
        }

        return typeRef.Name;
    }
}

/// <summary>
///     Walks the transform flags the C# compiler encodes for a member's type, over the positions of
///     the type tree in pre-order (outer type first, then array element or generic arguments left
///     to right): the nullable-reference flags, the tuple element names, the <c>dynamic</c> flags,
///     and the native integer flags.
/// </summary>
/// <remarks>
///     Part of the TypeNameSimplifier unit: it lives in this file so that it stays within the
///     unit's review set. The nullable flags come from the member's <c>NullableAttribute</c> (single-byte form applies to every
///     position; the byte-array form is indexed by position). When the member carries no attribute,
///     every position inherits the inherited <c>NullableContext</c> byte. Flag values: 0 = oblivious,
///     1 = not annotated, 2 = annotated (<c>?</c>). The <c>dynamic</c> flags come from the member's
///     <c>DynamicAttribute</c> (no arguments means only the outermost position is <c>dynamic</c>) and the
///     native integer flags from its <c>NativeIntegerAttribute</c> (no arguments means every
///     <c>System.IntPtr</c>/<c>System.UIntPtr</c> position is native). Each stream has its own index and
///     advances by its own rule (see <see cref="TypeNameSimplifier.EnterPosition"/>). Not thread-safe;
///     create one cursor per type.
/// </remarks>
internal sealed class NullabilityCursor
{
    /// <summary>The fully-qualified name of the compiler-emitted nullable attribute.</summary>
    internal const string NullableAttributeName = "System.Runtime.CompilerServices.NullableAttribute";

    /// <summary>The fully-qualified name of the compiler-emitted tuple element names attribute.</summary>
    internal const string TupleElementNamesAttributeName = "System.Runtime.CompilerServices.TupleElementNamesAttribute";

    /// <summary>The fully-qualified name of the compiler-emitted <c>dynamic</c> attribute.</summary>
    internal const string DynamicAttributeName = "System.Runtime.CompilerServices.DynamicAttribute";

    /// <summary>The fully-qualified name of the compiler-emitted native integer attribute.</summary>
    internal const string NativeIntegerAttributeName = "System.Runtime.CompilerServices.NativeIntegerAttribute";

    /// <summary>Per-position flags, or <see langword="null"/> when every position uses <see cref="_default"/>.</summary>
    private readonly byte[]? _flags;

    /// <summary>The flag returned when no per-position flag is available.</summary>
    private readonly byte _default;

    /// <summary>Flattened tuple element names in compiler order, or <see langword="null"/> when none.</summary>
    private readonly string?[]? _tupleNames;

    /// <summary>Per-position <c>dynamic</c> flags, or <see langword="null"/> when no position is <c>dynamic</c>.</summary>
    private readonly bool[]? _dynamicFlags;

    /// <summary>Per-candidate native integer flags, or <see langword="null"/> when none is given.</summary>
    private readonly bool[]? _nativeIntegerFlags;

    /// <summary>Whether every native integer candidate is native (parameterless <c>NativeIntegerAttribute</c>).</summary>
    private readonly bool _allNativeIntegers;

    /// <summary>Index of the next per-position flag.</summary>
    private int _index;

    /// <summary>Index of the next tuple element name.</summary>
    private int _nameIndex;

    /// <summary>Index of the next <c>dynamic</c> flag.</summary>
    private int _dynamicIndex;

    /// <summary>Index of the next native integer flag.</summary>
    private int _nativeIntegerIndex;

    /// <summary>Initializes a new instance of <see cref="NullabilityCursor"/>.</summary>
    /// <param name="flags">Per-position flags, or <see langword="null"/>.</param>
    /// <param name="defaultFlag">The flag used when <paramref name="flags"/> is null or exhausted.</param>
    /// <param name="tupleNames">Flattened tuple element names, or <see langword="null"/>.</param>
    /// <param name="dynamicFlags">Per-position <c>dynamic</c> flags, or <see langword="null"/>.</param>
    /// <param name="nativeIntegerFlags">Per-candidate native integer flags, or <see langword="null"/>.</param>
    /// <param name="allNativeIntegers">Whether every native integer candidate is native.</param>
    private NullabilityCursor(
        byte[]? flags,
        byte defaultFlag,
        string?[]? tupleNames = null,
        bool[]? dynamicFlags = null,
        bool[]? nativeIntegerFlags = null,
        bool allNativeIntegers = false)
    {
        _flags = flags;
        _default = defaultFlag;
        _tupleNames = tupleNames;
        _dynamicFlags = dynamicFlags;
        _nativeIntegerFlags = nativeIntegerFlags;
        _allNativeIntegers = allNativeIntegers;
    }

    /// <summary>Creates a cursor that annotates only the outermost position, matching the legacy boolean behavior.</summary>
    /// <param name="annotated">Whether the outermost position is a nullable reference type.</param>
    /// <returns>A new cursor.</returns>
    internal static NullabilityCursor ForOutermostFlag(bool annotated) =>
        new(new byte[] { annotated ? (byte)2 : (byte)0 }, 0);

    /// <summary>Creates a cursor from a member's custom attributes and the inherited nullable context.</summary>
    /// <param name="attributes">The attributes of the member, return parameter, or parameter.</param>
    /// <param name="context">The inherited <c>NullableContext</c> byte (0 when none).</param>
    /// <returns>A new cursor.</returns>
    internal static NullabilityCursor ForAttributes(IEnumerable<CustomAttribute> attributes, byte context)
    {
        var attributeList = attributes as IList<CustomAttribute> ?? attributes.ToList();
        var tupleNames = ReadTupleNames(attributeList);
        var (flags, defaultFlag) = ReadNullableFlags(attributeList, context);

        // A parameterless DynamicAttribute marks only the outermost position
        var dynamicFlags = ReadBooleanFlags(attributeList, DynamicAttributeName, out var dynamicParameterless);
        if (dynamicParameterless)
        {
            dynamicFlags = [true];
        }

        // A parameterless NativeIntegerAttribute marks every IntPtr/UIntPtr position
        var nativeIntegerFlags = ReadBooleanFlags(attributeList, NativeIntegerAttributeName, out var allNativeIntegers);
        return new NullabilityCursor(flags, defaultFlag, tupleNames, dynamicFlags, nativeIntegerFlags, allNativeIntegers);
    }

    /// <summary>Reads the nullable flags of a <c>NullableAttribute</c>, if present.</summary>
    /// <param name="attributes">The attributes to search.</param>
    /// <param name="context">The inherited <c>NullableContext</c> byte, used when no per-position flag applies.</param>
    /// <returns>The per-position flags (or <see langword="null"/>) and the default flag.</returns>
    private static (byte[]? Flags, byte Default) ReadNullableFlags(IList<CustomAttribute> attributes, byte context)
    {
        var attribute = attributes.FirstOrDefault(a => a.AttributeType.FullName == NullableAttributeName);
        if (attribute == null || attribute.ConstructorArguments.Count == 0)
        {
            return (null, context);
        }

        return attribute.ConstructorArguments[0].Value switch
        {
            byte single => (null, single),
            CustomAttributeArgument[] array => (array.Select(a => a.Value is byte b ? b : (byte)0).ToArray(), context),
            _ => (null, context),
        };
    }

    /// <summary>Reads the Boolean transform flags of a <c>DynamicAttribute</c> or <c>NativeIntegerAttribute</c>.</summary>
    /// <param name="attributes">The attributes to search.</param>
    /// <param name="attributeName">The full name of the attribute.</param>
    /// <param name="isParameterless">Set when the attribute is present without arguments.</param>
    /// <returns>The per-position flags, or <see langword="null"/> when absent or parameterless.</returns>
    private static bool[]? ReadBooleanFlags(IList<CustomAttribute> attributes, string attributeName, out bool isParameterless)
    {
        var attribute = attributes.FirstOrDefault(a => a.AttributeType.FullName == attributeName);
        isParameterless = attribute is { ConstructorArguments.Count: 0 };
        return attribute is { ConstructorArguments.Count: > 0 } &&
               attribute.ConstructorArguments[0].Value is CustomAttributeArgument[] array
            ? array.Select(a => a.Value is true).ToArray()
            : null;
    }

    /// <summary>Reads the flattened tuple element names from a <c>TupleElementNamesAttribute</c>, if present.</summary>
    /// <param name="attributes">The attributes to search.</param>
    /// <returns>The names (null entries for unnamed elements), or <see langword="null"/> when absent.</returns>
    private static string?[]? ReadTupleNames(IEnumerable<CustomAttribute> attributes)
    {
        var attribute = attributes.FirstOrDefault(a => a.AttributeType.FullName == TupleElementNamesAttributeName);
        if (attribute != null &&
            attribute.ConstructorArguments.Count > 0 &&
            attribute.ConstructorArguments[0].Value is CustomAttributeArgument[] array)
        {
            return array.Select(a => a.Value as string).ToArray();
        }

        return null;
    }

    /// <summary>Takes the next <paramref name="count"/> tuple element names, advancing the cursor.</summary>
    /// <param name="count">The number of element names needed.</param>
    /// <returns>The names; entries are <see langword="null"/> when unnamed or unavailable.</returns>
    internal string?[] TakeTupleNames(int count)
    {
        var result = new string?[count];
        for (var i = 0; i < count; i++)
        {
            if (_tupleNames != null && _nameIndex < _tupleNames.Length)
            {
                result[i] = _tupleNames[_nameIndex];
            }

            _nameIndex++;
        }

        return result;
    }

    /// <summary>Returns the flag for the next type position and advances the cursor.</summary>
    /// <remarks>
    ///     When a per-position flag array is present it is consumed in order. Once the array is
    ///     exhausted (or when there is no array), every further call returns the context default
    ///     passed at construction (the single-byte attribute value, or the inherited
    ///     <c>NullableContext</c>), never 0 or the last array value.
    /// </remarks>
    /// <returns>0 (oblivious), 1 (not annotated), or 2 (annotated).</returns>
    internal byte Next()
    {
        if (_flags != null && _index < _flags.Length)
        {
            return _flags[_index++];
        }

        return _default;
    }

    /// <summary>Returns the <c>dynamic</c> flag of the next position and advances the cursor.</summary>
    /// <remarks>
    ///     A position past the end of the flags, or of a member without a <c>DynamicAttribute</c>, is
    ///     not <c>dynamic</c>.
    /// </remarks>
    /// <returns><see langword="true"/> when the position is <c>dynamic</c>.</returns>
    internal bool NextDynamic()
    {
        var index = _dynamicIndex++;
        return _dynamicFlags != null && index < _dynamicFlags.Length && _dynamicFlags[index];
    }

    /// <summary>Skips <paramref name="count"/> <c>dynamic</c> flags (those of wrappers, which are never <c>dynamic</c>).</summary>
    /// <param name="count">The number of flags to skip.</param>
    internal void SkipDynamic(int count) => _dynamicIndex += count;

    /// <summary>Returns the native integer flag of the next <c>System.IntPtr</c>/<c>System.UIntPtr</c> position and advances the cursor.</summary>
    /// <remarks>
    ///     Every candidate is native for a parameterless <c>NativeIntegerAttribute</c>; a position past
    ///     the end of the flags, or of a member without the attribute, is not.
    /// </remarks>
    /// <returns><see langword="true"/> when the position is <c>nint</c> or <c>nuint</c>.</returns>
    internal bool NextNativeInteger()
    {
        if (_allNativeIntegers)
        {
            return true;
        }

        var index = _nativeIntegerIndex++;
        return _nativeIntegerFlags != null && index < _nativeIntegerFlags.Length && _nativeIntegerFlags[index];
    }
}
