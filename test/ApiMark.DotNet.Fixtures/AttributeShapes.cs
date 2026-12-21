// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

// Declarations that carry attributes: the contract attributes ApiMark shows in signatures (AttributeUsage,
// DllImport, LibraryImport, the nullable-analysis and caller-information attributes, Experimental,
// EditorBrowsable, and public attributes of this assembly) next to attributes it hides (tooling attributes and
// non-public attributes of this assembly). Only declarations: nothing here is meant to be called.
// C# 14 extension blocks and LibraryImport need the .NET targets; the netstandard2.0 target keeps C# 12.
#if NET10_0_OR_GREATER
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ApiMark.DotNet.Fixtures.Attributes;

/// <summary>The kinds of shape an attribute argument names.</summary>
public enum ShapeKind
{
    /// <summary>No shape.</summary>
    None,

    /// <summary>A circle.</summary>
    Circle,

    /// <summary>A square.</summary>
    Square,

    /// <summary>A legacy shape kept for compatibility.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    Legacy = 9,
}

/// <summary>Drawing options that combine as flags.</summary>
[Flags]
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ShapeOptions
{
    /// <summary>No option.</summary>
    None = 0,

    /// <summary>The shape is filled.</summary>
    Filled = 1,

    /// <summary>The shape is outlined.</summary>
    Outlined = 2,

    /// <summary>The shape casts a shadow.</summary>
    Shadowed = 4,
}

/// <summary>A public attribute of this assembly whose arguments cover every argument shape.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = true)]
public sealed class ShapeAttribute : Attribute
{
    /// <summary>Initializes the attribute with a name and a kind.</summary>
    /// <param name="name">The shape name.</param>
    /// <param name="kind">The shape kind.</param>
    public ShapeAttribute(string name, ShapeKind kind)
    {
        Name = name;
        Kind = kind;
    }

    /// <summary>Initializes the attribute with a type.</summary>
    /// <param name="type">The shape type.</param>
    public ShapeAttribute(Type type)
    {
        ShapeType = type;
    }

    /// <summary>Initializes the attribute with sizes.</summary>
    /// <param name="sizes">The shape sizes.</param>
    public ShapeAttribute(params int[] sizes)
    {
        Sizes = sizes;
    }

    /// <summary>Gets the shape name.</summary>
    public string? Name { get; }

    /// <summary>Gets the shape kind.</summary>
    public ShapeKind Kind { get; }

    /// <summary>Gets the shape type.</summary>
    public Type? ShapeType { get; }

    /// <summary>Gets the shape sizes.</summary>
    public IReadOnlyList<int>? Sizes { get; }

    /// <summary>Gets or sets the drawing options.</summary>
    public ShapeOptions Options { get; set; }

    /// <summary>Gets or sets the marker character.</summary>
    public char Marker { get; set; }

    /// <summary>Gets or sets the size limit.</summary>
    public long Limit { get; set; }

    /// <summary>Gets or sets the target type.</summary>
    public Type? Target { get; set; }

    /// <summary>The shape tags.</summary>
    public string[]? Tags;
}

/// <summary>A public attribute of this assembly with a boxed <see cref="object"/> argument.</summary>
/// <param name="value">The value.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ValueAttribute(object? value) : Attribute
{
    /// <summary>Gets the value.</summary>
    public object? Value { get; } = value;
}

/// <summary>A public generic attribute of this assembly.</summary>
/// <typeparam name="T">The tagged type.</typeparam>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TaggedAttribute<T> : Attribute
{
}

/// <summary>An internal attribute of this assembly, which signatures never show.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class InternalMarkerAttribute : Attribute
{
}

/// <summary>Members that carry public attributes of this assembly and contract attributes of the framework.</summary>
public class AttributeConsumer
{
    /// <summary>Initializes the consumer.</summary>
    /// <param name="file">The source file of the caller.</param>
    public AttributeConsumer([CallerFilePath] string file = "")
    {
        _ = file;
    }

