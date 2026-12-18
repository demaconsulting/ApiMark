// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

/// <summary>
///     A class with no explicit constructor of its own, relying on the C# compiler's implicit
///     parameterless constructor — mirroring a typical options/settings class with multiple
///     property initializers, used to verify <c>--enforce-docs</c> does not flag the implicit
///     constructor as undocumented and that the generated Markdown describes it with the
///     standard sentence.
/// </summary>
public sealed class ImplicitDefaultConstructorClass
{
    /// <summary>Gets or sets the host URL.</summary>
    public string Host { get; set; } = "http://localhost";

    /// <summary>Gets or sets the port.</summary>
    public int Port { get; set; } = 8080;
}

/// <summary>
///     A record with no constructor of its own and an <c>init</c> property with an initializer — the
///     options-record shape whose compiler-generated public parameterless constructor must be
///     described as a record constructor.
/// </summary>
public record ImplicitDefaultConstructorRecord
{
    /// <summary>Gets the name.</summary>
    public string Name { get; init; } = "default";
}

/// <summary>
///     An abstract class with no constructor of its own, so the compiler generates a
///     <see langword="protected"/> parameterless constructor.
/// </summary>
public abstract class ImplicitDefaultConstructorBase
{
    /// <summary>Gets or sets the count.</summary>
    public int Count { get; set; } = 1;
}

/// <summary>A generic class with no constructor of its own and no initializers.</summary>
/// <typeparam name="T">The value type.</typeparam>
public class ImplicitDefaultConstructorGeneric<T>
{
    /// <summary>Gets or sets the value.</summary>
    public T? Value { get; set; }
}

/// <summary>
///     A class with an explicit, empty parameterless constructor — the real-world "trivial
///     explicit constructor" case that implicit-constructor detection must NOT exempt from
///     <c>--enforce-docs</c>, since CS1591 itself would flag it.
/// </summary>
public sealed class ExplicitEmptyConstructorClass
{
    /// <summary>Initializes a new instance of the <see cref="ExplicitEmptyConstructorClass"/> class.</summary>
    public ExplicitEmptyConstructorClass()
    {
    }
}

/// <summary>
///     A class with an explicit, expression-bodied parameterless constructor whose entire body
///     is a single field assignment — an edge case that implicit-constructor detection must NOT
///     exempt from <c>--enforce-docs</c>, since CS1591 itself would flag it.
/// </summary>
public sealed class ExpressionBodiedConstructorClass
{
    /// <summary>The bar value.</summary>
    public int Bar;

    /// <summary>Initializes a new instance of the <see cref="ExpressionBodiedConstructorClass"/> class.</summary>
    public ExpressionBodiedConstructorClass() => Bar = 1;
}

/// <summary>
///     A class with an explicit, expression-bodied parameterless constructor whose single
///     source statement stores more than one field (a tuple-deconstruction assignment) — an
///     edge case that implicit-constructor detection must NOT exempt from
///     <c>--enforce-docs</c>, since a single compiler-emitted sequence point here covers
///     multiple <c>stfld</c> instructions, which a naive aggregate-count comparison could
///     mistake for one initializer per sequence point.
/// </summary>
public sealed class TupleDeconstructionConstructorClass
{
    /// <summary>The first value.</summary>
    public int A;

    /// <summary>The second value.</summary>
    public int B;

    /// <summary>
    ///     Initializes a new instance of the <see cref="TupleDeconstructionConstructorClass"/> class.
    /// </summary>
    public TupleDeconstructionConstructorClass() => (A, B) = (1, 2);
}

/// <summary>
///     A class with no constructor of its own whose initializers use <c>switch</c> expressions (the
///     shape reported in review of PR #145): a field, and a multi-line auto-property with a
///     <c>when</c> guard and a throw arm. Every switch arm emits a sequence point nested in its
///     initializer's span, which implicit-constructor detection must look through.
/// </summary>
public sealed class ImplicitDefaultConstructorSwitchClass
{
    /// <summary>The retry count.</summary>
    public int Retries = Environment.ProcessorCount switch { 1 => 1, 2 => 2, _ => 3 };

