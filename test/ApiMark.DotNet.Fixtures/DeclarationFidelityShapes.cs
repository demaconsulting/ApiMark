// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

// Declarations whose C# modifiers or types metadata encodes indirectly: covariant-return and sealed
// overrides, fixed size buffers, arrays of arrays, generic variance, enum underlying types and [Flags],
// readonly struct members, volatile fields, typed literals, dynamic, native integers, finalizers, and
// static abstract interface members. Only declarations: nothing here is meant to be called.

namespace ApiMark.DotNet.Fixtures.Fidelity;

#if NET5_0_OR_GREATER
/// <summary>A base class whose virtual members are overridden with covariant return types.</summary>
public abstract class CovariantAnimal
{
    /// <summary>Gets the parent animal.</summary>
    public virtual CovariantAnimal Parent => this;

    /// <summary>Clones the animal.</summary>
    /// <returns>The clone.</returns>
    public virtual CovariantAnimal Clone() => this;

    /// <summary>Creates a sibling.</summary>
    /// <returns>The sibling.</returns>
    public abstract CovariantAnimal Sibling();

    /// <summary>Creates an offspring.</summary>
    /// <returns>The offspring.</returns>
    public virtual CovariantAnimal Offspring() => this;
}

/// <summary>An abstract class that overrides an abstract member abstractly with a covariant return type.</summary>
public abstract class CovariantMammal : CovariantAnimal
{
    /// <summary>Creates a sibling.</summary>
    /// <returns>The sibling.</returns>
    public abstract override CovariantMammal Sibling();
}

/// <summary>A class that overrides with covariant return types.</summary>
public class CovariantDog : CovariantMammal
{
    /// <summary>Gets the parent dog.</summary>
    public override CovariantDog Parent => this;

    /// <summary>Clones the dog.</summary>
    /// <returns>The clone.</returns>
    public override CovariantDog Clone() => this;

    /// <summary>Creates a sibling.</summary>
    /// <returns>The sibling.</returns>
    public override CovariantDog Sibling() => this;

    /// <summary>Creates an offspring.</summary>
    /// <returns>The offspring.</returns>
    public sealed override CovariantDog Offspring() => this;
}
#endif

/// <summary>A base class with virtual members.</summary>
public class SealingBase
{
    /// <summary>Gets or sets the text.</summary>
    public virtual string? Text { get => null; protected set { } }

    /// <summary>Describes the instance.</summary>
    /// <returns>The description.</returns>
    public virtual string Describe() => string.Empty;
}

/// <summary>A sealed class with a sealed override and plain overrides.</summary>
public sealed class SealedOverrides : SealingBase
{
    /// <summary>Gets or sets the text.</summary>
    public sealed override string? Text { get => string.Empty; protected set { } }

    /// <summary>Describes the instance.</summary>
    /// <returns>The description.</returns>
    public override string Describe() => "sealed";

    /// <summary>Returns a text.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => "sealed";
}

/// <summary>An unsealed class with a sealed override.</summary>
public class OpenSealedOverride : SealingBase
{
    /// <summary>Describes the instance.</summary>
    /// <returns>The description.</returns>
    public sealed override string Describe() => "open";
}

/// <summary>A struct with fixed size buffers.</summary>
public unsafe struct FixedBuffers
{
    /// <summary>Sixteen bytes of data.</summary>
    public fixed byte Data[16];

    /// <summary>Four integers.</summary>
    public fixed int Words[4];
}

/// <summary>Members whose types are arrays of arrays.</summary>
public class ArrayShapes
{
    /// <summary>An array of three-dimensional arrays.</summary>
    public int[][,,] Cubes = [];

    /// <summary>Takes an array of two-dimensional arrays.</summary>
    /// <param name="mixed">The arrays.</param>
    /// <returns>An array of arrays.</returns>
    public int[][] Jagged(int[][,] mixed) => [];

    /// <summary>Takes a two-dimensional array of arrays.</summary>
    /// <param name="grid">The arrays.</param>
    /// <returns>The grid.</returns>
    public int[,][] Grid(int[,][] grid) => grid;

    /// <summary>Takes an array of nullable arrays of nullable strings.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The values.</returns>
    public string?[]?[] NullableJagged(string?[]?[] values) => values;

    /// <summary>Takes an array of arrays of arrays.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The values.</returns>
    public int[][][] ThreeLevels(int[][][] values) => values;
}

/// <summary>An interface with a contravariant and a covariant type parameter.</summary>
/// <typeparam name="TIn">The input type.</typeparam>
/// <typeparam name="TOut">The output type.</typeparam>
public interface IVariant<in TIn, out TOut>
{
    /// <summary>Converts a value.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The output.</returns>
    TOut Convert(TIn input);
}

