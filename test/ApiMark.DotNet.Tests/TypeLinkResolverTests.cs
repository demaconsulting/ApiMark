// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections.Generic;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="TypeLinkResolver"/>.</summary>
public class TypeLinkResolverTests : IDisposable
{
    private readonly AssemblyDefinition _assembly;

    /// <summary>Initializes the test fixture by loading the fixture assembly.</summary>
    public TypeLinkResolverTests()
    {
        _assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
    }

    /// <summary>Disposes the loaded assembly after each test.</summary>
    public void Dispose()
    {
        _assembly.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Validates that a type scoped to another assembly's module is external when the documented module is known.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_ForeignModuleType_RendersPlainTextAndTracksExternal()
    {
        // Arrange
        using var foreign = AssemblyDefinition.ReadAssembly(FixturePaths.GetExternalFixtureDll());
        var foreignType = foreign.MainModule.Types.First(t => t.Name == "ExternalChainTop");
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], documentedModule: _assembly.MainModule);
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(foreignType, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("ExternalChainTop", result);
        Assert.Single(externalTypes);
    }

    /// <summary>Validates that a foreign-module type links into the documentation mapped for its assembly.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_ForeignModuleType_MappedAssembly_LinksExternally()
    {
        // Arrange
        using var foreign = AssemblyDefinition.ReadAssembly(FixturePaths.GetExternalFixtureDll());
        var foreignType = foreign.MainModule.Types.First(t => t.Name == "ExternalChainTop");
        var target = new TypeLinkResolver.ExternalLinkTarget("../OtherLib/api", ["ApiMark.DotNet.Fixtures.External"]);
        var resolver = new TypeLinkResolver(
            ["ApiMark.DotNet.Fixtures"],
            externalLinks: new Dictionary<string, TypeLinkResolver.ExternalLinkTarget> { ["ApiMark.DotNet.Fixtures.External"] = target },
            documentedModule: _assembly.MainModule);

        // Act
        var result = resolver.Linkify(foreignType, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());

        // Assert
        Assert.Equal("[ExternalChainTop](../OtherLib/api/ApiMark.DotNet.Fixtures.External/ExternalChainTop.md)", result);
    }

    /// <summary>
    ///     Validates that a cref to a C# 14 extension member (or block) of a mapped assembly, whose ID names
    ///     the compiler's grouping and marker types, links to the static class's page of the other run.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_TryLinkifyExternalCref_ExtensionMember_LinksToStaticClassPage()
    {
        // Arrange
        var target = new TypeLinkResolver.ExternalLinkTarget("../OtherLib/api", ["Other.Lib"]);
        var resolver = new TypeLinkResolver(
            ["ApiMark.DotNet.Fixtures"],
            externalLinks: new Dictionary<string, TypeLinkResolver.ExternalLinkTarget> { ["Other.Lib"] = target });

        // Act
        var member = resolver.TryLinkifyExternalCref("M:Other.Lib.Ext.<G>$4AA5DD2C77F2F1A85B731351B13F83E7.Count(System.Int32)", "`Ext.Count(int)`", "");
        var genericProperty = resolver.TryLinkifyExternalCref("P:Other.Lib.Ext.<G>$E09FCB5EB13C1AE2FC524F6744DE5322`1.Items", "`Ext.Items`", "");
        var block = resolver.TryLinkifyExternalCref("T:Other.Lib.Ext.<G>$4AA5DD2C77F2F1A85B731351B13F83E7.<M>$D9D264914B58FFCB6B209E377B0B4869", "`Ext`", "");

        // Assert
        Assert.Equal("[`Ext.Count(int)`](../OtherLib/api/Other.Lib/Ext.md)", member);
        Assert.Equal("[`Ext.Items`](../OtherLib/api/Other.Lib/Ext.md)", genericProperty);
        Assert.Equal("[`Ext`](../OtherLib/api/Other.Lib/Ext.md)", block);
    }

