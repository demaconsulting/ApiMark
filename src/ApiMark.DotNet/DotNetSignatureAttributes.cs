// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using Mono.Cecil;

namespace ApiMark.DotNet;

/// <summary>
///     Decides which attributes of a type, member, parameter, or return value are part of the caller's contract
///     and writes them in C# syntax for the signature blocks that <see cref="DotNetEmitter"/> builds.
/// </summary>
/// <remarks>
///     <para>
///         A signature must tell a reader how to call the API, so it shows the attributes that change the call or
///         the compiler's analysis of it, and only those, to keep the output compact. An attribute is shown when its
///         type is on a fixed allow-list matched by full name (<c>AttributeUsage</c>, <c>LibraryImport</c>, the
///         nullable-analysis attributes, the caller-information attributes, <c>Experimental</c>, and
///         <c>EditorBrowsable</c>; a polyfill of one of them is shown too), or when its type is a public attribute
///         the documented module defines itself (see <see cref="IsShown"/>). The <c>DllImport</c> pseudo-attribute,
///         which metadata stores as P/Invoke flags rather than as an attribute, is rebuilt from those flags (see
///         <see cref="BuildDllImport"/>). Every other attribute is hidden: compiler-generated attributes repeat what
///         the C# syntax of the signature already shows, and tooling attributes do not concern callers.
///         <c>[Flags]</c>, <c>[Obsolete]</c>, and <c>[SetsRequiredMembers]</c> are written by
///         <see cref="DotNetEmitter"/> itself and are never on the allow-list, so they are never written twice.
///     </para>
///     <para>
///         Each attribute is written with its short name without the <c>Attribute</c> suffix and its arguments as
///         C# literals, positional arguments first, then named properties, then named fields (see
///         <see cref="TryFormatAttribute"/>). An attribute whose arguments cannot be decoded, because the assembly
///         that defines an enum argument's type cannot be found, is left out rather than shown with wrong
///         arguments. Accessor-level attributes and other attribute targets (<c>[field: ...]</c>) are not shown,
///         except the null-state attributes the compiler moves from a property to its accessors, which are shown
///         on the property where the source writes them (see <see cref="FormatMovedPropertyAttributes"/>).
///     </para>
///     <para>
///         Stateless and thread-safe: reads metadata only, but may load an argument's assembly through the
///         module's assembly resolver.
///     </para>
/// </remarks>
internal static class DotNetSignatureAttributes
{
    /// <summary>The suffix C# lets an attribute name omit.</summary>
    private const string AttributeSuffix = "Attribute";

    /// <summary>The full name of the attribute that marks a method as a source-generated P/Invoke.</summary>
    private const string LibraryImportAttributeFullName = "System.Runtime.InteropServices.LibraryImportAttribute";