/// <summary>A delegate with a covariant type parameter.</summary>
/// <typeparam name="TOut">The produced type.</typeparam>
/// <returns>The produced value.</returns>
public delegate TOut Factory<out TOut>();

/// <summary>A delegate with a contravariant type parameter.</summary>
/// <typeparam name="T">The consumed type.</typeparam>
/// <param name="value">The consumed value.</param>
public delegate void Consumer<in T>(T value);

/// <summary>A flags enum with a 64-bit underlying type.</summary>
[Flags]
public enum FlagOptions : long
{
    /// <summary>No option.</summary>
    None = 0,

    /// <summary>The first option.</summary>
    First = 1,

    /// <summary>The second option.</summary>
    Second = 2,
}

/// <summary>An enum with an 8-bit underlying type.</summary>
public enum ByteColor : byte
{
    /// <summary>Red.</summary>
    Red = 1,

    /// <summary>Green.</summary>
    Green = 2,
}

/// <summary>An enum with the default underlying type.</summary>
public enum PlainEnum
{
    /// <summary>One.</summary>
    One,

    /// <summary>Two.</summary>
    Two,
}

/// <summary>A mutable struct with readonly members.</summary>
public struct MutableStruct
{
    /// <summary>The stored value.</summary>
    private int _value;

    /// <summary>A readonly event.</summary>
    public readonly event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <summary>Gets or sets the value through a readonly getter and a plain setter.</summary>
    public int Mixed
    {
        readonly get => _value;
        set => _value = value;
    }

    /// <summary>Gets twice the value.</summary>
    public readonly int Doubled => _value * 2;

    /// <summary>Gets or sets an automatically implemented value.</summary>
    public int Auto { get; set; }

    /// <summary>Gets the value without changing the struct.</summary>
    /// <returns>The value.</returns>
    public readonly int Get() => _value;

    /// <summary>Sets the value.</summary>
    /// <param name="value">The new value.</param>
    public void Set(int value) => _value = value;

    /// <summary>Returns a text.</summary>
    /// <returns>The text.</returns>
    public override readonly string ToString() => "mutable";
}

/// <summary>A readonly struct, whose members are implicitly readonly.</summary>
public readonly struct ImmutableStruct
{
    /// <summary>Gets a value.</summary>
    public int Value => 0;

    /// <summary>Gets a value.</summary>
    /// <returns>The value.</returns>
    public int Get() => 0;
}

/// <summary>A class with volatile fields.</summary>
public class VolatileFields
{
    /// <summary>A volatile instance field.</summary>
    public volatile int Flag;

    /// <summary>A volatile static field.</summary>
    public static volatile bool Ready;
}

/// <summary>Constants and default values whose literals need a C# type suffix or escapes.</summary>
public class LiteralShapes
{
    /// <summary>A float constant.</summary>
    public const float Ratio = 1.5f;

    /// <summary>A long constant.</summary>
    public const long Big = 5;

    /// <summary>A uint constant.</summary>
    public const uint Mask = 7;

    /// <summary>A ulong constant.</summary>
    public const ulong Huge = 9;

    /// <summary>A double constant.</summary>
    public const double Precise = 2.5;

    /// <summary>A decimal constant.</summary>
    public const decimal Rate = 1.25m;

    /// <summary>A char constant.</summary>
    public const char Separator = ';';

    /// <summary>A string with a line separator.</summary>
    public const string LineSeparated = "a\u2028b\u2029c";

    /// <summary>A string with a surrogate pair.</summary>
    public const string Pair = "\U0001F600";

    /// <summary>A static readonly decimal, which is not a constant.</summary>
    public static readonly decimal NotConstant = 2.5m;

    /// <summary>Takes defaults of every suffixed type.</summary>
    /// <param name="m">A decimal.</param>
    /// <param name="f">A float.</param>
    /// <param name="l">A long.</param>
    /// <param name="u">A uint.</param>
    /// <param name="ul">A ulong.</param>
    /// <param name="d">A double.</param>
    /// <param name="maybe">A nullable long.</param>
    /// <param name="color">An enum.</param>
    public void Defaults(decimal m = 1.25m, float f = 1.5f, long l = 5, uint u = 7, ulong ul = 9, double d = 2.5, long? maybe = 3, ByteColor color = ByteColor.Red)
    {
    }
}

/// <summary>A generic class with a nested generic class.</summary>
/// <typeparam name="T">The outer type.</typeparam>
public class DynamicOuter<T>
{
    /// <summary>A nested generic class.</summary>
    /// <typeparam name="TInner">The inner type.</typeparam>
    public class Inner<TInner>
    {
    }
}

/// <summary>A class that derives from a list of dynamic values.</summary>
public class DynamicList : List<dynamic>
{
}

