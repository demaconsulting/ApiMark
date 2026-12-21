// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Exact-output tests for the attributes shown in .NET signatures: the contract attributes of the framework
///     (AttributeUsage, DllImport, LibraryImport, nullable analysis, caller information, Experimental,
///     EditorBrowsable), the public attributes of the documented assembly with every argument shape, the hidden
///     attributes, and where each attribute is placed (fixture <c>AttributeShapes.cs</c>).
/// </summary>
public class DotNetEmitterSignatureAttributeTests
{
    /// <summary>The fixture namespace.</summary>
    private const string Namespace = "ApiMark.DotNet.Fixtures.Attributes";

    /// <summary>The page folder of the fixture namespace.</summary>
    private const string Folder = "ApiMark.DotNet.Fixtures/Attributes";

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

    /// <summary>Returns the member cells of a page's overview tables whose second column is <paramref name="header"/>.</summary>
    /// <param name="key">The page key.</param>
    /// <param name="header">The header of the second column.</param>
    /// <returns>The first cell of every row.</returns>
    private static List<string> MemberCells(string key, string header) =>
        Page(key).Operations.OfType<TableOperation>()
            .Where(t => t.Headers.Length > 1 && t.Headers[1] == header)
            .SelectMany(t => t.Rows)
            .Select(r => r[0])
            .ToList();

    /// <summary>Returns a fixture type of the attribute namespace from a Cecil-loaded fixture assembly.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="name">The metadata name of the type.</param>
    /// <returns>The type definition.</returns>
    private static TypeDefinition FixtureType(AssemblyDefinition assembly, string name) =>
        assembly.MainModule.GetType($"{Namespace}.{name}");

