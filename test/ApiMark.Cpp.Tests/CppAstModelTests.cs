// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using ApiMark.Cpp.CppAst;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Unit tests for the record types defined in <c>CppAstModel.cs</c>.</summary>
public class CppAstModelTests
{
    /// <summary>Validates that <see cref="CppSourceLocation"/> stores File and Line correctly.</summary>
    [Fact]
    public void CppSourceLocation_Construction_SetsFileAndLine()
    {
        // Arrange / Act
        var location = new CppSourceLocation("myfile.h", 42);

        // Assert
        Assert.Equal("myfile.h", location.File);
        Assert.Equal(42, location.Line);
    }

    /// <summary>Validates that <see cref="CppParamDoc"/> stores Name and Description correctly.</summary>
    [Fact]
    public void CppParamDoc_Construction_SetsNameAndDescription()
    {
        // Arrange / Act
        var paramDoc = new CppParamDoc("count", "Number of items.");

        // Assert
        Assert.Equal("count", paramDoc.Name);
        Assert.Equal("Number of items.", paramDoc.Description);
    }

    /// <summary>Validates that <see cref="CppDocComment"/> stores Summary and Details correctly.</summary>
    [Fact]
    public void CppDocComment_Construction_SetsSummaryAndDetails()
    {
        // Arrange / Act
        var doc = new CppDocComment("A brief summary.", "Detailed explanation.", [], "Returns a value.");

        // Assert
        Assert.Equal("A brief summary.", doc.Summary);
        Assert.Equal("Detailed explanation.", doc.Details);
        Assert.Empty(doc.Params);
        Assert.Equal("Returns a value.", doc.Returns);
    }

    /// <summary>Validates that two identical <see cref="CppDocComment"/> instances are equal (record equality).</summary>
    [Fact]
    public void CppDocComment_Equality_TwoIdenticalInstances_AreEqual()
    {
        // Arrange
        var doc1 = new CppDocComment("Summary.", null, [], null);
        var doc2 = new CppDocComment("Summary.", null, [], null);

        // Act / Assert
        Assert.Equal(doc1, doc2);
    }

    /// <summary>Validates that Note and Example default to null when not provided.</summary>
    [Fact]
    public void CppDocComment_NoteAndExample_WhenNotProvided_AreNull()
    {
        // Arrange / Act
        var doc = new CppDocComment("Summary.", null, [], null);

        // Assert
        Assert.Null(doc.Note);
        Assert.Null(doc.Example);
    }

    /// <summary>Validates that <see cref="CppBaseType"/> stores Name correctly.</summary>
    [Fact]
    public void CppBaseType_Construction_SetsName()
    {
        // Arrange / Act
        var baseType = new CppBaseType("Shape");

        // Assert
        Assert.Equal("Shape", baseType.Name);
    }

    /// <summary>Validates that <see cref="CppTemplateParam"/> stores Name correctly.</summary>
    [Fact]
    public void CppTemplateParam_Construction_SetsName()
    {
        // Arrange / Act
        var templateParam = new CppTemplateParam("T");

        // Assert
        Assert.Equal("T", templateParam.Name);
    }

    /// <summary>Validates that <see cref="CppEnumValue"/> stores Name and Doc correctly.</summary>
    [Fact]
    public void CppEnumValue_Construction_SetsNameAndDoc()
    {
        // Arrange
        var doc = new CppDocComment("Active state.", null, [], null);

        // Act
        var enumValue = new CppEnumValue("Active", doc);

        // Assert
        Assert.Equal("Active", enumValue.Name);
        Assert.Same(doc, enumValue.Doc);
    }

    /// <summary>Validates that <see cref="CppParameter"/> stores Name and TypeName correctly.</summary>
    [Fact]
    public void CppParameter_Construction_SetsNameAndTypeName()
    {
        // Arrange / Act
        var param = new CppParameter("radius", "double");

        // Assert
        Assert.Equal("radius", param.Name);
        Assert.Equal("double", param.TypeName);
    }

    /// <summary>Validates that the DefaultValue of <see cref="CppParameter"/> is null when not provided.</summary>
    [Fact]
    public void CppParameter_DefaultValue_WhenNotProvided_IsNull()
    {
        // Arrange / Act
        var param = new CppParameter("radius", "double");

        // Assert
        Assert.Null(param.DefaultValue);
    }

