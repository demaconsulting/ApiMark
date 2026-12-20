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

    /// <summary>
    ///     Validates that the optional slots of a <see cref="CppDocComment"/> default to empty when not provided:
    ///     no examples and no template parameters, exceptions, return values, see-also
    ///     references, or labeled sections.
    /// </summary>
    [Fact]
    public void CppDocComment_OptionalSlots_WhenNotProvided_AreEmpty()
    {
        // Arrange / Act
        var doc = new CppDocComment("Summary.", null, [], null);

        // Assert
        Assert.Empty(doc.Examples);
        Assert.Empty(doc.TemplateParams);
        Assert.Empty(doc.Exceptions);
        Assert.Empty(doc.ReturnValues);
        Assert.Empty(doc.SeeAlso);
        Assert.Empty(doc.Sections);
    }

    /// <summary>
    ///     Validates that the examples, exceptions, return values, see-also references, and labeled sections of a
    ///     <see cref="CppDocComment"/> are stored as given, in order.
    /// </summary>
    [Fact]
    public void CppDocComment_Construction_SetsStructuredSlots()
    {
        // Arrange / Act
        var doc = new CppDocComment("Summary.", null, [], null)
        {
            Examples = [new CppCodeExample("f();", "cpp"), new CppCodeExample("g()", "py")],
            Exceptions = [new CppParamDoc("std::out_of_range", "When out of range.")],
            ReturnValues = [new CppParamDoc("0", "Success."), new CppParamDoc("-1", "Failure.")],
            SeeAlso = ["other"],
            Sections = [new CppDocSection("Warning", "Careful."), new CppDocSection("Note", "Noted.")],
        };

        // Assert
        Assert.Equal(["f();", "g()"], doc.Examples.Select(e => e.Code));
        Assert.Equal("py", doc.Examples[1].Language);
        Assert.Equal(new CppParamDoc("std::out_of_range", "When out of range."), Assert.Single(doc.Exceptions));
        Assert.Equal(["0", "-1"], doc.ReturnValues.Select(v => v.Name));
        Assert.Equal("other", Assert.Single(doc.SeeAlso));
        Assert.Equal(["Warning", "Note"], doc.Sections.Select(s => s.Label));
    }

    /// <summary>Validates that <see cref="CppDocSection"/> stores Label and Text correctly.</summary>
    [Fact]
    public void CppDocSection_Construction_SetsLabelAndText()
    {
        // Arrange / Act
        var section = new CppDocSection("Precondition", "The widget is open.");

        // Assert
        Assert.Equal("Precondition", section.Label);
        Assert.Equal("The widget is open.", section.Text);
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

    /// <summary>
    ///     Validates that the declaration details of classes, bases, enumerations, enumerators, and namespaces default to
    ///     undeclared (a <c>class</c> key, no written access, unscoped, no underlying type or initializer, not inline)
    ///     and store the supplied values.
    /// </summary>
    [Fact]
    public void CppTypeDeclarationDetails_Defaults_AreUndeclared()
    {
        // Arrange / Act
        var cls = new CppClass("Widget", [], [], [], [], [], [], false, false, null, null);
        var baseType = new CppBaseType("Bs") { Access = "protected", IsVirtual = true, IsPackExpansion = true };
        var en = new CppEnum("Mode", [], false, null, null);
        var value = new CppEnumValue("On", null) { Initializer = "0x10" };
        var ns = new CppNamespaceDecl("conf", [], [], [], [], null);

        // Assert: defaults
        Assert.Equal("class", cls.ClassKey);
        Assert.False(cls.IsTypedefNamed);
        Assert.Null(new CppBaseType("Shape").Access);
        Assert.Null(en.ScopedKeyword);
        Assert.Null(en.UnderlyingType);
        Assert.False(en.IsTypedefNamed);
        Assert.Null(new CppEnumValue("Off", null).Initializer);
        Assert.False(ns.IsInline);

        // Assert: supplied values
        Assert.Equal<(string?, bool, bool)>(("protected", true, true), (baseType.Access, baseType.IsVirtual, baseType.IsPackExpansion));
        Assert.Equal("0x10", value.Initializer);
        Assert.Equal("union", (cls with { ClassKey = "union" }).ClassKey);
        Assert.True((ns with { IsInline = true }).IsInline);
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

    /// <summary>
    ///     Validates that the declaration-head details of a function (specifiers, <c>= default</c>, explicit
    ///     specialization, requires-clauses), of a parameter (explicit object parameter), and the requires-clauses of
    ///     class, alias, and variable templates default to undeclared, and that each can be set.
    /// </summary>
    [Fact]
    public void CppFunction_HeadDetails_DefaultToUndeclared()
    {
        // Arrange / Act
        var fn = new CppFunction("get", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, null);
        var declared = fn with
        {
            IsInline = true,
            IsConstexpr = true,
            IsConsteval = true,
            IsDefaulted = true,
            IsSpecialization = true,
            TemplateArguments = "<int>",
            RequiresClause = "Sized<T>",
            TrailingRequiresClause = "(sizeof(T) > 1)",
        };
        var parameter = new CppParameter("self", "Self &&");
        var cls = new CppClass("Box", [], [], [], [], [], [], false, false, null, null);
        var alias = new CppTypeAlias("BoxOf", "Box<T>", false, null, null);
        var variable = new CppVariable("v", "const bool", [], true, false, null, "true", false, null, null);

        // Assert: the defaults
        Assert.False(fn.IsInline || fn.IsConstexpr || fn.IsConsteval || fn.IsDefaulted || fn.IsSpecialization);
        Assert.Null(fn.TemplateArguments);
        Assert.Null(fn.RequiresClause);
        Assert.Null(fn.TrailingRequiresClause);
        Assert.False(parameter.IsExplicitObject);
        Assert.Null(cls.RequiresClause);
        Assert.Null(alias.RequiresClause);
        Assert.Null(variable.RequiresClause);

        // Assert: the set values
        Assert.True(declared.IsInline && declared.IsConstexpr && declared.IsConsteval && declared.IsDefaulted && declared.IsSpecialization);
        Assert.Equal("<int>", declared.TemplateArguments);
        Assert.Equal("Sized<T>", declared.RequiresClause);
        Assert.Equal("(sizeof(T) > 1)", declared.TrailingRequiresClause);
        Assert.True((parameter with { IsExplicitObject = true }).IsExplicitObject);
        Assert.Equal("Sized<T>", (cls with { RequiresClause = "Sized<T>" }).RequiresClause);
    }

    /// <summary>
    ///     Validates that the data member and variable specifiers, the bit-field width, and the attributes and
    ///     deprecation message of functions, data members, variables, classes, and enumerations default to undeclared,
    ///     and that each can be set.
    /// </summary>
    [Fact]
    public void CppField_DeclarationDetails_DefaultToUndeclared()
    {
        // Arrange / Act
        var field = new CppField("flags", "unsigned int", CppAccessibility.Public, false, false, null, null);
        var declared = field with
        {
            IsConstexpr = true,
            IsInline = true,
            IsMutable = true,
            IsConstinit = true,
            IsThreadLocal = true,
            BitWidth = "3",
            Attributes = ["maybe_unused"],
            DeprecationMessage = "use g",
        };
        var variable = new CppVariable("v", "int", [], false, false, null, null, false, null, null);
        var fn = new CppFunction("get", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, null);
        var cls = new CppClass("Box", [], [], [], [], [], [], false, false, null, null);
        var en = new CppEnum("Mode", [], false, null, null);

        // Assert: the defaults
        Assert.False(field.IsConstexpr || field.IsInline || field.IsMutable || field.IsConstinit || field.IsThreadLocal);
        Assert.Null(field.BitWidth);
        Assert.False(variable.IsConstinit || variable.IsThreadLocal);
        Assert.Empty(field.Attributes);
        Assert.Empty(variable.Attributes);
        Assert.Empty(fn.Attributes);
        Assert.Empty(cls.Attributes);
        Assert.Empty(en.Attributes);
        Assert.Null(field.DeprecationMessage ?? variable.DeprecationMessage ?? fn.DeprecationMessage ?? cls.DeprecationMessage ?? en.DeprecationMessage);

        // Assert: the set values
        Assert.True(declared.IsConstexpr && declared.IsInline && declared.IsMutable && declared.IsConstinit && declared.IsThreadLocal);
        Assert.Equal("3", declared.BitWidth);
        Assert.Equal(["maybe_unused"], declared.Attributes);
        Assert.Equal("use g", declared.DeprecationMessage);
        Assert.Equal(["nodiscard"], (fn with { Attributes = ["nodiscard"] }).Attributes);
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

    /// <summary>
    ///     Returns the literal that <see cref="CppSpellingScanner.SkipLiteral(ReadOnlySpan{char}, int)"/> steps over
    ///     from the first quote of a spelling.
    /// </summary>
    /// <param name="text">The spelling; must hold a quote.</param>
    /// <returns>The text from the first quote to the end the scanner returns.</returns>
    private static string FirstLiteral(string text)
    {
        var quoteIndex = text.IndexOfAny(['\'', '"']);
        var end = CppSpellingScanner.SkipLiteral(text, quoteIndex);
        Assert.True(end > quoteIndex, $"No literal at offset {quoteIndex} of {text}");
        return text[quoteIndex..end];
    }

    /// <summary>
    ///     Validates that a character literal holding a parenthesis, angle bracket, comma, escaped quote, backslash, or
    ///     double quote, with or without an encoding prefix, ends just after its closing quote.
    /// </summary>
    /// <param name="text">The spelling.</param>
    /// <param name="expected">The literal the scanner steps over.</param>
    [Theory]
    [InlineData("Box<'('> (*)(int)", "'('")]
    [InlineData("Box<')'> (*)(int)", "')'")]
    [InlineData("Box<'<'>", "'<'")]
    [InlineData("Box<'>'>", "'>'")]
    [InlineData("Box<','>", "','")]
    [InlineData(@"Box<'\''>", @"'\''")]
    [InlineData(@"Box<'\\'> (*)(int)", @"'\\'")]
    [InlineData("Box<'\"'>", "'\"'")]
    [InlineData("Box<u8'('>", "'('")]
    [InlineData("Box<u'('>", "'('")]
    [InlineData("Box<U')'>", "')'")]
    [InlineData("Box<L'('>", "'('")]
    public void CppSpellingScanner_SkipLiteral_CharacterLiterals_EndAfterClosingQuote(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, FirstLiteral(text));
    }

    /// <summary>
    ///     Validates that a string literal holding a parenthesis, comma, escaped quote, or escaped backslash, with or
    ///     without an encoding prefix or a user-defined suffix, ends just after its closing quote.
    /// </summary>
    /// <param name="text">The spelling.</param>
    /// <param name="expected">The literal the scanner steps over.</param>
    [Theory]
    [InlineData("Str<\"a)b\"> (*)(int)", "\"a)b\"")]
    [InlineData("Str<\",\">", "\",\"")]
    [InlineData(@"Str<""x\""(y"">", @"""x\""(y""")]
    [InlineData(@"f(""\\"", ')')", @"""\\""")]
    [InlineData("u8\"a)b\"", "\"a)b\"")]
    [InlineData("L\"(\"", "\"(\"")]
    [InlineData("\"a)b\"_s", "\"a)b\"")]
    public void CppSpellingScanner_SkipLiteral_StringLiterals_EndAfterClosingQuote(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, FirstLiteral(text));
    }

    /// <summary>
    ///     Validates that a raw string literal, with any prefix and a delimiter of up to 16 characters, ends after its
    ///     closing delimiter, with no escapes, and that a delimiter that is too long or holds a space is not a raw
    ///     string, so the text is lexed as an ordinary string.
    /// </summary>
    /// <param name="text">The spelling.</param>
    /// <param name="expected">The literal the scanner steps over.</param>
    [Theory]
    [InlineData("R\"x(q)\")x\", 1", "\"x(q)\")x\"")]
    [InlineData("R\"(a)b)\"", "\"(a)b)\"")]
    [InlineData(@"u8R""(\"")x"")"" + 1", @"""(\"")x"")""")]
    [InlineData("LR\"d()d\" x", "\"d()d\"")]
    [InlineData("uR\"(\")\"", "\"(\")\"")]
    [InlineData("UR\"(\")\"", "\"(\")\"")]
    [InlineData("R\"0123456789abcdef()\")0123456789abcdef\"", "\"0123456789abcdef()\")0123456789abcdef\"")]
    [InlineData("R\"0123456789abcdefg()\")0123456789abcdefg\"", "\"0123456789abcdefg()\"")]
    [InlineData("R\"a b()\")a b\"", "\"a b()\"")]
    public void CppSpellingScanner_SkipLiteral_RawStringLiterals_EndAfterDelimiter(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, FirstLiteral(text));
    }

    /// <summary>
    ///     Validates that the quote of a digit separator does not open a literal, while the quote after an encoding
    ///     prefix that ends in a digit (<c>u8'('</c>) does.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_SkipLiteral_DigitSeparators_NotLiterals()
    {
        // Act / Assert: digit separators in decimal, hexadecimal, fractional, and template-argument numbers
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral("1'000", 1));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral("0x1'F", 3));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral(".5'0", 2));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral("Num<1'000'000>", 9));

        // Act / Assert: a character literal after an encoding prefix that ends in a digit
        Assert.Equal("Box<u8'('>".Length - 1, CppSpellingScanner.SkipLiteral("Box<u8'('>", 6));
    }

    /// <summary>
    ///     Validates that a string after an identifier that merely ends in <c>R</c> is an ordinary string, not a raw
    ///     string, and that a real raw string with the same text is stepped over whole.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_SkipLiteral_IdentifierEndingInR_StringIsNotRaw()
    {
        // Act / Assert
        Assert.Equal("\"(x\"", FirstLiteral("BUFFER\"(x\" \")\""));
        Assert.Equal("\"a)b\"", FirstLiteral("BAR\"a)b\" + 1"));
        Assert.Equal("\"(x\" \")\"", FirstLiteral("R\"(x\" \")\""));
    }

    /// <summary>
    ///     Validates that an unterminated literal ends at the end of the text, and that an offset that is not a quote
    ///     or is out of range opens no literal, so a scan never loops or reads out of range.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_SkipLiteral_Unterminated_EndsAtTextEnd()
    {
        // Act / Assert: unterminated character, string, escaped, and raw string literals
        Assert.Equal(6, CppSpellingScanner.SkipLiteral("Box<'(", 4));
        Assert.Equal(5, CppSpellingScanner.SkipLiteral("\"abc\\", 0));
        Assert.Equal(8, CppSpellingScanner.SkipLiteral("R\"x(abc)", 1));
        Assert.Equal(5, CppSpellingScanner.SkipLiteral("R\"abc", 1));
        Assert.Equal(1, CppSpellingScanner.SkipLiteral("'", 0));

        // Act / Assert: no literal opens at a non-quote or out-of-range offset
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral("Box<int>", 3));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral("'a'", 3));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral("'a'", -1));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral(string.Empty, 0));
    }

    /// <summary>
    ///     Validates that the UTF-8 byte overload lexes header bytes like the character overload, including literals
    ///     that hold non-ASCII characters, a raw string, a digit separator, and an identifier ending in <c>R</c>.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_SkipLiteral_SourceBytes_MatchesCharacterScan()
    {
        // Arrange
        static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        var ordinary = Utf8("\"é)\" + 1");
        var raw = Utf8("R\"d(ü)\")d\" + 1");
        var notRaw = Utf8("BUFFER\"(x\" \")\"");

        // Act / Assert
        Assert.Equal(Utf8("\"é)\"").Length, CppSpellingScanner.SkipLiteral(ordinary, 0));
        Assert.Equal(Utf8("R\"d(ü)\")d\"").Length, CppSpellingScanner.SkipLiteral(raw, 1));
        Assert.Equal(Utf8("BUFFER\"(x\"").Length, CppSpellingScanner.SkipLiteral(notRaw, 6));
        Assert.Equal(-1, CppSpellingScanner.SkipLiteral(Utf8("1'000"), 1));
        Assert.Equal(Utf8("u8'('").Length, CppSpellingScanner.SkipLiteral(Utf8("u8'('"), 2));
    }

    /// <summary>
    ///     Validates that every character of every literal, quotes included, is masked with the same offsets, that an
    ///     encoding prefix and a digit separator are kept, and that a text without a quote is returned as is.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_MaskLiterals_Literals_MaskedWithSameOffsets()
    {
        // Arrange
        const string plain = "void (*)(int)";

        // Act / Assert
        Assert.Equal("Box<___> (*)(int)", CppSpellingScanner.MaskLiterals("Box<'('> (*)(int)"));
        Assert.Equal("Box<u8___>", CppSpellingScanner.MaskLiterals("Box<u8'('>"));
        Assert.Equal("f(_____, ___, R_________)", CppSpellingScanner.MaskLiterals("f(\"a)b\", ')', R\"x(q)\")x\")"));
        Assert.Equal("Num<1'000>", CppSpellingScanner.MaskLiterals("Num<1'000>"));
        Assert.Same(plain, CppSpellingScanner.MaskLiterals(plain));
    }

    /// <summary>
    ///     Validates that the matching parenthesis is found with parentheses inside character and string literals
    ///     ignored, and that an unclosed parenthesis gives -1.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_FindMatchingParenthesis_LiteralParentheses_Skipped()
    {
        // Act / Assert
        Assert.Equal(4, CppSpellingScanner.FindMatchingParenthesis("(')')", 0));
        Assert.Equal(16, CppSpellingScanner.FindMatchingParenthesis("(decltype(\"a)b\"))", 0));
        Assert.Equal(29, CppSpellingScanner.FindMatchingParenthesis("noexcept(sizeof(Box<')'>) > 0)", 8));
        Assert.Equal(-1, CppSpellingScanner.FindMatchingParenthesis("(')'", 0));
    }

    /// <summary>
    ///     Validates that a template-argument list is skipped whole with brackets and parentheses inside character and
    ///     string literals ignored, and that a parenthesized comparison is still stepped over.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_SkipTemplateArguments_LiteralBrackets_Skipped()
    {
        // Act / Assert
        Assert.Equal(8, CppSpellingScanner.SkipTemplateArguments("Box<'('> (*)(int)", 3));
        Assert.Equal(8, CppSpellingScanner.SkipTemplateArguments("Box<'<'> (*)(int)", 3));
        Assert.Equal(8, CppSpellingScanner.SkipTemplateArguments("Box<'>'> (*)(int)", 3));
        Assert.Equal(10, CppSpellingScanner.SkipTemplateArguments("Str<\"a>b\"> (*)(int)", 3));
        Assert.Equal(12, CppSpellingScanner.SkipTemplateArguments("Box<(1 > 2)> (*)(int)", 3));
        Assert.Equal(7, CppSpellingScanner.SkipTemplateArguments("Box<'('", 3));
    }

    /// <summary>
    ///     Validates that a character is found at the top level with brackets and the character itself inside literals
    ///     ignored, and not found inside template arguments.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_FindTopLevel_LiteralBrackets_Skipped()
    {
        // Act / Assert
        Assert.Equal(8, CppSpellingScanner.FindTopLevel("Box<')'>[2]", '['));
        Assert.Equal(8, CppSpellingScanner.FindTopLevel("Box<'['>[4]", '['));
        Assert.Equal(-1, CppSpellingScanner.FindTopLevel("std::unique_ptr<int[]>", '['));
        Assert.Equal(-1, CppSpellingScanner.FindTopLevel("Box<'['>", '['));
    }

    /// <summary>
    ///     Validates that whitespace runs outside literals are collapsed to one space and trimmed at the ends, while
    ///     the whitespace inside character, string, and raw string literals is kept as written.
    /// </summary>
    [Theory]
    [InlineData("  noexcept(sizeof(Box<\"a  b\">)\t\t> 0)  ", "noexcept(sizeof(Box<\"a  b\">) > 0)")]
    [InlineData("<'y'  \n >", "<'y' >")]
    [InlineData("<'\t' ,  \"\\\"  x\" >", "<'\t' , \"\\\"  x\" >")]
    [InlineData("<R\"d(a  \"  b)d\"   >", "<R\"d(a  \"  b)d\" >")]
    [InlineData("<1'000  ,  2>", "<1'000 , 2>")]
    [InlineData(" \t\n", "")]
    [InlineData("const", "const")]
    public void CppSpellingScanner_CollapseWhitespaceOutsideLiterals_LiteralWhitespace_Kept(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, CppSpellingScanner.CollapseWhitespaceOutsideLiterals(text));
    }

    /// <summary>
    ///     Validates that the nesting state tracks template-argument depth apart from expression and declarator-group
    ///     depth: a comparison inside parentheses, brackets, or braces neither opens nor closes a list, each <c>&gt;</c>
    ///     of <c>&gt;&gt;</c> closes one list, <c>-&gt;</c> closes none, <c>&lt;&lt;</c>, <c>&lt;=</c>, a spaced
    ///     <c>&lt;</c>, and a <c>&lt;</c> after a number, <c>)</c>, or <c>]</c> open none, a misread list is dropped at
    ///     the closer of its group or at a closer with no group open, a closer with nothing open changes nothing, and
    ///     the UTF-8 byte overload follows the same rules.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_Nesting_TemplateAndBracketDepths_TrackedSeparately()
    {
        // Arrange: advance over a whole text and report the template, expression, and group depths
        static (int Template, int Expression, int Group) Depths(string text)
        {
            var nesting = default(CppSpellingScanner.Nesting);
            var i = 0;
            while (i < text.Length)
            {
                i = nesting.Advance(text, i);
            }

            return (nesting.TemplateDepth, nesting.ExpressionDepth, nesting.GroupDepth);
        }

        static (int Template, int Expression, int Group) ByteDepths(string text)
        {
            var source = System.Text.Encoding.UTF8.GetBytes(text);
            var nesting = default(CppSpellingScanner.Nesting);
            var i = 0;
            while (i < source.Length)
            {
                i = nesting.Advance(source, i);
            }

            return (nesting.TemplateDepth, nesting.ExpressionDepth, nesting.GroupDepth);
        }

        // Act / Assert: a parenthesized comparison is an expression inside the lists, and >> closes two lists
        Assert.Equal((2, 1, 0), Depths("Box<Inner<(1 > 2"));
        Assert.Equal((1, 0, 0), Depths("Box<Inner<(1 > 2)>"));
        Assert.Equal((0, 0, 0), Depths("Box<Inner<(1 > 2)>>"));

        // Act / Assert: brackets and braces are expressions, so a comparison inside them closes nothing
        Assert.Equal((1, 1, 0), Depths("TBox<int[N > 1"));
        Assert.Equal((1, 1, 0), Depths("Box<bool{2 > 1"));
        Assert.Equal((0, 0, 0), Depths("TBox<int[N > 1 ? 1 : 2]>"));

        // Act / Assert: operators spelled with '<' or '>' open and close nothing
        Assert.Equal((1, 0, 0), Depths("Box<p->x"));
        Assert.Equal((1, 0, 0), Depths("IBox<1 << 2"));
        Assert.Equal((1, 0, 0), Depths("IBox<1 <<= 2"));
        Assert.Equal((1, 0, 0), Depths("Box<a <= b"));
        Assert.Equal((1, 0, 0), Depths("Box<a <=> b"));
        Assert.Equal((1, 0, 0), Depths("Box<1 < 2"));
        Assert.Equal((1, 0, 0), Depths("Box<1<2"));
        Assert.Equal((1, 0, 0), Depths("Box<sizeof(int)<4"));
        Assert.Equal((1, 0, 0), Depths("Box<a[1]<2"));
        Assert.Equal((0, 0, 0), Depths("auto (int) -> Box<(1 > 2)>"));

        // Act / Assert: a parenthesis after a name is an expression; any other in a type is a group
        Assert.Equal((0, 1, 0), Depths("decltype(a < b"));
        Assert.Equal((0, 0, 1), Depths("void (*"));
        Assert.Equal((1, 0, 1), Depths("void (*)(Box<int"));

        // Act / Assert: a list misread inside a group is dropped at the group's closer
        Assert.Equal((0, 0, 0), Depths("(a<b)"));
        Assert.Equal(5, CppSpellingScanner.FindTopLevel("(a<b)[2]", '['));

        // Act / Assert: a closer with nothing open changes nothing, and one with only a list open drops the list
        Assert.Equal((0, 0, 0), Depths(")]}>"));
        Assert.Equal((0, 0, 0), Depths("a<b)"));
        Assert.Equal((0, 0, 0), Depths("a<b}"));
        Assert.Equal((1, 0, 0), Depths("a<b]c<d"));

        // Act / Assert: header bytes follow the same rules
        Assert.Equal((0, 0, 0), ByteDepths("Box<Inner<(1 > 2)>>"));
        Assert.Equal((1, 1, 0), ByteDepths("TBox<int[N > 1"));
        Assert.Equal((1, 0, 0), ByteDepths("IBox<1 << 2"));
        Assert.Equal((1, 0, 0), ByteDepths("Box<\u00e9 < 2"));
    }

    /// <summary>
    ///     Validates that a template-argument list whose arguments hold parenthesized comparisons and shifts, a
    ///     comparison inside array bounds or braces, an unparenthesized less-than, shift, or less-or-equal comparison,
    ///     nested lists closed by <c>&gt;&gt;</c>, or an arrow is skipped whole, up to its last <c>&gt;</c>.
    /// </summary>
    /// <remarks>Regression test: a bracket, a brace, or an unparenthesized <c>&lt;</c> ended the list early or never.</remarks>
    /// <param name="type">The type whose template-argument list is skipped; a declarator group follows it.</param>
    [Theory]
    [InlineData("Box<(1 > 2)>")]
    [InlineData("Box<(1 < 2)>")]
    [InlineData("IBox<(a >> 1)>")]
    [InlineData("std::array<int, (3 > 2)>")]
    [InlineData("Box<Inner<(1 > 2)>>")]
    [InlineData("TBox<int[N > 1 ? 1 : 2]>")]
    [InlineData("TBox<int[N < 2 ? 1 : 2]>")]
    [InlineData("Box<bool{2 > 1}>")]
    [InlineData("Box<1 < 2>")]
    [InlineData("IBox<1 << 2>")]
    [InlineData("Box<a <= b>")]
    [InlineData("TBox<Box<N < 2>>")]
    [InlineData("Box<p->x>")]
    public void CppSpellingScanner_SkipTemplateArguments_ComparisonArguments_SkippedWhole(string type)
    {
        // Arrange
        var text = $"{type} (*)(int)";

        // Act
        var end = CppSpellingScanner.SkipTemplateArguments(text, type.IndexOf('<'));

        // Assert
        Assert.Equal(type.Length, end);
    }

    /// <summary>
    ///     Validates that the array bounds after template arguments holding comparisons and shifts, parenthesized or
    ///     not, inside brackets, or nested, and after a <c>decltype</c> operand holding a comparison, are found at the
    ///     top level, while a type with no bounds outside its template arguments has none.
    /// </summary>
    /// <remarks>Regression test: one depth counter for angle brackets and parentheses missed the bounds.</remarks>
    /// <param name="text">The type spelling.</param>
    /// <param name="hasBounds">Whether the type ends with top-level bounds <c>[2]</c>.</param>
    [Theory]
    [InlineData("Box<(1 > 2)>[2]", true)]
    [InlineData("Box<(1 < 2)>[2]", true)]
    [InlineData("IBox<(a >> 1)>[2]", true)]
    [InlineData("std::array<int, (3 > 2)>[2]", true)]
    [InlineData("Box<Inner<(1 > 2)>>[2]", true)]
    [InlineData("TBox<int[N > 1 ? 1 : 2]>[2]", true)]
    [InlineData("TBox<int[N < 2 ? 1 : 2]>[2]", true)]
    [InlineData("Box<1 < 2>[2]", true)]
    [InlineData("IBox<1 << 2>[2]", true)]
    [InlineData("Box<a <= b>[2]", true)]
    [InlineData("decltype(a < b)[2]", true)]
    [InlineData("Box<(1 > 2)>", false)]
    [InlineData("std::unique_ptr<int[]>", false)]
    [InlineData("TBox<int[N > 1 ? 1 : 2]>", false)]
    public void CppSpellingScanner_FindTopLevel_ComparisonArguments_FindsArrayBounds(string text, bool hasBounds)
    {
        // Act
        var bounds = CppSpellingScanner.FindTopLevel(text, '[');

        // Assert
        Assert.Equal(hasBounds ? text.Length - "[2]".Length : -1, bounds);
    }

    /// <summary>
    ///     Validates that the literals, the content of template-argument lists, and the content of expressions are
    ///     masked with the same offsets while their outer delimiters and the declarator text around them are kept.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_MaskNestedText_TemplateArgumentsAndExpressions_Masked()
    {
        // Arrange
        string[] spellings =
        [
            "Box<(1 > 2)> (*)(int)",
            "Box<1 < 2> (*)(int)",
            "TBox<Box<(1 > 2)>> (*)(Box<int>)",
            "decltype(a < b)[2]",
            "Box<'('> (*)(int)",
            "_Atomic(void (*)(int))",
            "void (*[4])(int)",
            "auto (int) -> Box<int>",
        ];

        // Act
        var masked = spellings.Select(CppSpellingScanner.MaskNestedText).ToList();

        // Assert
        Assert.Equal(
            [
                "Box<_______> (*)(int)",
                "Box<_____> (*)(int)",
                "TBox<____________> (*)(Box<___>)",
                "decltype(_____)[_]",
                "Box<___> (*)(int)",
                "_Atomic(_____________)",
                "void (*[_])(int)",
                "auto (int) -> Box<___>",
            ],
            masked);
        Assert.All(spellings.Zip(masked), pair => Assert.Equal(pair.First.Length, pair.Second.Length));
    }

    /// <summary>
    ///     Validates that the matching parenthesis is found when the parentheses hold template arguments with
    ///     comparisons, a less-than comparison, or a misread template-argument list.
    /// </summary>
    [Fact]
    public void CppSpellingScanner_FindMatchingParenthesis_ComparisonsInside_Paired()
    {
        // Act / Assert
        Assert.Equal(18, CppSpellingScanner.FindMatchingParenthesis("(Box<(1 > 2)>, int) const", 0));
        Assert.Equal(6, CppSpellingScanner.FindMatchingParenthesis("(a < b)[2]", 0));
        Assert.Equal(9, CppSpellingScanner.FindMatchingParenthesis("(a<b, (c))", 0));
        Assert.Equal(22, CppSpellingScanner.FindMatchingParenthesis("noexcept(sizeof(a) > 0) -> int", 8));
    }
}