    /// <summary>Gets the processing mode.</summary>
    public string Mode { get; } = Environment.ProcessorCount switch
    {
        1 => "single",
        int count when count > 1 => "multi",
        _ => throw new InvalidOperationException("No processors."),
    };
}

/// <summary>
///     A class with no constructor of its own and one initializer per expression form: lambda,
///     <c>?:</c>, <c>??</c>, <c>?? throw</c>, collection expressions, object and collection
///     initializers, string interpolation, an <c>is</c> pattern, a lambda capturing a pattern
///     variable, a query, an anonymous type, and a multi-declarator with a nested switch.
/// </summary>
public sealed class ImplicitDefaultConstructorExpressionsClass
{
    /// <summary>Gets the doubling function.</summary>
    public Func<int, int> Doubler { get; } = value => value * 2;

    /// <summary>The worker count.</summary>
    public int Workers = Environment.ProcessorCount > 1 ? Environment.ProcessorCount : 1;

    /// <summary>The configured name.</summary>
    public string Name = Environment.GetEnvironmentVariable("APIMARK_FIXTURE") ?? "default";

    /// <summary>The line separator.</summary>
    public string Separator = Environment.NewLine ?? throw new InvalidOperationException("No line separator.");

    /// <summary>The first prime numbers.</summary>
    public int[] Primes = [2, 3, 5];

    /// <summary>Gets the ports.</summary>
    public List<int> Ports { get; } = [80, .. new[] { 443 }];

    /// <summary>The limits by name.</summary>
    public Dictionary<string, int> Limits = new() { ["max"] = 10 };

    /// <summary>The tags.</summary>
    public List<string> Tags = new List<string> { "a" };

    /// <summary>The greeting.</summary>
    public string Greeting = $"Hello {Environment.ProcessorCount}";

    /// <summary>Whether the machine has a name.</summary>
    public bool HasMachineName = Environment.MachineName is { Length: > 0 };

    /// <summary>The name-length function, when the variable is set.</summary>
    public Func<int>? NameLength = Environment.GetEnvironmentVariable("APIMARK_FIXTURE") is { } text ? () => text.Length : null;

    /// <summary>The upper-case letters.</summary>
    public IEnumerable<char> Letters = from c in "abc" where c != 'b' select char.ToUpperInvariant(c);

    /// <summary>The anonymous pair.</summary>
    public object Pair = new { Name = "x", Count = 1 };

    /// <summary>A value of a multi-declarator field.</summary>
    public int First = 1, Second = Environment.ProcessorCount > 1 ? Environment.ProcessorCount switch { 2 => 2, _ => 3 } : 0;
}

/// <summary>
///     A partial class with no constructor of its own whose initializers live in two files (this one
///     and <c>ImplicitDefaultConstructorPartial.cs</c>), so their sequence points belong to two
///     documents whose spans must not be compared with each other.
/// </summary>
public sealed partial class ImplicitDefaultConstructorPartialClass
{
    /// <summary>The level.</summary>
    public int Level = Environment.ProcessorCount switch { 1 => 1, _ => 2 };
}

/// <summary>A record with no constructor of its own and a <c>switch</c> property initializer.</summary>
public record ImplicitDefaultConstructorSwitchRecord
{
    /// <summary>Gets the kind.</summary>
    public string Kind { get; init; } = Environment.ProcessorCount switch { 1 => "one", _ => "many" };
}

/// <summary>
///     An abstract generic class with no constructor of its own (so the compiler generates a
///     <see langword="protected"/> one) and a <c>switch</c> field initializer; its <c>= default</c>
///     initializers compile to <c>ldflda</c> and <c>initobj</c> in a Debug build.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public abstract class ImplicitDefaultConstructorSwitchBase<T>
{
    /// <summary>The fallback value.</summary>
    public T? Fallback = default;

    /// <summary>The creation time.</summary>
    public DateTime Created = default;

    /// <summary>The weight.</summary>
    public int Weight = Environment.ProcessorCount switch { 1 => 1, _ => 2 };
}

/// <summary>
///     A class with no constructor of its own whose first and last instance initializers are under
///     <c>#line hidden</c> and whose middle one is visible: the hidden initializers have no visible
///     point, so their stores share the visible initializer's range.
/// </summary>
public sealed class ImplicitDefaultConstructorHiddenInitializersClass
{
#line hidden
    /// <summary>The leading hidden value.</summary>
    public int Leading = Environment.ProcessorCount switch { 1 => 1, _ => 2 };
#line default