    /// <summary>Validates that <see cref="CppField"/> stores core properties correctly.</summary>
    [Fact]
    public void CppField_Construction_SetsCoreProperties()
    {
        // Arrange
        var location = new CppSourceLocation("widget.h", 10);

        // Act
        var field = new CppField("m_value", "int", CppAccessibility.Private, false, false, location, null);

        // Assert
        Assert.Equal("m_value", field.Name);
        Assert.Equal("int", field.TypeName);
        Assert.Equal(CppAccessibility.Private, field.Accessibility);
        Assert.False(field.IsStatic);
        Assert.False(field.IsDeprecated);
        Assert.Null(field.Doc);
    }

    /// <summary>Validates that the Value of <see cref="CppField"/> is null when not provided.</summary>
    [Fact]
    public void CppField_Value_WhenNotProvided_IsNull()
    {
        // Arrange
        var location = new CppSourceLocation("widget.h", 10);

        // Act
        var field = new CppField("m_value", "int", CppAccessibility.Private, false, false, location, null);

        // Assert
        Assert.Null(field.Value);
    }

    /// <summary>Validates that the Value of <see cref="CppField"/> is stored when provided.</summary>
    [Fact]
    public void CppField_Value_WhenProvided_IsStored()
    {
        // Arrange
        var location = new CppSourceLocation("widget.h", 10);

        // Act
        var field = new CppField(
            "MaxCount", "int", CppAccessibility.Public, true, false, location, null, "42");

        // Assert
        Assert.Equal("42", field.Value);
    }

    /// <summary>Validates that <see cref="CppFunction"/> stores core properties correctly.</summary>
    [Fact]
    public void CppFunction_Construction_SetsCoreProperties()
    {
        // Arrange / Act
        var fn = new CppFunction(
            "GetCount", "int", [], CppAccessibility.Public,
            false, false, false, false, false, false, null, null);

        // Assert
        Assert.Equal("GetCount", fn.Name);
        Assert.Equal("int", fn.ReturnTypeName);
        Assert.Equal(CppAccessibility.Public, fn.Accessibility);
        Assert.False(fn.IsConstructor);
        Assert.False(fn.IsDeleted);
        Assert.False(fn.IsStatic);
        Assert.False(fn.IsVirtual);
        Assert.False(fn.IsVariadic);
        Assert.False(fn.IsDeprecated);
        Assert.Null(fn.Location);
        Assert.Null(fn.Doc);
    }

    /// <summary>
    ///     Validates that the declarator details of a <see cref="CppFunction"/> (qualifiers, trailing return,
    ///     override and final specifiers, pure specifier, conversion flag, and explicit specifier) default to
    ///     undeclared, so existing callers that construct a function positionally keep their meaning, and that each
    ///     can be set.
    /// </summary>
    [Fact]
    public void CppFunction_DeclaratorDetails_DefaultToUndeclared()
    {
        // Arrange / Act
        var fn = new CppFunction(
            "get", "void (*)(int)", [], CppAccessibility.Public,
            false, false, false, false, false, false, null, null);
        var declared = fn with
        {
            Qualifiers = "const noexcept",
            HasTrailingReturn = true,
            IsOverride = true,
            IsFinal = true,
            IsPure = true,
            IsConversion = true,
            ExplicitSpecifier = "explicit(true)",
        };

        // Assert: the defaults
        Assert.Equal(string.Empty, fn.Qualifiers);
        Assert.False(fn.HasTrailingReturn);
        Assert.False(fn.IsOverride);
        Assert.False(fn.IsFinal);
        Assert.False(fn.IsPure);
        Assert.False(fn.IsConversion);
        Assert.Equal(string.Empty, fn.ExplicitSpecifier);

        // Assert: the set values
        Assert.Equal("const noexcept", declared.Qualifiers);
        Assert.True(declared.HasTrailingReturn);
        Assert.True(declared.IsOverride);
        Assert.True(declared.IsFinal);
        Assert.True(declared.IsPure);
        Assert.True(declared.IsConversion);
        Assert.Equal("explicit(true)", declared.ExplicitSpecifier);
    }

    /// <summary>Validates that <see cref="CppClass"/> stores core properties correctly.</summary>
    [Fact]
    public void CppClass_Construction_SetsCoreProperties()
    {
        // Arrange / Act
        var cls = new CppClass("Widget", [], [], [], [], [], [], false, false, null, null);

        // Assert
        Assert.Equal("Widget", cls.Name);
        Assert.Empty(cls.BaseTypes);
        Assert.False(cls.IsFinal);
        Assert.False(cls.IsDeprecated);
        Assert.Null(cls.Location);
        Assert.Null(cls.Doc);
    }

