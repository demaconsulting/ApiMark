// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Exact-output tests for the declarations whose C# modifiers or types metadata encodes
///     indirectly: covariant-return and sealed overrides, fixed size buffers, arrays of arrays,
///     generic variance, enum underlying types and <c>[Flags]</c>, <c>readonly</c> struct members,
///     <c>volatile</c> fields, typed literals, <c>dynamic</c>, native integers, finalizers, and static
///     abstract interface members (fixture <c>DeclarationFidelityShapes.cs</c>).
/// </summary>
public class DotNetEmitterDeclarationFidelityTests
{
    /// <summary>The fixture namespace.</summary>
    private const string Namespace = "ApiMark.DotNet.Fixtures.Fidelity";

    /// <summary>The page folder of the fixture namespace.</summary>
    private const string Folder = "ApiMark.DotNet.Fixtures/Fidelity";

    /// <summary>The gradual-disclosure output, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> Gradual = new(() => Emit(OutputFormat.GradualDisclosure));

    /// <summary>The single-file output, emitted once for every test of the class.</summary>
    private static readonly Lazy<InMemoryMarkdownWriterFactory> SingleFile = new(() => Emit(OutputFormat.SingleFile));

    /// <summary>Emits the fixture assembly at the <see cref="ApiVisibility.All"/> tier.</summary>
    /// <param name="format">The output format.</param>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory Emit(OutputFormat format)
    {
        var options = new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
            Visibility = ApiVisibility.All,
        };
        var factory = new InMemoryMarkdownWriterFactory();
        new DotNetGenerator(options).Parse(new InMemoryContext()).Emit(factory, new EmitConfig { Format = format }, new InMemoryContext());
        return factory;
    }

    /// <summary>Returns the gradual-disclosure page with the given key.</summary>
    /// <param name="key">The page key.</param>
    /// <returns>The page writer.</returns>
    private static InMemoryMarkdownWriter Page(string key)
    {
        var page = Gradual.Value.Writers.TryGetValue(key, out var writer) ? writer : null;
        Assert.True(page != null, $"Missing page '{key}'");
        return page!;
    }

    /// <summary>Returns the signatures of a gradual-disclosure page, each on one line.</summary>
    /// <param name="key">The page key.</param>
    /// <returns>The signatures in page order.</returns>
    private static List<string> Signatures(string key) =>
        Page(key).Operations.OfType<SignatureOperation>().Select(s => Flatten(s.Code)).ToList();

    /// <summary>Joins the lines of a signature with <c>" | "</c>.</summary>
    /// <param name="code">The signature code.</param>
    /// <returns>The one-line signature.</returns>
    private static string Flatten(string code) => code.Replace("\r\n", "\n").Replace("\n", " | ");

    /// <summary>Returns the rows of a page's table whose first header is <c>Member</c> and that has a column named <paramref name="header"/>.</summary>
    /// <param name="key">The page key.</param>
    /// <param name="header">The header of the second column.</param>
    /// <returns>The rows.</returns>
    private static List<string[]> Rows(string key, string header) =>
        Page(key).Operations.OfType<TableOperation>()
            .Where(t => t.Headers.Length > 1 && t.Headers[1] == header)
            .SelectMany(t => t.Rows)
            .ToList();

    /// <summary>Returns every signature of the single-file output, each on one line.</summary>
    /// <returns>The signatures.</returns>
    private static List<string> SingleFileSignatures() =>
        SingleFile.Value.GetWriter("", "api").Operations.OfType<SignatureOperation>().Select(s => Flatten(s.Code)).ToList();

    /// <summary>
    ///     Validates the exact signature of every fixture member whose modifiers or types metadata
    ///     encodes indirectly (N2–N9, N13–N15, N20 of issue #160 and the const decimal, line
    ///     separator, and static interface member findings).
    /// </summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("CovariantDog/Clone", "public override CovariantDog Clone()")]
    [InlineData("CovariantDog/Parent", "public override CovariantDog Parent { get; }")]
    [InlineData("CovariantDog/Sibling", "public override CovariantDog Sibling()")]
    [InlineData("CovariantDog/Offspring", "public sealed override CovariantDog Offspring()")]
    [InlineData("CovariantMammal/Sibling", "public abstract override CovariantMammal Sibling()")]
    [InlineData("CovariantAnimal/Clone", "public virtual CovariantAnimal Clone()")]
    [InlineData("SealedOverrides/Text", "public sealed override string? Text { get; protected set; }")]
    [InlineData("SealedOverrides/Describe", "public override string Describe()")]
    [InlineData("SealedOverrides/ToString", "public override string ToString()")]
    [InlineData("OpenSealedOverride/Describe", "public sealed override string Describe()")]
    [InlineData("FixedBuffers/Data", "public fixed byte Data[16]")]
    [InlineData("FixedBuffers/Words", "public fixed int Words[4]")]
    [InlineData("ArrayShapes/Jagged", "public int[][] Jagged(int[][,] mixed)")]
    [InlineData("ArrayShapes/Grid", "public int[,][] Grid(int[,][] grid)")]
    [InlineData("ArrayShapes/NullableJagged", "public string?[]?[] NullableJagged(string?[]?[] values)")]
    [InlineData("ArrayShapes/ThreeLevels", "public int[][][] ThreeLevels(int[][][] values)")]
    [InlineData("ArrayShapes/Cubes", "public int[][,,] Cubes")]
    [InlineData("IVariant{2}", "public interface IVariant<in TIn, out TOut>")]
    [InlineData("Factory{1}", "public delegate TOut Factory<out TOut>()")]
    [InlineData("Consumer{1}", "public delegate void Consumer<in T>(T value)")]
    [InlineData("FlagOptions", "[Flags] | public enum FlagOptions : long")]
    [InlineData("ByteColor", "public enum ByteColor : byte")]
    [InlineData("PlainEnum", "public enum PlainEnum")]
    [InlineData("ByteColor/Red", "public const ByteColor Red = 1")]
    [InlineData("MutableStruct/Get", "public readonly int Get()")]
    [InlineData("MutableStruct/Set", "public void Set(int value)")]
    [InlineData("MutableStruct/Mixed", "public int Mixed { readonly get; set; }")]
    [InlineData("MutableStruct/Doubled", "public readonly int Doubled { get; }")]
    [InlineData("MutableStruct/Auto", "public int Auto { get; set; }")]
    [InlineData("MutableStruct/Changed", "public readonly event EventHandler? Changed")]
    [InlineData("MutableStruct/ToString", "public override readonly string ToString()")]
    [InlineData("ImmutableStruct/Get", "public int Get()")]
    [InlineData("ImmutableStruct/Value", "public int Value { get; }")]
    [InlineData("VolatileFields/Flag", "public volatile int Flag")]
    [InlineData("VolatileFields/Ready", "public static volatile bool Ready")]
    [InlineData("LiteralShapes/Ratio", "public const float Ratio = 1.5f")]
    [InlineData("LiteralShapes/Big", "public const long Big = 5L")]
    [InlineData("LiteralShapes/Mask", "public const uint Mask = 7u")]
    [InlineData("LiteralShapes/Huge", "public const ulong Huge = 9UL")]
    [InlineData("LiteralShapes/Precise", "public const double Precise = 2.5")]
    [InlineData("LiteralShapes/Rate", "public const decimal Rate = 1.25m")]
    [InlineData("LiteralShapes/NotConstant", "public static readonly decimal NotConstant")]
    [InlineData("LiteralShapes/Separator", "public const char Separator = ';'")]
    [InlineData("LiteralShapes/LineSeparated", "public const string LineSeparated = \"a\\u2028b\\u2029c\"")]
    [InlineData("LiteralShapes/Pair", "public const string Pair = \"\U0001F600\"")]
    [InlineData("LiteralShapes/Defaults", "public void Defaults(decimal m = 1.25m, float f = 1.5f, long l = 5L, uint u = 7u, ulong ul = 9UL, double d = 2.5, long? maybe = 3L, ByteColor color = ByteColor.Red)")]
    [InlineData("DynamicShapes/Echo", "public dynamic Echo(dynamic d, List<dynamic> l)")]
    [InlineData("DynamicShapes/Values", "public dynamic[] Values(dynamic[] values)")]
    [InlineData("DynamicShapes/ByRef", "public void ByRef(ref dynamic value, out dynamic result)")]
    [InlineData("DynamicShapes/ReadOnly", "public virtual void ReadOnly(in dynamic value, dynamic next)")]
    [InlineData("DynamicShapes/Map", "public Dictionary<int, dynamic> Map()")]
    [InlineData("DynamicShapes/Pair", "public (int Id, dynamic Value) Pair()")]
    [InlineData("DynamicShapes/Nested", "public DynamicOuter<dynamic>.Inner<int>? Nested()")]
    [InlineData("DynamicShapes/Maybe", "public dynamic? Maybe()")]
    [InlineData("DynamicShapes/Field", "public dynamic? Field")]
    [InlineData("DynamicShapes/Property", "public dynamic? Property { get; set; }")]
    [InlineData("DynamicShapes/Mixed", "public Dictionary<string, (int? Count, dynamic? Value, string? Name)>?[] Mixed(List<(long Size, dynamic Value)?>? values)")]
    [InlineData("DynamicShapes/Long", "public void Long((int, int, int, int, int, int, int, dynamic, string?) values)")]
    [InlineData("DynamicList", "public class DynamicList : List<dynamic>")]
    [InlineData("NativeIntegerShapes/Native", "public nint Native(nuint u, nint p)")]
    [InlineData("NativeIntegerShapes/Values", "public nint[] Values")]
    [InlineData("NativeIntegerShapes/Sizes", "public List<nuint> Sizes")]
    [InlineData("FinalizerWidget/Finalize", "~FinalizerWidget()")]
    [InlineData("FinalizerBox{1}/Finalize", "~FinalizerBox()")]
    [InlineData("IStaticShapes{1}/Create", "public static abstract TSelf Create()")]
    [InlineData("IStaticShapes{1}/CreateDefault", "public static virtual TSelf CreateDefault()")]
    [InlineData("IStaticShapes{1}/Count", "public static virtual int Count { get; }")]
    [InlineData("IStaticShapes{1}/Instance", "public int Instance()")]
    public void DotNetEmitterGradualDisclosure_Emit_DeclarationFidelity_SignaturesMatchDeclarations(string key, string expected)
    {
        // Arrange / Act
        var signatures = Signatures($"{Folder}/{key}");

        // Assert
        Assert.Equal(expected, Assert.Single(signatures));
    }

    /// <summary>
    ///     Validates that the static abstract operators of an interface show <c>static abstract</c>,
    ///     including a conversion operator.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_StaticAbstractOperators_ShowAbstract()
    {
        // Arrange / Act
        var signatures = Signatures($"{Folder}/IStaticShapes{{1}}/operators");

        // Assert
        Assert.Contains("public static abstract TSelf operator +(TSelf left, TSelf right)", signatures);
        Assert.Contains("public static abstract implicit operator TSelf(int value)", signatures);
    }

    /// <summary>
    ///     Validates the overview rows: a fixed size buffer's type is its element type, a finalizer is
    ///     listed as <c>~Type()</c> without accessibility, and <c>dynamic</c>, native integers, and
    ///     arrays of arrays read as in the signatures.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_DeclarationFidelity_RowsMatchSignatures()
    {
        // Arrange / Act
        var fixedRows = Rows($"{Folder}/FixedBuffers", "Type");
        var finalizerRows = Rows($"{Folder}/FinalizerWidget", "Returns");
        var arrayRows = Rows($"{Folder}/ArrayShapes", "Returns");
        var dynamicRows = Rows($"{Folder}/DynamicShapes", "Returns");
        var nativeRows = Rows($"{Folder}/NativeIntegerShapes", "Returns");

        // Assert
        Assert.Contains(fixedRows, r => r[0] == "[Data](FixedBuffers/Data.md)" && r[1] == "fixed byte");
        Assert.Contains(finalizerRows, r => r[0] == "[\\~FinalizerWidget()](FinalizerWidget/Finalize.md)" && r[1] == "void");
        Assert.Contains(arrayRows, r => r[0] == "[Jagged(int[][,] mixed)](ArrayShapes/Jagged.md)" && r[1] == "int[][]");
        Assert.Contains(dynamicRows, r => r[0] == "[Echo(dynamic d, List\\<dynamic\\> l)](DynamicShapes/Echo.md)" && r[1] == "dynamic");
        Assert.Contains(dynamicRows, r => r[1] == "DynamicOuter\\<dynamic\\>.[Inner](DynamicOuter{1}/Inner{1}.md)\\<int\\>?");
        Assert.Contains(nativeRows, r => r[0] == "[Native(nuint u, nint p)](NativeIntegerShapes/Native.md)" && r[1] == "nint");
    }

    /// <summary>Validates that a finalizer page is headed <c>~Type()</c> while its file keeps the metadata name.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_Finalizer_HeadingUsesTildeName()
    {
        // Arrange / Act
        var heading = Page($"{Folder}/FinalizerWidget/Finalize").Operations.OfType<HeadingOperation>().First();

        // Assert
        Assert.Equal("\\~FinalizerWidget()", heading.Text);
    }

    /// <summary>
    ///     Validates that the documentation IDs and page keys of members whose display changed
    ///     (<c>dynamic</c>, <c>nint</c>, arrays of arrays, finalizers) still match the compiler's XML
    ///     documentation, so their summaries are found and a <c>cref</c> to them links to their page.
    /// </summary>
    /// <param name="typeName">The declaring fixture type.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="expectedId">The XML documentation ID the compiler writes.</param>
    /// <param name="expectedLink">The link a <c>cref</c> to the member renders on the <c>FidelityLinks</c> page.</param>
    [Theory]
    [InlineData("ArrayShapes", "Jagged", "M:ApiMark.DotNet.Fixtures.Fidelity.ArrayShapes.Jagged(System.Int32[0:,0:][])", "[`ArrayShapes.Jagged(int[][,])`](ArrayShapes/Jagged.md)")]
    [InlineData("DynamicShapes", "Echo", "M:ApiMark.DotNet.Fixtures.Fidelity.DynamicShapes.Echo(System.Object,System.Collections.Generic.List{System.Object})", "[`DynamicShapes.Echo(dynamic, List<dynamic>)`](DynamicShapes/Echo.md)")]
    [InlineData("NativeIntegerShapes", "Native", "M:ApiMark.DotNet.Fixtures.Fidelity.NativeIntegerShapes.Native(System.UIntPtr,System.IntPtr)", "[`NativeIntegerShapes.Native(nuint, nint)`](NativeIntegerShapes/Native.md)")]
    [InlineData("FinalizerWidget", "Finalize", "M:ApiMark.DotNet.Fixtures.Fidelity.FinalizerWidget.Finalize", "(FinalizerWidget/Finalize.md)")]
    public void DotNetEmitterGradualDisclosure_Emit_ChangedDisplayNames_KeepDocumentationIdsAndPages(string typeName, string methodName, string expectedId, string expectedLink)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = assembly.MainModule.Types.Single(t => t.Namespace == Namespace && t.Name == typeName).Methods.Single(m => m.Name == methodName);
        var xml = File.ReadAllText(FixturePaths.GetFixtureXmlDoc());

        // Act
        var memberId = DotNetEmitter.BuildMemberId(method);
        var links = string.Join("\n", Page($"{Folder}/FidelityLinks").Operations.OfType<ParagraphOperation>().Select(p => p.Text));

        // Assert: the ID is the compiler's, the page exists under the metadata name, and the cref links to it
        Assert.Equal(expectedId, memberId);
        Assert.Contains($"name=\"{expectedId}\"", xml, StringComparison.Ordinal);
        Assert.True(Gradual.Value.Writers.ContainsKey($"{Folder}/{typeName}/{methodName}"));
        Assert.Contains(expectedLink, links, StringComparison.Ordinal);
    }

    /// <summary>Validates that the single-file output shows the same declarations as the gradual pages.</summary>
    /// <param name="expected">An exact expected signature.</param>
    [Theory]
    [InlineData("public override CovariantDog Clone()")]
    [InlineData("public sealed override string? Text { get; protected set; }")]
    [InlineData("public fixed byte Data[16]")]
    [InlineData("public int[][] Jagged(int[][,] mixed)")]
    [InlineData("public interface IVariant<in TIn, out TOut>")]
    [InlineData("[Flags] | public enum FlagOptions : long")]
    [InlineData("public int Mixed { readonly get; set; }")]
    [InlineData("public volatile int Flag")]
    [InlineData("public const decimal Rate = 1.25m")]
    [InlineData("public dynamic Echo(dynamic d, List<dynamic> l)")]
    [InlineData("public nint Native(nuint u, nint p)")]
    [InlineData("~FinalizerWidget()")]
    [InlineData("public static abstract TSelf Create()")]
    public void DotNetEmitterSingleFile_Emit_DeclarationFidelity_SignaturesMatchDeclarations(string expected)
    {
        // Arrange / Act
        var signatures = SingleFileSignatures();

        // Assert
        Assert.Contains(expected, signatures);
    }
}