    /// <summary>
    ///     Validates the exact signature of every fixture declaration that carries a contract attribute: each
    ///     allow-listed framework attribute, the rebuilt DllImport, and the public attributes of the assembly with
    ///     every argument shape, each on its own line, as an inline parameter attribute, or as a
    ///     <c>[return: ...]</c> line.
    /// </summary>
    /// <param name="key">The page key below the fixture folder.</param>
    /// <param name="expected">The exact expected signature, its lines joined with <c>" | "</c>.</param>
    [Theory]
    [InlineData("ShapeAttribute", "[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = true)] | public sealed class ShapeAttribute : Attribute")]
    [InlineData("ShapeOptions", "[Flags] | [EditorBrowsable(EditorBrowsableState.Advanced)] | public enum ShapeOptions")]
    [InlineData("ShapeKind/Legacy", "[EditorBrowsable(EditorBrowsableState.Never)] | public const ShapeKind Legacy = 9")]
    [InlineData("PreviewWidget", "[EditorBrowsable(EditorBrowsableState.Never)] | [Experimental(\"AMX0001\", UrlFormat = \"https://example.com/{0}\")] | public sealed class PreviewWidget")]
    [InlineData("AttributeConsumer/Named", "[Shape(\"A \\\"quoted\\\" \\\\ name\", ShapeKind.Circle, Options = ShapeOptions.Filled | ShapeOptions.Shadowed, Marker = '\\'', Limit = 5L)] | public void Named()")]
    [InlineData("AttributeConsumer/Typed", "[Shape(typeof(List<int>), Target = typeof(Dictionary<,>))] | public void Typed()")]
    [InlineData("AttributeConsumer/Sized", "[Shape(new int[] { 3, 4 }, Tags = new string[] { \"x\", \"y\" })] | public void Sized()")]
    [InlineData("AttributeConsumer/Twice", "[Shape(\"a\", ShapeKind.None)] | [Shape(\"b\", ShapeKind.Circle)] | public void Twice()")]
    [InlineData("AttributeConsumer/NullValue", "[Value(null)] | public void NullValue()")]
    [InlineData("AttributeConsumer/BoxedEnum", "[Value(ShapeKind.Square)] | public void BoxedEnum()")]
    [InlineData("AttributeConsumer/BoxedArray", "[Value(new int[] { 1, 2 })] | public void BoxedArray()")]
    [InlineData("AttributeConsumer/TypedArray", "[Shape(typeof(List<int>[]))] | public void TypedArray()")]
    [InlineData("AttributeConsumer/Unnamed", "[Value((ShapeKind)7)] | public void Unnamed()")]
    [InlineData("AttributeConsumer/NegativeUnnamed", "[Value((ShapeKind)(-1))] | public void NegativeUnnamed()")]
    [InlineData("AttributeConsumer/Tagged", "[Tagged<int>] | public int Tagged { get; set; }")]
    [InlineData("AttributeConsumer/Changed", "[EditorBrowsable(EditorBrowsableState.Advanced)] | public event EventHandler? Changed")]
    [InlineData("NullabilityContracts/Cached", "[MaybeNull] | public string Cached { get; set; }")]
    [InlineData("NullabilityContracts/Name", "[AllowNull] | public string Name { get; set; }")]
    [InlineData("NullabilityContracts/Label", "[DisallowNull] | public string? Label { get; set; }")]
    [InlineData("NullabilityContracts/Required", "[NotNull] | public string? Required")]
    [InlineData("NullabilityContracts/TryGet", "public bool TryGet(string key, [NotNullWhen(true)] out string? value)")]
    [InlineData("NullabilityContracts/TryFind", "public bool TryFind([MaybeNullWhen(false)] out string value)")]
    [InlineData("NullabilityContracts/Normalize", "[return: NotNullIfNotNull(\"path\")] | public string? Normalize(string? path)")]
    [InlineData("NullabilityContracts/Fail", "[DoesNotReturn] | public void Fail()")]
    [InlineData("NullabilityContracts/Check", "public void Check([DoesNotReturnIf(false)] bool condition)")]
    [InlineData("NullabilityContracts/Init", "[MemberNotNull(\"Label\")] | public void Init()")]
    [InlineData("NullabilityContracts/HasLabel", "[MemberNotNullWhen(true, \"Label\")] | public bool HasLabel { get; }")]
    [InlineData("NullabilityContracts/Ensure", "public void Ensure([NotNull] ref string? text)")]
    [InlineData("CallerInfoShapes/Trace", "public static string Trace(string message, [CallerMemberName] string member = \"\", [CallerFilePath] string file = \"\", [CallerLineNumber] int line = 0)")]
    [InlineData("CallerInfoShapes/Require", "public static void Require(bool condition, [CallerArgumentExpression(\"condition\")] string? expression = null)")]
    [InlineData("Producer{1}", "[return: MaybeNull] | public delegate T Producer<T>([AllowNull] T seed)")]
    [InlineData("NativeShapes/MessageBeep", "[DllImport(\"user32.dll\")] | public static int MessageBeep(uint type)")]
    [InlineData("NativeShapes/Ticks", "[DllImport(\"kernel32.dll\", EntryPoint = \"GetTickCount64\", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl, SetLastError = true)] | public static ulong Ticks()")]
    [InlineData("NativeShapes/CoFreeUnusedLibraries", "[DllImport(\"ole32.dll\", ExactSpelling = true, PreserveSig = false)] | public static void CoFreeUnusedLibraries()")]
    [InlineData("NativeShapes/MessageBeepStrict", "[DllImport(\"user32.dll\", EntryPoint = \"MessageBeep\", BestFitMapping = false, ThrowOnUnmappableChar = true)] | public static int MessageBeepStrict(uint type)")]
    [InlineData("NativeShapes/TickCount", "[LibraryImport(\"kernel32.dll\", EntryPoint = \"GetTickCount64\")] | public static ulong TickCount()")]
    [InlineData("AttributeExtensions/Secret", "extension(AttributeReceiver receiver) | { |     [EditorBrowsable(EditorBrowsableState.Never)] |     public int Secret { get; } | }")]
    public void DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_SignaturesMatchDeclarations(string key, string expected)
    {
        // Arrange / Act
        var signatures = Signatures($"{Folder}/{key}");

        // Assert
        Assert.Equal(expected, Assert.Single(signatures));
    }

    /// <summary>
    ///     Validates that no signature of the fixture namespace shows a compiler-generated attribute, a tooling
    ///     attribute, or an internal attribute of the documented assembly, and that a member carrying only such
    ///     attributes reads as its bare declaration.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_HiddenAttributesNotShown()
    {
        // Arrange: attribute names that must never appear, and no attribute may keep its Attribute suffix
        string[] hidden =
        [
            "[Nullable", "NullableContext", "CompilerGenerated", "[Extension", "ExtensionMarker", "IsReadOnly",
            "Debugger", "ExcludeFromCodeCoverage", "SuppressMessage", "[InternalMarker", "GeneratedCode",
            "SkipLocalsInit", "ParamArray", "RefSafetyRules",
        ];
        var suffixed = new System.Text.RegularExpressions.Regex(@"\[(return: )?[\w.]*Attribute\b");

        // Act
        var hiddenSignature = Signatures($"{Folder}/AttributeConsumer/Hidden");
        var allSignatures = Gradual.Value.Writers
            .Where(w => w.Key.StartsWith(Folder + "/", StringComparison.Ordinal))
            .SelectMany(w => w.Value.Operations.OfType<SignatureOperation>())
            .Select(s => s.Code)
            .ToList();

        // Assert
        Assert.Equal("public void Hidden(string? text)", Assert.Single(hiddenSignature));
        Assert.NotEmpty(allSignatures);
        Assert.All(allSignatures, signature =>
        {
            Assert.DoesNotContain(hidden, text => signature.Contains(text, StringComparison.Ordinal));
            Assert.DoesNotMatch(suffixed, signature);
        });
    }