/// <summary>Members whose types use <c>dynamic</c> in every position.</summary>
public class DynamicShapes
{
    /// <summary>A dynamic field.</summary>
    public dynamic? Field;

    /// <summary>Gets or sets a dynamic value.</summary>
    public dynamic? Property { get; set; }

    /// <summary>Returns a value.</summary>
    /// <param name="d">A dynamic value.</param>
    /// <param name="l">A list of dynamic values.</param>
    /// <returns>The value.</returns>
    public dynamic Echo(dynamic d, List<dynamic> l) => d;

    /// <summary>Returns values.</summary>
    /// <param name="values">An array of dynamic values.</param>
    /// <returns>The values.</returns>
    public dynamic[] Values(dynamic[] values) => values;

    /// <summary>Copies a value by reference.</summary>
    /// <param name="value">A dynamic value by reference.</param>
    /// <param name="result">The copy.</param>
    public void ByRef(ref dynamic value, out dynamic result) => result = value;

    /// <summary>Takes a read-only reference on a virtual member, which adds a custom modifier.</summary>
    /// <param name="value">A dynamic value by read-only reference.</param>
    /// <param name="next">The value after it.</param>
    public virtual void ReadOnly(in dynamic value, dynamic next)
    {
    }

    /// <summary>Returns a map.</summary>
    /// <returns>A map to dynamic values.</returns>
    public Dictionary<int, dynamic> Map() => new();

    /// <summary>Returns a pair.</summary>
    /// <returns>A tuple with a dynamic element.</returns>
    public (int Id, dynamic Value) Pair() => default;

    /// <summary>Returns a nested generic type.</summary>
    /// <returns>A nested generic type with a dynamic argument.</returns>
    public DynamicOuter<dynamic>.Inner<int>? Nested() => null;

    /// <summary>Returns a nullable dynamic value.</summary>
    /// <returns>Nothing.</returns>
    public dynamic? Maybe() => null;

    /// <summary>Mixes nullable references, value types, tuples, and dynamic in one type.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The values.</returns>
    public Dictionary<string, (int? Count, dynamic? Value, string? Name)>?[] Mixed(List<(long Size, dynamic Value)?>? values) => [];

    /// <summary>Takes a long tuple whose rest element holds dynamic.</summary>
    /// <param name="values">The values.</param>
    public void Long((int, int, int, int, int, int, int, dynamic, string?) values)
    {
    }
}

/// <summary>Members whose types use native integers.</summary>
public class NativeIntegerShapes
{
    /// <summary>Native integers.</summary>
    public nint[] Values = [];

    /// <summary>Native unsigned integers.</summary>
    public List<nuint> Sizes = [];

    /// <summary>Returns a native integer.</summary>
    /// <param name="u">A native unsigned integer.</param>
    /// <param name="p">A pointer-sized integer.</param>
    /// <returns>Zero.</returns>
    public nint Native(nuint u, IntPtr p) => 0;
}

/// <summary>A class with a finalizer.</summary>
public class FinalizerWidget
{
    /// <summary>Releases the widget.</summary>
    ~FinalizerWidget()
    {
    }
}

/// <summary>A generic class with a finalizer.</summary>
/// <typeparam name="T">The item type.</typeparam>
public class FinalizerBox<T>
{
    /// <summary>Releases the box.</summary>
    ~FinalizerBox()
    {
    }
}

/// <summary>
///     Links to <see cref="ArrayShapes.Jagged(int[][,])"/>, <see cref="DynamicShapes.Echo(object, List{object})"/>,
///     <see cref="NativeIntegerShapes.Native(nuint, IntPtr)"/>, and <see cref="FinalizerWidget.Finalize"/>.
/// </summary>
public class FidelityLinks
{
}

#if NET7_0_OR_GREATER
/// <summary>An interface with static abstract and static virtual members.</summary>
/// <typeparam name="TSelf">The implementing type.</typeparam>
public interface IStaticShapes<TSelf>
    where TSelf : IStaticShapes<TSelf>
{
    /// <summary>Gets a count.</summary>
    static virtual int Count => 0;

    /// <summary>Creates an instance.</summary>
    /// <returns>The instance.</returns>
    static abstract TSelf Create();

    /// <summary>Creates a default instance.</summary>
    /// <returns>The instance.</returns>
    static virtual TSelf CreateDefault() => TSelf.Create();

    /// <summary>Adds two values.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>The sum.</returns>
    static abstract TSelf operator +(TSelf left, TSelf right);

    /// <summary>Converts an integer.</summary>
    /// <param name="value">The integer.</param>
    static abstract implicit operator TSelf(int value);

    /// <summary>An instance member.</summary>
    /// <returns>A value.</returns>
    int Instance();
}
#endif