    /// <summary>The visible value.</summary>
    public int Visible = Environment.ProcessorCount switch { 1 => 3, _ => 4 };

#line hidden
    /// <summary>The trailing hidden value.</summary>
    public int Trailing = 5;
#line default
}

#line hidden
/// <summary>
///     A class wholly under <c>#line hidden</c> with no constructor of its own and an instance
///     initializer, so its implicit constructor has a store but no sequence points.
/// </summary>
public sealed class ImplicitDefaultConstructorHiddenClass
{
    /// <summary>The value.</summary>
    public int Value = Environment.ProcessorCount switch { 1 => 1, _ => 2 };
}
#line default

/// <summary>
///     A class with no constructor of its own whose initializer creates another instance of the
///     same type with an object initializer, so its range also stores a field of that other instance.
/// </summary>
public sealed class ImplicitDefaultConstructorSelfInitializerClass
{
    /// <summary>The value.</summary>
    public int Value;

    /// <summary>The next node, created only on a machine with an implausible processor count.</summary>
    public ImplicitDefaultConstructorSelfInitializerClass? Next =
        Environment.ProcessorCount > 100000 ? new ImplicitDefaultConstructorSelfInitializerClass { Value = 1 } : null;
}

/// <summary>
///     A class with <c>switch</c>, lambda, and <c>?:</c> initializers and an explicit, empty
///     parameterless constructor, which implicit-constructor detection must NOT exempt.
/// </summary>
public sealed class ExplicitConstructorWithSwitchInitializersClass
{
    /// <summary>The retry count.</summary>
    public int Retries = Environment.ProcessorCount switch { 1 => 1, _ => 2 };

    /// <summary>Gets the doubling function.</summary>
    public Func<int, int> Doubler { get; } = value => value * 2;

    /// <summary>The worker count.</summary>
    public int Workers = Environment.ProcessorCount > 1 ? 2 : 1;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ExplicitConstructorWithSwitchInitializersClass"/> class.
    /// </summary>
    public ExplicitConstructorWithSwitchInitializersClass()
    {
    }
}

/// <summary>
///     A class whose explicit expression-bodied constructor assigns a <c>switch</c> expression: the
///     arms nest in the body's span, so only the base-call point tells it apart.
/// </summary>
public sealed class ExplicitSwitchBodiedConstructorClass
{
    /// <summary>The value.</summary>
    public int Value;

    /// <summary>Initializes a new instance of the <see cref="ExplicitSwitchBodiedConstructorClass"/> class.</summary>
    public ExplicitSwitchBodiedConstructorClass() => Value = Environment.ProcessorCount switch { 1 => 1, _ => 2 };
}

/// <summary>A class with a <c>switch</c> initializer and an explicit <c>: base()</c> constructor.</summary>
public sealed class ExplicitBaseCallConstructorClass
{
    /// <summary>The retry count.</summary>
    public int Retries = Environment.ProcessorCount switch { 1 => 1, _ => 2 };

    /// <summary>Initializes a new instance of the <see cref="ExplicitBaseCallConstructorClass"/> class.</summary>
    public ExplicitBaseCallConstructorClass()
        : base()
    {
    }
}

/// <summary>A class with a <c>switch</c> initializer and a parameterless constructor that calls another.</summary>
public sealed class ExplicitThisCallConstructorClass
{
    /// <summary>The retry count.</summary>
    public int Retries = Environment.ProcessorCount switch { 1 => 1, _ => 2 };

    /// <summary>The seed.</summary>
    public int Seed;

    /// <summary>Initializes a new instance of the <see cref="ExplicitThisCallConstructorClass"/> class.</summary>
    public ExplicitThisCallConstructorClass()
        : this(1)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExplicitThisCallConstructorClass"/> class.</summary>
    /// <param name="seed">The seed.</param>
    public ExplicitThisCallConstructorClass(int seed)
    {
        Seed = seed;
    }
}