    /// <summary>Validates that <see cref="CppEnum"/> stores Name and Values correctly.</summary>
    [Fact]
    public void CppEnum_Construction_SetsNameAndValues()
    {
        // Arrange
        var values = new[] { new CppEnumValue("Red", null), new CppEnumValue("Green", null) };

        // Act
        var cppEnum = new CppEnum("Color", values, false, null, null);

        // Assert
        Assert.Equal("Color", cppEnum.Name);
        Assert.Equal(2, cppEnum.Values.Count);
        Assert.False(cppEnum.IsDeprecated);
    }

    /// <summary>Validates that <see cref="CppTypeAlias"/> stores Name and UnderlyingTypeName correctly.</summary>
    [Fact]
    public void CppTypeAlias_Construction_SetsNameAndUnderlyingType()
    {
        // Arrange / Act
        var alias = new CppTypeAlias("handle_t", "void*", false, null, null);

        // Assert
        Assert.Equal("handle_t", alias.Name);
        Assert.Equal("void*", alias.UnderlyingTypeName);
        Assert.False(alias.IsDeprecated);
    }

    /// <summary>Validates that <see cref="CppConcept"/> stores its name, template, and constraint correctly.</summary>
    [Fact]
    public void CppConcept_Construction_SetsNameTemplateAndConstraint()
    {
        // Arrange / Act
        var concept = new CppConcept(
            "Small",
            [new CppTemplateParam("T")],
            "template <typename T>",
            "sizeof(T) <= 8",
            false,
            null,
            null);

        // Assert
        Assert.Equal("Small", concept.Name);
        Assert.Equal("T", Assert.Single(concept.TemplateParams).Name);
        Assert.Equal("template <typename T>", concept.TemplateHeader);
        Assert.Equal("sizeof(T) <= 8", concept.ConstraintExpression);
        Assert.False(concept.IsDeprecated);
    }

    /// <summary>Validates that <see cref="CppNamespaceDecl"/> stores QualifiedName correctly.</summary>
    [Fact]
    public void CppNamespaceDecl_Construction_SetsQualifiedName()
    {
        // Arrange / Act
        var ns = new CppNamespaceDecl("mylib::rendering", [], [], [], [], null);

        // Assert
        Assert.Equal("mylib::rendering", ns.QualifiedName);
    }

    /// <summary>
    ///     Validates that the original positional <see cref="CppNamespaceDecl"/> constructor leaves
    ///     <see cref="CppNamespaceDecl.Concepts"/> empty and that concepts can be supplied by initializer.
    /// </summary>
    [Fact]
    public void CppNamespaceDecl_Concepts_DefaultsToEmptyAndStoresSuppliedConcepts()
    {
        // Arrange / Act
        var concept = new CppConcept("Small", [new CppTemplateParam("T")], "template <typename T>", "true", false, null, null);
        var plain = new CppNamespaceDecl("mylib", [], [], [], [], null);
        var withConcept = plain with { Concepts = [concept] };

        // Assert
        Assert.Empty(plain.Concepts);
        Assert.Same(concept, Assert.Single(withConcept.Concepts));
    }

    /// <summary>
    ///     Validates that <see cref="CppVariable"/> stores its properties and that
    ///     <see cref="CppNamespaceDecl.Variables"/> defaults to empty when not supplied.
    /// </summary>
    [Fact]
    public void CppVariable_Construction_SetsPropertiesAndNamespaceDefaultsToEmpty()
    {
        // Arrange / Act
        var variable = new CppVariable("pi", "const T", [new CppTemplateParam("T")], true, true, null, null, false, null, null);
        var empty = new CppNamespaceDecl("mylib", [], [], [], [], null);
        var withVariable = empty with { Variables = [variable] };

        // Assert
        Assert.Equal("pi", variable.Name);
        Assert.Equal("const T", variable.TypeName);
        Assert.Equal("T", Assert.Single(variable.TemplateParams).Name);
        Assert.True(variable.IsConstexpr);
        Assert.True(variable.IsInline);
        Assert.Null(variable.StorageClass);
        Assert.Empty(empty.Variables);
        Assert.Same(variable, Assert.Single(withVariable.Variables));
    }

    /// <summary>
    ///     Validates that <see cref="CppTemplateParam"/> stores its declaration and pack flag, and that
    ///     <see cref="CppDocComment.TemplateParams"/> and <see cref="CppFunction.TemplateParams"/> default to empty.
    /// </summary>
    [Fact]
    public void CppTemplateParam_DeclarationAndPack_StoredAndDocDefaultsEmpty()
    {
        // Arrange / Act
        var pack = new CppTemplateParam("Ts") { Declaration = "typename... Ts", IsPack = true };
        var doc = new CppDocComment("Summary.", null, [], null);
        var fn = new CppFunction("f", "void", [], CppAccessibility.Public, false, false, false, false, false, false, null, doc);

        // Assert
        Assert.Equal("typename... Ts", pack.Declaration);
        Assert.True(pack.IsPack);
        Assert.Null(new CppTemplateParam("T").Declaration);
        Assert.Empty(doc.TemplateParams);
        Assert.Empty(fn.TemplateParams);
    }

