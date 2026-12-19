using System.Reflection;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;
using GenericParameterAttributes = Mono.Cecil.GenericParameterAttributes;
using MethodAttributes = Mono.Cecil.MethodAttributes;
using ParameterAttributes = Mono.Cecil.ParameterAttributes;
using TypeAttributes = Mono.Cecil.TypeAttributes;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="TypeNameSimplifier"/>.</summary>
public class TypeNameSimplifierTests
{
    /// <summary>Fixture assembly shared across all tests in this class.</summary>
    private static readonly AssemblyDefinition FixtureAssembly =
        AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());

    /// <summary>Resolves a type by simple name from the fixture assembly.</summary>
    /// <param name="name">The simple (unqualified) type name to look up.</param>
    /// <returns>The matching <see cref="TypeDefinition"/>.</returns>
    private static TypeDefinition GetType(string name) =>
        FixtureAssembly.MainModule.Types.First(t => t.Name == name);

    /// <summary>Validates that all 16 CLR primitive type names are simplified to their C# keyword aliases.</summary>
    [Theory]
    [InlineData("System.Boolean", "bool")]
    [InlineData("System.Byte", "byte")]
    [InlineData("System.SByte", "sbyte")]
    [InlineData("System.Int16", "short")]
    [InlineData("System.UInt16", "ushort")]
    [InlineData("System.Int32", "int")]
    [InlineData("System.UInt32", "uint")]
    [InlineData("System.Int64", "long")]
    [InlineData("System.UInt64", "ulong")]
    [InlineData("System.Single", "float")]
    [InlineData("System.Double", "double")]
    [InlineData("System.Decimal", "decimal")]
    [InlineData("System.Char", "char")]
    [InlineData("System.String", "string")]
    [InlineData("System.Object", "object")]
    [InlineData("System.Void", "void")]
    public void TypeNameSimplifier_Simplify_Primitives_RenderLanguageAliases(string clrName, string expected)
    {
        // Arrange: construct a TypeReference from the CLR full name using the fixture module
        var parts = clrName.Split('.');
        var ns = string.Join('.', parts[..^1]);
        var name = parts[^1];
        var typeRef = new TypeReference(ns, name, FixtureAssembly.MainModule, null);

        // Act
        var result = TypeNameSimplifier.Simplify(typeRef, "ApiMark.DotNet.Fixtures");

        // Assert: CLR primitive name is replaced by the C# keyword alias
        Assert.Equal(expected, result);
    }

    /// <summary>Validates that array types are rendered using C# bracket notation rather than CLR array syntax.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ArrayType_ReturnsBracketNotation()
    {
        // Arrange: GetNames() returns string[]
        var arrayClass = GetType("ArrayAndNullableClass");
        var getNamesMethod = arrayClass.Methods.First(m => m.Name == "GetNames");
        var returnType = getNamesMethod.ReturnType;

        // Act
        var result = TypeNameSimplifier.Simplify(returnType, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("string[]", result);
    }

    /// <summary>
    ///     Validates that a byref parameter type (Cecil's <see cref="ByReferenceType"/>, used for
    ///     <c>ref</c>/<c>out</c>/<c>in</c> parameters) is unwrapped to its element type name rather
    ///     than rendering the raw trailing <c>&amp;</c> marker.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ByReferenceType_UnwrapsToElementTypeName()
    {
        // Arrange: construct a byref wrapper around SampleClass, as Cecil does for ref/out/in parameters
        var sampleClass = GetType("SampleClass");
        var byRefType = new ByReferenceType(sampleClass);

        // Act
        var result = TypeNameSimplifier.Simplify(byRefType, "ApiMark.DotNet.Fixtures");

        // Assert: the "&" marker must not appear in the simplified name
        Assert.Equal("SampleClass", result);
    }

    /// <summary>
    ///     Validates that a custom modifier (Cecil's <see cref="RequiredModifierType"/>, used for the
    ///     <c>modreq(InAttribute)</c> the compiler wraps around an <c>in</c> parameter of a virtual
    ///     member) is unwrapped together with the by-reference wrapper, so no IL modifier text appears.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_RequiredModifierAroundByReference_UnwrapsToElementTypeName()
    {
        // Arrange: construct "SampleClass& modreq(InAttribute)", as Cecil reads a virtual `in` parameter
        var sampleClass = GetType("SampleClass");
        var inAttribute = sampleClass.Module.ImportReference(typeof(System.Runtime.InteropServices.InAttribute));
        var modifiedType = new RequiredModifierType(inAttribute, new ByReferenceType(sampleClass));

        // Act
        var result = TypeNameSimplifier.Simplify(modifiedType, "ApiMark.DotNet.Fixtures");

        // Assert: neither the "&" marker nor the modifier text may appear in the simplified name
        Assert.Equal("SampleClass", result);
    }

    /// <summary>Validates that <c>Nullable&lt;T&gt;</c> value types are rendered as <c>T?</c>.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullableValueTypes_UseQuestionMarkForm()
    {
        // Arrange: GetCount() returns int? (Nullable<int>)
        var arrayClass = GetType("ArrayAndNullableClass");
        var getCountMethod = arrayClass.Methods.First(m => m.Name == "GetCount");
        var returnType = getCountMethod.ReturnType;

        // Act
        var result = TypeNameSimplifier.Simplify(returnType, "ApiMark.DotNet.Fixtures");

        // Assert: Nullable<int> renders as int?
        Assert.Equal("int?", result);
    }

    /// <summary>Validates that types from well-known namespaces are rendered without their namespace prefix.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_WellKnownNamespaceTypes_RenderWithoutNamespace()
    {
        // Arrange: GetList() returns List<string> (System.Collections.Generic.List)
        var arrayClass = GetType("ArrayAndNullableClass");
        var getListMethod = arrayClass.Methods.First(m => m.Name == "GetList");
        var returnType = getListMethod.ReturnType;

        // Act
        var result = TypeNameSimplifier.Simplify(returnType, "ApiMark.DotNet.Fixtures");

        // Assert: System.Collections.Generic prefix is stripped
        Assert.Equal("List<string>", result);
    }

    /// <summary>Validates that types in the same namespace as the context drop their shared namespace prefix.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ContextNamespaceTypes_RenderWithoutSharedPrefix()
    {
        // Arrange: get a type from ApiMark.DotNet.Fixtures namespace and use same namespace as context
        var sampleClass = GetType("SampleClass");
        // SampleClass is in ApiMark.DotNet.Fixtures — when context is same namespace, just the name
        var typeRef = (TypeReference)sampleClass;

        // Act: context namespace matches the type's namespace
        var result = TypeNameSimplifier.Simplify(typeRef, "ApiMark.DotNet.Fixtures");

        // Assert: shared namespace prefix is stripped
        Assert.Equal("SampleClass", result);
    }

    /// <summary>Validates that generic type arguments are recursively simplified along with their container type.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_GenericArguments_AreSimplifiedRecursively()
    {
        // Arrange: GetAsync() returns Task<bool>
        var arrayClass = GetType("ArrayAndNullableClass");
        var getAsyncMethod = arrayClass.Methods.First(m => m.Name == "GetAsync");
        var returnType = getAsyncMethod.ReturnType;

        // Act
        var result = TypeNameSimplifier.Simplify(returnType, "ApiMark.DotNet.Fixtures");

        // Assert: Task from System.Threading.Tasks is simplified; bool is a C# alias
        Assert.Equal("Task<bool>", result);
    }

    /// <summary>Validates that a non-annotated reference type does not spuriously receive a <c>?</c> suffix.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NonAnnotatedReferenceType_DoesNotAppendQuestionMark()
    {
        // Arrange: a plain reference type (string) in the fixture assembly
        // Non-nullable reference types must NOT receive a spurious ? suffix.
        // The TypeNameSimplifier checks NullableAttribute on TypeDefinition;
        // a bare string TypeReference carries no NullableAttribute so no ? is appended.
        var sampleClass = GetType("SampleClass");
        var nameProperty = sampleClass.Properties.First(p => p.Name == "Name");
        var propertyType = nameProperty.PropertyType; // System.String (not nullable at type level)

        // Act
        var result = TypeNameSimplifier.Simplify(propertyType, "ApiMark.DotNet.Fixtures");

        // Assert: non-annotated reference type does not get a spurious ? suffix
        Assert.Equal("string", result);
    }

    /// <summary>Validates that a reference type passed with <c>isNullableAnnotated: true</c> receives a <c>?</c> suffix.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullableAnnotatedReferenceType_AppendsQuestionMark()
    {
        // Arrange: use a plain string TypeReference and simulate a NullableAttribute(2) annotation.
        // In production, DotNetGenerator detects NullableAttribute on the enclosing member and passes
        // isNullableAnnotated: true because Mono.Cecil stores the annotation on the member, not the type.
        var sampleClass = GetType("SampleClass");
        var nameProperty = sampleClass.Properties.First(p => p.Name == "Name");
        var propertyType = nameProperty.PropertyType; // System.String

        // Act: pass isNullableAnnotated = true to exercise Rule 7
        var result = TypeNameSimplifier.Simplify(propertyType, "ApiMark.DotNet.Fixtures", isNullableAnnotated: true);

        // Assert: the ? suffix is appended because string is a reference type
        Assert.Equal("string?", result);
    }

    /// <summary>Validates that passing <c>null</c> as the context namespace does not throw.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullContextNamespace_DoesNotThrow()
    {
        // Arrange: any type reference
        var typeRef = FixtureAssembly.MainModule.TypeSystem.String;

        // Act: passing null as contextNamespace must not throw — safe fallback expected
        var result = TypeNameSimplifier.Simplify(typeRef, null!);

        // Assert: a non-null result is returned
        Assert.NotNull(result);
    }

    /// <summary>Validates that a multi-dimensional array type is rendered with the correct rank suffix.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_MultiDimensionalArray_AppendsRankSuffix()
    {
        // Arrange: construct a rank-2 int array (int[,]) using Mono.Cecil
        var rank2Array = new ArrayType(FixtureAssembly.MainModule.TypeSystem.Int32, 2);

        // Act
        var result = TypeNameSimplifier.Simplify(rank2Array, "");

        // Assert: rank-2 int array must simplify to "int[,]"
        Assert.Equal("int[,]", result);
    }

    /// <summary>
    ///     Validates that a type in a namespace nested under the context namespace has the
    ///     shared prefix stripped, leaving only the unshared suffix prepended to the type name.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ContextNamespaceTypes_NestedNamespace_StripsSharedPrefix()
    {
        // Arrange: context = "A.B", type namespace = "A.B.C", type name = "FooType"
        // Expected: the shared "A.B." prefix is stripped, leaving "C.FooType"
        var typeRef = new TypeReference("A.B.C", "FooType", FixtureAssembly.MainModule, null);

        // Act
        var result = TypeNameSimplifier.Simplify(typeRef, "A.B");

        // Assert: shared "A.B." prefix is stripped; only "C.FooType" remains
        Assert.Equal("C.FooType", result);
    }

    // =========================================================================
    // Nullability oracle: compare against System.Reflection.NullabilityInfoContext
    // =========================================================================

    /// <summary>Fixture types whose members are compared against the reflection oracle.</summary>
    private static readonly string[] OracleTypeNames =
    [
        "NullabilityDiagramElement",
        "NullabilityMostlyNullableElement",
        "NullabilityObliviousElement",
        "ArrayAndNullableClass",
    ];

    /// <summary>Renders a reflection type using <see cref="NullabilityInfo"/> in the same style as <see cref="TypeNameSimplifier"/>.</summary>
    /// <param name="type">The reflection type.</param>
    /// <param name="info">The nullability info for the type position.</param>
    /// <returns>The rendered type name.</returns>
    private static string RenderOracle(Type type, NullabilityInfo info)
    {
        if (type.IsByRef)
        {
            return RenderOracle(type.GetElementType()!, info.ElementType ?? info);
        }

        var question = info.ReadState == NullabilityState.Nullable && !type.IsGenericParameter ? "?" : string.Empty;
        if (type.IsArray)
        {
            return RenderOracle(type.GetElementType()!, info.ElementType!) + "[]" + question;
        }

        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying != null)
        {
            return RenderOracle(underlying, info) + "?";
        }

        if (type.IsGenericType)
        {
            var name = type.Name.Substring(0, type.Name.IndexOf('`'));
            var args = string.Join(", ", type.GetGenericArguments().Select((a, i) => RenderOracle(a, info.GenericTypeArguments[i])));
            return $"{name}<{args}>{(type.IsValueType ? string.Empty : question)}";
        }

        var simple = type == typeof(string) ? "string" : type == typeof(int) ? "int" : type == typeof(bool) ? "bool" : type.Name;
        return simple + (type.IsValueType ? string.Empty : question);
    }

    /// <summary>Validates that nullable flags rendered for every fixture member agree with the reflection oracle.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullabilityFixtures_MatchReflectionOracle()
    {
        // Arrange
        var context = new NullabilityInfoContext();
        var reflectionAssembly = typeof(Fixtures.SampleClass).Assembly;
        const string ns = "ApiMark.DotNet.Fixtures";
        var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var mismatches = new List<string>();
        var compared = 0;

        void Compare(string where, string expected, string actual)
        {
            compared++;
            if (expected != actual)
            {
                mismatches.Add($"{where}: expected '{expected}' but was '{actual}'");
            }
        }

        foreach (var typeName in OracleTypeNames)
        {
            var cecilType = FixtureAssembly.MainModule.Types.Single(t => t.Name == typeName);
            var reflectionType = reflectionAssembly.GetTypes().Single(t => t.Name == typeName);

            foreach (var prop in reflectionType.GetProperties(flags))
            {
                var cecilProp = cecilType.Properties.Single(p => p.Name == prop.Name);
                Compare(
                    $"{typeName}.{prop.Name}",
                    RenderOracle(prop.PropertyType, context.Create(prop)),
                    TypeNameSimplifier.Simplify(cecilProp.PropertyType, ns, DotNetEmitter.CreateNullability(cecilProp.CustomAttributes, cecilProp)));
            }

            foreach (var field in reflectionType.GetFields(flags))
            {
                var cecilField = cecilType.Fields.Single(f => f.Name == field.Name);
                Compare(
                    $"{typeName}.{field.Name}",
                    RenderOracle(field.FieldType, context.Create(field)),
                    TypeNameSimplifier.Simplify(cecilField.FieldType, ns, DotNetEmitter.CreateNullability(cecilField.CustomAttributes, cecilField)));
            }

            foreach (var evt in reflectionType.GetEvents(flags))
            {
                var cecilEvent = cecilType.Events.Single(e => e.Name == evt.Name);
                Compare(
                    $"{typeName}.{evt.Name}",
                    RenderOracle(evt.EventHandlerType!, context.Create(evt)),
                    TypeNameSimplifier.Simplify(cecilEvent.EventType, ns, DotNetEmitter.CreateNullability(cecilEvent.CustomAttributes, cecilEvent)));
            }

            foreach (var method in reflectionType.GetMethods(flags).Where(m => !m.IsSpecialName))
            {
                var cecilMethod = cecilType.Methods.Single(m => m.Name == method.Name);
                Compare(
                    $"{typeName}.{method.Name} return",
                    RenderOracle(method.ReturnType, context.Create(method.ReturnParameter)),
                    TypeNameSimplifier.Simplify(cecilMethod.ReturnType, ns, DotNetEmitter.CreateNullability(cecilMethod.MethodReturnType.CustomAttributes, cecilMethod)));

                foreach (var parameter in method.GetParameters())
                {
                    var cecilParameter = cecilMethod.Parameters.Single(p => p.Name == parameter.Name);
                    Compare(
                        $"{typeName}.{method.Name}({parameter.Name})",
                        RenderOracle(parameter.ParameterType, context.Create(parameter)),
                        TypeNameSimplifier.Simplify(cecilParameter.ParameterType, ns, DotNetEmitter.CreateNullability(cecilParameter.CustomAttributes, cecilMethod)));
                }
            }
        }

        // Assert
        Assert.True(compared > 30, $"Expected the oracle to compare many positions but compared {compared}.");
        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
    }

    /// <summary>Validates the nullable annotations on generic arguments of a function-typed property.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_FuncWithNullableResult_AnnotatesInnerAndOuter()
    {
        // Arrange
        var type = GetType("NullabilityDiagramElement");
        var method = type.Methods.Single(m => m.Name == "Style");

        // Act
        var result = TypeNameSimplifier.Simplify(
            method.ReturnType,
            "ApiMark.DotNet.Fixtures",
            DotNetEmitter.CreateNullability(method.MethodReturnType.CustomAttributes, method));

        // Assert
        Assert.Equal("Func<NullWire, NullWireStyle?>?", result);
    }

    /// <summary>Validates that nullable annotations on generic type parameters are rendered (reflection reports unconstrained parameters as always nullable, so no oracle).</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_GenericParameterAnnotations_RenderQuestionMarks()
    {
        // Arrange
        var type = GetType("NullabilityGenericElement`1");
        string Render(string name)
        {
            var p = type.Properties.Single(x => x.Name == name);
            return TypeNameSimplifier.Simplify(p.PropertyType, "ApiMark.DotNet.Fixtures", DotNetEmitter.CreateNullability(p.CustomAttributes, p));
        }

        // Act / Assert
        Assert.Equal("T?", Render("Value"));
        Assert.Equal("List<T>", Render("Items"));
        Assert.Equal("List<T?>?", Render("MaybeItems"));
    }

    // =========================================================================
    // Synthesized Cecil types (no fixture dependency for the type shapes under test)
    // =========================================================================

    /// <summary>Synthesized module that owns every type reference created by the synthesized-type tests.</summary>
    private static readonly ModuleDefinition SynthModule =
        ModuleDefinition.CreateModule("TypeNameSimplifierSynth", ModuleKind.Dll);

    /// <summary>Creates a synthesized nullability attribute with a single byte argument.</summary>
    /// <param name="attributeName">The simple attribute type name.</param>
    /// <param name="value">The byte argument.</param>
    /// <returns>The custom attribute.</returns>
    private static CustomAttribute MakeByteAttribute(string attributeName, byte value)
    {
        var attrType = new TypeReference("System.Runtime.CompilerServices", attributeName, SynthModule, SynthModule.TypeSystem.CoreLibrary);
        var ctor = new MethodReference(".ctor", SynthModule.TypeSystem.Void, attrType);
        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(SynthModule.TypeSystem.Byte, value));
        return attribute;
    }

    /// <summary>Creates a synthesized <c>NullableAttribute</c> with a per-position byte array.</summary>
    /// <param name="flags">The per-position flags.</param>
    /// <returns>The custom attribute.</returns>
    private static CustomAttribute MakeFlagArrayAttribute(params byte[] flags)
    {
        var attrType = new TypeReference("System.Runtime.CompilerServices", "NullableAttribute", SynthModule, SynthModule.TypeSystem.CoreLibrary);
        var ctor = new MethodReference(".ctor", SynthModule.TypeSystem.Void, attrType);
        var attribute = new CustomAttribute(ctor);
        var elements = flags.Select(f => new CustomAttributeArgument(SynthModule.TypeSystem.Byte, f)).ToArray();
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(new ArrayType(SynthModule.TypeSystem.Byte), elements));
        return attribute;
    }

    /// <summary>Creates <c>List&lt;string&gt;</c> as a generic instance type.</summary>
    /// <returns>The generic instance type reference.</returns>
    private static GenericInstanceType MakeListOfString()
    {
        var list = new TypeReference("System.Collections.Generic", "List`1", SynthModule, SynthModule.TypeSystem.CoreLibrary);
        var instance = new GenericInstanceType(list);
        instance.GenericArguments.Add(SynthModule.TypeSystem.String);
        return instance;
    }

    /// <summary>Creates a synthesized class with one method returning <paramref name="returnType"/> and taking one parameter of the same type.</summary>
    /// <param name="returnType">The return and parameter type.</param>
    /// <param name="typeContext">The type-level NullableContext byte, or <see langword="null"/> for none.</param>
    /// <param name="methodContext">The method-level NullableContext byte, or <see langword="null"/> for none.</param>
    /// <returns>The synthesized method.</returns>
    private static MethodDefinition MakeMethod(TypeReference returnType, byte? typeContext, byte? methodContext)
    {
        var type = new TypeDefinition("Synth", "Holder", TypeAttributes.Public | TypeAttributes.Class, SynthModule.TypeSystem.Object);
        SynthModule.Types.Add(type);
        var method = new MethodDefinition("M", MethodAttributes.Public, returnType);
        method.Parameters.Add(new ParameterDefinition("p", ParameterAttributes.None, returnType));
        type.Methods.Add(method);
        if (typeContext.HasValue)
        {
            type.CustomAttributes.Add(MakeByteAttribute("NullableContextAttribute", typeContext.Value));
        }

        if (methodContext.HasValue)
        {
            method.CustomAttributes.Add(MakeByteAttribute("NullableContextAttribute", methodContext.Value));
        }

        return method;
    }

    /// <summary>Validates that a by-reference type with a nullable flag unwraps to the element type and still applies the <c>?</c> suffix, without the byref consuming a flag.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ByReferenceWithNullability_AnnotatesElementType()
    {
        // Arrange: ref string? with a single flag of 2; ref List<string?> with flags [1, 2]
        var byRefString = new ByReferenceType(SynthModule.TypeSystem.String);
        var byRefList = new ByReferenceType(MakeListOfString());
        var listCursor = NullabilityCursor.ForAttributes([MakeFlagArrayAttribute(1, 2)], 0);

        // Act
        var simple = TypeNameSimplifier.Simplify(byRefString, "Synth", NullabilityCursor.ForOutermostFlag(true));
        var generic = TypeNameSimplifier.Simplify(byRefList, "Synth", listCursor);

        // Assert
        Assert.Equal("string?", simple);
        Assert.Equal("List<string?>", generic);
    }

    /// <summary>Validates that nullable flags are applied per position on a multi-dimensional array (element and array positions).</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_MultiDimensionalArrayWithNullability_AnnotatesPerPosition()
    {
        // Arrange: string[,] with flags in pre-order [array, element]
        var array = new ArrayType(SynthModule.TypeSystem.String, 2);

        // Act
        var nullableArray = TypeNameSimplifier.Simplify(array, "Synth", NullabilityCursor.ForAttributes([MakeFlagArrayAttribute(2, 1)], 0));
        var nullableElement = TypeNameSimplifier.Simplify(array, "Synth", NullabilityCursor.ForAttributes([MakeFlagArrayAttribute(1, 2)], 0));

        // Assert
        Assert.Equal("string[,]?", nullableArray);
        Assert.Equal("string?[,]", nullableElement);
    }

    /// <summary>Validates that a struct-constrained generic parameter never receives a <c>?</c> suffix even when the inherited flag is 2, while an unconstrained one does.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_StructConstrainedGenericParameter_InheritedFlagTwo_NoQuestionMark()
    {
        // Arrange
        var owner = new TypeDefinition("Synth", "Generic`2", TypeAttributes.Public | TypeAttributes.Class, SynthModule.TypeSystem.Object);
        var structParameter = new GenericParameter("TStruct", owner)
        {
            Attributes = GenericParameterAttributes.NotNullableValueTypeConstraint,
        };
        var plainParameter = new GenericParameter("TPlain", owner);
        var inherited = NullabilityCursor.ForAttributes([], 2);

        // Act
        var structResult = TypeNameSimplifier.Simplify(structParameter, "Synth", inherited);
        var plainResult = TypeNameSimplifier.Simplify(plainParameter, "Synth", NullabilityCursor.ForAttributes([], 2));

        // Assert
        Assert.Equal("TStruct", structResult);
        Assert.Equal("TPlain?", plainResult);
    }

    /// <summary>Validates that the type-level <c>NullableContext</c> is inherited by members without their own attribute.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullableContextOnType_IsInherited()
    {
        // Arrange: context 2 on the type, none on the method
        var method = MakeMethod(SynthModule.TypeSystem.String, typeContext: 2, methodContext: null);

        // Act
        var returnType = TypeNameSimplifier.Simplify(method.ReturnType, "Synth", DotNetEmitter.CreateNullability(method.MethodReturnType.CustomAttributes, method));
        var parameter = TypeNameSimplifier.Simplify(method.Parameters[0].ParameterType, "Synth", DotNetEmitter.CreateNullability(method.Parameters[0].CustomAttributes, method));

        // Assert
        Assert.Equal("string?", returnType);
        Assert.Equal("string?", parameter);
    }

    /// <summary>Validates that a method-level <c>NullableContext</c> overrides the type-level one.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullableContextOnMethod_OverridesTypeContext()
    {
        // Arrange: type says annotated (2), method says not annotated (1)
        var method = MakeMethod(SynthModule.TypeSystem.String, typeContext: 2, methodContext: 1);

        // Act
        var result = TypeNameSimplifier.Simplify(method.ReturnType, "Synth", DotNetEmitter.CreateNullability(method.MethodReturnType.CustomAttributes, method));

        // Assert
        Assert.Equal("string", result);
    }

    /// <summary>Validates that an explicit <c>NullableAttribute</c> on the position overrides the inherited context.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ExplicitNullableAttribute_OverridesContext()
    {
        // Arrange: context 2, explicit single-byte attribute 1 on the parameter
        var method = MakeMethod(SynthModule.TypeSystem.String, typeContext: 2, methodContext: null);
        var parameter = method.Parameters[0];
        parameter.CustomAttributes.Add(MakeByteAttribute("NullableAttribute", 1));

        // Act
        var result = TypeNameSimplifier.Simplify(parameter.ParameterType, "Synth", DotNetEmitter.CreateNullability(parameter.CustomAttributes, method));

        // Assert
        Assert.Equal("string", result);
    }

    /// <summary>Validates that an exhausted per-position flag array falls back to the context default for remaining positions.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_ExhaustedFlagArray_UsesContextDefault()
    {
        // Arrange: List<string> needs two flags but only one is supplied; context default is 2
        var cursor = NullabilityCursor.ForAttributes([MakeFlagArrayAttribute(1)], 2);

        // Act
        var result = TypeNameSimplifier.Simplify(MakeListOfString(), "Synth", cursor);

        // Assert: outer uses flag 1 (no suffix); the argument falls back to context 2
        Assert.Equal("List<string?>", result);
    }

    /// <summary>Validates the exact output when the context namespace is null.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullContextNamespace_ReturnsExactNames()
    {
        // Arrange
        var custom = new TypeReference("A.B", "Foo`1", SynthModule, null);

        // Act / Assert: primitives alias, other types reduce to the simple name without arity
        Assert.Equal("string", TypeNameSimplifier.Simplify(SynthModule.TypeSystem.String, null!));
        Assert.Equal("Foo", TypeNameSimplifier.Simplify(custom, null!));
        Assert.Equal("List<string>", TypeNameSimplifier.Simplify(MakeListOfString(), null!));
    }

    /// <summary>Validates that an empty (global) context namespace strips nothing and does not throw.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_GlobalContextNamespace_DoesNotStripOrThrow()
    {
        // Arrange
        var global = new TypeReference("", "GlobalType", SynthModule, null);
        var namespaced = new TypeReference("A.B", "Foo", SynthModule, null);

        // Act / Assert
        Assert.Equal("GlobalType", TypeNameSimplifier.Simplify(global, ""));
        Assert.Equal("Foo", TypeNameSimplifier.Simplify(namespaced, ""));
        Assert.Equal("List<string>", TypeNameSimplifier.Simplify(MakeListOfString(), ""));
    }

    /// <summary>
    ///     Validates that <c>System.Void</c> never renders a nullable suffix, even when the inherited
    ///     nullable context flag is 2 (annotated).
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_VoidWithAnnotatedFlag_RendersVoidWithoutQuestionMark()
    {
        // Arrange
        var voidType = SynthModule.TypeSystem.Void;

        // Act
        var result = TypeNameSimplifier.Simplify(voidType, "", NullabilityCursor.ForOutermostFlag(true));

        // Assert
        Assert.Equal("void", result);
        Assert.False(TypeNameSimplifier.IsAnnotated(voidType, 2));
    }

    /// <summary>Builds a closed <c>System.ValueTuple</c> type over the given element types.</summary>
    /// <param name="elements">The element types (two to eight).</param>
    /// <returns>The constructed tuple type.</returns>
    private static GenericInstanceType MakeTuple(params TypeReference[] elements)
    {
        var open = new TypeReference("System", $"ValueTuple`{elements.Length}", SynthModule, SynthModule.TypeSystem.CoreLibrary, true);
        var tuple = new GenericInstanceType(open);
        foreach (var element in elements)
        {
            tuple.GenericArguments.Add(element);
        }

        return tuple;
    }

    /// <summary>Validates that an unnamed tuple renders as <c>(int, string)</c> rather than <c>ValueTuple&lt;int, string&gt;</c>.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_UnnamedTuple_RendersTupleSyntax()
    {
        // Arrange
        var tuple = MakeTuple(SynthModule.TypeSystem.Int32, SynthModule.TypeSystem.String);

        // Act / Assert
        Assert.Equal("(int, string)", TypeNameSimplifier.Simplify(tuple, "ApiMark.DotNet.Fixtures"));
    }

    /// <summary>Validates that a nullable tuple renders as <c>(int, string)?</c>.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NullableTuple_RendersTupleWithQuestionMark()
    {
        // Arrange
        var tuple = MakeTuple(SynthModule.TypeSystem.Int32, SynthModule.TypeSystem.String);
        var nullableOpen = new TypeReference("System", "Nullable`1", SynthModule, SynthModule.TypeSystem.CoreLibrary, true);
        var nullable = new GenericInstanceType(nullableOpen);
        nullable.GenericArguments.Add(tuple);

        // Act / Assert
        Assert.Equal("(int, string)?", TypeNameSimplifier.Simplify(nullable, "ApiMark.DotNet.Fixtures"));
    }

    /// <summary>Validates that a tuple of eight elements flattens the nested <c>TRest</c> encoding.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_EightElementTuple_FlattensRest()
    {
        // Arrange
        var rest = MakeTuple(SynthModule.TypeSystem.String, SynthModule.TypeSystem.Boolean);
        var int32 = SynthModule.TypeSystem.Int32;
        var big = MakeTuple(int32, int32, int32, int32, int32, int32, int32, rest);

        // Act / Assert
        Assert.Equal("(int, int, int, int, int, int, int, string, bool)", TypeNameSimplifier.Simplify(big, ""));
    }

    /// <summary>
    ///     Validates that a constructed type nested in generic types renders as the C# chain with each
    ///     type's own arguments (<c>Outer&lt;int&gt;.Inner&lt;string&gt;</c>), for two and three levels,
    ///     a non-generic type nested in a generic one, and a fixture signature.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NestedGenericInstance_PlacesArgumentsOnOwningTypes()
    {
        // Arrange: Ns.Outer<T>.Mid<U>.Leaf<V> and Ns.Outer<T>.Plain as metadata lists them (flattened)
        var outer = new TypeReference("Ns", "Outer`1", SynthModule, SynthModule);
        var mid = new TypeReference(string.Empty, "Mid`1", SynthModule, SynthModule) { DeclaringType = outer };
        var leaf = new TypeReference(string.Empty, "Leaf`1", SynthModule, SynthModule) { DeclaringType = mid };
        var plain = new TypeReference(string.Empty, "Plain", SynthModule, SynthModule) { DeclaringType = outer };
        var types = SynthModule.TypeSystem;
        var closedMid = MakeGeneric(mid, types.Int32, types.String);
        var closedLeaf = MakeGeneric(leaf, types.Int32, types.String, types.Int64);
        var closedPlain = MakeGeneric(plain, types.Int32);
        var use = GetType("ExplicitNestedImpl").Methods.Single(m => m.Name == "Use");

        // Act
        var midText = TypeNameSimplifier.Simplify(closedMid, "Ns");
        var leafText = TypeNameSimplifier.Simplify(closedLeaf, "Other");
        var plainText = TypeNameSimplifier.Simplify(closedPlain, "Ns");
        var fixtureText = TypeNameSimplifier.Simplify(use.Parameters[0].ParameterType, "ApiMark.DotNet.Fixtures");

        // Assert
        Assert.Equal("Outer<int>.Mid<string>", midText);
        Assert.Equal("Outer<int>.Mid<string>.Leaf<long>", leafText);
        Assert.Equal("Outer<int>.Plain", plainText);
        Assert.Equal("NestedInterfaceHost<string>.Inner<int>", fixtureText);
    }

    /// <summary>
    ///     Validates that the nullable flags of a constructed nested generic type are applied in the
    ///     compiler's order, so the <c>?</c> lands on the enclosing type's argument.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NestedGenericInstance_KeepsNullableFlagOrder()
    {
        // Arrange: NestedInterfaceHost<string?>.Inner<string> Pick(...)
        var pick = GetType("ExplicitNestedImpl").Methods.Single(m => m.Name == "Pick");
        var nullability = DotNetEmitter.CreateNullability(pick.MethodReturnType.CustomAttributes, pick);

        // Act
        var text = TypeNameSimplifier.Simplify(pick.ReturnType, "ApiMark.DotNet.Fixtures", nullability);

        // Assert
        Assert.Equal("NestedInterfaceHost<string?>.Inner<string>", text);
    }

    /// <summary>
    ///     Validates that a generic type nested only in a non-generic type keeps its short form
    ///     (<c>Inner&lt;string&gt;</c>), and that metadata without arity markers keeps the flattened form.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_GenericNestedInNonGenericType_KeepsShortName()
    {
        // Arrange
        var host = new TypeReference("Ns", "Host", SynthModule, SynthModule);
        var inner = new TypeReference(string.Empty, "Inner`1", SynthModule, SynthModule) { DeclaringType = host };
        var odd = new TypeReference(string.Empty, "Odd", SynthModule, SynthModule) { DeclaringType = host };
        var closedInner = MakeGeneric(inner, SynthModule.TypeSystem.String);
        var closedOdd = MakeGeneric(odd, SynthModule.TypeSystem.String);

        // Act
        var innerText = TypeNameSimplifier.Simplify(closedInner, "Ns");
        var oddText = TypeNameSimplifier.Simplify(closedOdd, "Ns");

        // Assert
        Assert.Equal("Inner<string>", innerText);
        Assert.Equal("Odd<string>", oddText);
    }

    /// <summary>Validates that pointer types render as the pointed-at type followed by <c>*</c>.</summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_PointerTypes_RenderAsterisk()
    {
        // Arrange
        var types = SynthModule.TypeSystem;
        var intPointer = new PointerType(types.Int32);
        var pointerArray = new ArrayType(new PointerType(types.Int32));
        var listPointer = new PointerType(MakeGeneric(new TypeReference("System.Collections.Generic", "List`1", SynthModule, types.CoreLibrary), types.Int32));

        // Act / Assert
        Assert.Equal("int*", TypeNameSimplifier.Simplify(intPointer, "Ns"));
        Assert.Equal("int*[]", TypeNameSimplifier.Simplify(pointerArray, "Ns"));
        Assert.Equal("List<int>*", TypeNameSimplifier.Simplify(listPointer, "Ns"));
    }

    // =========================================================================
    // Function pointer types (Rule 10)
    // =========================================================================

    /// <summary>
    ///     Validates that every function pointer shape of the fixture renders in C# syntax: calling
    ///     conventions, reference kinds of parameters and returns, nested function pointers, arrays
    ///     and pointers of them, and nullable annotations inside them.
    /// </summary>
    /// <param name="fieldName">The fixture field of <c>FunctionPointerShapes</c>.</param>
    /// <param name="expected">The exact expected type text.</param>
    [Theory]
    [InlineData("Callback", "delegate*<int, void>")]
    [InlineData("Full", "delegate*<string?, ref int, out int, in int, string>")]
    [InlineData("RefReturn", "delegate*<ref int>")]
    [InlineData("RefReadonlyReturn", "delegate*<ref readonly int>")]
    [InlineData("RefReadonlyParameter", "delegate*<ref readonly int, void>")]
    [InlineData("Cdecl", "delegate* unmanaged[Cdecl]<FunctionPointerHandle, int>")]
    [InlineData("Stdcall", "delegate* unmanaged[Stdcall]<void>")]
    [InlineData("Bare", "delegate* unmanaged<void>")]
    [InlineData("Multi", "delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int>")]
    [InlineData("Callbacks", "delegate*<int, void>[]")]
    [InlineData("Nested", "delegate*<delegate*<int, void>, void>")]
    [InlineData("PointerToCallback", "delegate*<int, void>*")]
    [InlineData("Annotated", "delegate*<List<string?>, string?[]?>")]
    public void TypeNameSimplifier_Simplify_FunctionPointerTypes_RenderCSharpSyntax(string fieldName, string expected)
    {
        // Arrange: the field and the nullable flags the compiler wrote for it
        var field = GetType("FunctionPointerShapes").Fields.Single(f => f.Name == fieldName);
        var nullability = DotNetEmitter.CreateNullability(field.CustomAttributes, field);

        // Act
        var result = TypeNameSimplifier.Simplify(field.FieldType, "ApiMark.DotNet.Fixtures", nullability);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Validates that a function pointer's nullable flags are read in the compiler's order (the
    ///     pointer, then the return type, then each parameter), so a <c>void</c> return takes no flag
    ///     and the annotations of the later parameters stay on the right positions.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_FunctionPointerNullability_ConsumesReturnFirst()
    {
        // Arrange: Invoke(..., delegate*<ref int, out string?, in int, void> h) and the converter property
        var type = GetType("FunctionPointerShapes");
        var invoke = type.Methods.Single(m => m.Name == "Invoke");
        var h = invoke.Parameters.Single(p => p.Name == "h");
        var converter = type.Properties.Single(p => p.Name == "Converter");

        // Act
        var parameterText = TypeNameSimplifier.Simplify(h.ParameterType, "ApiMark.DotNet.Fixtures", DotNetEmitter.CreateNullability(h.CustomAttributes, invoke));
        var propertyText = TypeNameSimplifier.Simplify(converter.PropertyType, "ApiMark.DotNet.Fixtures", DotNetEmitter.CreateNullability(converter.CustomAttributes, converter));

        // Assert: the out parameter keeps its annotation, the return type of the property too
        Assert.Equal("delegate*<ref int, out string?, in int, void>", parameterText);
        Assert.Equal("delegate*<int, string?>", propertyText);
    }

    /// <summary>
    ///     Validates the calling conventions C# can only write in brackets, and the best-effort name
    ///     of a calling convention C# cannot write at all (from IL or C++/CLI).
    /// </summary>
    /// <param name="convention">The function pointer's calling convention.</param>
    /// <param name="expected">The exact expected type text.</param>
    [Theory]
    [InlineData(MethodCallingConvention.Default, "delegate*<int, void>")]
    [InlineData(MethodCallingConvention.ThisCall, "delegate* unmanaged[Thiscall]<int, void>")]
    [InlineData(MethodCallingConvention.FastCall, "delegate* unmanaged[Fastcall]<int, void>")]
    [InlineData(MethodCallingConvention.VarArg, "delegate* unmanaged[VarArg]<int, void>")]
    public void TypeNameSimplifier_Simplify_FunctionPointerCallingConventions_RenderUnmanagedList(MethodCallingConvention convention, string expected)
    {
        // Arrange: a synthesized delegate*<int, void> with the calling convention under test
        var functionPointer = new FunctionPointerType
        {
            ReturnType = SynthModule.TypeSystem.Void,
            CallingConvention = convention,
        };
        functionPointer.Parameters.Add(new ParameterDefinition(SynthModule.TypeSystem.Int32));

        // Act
        var result = TypeNameSimplifier.Simplify(functionPointer, "Ns");

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>Creates a generic instance of <paramref name="open"/> with the given arguments.</summary>
    /// <param name="open">The open generic type.</param>
    /// <param name="arguments">The type arguments, flattened as metadata lists them.</param>
    /// <returns>The generic instance.</returns>
    private static GenericInstanceType MakeGeneric(TypeReference open, params TypeReference[] arguments)
    {
        var instance = new GenericInstanceType(open);
        foreach (var argument in arguments)
        {
            instance.GenericArguments.Add(argument);
        }

        return instance;
    }

    // =========================================================================
    // Array rank order, dynamic, and native integers (Rules 2, 11, and 12)
    // =========================================================================

    /// <summary>The <c>System.Object</c> reference of the synthesized module.</summary>
    private static TypeReference SynthObject => SynthModule.TypeSystem.Object;

    /// <summary>Creates a synthesized <c>DynamicAttribute</c> or <c>NativeIntegerAttribute</c>.</summary>
    /// <param name="attributeName">The simple attribute type name.</param>
    /// <param name="flags">The per-position flags, or <see langword="null"/> for the parameterless form.</param>
    /// <returns>The custom attribute.</returns>
    private static CustomAttribute MakeBooleanFlagsAttribute(string attributeName, bool[]? flags)
    {
        var types = SynthModule.TypeSystem;
        var attrType = new TypeReference("System.Runtime.CompilerServices", attributeName, SynthModule, types.CoreLibrary);
        var ctor = new MethodReference(".ctor", types.Void, attrType);
        var attribute = new CustomAttribute(ctor);
        if (flags != null)
        {
            var elements = flags.Select(f => new CustomAttributeArgument(types.Boolean, f)).ToArray();
            attribute.ConstructorArguments.Add(new CustomAttributeArgument(new ArrayType(types.Boolean), elements));
        }

        return attribute;
    }

    /// <summary>Creates a cursor with only <c>DynamicAttribute</c> flags.</summary>
    /// <param name="flags">The per-position flags, or <see langword="null"/> for the parameterless form.</param>
    /// <returns>The cursor.</returns>
    private static NullabilityCursor DynamicCursor(params bool[]? flags) =>
        NullabilityCursor.ForAttributes([MakeBooleanFlagsAttribute("DynamicAttribute", flags)], 0);

    /// <summary>Creates <c>System.Nullable&lt;T&gt;</c> of <paramref name="element"/>.</summary>
    /// <param name="element">The value type.</param>
    /// <returns>The nullable value type.</returns>
    private static GenericInstanceType MakeNullable(TypeReference element) =>
        MakeGeneric(
            new TypeReference("System", "Nullable`1", SynthModule, SynthModule.TypeSystem.CoreLibrary) { IsValueType = true },
            element);

    /// <summary>Creates a reference to <c>System.IntPtr</c> or <c>System.UIntPtr</c> owned by <paramref name="module"/>.</summary>
    /// <param name="module">The referencing module.</param>
    /// <param name="name">The type name, <c>IntPtr</c> or <c>UIntPtr</c>.</param>
    /// <returns>The value type reference.</returns>
    private static TypeReference MakeNativeIntegerType(ModuleDefinition module, string name) =>
        new("System", name, module, module.TypeSystem.CoreLibrary) { IsValueType = true };

    /// <summary>Creates a module whose assembly carries a <c>TargetFrameworkAttribute</c>.</summary>
    /// <param name="targetFramework">The target framework moniker.</param>
    /// <returns>The module.</returns>
    private static ModuleDefinition MakeModuleTargeting(string targetFramework)
    {
        var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Targeting", new Version(1, 0)), "Targeting", ModuleKind.Dll);
        var module = assembly.MainModule;
        var attrType = new TypeReference("System.Runtime.Versioning", "TargetFrameworkAttribute", module, module.TypeSystem.CoreLibrary);
        var ctor = new MethodReference(".ctor", module.TypeSystem.Void, attrType);
        ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, targetFramework));
        assembly.CustomAttributes.Add(attribute);
        return module;
    }

    /// <summary>
    ///     Validates that arrays of arrays list their rank specifiers in C# order, outermost array
    ///     first, although metadata nests them element-first.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_JaggedArrays_RenderCSharpRankOrder()
    {
        // Arrange: int[][,] is a rank-1 array of rank-2 arrays; int[,][] the reverse
        var types = SynthModule.TypeSystem;
        var arrayOfMatrices = new ArrayType(new ArrayType(types.Int32, 2), 1);
        var matrixOfArrays = new ArrayType(new ArrayType(types.Int32, 1), 2);
        var threeLevels = new ArrayType(new ArrayType(new ArrayType(types.Int32, 3), 1), 2);

        // Act / Assert
        Assert.Equal("int[][,]", TypeNameSimplifier.Simplify(arrayOfMatrices, "Ns"));
        Assert.Equal("int[,][]", TypeNameSimplifier.Simplify(matrixOfArrays, "Ns"));
        Assert.Equal("int[,][][,,]", TypeNameSimplifier.Simplify(threeLevels, "Ns"));
    }

    /// <summary>
    ///     Validates that the nullable flags of an array of arrays are read in pre-order (outer array,
    ///     inner array, element) and that an annotated inner array is written with its own <c>?</c>
    ///     before the outer rank specifiers, as C# writes it.
    /// </summary>
    /// <param name="outer">The flag of the outer array.</param>
    /// <param name="inner">The flag of the inner array.</param>
    /// <param name="element">The flag of the element.</param>
    /// <param name="expected">The exact expected type text.</param>
    [Theory]
    [InlineData(1, 1, 2, "string?[][]")]
    [InlineData(1, 2, 2, "string?[]?[]")]
    [InlineData(2, 1, 1, "string[][]?")]
    [InlineData(2, 2, 1, "string[]?[]?")]
    public void TypeNameSimplifier_Simplify_JaggedArrayNullability_AnnotatesInCSharpOrder(byte outer, byte inner, byte element, string expected)
    {
        // Arrange
        var jagged = new ArrayType(new ArrayType(SynthModule.TypeSystem.String));
        var cursor = NullabilityCursor.ForAttributes([MakeFlagArrayAttribute(outer, inner, element)], 0);

        // Act
        var result = TypeNameSimplifier.Simplify(jagged, "Ns", cursor);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Validates that <c>System.Object</c> renders as <c>dynamic</c> where its <c>DynamicAttribute</c>
    ///     flag is set: the parameterless form marks only the outermost position, the array form is
    ///     read per position, and a set flag on any other type is ignored.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_DynamicFlags_RenderDynamic()
    {
        // Arrange
        var listOfObject = MakeGeneric(new TypeReference("System.Collections.Generic", "List`1", SynthModule, SynthModule.TypeSystem.CoreLibrary), SynthObject);

        // Act / Assert
        Assert.Equal("dynamic", TypeNameSimplifier.Simplify(SynthObject, "Ns", DynamicCursor(null)));
        Assert.Equal("object", TypeNameSimplifier.Simplify(SynthObject, "Ns", DynamicCursor(false)));
        Assert.Equal("List<dynamic>", TypeNameSimplifier.Simplify(listOfObject, "Ns", DynamicCursor(false, true)));
        Assert.Equal("List<object>", TypeNameSimplifier.Simplify(listOfObject, "Ns", DynamicCursor(null)));
        Assert.Equal("dynamic[]", TypeNameSimplifier.Simplify(new ArrayType(SynthObject), "Ns", DynamicCursor(false, true)));
        Assert.Equal("string", TypeNameSimplifier.Simplify(SynthModule.TypeSystem.String, "Ns", DynamicCursor(null)));
    }

    /// <summary>
    ///     Validates that every by-reference and custom-modifier wrapper consumes one <c>dynamic</c>
    ///     flag (and no nullable flag), so the flags of the wrapped type stay aligned.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_DynamicFlagsAfterWrappers_StayAligned()
    {
        // Arrange: ref object, and modreq(InAttribute) ref object (an in parameter of a virtual method)
        var types = SynthModule.TypeSystem;
        var byRef = new ByReferenceType(SynthObject);
        var inAttribute = new TypeReference("System.Runtime.InteropServices", "InAttribute", SynthModule, types.CoreLibrary);
        var modified = new RequiredModifierType(inAttribute, new ByReferenceType(SynthObject));

        // Act / Assert
        Assert.Equal("dynamic", TypeNameSimplifier.Simplify(byRef, "Ns", DynamicCursor(false, true)));
        Assert.Equal("object", TypeNameSimplifier.Simplify(byRef, "Ns", DynamicCursor(true, false)));
        Assert.Equal("dynamic", TypeNameSimplifier.Simplify(modified, "Ns", DynamicCursor(false, false, true)));
    }

    /// <summary>
    ///     Validates the <c>dynamic</c> flag positions the C# compiler encodes that the nullable flags
    ///     skip: value types, <c>Nullable&lt;T&gt;</c> itself, the rest position of a long tuple, and a
    ///     constructed nested type, which takes one flag for its own name only.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_DynamicFlagsOnValueTypesTuplesAndNestedTypes_StayAligned()
    {
        // Arrange
        var types = SynthModule.TypeSystem;
        var pair = MakeTuple(MakeNullable(types.Int32), SynthObject);
        var rest = MakeTuple(types.Int32, types.Int32, types.Int32, types.Int32, types.Int32, types.Int32, types.Int32, MakeTuple(SynthObject));
        var outer = new TypeReference("Ns", "Outer`1", SynthModule, SynthModule);
        var inner = new TypeReference(string.Empty, "Inner`1", SynthModule, SynthModule) { DeclaringType = outer };
        var nested = MakeGeneric(inner, SynthObject, types.Int32);

        // Act: tuple, Nullable, int, object; tuple, 7 ints, rest tuple, object; Inner, object, int
        var pairText = TypeNameSimplifier.Simplify(pair, "Ns", DynamicCursor(false, false, false, true));
        var restText = TypeNameSimplifier.Simplify(rest, "Ns", DynamicCursor(false, false, false, false, false, false, false, false, false, true));
        var nestedText = TypeNameSimplifier.Simplify(nested, "Ns", DynamicCursor(false, true, false));

        // Assert
        Assert.Equal("(int?, dynamic)", pairText);
        Assert.Equal("(int, int, int, int, int, int, int, dynamic)", restText);
        Assert.Equal("Outer<dynamic>.Inner<int>", nestedText);
    }

    /// <summary>
    ///     Validates that a function pointer consumes one <c>dynamic</c> flag for itself, then for the
    ///     return type and each parameter one per peeled by-reference or modifier wrapper and the
    ///     flags of the type, and that a pointer consumes one before its pointed-at type.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_DynamicFlagsInFunctionPointers_StayAligned()
    {
        // Arrange: delegate*<ref object, int*, object, object>
        var types = SynthModule.TypeSystem;
        var functionPointer = new FunctionPointerType { ReturnType = SynthObject };
        functionPointer.Parameters.Add(new ParameterDefinition(new ByReferenceType(SynthObject)));
        functionPointer.Parameters.Add(new ParameterDefinition(new PointerType(types.Int32)));
        functionPointer.Parameters.Add(new ParameterDefinition(SynthObject));

        // Act: pointer, return object, ref wrapper, object, pointer wrapper, int, object
        var lastDynamic = TypeNameSimplifier.Simplify(functionPointer, "Ns", DynamicCursor(false, false, false, false, false, false, true));
        var byRefDynamic = TypeNameSimplifier.Simplify(functionPointer, "Ns", DynamicCursor(false, false, false, true, false, false, false));

        // Assert
        Assert.Equal("delegate*<ref object, int*, dynamic, object>", lastDynamic);
        Assert.Equal("delegate*<ref dynamic, int*, object, object>", byRefDynamic);
    }

    /// <summary>
    ///     Validates the native integer rules: a module without numeric <c>IntPtr</c> shows
    ///     <c>IntPtr</c> unless the <c>NativeIntegerAttribute</c> marks the position (the parameterless
    ///     form marks every one; the array form counts only <c>IntPtr</c>/<c>UIntPtr</c> positions).
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_NativeIntegerFlags_RenderNintAndNuint()
    {
        // Arrange: the synthesized module references the .NET Framework core library, which has no numeric IntPtr
        var intPtr = MakeNativeIntegerType(SynthModule, "IntPtr");
        var uintPtr = MakeNativeIntegerType(SynthModule, "UIntPtr");
        var triple = MakeTuple(intPtr, uintPtr, SynthModule.TypeSystem.Int32, intPtr);
        NullabilityCursor Native(params bool[]? flags) =>
            NullabilityCursor.ForAttributes([MakeBooleanFlagsAttribute("NativeIntegerAttribute", flags)], 0);

        // Act / Assert
        Assert.Equal("IntPtr", TypeNameSimplifier.Simplify(intPtr, "Ns"));
        Assert.Equal("nint", TypeNameSimplifier.Simplify(intPtr, "Ns", Native(null)));
        Assert.Equal("nuint", TypeNameSimplifier.Simplify(uintPtr, "Ns", Native(null)));
        Assert.Equal("(nint, UIntPtr, int, nint)", TypeNameSimplifier.Simplify(triple, "Ns", Native(true, false, true)));
    }

    /// <summary>
    ///     Validates that a module targeting .NET 7 or later, where <c>nint</c> is the keyword of
    ///     <c>System.IntPtr</c> and the compiler emits no attribute, shows every <c>IntPtr</c> as
    ///     <c>nint</c>, while .NET Standard and .NET Framework modules keep <c>IntPtr</c>.
    /// </summary>
    /// <param name="targetFramework">The target framework moniker of the module.</param>
    /// <param name="expected">The exact expected type text of <c>(IntPtr, UIntPtr)</c>.</param>
    [Theory]
    [InlineData(".NETCoreApp,Version=v7.0", "(nint, nuint)")]
    [InlineData(".NETCoreApp,Version=v10.0", "(nint, nuint)")]
    [InlineData(".NETCoreApp,Version=v6.0", "(IntPtr, UIntPtr)")]
    [InlineData(".NETStandard,Version=v2.0", "(IntPtr, UIntPtr)")]
    [InlineData(".NETFramework,Version=v4.8", "(IntPtr, UIntPtr)")]
    public void TypeNameSimplifier_Simplify_NumericIntPtrModule_RendersNativeIntegerKeywords(string targetFramework, string expected)
    {
        // Arrange
        var module = MakeModuleTargeting(targetFramework);
        var pair = MakeGeneric(
            new TypeReference("System", "ValueTuple`2", module, module.TypeSystem.CoreLibrary) { IsValueType = true },
            MakeNativeIntegerType(module, "IntPtr"),
            MakeNativeIntegerType(module, "UIntPtr"));

        // Act
        var result = TypeNameSimplifier.Simplify(pair, "Ns");

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Validates that the nullable, <c>dynamic</c>, and native integer flags of one type are read
    ///     independently, each stream advancing only at its own positions.
    /// </summary>
    [Fact]
    public void TypeNameSimplifier_Simplify_CombinedTransformFlags_IndexedIndependently()
    {
        // Arrange: List<(string?, dynamic, nint, int?)>?[]
        var types = SynthModule.TypeSystem;
        var tuple = MakeTuple(types.String, SynthObject, MakeNativeIntegerType(SynthModule, "IntPtr"), MakeNullable(types.Int32));
        var array = new ArrayType(MakeGeneric(new TypeReference("System.Collections.Generic", "List`1", SynthModule, types.CoreLibrary), tuple));
        var cursor = NullabilityCursor.ForAttributes(
            [
                // array, List, tuple, string, object (value types and Nullable take none)
                MakeFlagArrayAttribute(1, 2, 0, 2, 1),

                // array, List, tuple, string, object, IntPtr, Nullable, int
                MakeBooleanFlagsAttribute("DynamicAttribute", [false, false, false, false, true, false, false, false]),

                // IntPtr only
                MakeBooleanFlagsAttribute("NativeIntegerAttribute", [true]),
            ],
            0);

        // Act
        var result = TypeNameSimplifier.Simplify(array, "Ns", cursor);

        // Assert
        Assert.Equal("List<(string?, dynamic, nint, int?)>?[]", result);
    }

    /// <summary>Validates the target framework monikers that name .NET 7 or later.</summary>
    /// <param name="targetFramework">The moniker.</param>
    /// <param name="expected">Whether it names .NET 7 or later.</param>
    [Theory]
    [InlineData(".NETCoreApp,Version=v7.0", true)]
    [InlineData(".NETCoreApp,Version=v11.0", true)]
    [InlineData(".NETCoreApp,Version=v5.0", false)]
    [InlineData(".NETCoreApp", false)]
    [InlineData(".NETCoreApp,Version=vX", false)]
    [InlineData(".NETStandard,Version=v2.1", false)]
    public void TypeNameSimplifier_IsNetCoreAppVersionAtLeast7_Monikers_Classified(string targetFramework, bool expected)
    {
        // Act / Assert
        Assert.Equal(expected, TypeNameSimplifier.IsNetCoreAppVersionAtLeast7(targetFramework));
    }

    /// <summary>
    ///     Validates the compiled fixture: <c>dynamic</c>, arrays of arrays, and native integers in
    ///     every position render as declared, with nullable annotations and tuple names kept.
    /// </summary>
    /// <param name="typeName">The fixture type.</param>
    /// <param name="methodName">The method whose first parameter or return type is rendered.</param>
    /// <param name="useReturn">Whether to render the return type instead of the first parameter.</param>
    /// <param name="expected">The exact expected type text.</param>
    [Theory]
    [InlineData("DynamicShapes", "Echo", true, "dynamic")]
    [InlineData("DynamicShapes", "ReadOnly", false, "dynamic")]
    [InlineData("DynamicShapes", "Nested", true, "DynamicOuter<dynamic>.Inner<int>?")]
    [InlineData("DynamicShapes", "Mixed", true, "Dictionary<string, (int? Count, dynamic? Value, string? Name)>?[]")]
    [InlineData("DynamicShapes", "Mixed", false, "List<(long Size, dynamic Value)?>?")]
    [InlineData("DynamicShapes", "Long", false, "(int, int, int, int, int, int, int, dynamic, string?)")]
    [InlineData("ArrayShapes", "Jagged", false, "int[][,]")]
    [InlineData("ArrayShapes", "Grid", false, "int[,][]")]
    [InlineData("ArrayShapes", "NullableJagged", false, "string?[]?[]")]
    [InlineData("NativeIntegerShapes", "Native", false, "nuint")]
    [InlineData("NativeIntegerShapes", "Native", true, "nint")]
    public void TypeNameSimplifier_Simplify_FidelityFixture_RendersDeclaredTypes(string typeName, string methodName, bool useReturn, string expected)
    {
        // Arrange
        const string ns = "ApiMark.DotNet.Fixtures.Fidelity";
        var method = FixtureAssembly.MainModule.Types.Single(t => t.Namespace == ns && t.Name == typeName).Methods.Single(m => m.Name == methodName);
        var parameter = method.Parameters.FirstOrDefault();

        // Act
        var result = useReturn
            ? TypeNameSimplifier.Simplify(method.ReturnType, ns, DotNetEmitter.CreateNullability(method.MethodReturnType.CustomAttributes, method))
            : TypeNameSimplifier.Simplify(parameter!.ParameterType, ns, DotNetEmitter.CreateNullability(parameter.CustomAttributes, method));

        // Assert
        Assert.Equal(expected, result);
    }
}