/// <summary>
///     A partial class with a <c>switch</c> initializer in this file and its explicit
///     expression-bodied constructor in <c>ImplicitDefaultConstructorPartial.cs</c>.
/// </summary>
public sealed partial class ExplicitPartialConstructorClass
{
    /// <summary>The retry count.</summary>
    public int Retries = Environment.ProcessorCount switch { 1 => 1, _ => 2 };
}

/// <summary>
///     A class with a <c>switch</c> initializer and an explicit constructor under <c>#line hidden</c>,
///     whose base-call and brace sequence points are hidden and follow the initializer's store.
/// </summary>
public sealed class ExplicitHiddenLineConstructorClass
{
    /// <summary>Gets the value.</summary>
    public int Value { get; } = Environment.ProcessorCount switch { 1 => 10, _ => 0 };

#line hidden
    /// <summary>Initializes a new instance of the <see cref="ExplicitHiddenLineConstructorClass"/> class.</summary>
    public ExplicitHiddenLineConstructorClass()
    {
    }
#line default
}

/// <summary>
///     A class with a <c>switch</c> initializer and an explicit expression-bodied constructor whose
///     signature alone is under <c>#line hidden</c>: the hidden base-call point joins the
///     initializer's range, and the visible body stores one field after the base call.
/// </summary>
public sealed class ExplicitHiddenSignatureConstructorClass
{
    /// <summary>The retry count.</summary>
    public int Retries = Environment.ProcessorCount switch { 1 => 1, _ => 2 };

    /// <summary>The value.</summary>
    public int Value;

#line hidden
    /// <summary>Initializes a new instance of the <see cref="ExplicitHiddenSignatureConstructorClass"/> class.</summary>
    public ExplicitHiddenSignatureConstructorClass()
#line default
        => Value = 1;
}

/// <summary>
///     A class without initializers and an explicit expression-bodied constructor whose signature
///     alone is under <c>#line hidden</c>, so its only visible point is a body that stores one field
///     after the base call.
/// </summary>
public sealed class ExplicitHiddenSignatureNoInitializersClass
{
    /// <summary>The value.</summary>
    public int Value;

#line hidden
    /// <summary>Initializes a new instance of the <see cref="ExplicitHiddenSignatureNoInitializersClass"/> class.</summary>
    public ExplicitHiddenSignatureNoInitializersClass()
#line default
        => Value = 1;
}

/// <summary>
///     A class without initializers whose parameterless constructor, wholly under
///     <c>#line hidden</c>, chains to another constructor with <c>: this(...)</c>; it has no
///     sequence points and stores no field, but never calls the base constructor.
/// </summary>
public sealed class ExplicitHiddenThisCallConstructorClass
{
    /// <summary>The seed.</summary>
    public int Seed;

#line hidden
    /// <summary>Initializes a new instance of the <see cref="ExplicitHiddenThisCallConstructorClass"/> class.</summary>
    public ExplicitHiddenThisCallConstructorClass()
        : this(1)
    {
    }
#line default

    /// <summary>Initializes a new instance of the <see cref="ExplicitHiddenThisCallConstructorClass"/> class.</summary>
    /// <param name="seed">The seed.</param>
    public ExplicitHiddenThisCallConstructorClass(int seed)
    {
        Seed = seed;
    }
}

/// <summary>
///     A class with a parameterless primary constructor and a <c>switch</c> initializer; the primary
///     constructor is written in source, so it is classified as hand-written.
/// </summary>
public sealed class ParameterlessPrimaryConstructorClass()
{
    /// <summary>Gets the value.</summary>
    public int Value { get; } = Environment.ProcessorCount switch { 1 => 10, _ => 0 };
}

/// <summary>
///     A struct with a field initializer and an explicit expression-bodied parameterless constructor
///     that assigns one field. C# never generates a struct's parameterless constructor, so detection
///     must NOT exempt it, even though its only sequence point covers one field store.
/// </summary>
public struct ExpressionBodiedConstructorStruct
{
    /// <summary>The initial value.</summary>
    public int Initial = 1;

    /// <summary>The value.</summary>
    public int Value;

    /// <summary>Initializes a new instance of the <see cref="ExpressionBodiedConstructorStruct"/> struct.</summary>
    public ExpressionBodiedConstructorStruct() => Value = 2;
}
