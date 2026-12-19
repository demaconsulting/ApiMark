// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore describeextensionreceiver extensionextensionreceiverdescribe extensionreceiver extensionref inttwice extensionstringtwice extensionstringsize intsize

using System.Xml.Linq;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Tests for C# 14 extension blocks: recognizing the compiler's metadata (grouping and marker types,
///     skeleton members, implementation methods), the documentation-ID rules, the rendered names and scoped
///     signatures, and the exact gradual-disclosure and single-file output for the
///     <c>ExtensionBlockShapes</c> fixture, including that classic <c>this</c>-parameter extension methods
///     keep their output.
/// </summary>
public class DotNetEmitterExtensionBlockTests
{
    /// <summary>Full name of the fixture static class that declares the extension blocks.</summary>
    private const string ShapesName = "ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes";

    /// <summary>Page key of the fixture static class's type page.</summary>
    private const string ShapesKey = "ApiMark.DotNet.Fixtures/ExtensionBlocks/ExtensionBlockShapes";

    /// <summary>The fixture namespace, used as the context namespace of signatures.</summary>
    private const string Namespace = "ApiMark.DotNet.Fixtures.ExtensionBlocks";

    /// <summary>Reads the fixture assembly afresh, so each test analyzes its own module.</summary>
    /// <returns>The assembly; the caller disposes it.</returns>
    private static AssemblyDefinition LoadFixture() => AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());

    /// <summary>Returns the fixture static class that declares the extension blocks.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <returns>The static class.</returns>
    private static TypeDefinition Shapes(AssemblyDefinition assembly) => assembly.MainModule.GetType(ShapesName);

    /// <summary>Returns the extension blocks of the fixture static class.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <returns>The blocks in display order.</returns>
    private static IReadOnlyList<ExtensionBlock> Blocks(AssemblyDefinition assembly) =>
        DotNetExtensionBlocks.For(assembly.MainModule).GetBlocks(Shapes(assembly));

    /// <summary>Returns the extension member named <paramref name="name"/> of the fixture's blocks.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="name">The member's metadata name.</param>
    /// <returns>The skeleton member.</returns>
    private static IMemberDefinition Member(AssemblyDefinition assembly, string name) =>
        Blocks(assembly).SelectMany(b => b.Members).Single(m => m.Name == name);

    /// <summary>Parses the fixture assembly with the given visibility.</summary>
    /// <param name="visibility">The documented visibility tier.</param>
    /// <returns>The emitter.</returns>
    private static DotNetEmitter BuildEmitter(ApiVisibility visibility = ApiVisibility.Public) =>
        (DotNetEmitter)new DotNetGenerator(new DotNetGeneratorOptions
        {
            AssemblyPath = FixturePaths.GetFixtureDll(),
            XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
            Visibility = visibility,
        }).Parse(new InMemoryContext());

    /// <summary>Emits the fixture assembly in gradual-disclosure format.</summary>
    /// <param name="visibility">The documented visibility tier.</param>
    /// <returns>The populated factory.</returns>
    private static InMemoryMarkdownWriterFactory EmitGradual(ApiVisibility visibility = ApiVisibility.Public)
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = BuildEmitter(visibility);
        new DotNetEmitterGradualDisclosure(emitter, emitter.Model).Emit(factory, new EmitConfig(), new InMemoryContext());
        return factory;
    }

    /// <summary>Emits the fixture assembly in single-file format.</summary>
    /// <returns>The recorded operations of the single output file.</returns>
    private static List<MarkdownOperation> EmitSingle()
    {
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = BuildEmitter();
        new DotNetEmitterSingleFile(emitter, emitter.Model).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());
        return factory.GetWriter("", "api").Operations.ToList();
    }

    /// <summary>
    ///     Renders recorded Markdown operations as the Markdown file the real writer produces: blocks
    ///     separated by a blank line, fenced signatures and code, and pipe tables with a separator row.
    /// </summary>
    /// <param name="operations">The operations to render.</param>
    /// <returns>The Markdown text without a trailing newline.</returns>
    private static string Render(IEnumerable<MarkdownOperation> operations)
    {
        static string Row(IEnumerable<string> cells) => $"| {string.Join(" | ", cells)} |";
        return string.Join("\n\n", operations.Select(op => op switch
        {
            HeadingOperation h => $"{new string('#', h.Level)} {h.Text}",
            SignatureOperation s => $"```{s.Language}\n{s.Code}\n```",
            CodeBlockOperation c => $"```{c.Language}\n{c.Code}\n```",
            ParagraphOperation p => p.Text,
            TableOperation t => string.Join("\n", new[] { Row(t.Headers), Row(t.Headers.Select(_ => "---")) }.Concat(t.Rows.Select(Row))),
            LinkOperation l => $"[{l.Text}]({l.RelativePath})",
            _ => throw new InvalidOperationException($"Unexpected operation {op}"),
        }));
    }

    /// <summary>Renders one gradual-disclosure page.</summary>
    /// <param name="factory">The populated factory.</param>
    /// <param name="key">The page key.</param>
    /// <returns>The page's Markdown text.</returns>
    private static string Page(InMemoryMarkdownWriterFactory factory, string key) => Render(factory.Writers[key].Operations);

    /// <summary>
    ///     Adds synthesized extension conversion operators to the freshly loaded fixture, before any analysis:
    ///     a skeleton <c>op_Implicit(ExtensionReceiver) : string</c> in the <c>extension(ExtensionReceiver receiver)</c>
    ///     block and a skeleton <c>op_Explicit(IEnumerable&lt;T&gt;) : T</c> in the
    ///     <c>extension&lt;T&gt;(IEnumerable&lt;T&gt; source)</c> block, each with the implementation method the
    ///     compiler would generate on the static class.
    /// </summary>
    /// <remarks>
    ///     C# 14 compilers reject conversion operators in extension blocks (CS9282), so the fixture cannot
    ///     declare them; the model is built with Cecil in the shape the compiler uses for the other extension
    ///     operators. The blocks are located structurally (marker method parameter name and type) rather than
    ///     through <see cref="DotNetExtensionBlocks"/>, whose analysis is cached on first use.
    /// </remarks>
    /// <param name="assembly">A freshly loaded fixture assembly that has not been analyzed yet.</param>
    /// <returns>The skeleton and implementation of the implicit and then the explicit conversion.</returns>
    private static List<(MethodDefinition Skeleton, MethodDefinition Implementation)> AddConversionOperators(AssemblyDefinition assembly)
    {
        var operatorAttributes = MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        var module = assembly.MainModule;
        var container = Shapes(assembly);
        var markerMethods = container.NestedTypes
            .SelectMany(g => g.NestedTypes)
            .SelectMany(m => m.Methods)
            .Where(m => m.Name == "<Extension>$" && m.Parameters.Count == 1)
            .ToList();
        var receiverMarker = markerMethods.Single(m => m.Parameters[0].Name == "receiver" && m.Parameters[0].ParameterType.Name == "ExtensionReceiver");
        var sourceMarker = markerMethods.Single(m => m.Parameters[0].Name == "source" && m.Parameters[0].ParameterType.Name == "IEnumerable`1");

        // Marks a skeleton method as a member of the block of the given marker method
        void AddToBlock(MethodDefinition markerMethod, MethodDefinition skeleton)
        {
            var grouping = markerMethod.DeclaringType.DeclaringType;
            var markerConstructor = grouping.Methods
                .Concat(grouping.Properties.SelectMany(p => new[] { p.GetMethod, p.SetMethod }).OfType<MethodDefinition>())
                .SelectMany(m => m.CustomAttributes)
                .First(a => a.AttributeType.Name == "ExtensionMarkerAttribute")
                .Constructor;
            var marker = new CustomAttribute(markerConstructor);
            marker.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, markerMethod.DeclaringType.Name));
            skeleton.CustomAttributes.Add(marker);
            grouping.Methods.Add(skeleton);
        }

        // Non-generic block: implicit conversion of the receiver to string
        var receiverType = receiverMarker.Parameters[0].ParameterType;
        var implicitSkeleton = new MethodDefinition("op_Implicit", operatorAttributes, module.TypeSystem.String);
        implicitSkeleton.Parameters.Add(new ParameterDefinition("receiver", ParameterAttributes.None, receiverType));
        AddToBlock(receiverMarker, implicitSkeleton);
        var implicitImplementation = new MethodDefinition("op_Implicit", operatorAttributes, module.TypeSystem.String);
        implicitImplementation.Parameters.Add(new ParameterDefinition("receiver", ParameterAttributes.None, receiverType));
        container.Methods.Add(implicitImplementation);

        // Generic block: explicit conversion of IEnumerable<T> to T, with the block's type parameter
        var openEnumerable = ((GenericInstanceType)sourceMarker.Parameters[0].ParameterType).ElementType;
        var groupingParameter = sourceMarker.DeclaringType.DeclaringType.GenericParameters[0];
        var explicitSkeleton = new MethodDefinition("op_Explicit", operatorAttributes, groupingParameter);
        explicitSkeleton.Parameters.Add(new ParameterDefinition(
            "source",
            ParameterAttributes.None,
            new GenericInstanceType(openEnumerable) { GenericArguments = { groupingParameter } }));
        AddToBlock(sourceMarker, explicitSkeleton);
        var explicitImplementation = new MethodDefinition("op_Explicit", operatorAttributes, module.TypeSystem.Void);
        var methodParameter = new GenericParameter("T", explicitImplementation);
        explicitImplementation.GenericParameters.Add(methodParameter);
        explicitImplementation.ReturnType = methodParameter;
        explicitImplementation.Parameters.Add(new ParameterDefinition(
            "source",
            ParameterAttributes.None,
            new GenericInstanceType(openEnumerable) { GenericArguments = { methodParameter } }));
        container.Methods.Add(explicitImplementation);

        return [(implicitSkeleton, implicitImplementation), (explicitSkeleton, explicitImplementation)];
    }

    // =========================================================================
    // Metadata recognition (DotNetExtensionBlocks)
    // =========================================================================

    /// <summary>Validates that every extension block of a static class is recognized once, in declaration-text order.</summary>
    [Fact]
    public void DotNetExtensionBlocks_GetBlocks_StaticClassWithBlocks_ReturnsOneBlockPerMarker()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var declarations = Blocks(assembly).Select(b => DotNetEmitter.BuildExtensionDeclaration(b, Namespace, includeConstraints: true)).ToList();

        // Assert
        Assert.Equal(
            [
                "extension(ExtensionReceiver other)",
                "extension(ExtensionReceiver receiver)",
                "extension(ExtensionReceiver)",
                "extension(ref int number)",
                "extension(string? text)",
                "extension<T>(IEnumerable<T> source)",
                "extension<T>(List<T> list) where T : class",
                "extension<TItem>(IEnumerable<TItem> items)",
            ],
            declarations);
    }

    /// <summary>
    ///     Validates that blocks extending the same type with different receiver names share one grouping
    ///     type but are separate blocks, each with its own members.
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_GetBlocks_SameReceiverDifferentNames_ReturnsSeparateBlocks()
    {
        // Arrange
        using var assembly = LoadFixture();
        var blocks = Blocks(assembly);

        // Act
        var other = blocks.Single(b => b.Receiver.Name == "other");
        var receiver = blocks.Single(b => b.Receiver.Name == "receiver");

        // Assert
        Assert.Same(other.GroupingType, receiver.GroupingType);
        Assert.NotSame(other.MarkerType, receiver.MarkerType);
        Assert.Equal(["Reset", "Undocumented"], other.Members.Select(m => m.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["Add", "Create", "Describe", "Doubled", "Empty", "Hidden", "Stored", "op_Addition", "op_AdditionAssignment"],
            receiver.Members.Select(m => m.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>Validates that a block with an unnamed receiver (static members only) is recognized with an empty receiver name.</summary>
    [Fact]
    public void DotNetExtensionBlocks_GetBlocks_UnnamedReceiver_HasEmptyReceiverName()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var unnamed = Blocks(assembly).Single(b => !b.HasNamedReceiver);

        // Assert
        Assert.Equal("ExtensionReceiver", unnamed.Receiver.ParameterType.Name);
        Assert.Equal(["CreateDefault"], unnamed.Members.Select(m => m.Name));
    }

    /// <summary>
    ///     Validates that every compiler-generated implementation method (methods, accessors, static
    ///     members, operators, compound operators, generic and <c>ref</c>-receiver members) is recognized,
    ///     while classic extension methods are not.
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_IsImplementation_BlockMembersAndClassicMethods_OnlyBlockImplementationsTrue()
    {
        // Arrange
        using var assembly = LoadFixture();
        var blocks = DotNetExtensionBlocks.For(assembly.MainModule);
        var methods = Shapes(assembly).Methods;

        // Act
        var implementations = methods.Where(blocks.IsImplementation).Select(DotNetEmitter.BuildMemberId).ToList();
        var others = methods.Where(m => !blocks.IsImplementation(m)).Select(m => m.Name).ToList();

        // Assert
        Assert.Equal(25, implementations.Count);
        Assert.Contains($"M:{ShapesName}.get_Doubled(ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionReceiver)", implementations);
        Assert.Contains($"M:{ShapesName}.set_Stored(ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionReceiver,System.Int32)", implementations);
        Assert.Contains($"M:{ShapesName}.get_Empty", implementations);
        Assert.Contains($"M:{ShapesName}.op_AdditionAssignment(ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionReceiver,System.Int32)", implementations);
        Assert.Contains($"M:{ShapesName}.Project``2(System.Collections.Generic.IEnumerable{{``0}},System.Func{{``0,``1}})", implementations);
        Assert.Contains($"M:{ShapesName}.Increment(System.Int32@)", implementations);
        Assert.Contains($"M:{ShapesName}.get_Size(System.String)", implementations);
        Assert.Contains($"M:{ShapesName}.get_Size(System.Int32@)", implementations);
        Assert.Equal(["Classic", "Describe"], others.Order(StringComparer.Ordinal));
    }

    /// <summary>Validates that a get/set extension property is linked to both accessor implementations.</summary>
    [Fact]
    public void DotNetExtensionBlocks_GetImplementations_GetSetProperty_ReturnsGetterAndSetter()
    {
        // Arrange
        using var assembly = LoadFixture();
        var stored = Member(assembly, "Stored");

        // Act
        var implementations = DotNetExtensionBlocks.For(assembly.MainModule).GetImplementations(stored);

        // Assert
        Assert.Equal(["get_Stored", "set_Stored"], implementations.Select(m => m.Name));
    }

    /// <summary>
    ///     Validates the implementation-ID rule against the compiler: for every documented extension member
    ///     (and accessor) the computed implementation ID is an entry of the XML documentation file whose
    ///     <c>&lt;inheritdoc cref&gt;</c> names that member.
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_BuildImplementationId_EveryDocumentedMember_MatchesCompilerXmlDoc()
    {
        // Arrange: the compiler's implementation entries and the member each one inherits from
        using var assembly = LoadFixture();
        var inheritsFrom = XDocument.Load(FixturePaths.GetFixtureXmlDoc()).Descendants("member")
            .Where(m => m.Element("inheritdoc")?.Attribute("cref") != null)
            .ToDictionary(m => (string)m.Attribute("name")!, m => (string)m.Element("inheritdoc")!.Attribute("cref")!);
        var checkedCount = 0;

        // Act / Assert
        foreach (var block in Blocks(assembly))
        {
            foreach (var member in block.Members.Where(m => m.Name != "Undocumented"))
            {
                var skeletons = member is PropertyDefinition p
                    ? new[] { p.GetMethod, p.SetMethod }.OfType<MethodDefinition>()
                    : [(MethodDefinition)member];
                foreach (var skeleton in skeletons)
                {
                    var implementationId = DotNetExtensionBlocks.BuildImplementationId(block, skeleton);
                    Assert.True(inheritsFrom.TryGetValue(implementationId, out var target), $"No compiler entry {implementationId}");
                    Assert.Equal(DotNetEmitter.BuildMemberId(member), target);
                    checkedCount++;
                }
            }
        }

        Assert.Equal(24, checkedCount);
    }

    /// <summary>
    ///     Validates that the skeleton signatures of generic blocks name the block's own type parameters
    ///     (<c>T</c> in one block, <c>TItem</c> in another block of the same grouping type), including in a
    ///     method's constraint, instead of the compiler's shared <c>$T0</c>.
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_For_GenericBlocks_RebindsToBlockTypeParameterNames()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var project = DotNetEmitter.BuildMemberSignature(Member(assembly, "Project"), Namespace);
        var firstOr = DotNetEmitter.BuildMemberSignature(Member(assembly, "FirstOr"), Namespace);
        var firstOrNone = DotNetEmitter.BuildMemberSignature(Member(assembly, "FirstOrNone"), Namespace);

        // Assert
        Assert.Equal("extension<T>(IEnumerable<T> source)\n{\n    public IEnumerable<TResult> Project<TResult>(Func<T, TResult> selector)\n}", project);
        Assert.Equal("extension<T>(IEnumerable<T> source)\n{\n    public T FirstOr<TOther>(TOther fallback) where TOther : T\n}", firstOr);
        Assert.Equal("extension<TItem>(IEnumerable<TItem> items)\n{\n    public TItem? FirstOrNone()\n}", firstOrNone);
    }

    /// <summary>
    ///     Validates that, after the analysis, every documented extension member and every block keeps the
    ///     documentation ID the compiler wrote, so their documentation is found.
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_For_AfterRebinding_DocumentationIdsMatchCompiler()
    {
        // Arrange
        using var assembly = LoadFixture();
        var compilerIds = XDocument.Load(FixturePaths.GetFixtureXmlDoc()).Descendants("member")
            .Select(m => (string)m.Attribute("name")!)
            .ToHashSet(StringComparer.Ordinal);
        var blocks = Blocks(assembly);

        // Act
        var memberIds = blocks.SelectMany(b => b.Members).Where(m => m.Name != "Undocumented").Select(DotNetEmitter.BuildMemberId).ToList();
        var blockIds = blocks.Select(b => DotNetEmitter.BuildTypeId(b.MarkerType)).ToList();

        // Assert
        Assert.Equal(23, memberIds.Count);
        Assert.All(memberIds, id => Assert.Contains(id, compilerIds));
        Assert.All(blockIds, id => Assert.Contains(id, compilerIds));
        Assert.Contains($"M:{ShapesName}.<G>$E09FCB5EB13C1AE2FC524F6744DE5322`1.Project``1(System.Func{{`0,``0}})", memberIds);
    }

    /// <summary>
    ///     Validates that the implementation ID of an extension conversion operator carries the
    ///     <c>~{ReturnType}</c> suffix, rewritten like the parameters, so it equals the ID the compiler writes
    ///     for the implementation method (synthesized model: the compiler rejects conversions in extension
    ///     blocks today).
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_BuildImplementationId_ConversionOperators_AppendsRewrittenReturnType()
    {
        // Arrange: synthesized implicit (non-generic block) and explicit (generic block) conversions
        using var assembly = LoadFixture();
        var conversions = AddConversionOperators(assembly);
        var blocks = Blocks(assembly);
        string ImplementationId(MethodDefinition skeleton) =>
            DotNetExtensionBlocks.BuildImplementationId(blocks.Single(b => b.Members.Contains(skeleton)), skeleton);

        // Act
        var ids = conversions.Select(c => ImplementationId(c.Skeleton)).ToList();

        // Assert
        Assert.Equal(
            [
                $"M:{ShapesName}.op_Implicit(ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionReceiver)~System.String",
                $"M:{ShapesName}.op_Explicit``1(System.Collections.Generic.IEnumerable{{``0}})~``0",
            ],
            ids);
        Assert.Equal(conversions.Select(c => DotNetEmitter.BuildMemberId(c.Implementation)), ids);
    }

    /// <summary>
    ///     Validates that the implementation methods of extension conversion operators are matched to their
    ///     skeletons and hidden from the static class's own members (synthesized model).
    /// </summary>
    [Fact]
    public void DotNetExtensionBlocks_For_ExtensionConversionOperators_MatchesAndHidesImplementations()
    {
        // Arrange
        using var assembly = LoadFixture();
        var conversions = AddConversionOperators(assembly);

        // Act
        var blocks = DotNetExtensionBlocks.For(assembly.MainModule);
        var candidates = DotNetEmitter.GetCandidateMembers(Shapes(assembly)).ToList();

        // Assert
        Assert.All(conversions, c =>
        {
            Assert.True(blocks.IsImplementation(c.Implementation));
            Assert.Equal([c.Implementation], blocks.GetImplementations(c.Skeleton));
            Assert.DoesNotContain(c.Implementation, candidates);
        });
    }

    /// <summary>Validates that analyzing a module twice returns the same analysis and leaves the signatures unchanged.</summary>
    [Fact]
    public void DotNetExtensionBlocks_For_CalledTwice_ReturnsSameAnalysis()
    {
        // Arrange
        using var assembly = LoadFixture();
        var first = DotNetExtensionBlocks.For(assembly.MainModule);
        var signature = DotNetEmitter.BuildMemberSignature(Member(assembly, "Project"), Namespace);

        // Act
        var second = DotNetExtensionBlocks.For(assembly.MainModule);

        // Assert
        Assert.Same(first, second);
        Assert.Equal(signature, DotNetEmitter.BuildMemberSignature(Member(assembly, "Project"), Namespace));
    }

    /// <summary>Validates that a type that cannot declare extension blocks has no analysis and no blocks.</summary>
    [Fact]
    public void DotNetExtensionBlocks_ForContainer_NonStaticClass_ReturnsNull()
    {
        // Arrange
        using var assembly = LoadFixture();
        var receiver = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionReceiver");

        // Act
        var analysis = DotNetExtensionBlocks.ForContainer(receiver);

        // Assert
        Assert.Null(analysis);
        Assert.Empty(DotNetEmitter.GetExtensionCandidateMembers(receiver));
    }

    /// <summary>Validates that documentation-ID segments of grouping and marker types are recognized and real type names are not.</summary>
    [Fact]
    public void DotNetExtensionBlocks_IsExtensionArtifactSegment_GroupingMarkerAndTypeNames_OnlyArtifactsTrue()
    {
        // Arrange / Act / Assert
        Assert.True(DotNetExtensionBlocks.IsExtensionArtifactSegment("<G>$4AA5DD2C77F2F1A85B731351B13F83E7"));
        Assert.True(DotNetExtensionBlocks.IsExtensionArtifactSegment("<G>$E09FCB5EB13C1AE2FC524F6744DE5322`1"));
        Assert.True(DotNetExtensionBlocks.IsExtensionArtifactSegment("<M>$D9D264914B58FFCB6B209E377B0B4869"));
        Assert.False(DotNetExtensionBlocks.IsExtensionArtifactSegment("ExtensionBlockShapes"));
        Assert.False(DotNetExtensionBlocks.IsExtensionArtifactSegment("Outer`1"));
    }

    // =========================================================================
    // Names and signatures (DotNetEmitter)
    // =========================================================================

    /// <summary>Validates that the implementation methods are not candidate members of the static class, while classic extension methods are.</summary>
    [Fact]
    public void DotNetEmitter_GetCandidateMembers_StaticClassWithBlocks_ExcludesImplementationMethods()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var names = DotNetEmitter.GetCandidateMembers(Shapes(assembly)).Select(m => m.Name).Order(StringComparer.Ordinal).ToList();

        // Assert
        Assert.Equal(["Classic", "Describe"], names);
    }

    /// <summary>Validates that the grouping and marker types are treated as compiler-generated.</summary>
    [Fact]
    public void DotNetEmitter_IsCompilerGenerated_GroupingAndMarkerTypes_True()
    {
        // Arrange
        using var assembly = LoadFixture();
        var block = Blocks(assembly)[0];

        // Act / Assert
        Assert.True(DotNetExtensionBlocks.IsExtensionArtifact(block.GroupingType));
        Assert.True(DotNetExtensionBlocks.IsExtensionArtifact(block.MarkerType));
        Assert.False(DotNetExtensionBlocks.IsExtensionArtifact(Shapes(assembly)));
        Assert.True(DotNetEmitter.IsCompilerGenerated(block.GroupingType));
        Assert.True(DotNetEmitter.IsCompilerGenerated(block.MarkerType));
    }

    /// <summary>Validates that an extension property's signature is wrapped in its block, as declared in source.</summary>
    [Fact]
    public void DotNetEmitter_BuildMemberSignature_ExtensionProperty_WrapsInExtensionScope()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var stored = DotNetEmitter.BuildMemberSignature(Member(assembly, "Stored"), Namespace);
        var empty = DotNetEmitter.BuildMemberSignature(Member(assembly, "Empty"), Namespace);

        // Assert
        Assert.Equal("extension(ExtensionReceiver receiver)\n{\n    public int Stored { get; set; }\n}", stored);
        Assert.Equal("extension(ExtensionReceiver receiver)\n{\n    public static ExtensionReceiver Empty { get; }\n}", empty);
    }

    /// <summary>Validates that extension operators (static and compound) are written as declared inside their block.</summary>
    [Fact]
    public void DotNetEmitter_BuildMemberSignature_ExtensionOperators_WrapsOperatorDeclarations()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var addition = DotNetEmitter.BuildMemberSignature(Member(assembly, "op_Addition"), Namespace);
        var compound = DotNetEmitter.BuildMemberSignature(Member(assembly, "op_AdditionAssignment"), Namespace);

        // Assert
        Assert.Equal(
            "extension(ExtensionReceiver receiver)\n{\n    public static ExtensionReceiver operator +(ExtensionReceiver left, ExtensionReceiver right)\n}",
            addition);
        Assert.Equal("extension(ExtensionReceiver receiver)\n{\n    public void operator +=(int amount)\n}", compound);
    }

    /// <summary>Validates that a constrained generic block shows its <c>where</c> clause in member signatures.</summary>
    [Fact]
    public void DotNetEmitter_BuildMemberSignature_ConstrainedGenericBlock_ShowsWhereClause()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(Member(assembly, "LastOrNull"), Namespace);

        // Assert
        Assert.Equal("extension<T>(List<T> list) where T : class\n{\n    public T? LastOrNull()\n}", signature);
    }

    /// <summary>Validates that <c>ref</c> and nullable receivers keep their keyword and annotation.</summary>
    [Fact]
    public void DotNetEmitter_BuildMemberSignature_RefAndNullableReceivers_KeepKeywordAndAnnotation()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var increment = DotNetEmitter.BuildMemberSignature(Member(assembly, "Increment"), Namespace);
        var isBlank = DotNetEmitter.BuildMemberSignature(Member(assembly, "IsBlank"), Namespace);

        // Assert
        Assert.Equal("extension(ref int number)\n{\n    public void Increment()\n}", increment);
        Assert.Equal("extension(string? text)\n{\n    public bool IsBlank { get; }\n}", isBlank);
    }

    /// <summary>Validates that extension members are named with their receiver, as the compiler names them.</summary>
    [Fact]
    public void DotNetEmitter_GetMemberDisplayName_ExtensionMembers_PrefixesReceiver()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var names = new[] { "Doubled", "Project", "Increment", "IsBlank", "op_Addition", "CreateDefault" }
            .Select(n => DotNetEmitter.GetMemberDisplayName(Member(assembly, n)))
            .ToList();

        // Assert
        Assert.Equal(
            [
                "extension(ExtensionReceiver).Doubled",
                "extension<T>(IEnumerable<T>).Project<TResult>(Func<T, TResult>)",
                "extension(ref int).Increment()",
                "extension(string?).IsBlank",
                "extension(ExtensionReceiver).operator +(ExtensionReceiver, ExtensionReceiver)",
                "extension(ExtensionReceiver).CreateDefault()",
            ],
            names);
    }

    /// <summary>Validates that the row labels of static extension members (not operators) are marked <c>static</c> and carry no receiver.</summary>
    [Fact]
    public void DotNetEmitter_GetMemberRowName_ExtensionMembers_MarksStaticMembersOnly()
    {
        // Arrange
        using var assembly = LoadFixture();

        // Act
        var rows = new[] { "Create", "Empty", "Add", "Doubled", "op_Addition", "Hidden" }
            .Select(n => DotNetEmitter.GetMemberRowName(Member(assembly, n)))
            .ToList();

        // Assert
        Assert.Equal(
            ["static Create(int value)", "static Empty", "Add(int amount)", "Doubled", "operator +(ExtensionReceiver left, ExtensionReceiver right)", "internal Hidden()"],
            rows);
    }

    /// <summary>
    ///     Validates that an extension member is never marked <c>new</c>, although the compiler's grouping
    ///     type derives from <c>object</c> and a member named like an <c>object</c> member would otherwise
    ///     seem to hide it.
    /// </summary>
    [Fact]
    public void DotNetEmitter_HidesBaseMember_GroupingTypeMemberNamedLikeObjectMember_ReturnsFalse()
    {
        // Arrange
        using var assembly = LoadFixture();
        var grouping = Blocks(assembly)[0].GroupingType;

        // Act
        var hides = DotNetEmitter.HidesBaseMember(grouping, null, "ToString", []);

        // Assert
        Assert.False(hides);
    }

    /// <summary>Validates that classic extension methods keep their names, rows, and signatures.</summary>
    [Fact]
    public void DotNetEmitter_ClassicExtensionMethod_NamesAndSignatureUnchanged()
    {
        // Arrange
        using var assembly = LoadFixture();
        var classic = Shapes(assembly).Methods.Single(m => m.Name == "Classic");

        // Act
        var display = DotNetEmitter.GetMemberDisplayName(classic);
        var row = DotNetEmitter.GetMemberRowName(classic);
        var signature = DotNetEmitter.BuildMemberSignature(classic, Namespace);

        // Assert
        Assert.Equal("Classic(ExtensionReceiver)", display);
        Assert.Equal("Classic(this ExtensionReceiver receiver)", row);
        Assert.Equal("public static int Classic(this ExtensionReceiver receiver)", signature);
    }

    // =========================================================================
    // Gradual-disclosure output
    // =========================================================================

    /// <summary>
    ///     Validates that the type page of two extension blocks with identical declarations, which the
    ///     compiler merges with their doc comments, shows one sub-section with every block's summary and
    ///     remarks as separate paragraphs in declaration order, and every block's members.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_MergedExtensionBlocks_ShowEveryBlockSummaryAndRemarks()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        var page = Page(factory, "ApiMark.DotNet.Fixtures/RepeatedDocs/RepeatedExtensionBlocks");
        Assert.Contains(
            """
            ### extension(string text)

            ```csharp
            extension(string text)
            ```

            The first block's summary.

            The second block's summary.

            The first block's remarks.

            The second block's remarks.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | text | string | The extended string. |
            """.ReplaceLineEndings("\n"),
            page,
            StringComparison.Ordinal);
        Assert.Contains("[CharacterCount](RepeatedExtensionBlocks/CharacterCount.md)", page, StringComparison.Ordinal);
        Assert.Contains("[HasNoCharacters](RepeatedExtensionBlocks/HasNoCharacters.md)", page, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates the exact type page of a static class with extension blocks: classic methods in the
    ///     Methods table, then one Extension Members sub-section per block with its declaration, docs, type
    ///     parameters, receiver, members (including a mixed overload group's anchor), and operators, and no
    ///     Operators section or implementation method.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExtensionBlocks_TypePageListsBlocksUnderExtensionMembers()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # ExtensionBlockShapes

            [API Reference](../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../ExtensionBlocks.md)

            ```csharp
            public static class ExtensionBlockShapes
            ```

            Extension members declared in C# 14 extension blocks, next to classic extension methods, covering
            every block shape: properties, methods, static members, operators, generic and constrained blocks,
            nullable, unnamed, and `ref` receivers, two blocks that share a receiver type, and same-named
            members in blocks with different receivers.

            ## Methods

            | Member | Returns | Description |
            | --- | --- | --- |
            | [Classic(this ExtensionReceiver receiver)](ExtensionBlockShapes/Classic.md) | int | Returns the receiver's value; a classic extension method. |
            | [Describe(this ExtensionReceiver receiver, string prefix)](ExtensionBlockShapes/Describe.md#describeextensionreceiver-string) | string | Describes the receiver with a prefix; a classic extension method named like a block member. |

            ## Extension Members

            ### extension(ExtensionReceiver other)

            ```csharp
            extension(ExtensionReceiver other)
            ```

            More members for an [`ExtensionReceiver`](ExtensionReceiver.md).

            | Receiver | Type | Description |
            | --- | --- | --- |
            | other | [ExtensionReceiver](ExtensionReceiver.md) | The extended receiver. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [Reset()](ExtensionBlockShapes/Reset.md) | void | Resets the receiver's value to zero. |
            | [Undocumented()](ExtensionBlockShapes/Undocumented.md) | int | *No description provided.* |

            ### extension(ExtensionReceiver receiver)

            ```csharp
            extension(ExtensionReceiver receiver)
            ```

            Members for an [`ExtensionReceiver`](ExtensionReceiver.md).

            | Receiver | Type | Description |
            | --- | --- | --- |
            | receiver | [ExtensionReceiver](ExtensionReceiver.md) | The extended receiver. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [Add(int amount)](ExtensionBlockShapes/Add.md) | int | Adds an amount to the receiver's value. |
            | [static Create(int value)](ExtensionBlockShapes/Create.md) | [ExtensionReceiver](ExtensionReceiver.md) | Creates a receiver with a value. |
            | [Describe()](ExtensionBlockShapes/Describe.md#extensionextensionreceiverdescribe) | string | Describes the receiver; see [`ExtensionBlockShapes.extension(ExtensionReceiver).Doubled`](ExtensionBlockShapes/Doubled.md). |
            | [Doubled](ExtensionBlockShapes/Doubled.md) | int | Gets twice the receiver's value. |
            | [static Empty](ExtensionBlockShapes/Empty.md) | [ExtensionReceiver](ExtensionReceiver.md) | Gets an empty receiver. |
            | [Stored](ExtensionBlockShapes/Stored.md) | int | Gets or sets the receiver's value through an extension property. |
            | [operator +(ExtensionReceiver left, ExtensionReceiver right)](ExtensionBlockShapes/operators.md#operator-plus-extensionreceiver-extensionreceiver) | [ExtensionReceiver](ExtensionReceiver.md) | Adds two receivers. |
            | [operator +=(int amount)](ExtensionBlockShapes/operators.md#operator-plus-assign-int) | void | Adds an amount to the receiver in place. |

            ### extension(ExtensionReceiver)

            ```csharp
            extension(ExtensionReceiver)
            ```

            Static members for [`ExtensionReceiver`](ExtensionReceiver.md).

            | Member | Type | Description |
            | --- | --- | --- |
            | [static CreateDefault()](ExtensionBlockShapes/CreateDefault.md) | [ExtensionReceiver](ExtensionReceiver.md) | Creates a receiver with the default value. |

            ### extension(ref int number)

            ```csharp
            extension(ref int number)
            ```

            Members for an integer variable.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | number | ref int | The extended variable. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [Increment()](ExtensionBlockShapes/Increment.md) | void | Increments the variable. |
            | [Size](ExtensionBlockShapes/Size.md#extensionref-intsize-property) | int | Gets the variable's value, as a size named like the text's size. |
            | [Twice()](ExtensionBlockShapes/Twice.md#extensionref-inttwice) | int | Doubles the variable's value. |

            ### extension(string? text)

            ```csharp
            extension(string? text)
            ```

            Members for a string that may be `null`.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | text | string? | The extended text. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [IsBlank](ExtensionBlockShapes/IsBlank.md) | bool | Gets whether the text is `null` or empty. |
            | [Size](ExtensionBlockShapes/Size.md#extensionstringsize-property) | int | Gets the length of the text, or zero when it is `null`. |
            | [Twice()](ExtensionBlockShapes/Twice.md#extensionstringtwice) | string | Repeats the text twice. |

            ### extension\<T\>(IEnumerable\<T\> source)

            ```csharp
            extension<T>(IEnumerable<T> source)
            ```

            Members for any sequence.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | source | IEnumerable\<T\> | The extended sequence. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [FirstOr\<TOther\>(TOther fallback)](ExtensionBlockShapes/FirstOr.md) | T | Returns the first element, or a fallback of a derived type. |
            | [IsEmpty](ExtensionBlockShapes/IsEmpty.md) | bool | Gets whether the sequence has no elements. |
            | [static Nothing](ExtensionBlockShapes/Nothing.md) | IEnumerable\<T\> | Gets an empty sequence. |
            | [Project\<TResult\>(Func\<T, TResult\> selector)](ExtensionBlockShapes/Project.md) | IEnumerable\<TResult\> | Projects every element of the sequence. |

            ### extension\<T\>(List\<T\> list)

            ```csharp
            extension<T>(List<T> list) where T : class
            ```

            Members for lists of reference types.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | list | List\<T\> | The extended list. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [LastOrNull()](ExtensionBlockShapes/LastOrNull.md) | T? | Returns the last element, or `null` when the list is empty. |

            ### extension\<TItem\>(IEnumerable\<TItem\> items)

            ```csharp
            extension<TItem>(IEnumerable<TItem> items)
            ```

            Members for any sequence, with another type-parameter name.

            | Type Parameter | Description |
            | --- | --- |
            | TItem | The item type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | items | IEnumerable\<TItem\> | The extended items. |

            | Member | Type | Description |
            | --- | --- | --- |
            | [FirstOrNone()](ExtensionBlockShapes/FirstOrNone.md) | TItem? | Returns the first item, or the default value. |
            """,
            Page(factory, ShapesKey));
    }

    /// <summary>
    ///     Validates the exact page of an instance extension property: receiver-prefixed heading, signature
    ///     scoped to the block, summary, and the Receiver table with the block's parameter description.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExtensionProperty_MemberPageShowsScopedSignatureAndReceiver()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # extension(ExtensionReceiver).Doubled

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ```csharp
            extension(ExtensionReceiver receiver)
            {
                public int Doubled { get; }
            }
            ```

            Gets twice the receiver's value.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | receiver | [ExtensionReceiver](../ExtensionReceiver.md) | The extended receiver. |
            """,
            Page(factory, $"{ShapesKey}/Doubled"));
    }

    /// <summary>
    ///     Validates the exact page of a generic method of a generic block: the block's type parameter
    ///     before the method's own, the receiver, and the method's own parameters.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_GenericBlockMethod_MemberPageShowsBlockAndMethodTypeParameters()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # extension\<T\>(IEnumerable\<T\>).Project\<TResult\>(Func\<T, TResult\>)

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ```csharp
            extension<T>(IEnumerable<T> source)
            {
                public IEnumerable<TResult> Project<TResult>(Func<T, TResult> selector)
            }
            ```

            Projects every element of the sequence.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |
            | TResult | The result type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | source | IEnumerable\<T\> | The extended sequence. |

            | Parameter | Type | Description |
            | --- | --- | --- |
            | selector | Func\<T, TResult\> | The projection. |

            **Returns:** The projected sequence.
            """,
            Page(factory, $"{ShapesKey}/Project"));
    }

    /// <summary>Validates that a static extension method's page has no Receiver table and a static property of a generic block shows the block's type parameter.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_StaticExtensionMembers_NoReceiverTable()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # extension(ExtensionReceiver).Create(int)

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ```csharp
            extension(ExtensionReceiver receiver)
            {
                public static ExtensionReceiver Create(int value)
            }
            ```

            Creates a receiver with a value.

            | Parameter | Type | Description |
            | --- | --- | --- |
            | value | int | The initial value. |

            **Returns:** The new receiver.
            """,
            Page(factory, $"{ShapesKey}/Create"));
        Assert.Equal(
            """
            # extension\<T\>(IEnumerable\<T\>).Nothing

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ```csharp
            extension<T>(IEnumerable<T> source)
            {
                public static IEnumerable<T> Nothing { get; }
            }
            ```

            Gets an empty sequence.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |
            """,
            Page(factory, $"{ShapesKey}/Nothing"));
    }

    /// <summary>
    ///     Validates the exact operators page of the static class: the extension operators under
    ///     receiver-prefixed headings, each after the explicit anchor the type page links to.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExtensionOperators_DocumentedOnOperatorsPageWithAnchors()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # Operators

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            <a id="operator-plus-extensionreceiver-extensionreceiver"></a>

            ## extension(ExtensionReceiver).operator +(ExtensionReceiver, ExtensionReceiver)

            ```csharp
            extension(ExtensionReceiver receiver)
            {
                public static ExtensionReceiver operator +(ExtensionReceiver left, ExtensionReceiver right)
            }
            ```

            Adds two receivers.

            | Parameter | Type | Description |
            | --- | --- | --- |
            | left | [ExtensionReceiver](../ExtensionReceiver.md) | The first receiver. |
            | right | [ExtensionReceiver](../ExtensionReceiver.md) | The second receiver. |

            **Returns:** A receiver holding the sum of both values.

            <a id="operator-plus-assign-int"></a>

            ## extension(ExtensionReceiver).operator +=(int)

            ```csharp
            extension(ExtensionReceiver receiver)
            {
                public void operator +=(int amount)
            }
            ```

            Adds an amount to the receiver in place.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | receiver | [ExtensionReceiver](../ExtensionReceiver.md) | The extended receiver. |

            | Parameter | Type | Description |
            | --- | --- | --- |
            | amount | int | The amount to add. |
            """,
            Page(factory, $"{ShapesKey}/operators"));
    }

    /// <summary>
    ///     Validates the exact shared page of an extension method named like a classic extension method: one
    ///     section per overload, the classic one unchanged.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_MixedOverloadGroup_SharedPageWithOneSectionPerOverload()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # Describe

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ## extension(ExtensionReceiver).Describe()

            ```csharp
            extension(ExtensionReceiver receiver)
            {
                public string Describe()
            }
            ```

            Describes the receiver; see [`ExtensionBlockShapes.extension(ExtensionReceiver).Doubled`](Doubled.md).

            | Receiver | Type | Description |
            | --- | --- | --- |
            | receiver | [ExtensionReceiver](../ExtensionReceiver.md) | The extended receiver. |

            **Returns:** A description of the receiver.

            ## Describe(ExtensionReceiver, string)

            ```csharp
            public static string Describe(this ExtensionReceiver receiver, string prefix)
            ```

            Describes the receiver with a prefix; a classic extension method named like a block member.

            | Parameter | Type | Description |
            | --- | --- | --- |
            | receiver | [ExtensionReceiver](../ExtensionReceiver.md) | The receiver. |
            | prefix | string | The text placed before the description. |

            **Returns:** The prefixed description.
            """,
            Page(factory, $"{ShapesKey}/Describe"));
    }

    /// <summary>
    ///     Validates the exact shared page of extension properties with the same name in blocks with
    ///     different receivers: one page for the name, with one section per block's property, each scoped
    ///     to its block and labeled with its kind.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SameNamedExtensionProperties_SharedPageWithOneSectionPerBlock()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # Size

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ## extension(ref int).Size (Property)

            ```csharp
            extension(ref int number)
            {
                public int Size { get; }
            }
            ```

            Gets the variable's value, as a size named like the text's size.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | number | ref int | The extended variable. |

            ## extension(string?).Size (Property)

            ```csharp
            extension(string? text)
            {
                public int Size { get; }
            }
            ```

            Gets the length of the text, or zero when it is `null`.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | text | string? | The extended text. |
            """,
            Page(factory, $"{ShapesKey}/Size"));
    }

    /// <summary>
    ///     Validates the exact shared page of extension methods with the same name in blocks with different
    ///     receivers: one section per block's method, and each block's row links to its own section's anchor.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_SameNamedExtensionMethods_SharedPageWithAnchorPerBlock()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # Twice

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ## extension(ref int).Twice()

            ```csharp
            extension(ref int number)
            {
                public int Twice()
            }
            ```

            Doubles the variable's value.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | number | ref int | The extended variable. |

            **Returns:** Twice the variable's value.

            ## extension(string?).Twice()

            ```csharp
            extension(string? text)
            {
                public string Twice()
            }
            ```

            Repeats the text twice.

            | Receiver | Type | Description |
            | --- | --- | --- |
            | text | string? | The extended text. |

            **Returns:** The text followed by itself.
            """,
            Page(factory, $"{ShapesKey}/Twice"));
        var typePage = Page(factory, ShapesKey);
        Assert.Contains("| [Twice()](ExtensionBlockShapes/Twice.md#extensionref-inttwice) | int | Doubles the variable's value. |", typePage, StringComparison.Ordinal);
        Assert.Contains("| [Twice()](ExtensionBlockShapes/Twice.md#extensionstringtwice) | string | Repeats the text twice. |", typePage, StringComparison.Ordinal);
    }

    /// <summary>Validates that a classic extension method keeps exactly the page it had before extension blocks were supported.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ClassicExtensionMethod_PageUnchanged()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        Assert.Equal(
            """
            # Classic(ExtensionReceiver)

            [API Reference](../../../api.md) › [ApiMark.DotNet.Fixtures.ExtensionBlocks](../../ExtensionBlocks.md) › [ExtensionBlockShapes](../ExtensionBlockShapes.md)

            ```csharp
            public static int Classic(this ExtensionReceiver receiver)
            ```

            Returns the receiver's value; a classic extension method.

            | Parameter | Type | Description |
            | --- | --- | --- |
            | receiver | [ExtensionReceiver](../ExtensionReceiver.md) | The receiver. |

            **Returns:** The receiver's value.
            """,
            Page(factory, $"{ShapesKey}/Classic"));
    }

    /// <summary>
    ///     Validates that no page is written for an implementation method, an accessor, or a
    ///     compiler-generated grouping or marker type.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExtensionBlocks_NoPagesForCompilerArtifacts()
    {
        // Arrange / Act
        var factory = EmitGradual(ApiVisibility.All);

        // Assert
        var pages = factory.Writers.Keys.Where(k => k.StartsWith(ShapesKey + "/", StringComparison.Ordinal)).ToList();
        Assert.Equal(22, pages.Count);
        Assert.DoesNotContain(pages, p => p.Contains("get_", StringComparison.Ordinal) || p.Contains("set_", StringComparison.Ordinal) || p.Contains("op_", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("$", StringComparison.Ordinal));
        Assert.Contains($"{ShapesKey}/Hidden", pages);
    }

    /// <summary>Validates that an internal extension member is documented only at a visibility tier that includes it.</summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_InternalExtensionMember_ListedOnlyAtAllTier()
    {
        // Arrange / Act
        var publicFactory = EmitGradual();
        var allFactory = EmitGradual(ApiVisibility.All);

        // Assert
        Assert.False(publicFactory.Writers.ContainsKey($"{ShapesKey}/Hidden"));
        Assert.DoesNotContain("Hidden", Page(publicFactory, ShapesKey), StringComparison.Ordinal);
        Assert.Contains(
            "| [internal Hidden()](ExtensionBlockShapes/Hidden.md) | int | An internal extension method, documented only at the All visibility tier. |",
            Page(allFactory, ShapesKey),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that crefs to extension members, written in extension syntax (the member's ID) or in
    ///     static-call syntax (the implementation's ID), link to the member's page and are labeled after the
    ///     static class.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_Emit_ExtensionMemberCrefs_LinkToMemberPages()
    {
        // Arrange / Act
        var factory = EmitGradual();

        // Assert
        var summary = factory.Writers["ApiMark.DotNet.Fixtures/ExtensionBlocks/ExtensionCrefConsumer"].Operations.OfType<ParagraphOperation>().ElementAt(1).Text;
        Assert.Equal(
            """
            Refers to the extension members of [`ExtensionBlockShapes`](ExtensionBlockShapes.md): the method
            [`ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)`](ExtensionBlockShapes/Add.md), the property
            [`ExtensionBlockShapes.extension(ExtensionReceiver).Doubled`](ExtensionBlockShapes/Doubled.md), and the implementation methods
            [`ExtensionBlockShapes.Add(ExtensionReceiver, int)`](ExtensionBlockShapes/Add.md) and
            [`ExtensionBlockShapes.get_Doubled(ExtensionReceiver)`](ExtensionBlockShapes/Doubled.md); and the same-named properties
            [`ExtensionBlockShapes.extension(string?).Size`](ExtensionBlockShapes/Size.md#extensionstringsize-property) and
            [`ExtensionBlockShapes.extension(ref int).Size`](ExtensionBlockShapes/Size.md#extensionref-intsize-property).
            """,
            summary);
    }

    /// <summary>
    ///     Validates that the cref-link index maps each extension member and each of its implementation
    ///     methods to the member's page (or overload section), and holds no grouping-type entry otherwise.
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildMemberPageIndex_ExtensionMembers_IndexesMembersAndImplementations()
    {
        // Arrange
        using var assembly = LoadFixture();
        var shapes = Shapes(assembly);
        var blocks = DotNetExtensionBlocks.For(assembly.MainModule);

        // Act
        var index = DotNetEmitterGradualDisclosure.BuildMemberPageIndex(shapes, "Ns", _ => true);

        // Assert
        var stored = Member(assembly, "Stored");
        Assert.Equal("Ns/ExtensionBlockShapes/Stored", index[DotNetEmitter.BuildMemberId(stored)]);
        Assert.All(blocks.GetImplementations(stored), m => Assert.Equal("Ns/ExtensionBlockShapes/Stored", index[DotNetEmitter.BuildMemberId(m)]));
        var describe = Member(assembly, "Describe");
        Assert.Equal("Ns/ExtensionBlockShapes/Describe#extensionextensionreceiverdescribe", index[DotNetEmitter.BuildMemberId(describe)]);
        Assert.Equal("Ns/ExtensionBlockShapes/Describe#extensionextensionreceiverdescribe", index[DotNetEmitter.BuildMemberId(blocks.GetImplementations(describe).Single())]);
        Assert.Equal("Ns/ExtensionBlockShapes/operators#operator-plus-assign-int", index[DotNetEmitter.BuildMemberId(Member(assembly, "op_AdditionAssignment"))]);
        var sizes = Blocks(assembly).SelectMany(b => b.Members).Where(m => m.Name == "Size").ToList();
        Assert.Equal(2, sizes.Count);

        // The same-named properties of two blocks share one page, each linked to its own section
        var expectedSizes = new[] { "Ns/ExtensionBlockShapes/Size#extensionref-intsize-property", "Ns/ExtensionBlockShapes/Size#extensionstringsize-property" };
        Assert.Equal(expectedSizes, sizes.Select(size => index[DotNetEmitter.BuildMemberId(size)]).Order(StringComparer.Ordinal));
        Assert.All(
            sizes,
            size => Assert.All(blocks.GetImplementations(size), m => Assert.Equal(index[DotNetEmitter.BuildMemberId(size)], index[DotNetEmitter.BuildMemberId(m)])));
        Assert.Equal(24 + 25 + 2, index.Count);
    }

    /// <summary>
    ///     Validates that the cref-link index maps the implementation method of an extension conversion
    ///     operator (a static-call cref) to the operator's section, as for the other extension members
    ///     (synthesized model).
    /// </summary>
    [Fact]
    public void DotNetEmitterGradualDisclosure_BuildMemberPageIndex_ExtensionConversionOperators_IndexesImplementations()
    {
        // Arrange
        using var assembly = LoadFixture();
        var conversions = AddConversionOperators(assembly);

        // Act
        var index = DotNetEmitterGradualDisclosure.BuildMemberPageIndex(Shapes(assembly), "Ns", _ => true);

        // Assert
        Assert.All(conversions, c =>
        {
            var target = index[DotNetEmitter.BuildMemberId(c.Skeleton)];
            Assert.StartsWith("Ns/ExtensionBlockShapes/", target, StringComparison.Ordinal);
            Assert.Equal(target, index[DotNetEmitter.BuildMemberId(c.Implementation)]);
        });
    }

    // =========================================================================
    // Single-file output
    // =========================================================================

    /// <summary>
    ///     Validates that the single-file section of two extension blocks with identical declarations,
    ///     which the compiler merges with their doc comments, shows every block's summary and remarks as
    ///     separate paragraphs in declaration order.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_MergedExtensionBlocks_ShowEveryBlockSummaryAndRemarks()
    {
        // Arrange
        var operations = EmitSingle();
        var start = operations.FindIndex(o => o is HeadingOperation { Text: "extension(string text)" });
        var end = operations.FindIndex(start + 1, o => o is TableOperation);

        // Act
        var section = Render(operations.Skip(start).Take(end - start));

        // Assert
        Assert.Contains(
            """
            The first block's summary.

            The second block's summary.

            The first block's remarks.

            The second block's remarks.
            """.ReplaceLineEndings("\n"),
            section,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates the exact single-file section of a generic extension block: the block heading at the
    ///     member level, its declaration, docs, type parameter and receiver tables, the member bullet list,
    ///     and one section per member with the scoped signature and the block's type parameter.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_GenericExtensionBlock_WritesBlockAndMemberSections()
    {
        // Arrange
        var operations = EmitSingle();
        var start = operations.FindIndex(o => o is HeadingOperation { Text: "extension\\<T\\>(IEnumerable\\<T\\> source)" });
        var end = operations.FindIndex(start + 1, o => o is HeadingOperation { Level: 4 } h && h.Text.StartsWith("extension\\<T\\>(List", StringComparison.Ordinal));

        // Act
        var section = Render(operations.Skip(start).Take(end - start));

        // Assert
        Assert.Equal(
            """
            #### extension\<T\>(IEnumerable\<T\> source)

            ```csharp
            extension<T>(IEnumerable<T> source)
            ```

            Members for any sequence.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | source | IEnumerable\<T\> | The extended sequence. |

            - **FirstOr\<TOther\>(TOther fallback)**: Returns the first element, or a fallback of a derived type.
            - **IsEmpty**: Gets whether the sequence has no elements.
            - **static Nothing**: Gets an empty sequence.
            - **Project\<TResult\>(Func\<T, TResult\> selector)**: Projects every element of the sequence.

            #### extension\<T\>(IEnumerable\<T\>).FirstOr\<TOther\>(TOther)

            ```csharp
            extension<T>(IEnumerable<T> source)
            {
                public T FirstOr<TOther>(TOther fallback) where TOther : T
            }
            ```

            Returns the first element, or a fallback of a derived type.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |
            | TOther | The fallback type, derived from the element type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | source | IEnumerable\<T\> | The extended sequence. |

            | Parameter | Type | Description |
            | --- | --- | --- |
            | fallback | TOther | The value used when the sequence is empty. |

            **Returns:** The first element or `fallback`.

            #### extension\<T\>(IEnumerable\<T\>).IsEmpty

            ```csharp
            extension<T>(IEnumerable<T> source)
            {
                public bool IsEmpty { get; }
            }
            ```

            Gets whether the sequence has no elements.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | source | IEnumerable\<T\> | The extended sequence. |

            #### extension\<T\>(IEnumerable\<T\>).Nothing

            ```csharp
            extension<T>(IEnumerable<T> source)
            {
                public static IEnumerable<T> Nothing { get; }
            }
            ```

            Gets an empty sequence.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |

            #### extension\<T\>(IEnumerable\<T\>).Project\<TResult\>(Func\<T, TResult\>)

            ```csharp
            extension<T>(IEnumerable<T> source)
            {
                public IEnumerable<TResult> Project<TResult>(Func<T, TResult> selector)
            }
            ```

            Projects every element of the sequence.

            | Type Parameter | Description |
            | --- | --- |
            | T | The element type. |
            | TResult | The result type. |

            | Receiver | Type | Description |
            | --- | --- | --- |
            | source | IEnumerable\<T\> | The extended sequence. |

            | Parameter | Type | Description |
            | --- | --- | --- |
            | selector | Func\<T, TResult\> | The projection. |

            **Returns:** The projected sequence.
            """,
            section);
    }

    /// <summary>
    ///     Validates the headings of the static class's single-file section: classic methods first, then each
    ///     block and its members at the member level, and no implementation method or compiler artifact.
    /// </summary>
    [Fact]
    public void DotNetEmitterSingleFile_Emit_ExtensionBlocks_HeadingsFollowTypeMembers()
    {
        // Arrange
        var operations = EmitSingle();
        var start = operations.FindIndex(o => o is HeadingOperation { Level: 3, Text: "ExtensionBlockShapes" });
        var end = operations.FindIndex(start + 1, o => o is HeadingOperation { Level: <= 3 });

        // Act
        var headings = operations.Skip(start + 1).Take(end - start - 1).OfType<HeadingOperation>().Select(h => $"{h.Level} {h.Text}").ToList();

        // Assert
        Assert.Equal(
            [
                "4 Classic(ExtensionReceiver)",
                "4 Describe(ExtensionReceiver, string)",
                "4 extension(ExtensionReceiver other)",
                "4 extension(ExtensionReceiver).Reset()",
                "4 extension(ExtensionReceiver).Undocumented()",
                "4 extension(ExtensionReceiver receiver)",
                "4 extension(ExtensionReceiver).Add(int)",
                "4 extension(ExtensionReceiver).Create(int)",
                "4 extension(ExtensionReceiver).Describe()",
                "4 extension(ExtensionReceiver).Doubled",
                "4 extension(ExtensionReceiver).Empty",
                "4 extension(ExtensionReceiver).Stored",
                "4 extension(ExtensionReceiver).operator +(ExtensionReceiver, ExtensionReceiver)",
                "4 extension(ExtensionReceiver).operator +=(int)",
                "4 extension(ExtensionReceiver)",
                "4 extension(ExtensionReceiver).CreateDefault()",
                "4 extension(ref int number)",
                "4 extension(ref int).Increment()",
                "4 extension(ref int).Size",
                "4 extension(ref int).Twice()",
                "4 extension(string? text)",
                "4 extension(string?).IsBlank",
                "4 extension(string?).Size",
                "4 extension(string?).Twice()",
                "4 extension\\<T\\>(IEnumerable\\<T\\> source)",
                "4 extension\\<T\\>(IEnumerable\\<T\\>).FirstOr\\<TOther\\>(TOther)",
                "4 extension\\<T\\>(IEnumerable\\<T\\>).IsEmpty",
                "4 extension\\<T\\>(IEnumerable\\<T\\>).Nothing",
                "4 extension\\<T\\>(IEnumerable\\<T\\>).Project\\<TResult\\>(Func\\<T, TResult\\>)",
                "4 extension\\<T\\>(List\\<T\\> list)",
                "4 extension\\<T\\>(List\\<T\\>).LastOrNull()",
                "4 extension\\<TItem\\>(IEnumerable\\<TItem\\> items)",
                "4 extension\\<TItem\\>(IEnumerable\\<TItem\\>).FirstOrNone()",
            ],
            headings);
    }
}