    /// <summary>Occurs when the consumer changes.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public event EventHandler? Changed;

    /// <summary>Gets or sets a tagged value.</summary>
    [Tagged<int>]
    public int Tagged { get; set; }

    /// <summary>Gets the text for a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>Always <see langword="null"/>.</returns>
    public string? this[[DisallowNull] string key] => null;

    /// <summary>Carries a string, an enum, a flags combination, a char, and a long argument.</summary>
    [Shape("A \"quoted\" \\ name", ShapeKind.Circle, Options = ShapeOptions.Filled | ShapeOptions.Shadowed, Marker = '\'', Limit = 5L)]
    public void Named()
    {
    }

    /// <summary>Carries a closed and an open generic type argument.</summary>
    [Shape(typeof(List<int>), Target = typeof(Dictionary<,>))]
    public void Typed()
    {
    }

    /// <summary>Carries a type argument that names an array of a closed generic type.</summary>
    [Shape(typeof(List<int>[]))]
    public void TypedArray()
    {
    }

    /// <summary>Carries an array argument and an array field.</summary>
    [Shape(3, 4, Tags = new[] { "x", "y" })]
    public void Sized()
    {
    }

    /// <summary>Carries the same attribute twice.</summary>
    [Shape("a", ShapeKind.None)]
    [Shape("b", ShapeKind.Circle)]
    public void Twice()
    {
    }

    /// <summary>Carries a null boxed argument.</summary>
    [Value(null)]
    public void NullValue()
    {
    }

    /// <summary>Carries a boxed enum argument.</summary>
    [Value(ShapeKind.Square)]
    public void BoxedEnum()
    {
    }

    /// <summary>Carries a boxed array argument.</summary>
    [Value(new[] { 1, 2 })]
    public void BoxedArray()
    {
    }

    /// <summary>Carries a boxed enum argument that no enum member names.</summary>
    [Value((ShapeKind)7)]
    public void Unnamed()
    {
    }

    /// <summary>Carries a boxed negative enum argument that no enum member names.</summary>
    [Value((ShapeKind)(-1))]
    public void NegativeUnnamed()
    {
    }