    /// <summary>Validates that <see cref="CppClass.IsSpecialization"/> defaults to <see langword="false"/> and stores a supplied value.</summary>
    [Fact]
    public void CppClass_IsSpecialization_DefaultsToFalse()
    {
        // Arrange / Act
        var primary = new CppClass("traits", [], [], [], [], [], [], false, false, null, null);
        var specialization = primary with { Name = "traits<int>", IsSpecialization = true };

        // Assert
        Assert.False(primary.IsSpecialization);
        Assert.True(specialization.IsSpecialization);
    }

    /// <summary>Validates that <see cref="CppUsingDeclaration"/> stores its name, declaration, access, location, and doc.</summary>
    [Fact]
    public void CppUsingDeclaration_Construction_SetsProperties()
    {
        // Arrange
        var location = new CppSourceLocation("/inc/a.h", 7);
        var doc = new CppDocComment("Runs.", null, [], null);

        // Act
        var usingDeclaration = new CppUsingDeclaration("run", "using Base<T>::run;", CppAccessibility.Protected, location, doc);

        // Assert
        Assert.Equal("run", usingDeclaration.Name);
        Assert.Equal("using Base<T>::run;", usingDeclaration.Declaration);
        Assert.Equal(CppAccessibility.Protected, usingDeclaration.Accessibility);
        Assert.Same(location, usingDeclaration.Location);
        Assert.Same(doc, usingDeclaration.Doc);
    }

    /// <summary>Validates that <see cref="CppClass.UsingDeclarations"/> defaults to empty and stores supplied declarations.</summary>
    [Fact]
    public void CppClass_UsingDeclarations_DefaultsToEmptyAndStoresSuppliedDeclarations()
    {
        // Arrange / Act
        var usingDeclaration = new CppUsingDeclaration("run", "using Base<T>::run;", CppAccessibility.Public, null, null);
        var plain = new CppClass("Derived", [], [], [], [], [], [], false, false, null, null);
        var withUsing = plain with { UsingDeclarations = [usingDeclaration] };

        // Assert
        Assert.Empty(plain.UsingDeclarations);
        Assert.Same(usingDeclaration, Assert.Single(withUsing.UsingDeclarations));
    }
    [Fact]
    public void CppVariable_IsSpecialization_DefaultsToFalse()
    {
        // Arrange / Act
        var primary = new CppVariable("size_v", "const int", [], true, false, null, "0", false, null, null);
        var specialization = primary with { Name = "size_v<int>", IsSpecialization = true };

        // Assert
        Assert.False(primary.IsSpecialization);
        Assert.True(specialization.IsSpecialization);
    }

    /// <summary>Validates that <see cref="CppClass.Enums"/> defaults to empty and stores supplied nested enums.</summary>
    [Fact]
    public void CppClass_Enums_DefaultsToEmptyAndStoresSuppliedEnums()
    {
        // Arrange / Act
        var nestedEnum = new CppEnum("Mode", [], false, null, null);
        var plain = new CppClass("Runner", [], [], [], [], [], [], false, false, null, null);
        var withEnum = plain with { Enums = [nestedEnum] };

        // Assert
        Assert.Empty(plain.Enums);
        Assert.Same(nestedEnum, Assert.Single(withEnum.Enums));
    }

    /// <summary>Validates that <see cref="CppCompilationResult"/> stores Namespaces and Errors correctly.</summary>
    [Fact]
    public void CppCompilationResult_Construction_SetsNamespacesAndErrors()
    {
        // Arrange
        var ns = new CppNamespaceDecl("mylib", [], [], [], [], null);
        var errors = new[] { "warning: something" };

        // Act
        var result = new CppCompilationResult([ns], errors);

        // Assert
        Assert.Single(result.Namespaces);
        Assert.Single(result.Errors);
    }

    /// <summary>Validates that the <see cref="CppAccessibility"/> enum contains Public, Protected, and Private values.</summary>
    [Fact]
    public void CppAccessibility_Values_ArePublicProtectedPrivate()
    {
        // Arrange / Act
        var values = Enum.GetValues<CppAccessibility>();

        // Assert
        Assert.Contains(CppAccessibility.Public, values);
        Assert.Contains(CppAccessibility.Protected, values);
        Assert.Contains(CppAccessibility.Private, values);
    }
}
