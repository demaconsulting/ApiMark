// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.DotNet;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="DotNetEmitter"/>.</summary>
public class DotNetEmitterTests
{
    /// <summary>Builds DotNetGeneratorOptions pointing at the fixture assembly.</summary>
    private static DotNetGeneratorOptions BuildOptions() => new()
    {
        AssemblyPath = FixturePaths.GetFixtureDll(),
        XmlDocPath = FixturePaths.GetFixtureXmlDoc(),
        Visibility = ApiVisibility.Public,
    };

    /// <summary>Validates that passing null to <see cref="DotNetEmitter.Emit"/> throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void DotNetEmitter_Emit_NullFactory_ThrowsArgumentNullException()
    {
        // Arrange
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => emitter.Emit(null!, new EmitConfig(), new InMemoryContext()));
    }

    /// <summary>Validates that passing a null config to <see cref="DotNetEmitter.Emit"/> throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void DotNetEmitter_Emit_NullConfig_ThrowsArgumentNullException()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => emitter.Emit(factory, null!, new InMemoryContext()));
    }

    /// <summary>Validates that passing a null context to <see cref="DotNetEmitter.Emit"/> throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void DotNetEmitter_Emit_NullContext_ThrowsArgumentNullException()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => emitter.Emit(factory, new EmitConfig(), null!));
    }

    /// <summary>Validates that <see cref="OutputFormat.GradualDisclosure"/> produces more than one writer.</summary>
    [Fact]
    public void DotNetEmitter_Emit_GradualDisclosureFormat_ProducesMultipleFiles()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        emitter.Emit(factory, new EmitConfig { Format = OutputFormat.GradualDisclosure }, new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.Count > 1, "GradualDisclosure format must produce more than one writer");
    }

    /// <summary>Validates that <see cref="OutputFormat.SingleFile"/> produces exactly one writer keyed as "api".</summary>
    [Fact]
    public void DotNetEmitter_Emit_SingleFileFormat_ProducesSingleApiFile()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());

        // Act
        emitter.Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"), "SingleFile format must produce an api writer");
        Assert.Single(factory.Writers);
    }

    /// <summary>Validates that <see cref="DotNetEmitter.GetNamespaceFolderPath"/> returns the full dotted name for a root namespace.</summary>
    [Fact]
    public void DotNetEmitter_GetNamespaceFolderPath_RootNamespace_ReturnsDottedName()
    {
        // Arrange / Act
        var result = DotNetEmitter.GetNamespaceFolderPath("A.B", ["A.B"]);

        // Assert
        Assert.Equal("A.B", result);
    }

    /// <summary>Validates that <see cref="DotNetEmitter.GetNamespaceFolderPath"/> returns slash-separated path for a child namespace.</summary>
    [Fact]
    public void DotNetEmitter_GetNamespaceFolderPath_ChildNamespace_ReturnsSlashSeparated()
    {
        // Arrange / Act
        var result = DotNetEmitter.GetNamespaceFolderPath("A.B.C", ["A.B"]);

        // Assert
        Assert.Equal("A.B/C", result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.ToXmlDocTypeName"/> converts a Cecil-encoded
    ///     type name — including generic instantiations, nested types, and byref parameters —
    ///     to the XML doc ID encoding.
    /// </summary>
    [Theory]
    [InlineData("System.String", "System.String")]
    [InlineData("System.String[]", "System.String[]")]
    [InlineData("System.Collections.Generic.IEnumerable`1<System.String>",
                "System.Collections.Generic.IEnumerable{System.String}")]
    [InlineData("System.Collections.Generic.IReadOnlyDictionary`2<System.String,System.Object>",
                "System.Collections.Generic.IReadOnlyDictionary{System.String,System.Object}")]
    [InlineData("System.Action`1<System.String>", "System.Action{System.String}")]
    [InlineData("Outer/Inner", "Outer.Inner")]
    [InlineData("System.String&", "System.String@")]
    [InlineData("System.Int32&", "System.Int32@")]
    [InlineData("System.Collections.Generic.IEnumerable`1<System.String>&",
                "System.Collections.Generic.IEnumerable{System.String}@")]
    public void DotNetEmitter_ToXmlDocTypeName_ConvertsCecilEncodingToXmlDocId(string cecilFullName, string expected)
    {
        // Act
        var result = DotNetEmitter.ToXmlDocTypeName(cecilFullName);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.ToXmlDocTypeName(TypeReference)"/> attaches each
    ///     type argument of a constructed nested type referenced from another assembly to the
    ///     declaring-type segment that owns it (<c>Ext.Outer{A}.Inner{B}</c>), and writes a
    ///     non-generic type nested in a generic one as <c>Ext.Outer{A}.Plain</c>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_ToXmlDocTypeName_ExternalNestedGenericInstance_AttachesArgumentsPerSegment()
    {
        // Arrange: references shaped like those Cecil reads for another assembly's nested types
        using var module = ModuleDefinition.CreateModule("NestedGenericProbe", ModuleKind.Dll);
        var outer = new TypeReference("Ext", "Outer`1", module, module);
        var inner = new TypeReference(string.Empty, "Inner`1", module, module) { DeclaringType = outer };
        var plain = new TypeReference(string.Empty, "Plain", module, module) { DeclaringType = outer };
        var closedInner = new GenericInstanceType(inner);
        closedInner.GenericArguments.Add(module.TypeSystem.Int32);
        closedInner.GenericArguments.Add(module.TypeSystem.String);
        var closedPlain = new GenericInstanceType(plain);
        closedPlain.GenericArguments.Add(module.TypeSystem.Int32);

        // Act
        var innerId = DotNetEmitter.ToXmlDocTypeName(closedInner);
        var plainId = DotNetEmitter.ToXmlDocTypeName(closedPlain);

        // Assert
        Assert.Equal("Ext.Outer{System.Int32}.Inner{System.String}", innerId);
        Assert.Equal("Ext.Outer{System.Int32}.Plain", plainId);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.ToXmlDocTypeName(TypeReference)"/> keeps every type
    ///     argument on the innermost name when the declaring-type names do not account for the
    ///     argument count (metadata without <c>`N</c> arity markers), rather than dropping or
    ///     misattributing arguments.
    /// </summary>
    [Fact]
    public void DotNetEmitter_ToXmlDocTypeName_GenericInstanceWithoutArityMarkers_KeepsFlattenedArguments()
    {
        // Arrange
        using var module = ModuleDefinition.CreateModule("NestedGenericProbe", ModuleKind.Dll);
        var odd = new TypeReference("Ext", "Odd", module, module);
        var closedOdd = new GenericInstanceType(odd);
        closedOdd.GenericArguments.Add(module.TypeSystem.Int32);

        // Act
        var id = DotNetEmitter.ToXmlDocTypeName(closedOdd);

        // Assert
        Assert.Equal("Ext.Odd{System.Int32}", id);
    }

    /// <summary>Validates that <see cref="DotNetEmitter.GetNamespaceFolderPath"/> returns the full name for an unknown namespace.</summary>
    [Fact]
    public void DotNetEmitter_GetNamespaceFolderPath_UnknownNamespace_ReturnsFullName()
    {
        // Arrange / Act
        var result = DotNetEmitter.GetNamespaceFolderPath("Unknown.Namespace", ["ApiMark.DotNet"]);

        // Assert: namespace that matches no root is returned as its full dotted name
        Assert.Equal("Unknown.Namespace", result);
    }

    /// <summary>Validates generic method type parameters in signatures and display names.</summary>
    /// <param name="methodName">The method name.</param>
    /// <param name="parameterCount">The parameter count used to select the overload.</param>
    /// <param name="generic">Whether to select the generic overload.</param>
    /// <param name="expectedSignature">The expected signature.</param>
    /// <param name="expectedDisplay">The expected display name.</param>
    [Theory]
    [InlineData("Echo", 1, true, "public T Echo<T>(T item)", "Echo<T>(T)")]
    [InlineData("Over", 1, false, "public void Over(int value)", "Over(int)")]
    public void DotNetEmitter_BuildMethodSignature_GenericMethods_ShowTypeParameters(
        string methodName,
        int parameterCount,
        bool generic,
        string expectedSignature,
        string expectedDisplay)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "GenericMethodClass");
        var method = type.Methods.Single(m =>
            m.Name == methodName && m.Parameters.Count == parameterCount && m.HasGenericParameters == generic);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");
        var display = DotNetEmitter.BuildMethodDisplayName(method);

        // Assert
        Assert.Equal(expectedSignature, signature);
        Assert.Equal(expectedDisplay, display);
        Assert.Equal(methodName, DotNetEmitter.BuildMethodFileName(method, type));
    }

    /// <summary>Validates generic method where constraints in signatures and display names.</summary>
    /// <param name="methodName">The method name.</param>
    /// <param name="parameterCount">The parameter count used to select the overload.</param>
    /// <param name="expectedSignature">The expected signature.</param>
    /// <param name="expectedDisplay">The expected display name.</param>
    [Theory]
    [InlineData("Map", 1, "public TOut Map<TIn, TOut>(TIn value) where TIn : class, IDisposable where TOut : struct", "Map<TIn, TOut>(TIn)")]
    [InlineData("Create", 0, "public static T Create<T>() where T : class, new()", "Create<T>()")]
    [InlineData("Take", 1, "public void Take<T>(T value) where T : unmanaged", "Take<T>(T)")]
    [InlineData("Over", 1, "public void Over<T>(T value) where T : IComparable<T>", "Over<T>(T)")]
    public void DotNetEmitter_BuildMethodSignature_GenericMethods_ShowConstraints(
        string methodName,
        int parameterCount,
        string expectedSignature,
        string expectedDisplay)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "GenericMethodClass");
        var method = type.Methods.Single(m =>
            m.Name == methodName && m.Parameters.Count == parameterCount && m.HasGenericParameters);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");
        var display = DotNetEmitter.BuildMethodDisplayName(method);

        // Assert
        Assert.Equal(expectedSignature, signature);
        Assert.Equal(expectedDisplay, display);
    }

    /// <summary>Validates that source-level record and record struct keywords are rendered.</summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("SealedRecordClass", "public sealed record SealedRecordClass")]
    [InlineData("BaseRecordClass", "public record BaseRecordClass")]
    [InlineData("DerivedRecordClass", "public record DerivedRecordClass : BaseRecordClass")]
    [InlineData("GenericRecordSample`1", "public record GenericRecordSample<T>")]
    [InlineData("RecordStructSample", "public record struct RecordStructSample")]
    [InlineData("ReadOnlyRecordStructSample", "public readonly record struct ReadOnlyRecordStructSample")]
    public void DotNetEmitter_BuildTypeSignature_RecordKinds_RenderRecordKeywords(string typeName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == typeName);

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that readonly and ref struct modifiers are rendered.</summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("ReadOnlyStructSample", "public readonly struct ReadOnlyStructSample")]
    [InlineData("RefStructSample", "public ref struct RefStructSample")]
    [InlineData("ReadOnlyRefStructSample", "public readonly ref struct ReadOnlyRefStructSample")]
    [InlineData("DefaultValuePoint", "public struct DefaultValuePoint")]
    public void DotNetEmitter_BuildTypeSignature_StructKinds_RenderStructModifiers(string typeName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == typeName);

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildTypeSignature"/> includes the <c>abstract</c>
    ///     modifier for an abstract class that is not sealed.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildTypeSignature_AbstractClass_ContainsAbstractModifier()
    {
        // Arrange: load the abstract fixture class from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "AbstractFixtureClass");

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert: the abstract modifier must be present and no conflicting modifiers appear
        Assert.Contains("abstract ", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("static ", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("sealed ", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildTypeSignature"/> includes the <c>sealed</c>
    ///     modifier for a sealed class that is not abstract.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildTypeSignature_SealedClass_ContainsSealedModifier()
    {
        // Arrange: load the sealed fixture class from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SealedClass");

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert: the sealed modifier must be present and no conflicting modifiers appear
        Assert.Contains("sealed ", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("abstract ", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("static ", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildTypeSignature"/> includes the <c>static</c>
    ///     modifier for a static class.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildTypeSignature_StaticClass_ContainsStaticModifier()
    {
        // Arrange: load the static fixture class from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "StaticFixtureClass");

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert: the static modifier must be present and no conflicting modifiers appear
        Assert.Contains("static ", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("abstract ", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("sealed ", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildPropertySignature"/> includes the <c>static</c>
    ///     modifier for a static property.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildPropertySignature_StaticProperty_ContainsStaticModifier()
    {
        // Arrange: load the Label static property from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "StaticFixtureClass");
        var prop = type.Properties.Single(p => p.Name == "Label");

        // Act
        var signature = DotNetEmitter.BuildPropertySignature(prop, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Contains("static ", signature, StringComparison.Ordinal);
        Assert.Equal("public static string Label { get; }", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildPropertySignature"/> does not include the
    ///     <c>static</c> modifier for an instance property.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildPropertySignature_InstanceProperty_DoesNotContainStaticModifier()
    {
        // Arrange: load the instance Name property from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var prop = type.Properties.Single(p => p.Name == "Name");

        // Act
        var signature = DotNetEmitter.BuildPropertySignature(prop, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.DoesNotContain("static ", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildFieldSignature"/> appends a double-quoted
    ///     constant value for a <see langword="const"/> <see langword="string"/> field.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildFieldSignature_ConstStringField_AppendsQuotedValue()
    {
        // Arrange: load the DefaultName const string field from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var field = type.Fields.Single(f => f.Name == "DefaultName");

        // Act
        var signature = DotNetEmitter.BuildFieldSignature(field, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public const string DefaultName = \"default\"", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildFieldSignature"/> appends a plain numeric
    ///     literal for a <see langword="const"/> <see langword="int"/> field.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildFieldSignature_ConstIntField_AppendsNumericValue()
    {
        // Arrange: load the MaxCount const int field from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var field = type.Fields.Single(f => f.Name == "MaxCount");

        // Act
        var signature = DotNetEmitter.BuildFieldSignature(field, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public const int MaxCount = 42", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildFieldSignature"/> appends a lowercase
    ///     <c>true</c>/<c>false</c> literal for a <see langword="const"/> <see langword="bool"/> field.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildFieldSignature_ConstBoolField_AppendsLowercaseBooleanValue()
    {
        // Arrange: load the IsDefaultEnabled const bool field from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var field = type.Fields.Single(f => f.Name == "IsDefaultEnabled");

        // Act
        var signature = DotNetEmitter.BuildFieldSignature(field, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public const bool IsDefaultEnabled = true", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildFieldSignature"/> renders a <see langword="const"/>
    ///     <see langword="char"/> field whose value is the NUL character as the escaped <c>'\0'</c> form
    ///     rather than embedding a raw control byte in the signature text.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildFieldSignature_ConstCharField_EscapesNulCharacter()
    {
        // Arrange: load the NulSeparator const char field from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
        var field = type.Fields.Single(f => f.Name == "NulSeparator");

        // Act
        var signature = DotNetEmitter.BuildFieldSignature(field, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public const char NulSeparator = '\\0'", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.FormatConstantValue"/> escapes every remaining
    ///     C# short-escape control character (backspace, form-feed, vertical tab, bell/alert) in a
    ///     string constant, rather than embedding the raw control bytes in generated documentation
    ///     text. This directly exercises <c>FormatConstantValue</c>/<c>EscapeStringLiteral</c> with
    ///     a crafted value, since the string-literal fixture coverage above only exercises the
    ///     already-covered <c>\n</c>/<c>\r</c>/<c>\t</c> escapes via a plain fixture string.
    /// </summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_StringWithControlCharacters_EscapesAllOfThem()
    {
        // Arrange: a string containing bell, backspace, form-feed, and vertical-tab control characters
        const string value = "a\ab\bc\fd\ve";

        // Act
        var formatted = DotNetEmitter.FormatConstantValue(value);

        // Assert
        Assert.Equal("\"a\\ab\\bc\\fd\\ve\"", formatted);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.FormatConstantValue"/> falls back to a
    ///     <c>\uXXXX</c> escape for a control character that has no named C# short escape (e.g.
    ///     <c>DEL</c>, <c>0x7f</c>), so no raw control byte is ever embedded in generated
    ///     documentation text.
    /// </summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_UnnamedControlCharacter_FallsBackToUnicodeEscape()
    {
        // Arrange: DEL (0x7f) has no named C# short escape
        const string value = "a\u007fb";

        // Act
        var formatted = DotNetEmitter.FormatConstantValue(value);

        // Assert
        Assert.Equal("\"a\\u007fb\"", formatted);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.FormatConstantValue"/> escapes the line and
    ///     paragraph separators and a lone surrogate, which C# cannot write literally, while a valid
    ///     surrogate pair stays as it is.
    /// </summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_LineSeparatorAndLoneSurrogate_Escaped()
    {
        // Arrange: U+2028, U+2029, a lone high and a lone low surrogate, and a valid pair
        const string value = "a\u2028b\u2029c\uD800d\uDC00e\U0001F600";

        // Act
        var formatted = DotNetEmitter.FormatConstantValue(value);
        var loneChar = DotNetEmitter.FormatConstantValue('\uD800');
        var separatorChar = DotNetEmitter.FormatConstantValue('\u2028');

        // Assert
        Assert.Equal("\"a\\u2028b\\u2029c\\ud800d\\udc00e\U0001F600\"", formatted);
        Assert.Equal("'\\ud800'", loneChar);
        Assert.Equal("'\\u2028'", separatorChar);
    }

    /// <summary>
    ///     Validates that a numeric constant of <c>float</c>, <c>decimal</c>, <c>long</c>, <c>uint</c>, or
    ///     <c>ulong</c> gets its C# type suffix (also through <c>Nullable&lt;T&gt;</c> and by-reference
    ///     types), while <c>int</c>, <c>double</c>, and a value without a declared type get none.
    /// </summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_TypedLiterals_AppendSuffix()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var types = assembly.MainModule.TypeSystem;
        var decimalType = new TypeReference("System", "Decimal", assembly.MainModule, types.CoreLibrary) { IsValueType = true };
        var nullableOpen = new TypeReference("System", "Nullable`1", assembly.MainModule, types.CoreLibrary) { IsValueType = true };
        var nullableLong = new GenericInstanceType(nullableOpen);
        nullableLong.GenericArguments.Add(types.Int64);

        // Act / Assert
        Assert.Equal("1.5f", DotNetEmitter.FormatConstantValue(1.5f, types.Single));
        Assert.Equal("1.25m", DotNetEmitter.FormatConstantValue(1.25m, decimalType));
        Assert.Equal("5L", DotNetEmitter.FormatConstantValue(5L, types.Int64));
        Assert.Equal("7u", DotNetEmitter.FormatConstantValue(7u, types.UInt32));
        Assert.Equal("9UL", DotNetEmitter.FormatConstantValue(9UL, types.UInt64));
        Assert.Equal("3L", DotNetEmitter.FormatConstantValue(3L, nullableLong));
        Assert.Equal("5L", DotNetEmitter.FormatConstantValue(5L, new ByReferenceType(types.Int64)));
        Assert.Equal("4", DotNetEmitter.FormatConstantValue(4, types.Int32));
        Assert.Equal("2.5", DotNetEmitter.FormatConstantValue(2.5, types.Double));
        Assert.Equal("5", DotNetEmitter.FormatConstantValue(5L));
        Assert.Equal("float.NaN", DotNetEmitter.FormatConstantValue(float.NaN, types.Single));
    }

    /// <summary>Validates that an enum member's value, whose declared type is the enum, gets no literal suffix.</summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_EnumTypedValue_NoSuffix()
    {
        // Arrange: FlagOptions has the underlying type long
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var field = assembly.MainModule.Types.Single(t => t.Name == "FlagOptions").Fields.Single(f => f.Name == "Second");

        // Act
        var formatted = DotNetEmitter.FormatConstantValue(field.Constant, field.FieldType);

        // Assert
        Assert.IsType<long>(field.Constant);
        Assert.Equal("2", formatted);
    }

    /// <summary>
    ///     Validates the metadata shape of a <c>const decimal</c> field the signature relies on: a
    ///     <c>static readonly</c> field with a <c>DecimalConstantAttribute</c>, which a plain
    ///     <c>static readonly decimal</c> field lacks, and that it renders as a constant.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildFieldSignature_ConstDecimal_RendersConstWithSuffix()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "LiteralShapes");
        var rate = type.Fields.Single(f => f.Name == "Rate");
        var notConstant = type.Fields.Single(f => f.Name == "NotConstant");

        // Act
        var rateSignature = DotNetEmitter.BuildFieldSignature(rate, type.Namespace);
        var notConstantSignature = DotNetEmitter.BuildFieldSignature(notConstant, type.Namespace);

        // Assert: the metadata shape, then the rendering
        Assert.True(rate is { IsStatic: true, IsInitOnly: true, IsLiteral: false, HasConstant: false });
        Assert.Contains(rate.CustomAttributes, a => a.AttributeType.FullName == "System.Runtime.CompilerServices.DecimalConstantAttribute");
        Assert.DoesNotContain(notConstant.CustomAttributes, a => a.AttributeType.FullName == "System.Runtime.CompilerServices.DecimalConstantAttribute");
        Assert.Equal("1.25m", DotNetEmitter.TryGetDecimalConstant(rate));
        Assert.Null(DotNetEmitter.TryGetDecimalConstant(notConstant));
        Assert.Equal("public const decimal Rate = 1.25m", rateSignature);
        Assert.Equal("public static readonly decimal NotConstant", notConstantSignature);
    }

    /// <summary>
    ///     Validates that a covariant-return override, which metadata marks as a new slot, is
    ///     recognized as an override: it gets <c>override</c> and never <c>new</c>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetInheritanceModifiers_CovariantOverride_ReturnsOverride()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var dog = assembly.MainModule.Types.Single(t => t.Name == "CovariantDog");
        var clone = dog.Methods.Single(m => m.Name == "Clone");
        var offspring = dog.Methods.Single(m => m.Name == "Offspring");
        var baseClone = assembly.MainModule.Types.Single(t => t.Name == "CovariantAnimal").Methods.Single(m => m.Name == "Clone");

        // Act / Assert: the metadata shape, then the modifiers
        Assert.True(clone.IsNewSlot);
        Assert.True(DotNetEmitter.IsOverride(clone));
        Assert.False(DotNetEmitter.IsOverride(baseClone));
        Assert.Equal(" override", DotNetEmitter.GetInheritanceModifiers(clone));
        Assert.Equal(" sealed override", DotNetEmitter.GetInheritanceModifiers(offspring));
        Assert.Equal(" virtual", DotNetEmitter.GetInheritanceModifiers(baseClone));
    }

    /// <summary>Validates that a covariant-return override never needs the <c>new</c> modifier.</summary>
    [Fact]
    public void DotNetEmitter_HidesBaseMember_CovariantOverride_ReturnsFalse()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var dog = assembly.MainModule.Types.Single(t => t.Name == "CovariantDog");
        var clone = dog.Methods.Single(m => m.Name == "Clone");

        // Act
        var hides = DotNetEmitter.HidesBaseMember(dog, clone, clone.Name, []);

        // Assert
        Assert.False(hides);
    }

    /// <summary>
    ///     Validates that an override in a sealed type is <c>sealed override</c> only when metadata marks it
    ///     final (a source <c>sealed override</c>), never for a plain override.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetInheritanceModifiers_OverrideInSealedType_SealedOnlyWhenFinal()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "SealedOverrides");
        var getter = type.Properties.Single(p => p.Name == "Text").GetMethod;
        var describe = type.Methods.Single(m => m.Name == "Describe");

        // Act / Assert
        Assert.True(getter.IsFinal);
        Assert.False(describe.IsFinal);
        Assert.Equal(" sealed override", DotNetEmitter.GetInheritanceModifiers(getter));
        Assert.Equal(" override", DotNetEmitter.GetInheritanceModifiers(describe));
    }

    /// <summary>
    ///     Validates the metadata shapes of fixed size buffers, volatile fields, finalizers, and
    ///     readonly struct members that their signatures rely on.
    /// </summary>
    [Fact]
    public void DotNetEmitter_MetadataShapes_FixedVolatileFinalizerReadOnly_Recognized()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        TypeDefinition Type(string name) => assembly.MainModule.Types.Single(t => t.Name == name);
        var data = Type("FixedBuffers").Fields.Single(f => f.Name == "Data");
        var flag = Type("VolatileFields").Fields.Single(f => f.Name == "Flag");
        var finalizer = Type("FinalizerWidget").Methods.Single(m => m.Name == "Finalize");
        var mutable = Type("MutableStruct");
        var immutable = Type("ImmutableStruct");

        // Act
        var isFixed = DotNetEmitter.TryGetFixedBuffer(data, out var elementType, out var length);

        // Assert
        Assert.True(isFixed);
        Assert.Equal("System.Byte", elementType.FullName);
        Assert.Equal(16, length);
        Assert.False(DotNetEmitter.TryGetFixedBuffer(flag, out _, out _));
        Assert.True(DotNetEmitter.IsVolatile(flag));
        Assert.False(DotNetEmitter.IsVolatile(data));
        Assert.True(DotNetEmitter.IsFinalizer(finalizer));
        Assert.False(DotNetEmitter.IsFinalizer(Type("SealingBase").Methods.Single(m => m.Name == "Describe")));
        Assert.True(DotNetEmitter.IsReadOnlyMember(mutable.Methods.Single(m => m.Name == "Get")));
        Assert.False(DotNetEmitter.IsReadOnlyMember(mutable.Methods.Single(m => m.Name == "Set")));
        Assert.False(DotNetEmitter.IsReadOnlyMember(immutable.Methods.Single(m => m.Name == "Get")));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.FormatConstantValue"/> falls back to a
    ///     <c>\uXXXX</c> escape for a Unicode C1 control character (<c>U+0080</c>-<c>U+009F</c>),
    ///     not just the ASCII C0/DEL controls, so no raw control byte is ever embedded in
    ///     generated documentation text.
    /// </summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_C1ControlCharacter_FallsBackToUnicodeEscape()
    {
        // Arrange: U+0085 (NEL) is a C1 control character with no named C# short escape
        const string value = "a\u0085b";

        // Act
        var formatted = DotNetEmitter.FormatConstantValue(value);

        // Assert
        Assert.Equal("\"a\\u0085b\"", formatted);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildFieldSignature"/> renders an enum member's
    ///     explicit value using its underlying numeric constant rather than the enum type name,
    ///     confirming Mono.Cecil stores enum member constants as the underlying primitive type.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildFieldSignature_EnumMemberWithExplicitValue_AppendsUnderlyingNumericValue()
    {
        // Arrange: load the Active enum member (explicit "= 0") from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleStatus");
        var field = type.Fields.Single(f => f.Name == "Active");

        // Act
        var signature = DotNetEmitter.BuildFieldSignature(field, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public const SampleStatus Active = 0", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders an <c>out</c>
    ///     parameter with the <c>out</c> keyword and the un-suffixed element type name, rather than
    ///     Cecil's raw byref-marked type name (e.g. <c>ByRefTargetClass&amp;</c>).
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_OutParameter_RendersOutKeywordAndPlainTypeName()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "TryResolve");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert: the out parameter must render as "out ByRefTargetClass value" — never "ByRefTargetClass& value"
        Assert.Contains("out ByRefTargetClass value", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("&", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders a <c>ref</c>
    ///     parameter with the <c>ref</c> keyword and the un-suffixed element type name.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_RefParameter_RendersRefKeywordAndPlainTypeName()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "Increment");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Contains("ref ByRefTargetClass value", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("&", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders an <c>in</c>
    ///     parameter with the <c>in</c> keyword and the un-suffixed element type name.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_InParameter_RendersInKeywordAndPlainTypeName()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "Inspect");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Contains("in ByRefTargetClass value", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("&", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders a <c>ref</c>-returning
    ///     method with the <c>ref</c> keyword before the return type, rather than silently dropping it
    ///     now that <see cref="TypeNameSimplifier"/> unwraps <see cref="Mono.Cecil.ByReferenceType"/>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_RefReturningMethod_RendersRefKeywordBeforeReturnType()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "GetByRef");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Contains("ref ByRefTargetClass GetByRef", signature, StringComparison.Ordinal);
        Assert.DoesNotContain("&", signature, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.GetReturnRefKeyword"/> returns an empty string for
    ///     an ordinary by-value return type.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetReturnRefKeyword_ByValueReturn_ReturnsEmptyString()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "TryResolve");

        // Act
        var keyword = DotNetEmitter.GetReturnRefKeyword(method.MethodReturnType);

        // Assert
        Assert.Equal(string.Empty, keyword);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders an <c>in</c>
    ///     parameter of a virtual method — which the compiler wraps in a
    ///     <c>modreq(InAttribute)</c> custom modifier — with the <c>in</c> keyword and the plain
    ///     element type name, never the raw IL text (regression for issue #98).
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_VirtualInParameter_RendersInKeywordWithoutModifier()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "InParameterDevice");
        var method = type.Methods.Single(m => m.Name == "BeginContent");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public virtual void BeginContent(in InParameterEvent e)", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders a <c>ref readonly</c>
    ///     parameter of a virtual method with the <c>ref readonly</c> keyword pair and no custom modifier.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_VirtualRefReadonlyParameter_RendersRefReadonlyKeyword()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "InParameterDevice");
        var method = type.Methods.Single(m => m.Name == "Observe");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public virtual void Observe(ref readonly InParameterEvent e)", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders a <c>ref readonly</c>
    ///     return of a virtual method with the <c>ref readonly</c> keyword pair and no custom modifier.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_VirtualRefReadonlyReturn_RendersRefReadonlyKeyword()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "InParameterDevice");
        var method = type.Methods.Single(m => m.Name == "GetCurrent");

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public virtual ref readonly InParameterEvent GetCurrent()", signature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodDisplayName"/> (the overload heading and
    ///     anchor source) renders an <c>in</c> parameter of an interface member with the <c>in</c>
    ///     keyword and no custom-modifier text.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodDisplayName_InterfaceInParameter_RendersInKeywordWithoutModifier()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "IInParameterHandler");
        var method = type.Methods.Single(m => m.Name == "Handle");

        // Act
        var displayName = DotNetEmitter.BuildMethodDisplayName(method);

        // Assert
        Assert.Equal("Handle(in InParameterEvent)", displayName);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodId"/> encodes an <c>in</c> parameter of a
    ///     virtual method with the standard <c>@</c> by-reference marker and drops the
    ///     <c>modreq(InAttribute)</c> custom modifier, matching the member ID the compiler writes to
    ///     the XML documentation file (regression for issue #98).
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodId_VirtualInParameter_MatchesCompilerXmlDocId()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "InParameterDevice");
        var method = type.Methods.Single(m => m.Name == "BeginContent");

        // Act
        var id = DotNetEmitter.BuildMethodId(method);

        // Assert
        Assert.Equal("M:ApiMark.DotNet.Fixtures.InParameterDevice.BeginContent(ApiMark.DotNet.Fixtures.InParameterEvent@)", id);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMemberId"/> matches the member IDs the
    ///     compiler writes for members of generic types nested in generic types — including
    ///     parameters and conversion targets of constructed nested types, whose arguments the
    ///     compiler attaches to each type's own name (<c>Outer{`0}.Slot{`1}</c>) — so their
    ///     documentation is found.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMemberId_NestedGenericMembers_MatchCompilerXmlDocIds()
    {
        // Arrange: the member IDs the compiler wrote to the fixture's XML documentation file
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var compilerIds = System.Xml.Linq.XDocument.Load(FixturePaths.GetFixtureXmlDoc())
            .Descendants("member")
            .Select(m => (string?)m.Attribute("name"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var slot = assembly.MainModule.GetTypes().Single(t => t.FullName == "ApiMark.DotNet.Fixtures.CrefNestedHost`1/Slot`1");
        var cell = slot.NestedTypes.Single(t => t.Name == "Cell`1");
        var members = slot.Methods.Where(m => !m.IsConstructor && !m.IsGetter)
            .Cast<IMemberDefinition>()
            .Concat(slot.Properties)
            .Concat(cell.Methods.Where(m => !m.IsConstructor))
            .ToList();

        // Act
        var ids = members.Select(DotNetEmitter.BuildMemberId).ToList();

        // Assert: Put, Map, both conversions, CopyFrom, Attach, the indexer, Fill, and the
        // three-level conversion each have the compiler's ID
        Assert.Equal(9, ids.Count);
        Assert.All(ids, id => Assert.Contains(id, compilerIds));
        Assert.Contains(
            "M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.op_Implicit(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1})~`1",
            ids);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMemberId"/> matches the member IDs the
    ///     compiler writes for members taking an array (<c>Slot&lt;TInner&gt;[]</c>) and a reference
    ///     (<c>ref Slot&lt;TInner&gt;</c>) of a constructed nested generic type, keeping each type's own
    ///     arguments inside the array and by-reference suffixes (<c>Outer{`0}.Slot{`1}[]</c>,
    ///     <c>Outer{`0}.Slot{`1}@</c>).
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMemberId_NestedGenericArrayAndByRefParameters_MatchCompilerXmlDocIds()
    {
        // Arrange: the member IDs the compiler wrote to the fixture's XML documentation file
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var compilerIds = System.Xml.Linq.XDocument.Load(FixturePaths.GetFixtureXmlDoc())
            .Descendants("member")
            .Select(m => (string?)m.Attribute("name"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var rack = assembly.MainModule.GetTypes().Single(t => t.FullName == "ApiMark.DotNet.Fixtures.CrefNestedHost`1/Slot`1/Rack");
        var store = rack.Methods.Single(m => m.Name == "Store");
        var swap = rack.Methods.Single(m => m.Name == "Swap");

        // Act
        var storeId = DotNetEmitter.BuildMemberId(store);
        var swapId = DotNetEmitter.BuildMemberId(swap);

        // Assert: each ID is the compiler's, with the array and by-reference suffixes after the
        // per-segment arguments
        Assert.Equal(
            "M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Rack.Store(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1}[])",
            storeId);
        Assert.Equal(
            "M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Rack.Swap(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1}@)",
            swapId);
        Assert.Contains(storeId, compilerIds);
        Assert.Contains(swapId, compilerIds);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMemberId"/> names a static constructor
    ///     <c>#cctor</c>, as the compiler writes it, so the constructor's authored summary is found
    ///     under the ID. A regression guard for the explicit <c>.cctor</c> mapping in
    ///     <see cref="DotNetEmitter.GetXmlDocConstructorName"/>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMemberId_StaticConstructor_MatchesCompilerXmlDocId()
    {
        // Arrange: the member IDs the compiler wrote to the fixture's XML documentation file
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var compilerIds = System.Xml.Linq.XDocument.Load(FixturePaths.GetFixtureXmlDoc())
            .Descendants("member")
            .Select(m => (string?)m.Attribute("name"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());
        var staticConstructor = assembly.MainModule.Types.Single(t => t.Name == "StaticFixtureClass").Methods
            .Single(m => m.Name == DotNetEmitter.StaticConstructorMethodName);

        // Act
        var id = DotNetEmitter.BuildMemberId(staticConstructor);

        // Assert: the compiler's ID, under which the authored summary is found
        Assert.Equal("M:ApiMark.DotNet.Fixtures.StaticFixtureClass.#cctor", id);
        Assert.Contains(id, compilerIds);
        Assert.Equal("Initializes the fixture label.", xmlDocs.GetSummary(id));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodSignature"/> renders the <c>new</c> modifier on
    ///     non-virtual <c>in</c> and <c>ref readonly</c> methods that hide virtual base methods, even though
    ///     only the base parameters carry the <c>modreq(InAttribute)</c> custom modifier.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_HidingInAndRefReadonlyMethods_RendersNewModifier()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "InParameterHidingDevice");
        var beginContent = type.Methods.Single(m => m.Name == "BeginContent");
        var observe = type.Methods.Single(m => m.Name == "Observe");

        // Act
        var beginContentSignature = DotNetEmitter.BuildMethodSignature(beginContent, "ApiMark.DotNet.Fixtures");
        var observeSignature = DotNetEmitter.BuildMethodSignature(observe, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public new void BeginContent(in InParameterEvent e)", beginContentSignature);
        Assert.Equal("public new void Observe(ref readonly InParameterEvent e)", observeSignature);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.CollectInheritedMembers"/> does not list virtual base
    ///     methods with <c>in</c>/<c>ref readonly</c> parameters as inherited when the derived type hides
    ///     them with non-virtual methods of the same C# signature, while still listing the base members
    ///     the derived type does not hide.
    /// </summary>
    [Fact]
    public void DotNetEmitter_CollectInheritedMembers_HiddenInParameterMethods_AreNotListed()
    {
        // Arrange
        var emitter = (DotNetEmitter)new DotNetGenerator(BuildOptions()).Parse(new InMemoryContext());
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "InParameterHidingDevice");

        // Act
        var inheritedNames = emitter.CollectInheritedMembers(type)
            .SelectMany(g => g.Members)
            .Select(m => m.Name)
            .ToList();

        // Assert: the hidden callbacks are gone; the unhidden GetCurrent remains
        Assert.DoesNotContain("BeginContent", inheritedNames);
        Assert.DoesNotContain("Observe", inheritedNames);
        Assert.Contains("GetCurrent", inheritedNames);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsCompilerGenerated(TypeDefinition)"/> treats a
    ///     top-level type carrying <c>CompilerGeneratedAttribute</c> as compiler-generated.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsCompilerGenerated_TypeWithCompilerGeneratedAttribute_ReturnsTrue()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "CompilerGeneratedMarkedClass");

        // Act
        var result = DotNetEmitter.IsCompilerGenerated(type);

        // Assert
        Assert.True(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsCompilerGenerated(TypeDefinition)"/> treats the
    ///     Test SDK's global-namespace <c>AutoGeneratedProgram</c> entry-point class as generated,
    ///     even though it carries neither <c>CompilerGeneratedAttribute</c> nor
    ///     <c>GeneratedCodeAttribute</c> (regression for issue #113).
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsCompilerGenerated_TestSdkAutoGeneratedProgramEntryPoint_ReturnsTrue()
    {
        // Arrange: an executable module whose entry point is the Test SDK's AutoGeneratedProgram
        using var module = EntryPointModuleBuilder.Create(string.Empty, "AutoGeneratedProgram");
        var type = module.Types.Single(t => t.Name == "AutoGeneratedProgram");

        // Act
        var result = DotNetEmitter.IsCompilerGenerated(type);

        // Assert
        Assert.True(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsCompilerGenerated(TypeDefinition)"/> treats an
    ///     entry-point type carrying <c>GeneratedCodeAttribute</c> as generated.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsCompilerGenerated_GeneratedCodeEntryPoint_ReturnsTrue()
    {
        // Arrange: an executable module whose entry-point type is marked as tool-generated
        using var module = EntryPointModuleBuilder.Create("Sample.App", "GeneratedEntryPoint", markGeneratedCode: true);
        var type = module.Types.Single(t => t.Name == "GeneratedEntryPoint");

        // Act
        var result = DotNetEmitter.IsCompilerGenerated(type);

        // Assert
        Assert.True(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsCompilerGenerated(TypeDefinition)"/> does not treat
    ///     a developer's own, unmarked <c>Program</c> entry-point class as generated — the entry-point
    ///     rule must not hide ordinary user types.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsCompilerGenerated_UserProgramEntryPoint_ReturnsFalse()
    {
        // Arrange: an executable module whose entry point is an ordinary global-namespace Program
        using var module = EntryPointModuleBuilder.Create(string.Empty, "Program");
        var type = module.Types.Single(t => t.Name == "Program");

        // Act
        var result = DotNetEmitter.IsCompilerGenerated(type);

        // Assert
        Assert.False(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsCompilerGenerated(TypeDefinition)"/> does not treat
    ///     a type named <c>AutoGeneratedProgram</c> as generated when it does not hold the module entry
    ///     point (for example in a library), so the name alone never hides a user type.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsCompilerGenerated_AutoGeneratedProgramWithoutEntryPoint_ReturnsFalse()
    {
        // Arrange: the same shape as the Test SDK program, but the module has no entry point
        using var module = EntryPointModuleBuilder.Create(string.Empty, "AutoGeneratedProgram", setEntryPoint: false);
        var type = module.Types.Single(t => t.Name == "AutoGeneratedProgram");

        // Act
        var result = DotNetEmitter.IsCompilerGenerated(type);

        // Assert
        Assert.False(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildMethodDisplayName"/> includes the <c>out</c>
    ///     keyword for a byref parameter in the overload heading text.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodDisplayName_OutParameter_IncludesOutKeyword()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "TryResolve");

        // Act
        var displayName = DotNetEmitter.BuildMethodDisplayName(method);

        // Assert
        Assert.Equal("TryResolve(string, out ByRefTargetClass)", displayName);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.GetRefKindKeyword"/> returns an empty string for
    ///     an ordinary by-value parameter.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetRefKindKeyword_ByValueParameter_ReturnsEmptyString()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "ByRefParameterClass");
        var method = type.Methods.Single(m => m.Name == "TryResolve");
        var nameParam = method.Parameters.Single(p => p.Name == "name");

        // Act
        var keyword = DotNetEmitter.GetRefKindKeyword(nameParam);

        // Assert
        Assert.Equal(string.Empty, keyword);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsNamespaceDocCarrier"/> returns
    ///     <see langword="true"/> for the <c>NamespaceDoc</c> carrier class in the fixture assembly.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsNamespaceDocCarrier_NamespaceDocClass_ReturnsTrue()
    {
        // Arrange: load all types including internal ones from the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "NamespaceDoc");

        // Act
        var result = DotNetEmitter.IsNamespaceDocCarrier(type);

        // Assert
        Assert.True(result, "NamespaceDoc internal static class must be recognized as a carrier.");
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsNamespaceDocCarrier"/> returns
    ///     <see langword="false"/> for a regular (non-carrier) class.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsNamespaceDocCarrier_RegularClass_ReturnsFalse()
    {
        // Arrange: SampleClass is a regular public class, not a NamespaceDoc carrier
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");

        // Act
        var result = DotNetEmitter.IsNamespaceDocCarrier(type);

        // Assert
        Assert.False(result, "A regular public class must not be recognized as a NamespaceDoc carrier.");
    }

    /// <summary>Validates that <see cref="DotNetEmitter.BuildPropertyAccessors"/> emits <c>init;</c> for init-only setters.</summary>
    [Fact]
    public void DotNetEmitter_BuildPropertyAccessors_InitOnlySetter_EmitsInit()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "InitPropertyClass");
        var prop = type.Properties.Single(p => p.Name == "InitOnlyProperty");

        // Act
        var result = DotNetEmitter.BuildPropertyAccessors(prop);

        // Assert
        Assert.Contains("init", result, StringComparison.Ordinal);
        Assert.DoesNotContain("set", result, StringComparison.Ordinal);
    }

    /// <summary>Validates that <see cref="DotNetEmitter.BuildPropertyAccessors"/> does not prefix accessors when they share the property's declared accessibility.</summary>
    [Fact]
    public void DotNetEmitter_BuildPropertyAccessors_ProtectedProperty_DoesNotPrefixAccessors()
    {
        // Arrange: load ProtectedProperty from AbstractFixtureClass in the fixture assembly
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.First(t => t.Name == "AbstractFixtureClass");
        var prop = type.Properties.Single(p => p.Name == "ProtectedProperty");

        // Act
        var result = DotNetEmitter.BuildPropertyAccessors(prop);

        // Assert: both accessors share the property's protected accessibility — no prefix should be emitted
        Assert.Equal("get; set;", result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.BuildPropertyAccessors"/> uses the most permissive accessor
    ///     to derive the property-level accessibility keyword when getter and setter have different levels.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildPropertyAccessors_AsymmetricGetSet_UsesMostPermissiveAccessibility()
    {
        // Arrange: load AsymmetricProperty from AsymmetricAccessorClass; getter is protected, setter is public.
        // The most permissive accessor is the setter (public), so the property-level keyword must be "public"
        // and only the getter should receive an explicit "protected " prefix.
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "AsymmetricAccessorClass");
        var prop = type.Properties.Single(p => p.Name == "AsymmetricProperty");

        // Act
        var result = DotNetEmitter.BuildPropertyAccessors(prop);

        // Assert: getter must be prefixed with its restricted accessibility; setter must have no prefix
        Assert.Equal("protected get; set;", result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.GetVisibleNestedTypes"/> excludes compiler-generated
    ///     nested types (cached-lambda classes, closures, etc.) even at <see cref="ApiVisibility.All"/>,
    ///     where they would otherwise be included because they are private/internal and carry no
    ///     meaningful documentation, and their names (e.g. <c>&lt;&gt;c</c>) are invalid Windows file names.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetVisibleNestedTypes_AllVisibility_ExcludesCompilerGeneratedTypes()
    {
        // Arrange
        var options = BuildOptions();
        options.Visibility = ApiVisibility.All;
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "CompilerGeneratedNestedClass");

        // Sanity check: the compiler did synthesize at least one nested type for the lambdas
        Assert.NotEmpty(type.NestedTypes);

        // Act
        var visibleNestedTypes = emitter.GetVisibleNestedTypes(type).ToList();

        // Assert: none of the synthesized nested types (whose names start with '<') are visible
        Assert.Empty(visibleNestedTypes);
        Assert.DoesNotContain(visibleNestedTypes, t => t.Name.Contains('<', StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.GetVisibleMembers"/> excludes a record's
    ///     compiler-synthesized <c>EqualityContract</c> property — for a sealed record (private,
    ///     visible only at <see cref="ApiVisibility.All"/>), a non-sealed record (protected
    ///     virtual, visible at <see cref="ApiVisibility.PublicAndProtected"/>), and a derived
    ///     record (protected override) — while still including the record's genuine,
    ///     user-declared positional property, and still flagging a hand-written, non-compiler-
    ///     generated property that happens to share the <c>EqualityContract</c> name.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetVisibleMembers_AllVisibility_ExcludesRecordEqualityContract()
    {
        // Arrange
        var options = BuildOptions();
        options.Visibility = ApiVisibility.All;
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());

        var sealedRecord = assembly.MainModule.Types.Single(t => t.Name == "SealedRecordClass");
        var baseRecord = assembly.MainModule.Types.Single(t => t.Name == "BaseRecordClass");
        var derivedRecord = assembly.MainModule.Types.Single(t => t.Name == "DerivedRecordClass");
        var handWritten = assembly.MainModule.Types.Single(t => t.Name == "HandWrittenEqualityContractClass");

        // Act
        var sealedMembers = emitter.GetVisibleMembers(sealedRecord).ToList();
        var baseMembers = emitter.GetVisibleMembers(baseRecord).ToList();
        var derivedMembers = emitter.GetVisibleMembers(derivedRecord).ToList();
        var handWrittenMembers = emitter.GetVisibleMembers(handWritten).ToList();

        // Assert: EqualityContract is excluded for every record shape...
        Assert.DoesNotContain(sealedMembers, m => m.Name == "EqualityContract");
        Assert.DoesNotContain(baseMembers, m => m.Name == "EqualityContract");
        Assert.DoesNotContain(derivedMembers, m => m.Name == "EqualityContract");

        // ...but the records' genuine positional properties are still visible...
        Assert.Contains(sealedMembers, m => m.Name == "Name");
        Assert.Contains(baseMembers, m => m.Name == "Name");
        Assert.Contains(derivedMembers, m => m.Name == "Extra");

        // ...and a hand-written, non-compiler-generated EqualityContract property is still reported
        Assert.Contains(handWrittenMembers, m => m.Name == "EqualityContract");
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.GetVisibleMembers"/> excludes a field-like
    ///     event's compiler-generated backing field — which shares the event's exact name (no
    ///     angle brackets) and is only distinguishable via <c>CompilerGeneratedAttribute</c> —
    ///     while still including the event itself.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetVisibleMembers_AllVisibility_ExcludesFieldLikeEventBackingField()
    {
        // Arrange
        var options = BuildOptions();
        options.Visibility = ApiVisibility.All;
        var emitter = (DotNetEmitter)new DotNetGenerator(options).Parse(new InMemoryContext());
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "FieldLikeEventClass");

        // Act
        var members = emitter.GetVisibleMembers(type).ToList();

        // Assert: the backing field (a FieldDefinition named "Updated") is excluded...
        Assert.DoesNotContain(members, m => m is FieldDefinition && m.Name == "Updated");

        // ...but the event itself (an EventDefinition named "Updated") is still visible
        Assert.Contains(members, m => m is EventDefinition && m.Name == "Updated");
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> correctly
    ///     distinguishes compiler-synthesized implicit default constructors — including ones on
    ///     types with property initializers, which contribute their own debug sequence points —
    ///     from genuine explicit constructors, including one whose single source statement stores
    ///     more than one field under a single sequence point (a tuple-deconstruction assignment).
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsImplicitDefaultConstructor_DistinguishesImplicitFromExplicit()
    {
        // Arrange — load with debug symbols so the sequence-point heuristic has data to work with
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll(), new ReaderParameters
        {
            ReadSymbols = true,
            SymbolReaderProvider = new DefaultSymbolReaderProvider(false),
        });

        var implicitNoInitializers = assembly.MainModule.Types
            .Single(t => t.Name == "ExcludedSampleClass")
            .Methods.Single(m => m.IsConstructor);
        var implicitWithInitializers = assembly.MainModule.Types
            .Single(t => t.Name == "ImplicitDefaultConstructorClass")
            .Methods.Single(m => m.IsConstructor);
        var explicitWithParameter = assembly.MainModule.Types
            .Single(t => t.Name == "OuterClass")
            .Methods.Single(m => m.IsConstructor);
        var explicitEmptyParameterless = assembly.MainModule.Types
            .Single(t => t.Name == "ExplicitEmptyConstructorClass")
            .Methods.Single(m => m.IsConstructor);
        var explicitExpressionBodied = assembly.MainModule.Types
            .Single(t => t.Name == "ExpressionBodiedConstructorClass")
            .Methods.Single(m => m.IsConstructor);
        var explicitTupleDeconstruction = assembly.MainModule.Types
            .Single(t => t.Name == "TupleDeconstructionConstructorClass")
            .Methods.Single(m => m.IsConstructor);
        var explicitExternalProtectedFieldStore = assembly.MainModule.Types
            .Single(t => t.Name == "ExternalProtectedFieldConstructorClass")
            .Methods.Single(m => m.IsConstructor);
        var implicitRecord = assembly.MainModule.Types
            .Single(t => t.Name == "ImplicitDefaultConstructorRecord")
            .Methods.Single(m => m.IsConstructor && !m.IsStatic && !m.HasParameters);
        var implicitAbstractProtected = assembly.MainModule.Types
            .Single(t => t.Name == "ImplicitDefaultConstructorBase")
            .Methods.Single(m => m.IsConstructor);
        var implicitGeneric = assembly.MainModule.Types
            .Single(t => t.Name == "ImplicitDefaultConstructorGeneric`1")
            .Methods.Single(m => m.IsConstructor);

        // Act / Assert
        Assert.True(DotNetEmitter.IsImplicitDefaultConstructor(implicitNoInitializers));
        Assert.True(DotNetEmitter.IsImplicitDefaultConstructor(implicitWithInitializers));
        Assert.True(DotNetEmitter.IsImplicitDefaultConstructor(implicitRecord));
        Assert.True(DotNetEmitter.IsImplicitDefaultConstructor(implicitAbstractProtected));
        Assert.True(implicitAbstractProtected.IsFamily);
        Assert.True(DotNetEmitter.IsImplicitDefaultConstructor(implicitGeneric));
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(explicitWithParameter));
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(explicitEmptyParameterless));
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(explicitExpressionBodied));
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(explicitTupleDeconstruction));
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(explicitExternalProtectedFieldStore));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> does not throw
    ///     when a constructor stores a field whose declaring-type reference points at an assembly
    ///     that cannot be resolved anywhere — reproducing the scenario reported against an earlier
    ///     revision of this heuristic, where <c>FieldReference.DeclaringType.Resolve()</c> could
    ///     raise <see cref="AssemblyResolutionException"/> and abort documentation-coverage
    ///     checking. A genuinely nonexistent assembly reference (rather than a real external
    ///     fixture assembly) is used so the test is not masked by the host process's own
    ///     dependency-probing, which can resolve real fixture assemblies regardless of the
    ///     directory the inspected module was loaded from.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsImplicitDefaultConstructor_UnresolvableExternalFieldDoesNotThrow()
    {
        // Arrange — load a real fixture constructor (with genuine debug symbols already attached),
        // then splice in an extra `stfld` targeting a field declared on a fabricated type from an
        // assembly that does not exist anywhere on disk or in the process's dependency graph.
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll(), new ReaderParameters
        {
            ReadSymbols = true,
            SymbolReaderProvider = new DefaultSymbolReaderProvider(false),
        });

        var module = assembly.MainModule;
        var constructor = module.Types
            .Single(t => t.Name == "ExplicitEmptyConstructorClass")
            .Methods.Single(m => m.IsConstructor);

        var fakeAssembly = new AssemblyNameReference("ApiMark.NonExistent.Fake.Assembly", new Version(1, 0, 0, 0));
        var fakeDeclaringType = new TypeReference("ApiMark.NonExistent.Fake", "ExternalBase", module, fakeAssembly);
        var fakeField = new FieldReference("FakeField", module.TypeSystem.Int32, fakeDeclaringType);

        var il = constructor.Body.GetILProcessor();
        var firstInstruction = constructor.Body.Instructions[0];
        il.InsertBefore(firstInstruction, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(firstInstruction, il.Create(OpCodes.Ldc_I4_1));
        il.InsertBefore(firstInstruction, il.Create(OpCodes.Stfld, fakeField));

        // Sanity check: the fabricated declaring type truly cannot be resolved.
        Assert.Throws<AssemblyResolutionException>(() => fakeDeclaringType.Resolve());

        // Act
        var exception = Record.Exception(() => DotNetEmitter.IsImplicitDefaultConstructor(constructor));

        // Assert: no exception, and the explicit constructor is correctly not classified as implicit
        Assert.Null(exception);
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(constructor));
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> never classifies
    ///     a bodyless constructor as the compiler-synthesized implicit default constructor, since a
    ///     genuine implicit default constructor always has an IL body.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsImplicitDefaultConstructor_BodylessConstructor_ReturnsFalse()
    {
        // Arrange — load a real explicit constructor (with genuine debug symbols), then flip its
        // implementation attributes to InternalCall, which Mono.Cecil treats as evidence of no IL
        // body (mirroring a metadata-only/reference-assembly stub or an extern-declared method).
        // This leaves it with zero sequence points, which previously caused it to be misclassified
        // as the implicit default constructor.
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll(), new ReaderParameters
        {
            ReadSymbols = true,
            SymbolReaderProvider = new DefaultSymbolReaderProvider(false),
        });

        var constructor = assembly.MainModule.Types
            .Single(t => t.Name == "ExplicitEmptyConstructorClass")
            .Methods.Single(m => m.IsConstructor);

        constructor.ImplAttributes |= MethodImplAttributes.InternalCall;

        // Sanity check: the constructor is now reported as bodyless with no sequence points.
        Assert.False(constructor.HasBody);
        Assert.Empty(constructor.DebugInformation?.SequencePoints ?? []);

        // Act / Assert
        Assert.False(DotNetEmitter.IsImplicitDefaultConstructor(constructor));
    }

    /// <summary>
    ///     Reads the fixture assembly with its debug symbols, as <c>DotNetGenerator</c> does, so the
    ///     sequence-point detection in <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> has
    ///     data to work with.
    /// </summary>
    /// <returns>A freshly read fixture assembly; the caller disposes it.</returns>
    private static AssemblyDefinition ReadFixtureWithSymbols() =>
        AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll(), new ReaderParameters
        {
            ReadSymbols = true,
            SymbolReaderProvider = new DefaultSymbolReaderProvider(false),
        });

    /// <summary>Returns the instance parameterless constructor of a fixture type.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="typeName">The metadata name of a top-level fixture type, e.g. <c>Foo`1</c>.</param>
    /// <returns>The single instance parameterless constructor of the type.</returns>
    private static MethodDefinition GetParameterlessConstructor(AssemblyDefinition assembly, string typeName) =>
        assembly.MainModule.Types
            .Single(t => t.Name == typeName)
            .Methods.Single(m => m.IsConstructor && !m.IsStatic && !m.HasParameters);

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> recognizes the
    ///     compiler-synthesized constructor whatever expressions the type's field and property
    ///     initializers use: <c>switch</c> expressions (whose arms emit nested sequence points),
    ///     lambdas, <c>?:</c>, <c>??</c>, collection expressions, a partial class whose initializers
    ///     live in two files, a record, an abstract generic class, initializers under
    ///     <c>#line hidden</c> next to a visible one, a class wholly under <c>#line hidden</c>, and
    ///     an initializer whose object initializer sets a field of another instance of the type.
    /// </summary>
    /// <param name="typeName">The metadata name of the fixture type.</param>
    [Theory]
    [InlineData("ImplicitDefaultConstructorSwitchClass")]
    [InlineData("ImplicitDefaultConstructorExpressionsClass")]
    [InlineData("ImplicitDefaultConstructorPartialClass")]
    [InlineData("ImplicitDefaultConstructorSwitchRecord")]
    [InlineData("ImplicitDefaultConstructorSwitchBase`1")]
    [InlineData("ImplicitDefaultConstructorHiddenInitializersClass")]
    [InlineData("ImplicitDefaultConstructorHiddenClass")]
    [InlineData("ImplicitDefaultConstructorSelfInitializerClass")]
    public void DotNetEmitter_IsImplicitDefaultConstructor_InitializerExpressions_ReturnsTrue(string typeName)
    {
        // Arrange
        using var assembly = ReadFixtureWithSymbols();
        var constructor = GetParameterlessConstructor(assembly, typeName);

        // Act
        var result = DotNetEmitter.IsImplicitDefaultConstructor(constructor);

        // Assert
        Assert.True(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> never accepts a
    ///     parameterless constructor written in source, even when the type's initializers use
    ///     <c>switch</c> expressions or lambdas: an empty body, a <c>switch</c> expression body,
    ///     <c>: base()</c>, <c>: this(...)</c>, a partial class with the constructor in another file,
    ///     a constructor wholly under <c>#line hidden</c> after a visible initializer, a constructor
    ///     whose signature alone is under <c>#line hidden</c> and whose body stores a field (with
    ///     and without initializers), a hidden <c>: this(...)</c> constructor in a type without
    ///     initializers, a parameterless primary constructor, and a struct's expression-bodied
    ///     constructor that assigns one field.
    /// </summary>
    /// <param name="typeName">The metadata name of the fixture type.</param>
    [Theory]
    [InlineData("ExplicitConstructorWithSwitchInitializersClass")]
    [InlineData("ExplicitSwitchBodiedConstructorClass")]
    [InlineData("ExplicitBaseCallConstructorClass")]
    [InlineData("ExplicitThisCallConstructorClass")]
    [InlineData("ExplicitPartialConstructorClass")]
    [InlineData("ExplicitHiddenLineConstructorClass")]
    [InlineData("ExplicitHiddenSignatureConstructorClass")]
    [InlineData("ExplicitHiddenSignatureNoInitializersClass")]
    [InlineData("ExplicitHiddenThisCallConstructorClass")]
    [InlineData("ParameterlessPrimaryConstructorClass")]
    [InlineData("ExpressionBodiedConstructorStruct")]
    public void DotNetEmitter_IsImplicitDefaultConstructor_HandWrittenConstructors_ReturnsFalse(string typeName)
    {
        // Arrange
        using var assembly = ReadFixtureWithSymbols();
        var constructor = GetParameterlessConstructor(assembly, typeName);

        // Act
        var result = DotNetEmitter.IsImplicitDefaultConstructor(constructor);

        // Assert
        Assert.False(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> counts an
    ///     initializer that writes through the field's address (<c>ldflda</c> then <c>initobj</c>,
    ///     the shape a Debug build emits for <c>= default</c> on a generic or struct-typed field) as
    ///     the initializer's store. The IL is rewritten in place so the test is deterministic in
    ///     every build configuration.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsImplicitDefaultConstructor_InitializerStoringThroughFieldAddress_ReturnsTrue()
    {
        // Arrange: turn `ldc.i4 8080; stfld <Port>k__BackingField` into
        // `ldflda <Port>k__BackingField; initobj int`, keeping offsets and sequence points
        using var assembly = ReadFixtureWithSymbols();
        var constructor = GetParameterlessConstructor(assembly, "ImplicitDefaultConstructorClass");
        var store = constructor.Body.Instructions.Single(i =>
            i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "<Port>k__BackingField" });
        var load = store.Previous;
        load.OpCode = OpCodes.Ldflda;
        load.Operand = store.Operand;
        store.OpCode = OpCodes.Initobj;
        store.Operand = assembly.MainModule.TypeSystem.Int32;

        // Act
        var result = DotNetEmitter.IsImplicitDefaultConstructor(constructor);

        // Assert
        Assert.True(result);
    }

    /// <summary>
    ///     Validates that <see cref="DotNetEmitter.IsImplicitDefaultConstructor"/> rejects a
    ///     constructor whose sequence points are all hidden: with no visible point there is nothing
    ///     to map to initializers, and only a constructor with no sequence points at all may be the
    ///     implicit one.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsImplicitDefaultConstructor_OnlyHiddenSequencePoints_ReturnsFalse()
    {
        // Arrange: mark every sequence point of an explicit empty constructor as hidden
        const int HiddenLine = 0xfeefee;
        using var assembly = ReadFixtureWithSymbols();
        var constructor = GetParameterlessConstructor(assembly, "ExplicitEmptyConstructorClass");
        var points = constructor.DebugInformation.SequencePoints;
        foreach (var point in points)
        {
            point.StartLine = HiddenLine;
            point.EndLine = HiddenLine;
        }

        // Sanity check: the constructor still has sequence points, and all are hidden
        Assert.NotEmpty(points);
        Assert.All(points, point => Assert.True(point.IsHidden));

        // Act
        var result = DotNetEmitter.IsImplicitDefaultConstructor(constructor);

        // Assert
        Assert.False(result);
    }

    /// <summary>Validates that optional parameter default values are rendered in method signatures.</summary>
    /// <param name="methodName">The fixture method name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("ToJson", "public string ToJson(bool indented = true)")]
    [InlineData("Format", "public string Format(string format = \"N0\")")]
    [InlineData("Name", "public string Name(string name = null)")]
    [InlineData("Origin", "public int Origin(DefaultValuePoint point = default)")]
    [InlineData("Mode", "public DefaultValueMode Mode(DefaultValueMode mode = DefaultValueMode.Slow)")]
    [InlineData("Optional", "public int Optional(int value = default)")]
    [InlineData("Explicit", "public int Explicit(int value = 7)")]
    [InlineData("Rate", "public decimal Rate(decimal rate = 1.5m)")]
    [InlineData("Count", "public int? Count(int? count = null)")]
    [InlineData("Separate", "public char Separate(char separator = ',', long limit = 42L)")]
    public void DotNetEmitter_BuildMethodSignature_DefaultValues_RendersDefaults(string methodName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "DefaultValueClass");
        var method = type.Methods.Single(m => m.Name == methodName);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that display names and file names are unchanged by default values.</summary>
    [Fact]
    public void DotNetEmitter_BuildMethodDisplayName_DefaultValues_DoesNotIncludeDefaults()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "DefaultValueClass");
        var method = type.Methods.Single(m => m.Name == "ToJson");

        // Act
        var displayName = DotNetEmitter.BuildMethodDisplayName(method);
        var fileName = DotNetEmitter.BuildMethodFileName(method, type);

        // Assert
        Assert.Equal("ToJson(bool)", displayName);
        Assert.Equal("ToJson", fileName);
    }

    /// <summary>Validates the additional default value shapes: DateTimeConstant, unnamed enum, nullable enum, and special doubles.</summary>
    /// <param name="methodName">The fixture method name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("When", "public DateTime When(DateTime when = new DateTime(630822816000000000))")]
    [InlineData("Unnamed", "public DefaultValueMode Unnamed(DefaultValueMode mode = (DefaultValueMode)5)")]
    [InlineData("NullableMode", "public DefaultValueMode? NullableMode(DefaultValueMode? mode = DefaultValueMode.Slow)")]
    [InlineData("Special", "public double Special(double a = double.NaN, double b = double.PositiveInfinity, double c = double.NegativeInfinity)")]
    [InlineData("SpecialFloat", "public float SpecialFloat(float a = float.NaN, float b = float.PositiveInfinity, float c = float.NegativeInfinity)")]
    [InlineData("Negative", "public decimal Negative(decimal rate = -0.25m)")]
    public void DotNetEmitter_BuildMethodSignature_ExtendedDefaultValues_RendersDefaults(string methodName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "DefaultValueExtendedClass");
        var method = type.Methods.Single(m => m.Name == methodName);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that NaN and infinite floating-point constants render as named members.</summary>
    [Fact]
    public void DotNetEmitter_FormatConstantValue_SpecialFloatingPointValues_RendersNamedMembers()
    {
        // Act / Assert
        Assert.Equal("double.NaN", DotNetEmitter.FormatConstantValue(double.NaN));
        Assert.Equal("double.PositiveInfinity", DotNetEmitter.FormatConstantValue(double.PositiveInfinity));
        Assert.Equal("double.NegativeInfinity", DotNetEmitter.FormatConstantValue(double.NegativeInfinity));
        Assert.Equal("float.NaN", DotNetEmitter.FormatConstantValue(float.NaN));
        Assert.Equal("float.PositiveInfinity", DotNetEmitter.FormatConstantValue(float.PositiveInfinity));
        Assert.Equal("float.NegativeInfinity", DotNetEmitter.FormatConstantValue(float.NegativeInfinity));
        Assert.Equal("1.5", DotNetEmitter.FormatConstantValue(1.5d));
    }

    /// <summary>Creates a synthetic optional parameter (no metadata constant) carrying the given attribute.</summary>
    /// <param name="module">The module used to create type references.</param>
    /// <param name="parameterType">The parameter type.</param>
    /// <param name="attributeNamespace">The attribute namespace.</param>
    /// <param name="attributeName">The attribute type name.</param>
    /// <param name="argumentTypes">The constructor parameter types.</param>
    /// <param name="arguments">The constructor arguments.</param>
    /// <returns>The synthetic parameter.</returns>
    private static ParameterDefinition CreateAttributedOptionalParameter(
        ModuleDefinition module,
        TypeReference parameterType,
        string attributeNamespace,
        string attributeName,
        TypeReference[] argumentTypes,
        object?[] arguments)
    {
        var attributeType = new TypeReference(attributeNamespace, attributeName, module, module.TypeSystem.CoreLibrary);
        var constructor = new MethodReference(".ctor", module.TypeSystem.Void, attributeType) { HasThis = true };
        foreach (var argumentType in argumentTypes)
        {
            constructor.Parameters.Add(new ParameterDefinition(argumentType));
        }

        var attribute = new CustomAttribute(constructor);
        for (var i = 0; i < arguments.Length; i++)
        {
            attribute.ConstructorArguments.Add(new CustomAttributeArgument(argumentTypes[i], arguments[i]));
        }

        var parameter = new ParameterDefinition("value", ParameterAttributes.Optional, parameterType);
        parameter.CustomAttributes.Add(attribute);
        return parameter;
    }

    /// <summary>Validates that a DefaultParameterValue attribute (direct and boxed argument forms) supplies the default.</summary>
    [Fact]
    public void DotNetEmitter_FormatParameterDefault_DefaultParameterValueAttribute_RendersValue()
    {
        // Arrange
        using var module = ModuleDefinition.CreateModule("Synthetic", ModuleKind.Dll);
        var direct = CreateAttributedOptionalParameter(
            module,
            module.TypeSystem.Int32,
            "System.Runtime.InteropServices",
            "DefaultParameterValueAttribute",
            [module.TypeSystem.Object],
            [42]);
        var boxed = CreateAttributedOptionalParameter(
            module,
            module.TypeSystem.String,
            "System.Runtime.InteropServices",
            "DefaultParameterValueAttribute",
            [module.TypeSystem.Object],
            [new CustomAttributeArgument(module.TypeSystem.String, "x")]);

        // Act / Assert
        Assert.Equal("42", DotNetEmitter.FormatParameterDefault(direct));
        Assert.Equal("\"x\"", DotNetEmitter.FormatParameterDefault(boxed));
    }

    /// <summary>Validates that DecimalConstant arguments are converted by bit pattern and never throw.</summary>
    [Fact]
    public void DotNetEmitter_FormatParameterDefault_DecimalConstantAttribute_HandlesSignedAndOutOfRangeArguments()
    {
        // Arrange
        using var module = ModuleDefinition.CreateModule("Synthetic", ModuleKind.Dll);
        var types = new[]
        {
            module.TypeSystem.Byte,
            module.TypeSystem.Byte,
            module.TypeSystem.UInt32,
            module.TypeSystem.UInt32,
            module.TypeSystem.UInt32,
        };
        var intTypes = new[]
        {
            module.TypeSystem.Byte,
            module.TypeSystem.Byte,
            module.TypeSystem.Int32,
            module.TypeSystem.Int32,
            module.TypeSystem.Int32,
        };
        const string attributeName = "DecimalConstantAttribute";
        const string attributeNamespace = "System.Runtime.CompilerServices";

        var negative = CreateAttributedOptionalParameter(
            module, module.TypeSystem.Object, attributeNamespace, attributeName, types, [(byte)2, (byte)1, 0u, 0u, 125u]);
        var signedBits = CreateAttributedOptionalParameter(
            module, module.TypeSystem.Object, attributeNamespace, attributeName, intTypes, [(byte)0, (byte)0, 0, 0, -1]);
        var invalidScale = CreateAttributedOptionalParameter(
            module, module.TypeSystem.Object, attributeNamespace, attributeName, types, [(byte)40, (byte)0, 0u, 0u, 1u]);

        // Act / Assert
        Assert.Equal("-1.25m", DotNetEmitter.FormatParameterDefault(negative));
        Assert.Equal("4294967295m", DotNetEmitter.FormatParameterDefault(signedBits));
        Assert.Equal("default", DotNetEmitter.FormatParameterDefault(invalidScale));
    }

    /// <summary>Validates that an operator parameter with a default value renders it in the operator signature.</summary>
    [Fact]
    public void DotNetEmitter_BuildOperatorSignature_ParameterWithDefault_RendersDefault()
    {
        // Arrange — C# cannot declare optional operator parameters, so patch the metadata of a fixture operator
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "OperatorsStruct");
        var method = type.Methods.Single(m => m.Name == "op_Addition");
        method.Parameters[1].Attributes |= ParameterAttributes.Optional | ParameterAttributes.HasDefault;
        method.Parameters[1].Constant = null;

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert — a null constant on a struct parameter is the compiler encoding of default(T)
        Assert.Equal(
            "public static OperatorsStruct operator +(OperatorsStruct left, OperatorsStruct right = default)",
            signature);
    }

    /// <summary>
    ///     Validates that every C# operator name maps to its C# operator syntax, including the
    ///     C# 11 checked operators (with the <c>checked</c> keyword) and unsigned right shift, and
    ///     the C# 14 compound-assignment, increment, and decrement operators.
    /// </summary>
    /// <param name="ilName">The operator method's metadata name.</param>
    /// <param name="expected">The expected C# operator syntax.</param>
    [Theory]
    [InlineData("op_Addition", "+")]
    [InlineData("op_UnaryNegation", "-")]
    [InlineData("op_Increment", "++")]
    [InlineData("op_RightShift", ">>")]
    [InlineData("op_UnsignedRightShift", ">>>")]
    [InlineData("op_CheckedAddition", "checked +")]
    [InlineData("op_CheckedSubtraction", "checked -")]
    [InlineData("op_CheckedMultiply", "checked *")]
    [InlineData("op_CheckedDivision", "checked /")]
    [InlineData("op_CheckedUnaryNegation", "checked -")]
    [InlineData("op_CheckedIncrement", "checked ++")]
    [InlineData("op_CheckedDecrement", "checked --")]
    [InlineData("op_AdditionAssignment", "+=")]
    [InlineData("op_SubtractionAssignment", "-=")]
    [InlineData("op_MultiplicationAssignment", "*=")]
    [InlineData("op_DivisionAssignment", "/=")]
    [InlineData("op_ModulusAssignment", "%=")]
    [InlineData("op_BitwiseAndAssignment", "&=")]
    [InlineData("op_BitwiseOrAssignment", "|=")]
    [InlineData("op_ExclusiveOrAssignment", "^=")]
    [InlineData("op_LeftShiftAssignment", "<<=")]
    [InlineData("op_RightShiftAssignment", ">>=")]
    [InlineData("op_UnsignedRightShiftAssignment", ">>>=")]
    [InlineData("op_IncrementAssignment", "++")]
    [InlineData("op_DecrementAssignment", "--")]
    [InlineData("op_CheckedAdditionAssignment", "checked +=")]
    [InlineData("op_CheckedSubtractionAssignment", "checked -=")]
    [InlineData("op_CheckedMultiplicationAssignment", "checked *=")]
    [InlineData("op_CheckedDivisionAssignment", "checked /=")]
    [InlineData("op_CheckedIncrementAssignment", "checked ++")]
    [InlineData("op_CheckedDecrementAssignment", "checked --")]
    public void DotNetEmitter_GetOperatorSymbol_CSharpOperatorName_ReturnsCSharpSymbol(string ilName, string expected)
    {
        // Act
        var symbol = DotNetEmitter.GetOperatorSymbol(ilName);

        // Assert
        Assert.Equal(expected, symbol);
    }

    /// <summary>
    ///     Validates that an operator name with no C# syntax (a Visual Basic-only operator or an
    ///     ordinary name) is returned unchanged, so callers can tell it apart from a C# operator.
    /// </summary>
    /// <param name="ilName">The method's metadata name.</param>
    [Theory]
    [InlineData("op_Concatenate")]
    [InlineData("op_Exponent")]
    [InlineData("op_Custom")]
    public void DotNetEmitter_GetOperatorSymbol_NonCSharpOperatorName_ReturnsName(string ilName)
    {
        // Act
        var symbol = DotNetEmitter.GetOperatorSymbol(ilName);

        // Assert
        Assert.Equal(ilName, symbol);
    }

    /// <summary>
    ///     Adds a synthetic C# 14 instance operator (compound assignment, or instance increment or
    ///     decrement) to the public <c>CompoundOperatorsClass</c> of the fixture module, creating that
    ///     class on first use.
    /// </summary>
    /// <remarks>
    ///     The fixture project cannot declare these operators (it targets C# 12 and
    ///     <c>netstandard2.0</c>), so the method is built in memory exactly as the compiler emits it:
    ///     a public, special-name, instance method returning <c>void</c>.
    /// </remarks>
    /// <param name="module">The fixture module to add the class to.</param>
    /// <param name="name">The operator's metadata name.</param>
    /// <param name="withValue">Whether the operator takes an <c>int value</c> operand (compound assignment).</param>
    /// <param name="extraAttributes">Additional method attributes (for example <c>Virtual | NewSlot</c>).</param>
    /// <returns>The added operator method.</returns>
    private static MethodDefinition AddInstanceOperator(
        ModuleDefinition module,
        string name,
        bool withValue,
        MethodAttributes extraAttributes = 0)
    {
        // One synthetic class holds every operator a test adds
        var type = module.Types.SingleOrDefault(t => t.Name == "CompoundOperatorsClass");
        if (type == null)
        {
            type = new TypeDefinition(
                "ApiMark.DotNet.Fixtures",
                "CompoundOperatorsClass",
                TypeAttributes.Public | TypeAttributes.Class,
                module.TypeSystem.Object);
            module.Types.Add(type);
        }

        // The operator as the compiler emits it: public, special-name, instance, returning void
        var method = new MethodDefinition(
            name,
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | extraAttributes,
            module.TypeSystem.Void);
        if (withValue)
        {
            method.Parameters.Add(new ParameterDefinition("value", ParameterAttributes.None, module.TypeSystem.Int32));
        }

        type.Methods.Add(method);
        return method;
    }

    /// <summary>
    ///     Validates that a C# 14 instance compound-assignment, increment, or decrement operator is
    ///     named by its C# operator syntax in its heading and display name rather than by its
    ///     metadata name.
    /// </summary>
    /// <param name="ilName">The operator's metadata name.</param>
    /// <param name="withValue">Whether the operator takes an operand.</param>
    /// <param name="expectedGroupName">The expected heading name.</param>
    /// <param name="expectedDisplayName">The expected overload display name.</param>
    [Theory]
    [InlineData("op_AdditionAssignment", true, "operator +=", "operator +=(int)")]
    [InlineData("op_SubtractionAssignment", true, "operator -=", "operator -=(int)")]
    [InlineData("op_MultiplicationAssignment", true, "operator *=", "operator *=(int)")]
    [InlineData("op_DivisionAssignment", true, "operator /=", "operator /=(int)")]
    [InlineData("op_ModulusAssignment", true, "operator %=", "operator %=(int)")]
    [InlineData("op_BitwiseAndAssignment", true, "operator &=", "operator &=(int)")]
    [InlineData("op_BitwiseOrAssignment", true, "operator |=", "operator |=(int)")]
    [InlineData("op_ExclusiveOrAssignment", true, "operator ^=", "operator ^=(int)")]
    [InlineData("op_LeftShiftAssignment", true, "operator <<=", "operator <<=(int)")]
    [InlineData("op_RightShiftAssignment", true, "operator >>=", "operator >>=(int)")]
    [InlineData("op_UnsignedRightShiftAssignment", true, "operator >>>=", "operator >>>=(int)")]
    [InlineData("op_IncrementAssignment", false, "operator ++", "operator ++()")]
    [InlineData("op_DecrementAssignment", false, "operator --", "operator --()")]
    [InlineData("op_CheckedAdditionAssignment", true, "operator checked +=", "operator checked +=(int)")]
    [InlineData("op_CheckedSubtractionAssignment", true, "operator checked -=", "operator checked -=(int)")]
    [InlineData("op_CheckedMultiplicationAssignment", true, "operator checked *=", "operator checked *=(int)")]
    [InlineData("op_CheckedDivisionAssignment", true, "operator checked /=", "operator checked /=(int)")]
    [InlineData("op_CheckedIncrementAssignment", false, "operator checked ++", "operator checked ++()")]
    [InlineData("op_CheckedDecrementAssignment", false, "operator checked --", "operator checked --()")]
    public void DotNetEmitter_GetMethodGroupName_CompoundAssignmentOperator_ReturnsCSharpOperatorName(
        string ilName,
        bool withValue,
        string expectedGroupName,
        string expectedDisplayName)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = AddInstanceOperator(assembly.MainModule, ilName, withValue);

        // Act
        var groupName = DotNetEmitter.GetMethodGroupName(method);
        var displayName = DotNetEmitter.BuildMethodDisplayName(method);

        // Assert
        Assert.Equal(expectedGroupName, groupName);
        Assert.Equal(expectedDisplayName, displayName);
    }

    /// <summary>
    ///     Validates that a C# 14 instance compound-assignment or increment operator signature is an
    ///     instance declaration: no <c>static</c> modifier, the method's own inheritance modifier
    ///     (none, <c>virtual</c>, <c>abstract</c>, <c>abstract override</c>, <c>override</c>, or
    ///     <c>sealed override</c>), and the C# operator syntax.
    /// </summary>
    /// <param name="ilName">The operator's metadata name.</param>
    /// <param name="withValue">Whether the operator takes an <c>int value</c> operand.</param>
    /// <param name="extraAttributes">The method attributes that encode the inheritance modifier.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("op_CheckedAdditionAssignment", true, (MethodAttributes)0, "public void operator checked +=(int value)")]
    [InlineData("op_IncrementAssignment", false, (MethodAttributes)0, "public void operator ++()")]
    [InlineData(
        "op_AdditionAssignment",
        true,
        MethodAttributes.Virtual | MethodAttributes.NewSlot,
        "public virtual void operator +=(int value)")]
    [InlineData(
        "op_AdditionAssignment",
        true,
        MethodAttributes.Virtual | MethodAttributes.Abstract | MethodAttributes.NewSlot,
        "public abstract void operator +=(int value)")]
    [InlineData(
        "op_AdditionAssignment",
        true,
        MethodAttributes.Virtual | MethodAttributes.Abstract,
        "public abstract override void operator +=(int value)")]
    [InlineData(
        "op_AdditionAssignment",
        true,
        MethodAttributes.Virtual,
        "public override void operator +=(int value)")]
    [InlineData(
        "op_AdditionAssignment",
        true,
        MethodAttributes.Virtual | MethodAttributes.Final,
        "public sealed override void operator +=(int value)")]
    [InlineData(
        "op_CheckedIncrementAssignment",
        false,
        MethodAttributes.Virtual,
        "public override void operator checked ++()")]
    public void DotNetEmitter_BuildMethodSignature_CompoundAssignmentOperator_RendersInstanceDeclaration(
        string ilName,
        bool withValue,
        MethodAttributes extraAttributes,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = AddInstanceOperator(assembly.MainModule, ilName, withValue, extraAttributes);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that the signatures of checked operators, a checked explicit conversion, and the
    ///     unsigned right shift operator use their C# declaration syntax.
    /// </summary>
    /// <param name="ilName">The operator's metadata name.</param>
    /// <param name="parameterCount">The operator's parameter count (tells unary and binary apart).</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("op_CheckedAddition", 2, "public static CheckedOperatorsStruct operator checked +(CheckedOperatorsStruct left, CheckedOperatorsStruct right)")]
    [InlineData("op_CheckedSubtraction", 2, "public static CheckedOperatorsStruct operator checked -(CheckedOperatorsStruct left, CheckedOperatorsStruct right)")]
    [InlineData("op_CheckedUnaryNegation", 1, "public static CheckedOperatorsStruct operator checked -(CheckedOperatorsStruct value)")]
    [InlineData("op_CheckedIncrement", 1, "public static CheckedOperatorsStruct operator checked ++(CheckedOperatorsStruct value)")]
    [InlineData("op_CheckedDecrement", 1, "public static CheckedOperatorsStruct operator checked --(CheckedOperatorsStruct value)")]
    [InlineData("op_CheckedExplicit", 1, "public static explicit operator checked byte(CheckedOperatorsStruct value)")]
    [InlineData("op_Explicit", 1, "public static explicit operator byte(CheckedOperatorsStruct value)")]
    [InlineData("op_UnsignedRightShift", 2, "public static CheckedOperatorsStruct operator >>>(CheckedOperatorsStruct value, int count)")]
    public void DotNetEmitter_BuildMethodSignature_CheckedOperators_RenderCheckedKeyword(string ilName, int parameterCount, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = assembly.MainModule.Types.Single(t => t.Name == "CheckedOperatorsStruct").Methods
            .Single(m => m.Name == ilName && m.Parameters.Count == parameterCount);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that a checked explicit conversion's member ID carries the <c>~TargetType</c>
    ///     suffix the compiler writes, so its XML documentation is found.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMemberId_CheckedExplicitConversion_AppendsReturnType()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = assembly.MainModule.Types.Single(t => t.Name == "CheckedOperatorsStruct").Methods
            .Single(m => m.Name == "op_CheckedExplicit");
        var xmlDocs = new XmlDocReader(FixturePaths.GetFixtureXmlDoc());

        // Act
        var id = DotNetEmitter.BuildMemberId(method);

        // Assert: the ID matches the compiler-written ID, which carries the authored summary
        Assert.Equal(
            "M:ApiMark.DotNet.Fixtures.CheckedOperatorsStruct.op_CheckedExplicit(ApiMark.DotNet.Fixtures.CheckedOperatorsStruct)~System.Byte",
            id);
        Assert.Equal("Narrows an instance to a byte with overflow checking.", xmlDocs.GetSummary(id));
    }

    /// <summary>Validates the <c>notnull</c> constraint is rendered alongside other generic constraints.</summary>
    /// <param name="methodName">The fixture method name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("Keep", "public void Keep<T>(T value) where T : notnull")]
    [InlineData("Make", "public T Make<T>() where T : notnull, new()")]
    [InlineData("Allow", "public void Allow<T>(T value)")]
    public void DotNetEmitter_BuildMethodSignature_NotNullConstraint_RendersNotNull(string methodName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "DefaultValueExtendedClass");
        var method = type.Methods.Single(m => m.Name == methodName);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that nullable reference annotations are rendered at each type position of every member kind.</summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="memberName">The member name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("NullabilityDiagramElement", "Subtitle", "public string? Subtitle { get; set; }")]
    [InlineData("NullabilityDiagramElement", "Title", "public string Title { get; set; }")]
    [InlineData("NullabilityDiagramElement", "StyleFunc", "public Func<NullWire, NullWireStyle?>? StyleFunc { get; set; }")]
    [InlineData("NullabilityDiagramElement", "NonNullStyleFunc", "public Func<NullWire, NullWireStyle?> NonNullStyleFunc { get; set; }")]
    [InlineData("NullabilityDiagramElement", "NullableElements", "public string?[] NullableElements { get; set; }")]
    [InlineData("NullabilityDiagramElement", "NullableArray", "public string[]? NullableArray { get; set; }")]
    [InlineData("NullabilityDiagramElement", "OptionalPoint", "public NullPoint? OptionalPoint { get; set; }")]
    [InlineData("NullabilityDiagramElement", "Cache", "public List<string?>? Cache")]
    [InlineData("NullabilityDiagramElement", "StyleChanged", "public event EventHandler<NullWireStyle?>? StyleChanged")]
    [InlineData("NullabilityDiagramElement", "Style", "public Func<NullWire, NullWireStyle?>? Style(NullWire wire, Dictionary<string, NullWire?>? fallback)")]
    [InlineData("NullabilityDiagramElement", "TryGetStyle", "public bool TryGetStyle(string name, out NullWireStyle? style)")]
    [InlineData("NullabilityMostlyNullableElement", "Third", "public string Third { get; set; }")]
    [InlineData("NullabilityMostlyNullableElement", "Combine", "public string? Combine(string? a, string? b, string c)")]
    [InlineData("NullabilityObliviousElement", "Name", "public string Name { get; set; }")]
    [InlineData("NullabilityObliviousElement", "Echo", "public string Echo(string value)")]
    [InlineData("NullabilityGenericElement`1", "Value", "public T? Value { get; set; }")]
    public void DotNetEmitter_BuildMemberSignature_NullabilityPositions_RendersAnnotations(
        string typeName,
        string memberName,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == typeName);
        var member = type.Properties.Cast<IMemberDefinition>()
            .Concat(type.Events)
            .Concat(type.Fields)
            .Concat(type.Methods)
            .First(m => m.Name == memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that the inherited NullableContext is resolved from the member, type, or defaults to oblivious.</summary>
    [Fact]
    public void DotNetEmitter_ResolveNullableContext_ResolvesInheritedContext()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var mostlyNullable = assembly.MainModule.Types.Single(t => t.Name == "NullabilityMostlyNullableElement");
        var oblivious = assembly.MainModule.Types.Single(t => t.Name == "NullabilityObliviousElement");

        // Act
        var nullableContext = DotNetEmitter.ResolveNullableContext(mostlyNullable.Methods.Single(m => m.Name == "Combine"));
        var obliviousContext = DotNetEmitter.ResolveNullableContext(oblivious.Methods.Single(m => m.Name == "Echo"));

        // Assert — the mostly-nullable type is compiled with context 2; the oblivious type has none
        Assert.Equal(2, nullableContext);
        Assert.Equal(0, obliviousContext);
    }

    /// <summary>Validates that CreateMemberTypeNullability reads the primary-type annotation of each member kind.</summary>
    [Fact]
    public void DotNetEmitter_CreateMemberTypeNullability_ReadsPrimaryTypeAnnotation()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "NullabilityDiagramElement");

        // Act
        var nullableProperty = DotNetEmitter.CreateMemberTypeNullability(type.Properties.Single(p => p.Name == "Subtitle"));
        var nonNullProperty = DotNetEmitter.CreateMemberTypeNullability(type.Properties.Single(p => p.Name == "Title"));
        var nullableField = DotNetEmitter.CreateMemberTypeNullability(type.Fields.Single(f => f.Name == "Cache"));

        // Assert — 2 means annotated (nullable), 1 means not annotated
        Assert.Equal(2, nullableProperty.Next());
        Assert.Equal(1, nonNullProperty.Next());
        Assert.Equal(2, nullableField.Next());
    }

    /// <summary>Validates that the implicit record <c>IEquatable&lt;Self&gt;</c> is hidden but explicit interfaces are kept.</summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="expected">The expected signature.</param>
    [Theory]
    [InlineData("SealedRecordClass", "public sealed record SealedRecordClass")]
    [InlineData("RecordWithInterface", "public record RecordWithInterface : IComparable")]
    [InlineData("ExplicitEquatableClass", "public sealed class ExplicitEquatableClass : IEquatable<ExplicitEquatableClass>")]
    public void DotNetEmitter_BuildTypeSignature_SelfEquatable_SuppressedOnlyForRecords(string typeName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == typeName);

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that a root namespace named like the reserved api index page is moved aside.</summary>
    [Fact]
    public void DotNetEmitter_GetNamespaceFolderPath_NamespaceNamedApi_IsMovedAsideFromApiIndexPage()
    {
        Assert.Equal("api-2", DotNetEmitter.GetNamespaceFolderPath("api", ["api"]));
        Assert.Equal("Api-2", DotNetEmitter.GetNamespaceFolderPath("Api", ["Api"]));
        Assert.Equal("api-2/Inner", DotNetEmitter.GetNamespaceFolderPath("api.Inner", ["api"]));
        Assert.Equal("api.Inner", DotNetEmitter.GetNamespaceFolderPath("api.Inner", ["api.Inner"]));
    }

    /// <summary>Validates that the empty (global) namespace maps to the synthetic global-namespace folder for any root set.</summary>
    [Fact]
    public void DotNetEmitter_GetNamespaceFolderPath_GlobalNamespace_ReturnsGlobalNamespaceFolder()
    {
        Assert.Equal("global-namespace", DotNetEmitter.GetNamespaceFolderPath("", []));
        Assert.Equal("global-namespace", DotNetEmitter.GetNamespaceFolderPath("", [""]));
        Assert.Equal("global-namespace", DotNetEmitter.GetNamespaceFolderPath("", ["", "A"]));
    }

    /// <summary>Validates that the global namespace has no children and is never a child.</summary>
    [Fact]
    public void DotNetEmitter_GetImmediateChildNamespaces_GlobalNamespace_IsSiblingRoot()
    {
        Assert.Empty(DotNetEmitter.GetImmediateChildNamespaces("", ["", "A", "A.B"]));
        Assert.Equal(["A.B"], DotNetEmitter.GetImmediateChildNamespaces("A", ["", "A", "A.B"]));
    }

    /// <summary>Validates the namespace display-name helper.</summary>
    [Fact]
    public void DotNetEmitter_GetNamespaceDisplayName_GlobalNamespace_ReturnsPlaceholder()
    {
        Assert.Equal("(global namespace)", DotNetEmitter.GetNamespaceDisplayName(""));
        Assert.Equal("A.B", DotNetEmitter.GetNamespaceDisplayName("A.B"));
    }

    /// <summary>Validates that the empty namespace is always a root and never hides other roots.</summary>
    [Fact]
    public void DotNetGenerator_ComputeRootNamespaces_GlobalNamespace_IsRootAndDoesNotHideOthers()
    {
        var roots = DotNetGenerator.ComputeRootNamespaces(["", "A", "A.B"]);
        Assert.Equal(["", "A"], roots);
    }

    /// <summary>
    ///     Validates that the signature of a property that returns by reference keeps its <c>ref</c> or
    ///     <c>ref readonly</c> keyword, like the signature of a ref-returning method.
    /// </summary>
    /// <param name="memberName">The fixture member name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("Value", "public ref int Value { get; }")]
    [InlineData("ReadOnlyValue", "public ref readonly int ReadOnlyValue { get; }")]
    [InlineData("GetReadOnlyRef", "public ref readonly int GetReadOnlyRef()")]
    public void DotNetEmitter_BuildMemberSignature_RefReturningMembers_KeepRefKeyword(string memberName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, "RefReturnShapes", memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that the signature of a <c>ref</c> field keeps its <c>ref</c> or <c>ref readonly</c>
    ///     keyword after the <c>readonly</c> modifier of a field that cannot be reassigned.
    /// </summary>
    /// <param name="fieldName">The fixture field name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("Value", "public ref int Value")]
    [InlineData("ReadOnlyValue", "public ref readonly int ReadOnlyValue")]
    [InlineData("FixedValue", "public readonly ref int FixedValue")]
    [InlineData("FixedReadOnlyValue", "public readonly ref readonly int FixedReadOnlyValue")]
    public void DotNetEmitter_BuildMemberSignature_RefFields_KeepRefKeyword(string fieldName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var field = FindFixtureMember(assembly, "RefFieldShapes", fieldName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(field, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that a parameter declared <c>scoped</c> keeps the keyword before its reference kind in the
    ///     signature and the overload heading, while its documentation ID, which does not encode <c>scoped</c>, is
    ///     unchanged. A <c>params</c> span, which the compiler marks implicitly scoped, shows only <c>params</c>,
    ///     because <c>scoped params</c> is not valid C#.
    /// </summary>
    /// <param name="methodName">The fixture method name.</param>
    /// <param name="expectedSignature">The exact expected signature.</param>
    /// <param name="expectedHeading">The exact expected overload heading.</param>
    /// <param name="expectedId">The exact expected documentation ID.</param>
    [Theory]
    [InlineData("TakeScopedRef", "public static void TakeScopedRef(scoped ref int value)", "TakeScopedRef(scoped ref int)", "M:ApiMark.DotNet.Fixtures.ScopedParameterShapes.TakeScopedRef(System.Int32@)")]
    [InlineData("TakeScopedSpan", "public static void TakeScopedSpan(scoped Span<int> values)", "TakeScopedSpan(scoped Span<int>)", "M:ApiMark.DotNet.Fixtures.ScopedParameterShapes.TakeScopedSpan(System.Span{System.Int32})")]
    [InlineData("TakeScopedIn", "public static int TakeScopedIn(scoped in int value)", "TakeScopedIn(scoped in int)", "M:ApiMark.DotNet.Fixtures.ScopedParameterShapes.TakeScopedIn(System.Int32@)")]
    [InlineData("TakeRef", "public static void TakeRef(ref int value)", "TakeRef(ref int)", "M:ApiMark.DotNet.Fixtures.ScopedParameterShapes.TakeRef(System.Int32@)")]
    [InlineData("TakeParamsSpan", "public static int TakeParamsSpan(params ReadOnlySpan<int> values)", "TakeParamsSpan(params ReadOnlySpan<int>)", "M:ApiMark.DotNet.Fixtures.ScopedParameterShapes.TakeParamsSpan(System.ReadOnlySpan{System.Int32})")]
    [InlineData("TakeParamsMutableSpan", "public static void TakeParamsMutableSpan(params Span<int> values)", "TakeParamsMutableSpan(params Span<int>)", "M:ApiMark.DotNet.Fixtures.ScopedParameterShapes.TakeParamsMutableSpan(System.Span{System.Int32})")]
    public void DotNetEmitter_BuildMethodSignature_ScopedParameters_RenderScopedKeyword(string methodName, string expectedSignature, string expectedHeading, string expectedId)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = (MethodDefinition)FindFixtureMember(assembly, "ScopedParameterShapes", methodName);

        // Act
        var signature = DotNetEmitter.BuildMethodSignature(method, "ApiMark.DotNet.Fixtures");
        var heading = DotNetEmitter.BuildMethodDisplayName(method);
        var id = DotNetEmitter.BuildMemberId(method);

        // Assert
        Assert.Equal(expectedSignature, signature);
        Assert.Equal(expectedHeading, heading);
        Assert.Equal(expectedId, id);
    }

    /// <summary>Finds a member of a fixture type by name across all member kinds.</summary>
    /// <param name="assembly">The loaded fixture assembly.</param>
    /// <param name="typeName">The CLR type name.</param>
    /// <param name="memberName">The member name (the first match wins).</param>
    /// <returns>The member definition.</returns>
    private static IMemberDefinition FindFixtureMember(AssemblyDefinition assembly, string typeName, string memberName)
    {
        var type = assembly.MainModule.Types.Single(t => t.Name == typeName);
        return type.Properties.Cast<IMemberDefinition>()
            .Concat(type.Events)
            .Concat(type.Fields)
            .Concat(type.Methods)
            .First(m => m.Name == memberName);
    }

    /// <summary>
    ///     Validates the exact signature text of void returns, optional/out parameters, tuples, generic
    ///     arguments, and <c>params</c> arrays in nullable-context fixtures (regression for <c>void?</c>,
    ///     missing <c>params</c>, and tuple rendering).
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="memberName">The member name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("NullableSignatureMatrix", "Reconnect", "public void Reconnect(MatrixPort? newSource, MatrixPort? newTarget)")]
    [InlineData("NullableSignatureMatrix", "Disconnect", "public void Disconnect(MatrixPort? source)")]
    [InlineData("NullableSignatureMatrix", "NotifyAsync", "public Task NotifyAsync(MatrixPort? port)")]
    [InlineData("NullableSignatureMatrix", "AddAnnotation", "public void AddAnnotation(string text, MatrixRect bounds, string? id = null)")]
    [InlineData("NullableSignatureMatrix", "TryRename", "public bool TryRename(MatrixNode node, string name, out string? error)")]
    [InlineData("NullableSignatureMatrix", "Collect", "public Func<MatrixWire, MatrixStyle?>[] Collect(MatrixWire? wire, object? state, Dictionary<string, object?>? bag)")]
    [InlineData("NullableSignatureMatrix", "GetPair", "public (int Id, string? Name) GetPair(MatrixPort? port)")]
    [InlineData("NullableSignatureMatrix", "GetUnnamed", "public (int, string) GetUnnamed()")]
    [InlineData("NullableSignatureMatrix", "FindPair", "public (int Id, string Name)? FindPair(string? key)")]
    [InlineData("NullableSignatureMatrix", "Take", "public void Take((int X, int Y) point, (string? A, string? B)? optional)")]
    [InlineData("NullableSignatureMatrix", "GetBig", "public (int A, int B, int C, int D, int E, int F, int G, string? H) GetBig()")]
    [InlineData("ParamsClass", ".ctor", "public ParamsClass(string name, params int[] values)")]
    [InlineData("ParamsClass", "Sum", "public int Sum(params int[] values)")]
    [InlineData("ParamsClass", "Join", "public string Join(string separator, params string?[] parts)")]
    [InlineData("ParamsClass", "Log", "public void Log(string format, params object?[] args)")]
    public void DotNetEmitter_BuildMemberSignature_NullableMatrixAndParams_RendersExactSignature(
        string typeName,
        string memberName,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, typeName, memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that a delegate keeps the <c>params</c> keyword on its parameter array.</summary>
    [Fact]
    public void DotNetEmitter_BuildDelegateSignature_ParamsDelegate_RendersParamsKeyword()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "ParamsHandler");

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public delegate void ParamsHandler(params string[] items)", signature);
    }

    /// <summary>
    ///     Validates the exact virtual/override/abstract/sealed modifiers on methods, properties, and events,
    ///     and that interface members carry none.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="memberName">The member name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("ShapeBase", "Draw", "public abstract void Draw()")]
    [InlineData("ShapeBase", "Resize", "public virtual void Resize(int width, int height)")]
    [InlineData("ShapeBase", "OnResized", "protected virtual void OnResized()")]
    [InlineData("ShapeBase", "Name", "public abstract string Name { get; }")]
    [InlineData("ShapeBase", "Label", "public virtual string Label { get; set; }")]
    [InlineData("ShapeBase", "Changed", "public virtual event EventHandler? Changed")]
    [InlineData("ShapeBase", "Plain", "public void Plain()")]
    [InlineData("ShapeDerived", "Draw", "public override void Draw()")]
    [InlineData("ShapeDerived", "Resize", "public sealed override void Resize(int width, int height)")]
    [InlineData("ShapeDerived", "OnResized", "protected override void OnResized()")]
    [InlineData("ShapeDerived", "Name", "public override string Name { get; }")]
    [InlineData("ShapeDerived", "Label", "public override string Label { get; set; }")]
    [InlineData("ShapeDerived", "Changed", "public override event EventHandler? Changed")]
    [InlineData("ShapeSealed", "Draw", "public override void Draw()")]
    [InlineData("ShapeSealed", "ToString", "public override string ToString()")]
    [InlineData("IShapeContract", "Draw", "public void Draw()")]
    [InlineData("IShapeContract", "Name", "public string Name { get; }")]
    [InlineData("ShapeContractImplementation", "Draw", "public void Draw()")]
    [InlineData("ShapeContractImplementation", "Name", "public string Name { get; }")]
    public void DotNetEmitter_BuildMemberSignature_InheritanceShapes_RendersModifiers(
        string typeName,
        string memberName,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, typeName, memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates the <c>new</c> modifier on members hiding base members (not on overloads or
    ///     overrides) and the <c>static</c> modifier on events.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="memberName">The member name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("ShapeHiding", "Plain", "public new void Plain()")]
    [InlineData("ShapeHiding", "Label", "public new string Label { get; set; }")]
    [InlineData("ShapeHiding", "Draw", "public override void Draw()")]
    [InlineData("StaticEventHolder", "Happened", "public static event EventHandler? Happened")]
    public void DotNetEmitter_BuildMemberSignature_HidingAndStaticEvent_RendersNewAndStatic(
        string typeName,
        string memberName,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, typeName, memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>Validates that a hiding virtual method gets <c>new virtual</c> and an overload gets no <c>new</c>.</summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_HidingVirtualAndOverload_RendersNewOnlyOnHider()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "ShapeHiding");

        // Act
        var hider = DotNetEmitter.BuildMethodSignature(type.Methods.Single(m => m.Name == "Resize" && m.Parameters.Count == 2), "ApiMark.DotNet.Fixtures");
        var overload = DotNetEmitter.BuildMethodSignature(type.Methods.Single(m => m.Name == "Resize" && m.Parameters.Count == 1), "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public new virtual void Resize(int width, int height)", hider);
        Assert.Equal("public void Resize(int width)", overload);
    }

    /// <summary>
    ///     Validates that property accessors that are not visible at the configured tier (private or
    ///     internal setters, private getters) are hidden, while visible ones keep their modifiers.
    /// </summary>
    /// <param name="memberName">The property name.</param>
    /// <param name="visibility">The visibility tier.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("PrivateSet", ApiVisibility.Public, "public int PrivateSet { get; }")]
    [InlineData("PrivateSet", ApiVisibility.PublicAndProtected, "public int PrivateSet { get; }")]
    [InlineData("PrivateSet", ApiVisibility.All, "public int PrivateSet { get; private set; }")]
    [InlineData("InternalSet", ApiVisibility.Public, "public int InternalSet { get; }")]
    [InlineData("InternalSet", ApiVisibility.PublicAndProtected, "public int InternalSet { get; }")]
    [InlineData("InternalSet", ApiVisibility.All, "public int InternalSet { get; internal set; }")]
    [InlineData("ProtectedSet", ApiVisibility.Public, "public int ProtectedSet { get; }")]
    [InlineData("ProtectedSet", ApiVisibility.PublicAndProtected, "public int ProtectedSet { get; protected set; }")]
    [InlineData("ProtectedInternalSet", ApiVisibility.Public, "public int ProtectedInternalSet { get; }")]
    [InlineData("ProtectedInternalSet", ApiVisibility.PublicAndProtected, "public int ProtectedInternalSet { get; protected internal set; }")]
    [InlineData("InitOnly", ApiVisibility.Public, "public int InitOnly { get; init; }")]
    [InlineData("PrivateGet", ApiVisibility.Public, "public int PrivateGet { set; }")]
    [InlineData("PrivateGet", ApiVisibility.All, "public int PrivateGet { private get; set; }")]
    [InlineData("Plain", ApiVisibility.Public, "public int Plain { get; set; }")]
    public void DotNetEmitter_BuildMemberSignature_AccessorShapes_HidesNonVisibleAccessors(
        string memberName,
        ApiVisibility visibility,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, "AccessorShapes", memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures", visibility);

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that the constructors the compiler protects with its <c>required</c>-members
    ///     <c>[Obsolete]</c> marker — an implicit constructor, an explicit one, a derived class's
    ///     constructor, and a positional record's primary constructor — are not reported obsolete.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="parameterCount">The parameter count of the constructor under test.</param>
    [Theory]
    [InlineData("RequiredExportOptions", 0)]
    [InlineData("RequiredConstructorsClass", 0)]
    [InlineData("RequiredDerivedClass", 0)]
    [InlineData("RequiredRecord", 1)]
    public void DotNetEmitter_IsObsolete_RequiredMembersConstructorMarker_ReturnsFalse(string typeName, int parameterCount)
    {
        // Arrange: the constructor carries the compiler's ObsoleteAttribute (pins the compiler behavior)
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var constructor = GetInstanceConstructor(assembly, typeName, parameterCount);
        Assert.Contains(constructor.CustomAttributes, a => a.AttributeType.FullName == "System.ObsoleteAttribute");

        // Act
        var isObsolete = DotNetEmitter.IsObsolete(constructor);

        // Assert
        Assert.False(isObsolete);
    }

    /// <summary>
    ///     Validates that a constructor the source marks <c>[Obsolete]</c> in a type with <c>required</c>
    ///     members stays obsolete even though the compiler also adds its <c>RequiredMembers</c> feature marker.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsObsolete_UserObsoleteOnRequiredMembersConstructor_ReturnsTrue()
    {
        // Arrange: the user-obsolete constructor still carries the compiler feature marker
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var constructor = assembly.MainModule.Types.Single(t => t.Name == "RequiredConstructorsClass")
            .Methods.Single(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Int32");
        Assert.Contains(constructor.CustomAttributes, a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerFeatureRequiredAttribute");

        // Act
        var isObsolete = DotNetEmitter.IsObsolete(constructor);

        // Assert
        Assert.True(isObsolete);
    }

    /// <summary>
    ///     Validates that only the exact compiler pair — an instance constructor with the compiler's
    ///     message, <c>error: true</c>, and <c>[CompilerFeatureRequired("RequiredMembers")]</c> — is
    ///     not obsolete; any deviation (no or another feature marker, another message, a warning, a
    ///     method, or a second <c>[Obsolete]</c>) keeps the member obsolete.
    /// </summary>
    /// <param name="isConstructor">Whether the synthetic member is an instance constructor.</param>
    /// <param name="feature">The <c>CompilerFeatureRequired</c> feature name, or <see langword="null"/> for none.</param>
    /// <param name="message">The <c>[Obsolete]</c> message.</param>
    /// <param name="isError">The <c>[Obsolete]</c> error flag.</param>
    /// <param name="obsoleteCount">How many <c>[Obsolete]</c> attributes the member carries.</param>
    /// <param name="expected">The expected <see cref="DotNetEmitter.IsObsolete"/> result.</param>
    [Theory]
    [InlineData(true, "RequiredMembers", RequiredMembersMessage, true, 1, false)]
    [InlineData(true, null, RequiredMembersMessage, true, 1, true)]
    [InlineData(true, "RefStructs", RequiredMembersMessage, true, 1, true)]
    [InlineData(true, "RequiredMembers", "Use something else.", true, 1, true)]
    [InlineData(true, "RequiredMembers", RequiredMembersMessage, false, 1, true)]
    [InlineData(false, "RequiredMembers", RequiredMembersMessage, true, 1, true)]
    [InlineData(true, "RequiredMembers", RequiredMembersMessage, true, 2, true)]
    public void DotNetEmitter_IsObsolete_SyntheticMarkerVariants_OnlyCompilerPairIsNotObsolete(
        bool isConstructor,
        string? feature,
        string message,
        bool isError,
        int obsoleteCount,
        bool expected)
    {
        // Arrange: a synthetic member with the requested attribute combination
        using var module = ModuleDefinition.CreateModule("Synthetic", ModuleKind.Dll);
        var method = new MethodDefinition(
            isConstructor ? ".ctor" : "Create",
            MethodAttributes.Public | MethodAttributes.HideBySig | (isConstructor ? MethodAttributes.SpecialName | MethodAttributes.RTSpecialName : 0),
            module.TypeSystem.Void);
        for (var i = 0; i < obsoleteCount; i++)
        {
            method.CustomAttributes.Add(CreateAttribute(module, "System", "ObsoleteAttribute", (module.TypeSystem.String, message), (module.TypeSystem.Boolean, isError)));
        }

        if (feature != null)
        {
            method.CustomAttributes.Add(CreateAttribute(module, "System.Runtime.CompilerServices", "CompilerFeatureRequiredAttribute", (module.TypeSystem.String, feature)));
        }

        // Act
        var isObsolete = DotNetEmitter.IsObsolete(method);

        // Assert
        Assert.Equal(expected, isObsolete);
    }

    /// <summary>
    ///     Validates that the ref structs the compiler protects with its <c>[Obsolete]</c> marker are not
    ///     reported obsolete.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    [Theory]
    [InlineData("RefStructSample")]
    [InlineData("ReadOnlyRefStructSample")]
    [InlineData("RefFieldShapes")]
    public void DotNetEmitter_IsObsolete_RefStructMarker_ReturnsFalse(string typeName)
    {
        // Arrange: the type carries the compiler's ObsoleteAttribute (pins the compiler behavior)
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == typeName);
        Assert.Contains(type.CustomAttributes, a => a.AttributeType.FullName == "System.ObsoleteAttribute");

        // Act
        var isObsolete = DotNetEmitter.IsObsolete(type);

        // Assert
        Assert.False(isObsolete);
    }

    /// <summary>
    ///     Validates that a ref struct the source marks <c>[Obsolete]</c> stays obsolete: the compiler then
    ///     omits its own marker and keeps the developer's attribute.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsObsolete_UserObsoleteRefStruct_ReturnsTrue()
    {
        // Arrange: the type carries only the developer's ObsoleteAttribute (pins the compiler behavior)
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "ObsoleteRefStructSample");
        var obsolete = Assert.Single(type.CustomAttributes, a => a.AttributeType.FullName == "System.ObsoleteAttribute");
        Assert.Equal("Use RefStructSample instead.", obsolete.ConstructorArguments[0].Value);

        // Act
        var isObsolete = DotNetEmitter.IsObsolete(type);

        // Assert
        Assert.True(isObsolete);
    }

    /// <summary>
    ///     Validates that only a ref struct type with the compiler's ref struct message and <c>error: true</c>
    ///     is not obsolete, with or without <c>[CompilerFeatureRequired("RefStructs")]</c> (compilers emit it
    ///     only where the attribute exists); any deviation (an ordinary struct, another message, a warning,
    ///     or a second <c>[Obsolete]</c>) keeps the type obsolete.
    /// </summary>
    /// <param name="isByRefLike">Whether the synthetic type carries <c>IsByRefLikeAttribute</c>.</param>
    /// <param name="feature">The <c>CompilerFeatureRequired</c> feature name, or <see langword="null"/> for none.</param>
    /// <param name="message">The <c>[Obsolete]</c> message.</param>
    /// <param name="isError">The <c>[Obsolete]</c> error flag.</param>
    /// <param name="obsoleteCount">How many <c>[Obsolete]</c> attributes the type carries.</param>
    /// <param name="expected">The expected <see cref="DotNetEmitter.IsObsolete"/> result.</param>
    [Theory]
    [InlineData(true, "RefStructs", RefStructMessage, true, 1, false)]
    [InlineData(true, null, RefStructMessage, true, 1, false)]
    [InlineData(false, "RefStructs", RefStructMessage, true, 1, true)]
    [InlineData(true, "RefStructs", RequiredMembersMessage, true, 1, true)]
    [InlineData(true, "RefStructs", "Use something else.", true, 1, true)]
    [InlineData(true, "RefStructs", RefStructMessage, false, 1, true)]
    [InlineData(true, "RefStructs", RefStructMessage, true, 2, true)]
    public void DotNetEmitter_IsObsolete_SyntheticRefStructMarkerVariants_OnlyRefStructMarkerIsNotObsolete(
        bool isByRefLike,
        string? feature,
        string message,
        bool isError,
        int obsoleteCount,
        bool expected)
    {
        // Arrange: a synthetic struct with the requested attribute combination
        using var module = ModuleDefinition.CreateModule("Synthetic", ModuleKind.Dll);
        var type = new TypeDefinition(
            "Synthetic",
            "Span",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            module.ImportReference(typeof(ValueType)));
        if (isByRefLike)
        {
            type.CustomAttributes.Add(CreateAttribute(module, "System.Runtime.CompilerServices", "IsByRefLikeAttribute"));
        }

        for (var i = 0; i < obsoleteCount; i++)
        {
            type.CustomAttributes.Add(CreateAttribute(module, "System", "ObsoleteAttribute", (module.TypeSystem.String, message), (module.TypeSystem.Boolean, isError)));
        }

        if (feature != null)
        {
            type.CustomAttributes.Add(CreateAttribute(module, "System.Runtime.CompilerServices", "CompilerFeatureRequiredAttribute", (module.TypeSystem.String, feature)));
        }

        // Act
        var isObsolete = DotNetEmitter.IsObsolete(type);

        // Assert
        Assert.Equal(expected, isObsolete);
    }

    /// <summary>
    ///     Validates that <c>required</c> properties and fields render the <c>required</c> modifier and
    ///     that a <c>[SetsRequiredMembers]</c> constructor shows the attribute, as in C# source.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="memberName">The member name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("RequiredExportOptions", "Path", "public required string Path { get; init; }")]
    [InlineData("RequiredExportOptions", "Retries", "public required int Retries")]
    [InlineData("RequiredConstructorsClass", "Name", "public required string Name { get; set; }")]
    [InlineData("RequiredRecord", "Id", "public int Id { get; init; }")]
    public void DotNetEmitter_BuildMemberSignature_RequiredMembers_RendersRequiredModifier(
        string typeName,
        string memberName,
        string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, typeName, memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that a <c>[SetsRequiredMembers]</c> constructor's signature shows the attribute on
    ///     its own line while an ordinary constructor of the same type does not.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodSignature_SetsRequiredMembersConstructor_RendersAttribute()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == "RequiredConstructorsClass");
        var setsRequired = type.Methods.Single(m => m.IsConstructor && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String");
        var plain = type.Methods.Single(m => m.IsConstructor && !m.IsStatic && !m.HasParameters);

        // Act
        var setsRequiredSignature = DotNetEmitter.BuildMethodSignature(setsRequired, "ApiMark.DotNet.Fixtures");
        var plainSignature = DotNetEmitter.BuildMethodSignature(plain, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("[SetsRequiredMembers]\npublic RequiredConstructorsClass(string name)", setsRequiredSignature);
        Assert.Equal("public RequiredConstructorsClass()", plainSignature);
    }

    /// <summary>The fixed message of the compiler's <c>required</c>-members constructor <c>[Obsolete]</c>.</summary>
    private const string RequiredMembersMessage =
        "Constructors of types with required members are not supported in this version of your compiler.";

    /// <summary>The fixed message of the compiler's <c>ref struct</c> <c>[Obsolete]</c>.</summary>
    private const string RefStructMessage =
        "Types with embedded references are not supported in this version of your compiler.";

    /// <summary>Returns the instance constructor of a top-level fixture type with the given parameter count.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="typeName">The metadata name of the type.</param>
    /// <param name="parameterCount">The number of constructor parameters.</param>
    /// <returns>The first matching public instance constructor.</returns>
    private static MethodDefinition GetInstanceConstructor(AssemblyDefinition assembly, string typeName, int parameterCount) =>
        assembly.MainModule.Types
            .Single(t => t.Name == typeName)
            .Methods.First(m => m.IsConstructor && !m.IsStatic && m.IsPublic && m.Parameters.Count == parameterCount);

    /// <summary>Creates a custom attribute of a synthetic attribute type with positional string/bool arguments.</summary>
    /// <param name="module">The module that owns the references.</param>
    /// <param name="ns">The attribute type namespace.</param>
    /// <param name="name">The attribute type name.</param>
    /// <param name="arguments">The positional constructor arguments with their types.</param>
    /// <returns>The custom attribute.</returns>
    private static CustomAttribute CreateAttribute(ModuleDefinition module, string ns, string name, params (TypeReference Type, object Value)[] arguments)
    {
        var attributeType = new TypeReference(ns, name, module, module.TypeSystem.CoreLibrary);
        var constructor = new MethodReference(".ctor", module.TypeSystem.Void, attributeType) { HasThis = true };
        foreach (var (type, _) in arguments)
        {
            constructor.Parameters.Add(new ParameterDefinition(type));
        }

        var attribute = new CustomAttribute(constructor);
        foreach (var (type, value) in arguments)
        {
            attribute.ConstructorArguments.Add(new CustomAttributeArgument(type, value));
        }

        return attribute;
    }

    /// <summary>
    ///     Validates that every explicit interface implementation — methods, properties, indexers, events,
    ///     operators, and a conversion, of closed, nested generic, and own-type-parameter interfaces, with
    ///     by-reference, array, pointer, and generic-method parameters and interface arguments such as <c>int?</c>,
    ///     <c>nint</c>, jagged arrays, and tuples — gets the member ID the compiler writes to the XML
    ///     documentation file.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.LegalNames.ExplicitGenericImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.GenericOverrideClass")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitIndexerClass")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitNestedImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitShapeImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitGenericHost`1")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitPointerImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitPointerHost`1")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitValueImpl")]
    [InlineData("ApiMark.DotNet.Fixtures.GenericMathVector")]
    [InlineData("ApiMark.DotNet.Fixtures.ConvertibleShape")]
    [InlineData("ApiMark.DotNet.Fixtures.NullableEquatable")]
    [InlineData("ApiMark.DotNet.Fixtures.NullableListHost")]
    [InlineData("ApiMark.DotNet.Fixtures.ObliviousEquatable")]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer")]
    [InlineData("ApiMark.DotNet.Fixtures.MixedAccessImplementer")]
    public void DotNetEmitter_BuildMemberId_ExplicitInterfaceMembers_MatchCompilerXmlDocIds(string typeFullName)
    {
        // Arrange: the compiler's IDs from the fixture XML documentation file
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var compilerIds = System.Xml.Linq.XDocument.Load(FixturePaths.GetFixtureXmlDoc())
            .Descendants("member")
            .Select(m => (string?)m.Attribute("name"))
            .ToHashSet(StringComparer.Ordinal);
        var explicitMembers = DotNetEmitter.GetCandidateMembers(assembly.MainModule.GetType(typeFullName))
            .Where(m => m.Name.Contains('.', StringComparison.Ordinal) && m.Name != DotNetEmitter.ConstructorMethodName)
            .ToList();
        Assert.NotEmpty(explicitMembers);

        // Act
        var ids = explicitMembers.Select(DotNetEmitter.BuildMemberId).ToList();

        // Assert
        Assert.All(ids, id => Assert.Contains(id, compilerIds));
    }

    /// <summary>
    ///     Validates that a member's metadata name is escaped for its ID as the compiler does: an
    ///     <c>alias::</c> qualifier is dropped and <c>.</c>, <c>&lt;</c>, <c>&gt;</c> become <c>#</c>,
    ///     <c>{</c>, <c>}</c>, while ordinary names are unchanged.
    /// </summary>
    /// <param name="metadataName">The member's metadata name.</param>
    /// <param name="expected">The escaped name.</param>
    [Theory]
    [InlineData("Bar", "Bar")]
    [InlineData("op_Addition", "op_Addition")]
    [InlineData("Ns.IFoo.Bar", "Ns#IFoo#Bar")]
    [InlineData("global::Ns.IFoo.Bar", "Ns#IFoo#Bar")]
    [InlineData("Alias::Ns.IG<System.Int32,System.String>.M", "Ns#IG{System#Int32,System#String}#M")]
    [InlineData("Ns.IX<System.Int32[,][]>.M", "Ns#IX{System#Int32[,][]}#M")]
    public void DotNetEmitter_EscapeMetadataMemberName_ExplicitAndOrdinaryNames_MatchesCompilerEscaping(string metadataName, string expected)
    {
        // Act
        var escaped = DotNetEmitter.EscapeMetadataMemberName(metadataName);

        // Assert
        Assert.Equal(expected, escaped);
    }

    /// <summary>
    ///     Validates that a pointer type is written to an ID as its pointed-at type followed by <c>*</c>,
    ///     with a pointer to a type or method type parameter in positional notation (<c>`0*</c>, <c>``0*</c>).
    /// </summary>
    [Fact]
    public void DotNetEmitter_ToXmlDocTypeName_PointerTypes_UsePositionalNotation()
    {
        // Arrange: a generic type with a generic method, and pointers to each parameter and to int
        using var module = ModuleDefinition.CreateModule("PointerProbe", ModuleKind.Dll);
        var type = new TypeDefinition("Ns", "Box`1", TypeAttributes.Public);
        type.GenericParameters.Add(new GenericParameter("T", type));
        var method = new MethodDefinition("Go", MethodAttributes.Public, module.TypeSystem.Void);
        method.GenericParameters.Add(new GenericParameter("U", method));
        type.Methods.Add(method);

        // Act
        var typeParameterPointer = DotNetEmitter.ToXmlDocTypeName(new PointerType(type.GenericParameters[0]));
        var methodParameterPointer = DotNetEmitter.ToXmlDocTypeName(new PointerType(method.GenericParameters[0]));
        var intPointerArray = DotNetEmitter.ToXmlDocTypeName(new ArrayType(new PointerType(module.TypeSystem.Int32)));

        // Assert
        Assert.Equal("`0*", typeParameterPointer);
        Assert.Equal("``0*", methodParameterPointer);
        Assert.Equal("System.Int32*[]", intPointerArray);
    }

    /// <summary>
    ///     Validates that every C# operator name maps to its own readable anchor token, so no two
    ///     operators (unary and binary, static and C# 14 instance, checked and unchecked) share one.
    /// </summary>
    /// <param name="ilName">The IL operator name.</param>
    /// <param name="expected">The expected token.</param>
    [Theory]
    [InlineData("op_Addition", "plus")]
    [InlineData("op_Subtraction", "minus")]
    [InlineData("op_Multiply", "multiply")]
    [InlineData("op_Division", "divide")]
    [InlineData("op_Modulus", "modulus")]
    [InlineData("op_BitwiseAnd", "bitwise-and")]
    [InlineData("op_BitwiseOr", "bitwise-or")]
    [InlineData("op_ExclusiveOr", "xor")]
    [InlineData("op_LeftShift", "left-shift")]
    [InlineData("op_RightShift", "right-shift")]
    [InlineData("op_UnsignedRightShift", "unsigned-right-shift")]
    [InlineData("op_Equality", "equals")]
    [InlineData("op_Inequality", "not-equals")]
    [InlineData("op_LessThan", "less-than")]
    [InlineData("op_GreaterThan", "greater-than")]
    [InlineData("op_LessThanOrEqual", "less-than-or-equal")]
    [InlineData("op_GreaterThanOrEqual", "greater-than-or-equal")]
    [InlineData("op_UnaryNegation", "negate")]
    [InlineData("op_UnaryPlus", "unary-plus")]
    [InlineData("op_Increment", "increment")]
    [InlineData("op_Decrement", "decrement")]
    [InlineData("op_OnesComplement", "complement")]
    [InlineData("op_LogicalNot", "not")]
    [InlineData("op_True", "true")]
    [InlineData("op_False", "false")]
    [InlineData("op_CheckedAddition", "checked-plus")]
    [InlineData("op_CheckedSubtraction", "checked-minus")]
    [InlineData("op_CheckedMultiply", "checked-multiply")]
    [InlineData("op_CheckedDivision", "checked-divide")]
    [InlineData("op_CheckedUnaryNegation", "checked-negate")]
    [InlineData("op_CheckedIncrement", "checked-increment")]
    [InlineData("op_CheckedDecrement", "checked-decrement")]
    [InlineData("op_AdditionAssignment", "plus-assign")]
    [InlineData("op_SubtractionAssignment", "minus-assign")]
    [InlineData("op_MultiplicationAssignment", "multiply-assign")]
    [InlineData("op_DivisionAssignment", "divide-assign")]
    [InlineData("op_ModulusAssignment", "modulus-assign")]
    [InlineData("op_BitwiseAndAssignment", "bitwise-and-assign")]
    [InlineData("op_BitwiseOrAssignment", "bitwise-or-assign")]
    [InlineData("op_ExclusiveOrAssignment", "xor-assign")]
    [InlineData("op_LeftShiftAssignment", "left-shift-assign")]
    [InlineData("op_RightShiftAssignment", "right-shift-assign")]
    [InlineData("op_UnsignedRightShiftAssignment", "unsigned-right-shift-assign")]
    [InlineData("op_IncrementAssignment", "increment-assign")]
    [InlineData("op_DecrementAssignment", "decrement-assign")]
    [InlineData("op_CheckedAdditionAssignment", "checked-plus-assign")]
    [InlineData("op_CheckedSubtractionAssignment", "checked-minus-assign")]
    [InlineData("op_CheckedMultiplicationAssignment", "checked-multiply-assign")]
    [InlineData("op_CheckedDivisionAssignment", "checked-divide-assign")]
    [InlineData("op_CheckedIncrementAssignment", "checked-increment-assign")]
    [InlineData("op_CheckedDecrementAssignment", "checked-decrement-assign")]
    [InlineData("op_Concatenate", "concatenate")]
    public void DotNetEmitter_GetOperatorAnchorToken_OperatorName_ReturnsReadableToken(string ilName, string expected)
    {
        // Act
        var token = DotNetEmitter.GetOperatorAnchorToken(ilName);

        // Assert
        Assert.Equal(expected, token);
    }

    /// <summary>Validates that the anchor tokens of all C# operator names are distinct.</summary>
    [Fact]
    public void DotNetEmitter_GetOperatorAnchorToken_EveryCSharpOperatorName_IsUnique()
    {
        // Arrange: every operator name C# can declare, except conversions (named by their target type)
        string[] names =
        [
            "op_Addition", "op_Subtraction", "op_Multiply", "op_Division", "op_Modulus", "op_BitwiseAnd",
            "op_BitwiseOr", "op_ExclusiveOr", "op_LeftShift", "op_RightShift", "op_Equality", "op_Inequality",
            "op_LessThan", "op_GreaterThan", "op_LessThanOrEqual", "op_GreaterThanOrEqual", "op_UnaryNegation",
            "op_UnaryPlus", "op_Increment", "op_Decrement", "op_OnesComplement", "op_LogicalNot", "op_True",
            "op_False", "op_UnsignedRightShift", "op_CheckedAddition", "op_CheckedSubtraction", "op_CheckedMultiply",
            "op_CheckedDivision", "op_CheckedUnaryNegation", "op_CheckedIncrement", "op_CheckedDecrement",
            "op_AdditionAssignment", "op_SubtractionAssignment", "op_MultiplicationAssignment", "op_DivisionAssignment",
            "op_ModulusAssignment", "op_BitwiseAndAssignment", "op_BitwiseOrAssignment", "op_ExclusiveOrAssignment",
            "op_LeftShiftAssignment", "op_RightShiftAssignment", "op_UnsignedRightShiftAssignment",
            "op_IncrementAssignment", "op_DecrementAssignment", "op_CheckedAdditionAssignment",
            "op_CheckedSubtractionAssignment", "op_CheckedMultiplicationAssignment", "op_CheckedDivisionAssignment",
            "op_CheckedIncrementAssignment", "op_CheckedDecrementAssignment",
        ];
        Assert.All(names, n => Assert.NotEqual(n, DotNetEmitter.GetOperatorSymbol(n)));

        // Act
        var tokens = names.Select(DotNetEmitter.GetOperatorAnchorToken).ToList();

        // Assert
        Assert.Equal(tokens.Count, tokens.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Validates that explicit interface implementations of every member kind render as C# declares
    ///     them: no accessibility or modifiers (other than <c>static</c>), the interface in C# syntax
    ///     before the name, <c>operator</c> syntax for operators and conversions, and <c>this[...]</c>
    ///     for an indexer.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    /// <param name="nameSuffix">The end of the member's metadata name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitShapeImpl", ".Fill", "void IShapeSource<int>.Fill(ref int target, out int result, in int source, int[] items, int[,] grid)")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitShapeImpl", ".Map", "V IShapeSource<int>.Map<V>(V value, List<V> values)")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitGenericHost`1", ".Map", "V IShapeSource<T>.Map<V>(V value, List<V> values)")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitPointerImpl", ".Read", "void IPointerSource<int>.Read(int* pointer, int*[] pointers, ref int* cursor)")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitPointerHost`1", ".Read", "void IPointerSource<T>.Read(T* pointer, T*[] pointers, ref T* cursor)")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitNestedImpl", ".Combine", "long NestedInterfaceHost<string>.Inner<int>.INested<long>.Combine(string first, int second)")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitNestedImpl", ".Value", "long NestedInterfaceHost<string>.Inner<int>.INested<long>.Value { get; }")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitNestedImpl", ".Changed", "event EventHandler NestedInterfaceHost<string>.Inner<int>.INested<long>.Changed")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitIndexerClass", ".Item", "int IIndexerSource.this[int index] { get; set; }")]
    [InlineData("ApiMark.DotNet.Fixtures.LegalNames.ExplicitGenericImpl", "<System.Int32>.Current", "int IGenericSource<int>.Current { get; set; }")]
    [InlineData("ApiMark.DotNet.Fixtures.GenericMathVector", ".op_CheckedAddition", "static GenericMathVector IAdditionOperators<GenericMathVector, GenericMathVector, GenericMathVector>.operator checked +(GenericMathVector left, GenericMathVector right)")]
    [InlineData("ApiMark.DotNet.Fixtures.GenericMathVector", ".op_UnaryNegation", "static GenericMathVector IUnaryNegationOperators<GenericMathVector, GenericMathVector>.operator -(GenericMathVector value)")]
    [InlineData("ApiMark.DotNet.Fixtures.GenericMathVector", ".op_Equality", "static bool IEqualityOperators<GenericMathVector, GenericMathVector, bool>.operator ==(GenericMathVector left, GenericMathVector right)")]
    [InlineData("ApiMark.DotNet.Fixtures.ConvertibleShape", ".op_Implicit", "static implicit IConvertibleShape<ConvertibleShape>.operator ConvertibleShape(int value)")]
    public void DotNetEmitter_BuildMemberSignature_ExplicitInterfaceMembers_RenderCSharpSyntax(string typeFullName, string nameSuffix, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindExplicitMember(assembly, typeFullName, nameSuffix);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, member.DeclaringType.Namespace);

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that explicit interface implementations are named in C# syntax, without the
    ///     <c>private</c> of their metadata, in headings and overview rows.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    /// <param name="nameSuffix">The end of the member's metadata name.</param>
    /// <param name="expectedHeading">The expected display name (heading).</param>
    /// <param name="expectedRow">The expected overview row label.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.LegalNames.ExplicitGenericImpl", "<System.Int32>.GetItem", "IGenericSource<int>.GetItem()", "IGenericSource<int>.GetItem()")]
    [InlineData("ApiMark.DotNet.Fixtures.LegalNames.ExplicitGenericImpl", "<System.Int32>.Item", "IGenericSource<int>.Item[int]", "IGenericSource<int>.Item[int]")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitShapeImpl", ".Map", "IShapeSource<int>.Map<V>(V, List<V>)", "IShapeSource<int>.Map<V>(V value, List<V> values)")]
    [InlineData("ApiMark.DotNet.Fixtures.GenericMathVector", ".op_CheckedMultiply", "IMultiplyOperators<GenericMathVector, GenericMathVector, GenericMathVector>.operator checked *(GenericMathVector, GenericMathVector)", "IMultiplyOperators<GenericMathVector, GenericMathVector, GenericMathVector>.operator checked *(GenericMathVector left, GenericMathVector right)")]
    [InlineData("ApiMark.DotNet.Fixtures.ConvertibleShape", ".op_Implicit", "implicit IConvertibleShape<ConvertibleShape>.operator ConvertibleShape(int)", "implicit IConvertibleShape<ConvertibleShape>.operator ConvertibleShape(int value)")]
    public void DotNetEmitter_GetMemberDisplayName_ExplicitInterfaceMembers_UseCSharpNames(string typeFullName, string nameSuffix, string expectedHeading, string expectedRow)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindExplicitMember(assembly, typeFullName, nameSuffix);

        // Act
        var heading = DotNetEmitter.GetMemberDisplayName(member);
        var row = DotNetEmitter.GetMemberRowName(member);

        // Assert
        Assert.Equal(expectedHeading, heading);
        Assert.Equal(expectedRow, row);
    }

    /// <summary>
    ///     Validates that an implicitly implemented indexer renders as <c>this[...]</c> with its parameters,
    ///     and that its display name lists its parameter types (<c>Item[int]</c>).
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildPropertySignature_Indexer_RendersThisWithParameters()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var indexer = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.ImplicitIndexerClass").Properties.Single();

        // Act
        var signature = DotNetEmitter.BuildPropertySignature(indexer, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("public int this[int index] { get; set; }", signature);
        Assert.Equal("Item[int]", DotNetEmitter.GetMemberDisplayName(indexer));
    }

    /// <summary>
    ///     Validates that the heading, anchor text, and signature of a conversion operator whose target is a
    ///     nullable reference type (or holds one) all keep the annotation, so they never disagree.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMethodDisplayName_NullableReferenceConversion_KeepsAnnotation()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var shapes = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.NullableConversionShapes");
        var toString = shapes.Methods.Single(m => m.Name == "op_Implicit");
        var toList = shapes.Methods.Single(m => m.Name == "op_Explicit");

        // Act
        var toStringHeading = DotNetEmitter.BuildMethodDisplayName(toString);
        var toListHeading = DotNetEmitter.BuildMethodDisplayName(toList);
        var toStringAnchor = DotNetEmitter.BuildOperatorAnchorText(toString);
        var toStringSignature = DotNetEmitter.BuildMethodSignature(toString, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("implicit operator string?(NullableConversionShapes?)", toStringHeading);
        Assert.Equal("explicit operator List<string?>(NullableConversionShapes)", toListHeading);
        Assert.Equal("implicit operator string? NullableConversionShapes?", toStringAnchor);
        Assert.Equal("public static implicit operator string?(NullableConversionShapes? shape)", toStringSignature);
    }

    /// <summary>
    ///     Validates that explicit implementations of interface operators and conversions, and implicit
    ///     implementations of static abstract operators, are operators, while explicit implementations of
    ///     ordinary methods and of names C# cannot declare as operators are not.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsOperator_ExplicitAndImplicitInterfaceOperators_ReturnsTrue()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var vector = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.GenericMathVector");
        var explicitAddition = vector.Methods.Single(m => m.Name.EndsWith(".op_CheckedAddition", StringComparison.Ordinal));
        var implicitAddition = vector.Methods.Single(m => m.Name == "op_Addition");
        var explicitConversion = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.ConvertibleShape").Methods.Single(m => m.Name.EndsWith(".op_Implicit", StringComparison.Ordinal));
        var explicitMethod = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.ExplicitShapeImpl").Methods.Single(m => m.Name.EndsWith(".Fill", StringComparison.Ordinal));
        var visualBasicOnly = new MethodDefinition("Ns.IConcat.op_Concatenate", MethodAttributes.Private | MethodAttributes.Static, assembly.MainModule.TypeSystem.Void);
        visualBasicOnly.Overrides.Add(new MethodReference("op_Concatenate", assembly.MainModule.TypeSystem.Void, new TypeReference("Ns", "IConcat", assembly.MainModule, assembly.MainModule)));

        // Act / Assert
        Assert.True(DotNetEmitter.IsOperator(explicitAddition));
        Assert.True(DotNetEmitter.IsOperator(implicitAddition));
        Assert.True(DotNetEmitter.IsOperator(explicitConversion));
        Assert.False(DotNetEmitter.IsOperator(explicitMethod));
        Assert.False(DotNetEmitter.IsOperator(visualBasicOnly));
        Assert.Null(DotNetEmitter.GetExplicitInterface(implicitAddition));
    }

    /// <summary>
    ///     Validates that an explicit implementation of an ordinary interface method that is named like
    ///     an operator (<c>int op_Addition(int, int)</c>) is a method, not an operator, because the
    ///     interface member it implements is not a special-name method.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsOperator_ExplicitOrdinaryMethodNamedLikeOperator_ReturnsFalse()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var method = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.ExplicitOperatorNamedMethodImpl").Methods
            .Single(m => m.Name.EndsWith(".op_Addition", StringComparison.Ordinal));

        // Act
        var isOperator = DotNetEmitter.IsOperator(method);

        // Assert: a method, which is still an explicit implementation
        Assert.False(isOperator);
        Assert.NotNull(DotNetEmitter.GetExplicitInterface(method));
    }

    /// <summary>
    ///     Validates that an explicit implementation named like a C# operator whose interface member
    ///     cannot be resolved falls back to its name and is an operator.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsOperator_UnresolvedExplicitOperatorName_ReturnsTrue()
    {
        // Arrange: an explicit implementation of an operator of an interface that does not exist
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var module = assembly.MainModule;
        var method = new MethodDefinition("Ns.IAdd.op_Addition", MethodAttributes.Private | MethodAttributes.Static, module.TypeSystem.Int32);
        method.Overrides.Add(new MethodReference("op_Addition", module.TypeSystem.Int32, new TypeReference("Ns", "IAdd", module, module)));

        // Act
        var isOperator = DotNetEmitter.IsOperator(method);

        // Assert
        Assert.True(isOperator);
    }

    /// <summary>
    ///     Validates that the asterisks of a pointer operator heading, and its angle brackets, are
    ///     escaped so the heading renders literally instead of as emphasis.
    /// </summary>
    [Fact]
    public void DotNetEmitter_EscapeMarkdownHeading_PointerOperatorName_EscapesAsterisks()
    {
        // Arrange / Act
        var escaped = DotNetEmitter.EscapeMarkdownHeading("operator *(MarkdownPair<int>*, PointerOperand)");

        // Assert
        Assert.Equal(@"operator \*(MarkdownPair\<int\>\*, PointerOperand)", escaped);
    }

    /// <summary>
    ///     Validates that escaping adds only backslashes, so the anchor of an escaped heading is the
    ///     anchor of its raw text and no existing link target changes.
    /// </summary>
    /// <param name="raw">The raw heading text.</param>
    [Theory]
    [InlineData("__init__()")]
    [InlineData("operator *(V, V)")]
    [InlineData("List<int>")]
    [InlineData("Load(int _count)")]
    public void DotNetEmitter_EscapeMarkdownHeading_EscapedHeading_KeepsHeadingAnchor(string raw)
    {
        // Arrange / Act
        var escaped = DotNetEmitter.EscapeMarkdownHeading(raw);

        // Assert: the text changed, but its anchor did not
        Assert.NotEqual(raw, escaped);
        Assert.Equal(
            PageAnchorAllocator.Slug(raw),
            PageAnchorAllocator.Slug(escaped));
    }

    /// <summary>
    ///     Validates that a dollar sign (GitHub math) and a trailing number sign that a heading would
    ///     strip as its closing sequence are escaped in a name or default value, while balanced array
    ///     brackets stay compact and the slug is unchanged.
    /// </summary>
    [Fact]
    public void DotNetEmitter_EscapeMarkdownHeading_DollarAndClosingHash_AreEscaped()
    {
        // Arrange / Act: a default value with a dollar sign, and text ending in a closing hash run
        var dollar = DotNetEmitter.EscapeMarkdownHeading("Price(int[] values, string unit = \"$\")");
        var hash = DotNetEmitter.EscapeMarkdownHeading("Tag(string s) #");

        // Assert: only the dollar sign and the first closing hash get a backslash
        Assert.Equal("Price(int[] values, string unit = \"\\$\")", dollar);
        Assert.Equal(@"Tag(string s) \#", hash);
        Assert.Equal(PageAnchorAllocator.Slug("Tag(string s) #"), PageAnchorAllocator.Slug(hash));
    }

    /// <summary>Finds the member of a fixture type whose metadata name ends with <paramref name="nameSuffix"/>.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="typeFullName">The metadata full name of the type.</param>
    /// <param name="nameSuffix">The end of the member's metadata name.</param>
    /// <returns>The single matching member.</returns>
    private static IMemberDefinition FindExplicitMember(AssemblyDefinition assembly, string typeFullName, string nameSuffix) =>
        DotNetEmitter.GetCandidateMembers(assembly.MainModule.GetType(typeFullName))
            .Single(m => m.Name.EndsWith(nameSuffix, StringComparison.Ordinal));

    // =========================================================================
    // Function pointer types
    // =========================================================================

    /// <summary>
    ///     Validates that every member of the function pointer fixture gets the member ID the compiler
    ///     writes, which has nothing at all for a function pointer type, so its documentation is found.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildMemberId_FunctionPointerMembers_MatchCompilerXmlDocIds()
    {
        // Arrange: the compiler's IDs from the fixture XML documentation file
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var compilerIds = System.Xml.Linq.XDocument.Load(FixturePaths.GetFixtureXmlDoc())
            .Descendants("member")
            .Select(m => (string?)m.Attribute("name"))
            .ToHashSet(StringComparer.Ordinal);
        var members = DotNetEmitter.GetCandidateMembers(assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.FunctionPointerShapes"))
            .Where(m => m.Name != DotNetEmitter.ConstructorMethodName)
            .ToList();

        // Act
        var ids = members.Select(DotNetEmitter.BuildMemberId).ToList();

        // Assert: every ID is the compiler's, including these exact shapes
        Assert.All(ids, id => Assert.Contains(id, compilerIds));
        Assert.Contains("M:ApiMark.DotNet.Fixtures.FunctionPointerShapes.Invoke(,,)", ids);
        Assert.Contains("M:ApiMark.DotNet.Fixtures.FunctionPointerShapes.Map``1()", ids);
        Assert.Contains("M:ApiMark.DotNet.Fixtures.FunctionPointerShapes.Store([],@,*,System.Int32)", ids);
        Assert.Contains("M:ApiMark.DotNet.Fixtures.FunctionPointerShapes.op_Addition(ApiMark.DotNet.Fixtures.FunctionPointerShapes,)", ids);
        Assert.Contains("M:ApiMark.DotNet.Fixtures.FunctionPointerShapes.op_Explicit(ApiMark.DotNet.Fixtures.FunctionPointerShapes)~", ids);
    }

    /// <summary>
    ///     Validates that a function pointer type is written as nothing in a documentation ID, with the
    ///     array, by-reference, and pointer decorations around it kept.
    /// </summary>
    [Fact]
    public void DotNetEmitter_ToXmlDocTypeName_FunctionPointerDecorations_WritesEmptyType()
    {
        // Arrange
        var module = ModuleDefinition.CreateModule("FunctionPointerIds", ModuleKind.Dll);
        var functionPointer = new FunctionPointerType { ReturnType = module.TypeSystem.Void };
        functionPointer.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));

        // Act / Assert
        Assert.Equal(string.Empty, DotNetEmitter.ToXmlDocTypeName(functionPointer));
        Assert.Equal("[]", DotNetEmitter.ToXmlDocTypeName(new ArrayType(functionPointer)));
        Assert.Equal("@", DotNetEmitter.ToXmlDocTypeName(new ByReferenceType(functionPointer)));
        Assert.Equal("*", DotNetEmitter.ToXmlDocTypeName(new PointerType(functionPointer)));
        Assert.Equal("[0:,0:]", DotNetEmitter.ToXmlDocTypeName(new ArrayType(functionPointer, 2)));
    }

    /// <summary>
    ///     Validates the C# signatures of fields, a property, methods (with a by-reference return and
    ///     parameters that are arrays, references, and pointers of function pointers), and operators
    ///     that use function pointer types.
    /// </summary>
    /// <param name="memberName">The member name in <c>FunctionPointerShapes</c>.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("Callback", "public delegate*<int, void> Callback")]
    [InlineData("Converter", "public delegate*<int, string?> Converter { get; set; }")]
    [InlineData("Invoke", "public void Invoke(delegate*<int, void> f, delegate* unmanaged[Cdecl]<int, int> g, delegate*<ref int, out string?, in int, void> h)")]
    [InlineData("Map", "public void Map<T>(delegate*<T, T[], List<T>, void> f)")]
    [InlineData("Store", "public void Store(delegate*<int, void>[] a, ref delegate*<int, void> r, delegate*<int, void>* p, int x)")]
    [InlineData("Get", "public delegate*<int, void> Get()")]
    [InlineData("GetCallbackRef", "public ref delegate*<int, void> GetCallbackRef()")]
    [InlineData("op_Addition", "public static FunctionPointerShapes operator +(FunctionPointerShapes left, delegate*<int, void> right)")]
    [InlineData("op_Explicit", "public static explicit operator delegate*<int, void>(FunctionPointerShapes value)")]
    public void DotNetEmitter_BuildMemberSignature_FunctionPointerMembers_RenderCSharp(string memberName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindFixtureMember(assembly, "FunctionPointerShapes", memberName);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that an overload heading names a function pointer parameter and a conversion
    ///     target in C# syntax instead of the metadata name <c>method</c>.
    /// </summary>
    [Fact]
    public void DotNetEmitter_GetMemberDisplayName_FunctionPointerParameters_RenderCSharp()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var invoke = FindFixtureMember(assembly, "FunctionPointerShapes", "Invoke");
        var conversion = FindFixtureMember(assembly, "FunctionPointerShapes", "op_Explicit");

        // Act
        var invokeName = DotNetEmitter.GetMemberDisplayName(invoke);
        var conversionName = DotNetEmitter.GetMemberDisplayName(conversion);

        // Assert
        Assert.Equal("Invoke(delegate*<int, void>, delegate* unmanaged[Cdecl]<int, int>, delegate*<ref int, out string?, in int, void>)", invokeName);
        Assert.Equal("explicit operator delegate*<int, void>(FunctionPointerShapes)", conversionName);
    }

    // =========================================================================
    // Nullable annotations on base and interface type arguments
    // =========================================================================

    /// <summary>
    ///     Validates that the display name of an explicit implementation shows the nullable annotations
    ///     of the interface's type arguments as the type declares them, and invents none in an
    ///     oblivious context.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    /// <param name="nameSuffix">The end of the member's metadata name.</param>
    /// <param name="expected">The exact expected display name.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.NullableEquatable", ".Equals", "IEquatable<NullableEquatable?>.Equals(NullableEquatable?)")]
    [InlineData("ApiMark.DotNet.Fixtures.NullableEquatable", ".CompareTo", "IComparable<NullableEquatable>.CompareTo(NullableEquatable?)")]
    [InlineData("ApiMark.DotNet.Fixtures.NullableListHost", ".Item", "IReadOnlyList<string?>.Item[int]")]
    [InlineData("ApiMark.DotNet.Fixtures.NullableListHost", "<System.String>.GetEnumerator", "IEnumerable<string?>.GetEnumerator()")]
    [InlineData("ApiMark.DotNet.Fixtures.ObliviousEquatable", ".Equals", "IEquatable<ObliviousEquatable>.Equals(ObliviousEquatable)")]
    public void DotNetEmitter_GetMemberDisplayName_ExplicitNullableInterfaceArguments_ShowAnnotations(string typeFullName, string nameSuffix, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindExplicitMember(assembly, typeFullName, nameSuffix);

        // Act
        var name = DotNetEmitter.GetMemberDisplayName(member);

        // Assert
        Assert.Equal(expected, name);
    }

    /// <summary>
    ///     Validates that the signature of an explicit implementation declares the interface with the
    ///     nullable annotations of its type arguments.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    /// <param name="nameSuffix">The end of the member's metadata name.</param>
    /// <param name="expected">The exact expected signature.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.NullableEquatable", ".Equals", "bool IEquatable<NullableEquatable?>.Equals(NullableEquatable? other)")]
    [InlineData("ApiMark.DotNet.Fixtures.NullableListHost", ".Item", "string? IReadOnlyList<string?>.this[int index] { get; }")]
    [InlineData("ApiMark.DotNet.Fixtures.ObliviousEquatable", ".Equals", "bool IEquatable<ObliviousEquatable>.Equals(ObliviousEquatable other)")]
    public void DotNetEmitter_BuildMemberSignature_ExplicitNullableInterface_ShowsAnnotation(string typeFullName, string nameSuffix, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindExplicitMember(assembly, typeFullName, nameSuffix);

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(member, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that a type declaration shows the nullable annotations of the base class's and each
    ///     interface's type arguments as declared, and none in an oblivious context.
    /// </summary>
    /// <param name="typeName">The fixture type name.</param>
    /// <param name="expected">The exact expected declaration.</param>
    [Theory]
    [InlineData("NullableEquatable", "public sealed class NullableEquatable : NullableBase<string?>, IEquatable<NullableEquatable?>, IComparable<NullableEquatable>")]
    [InlineData("ObliviousEquatable", "public sealed class ObliviousEquatable : NullableBase<string>, IEquatable<ObliviousEquatable>")]
    public void DotNetEmitter_BuildTypeSignature_NullableInterfaceAndBaseArguments_ShowAnnotations(string typeName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.Types.Single(t => t.Name == typeName);

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal(expected, signature);
    }

    // =========================================================================
    // Visibility of explicit interface implementations
    // =========================================================================

    /// <summary>
    ///     Validates that an explicit interface implementation is visible at a tier exactly when the
    ///     interface member it implements is: the interface's accessibility (public, protected, protected
    ///     internal, private protected, private, internal), each type it is nested in, its type arguments
    ///     (a public generic interface over an internal type), and the C# 8 accessibility of the
    ///     interface member itself (protected, internal), while ordinary members keep their own rule.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the implementing fixture type.</param>
    /// <param name="nameSuffix">The end of the member's metadata name.</param>
    /// <param name="tier">The visibility tier.</param>
    /// <param name="expected">Whether the member is visible at <paramref name="tier"/>.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPublicHook.Hook", ApiVisibility.Public, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPublicHook.Level", ApiVisibility.Public, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IProtectedHook.Hook", ApiVisibility.Public, false)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IProtectedHook.Hook", ApiVisibility.PublicAndProtected, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IProtectedInternalHook.Hook", ApiVisibility.Public, false)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IProtectedInternalHook.Hook", ApiVisibility.PublicAndProtected, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPrivateProtectedHook.Hook", ApiVisibility.PublicAndProtected, false)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPrivateProtectedHook.Hook", ApiVisibility.All, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPrivateHook.Hook", ApiVisibility.PublicAndProtected, false)]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPrivateHook.Hook", ApiVisibility.All, true)]
    [InlineData("ApiMark.DotNet.Fixtures.DerivedImplementer/Worker", "IProtectedHook.Hook", ApiVisibility.Public, false)]
    [InlineData("ApiMark.DotNet.Fixtures.DerivedImplementer/Worker", "IProtectedHook.Hook", ApiVisibility.PublicAndProtected, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer", "IInternalContract.Run", ApiVisibility.PublicAndProtected, false)]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer", "IInternalContract.Run", ApiVisibility.All, true)]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer", "IGenericContract<ApiMark.DotNet.Fixtures.InternalPayload>.Run", ApiVisibility.PublicAndProtected, false)]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer", "IGenericContract<System.String>.Run", ApiVisibility.Public, true)]
    [InlineData("ApiMark.DotNet.Fixtures.MixedAccessImplementer", "IMixedAccessContract.Run", ApiVisibility.Public, true)]
    [InlineData("ApiMark.DotNet.Fixtures.MixedAccessImplementer", "IMixedAccessContract.Hook", ApiVisibility.Public, false)]
    [InlineData("ApiMark.DotNet.Fixtures.MixedAccessImplementer", "IMixedAccessContract.Hook", ApiVisibility.PublicAndProtected, true)]
    [InlineData("ApiMark.DotNet.Fixtures.MixedAccessImplementer", "IMixedAccessContract.Track", ApiVisibility.PublicAndProtected, false)]
    [InlineData("ApiMark.DotNet.Fixtures.MixedAccessImplementer", "IMixedAccessContract.Track", ApiVisibility.All, true)]
    public void DotNetEmitter_IsMemberVisibleAtTier_ExplicitImplementations_FollowInterfaceVisibility(
        string typeFullName,
        string nameSuffix,
        ApiVisibility tier,
        bool expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var member = FindExplicitMember(assembly, typeFullName, nameSuffix);

        // Act
        var visible = DotNetEmitter.IsMemberVisibleAtTier(member, tier);

        // Assert
        Assert.Equal(expected, visible);
    }

    /// <summary>
    ///     Validates that ordinary members keep their own accessibility rule under the shared tier check:
    ///     a public method is visible at every tier, a protected one from PublicAndProtected on.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsMemberVisibleAtTier_OrdinaryMembers_UseOwnAccessibility()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var plain = FindFixtureMember(assembly, "ShapeBase", "Plain");
        var protectedMethod = FindFixtureMember(assembly, "ShapeBase", "OnResized");

        // Act / Assert
        Assert.True(DotNetEmitter.IsMemberVisibleAtTier(plain, ApiVisibility.Public));
        Assert.False(DotNetEmitter.IsMemberVisibleAtTier(protectedMethod, ApiVisibility.Public));
        Assert.True(DotNetEmitter.IsMemberVisibleAtTier(protectedMethod, ApiVisibility.PublicAndProtected));
    }

    /// <summary>
    ///     Validates the type rule behind the tier check: a generic parameter is visible, an array
    ///     follows its element, and a type whose assembly cannot be loaded is taken to be visible.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsTypeVisibleAtTier_SpecialAndUnresolvableTypes_FollowElementOrDefaultVisible()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var module = assembly.MainModule;
        var internalPayload = module.GetType("ApiMark.DotNet.Fixtures.InternalPayload");
        var genericParameter = module.GetType("ApiMark.DotNet.Fixtures.IGenericContract`1").GenericParameters[0];
        var missing = new TypeReference("Missing.Lib", "Gone", module, new AssemblyNameReference("Missing.Lib", new Version(1, 0)));

        // Act / Assert
        Assert.True(DotNetEmitter.IsTypeVisibleAtTier(genericParameter, ApiVisibility.Public));
        Assert.False(DotNetEmitter.IsTypeVisibleAtTier(new ArrayType(internalPayload), ApiVisibility.Public));
        Assert.True(DotNetEmitter.IsTypeVisibleAtTier(new ArrayType(internalPayload), ApiVisibility.All));
        Assert.True(DotNetEmitter.IsTypeVisibleAtTier(missing, ApiVisibility.Public));
    }

    /// <summary>
    ///     Validates that a type whose assembly cannot be loaded is looked up only once: later checks of
    ///     the same type, and of another type of that assembly, are answered without asking the assembly
    ///     resolver again, and still treat the type as visible.
    /// </summary>
    [Fact]
    public void DotNetEmitter_IsTypeVisibleAtTier_UnresolvableAssemblyCheckedTwice_ResolverAskedOnce()
    {
        // Arrange: read the fixture with a resolver that knows no assembly
        using var resolver = new MissingAssemblyResolver();
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll(), new ReaderParameters { AssemblyResolver = resolver });
        var module = assembly.MainModule;
        var scope = new AssemblyNameReference("Missing.Lib", new Version(1, 0));
        var gone = new TypeReference("Missing.Lib", "Gone", module, scope);
        var other = new TypeReference("Missing.Lib", "Other", module, scope);

        // Act
        var first = DotNetEmitter.IsTypeVisibleAtTier(gone, ApiVisibility.Public);
        var second = DotNetEmitter.IsTypeVisibleAtTier(gone, ApiVisibility.PublicAndProtected);
        var third = DotNetEmitter.IsTypeVisibleAtTier(other, ApiVisibility.Public);

        // Assert
        Assert.True(first && second && third);
        Assert.Equal(1, resolver.Requests);
    }

    /// <summary>An assembly resolver that knows no assembly and counts how often it is asked.</summary>
    private sealed class MissingAssemblyResolver : IAssemblyResolver
    {
        /// <summary>Gets the number of resolution requests received.</summary>
        public int Requests { get; private set; }

        /// <summary>Counts the request and fails it, as a resolver does for an assembly it cannot find.</summary>
        /// <param name="name">The requested assembly.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="AssemblyResolutionException">Always.</exception>
        public AssemblyDefinition Resolve(AssemblyNameReference name)
        {
            Requests++;
            throw new AssemblyResolutionException(name);
        }

        /// <summary>Counts the request and fails it, as a resolver does for an assembly it cannot find.</summary>
        /// <param name="name">The requested assembly.</param>
        /// <param name="parameters">The reader parameters (unused).</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="AssemblyResolutionException">Always.</exception>
        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) => Resolve(name);

        /// <summary>Releases nothing: the resolver holds no assemblies.</summary>
        public void Dispose()
        {
        }
    }

    /// <summary>
    ///     Validates that an explicit property shows both of its accessors, private in metadata, at a tier
    ///     where its interface is visible.
    /// </summary>
    [Fact]
    public void DotNetEmitter_BuildPropertySignature_ExplicitPropertyAtPublicTier_ShowsAccessors()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var level = FindExplicitMember(assembly, "ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", "IPublicHook.Level");

        // Act
        var signature = DotNetEmitter.BuildMemberSignature(level, "ApiMark.DotNet.Fixtures", ApiVisibility.Public);

        // Assert
        Assert.Equal("int IPublicHook.Level { get; set; }", signature);
    }

    /// <summary>
    ///     Validates that a type declaration lists only the interfaces visible at the documentation tier:
    ///     no internal, private, or private protected interface and none built from an internal type
    ///     below All, protected and protected internal interfaces from PublicAndProtected on.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the fixture type.</param>
    /// <param name="tier">The visibility tier.</param>
    /// <param name="expected">The exact expected declaration.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer", ApiVisibility.Public, "public class ContractImplementer : IGenericContract<string>")]
    [InlineData("ApiMark.DotNet.Fixtures.ContractImplementer", ApiVisibility.All, "public class ContractImplementer : IInternalContract, IGenericContract<InternalPayload>, IGenericContract<string>")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", ApiVisibility.Public, "public class Implementer : IPublicHook")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", ApiVisibility.PublicAndProtected, "public class Implementer : IPublicHook, IProtectedHook, IProtectedInternalHook")]
    [InlineData("ApiMark.DotNet.Fixtures.ExplicitVisibilityHost/Implementer", ApiVisibility.All, "public class Implementer : IPublicHook, IProtectedHook, IProtectedInternalHook, IPrivateProtectedHook, IPrivateHook")]
    public void DotNetEmitter_BuildTypeSignature_InterfacesNotVisibleAtTier_Omitted(string typeFullName, ApiVisibility tier, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.GetType(typeFullName);

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures", tier);

        // Assert
        Assert.Equal(expected, signature);
    }

    /// <summary>
    ///     Validates that a type declaration lists the interfaces of the type's own interface table, the
    ///     interfaces it declares followed by their base interfaces, and no interface that it implements
    ///     only through its base class.
    /// </summary>
    /// <param name="typeFullName">The metadata full name of the fixture type.</param>
    /// <param name="expected">The exact expected declaration.</param>
    [Theory]
    [InlineData("ApiMark.DotNet.Fixtures.InterfaceTableBase", "public class InterfaceTableBase : IInterfaceTableContract, IInterfaceTableBaseContract")]
    [InlineData("ApiMark.DotNet.Fixtures.InterfaceTableDerived", "public class InterfaceTableDerived : InterfaceTableBase")]
    public void DotNetEmitter_BuildTypeSignature_InterfaceTable_ListsDeclaredAndBaseInterfacesOnly(string typeFullName, string expected)
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var type = assembly.MainModule.GetType(typeFullName);

        // Act
        var signature = DotNetEmitter.BuildTypeSignature(type, "ApiMark.DotNet.Fixtures", ApiVisibility.Public);

        // Assert
        Assert.Equal(expected, signature);
    }
}