    /// <summary>
    ///     Validates that headings and overview rows name members without their attributes, which only
    ///     signature blocks show.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_HeadingsAndRowsOmitAttributes()
    {
        // Arrange / Act
        var contractRows = MemberCells($"{Folder}/NullabilityContracts", "Returns");
        var callerRows = MemberCells($"{Folder}/CallerInfoShapes", "Returns");
        var heading = Page($"{Folder}/NullabilityContracts/TryGet").Operations.OfType<HeadingOperation>().First();

        // Assert
        Assert.Contains(contractRows, r => r.Contains("TryGet(string key, out string? value)", StringComparison.Ordinal));
        Assert.Contains(callerRows, r => r.Contains("Trace(string message, string member", StringComparison.Ordinal));
        Assert.DoesNotContain(contractRows, r => r.Contains("[NotNull", StringComparison.Ordinal) || r.Contains("[MaybeNull", StringComparison.Ordinal));
        Assert.DoesNotContain(callerRows, r => r.Contains("[Caller", StringComparison.Ordinal));
        Assert.DoesNotContain("NotNullWhen", heading.Text, StringComparison.Ordinal);
    }

    /// <summary>Validates that the single-file output shows the same attributes as the gradual pages.</summary>
    /// <param name="expected">An exact expected signature, its lines joined with <c>" | "</c>.</param>
    [Theory]
    [InlineData("[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = true)] | public sealed class ShapeAttribute : Attribute")]
    [InlineData("[Shape(\"A \\\"quoted\\\" \\\\ name\", ShapeKind.Circle, Options = ShapeOptions.Filled | ShapeOptions.Shadowed, Marker = '\\'', Limit = 5L)] | public void Named()")]
    [InlineData("public bool TryGet(string key, [NotNullWhen(true)] out string? value)")]
    [InlineData("[return: NotNullIfNotNull(\"path\")] | public string? Normalize(string? path)")]
    [InlineData("[DllImport(\"kernel32.dll\", EntryPoint = \"GetTickCount64\", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl, SetLastError = true)] | public static ulong Ticks()")]
    [InlineData("extension(AttributeReceiver receiver) | { |     [EditorBrowsable(EditorBrowsableState.Never)] |     public int Secret { get; } | }")]
    public void DotNetEmitterSingleFile_Emit_SignatureAttributes_SignaturesMatchGradual(string expected)
    {
        // Arrange / Act
        var signatures = SingleFile.Value.GetWriter("", "api").Operations.OfType<SignatureOperation>().Select(s => Flatten(s.Code)).ToList();

        // Assert
        Assert.Contains(expected, signatures);
    }

    /// <summary>
    ///     Validates that the <c>[Obsolete]</c> and <c>[Flags]</c> lines keep their place before every other
    ///     attribute line.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildSignatures_ObsoleteAndFlags_PrecedeOtherAttributes()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var oldNamed = FixtureType(assembly, "AttributeConsumer").Methods.Single(m => m.Name == "OldNamed");
        var options = FixtureType(assembly, "ShapeOptions");

        // Act
        var memberSignature = DotNetEmitter.BuildMemberSignature(oldNamed, Namespace);
        var typeSignature = DotNetEmitter.BuildTypeSignature(options, Namespace);

        // Assert
        Assert.Equal("[Obsolete(\"Use Named.\")]\n[EditorBrowsable(EditorBrowsableState.Never)]\npublic void OldNamed()", memberSignature);
        Assert.StartsWith("[Flags]\n[EditorBrowsable(", typeSignature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that constructor and indexer parameters show their attributes inline in the signature, while
    ///     the parameter type list of headings and cross-reference labels does not.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMemberSignature_ConstructorAndIndexerParameters_ShowAttributesInline()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var consumer = FixtureType(assembly, "AttributeConsumer");
        var constructor = consumer.Methods.Single(m => m.IsConstructor && !m.IsStatic);
        var indexer = consumer.Properties.Single(p => p.HasParameters);

        // Act
        var constructorSignature = DotNetEmitter.BuildMemberSignature(constructor, Namespace);
        var indexerSignature = DotNetEmitter.BuildMemberSignature(indexer, Namespace);
        var typeList = DotNetEmitter.BuildParameterTypeList(constructor);

        // Assert
        Assert.Equal("public AttributeConsumer([CallerFilePath] string file = \"\")", constructorSignature);
        Assert.Equal("public string? this[[DisallowNull] string key] { get; }", indexerSignature);
        Assert.DoesNotContain("[", typeList, StringComparison.Ordinal);
    }
}