    /// <summary>
    ///     The full names of the framework attributes that are part of a caller's contract, shown wherever they
    ///     appear. Matched by full name regardless of the defining assembly, so a polyfill is shown too.
    /// </summary>
    private static readonly FrozenSet<string> ContractAttributeNames = new[]
    {
        // Where an attribute class may be applied
        "System.AttributeUsageAttribute",

        // The native entry point of a source-generated P/Invoke
        LibraryImportAttributeFullName,

        // Null-state flow the compiler checks at every call site
        "System.Diagnostics.CodeAnalysis.AllowNullAttribute",
        "System.Diagnostics.CodeAnalysis.DisallowNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullIfNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnIfAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullWhenAttribute",

        // Arguments the compiler fills in from the call site
        "System.Runtime.CompilerServices.CallerMemberNameAttribute",
        "System.Runtime.CompilerServices.CallerFilePathAttribute",
        "System.Runtime.CompilerServices.CallerLineNumberAttribute",
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute",

        // Preview and hidden status
        "System.Diagnostics.CodeAnalysis.ExperimentalAttribute",
        "System.ComponentModel.EditorBrowsableAttribute",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    ///     The full names of the null-state attributes that C# writes on a property but the compiler emits on its
    ///     accessors (see <see cref="FormatMovedPropertyAttributes"/>).
    /// </summary>
    private static readonly FrozenSet<string> MovedPropertyAttributeNames = new[]
    {
        "System.Diagnostics.CodeAnalysis.AllowNullAttribute",
        "System.Diagnostics.CodeAnalysis.DisallowNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullAttribute",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    ///     Builds the attribute lines that precede the declaration of a type or member: a rebuilt
    ///     <c>[DllImport(...)]</c> for a P/Invoke method first, then every shown attribute in metadata (source)
    ///     order, one per line.
    /// </summary>
    /// <remarks>
    ///     A method declared with <c>[LibraryImport]</c> is not given a <c>[DllImport]</c> line even when the source
    ///     generator implemented it as a P/Invoke: the <c>[LibraryImport]</c> line states the contract the author
    ///     wrote, and the generated P/Invoke is an implementation detail.
    /// </remarks>
    /// <param name="provider">The type or member being declared.</param>
    /// <param name="contextNamespace">Used to simplify the attribute and argument type names.</param>
    /// <returns>The lines, each followed by a line feed, or <see cref="string.Empty"/> when none is shown.</returns>
    internal static string BuildAttributeLines(ICustomAttributeProvider provider, string contextNamespace)
    {
        var builder = new StringBuilder();

        // The DllImport pseudo-attribute lives in the P/Invoke metadata, not in the custom attributes
        if (provider is MethodDefinition { IsPInvokeImpl: true, HasPInvokeInfo: true } method &&
            !method.CustomAttributes.Any(a => a.AttributeType.FullName == LibraryImportAttributeFullName))
        {
            builder.Append(BuildDllImport(method)).Append('\n');
        }

        foreach (var attribute in FormatShownAttributes(provider, contextNamespace))
        {
            builder.Append(attribute).Append('\n');
        }

        // The compiler moves a property's null-state attributes to its accessors; show them where source writes them
        if (provider is PropertyDefinition property)
        {
            foreach (var attribute in FormatMovedPropertyAttributes(property, contextNamespace))
            {
                builder.Append(attribute).Append('\n');
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Returns the null-state attributes that the compiler moved from a property to its accessors, in the order
    ///     getter return value, then setter <c>value</c> parameter, each written as <c>[Name]</c>.
    /// </summary>
    /// <remarks>
    ///     C# writes <c>[MaybeNull]</c>, <c>[NotNull]</c>, <c>[AllowNull]</c>, and <c>[DisallowNull]</c> on the
    ///     property, but the compiler emits <c>MaybeNull</c> and <c>NotNull</c> only on the getter's return value
    ///     and <c>AllowNull</c> and <c>DisallowNull</c> only on the setter's <c>value</c> parameter, so the property
    ///     itself carries none of them. Only these four are taken from the accessors; every other accessor
    ///     attribute stays hidden.
    /// </remarks>
    /// <param name="property">The property or indexer.</param>
    /// <param name="contextNamespace">Used to simplify the attribute type names.</param>
    /// <returns>The formatted attributes.</returns>
    private static IEnumerable<string> FormatMovedPropertyAttributes(PropertyDefinition property, string contextNamespace)
    {
        var getterReturn = property.GetMethod?.MethodReturnType;
        var setterValue = property.SetMethod is { HasParameters: true } setter ? setter.Parameters[^1] : null;
        var providers = new ICustomAttributeProvider?[] { getterReturn, setterValue };
        foreach (var provider in providers.OfType<ICustomAttributeProvider>().Where(p => p.HasCustomAttributes))
        {
            foreach (var attribute in provider.CustomAttributes.Where(a => MovedPropertyAttributeNames.Contains(a.AttributeType.FullName)))
            {
                if (TryFormatAttribute(attribute, contextNamespace) is { } text)
                {
                    yield return text;
                }
            }
        }
    }

    /// <summary>
    ///     Builds the <c>[return: ...]</c> lines of a method's or delegate's return value, one per shown attribute.
    /// </summary>
    /// <param name="returnType">The return value of the method (for a delegate, of its <c>Invoke</c> method).</param>
    /// <param name="contextNamespace">Used to simplify the attribute and argument type names.</param>
    /// <returns>The lines, each followed by a line feed, or <see cref="string.Empty"/> when none is shown.</returns>
    internal static string BuildReturnAttributeLines(MethodReturnType returnType, string contextNamespace)
    {
        var builder = new StringBuilder();
        foreach (var attribute in FormatShownAttributes(returnType, contextNamespace))
        {
            // The attribute text is "[X]"; the target goes inside the brackets
            builder.Append("[return: ").Append(attribute, 1, attribute.Length - 1).Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Builds the attribute list written inline before a parameter in a signature, for example
    ///     <c>[NotNullWhen(true)] </c>.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <param name="contextNamespace">Used to simplify the attribute and argument type names.</param>
    /// <returns>
    ///     The shown attributes in one bracket pair followed by a space, or <see cref="string.Empty"/> when none
    ///     is shown.
    /// </returns>
    internal static string BuildParameterAttributes(ParameterDefinition parameter, string contextNamespace)
    {
        // Strip each attribute's own brackets and combine them in one list, as C# allows: [A, B]
        var attributes = FormatShownAttributes(parameter, contextNamespace)
            .Select(a => a[1..^1])
            .ToList();
        return attributes.Count == 0 ? string.Empty : $"[{string.Join(", ", attributes)}] ";
    }

    /// <summary>
    ///     Returns the shown attributes of <paramref name="provider"/> in metadata order, each written as
    ///     <c>[Name(arguments)]</c>.
    /// </summary>
    /// <param name="provider">The metadata element.</param>
    /// <param name="contextNamespace">Used to simplify the attribute and argument type names.</param>
    /// <returns>The formatted attributes; undecodable attributes are left out.</returns>
    private static IEnumerable<string> FormatShownAttributes(ICustomAttributeProvider provider, string contextNamespace)
    {
        if (!provider.HasCustomAttributes)
        {
            yield break;
        }

        foreach (var attribute in provider.CustomAttributes)
        {
            if (IsShown(attribute) && TryFormatAttribute(attribute, contextNamespace) is { } text)
            {
                yield return text;
            }
        }
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="attribute"/> is part of the caller's contract: an
    ///     allow-listed framework attribute, or a public attribute the documented module defines.
    /// </summary>
    /// <remarks>
    ///     An attribute of the documented module must be public at every nesting level (an internal attribute is
    ///     not part of the public contract), must not be compiler-generated (such as the embedded
    ///     <c>NullableAttribute</c> the compiler adds to an assembly), and must not be declared in a <c>System</c> or
    ///     <c>Microsoft.CodeAnalysis</c> namespace, which guards against public polyfills of compiler attributes
    ///     such as <c>RequiredMemberAttribute</c>.
    /// </remarks>
    /// <param name="attribute">The attribute to classify.</param>
    /// <returns><see langword="true"/> when the attribute is shown.</returns>
    private static bool IsShown(CustomAttribute attribute)
    {
        var type = attribute.AttributeType;
        if (ContractAttributeNames.Contains(type.FullName))
        {
            return true;
        }

        // A generic attribute is judged by its open type. Cecil reads a type of the module itself as its
        // definition and every other type as a reference, so no assembly has to be resolved here.
        var element = type is GenericInstanceType generic ? generic.ElementType : type;
        if (element is not TypeDefinition definition)
        {
            return false;
        }

        var outermost = definition;
        while (outermost.DeclaringType != null)
        {
            outermost = outermost.DeclaringType;
        }

        var ns = outermost.Namespace;
        return DotNetEmitter.IsTypeVisibleAtTier(definition, ApiVisibility.Public) &&
               !DotNetEmitter.IsCompilerGenerated(definition) &&
               ns != "System" &&
               !ns.StartsWith("System.", StringComparison.Ordinal) &&
               !ns.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Writes one attribute in C# syntax, <c>[Name]</c> or <c>[Name(positional, Named = value)]</c>, or returns
    ///     <see langword="null"/> when its arguments cannot be decoded.
    /// </summary>
    /// <remarks>
    ///     Decoding an enum argument needs the enum's definition; when its assembly is missing, Mono.Cecil either
    ///     throws <see cref="AssemblyResolutionException"/> or leaves <see cref="CustomAttribute.IsResolved"/>
    ///     <see langword="false"/>. The attribute is then left out rather than shown with wrong or missing
    ///     arguments.
    /// </remarks>
    /// <param name="attribute">The attribute to write.</param>
    /// <param name="contextNamespace">Used to simplify the attribute and argument type names.</param>
    /// <returns>The attribute text, or <see langword="null"/>.</returns>
    private static string? TryFormatAttribute(CustomAttribute attribute, string contextNamespace)
    {
        // Decode the argument blob, which may need the assemblies of enum argument types
        try
        {
            _ = attribute.ConstructorArguments;
        }
        catch (AssemblyResolutionException)
        {
            return null;
        }

        if (!attribute.IsResolved)
        {
            return null;
        }

        // Positional arguments first, then the named properties and fields, as C# requires
        var arguments = attribute.ConstructorArguments
            .Select(a => FormatArgument(a, contextNamespace))
            .Concat(attribute.Properties.Select(p => $"{p.Name} = {FormatArgument(p.Argument, contextNamespace)}"))
            .Concat(attribute.Fields.Select(f => $"{f.Name} = {FormatArgument(f.Argument, contextNamespace)}"))
            .ToList();
        var name = GetAttributeName(attribute.AttributeType, contextNamespace);
        return arguments.Count == 0 ? $"[{name}]" : $"[{name}({string.Join(", ", arguments)})]";
    }

    /// <summary>
    ///     Returns the name C# source uses for an attribute: the simplified type name without the
    ///     <c>Attribute</c> suffix, keeping any generic arguments (<c>NotNullWhen</c>, <c>Tagged&lt;int&gt;</c>).
    /// </summary>
    /// <remarks>The suffix is kept when it is the whole name (a type named <c>Attribute</c>).</remarks>
    /// <param name="type">The attribute type.</param>
    /// <param name="contextNamespace">Used to simplify the type name.</param>
    /// <returns>The attribute name.</returns>
    private static string GetAttributeName(TypeReference type, string contextNamespace)
    {
        var simplified = TypeNameSimplifier.Simplify(type, contextNamespace);

        // Split off the generic argument list of the last name segment, which may itself contain dots
        var split = simplified.Length;
        if (simplified.EndsWith('>'))
        {
            var depth = 0;
            for (split = simplified.Length - 1; split > 0; split--)
            {
                depth += simplified[split] switch { '>' => 1, '<' => -1, _ => 0 };
                if (depth == 0)
                {
                    break;
                }
            }
        }

        var name = simplified[..split];
        var lastSegment = name[(name.LastIndexOf('.') + 1)..];
        if (lastSegment.Length > AttributeSuffix.Length && lastSegment.EndsWith(AttributeSuffix, StringComparison.Ordinal))
        {
            name = name[..^AttributeSuffix.Length];
        }

        return name + simplified[split..];
    }

    /// <summary>Writes one attribute argument as a C# literal, by the shape of its value.</summary>
    /// <remarks>
    ///     A boxed <see cref="object"/> argument is written as the value it holds; <see langword="null"/> as
    ///     <c>null</c>; a <see cref="Type"/> as <c>typeof(...)</c> (see <see cref="FormatTypeOf"/>); an array as
    ///     <c>new T[] { a, b }</c>; an enum value as <c>Type.Member</c>, a flags combination, or a cast (see
    ///     <see cref="FormatEnumValue"/>); every other value as a C# literal (see
    ///     <see cref="DotNetEmitter.FormatConstantValue"/>).
    /// </remarks>
    /// <param name="argument">The decoded argument.</param>
    /// <param name="contextNamespace">Used to simplify type names.</param>
    /// <returns>The argument text.</returns>
    private static string FormatArgument(CustomAttributeArgument argument, string contextNamespace)
    {
        // An object-typed argument boxes the actual argument with its own type
        if (argument.Value is CustomAttributeArgument inner)
        {
            return FormatArgument(inner, contextNamespace);
        }

        if (argument.Value == null)
        {
            return "null";
        }

        if (argument.Value is TypeReference typeOf && argument.Type.FullName == "System.Type")
        {
            return FormatTypeOf(typeOf, contextNamespace);
        }

        if (argument.Type is ArrayType array && argument.Value is CustomAttributeArgument[] items)
        {
            var elementType = TypeNameSimplifier.Simplify(array.ElementType, contextNamespace);
            return items.Length == 0
                ? $"new {elementType}[0]"
                : $"new {elementType}[] {{ {string.Join(", ", items.Select(i => FormatArgument(i, contextNamespace)))} }}";
        }

        // Every non-primitive, non-string value in an attribute blob is an enum value
        if (!argument.Type.IsPrimitive && argument.Type.FullName != "System.String")
        {
            return DotNetEmitter.TryResolve(argument.Type) is { IsEnum: true } enumType
                ? FormatEnumValue(argument.Type, enumType, argument.Value)
                : DotNetEmitter.EnumCast(DotNetEmitter.StripArity(argument.Type.Name), DotNetEmitter.FormatConstantValue(argument.Value));
        }

        return DotNetEmitter.FormatConstantValue(argument.Value, argument.Type);
    }

    /// <summary>
    ///     Writes a <see cref="Type"/> argument as <c>typeof(...)</c>, with an empty argument list for an open
    ///     generic type (<c>typeof(Dictionary&lt;,&gt;)</c>).
    /// </summary>
    /// <param name="type">The type the argument names.</param>
    /// <param name="contextNamespace">Used to simplify the type name.</param>
    /// <returns>The <c>typeof</c> expression.</returns>
    private static string FormatTypeOf(TypeReference type, string contextNamespace)
    {
        // Only a generic definition is open: an array, pointer, or instance of a generic type is a
        // specification whose name may still carry the arity suffix (List`1[]) but whose arguments are closed
        if (type is TypeSpecification || !type.Name.Contains('`'))
        {
            return $"typeof({TypeNameSimplifier.Simplify(type, contextNamespace)})";
        }

        // An open generic type is named by its arity alone: one comma fewer than type parameters
        var simplified = TypeNameSimplifier.Simplify(type, contextNamespace);
        var genericStart = simplified.IndexOf('<', Math.Max(0, simplified.LastIndexOf('.')));
        var name = genericStart < 0 ? simplified : simplified[..genericStart];
        var arity = int.TryParse(type.Name[(type.Name.LastIndexOf('`') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : 1;
        return $"typeof({name}<{new string(',', Math.Max(0, arity - 1))}>)";
    }

    /// <summary>
    ///     Writes an enum argument as <c>Type.Member</c>, as a combination <c>Type.A | Type.B</c> for a
    ///     <c>[Flags]</c> enum value that no single member names, or as a cast <c>(Type)n</c>.
    /// </summary>
    /// <remarks>
    ///     The combination takes the members with the largest values first, each only when all its bits are
    ///     still uncovered, and lists the taken members in ascending value order, as a reader writes them. A value
    ///     the members cannot cover exactly is written as a cast.
    /// </remarks>
    /// <param name="typeRef">The enum type reference, used for the display name.</param>
    /// <param name="enumType">The resolved enum definition.</param>
    /// <param name="value">The underlying primitive value.</param>
    /// <returns>The enum value text.</returns>
    private static string FormatEnumValue(TypeReference typeRef, TypeDefinition enumType, object value)
    {
        // A single member, zero, or a value of an enum that is not a set of flags is written as one literal
        var literal = DotNetEmitter.EnumLiteral(typeRef, enumType, value);
        var bits = ToBits(value);
        var members = enumType.Fields
            .Where(f => f.IsLiteral && f.HasConstant)
            .Select(f => (f.Name, Bits: ToBits(f.Constant)))
            .ToList();
        if (bits == 0 || members.Any(m => m.Bits == bits) || !DotNetEmitter.HasAttribute(enumType, DotNetEmitter.FlagsAttributeName))
        {
            return literal;
        }

        // Cover the bits with members, largest first, so composite members are preferred over their parts
        members = [.. members.Where(m => m.Bits != 0).OrderByDescending(m => m.Bits)];
        var remaining = bits;
        var taken = new List<(string Name, ulong Bits)>();
        foreach (var member in members.Where(member => (member.Bits & remaining) == member.Bits))
        {
            taken.Add(member);
            remaining &= ~member.Bits;
        }

        if (remaining != 0)
        {
            return literal;
        }

        var displayName = DotNetEmitter.StripArity(typeRef.Name);
        return string.Join(" | ", taken.OrderBy(m => m.Bits).Select(m => $"{displayName}.{m.Name}"));
    }

    /// <summary>Returns the bit pattern of a boxed integral enum value, sign-extended for signed types.</summary>
    /// <param name="value">The boxed underlying value.</param>
    /// <returns>The value's bits.</returns>
    private static ulong ToBits(object? value) => value switch
    {
        sbyte v => unchecked((ulong)v),
        short v => unchecked((ulong)v),
        int v => unchecked((ulong)v),
        long v => unchecked((ulong)v),
        byte v => v,
        ushort v => v,
        uint v => v,
        ulong v => v,
        char v => v,
        _ => 0,
    };

    /// <summary>
    ///     Rebuilds the <c>[DllImport(...)]</c> attribute of a P/Invoke method from its P/Invoke metadata, writing
    ///     the library and only the settings that differ from the C# defaults.
    /// </summary>
    /// <remarks>
    ///     The C# defaults are an entry point equal to the method name, no character set specified, the
    ///     <c>Winapi</c> calling convention, no exact spelling, <c>PreserveSig</c>, no last-error capture, and no
    ///     explicit best-fit mapping or unmappable-character behavior. The settings are written in a fixed order:
    ///     <c>EntryPoint</c>, <c>CharSet</c>, <c>CallingConvention</c>, <c>ExactSpelling</c>, <c>PreserveSig</c>,
    ///     <c>SetLastError</c>, <c>BestFitMapping</c>, <c>ThrowOnUnmappableChar</c>.
    /// </remarks>
    /// <param name="method">A method with P/Invoke metadata.</param>
    /// <returns>The attribute text, for example <c>[DllImport("user32.dll", SetLastError = true)]</c>.</returns>
    private static string BuildDllImport(MethodDefinition method)
    {
        var info = method.PInvokeInfo;
        var arguments = new List<string> { DotNetEmitter.FormatConstantValue(info.Module.Name) };

        if (info.EntryPoint != method.Name)
        {
            arguments.Add($"EntryPoint = {DotNetEmitter.FormatConstantValue(info.EntryPoint)}");
        }

        var charSet = info switch
        {
            { IsCharSetAnsi: true } => "Ansi",
            { IsCharSetUnicode: true } => "Unicode",
            { IsCharSetAuto: true } => "Auto",
            _ => null,
        };
        if (charSet != null)
        {
            arguments.Add($"CharSet = CharSet.{charSet}");
        }

        var callingConvention = info switch
        {
            { IsCallConvCdecl: true } => "Cdecl",
            { IsCallConvStdCall: true } => "StdCall",
            { IsCallConvThiscall: true } => "ThisCall",
            { IsCallConvFastcall: true } => "FastCall",
            _ => null,
        };
        if (callingConvention != null)
        {
            arguments.Add($"CallingConvention = CallingConvention.{callingConvention}");
        }

        if (info.IsNoMangle)
        {
            arguments.Add("ExactSpelling = true");
        }

        if (!method.IsPreserveSig)
        {
            arguments.Add("PreserveSig = false");
        }

        if (info.SupportsLastError)
        {
            arguments.Add("SetLastError = true");
        }

        if (info.IsBestFitEnabled || info.IsBestFitDisabled)
        {
            arguments.Add($"BestFitMapping = {(info.IsBestFitEnabled ? "true" : "false")}");
        }

        if (info.IsThrowOnUnmappableCharEnabled || info.IsThrowOnUnmappableCharDisabled)
        {
            arguments.Add($"ThrowOnUnmappableChar = {(info.IsThrowOnUnmappableCharEnabled ? "true" : "false")}");
        }

        return $"[DllImport({string.Join(", ", arguments)})]";
    }
}