    /// <summary>Validates that a type of the documented module still links locally when the module is known.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_DocumentedModuleType_StillLinksLocally()
    {
        // Arrange
        var local = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], documentedModule: _assembly.MainModule);

        // Act
        var result = resolver.Linkify(local, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());

        // Assert
        Assert.StartsWith("[SampleClass](", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a type of the documented assembly that the bound page test reports as having no
    ///     page is written as its name, unlinked and not tracked as external, while a documented type
    ///     keeps its link.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_IntraAssemblyTypeWithoutPage_RendersNameUnlinked()
    {
        // Arrange: only ObsoleteClass has no page
        var obsolete = _assembly.MainModule.Types.First(t => t.Name == "ObsoleteClass");
        var sample = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], documentedModule: _assembly.MainModule);
        resolver.SetDocumentedTypeFilter(t => t.Name != "ObsoleteClass");
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var withoutPage = resolver.Linkify(obsolete, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes, isNullableAnnotated: true);
        var withPage = resolver.Linkify(sample, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("ObsoleteClass?", withoutPage);
        Assert.Equal("[SampleClass](SampleClass.md)", withPage);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a constructed generic type whose container has no page names the container
    ///     unlinked, while its type arguments keep their own links.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_GenericContainerWithoutPage_RendersContainerUnlinked()
    {
        // Arrange: ObsoleteTypeConsumer.GetObsoleteGeneric returns ObsoleteGenericClass<SampleClass>
        var consumer = _assembly.MainModule.Types.First(t => t.Name == "ObsoleteTypeConsumer");
        var returnType = consumer.Methods.First(m => m.Name == "GetObsoleteGeneric").ReturnType;
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], documentedModule: _assembly.MainModule);
        resolver.SetDocumentedTypeFilter(t => t.Name != "ObsoleteGenericClass`1");
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(returnType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("ObsoleteGenericClass\\<[SampleClass](SampleClass.md)\\>", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that the page test can be bound only once and must not be null.</summary>
    [Fact]
    public void TypeLinkResolver_SetDocumentedTypeFilter_NullOrSecondCall_Throws()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);

        // Act / Assert: a null test is rejected, the first test is accepted, and a second one is rejected
        Assert.Throws<ArgumentNullException>(() => resolver.SetDocumentedTypeFilter(null!));
        resolver.SetDocumentedTypeFilter(_ => true);
        Assert.Throws<InvalidOperationException>(() => resolver.SetDocumentedTypeFilter(_ => false));
    }

    /// <summary>Validates that a null type reference returns an empty string.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NullTypeRef_ReturnsEmptyString()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(null!, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal(string.Empty, result);
    }

    /// <summary>Validates that <c>System.Int32</c> is resolved to the C# alias "int".</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_Int32_ReturnsCSharpAlias()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeRef = _assembly.MainModule.TypeSystem.Int32;

        // Act
        var result = resolver.Linkify(typeRef, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("int", result);
    }

    /// <summary>Validates that <c>System.String</c> is resolved to the C# alias "string".</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_StringType_ReturnsCSharpAlias()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeRef = _assembly.MainModule.TypeSystem.String;

        // Act
        var result = resolver.Linkify(typeRef, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("string", result);
    }

    /// <summary>Validates that an intra-assembly type generates a Markdown link when generateLinks is true.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_GenerateLinksTrue_IntraAssemblyType_ReturnsMarkdownLink()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeDef = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");

        // Act
        var result = resolver.Linkify(typeDef, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Contains("[", result, StringComparison.Ordinal);
    }

    /// <summary>Validates that an intra-assembly type returns plain text when generateLinks is false.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_GenerateLinksFalse_IntraAssemblyType_ReturnsPlainText()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: false);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeDef = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");

        // Act
        var result = resolver.Linkify(typeDef, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.DoesNotContain("[", result, StringComparison.Ordinal);
    }

    /// <summary>Validates that a nullable generic type parameter (<c>T?</c>) appends a <c>?</c> suffix.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NullableGenericParameter_AppendsQuestionMark()
    {
        // Arrange: obtain the T generic parameter from SampleGenericClass<T>
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var genericClass = _assembly.MainModule.Types.First(t => t.Name == "SampleGenericClass`1");
        var typeParam = genericClass.GenericParameters[0]; // T

        // Act: linkify with isNullableAnnotated = true to simulate T?
        var result = resolver.Linkify(typeParam, "", "ApiMark.DotNet.Fixtures", externalTypes, isNullableAnnotated: true);

        // Assert: the result must be "T?" — the plain parameter name plus the nullability marker
        Assert.Equal("T?", result);
    }

    /// <summary>
    ///     Validates that a non-System external type reference is rendered as plain text
    ///     and tracked in the caller-supplied external type set.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_ExternalNonSystemType_ReturnsPlainNameAndTracksExternalType()
    {
        // Arrange: create a resolver and a synthetic external TypeReference whose namespace
        // does not start with "System" and whose scope is an AssemblyNameReference (external)
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var assemblyRef = new AssemblyNameReference("Acme.Widgets", new Version(1, 0));
        var externalTypeRef = new TypeReference("Acme.Widgets", "Widget", _assembly.MainModule, assemblyRef);

        // Act
        var result = resolver.Linkify(externalTypeRef, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: plain name returned and the type is recorded in the external types set
        Assert.Multiple(
            () => Assert.Equal("Widget", result),
            () => Assert.Single(externalTypes),
            () => Assert.Contains(
                new ExternalTypeInfo("Widget", "Acme.Widgets"),
                externalTypes));
    }

    /// <summary>
    ///     Validates that an array type reference renders with the <c>[]</c> array rank suffix
    ///     appended to the element type name.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_ArrayType_AppendsArraySuffix()
    {
        // Arrange: wrap System.String in an ArrayType to represent string[]
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var stringArrayType = new ArrayType(_assembly.MainModule.TypeSystem.String);

        // Act
        var result = resolver.Linkify(stringArrayType, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: the result is "string[]" — element alias plus array suffix
        Assert.EndsWith("[]", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a generic instance type reference renders with angle-bracket notation
    ///     showing the resolved type arguments.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_GenericType_RendersTypeArguments()
    {
        // Arrange: get the return type of ArrayAndNullableClass.GetList() which is List<string>
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var arrayClass = _assembly.MainModule.Types.First(t => t.Name == "ArrayAndNullableClass");
        var getListMethod = arrayClass.Methods.First(m => m.Name == "GetList");
        var genericReturnType = getListMethod.ReturnType; // List<string>

        // Act
        var result = resolver.Linkify(genericReturnType, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: the result contains angle-bracket notation for the type arguments
        Assert.Contains("\\<", result, StringComparison.Ordinal);
        Assert.Contains("\\>", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a <c>Nullable&lt;int&gt;</c> generic instance is resolved to the
    ///     inner C# alias with a <c>?</c> suffix (i.e., <c>"int?"</c>).
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NullableValueType_ReturnsInnerAliasWithQuestionMark()
    {
        // Arrange: construct Nullable<int> as a GenericInstanceType
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var nullableType = new GenericInstanceType(_assembly.MainModule.ImportReference(typeof(Nullable<>)));
        nullableType.GenericArguments.Add(_assembly.MainModule.TypeSystem.Int32);

        // Act
        var result = resolver.Linkify(nullableType, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: Nullable<int> must render as "int?" — not "Nullable<int>"
        Assert.Equal("int?", result);
    }

    /// <summary>
    ///     Validates that a type from a System sub-namespace (e.g. <c>System.IO.Stream</c>) is
    ///     returned as plain text and is not added to the external types accumulator.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_SystemNamespaceExternalType_ReturnsPlainTextAndDoesNotTrack()
    {
        // Arrange: construct a synthetic TypeReference for System.IO.Stream from an external assembly scope
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var assemblyRef = new AssemblyNameReference("System.Runtime", new Version(8, 0));
        var typeRef = new TypeReference("System.IO", "Stream", _assembly.MainModule, assemblyRef);

        // Act
        var result = resolver.Linkify(typeRef, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: plain name returned; System types are not tracked as external dependencies
        Assert.Equal("Stream", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a multi-dimensional array type reference renders with the correct
    ///     rank suffix appended to the element type name (e.g., <c>[,]</c> for rank-2).
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_MultiDimensionalArrayType_AppendsRankSuffix()
    {
        // Arrange: wrap System.Int32 in a rank-2 ArrayType to represent int[,]
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var rank2ArrayType = new ArrayType(_assembly.MainModule.TypeSystem.Int32, 2);

        // Act
        var result = resolver.Linkify(rank2ArrayType, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: rank-2 int array must produce "int[,]"
        Assert.Equal("int[,]", result);
    }

    /// <summary>
    ///     Validates that a nullable intra-assembly type reference produces a Markdown link
    ///     with a <c>?</c> suffix when <paramref name="isNullableAnnotated"/> is <see langword="true"/>.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NullableIntraAssemblyType_ReturnsLinkWithQuestionMark()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeDef = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");

        // Act
        var result = resolver.Linkify(typeDef, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes, isNullableAnnotated: true);

        // Assert: the result must contain a Markdown link AND end with "?"
        Assert.Contains("[", result, StringComparison.Ordinal);
        Assert.EndsWith("?", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a byref parameter type (Cecil's <see cref="ByReferenceType"/>, used for
    ///     <c>ref</c>/<c>out</c>/<c>in</c> parameters) resolves to a Markdown link using the
    ///     un-suffixed element type name — never a dead link to a page named with a trailing <c>&amp;</c>.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_ByReferenceType_ReturnsLinkWithPlainTypeName()
    {
        // Arrange: construct a byref wrapper around SampleClass, as Cecil does for ref/out/in parameters
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeDef = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var byRefType = new ByReferenceType(typeDef);

        // Act
        var result = resolver.Linkify(byRefType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: link target and text must not contain "&" — the real page is SampleClass.md
        Assert.Equal("[SampleClass](SampleClass.md)", result);
    }

    /// <summary>
    ///     Validates that a custom modifier (Cecil's <see cref="RequiredModifierType"/>, used for the
    ///     <c>modreq(InAttribute)</c> the compiler wraps around an <c>in</c> parameter of a virtual
    ///     member) is unwrapped together with the by-reference wrapper, so both the link text and the
    ///     link target use the plain type name.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_RequiredModifierAroundByReference_ReturnsLinkWithPlainTypeName()
    {
        // Arrange: construct "SampleClass& modreq(InAttribute)", as Cecil reads a virtual `in` parameter
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var typeDef = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var inAttribute = _assembly.MainModule.ImportReference(typeof(System.Runtime.InteropServices.InAttribute));
        var modifiedType = new RequiredModifierType(inAttribute, new ByReferenceType(typeDef));

        // Act
        var result = resolver.Linkify(modifiedType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: no "&" or modifier text in the link, and the modifier type is not tracked as external
        Assert.Equal("[SampleClass](SampleClass.md)", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that an array type reference with <paramref name="isNullableAnnotated"/> set to
    ///     <see langword="true"/> produces a result ending with <c>[]?</c> — the array rank suffix
    ///     followed by the nullable marker.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NullableArrayType_AppendsArraySuffixThenQuestionMark()
    {
        // Arrange: wrap System.String in an ArrayType to represent string[]
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var stringArrayType = new ArrayType(_assembly.MainModule.TypeSystem.String);

        // Act
        var result = resolver.Linkify(stringArrayType, "", "ApiMark.DotNet.Fixtures", externalTypes, isNullableAnnotated: true);

        // Assert: nullable string array must render as "string[]?"
        Assert.EndsWith("[]?", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a nested type used as a field type (<c>NestedTypeConsumerClass.Field</c>,
    ///     typed as <see cref="OuterClass.Inner"/>) resolves to the nested type's own page under
    ///     the declaring type's folder, rather than a broken link derived from an empty namespace.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NestedTypeAsFieldType_ResolvesToNestedTypePage()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var consumer = _assembly.MainModule.Types.First(t => t.Name == "NestedTypeConsumerClass");
        var fieldType = consumer.Fields.First(f => f.Name == "Field").FieldType;

        // Act
        var result = resolver.Linkify(fieldType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: the link target must point at OuterClass/Inner.md, not Inner.md
        Assert.Equal("[Inner](OuterClass/Inner.md)", result);
    }

    /// <summary>
    ///     Validates that a nested type used as a method return type
    ///     (<c>NestedTypeConsumerClass.GetInner()</c>, returning <see cref="OuterClass.Inner"/>)
    ///     resolves to the nested type's own page.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NestedTypeAsReturnType_ResolvesToNestedTypePage()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var consumer = _assembly.MainModule.Types.First(t => t.Name == "NestedTypeConsumerClass");
        var returnType = consumer.Methods.First(m => m.Name == "GetInner").ReturnType;

        // Act
        var result = resolver.Linkify(returnType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Inner](OuterClass/Inner.md)", result);
    }

    /// <summary>
    ///     Validates that a nested type used as a method parameter type
    ///     (<c>NestedTypeConsumerClass.Process(OuterClass.Inner)</c>) resolves to the nested
    ///     type's own page.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NestedTypeAsParameterType_ResolvesToNestedTypePage()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var consumer = _assembly.MainModule.Types.First(t => t.Name == "NestedTypeConsumerClass");
        var parameterType = consumer.Methods.First(m => m.Name == "Process").Parameters[0].ParameterType;

        // Act
        var result = resolver.Linkify(parameterType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Inner](OuterClass/Inner.md)", result);
    }

    /// <summary>
    ///     Validates that a nested type used as a generic type argument
    ///     (<c>NestedTypeConsumerClass.GetInnerList()</c>, returning <c>List&lt;OuterClass.Inner&gt;</c>)
    ///     resolves the generic argument to the nested type's own page.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NestedTypeAsGenericArgument_ResolvesToNestedTypePage()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var consumer = _assembly.MainModule.Types.First(t => t.Name == "NestedTypeConsumerClass");
        var returnType = consumer.Methods.First(m => m.Name == "GetInnerList").ReturnType;

        // Act
        var result = resolver.Linkify(returnType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: the generic argument link must resolve to OuterClass/Inner.md within the List<> notation
        Assert.Contains("(OuterClass/Inner.md)", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a type nested two levels deep (<see cref="TwoLevelNestedClass.Middle.Inner"/>)
    ///     resolves to a page path that includes every ancestor folder in order
    ///     (<c>TwoLevelNestedClass/Middle/Inner</c>).
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_TwoLevelsDeepNestedType_ResolvesFullAncestorPath()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var outer = _assembly.MainModule.Types.First(t => t.Name == "TwoLevelNestedClass");
        var middle = outer.NestedTypes.First(t => t.Name == "Middle");
        var inner = middle.NestedTypes.First(t => t.Name == "Inner");

        // Act
        var result = resolver.Linkify(inner, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Inner](TwoLevelNestedClass/Middle/Inner.md)", result);
    }

    /// <summary>
    ///     Validates that linking to a nested type from within its own parent type's page produces
    ///     a short relative path (just the nested type's file name), while linking to the same
    ///     nested type from a completely different type's page produces a path prefixed with the
    ///     parent type's folder.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NestedType_FromParentPageVsOtherPage_ProducesDifferentRelativePaths()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var outer = _assembly.MainModule.Types.First(t => t.Name == "OuterClass");
        var inner = outer.NestedTypes.First(t => t.Name == "Inner");

        // Act: link from within OuterClass's own page (currentFolder is the OuterClass folder itself,
        // since nested type pages live one level below their parent's folder context)
        var fromParentPage = resolver.Linkify(inner, "ApiMark.DotNet.Fixtures/OuterClass", "ApiMark.DotNet.Fixtures", externalTypes);

        // Act: link from a completely different type's page at the namespace root
        var fromOtherPage = resolver.Linkify(inner, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: the parent-page-relative link is shorter and does not repeat the "OuterClass" folder segment
        Assert.Equal("[Inner](Inner.md)", fromParentPage);
        Assert.Equal("[Inner](OuterClass/Inner.md)", fromOtherPage);
    }

    /// <summary>
    ///     Validates that <see cref="TypeLinkResolver.LinkifyResolvedType"/> produces a Markdown
    ///     link wrapping the supplied display text when link generation is enabled.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_LinkifyResolvedType_GenerateLinksTrue_ReturnsMarkdownLink()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var type = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");

        // Act
        var result = resolver.LinkifyResolvedType(type, "SampleClass", "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("[SampleClass](SampleClass.md)", result);
    }

    /// <summary>
    ///     Validates that <see cref="TypeLinkResolver.LinkifyResolvedType"/> returns the display
    ///     text unchanged when link generation is disabled (single-file mode).
    /// </summary>
    [Fact]
    public void TypeLinkResolver_LinkifyResolvedType_GenerateLinksFalse_ReturnsDisplayTextUnchanged()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: false);
        var type = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");

        // Act
        var result = resolver.LinkifyResolvedType(type, "SampleClass", "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("SampleClass", result);
    }

    /// <summary>
    ///     Validates that <see cref="TypeLinkResolver.LinkifyResolvedMember"/> produces a Markdown
    ///     link using the supplied member page index when link generation is enabled and the
    ///     member has an entry.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_LinkifyResolvedMember_FoundInIndex_ReturnsMarkdownLink()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var type = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var method = type.Methods.First(m => m.Name == "Reset");
        var memberId = DotNetEmitter.BuildMemberId(method);
        var memberPageIndex = new Dictionary<string, string> { [memberId] = "SampleClass/Reset" };

        // Act
        var result = resolver.LinkifyResolvedMember(method, "SampleClass.Reset", "", memberPageIndex);

        // Assert
        Assert.Equal("[SampleClass.Reset](SampleClass/Reset.md)", result);
    }

    /// <summary>
    ///     Validates that <see cref="TypeLinkResolver.LinkifyResolvedMember"/> returns the display
    ///     text unchanged when the member has no entry in the member page index (for example, it
    ///     was filtered out of the generated documentation).
    /// </summary>
    [Fact]
    public void TypeLinkResolver_LinkifyResolvedMember_NotInIndex_ReturnsDisplayTextUnchanged()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var type = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var method = type.Methods.First(m => m.Name == "Reset");
        var memberPageIndex = new Dictionary<string, string>();

        // Act
        var result = resolver.LinkifyResolvedMember(method, "SampleClass.Reset", "ApiMark.DotNet.Fixtures", memberPageIndex);

        // Assert
        Assert.Equal("SampleClass.Reset", result);
    }

    /// <summary>
    ///     Validates that <see cref="TypeLinkResolver.LinkifyResolvedMember"/> returns the display
    ///     text unchanged when link generation is disabled (single-file mode), regardless of
    ///     whether the member has an entry in the member page index.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_LinkifyResolvedMember_GenerateLinksFalse_ReturnsDisplayTextUnchanged()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: false);
        var type = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var method = type.Methods.First(m => m.Name == "Reset");
        var memberId = DotNetEmitter.BuildMemberId(method);
        var memberPageIndex = new Dictionary<string, string> { [memberId] = "SampleClass/Reset" };

        // Act
        var result = resolver.LinkifyResolvedMember(method, "SampleClass.Reset", "ApiMark.DotNet.Fixtures", memberPageIndex);

        // Assert
        Assert.Equal("SampleClass.Reset", result);
    }

    /// <summary>Creates a synthetic type reference scoped to an external (non-documented) assembly.</summary>
    /// <param name="ns">The type namespace.</param>
    /// <param name="name">The CLR type name (including any arity suffix).</param>
    /// <param name="assemblyName">The simple name of the referenced assembly.</param>
    /// <returns>The synthetic type reference.</returns>
    private TypeReference MakeExternalType(string ns, string name, string assemblyName = "Acme.Widgets") =>
        new(ns, name, _assembly.MainModule, new AssemblyNameReference(assemblyName, new Version(1, 0)));

    /// <summary>Builds a resolver whose single mapping points <c>Acme.Widgets</c> at <paramref name="apiPath"/>.</summary>
    /// <param name="apiPath">The mapped API root.</param>
    /// <param name="generateLinks">Whether link generation is enabled.</param>
    /// <param name="comparer">Comparer for the caller-supplied dictionary.</param>
    /// <returns>The resolver.</returns>
    private static TypeLinkResolver MakeMappedResolver(
        string apiPath,
        bool generateLinks = true,
        StringComparer? comparer = null) =>
        new(
            ["ApiMark.DotNet.Fixtures"],
            generateLinks: generateLinks,
            externalLinks: new Dictionary<string, TypeLinkResolver.ExternalLinkTarget>(comparer ?? StringComparer.Ordinal)
            {
                ["Acme.Widgets"] = new(apiPath, ["Acme.Widgets"]),
            });

    /// <summary>Builds a cursor from explicit per-position nullable flags.</summary>
    /// <param name="flags">The flags in pre-order.</param>
    /// <returns>The cursor.</returns>
    private NullabilityCursor MakeCursor(params byte[] flags)
    {
        var module = _assembly.MainModule;
        var attributeType = new TypeReference(
            "System.Runtime.CompilerServices", "NullableAttribute", module, module.TypeSystem.CoreLibrary);
        var ctor = new MethodReference(".ctor", module.TypeSystem.Void, attributeType) { HasThis = true };
        var attribute = new CustomAttribute(ctor);
        var elements = flags.Select(f => new CustomAttributeArgument(module.TypeSystem.Byte, f)).ToArray();
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(new ArrayType(module.TypeSystem.Byte), elements));
        return NullabilityCursor.ForAttributes([attribute], 0);
    }

    /// <summary>Validates that a type from an unmapped assembly stays plain text and is tracked as external.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_UnmappedAssembly_ReturnsPlainTextAndTracksType()
    {
        // Arrange: mapping exists only for a different assembly
        var resolver = MakeMappedResolver("../Other/api");
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var type = MakeExternalType("Example.Gadgets", "Gadget", "Example.Gadgets");

        // Act
        var result = resolver.Linkify(type, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("Gadget", result);
        Assert.Contains(new ExternalTypeInfo("Gadget", "Example.Gadgets"), externalTypes);
    }

    /// <summary>Validates that an http(s) mapping produces an absolute link that is not made relative.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_MappedHttpsApiPath_ReturnsAbsoluteLinkAndSkipsTracking()
    {
        // Arrange
        var resolver = MakeMappedResolver("https://docs.example.com/widgets/api/");
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(MakeExternalType("Acme.Widgets", "Widget"), "A/B", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Widget](https://docs.example.com/widgets/api/Acme.Widgets/Widget.md)", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that a relative mapping climbs out of the current folder and normalizes <c>./</c> and backslashes.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_MappedRelativeApiPath_ClimbsOutOfCurrentFolder()
    {
        // Arrange
        var resolver = MakeMappedResolver(".\\Other\\api");
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(MakeExternalType("Acme.Widgets", "Widget"), "A/B", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Widget](../../Other/api/Acme.Widgets/Widget.md)", result);
    }

    /// <summary>Validates that assembly-name lookup is case-insensitive even for a case-sensitive caller dictionary.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_CaseSensitiveCallerDictionary_StillMatchesCaseInsensitively()
    {
        // Arrange: reference scope name differs in case from the mapping key
        var resolver = MakeMappedResolver("../Other/api", comparer: StringComparer.Ordinal);
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var type = MakeExternalType("Acme.Widgets", "Widget", "ACME.WIDGETS");

        // Act
        var result = resolver.Linkify(type, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Widget](../Other/api/Acme.Widgets/Widget.md)", result);
    }

    /// <summary>Validates that a mapping is ignored when link generation is disabled.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_MappedAssemblyWithGenerateLinksFalse_ReturnsPlainTextAndTracksType()
    {
        // Arrange
        var resolver = MakeMappedResolver("../Other/api", generateLinks: false);
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(MakeExternalType("Acme.Widgets", "Widget"), "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("Widget", result);
        Assert.Contains(new ExternalTypeInfo("Widget", "Acme.Widgets"), externalTypes);
    }

    /// <summary>Validates that a mapped generic instance links its container and linkifies its arguments.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_MappedGenericType_LinksContainerWithArguments()
    {
        // Arrange
        var resolver = MakeMappedResolver("../Other/api");
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var generic = new GenericInstanceType(MakeExternalType("Acme.Widgets", "Box`1"));
        generic.GenericArguments.Add(_assembly.MainModule.TypeSystem.Int32);

        // Act
        var result = resolver.Linkify(generic, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Box](../Other/api/Acme.Widgets/Box{1}.md)\\<int\\>", result);
        Assert.Empty(externalTypes);
    }

    /// <summary>Validates that a mapped nested type links to its nested page path.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_MappedNestedType_LinksToNestedPagePath()
    {
        // Arrange
        var resolver = MakeMappedResolver("../Other/api");
        var externalTypes = new HashSet<ExternalTypeInfo>();
        var outer = MakeExternalType("Acme.Widgets", "Outer");
        var inner = new TypeReference(string.Empty, "Inner", _assembly.MainModule, outer.Scope) { DeclaringType = outer };

        // Act
        var result = resolver.Linkify(inner, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Inner](../Other/api/Acme.Widgets/Outer/Inner.md)", result);
    }

    /// <summary>Validates that rooted and <c>file:</c> mappings produce absolute <c>file:</c> links, never relative ones.</summary>
    [Theory]
    [InlineData("/docs/api", "[Widget](file:///docs/api/Acme.Widgets/Widget.md)")]
    [InlineData("file:///docs/api", "[Widget](file:///docs/api/Acme.Widgets/Widget.md)")]
    public void TypeLinkResolver_Linkify_RootedOrFileApiPath_ReturnsAbsoluteFileLink(string apiPath, string expected)
    {
        // Arrange
        var resolver = MakeMappedResolver(apiPath);
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(MakeExternalType("Acme.Widgets", "Widget"), "A", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>Validates that characters that would break a Markdown link target are percent-encoded.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_ApiPathWithSpacesAndParentheses_EscapesLinkTarget()
    {
        // Arrange
        var resolver = MakeMappedResolver("../My Lib (v2)/api");
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(MakeExternalType("Acme.Widgets", "Widget"), "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("[Widget](../My%20Lib%20%28v2%29/api/Acme.Widgets/Widget.md)", result);
    }

    /// <summary>Validates that per-position flags annotate the outer generic type and its argument independently.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_CursorGenericArgumentFlags_AnnotatesEachPosition()
    {
        // Arrange: List<string> with flags [outer=2, argument=2]
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var listType = new GenericInstanceType(_assembly.MainModule.ImportReference(typeof(List<>)));
        listType.GenericArguments.Add(_assembly.MainModule.TypeSystem.String);

        // Act
        var result = resolver.Linkify(listType, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>(), MakeCursor(2, 2));

        // Assert
        Assert.Equal("List\\<string?\\>?", result);
    }

    /// <summary>Validates that array element and array flags are consumed in pre-order.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_CursorArrayFlags_AnnotatesElementNotArray()
    {
        // Arrange: string?[] — array not annotated (1), element annotated (2)
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var arrayType = new ArrayType(_assembly.MainModule.TypeSystem.String);

        // Act
        var result = resolver.Linkify(arrayType, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>(), MakeCursor(1, 2));

        // Assert
        Assert.Equal("string?[]", result);
    }

    /// <summary>Validates that value types never receive <c>?</c> from the annotation flag, even via the legacy boolean overload.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_AnnotatedValueType_DoesNotAppendQuestionMark()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var intType = _assembly.MainModule.TypeSystem.Int32;

        // Act
        var viaCursor = resolver.Linkify(intType, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>(), MakeCursor(2));
        var viaBool = resolver.Linkify(intType, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>(), isNullableAnnotated: true);

        // Assert
        Assert.Equal("int", viaCursor);
        Assert.Equal("int", viaBool);
    }

    /// <summary>Validates that an exhausted flag array falls back to oblivious (no annotation) for later positions.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_CursorExhausted_LaterPositionsUnannotated()
    {
        // Arrange: List<string> with the legacy single-position cursor (outer annotated only)
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var listType = new GenericInstanceType(_assembly.MainModule.ImportReference(typeof(List<>)));
        listType.GenericArguments.Add(_assembly.MainModule.TypeSystem.String);

        // Act
        var result = resolver.Linkify(
            listType, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>(), NullabilityCursor.ForOutermostFlag(true));

        // Assert
        Assert.Equal("List\\<string\\>?", result);
    }

    /// <summary>Validates that a byref wrapper consumes no flag, so the first flag applies to the element type.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_CursorWithByReference_ByRefConsumesNoFlag()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var byRefString = new ByReferenceType(_assembly.MainModule.TypeSystem.String);

        // Act
        var result = resolver.Linkify(byRefString, "", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>(), MakeCursor(2));

        // Assert
        Assert.Equal("string?", result);
    }

    /// <summary>Validates that a reference to a global-namespace type links to its global-namespace page.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_GlobalNamespaceType_LinksToGlobalNamespacePage()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["", "ApiMark.DotNet.Fixtures"]);
        var typeRef = new TypeReference("", "GlobalNamespaceClass", _assembly.MainModule, _assembly.MainModule);

        // Act
        var result = resolver.Linkify(typeRef, "", "", new HashSet<ExternalTypeInfo>());

        // Assert
        Assert.Equal("[GlobalNamespaceClass](global-namespace/GlobalNamespaceClass.md)", result);
    }

    /// <summary>
    ///     Validates that a constructed type nested in a generic type is written as the C# chain, with the
    ///     enclosing type as plain text with its own argument and the innermost type linked with its own.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_NestedGenericInstance_LinksInnermostTypeWithOwnArguments()
    {
        // Arrange: ExplicitNestedImpl.Use(NestedInterfaceHost<string>.Inner<int>)
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var use = _assembly.MainModule.Types.First(t => t.Name == "ExplicitNestedImpl").Methods.Single(m => m.Name == "Use");
        var plainResolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: false);

        // Act
        var linked = resolver.Linkify(use.Parameters[0].ParameterType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());
        var plain = plainResolver.Linkify(use.Parameters[0].ParameterType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());

        // Assert
        Assert.Equal("NestedInterfaceHost\\<string\\>.[Inner](NestedInterfaceHost{1}/Inner{1}.md)\\<int\\>", linked);
        Assert.Equal("NestedInterfaceHost\\<string\\>.Inner\\<int\\>", plain);
    }

    /// <summary>
    ///     Validates that a pointer type links its pointed-at type and appends an escaped <c>\*</c>,
    ///     also inside an array, so the asterisk cannot start emphasis.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_PointerType_LinksElementAndAppendsAsterisk()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var sample = _assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var list = new GenericInstanceType(new TypeReference("System.Collections.Generic", "List`1", _assembly.MainModule, _assembly.MainModule.TypeSystem.CoreLibrary));
        list.GenericArguments.Add(_assembly.MainModule.TypeSystem.Int32);

        // Act
        var samplePointer = resolver.Linkify(new PointerType(sample), "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());
        var listPointerArray = resolver.Linkify(new ArrayType(new PointerType(list)), "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());

        // Assert
        Assert.Equal("[SampleClass](SampleClass.md)\\*", samplePointer);
        Assert.Equal("List\\<int\\>\\*[]", listPointerArray);
    }

    /// <summary>
    ///     Validates that type and generic-parameter names that start with an underscore are escaped,
    ///     so they cannot open emphasis in a table cell, including as a link label.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_UnderscoreNamedTypes_EscapesNames()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var module = _assembly.MainModule;
        var echo = module.Types.First(t => t.Name == "UnderscoreNames").Methods.Single(m => m.Name == "Echo");
        var external = new TypeReference("Other.Lib", "_Hidden", module, new AssemblyNameReference("Other.Lib", new Version(1, 0)));
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var genericParameter = resolver.Linkify(echo.ReturnType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", new HashSet<ExternalTypeInfo>());
        var externalName = resolver.Linkify(external, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert: both names, and the External Types entry, are escaped
        Assert.Equal("\\_TValue", genericParameter);
        Assert.Equal("\\_Hidden", externalName);
        Assert.Equal("\\_Hidden", Assert.Single(externalTypes).SimplifiedName);
    }

    /// <summary>
    ///     Validates that a function pointer renders in C# syntax with escaped punctuation, its parts
    ///     linkified in turn (a type of the assembly linked, nullable annotations kept), and that the
    ///     function pointer itself is never tracked as an external type.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_FunctionPointerType_LinksPartsAndEscapes()
    {
        // Arrange
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var type = _assembly.MainModule.Types.First(t => t.Name == "FunctionPointerShapes");
        var cdecl = type.Fields.Single(f => f.Name == "Cdecl");
        var annotated = type.Fields.Single(f => f.Name == "Annotated");
        var pointer = type.Fields.Single(f => f.Name == "PointerToCallback");
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var cdeclText = resolver.Linkify(cdecl.FieldType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes, DotNetEmitter.CreateNullability(cdecl.CustomAttributes, cdecl));
        var annotatedText = resolver.Linkify(annotated.FieldType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes, DotNetEmitter.CreateNullability(annotated.CustomAttributes, annotated));
        var pointerText = resolver.Linkify(pointer.FieldType, "ApiMark.DotNet.Fixtures", "ApiMark.DotNet.Fixtures", externalTypes, DotNetEmitter.CreateNullability(pointer.CustomAttributes, pointer));

        // Assert
        Assert.Equal("delegate\\* unmanaged[Cdecl]\\<[FunctionPointerHandle](FunctionPointerHandle.md), int\\>", cdeclText);
        Assert.Equal("delegate\\*\\<List\\<string?\\>, string?[]?\\>", annotatedText);
        Assert.Equal("delegate\\*\\<int, void\\>\\*", pointerText);
        Assert.Empty(externalTypes);
    }

    /// <summary>
    ///     Validates that a type from another assembly inside a function pointer is tracked as an
    ///     external type by its own name, like any other part of a signature.
    /// </summary>
    [Fact]
    public void TypeLinkResolver_Linkify_FunctionPointerWithExternalPart_TracksPartOnly()
    {
        // Arrange: a synthesized delegate*<Widget, void> over an external Acme.Widgets type
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"]);
        var module = _assembly.MainModule;
        var widget = new TypeReference("Acme.Widgets", "Widget", module, new AssemblyNameReference("Acme.Widgets", new Version(1, 0)));
        var functionPointer = new FunctionPointerType { ReturnType = module.TypeSystem.Void };
        functionPointer.Parameters.Add(new ParameterDefinition(widget));
        var externalTypes = new HashSet<ExternalTypeInfo>();

        // Act
        var result = resolver.Linkify(functionPointer, "", "ApiMark.DotNet.Fixtures", externalTypes);

        // Assert
        Assert.Equal("delegate\\*\\<Widget, void\\>", result);
        Assert.Equal(new ExternalTypeInfo("Widget", "Acme.Widgets"), Assert.Single(externalTypes));
    }

    /// <summary>
    ///     Validates that arrays of arrays, <c>dynamic</c>, and native integers render in a table cell
    ///     exactly as in the plain-text signature (C# rank order, <c>dynamic</c>, <c>nint</c>), apart from
    ///     the Markdown escaping and links, because both read the transform flags through the same helper.
    /// </summary>
    /// <param name="typeName">The fixture type in the <c>Fidelity</c> namespace.</param>
    /// <param name="methodName">The method whose return type and parameters are rendered.</param>
    [Theory]
    [InlineData("ArrayShapes", "Jagged")]
    [InlineData("ArrayShapes", "NullableJagged")]
    [InlineData("DynamicShapes", "Echo")]
    [InlineData("DynamicShapes", "ReadOnly")]
    [InlineData("DynamicShapes", "Mixed")]
    [InlineData("DynamicShapes", "Long")]
    [InlineData("NativeIntegerShapes", "Native")]
    public void TypeLinkResolver_Linkify_JaggedDynamicAndNativeIntegerTypes_MatchSimplifiedText(string typeName, string methodName)
    {
        // Arrange: links off, so the cell differs from the plain text only by escaping
        const string ns = "ApiMark.DotNet.Fixtures.Fidelity";
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: false, documentedModule: _assembly.MainModule);
        var method = _assembly.MainModule.Types.Single(t => t.Namespace == ns && t.Name == typeName).Methods.Single(m => m.Name == methodName);
        var positions = method.Parameters
            .Select(p => (Type: p.ParameterType, Attributes: (IEnumerable<CustomAttribute>)p.CustomAttributes))
            .Prepend((Type: method.ReturnType, Attributes: method.MethodReturnType.CustomAttributes))
            .ToList();

        foreach (var (type, attributes) in positions)
        {
            // Act
            var cell = resolver.Linkify(type, string.Empty, ns, new HashSet<ExternalTypeInfo>(), DotNetEmitter.CreateNullability(attributes, method));
            var text = TypeNameSimplifier.Simplify(type, ns, DotNetEmitter.CreateNullability(attributes, method));

            // Assert
            Assert.Equal(DotNetEmitter.EscapeMarkdownHeading(text), cell);
        }
    }

    /// <summary>Validates the exact cells of a jagged array, a dynamic list, and a native integer.</summary>
    [Fact]
    public void TypeLinkResolver_Linkify_JaggedDynamicAndNativeIntegerTypes_RenderCSharpForms()
    {
        // Arrange
        const string ns = "ApiMark.DotNet.Fixtures.Fidelity";
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], documentedModule: _assembly.MainModule);
        MethodDefinition Method(string typeName, string name) =>
            _assembly.MainModule.Types.Single(t => t.Namespace == ns && t.Name == typeName).Methods.Single(m => m.Name == name);
        var jaggedMethod = Method("ArrayShapes", "Jagged");
        var jagged = jaggedMethod.Parameters[0];
        var echo = Method("DynamicShapes", "Echo");
        var native = Method("NativeIntegerShapes", "Native");

        // Act
        var jaggedText = resolver.Linkify(jagged.ParameterType, string.Empty, ns, new HashSet<ExternalTypeInfo>(), DotNetEmitter.CreateNullability(jagged.CustomAttributes, jaggedMethod));
        var listText = resolver.Linkify(echo.Parameters[1].ParameterType, string.Empty, ns, new HashSet<ExternalTypeInfo>(), DotNetEmitter.CreateNullability(echo.Parameters[1].CustomAttributes, echo));
        var nativeText = resolver.Linkify(native.Parameters[0].ParameterType, string.Empty, ns, new HashSet<ExternalTypeInfo>(), DotNetEmitter.CreateNullability(native.Parameters[0].CustomAttributes, native));

        // Assert
        Assert.Equal("int[][,]", jaggedText);
        Assert.Equal("List\\<dynamic\\>", listText);
        Assert.Equal("nuint", nativeText);
    }
}