    /// <summary>Carries only attributes that signatures never show.</summary>
    /// <param name="text">Unused text.</param>
    [InternalMarker]
    [DebuggerStepThrough]
    [ExcludeFromCodeCoverage]
    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "Fixture")]
    public void Hidden(string? text)
    {
    }

    /// <summary>An obsolete member that also carries a contract attribute.</summary>
    [Obsolete("Use Named.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void OldNamed()
    {
    }

    /// <summary>Raises <see cref="Changed"/>.</summary>
    protected void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>A preview type that callers must opt in to.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[Experimental("AMX0001", UrlFormat = "https://example.com/{0}")]
public sealed class PreviewWidget
{
}

/// <summary>Members whose null-state contract the nullable-analysis attributes state.</summary>
public class NullabilityContracts
{
    /// <summary>The value that is never null after any call.</summary>
    [NotNull]
    public string? Required = "";

    /// <summary>Gets or sets a cached value that may read as null.</summary>
    [MaybeNull]
    public string Cached { get; set; } = "";

    /// <summary>Gets or sets a name that accepts null.</summary>
    [AllowNull]
    public string Name
    {
        get => _name;
        set => _name = value ?? "";
    }

    /// <summary>Gets or sets a label that rejects null.</summary>
    [DisallowNull]
    public string? Label { get; set; }

    /// <summary>Gets a value indicating whether <see cref="Label"/> is set.</summary>
    [MemberNotNullWhen(true, nameof(Label))]
    public bool HasLabel => Label != null;

    /// <summary>The backing field of <see cref="Name"/>.</summary>
    private string _name = "";

    /// <summary>Tries to get a value.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value, not null when found.</param>
    /// <returns><see langword="true"/> when found.</returns>
    public bool TryGet(string key, [NotNullWhen(true)] out string? value)
    {
        value = key;
        return true;
    }

    /// <summary>Tries to find a value.</summary>
    /// <param name="value">The value, which may be null when not found.</param>
    /// <returns><see langword="true"/> when found.</returns>
    public bool TryFind([MaybeNullWhen(false)] out string value)
    {
        value = default!;
        return false;
    }

    /// <summary>Normalizes a path.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The normalized path, not null when <paramref name="path"/> is not null.</returns>
    [return: NotNullIfNotNull(nameof(path))]
    public string? Normalize(string? path) => path;

    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    public void Fail() => throw new InvalidOperationException();

    /// <summary>Throws when the condition is false.</summary>
    /// <param name="condition">The condition.</param>
    public void Check([DoesNotReturnIf(false)] bool condition)
    {
        if (!condition)
        {
            throw new InvalidOperationException();
        }
    }

    /// <summary>Sets <see cref="Label"/>.</summary>
    [MemberNotNull(nameof(Label))]
    public void Init() => Label = "";

    /// <summary>Ensures the text is not null.</summary>
    /// <param name="text">The text, not null after the call.</param>
    public void Ensure([NotNull] ref string? text) => text ??= "";
}

/// <summary>Methods whose arguments the compiler fills in with caller information.</summary>
public static class CallerInfoShapes
{
    /// <summary>Traces a message.</summary>
    /// <param name="message">The message.</param>
    /// <param name="member">The calling member.</param>
    /// <param name="file">The calling file.</param>
    /// <param name="line">The calling line.</param>
    /// <returns>The trace text.</returns>
    public static string Trace(string message, [CallerMemberName] string member = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        $"{file}({line}): {member}: {message}";

    /// <summary>Throws when the condition is false.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="expression">The text of the condition expression.</param>
    public static void Require(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition)
        {
            throw new ArgumentException(expression);
        }
    }
}

/// <summary>Produces a value from a seed.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="seed">The seed, which may be null.</param>
/// <returns>The value, which may be null.</returns>
[return: MaybeNull]
public delegate T Producer<T>([AllowNull] T seed);

/// <summary>Native entry points declared with DllImport and LibraryImport.</summary>
public static partial class NativeShapes
{
    /// <summary>Plays a sound with the default settings of DllImport.</summary>
    /// <param name="type">The sound type.</param>
    /// <returns>Nonzero on success.</returns>
    [DllImport("user32.dll")]
    public static extern int MessageBeep(uint type);

    /// <summary>Gets the tick count with every DllImport setting that differs from the default.</summary>
    /// <returns>The tick count.</returns>
    [DllImport("kernel32.dll", EntryPoint = "GetTickCount64", CharSet = CharSet.Unicode, SetLastError = true, CallingConvention = CallingConvention.Cdecl)]
    public static extern ulong Ticks();

    /// <summary>Frees unused libraries with exact spelling and error-code translation.</summary>
    [DllImport("ole32.dll", ExactSpelling = true, PreserveSig = false)]
    public static extern void CoFreeUnusedLibraries();

    /// <summary>Plays a sound with explicit best-fit mapping and unmappable-character settings.</summary>
    /// <param name="type">The sound type.</param>
    /// <returns>Nonzero on success.</returns>
    [DllImport("user32.dll", EntryPoint = "MessageBeep", BestFitMapping = false, ThrowOnUnmappableChar = true)]
    public static extern int MessageBeepStrict(uint type);

    /// <summary>Gets the tick count through a source-generated entry point.</summary>
    /// <returns>The tick count.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "GetTickCount64")]
    public static partial ulong TickCount();
}

/// <summary>A receiver type that <see cref="AttributeExtensions"/> extends.</summary>
public sealed class AttributeReceiver
{
}

/// <summary>Extension members that carry a contract attribute.</summary>
public static class AttributeExtensions
{
    /// <summary>Members for an <see cref="AttributeReceiver"/>.</summary>
    /// <param name="receiver">The extended receiver.</param>
    extension(AttributeReceiver receiver)
    {
        /// <summary>Gets a hidden value.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public int Secret => 0;
    }
}
#endif
