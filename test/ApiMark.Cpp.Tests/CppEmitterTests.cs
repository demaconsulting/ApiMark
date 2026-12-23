// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections.Generic;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;
using Xunit;

namespace ApiMark.Cpp.Tests;

/// <summary>Unit tests for <see cref="CppEmitter"/>.</summary>
public class CppEmitterTests
{
    /// <summary>Builds a minimal <see cref="CppEmitter"/> with one namespace and one class for testing.</summary>
    private static (CppEmitter emitter, SortedDictionary<string, CppEmitter.NamespaceDeclarations> nsDecls, CppTypeLinkResolver resolver) BuildMinimalEmitter()
    {
        var options = new CppGeneratorOptions
        {
            LibraryName = "TestLib",
            PublicIncludeRoots = [FixturePaths.GetFixtureIncludeDir()],
        };
        var nsDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        var ns = new CppEmitter.NamespaceDeclarations("testlib", new CppDocComment("A test library.", null, [], null));
        ns.Classes.Add(new CppClass("Widget", [], [], [], [], [], [], false, false, null,
            new CppDocComment("A widget.", null, [], null)));
        nsDecls["testlib"] = ns;
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "testlib::Widget", "testlib/Widget" },
        });
        var emitter = new CppEmitter(options, nsDecls, resolver);
        return (emitter, nsDecls, resolver);
    }

    /// <summary>Validates that passing null to <see cref="CppEmitter.Emit"/> throws <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void CppEmitter_Emit_NullFactory_ThrowsArgumentNullException()
    {
        // Arrange
        var (emitter, _, _) = BuildMinimalEmitter();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => emitter.Emit(null!, new EmitConfig(), new InMemoryContext()));
    }

    /// <summary>Validates that <see cref="OutputFormat.GradualDisclosure"/> produces more than one writer.</summary>
    [Fact]
    public void CppEmitter_Emit_GradualDisclosureFormat_ProducesMultipleFiles()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, _, _) = BuildMinimalEmitter();

        // Act
        emitter.Emit(factory, new EmitConfig { Format = OutputFormat.GradualDisclosure }, new InMemoryContext());

        // Assert
        Assert.True(factory.Writers.Count > 1, "GradualDisclosure format must produce more than one writer");
    }

    /// <summary>Validates that <see cref="OutputFormat.SingleFile"/> produces exactly one writer keyed as "api".</summary>
    [Fact]
    public void CppEmitter_Emit_SingleFileFormat_ProducesSingleApiFile()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var (emitter, _, _) = BuildMinimalEmitter();

        // Act
        emitter.Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, new InMemoryContext());

        // Assert
        Assert.True(factory.HasWriter("", "api"), "SingleFile format must produce an api writer");
        Assert.Single(factory.Writers);
    }

    /// <summary>Validates that CppNames leaves regular names unchanged.</summary>
    [Fact]
    public void CppNames_RegularClassName_IsUnchanged()
    {
        // Arrange / Act
        var (names, classKey) = BuildNames("ns", new CppClass("MyClass", [], [], [], [], [], [], false, false, null, null));

        // Assert
        Assert.Equal("MyClass", names.Name(classKey));
    }


    /// <summary>Validates that <see cref="CppEmitter.BuildClassDeclaration"/> returns the class name for a non-final class with no bases.</summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_NonFinalNoBase_ReturnsJustClassName()
    {
        // Arrange
        var cls = new CppClass("Circle", [], [], [], [], [], [], false, false, null, null);

        // Act
        var result = CppEmitter.BuildClassDeclaration(cls);

        // Assert
        Assert.Equal("class Circle", result);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> writes the storage class,
    ///     drops the top-level <c>const</c> that <c>constexpr</c> implies, and binds a pointer to its name.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_QualifiersAndPointer_ReadAsWritten()
    {
        // Arrange
        var externVariable = new CppVariable("counter", "int", [], false, false, "extern", null, false, null, null);
        var staticVariable = new CppVariable("hits", "long", [], false, false, "static", null, false, null, null);
        var pointerVariable = new CppVariable("name", "const char *const", [], true, true, null, "\"w\"", false, null, null);

        // Act / Assert
        Assert.Equal("extern int counter;", CppEmitter.BuildVariableDeclaration(externVariable));
        Assert.Equal("static long hits;", CppEmitter.BuildVariableDeclaration(staticVariable));
        Assert.Equal("inline constexpr const char *name = \"w\";", CppEmitter.BuildVariableDeclaration(pointerVariable));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> keeps the <c>const</c> of a
    ///     <c>constexpr</c> reference, because it qualifies the referred-to object rather than the variable.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_ConstexprReference_KeepsConst()
    {
        // Arrange
        var singleReference = new CppVariable("ref", "const int &", [], true, true, null, null, false, null, null);
        var doubleReference = new CppVariable("temp", "const int &&", [], true, false, null, null, false, null, null);

        // Act / Assert
        Assert.Equal("inline constexpr const int &ref;", CppEmitter.BuildVariableDeclaration(singleReference));
        Assert.Equal("constexpr const int &&temp;", CppEmitter.BuildVariableDeclaration(doubleReference));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> puts the name inside the
    ///     declarator of a function-pointer, member-pointer, array-reference, or array type instead of
    ///     after the type spelling.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_ParenthesizedAndArrayTypes_InsertsNameIntoDeclarator()
    {
        // Arrange
        var callback = new CppVariable("callback", "void (*)(int)", [], false, false, "extern", null, false, null, null);
        var handler = new CppVariable("handler", "void (Widget::*)(int) const", [], false, true, null, null, false, null, null);
        var arrayRef = new CppVariable("arr", "int (&)[4]", [], false, false, "extern", null, false, null, null);
        var array = new CppVariable("arr", "int[4]", [], false, false, "extern", null, false, null, null);

        // Act / Assert
        Assert.Equal("extern void (*callback)(int);", CppEmitter.BuildVariableDeclaration(callback));
        Assert.Equal("inline void (Widget::*handler)(int) const;", CppEmitter.BuildVariableDeclaration(handler));
        Assert.Equal("extern int (&arr)[4];", CppEmitter.BuildVariableDeclaration(arrayRef));
        Assert.Equal("extern int arr[4];", CppEmitter.BuildVariableDeclaration(array));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> writes the name after a type whose
    ///     template arguments hold a function pointer, and drops the implied <c>const</c> of such a
    ///     <c>constexpr</c> variable from the front of the type.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_DeclaratorsInsideTemplateArguments_NameAfterType()
    {
        // Arrange
        var callbacks = new CppVariable("g_callbacks", "box<void (*)(int)>", [], false, false, "extern", null, false, null, null);
        var empty = new CppVariable("empty", "const box<void (*)(int)>", [], true, true, null, "{}", false, null, null);

        // Act / Assert
        Assert.Equal("extern box<void (*)(int)> g_callbacks;", CppEmitter.BuildVariableDeclaration(callbacks));
        Assert.Equal("inline constexpr box<void (*)(int)> empty = {};", CppEmitter.BuildVariableDeclaration(empty));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> drops the top-level
    ///     <c>const</c> that clang writes inside the declarator group of a <c>constexpr</c> function,
    ///     member-function, or array pointer, so the declaration reads as written, while a
    ///     <c>constexpr</c> reference to a const pointer keeps its <c>const</c>.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_ConstexprPointerGroups_DropImpliedConst()
    {
        // Arrange: the types as clang reports them for constexpr declarations
        var callback = new CppVariable("Callback", "void (*const)(int)", [], true, false, null, null, false, null, null);
        var handler = new CppVariable("Handler", "void (Widget::*const)(int) const", [], true, true, null, null, false, null, null);
        var rows = new CppVariable("Rows", "const int (*const)[4]", [], true, false, null, null, false, null, null);
        var reference = new CppVariable("Ref", "void (*const &)(int)", [], true, false, null, null, false, null, null);

        // Act / Assert
        Assert.Equal("constexpr void (*Callback)(int);", CppEmitter.BuildVariableDeclaration(callback));
        Assert.Equal("inline constexpr void (Widget::*Handler)(int) const;", CppEmitter.BuildVariableDeclaration(handler));
        Assert.Equal("constexpr const int (*Rows)[4];", CppEmitter.BuildVariableDeclaration(rows));
        Assert.Equal("constexpr void (*const &Ref)(int);", CppEmitter.BuildVariableDeclaration(reference));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildDeclarator"/> handles a const function pointer, a
    ///     function pointer returning a function pointer, a pointer array, arrays of function pointers, and array
    ///     bounds inside template arguments.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildDeclarator_NestedAndQualifiedDeclarators_InsertsNameAtDeclaratorPosition()
    {
        // Act / Assert
        Assert.Equal("int (*const fp)(int)", CppEmitter.BuildDeclarator("int (*const)(int)", "fp"));
        Assert.Equal("void (*(*fp)(int))(double)", CppEmitter.BuildDeclarator("void (*(*)(int))(double)", "fp"));
        Assert.Equal("const char *names[3]", CppEmitter.BuildDeclarator("const char *[3]", "names"));
        Assert.Equal("void (*handlers[4])(int)", CppEmitter.BuildDeclarator("void (*[4])(int)", "handlers"));
        Assert.Equal("void (*const grid[2][3])(int)", CppEmitter.BuildDeclarator("void (*const[2][3])(int)", "grid"));
        Assert.Equal("std::unique_ptr<int[]> buffer", CppEmitter.BuildDeclarator("std::unique_ptr<int[]>", "buffer"));
        Assert.Equal("int count", CppEmitter.BuildDeclarator("int", "count"));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildDeclarator"/> leaves a function-pointer or array-pointer
    ///     type inside template arguments alone and puts the name after the whole type, or into the
    ///     declarator group that follows the template arguments.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildDeclarator_DeclaratorsInsideTemplateArguments_NameAfterType()
    {
        // Act / Assert
        Assert.Equal("std::vector<void (*)(int)> callbacks", CppEmitter.BuildDeclarator("std::vector<void (*)(int)>", "callbacks"));
        Assert.Equal("std::unique_ptr<FILE, int (*)(FILE *)> file", CppEmitter.BuildDeclarator("std::unique_ptr<FILE, int (*)(FILE *)>", "file"));
        Assert.Equal("std::map<int, void (*)()> handlers", CppEmitter.BuildDeclarator("std::map<int, void (*)()>", "handlers"));
        Assert.Equal("box<int (*)[4]> rows", CppEmitter.BuildDeclarator("box<int (*)[4]>", "rows"));
        Assert.Equal("box<box<void (&)(int)>> nested", CppEmitter.BuildDeclarator("box<box<void (&)(int)>>", "nested"));
        Assert.Equal("box<void (*)(int)> (*make)(int)", CppEmitter.BuildDeclarator("box<void (*)(int)> (*)(int)", "make"));
        Assert.Equal("void (*accept)(box<void (*)(int)>)", CppEmitter.BuildDeclarator("void (*)(box<void (*)(int)>)", "accept"));
    }

    /// <summary>
    ///     Validates that a parenthesized comparison inside template arguments neither hides a member-pointer
    ///     declarator group whose class has it, nor is taken for a declarator group, so the name goes inside the group
    ///     of a variable and of a function returning such a member pointer.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildDeclarator_ParenthesizedTemplateArgument_InsertsNameAtDeclaratorPosition()
    {
        // Arrange: a function returning a member-function pointer into Box<(1 > 2)>
        var memberPointerFunction = MakeFunction("mp", "void (Box<(1 > 2)>::*)(int)");

        // Act / Assert
        Assert.Equal("void (Box<(1 > 2)>::*mp)(int)", CppEmitter.BuildDeclarator("void (Box<(1 > 2)>::*)(int)", "mp"));
        Assert.Equal("Box<(3 > 2)> (*make)(int)", CppEmitter.BuildDeclarator("Box<(3 > 2)> (*)(int)", "make"));
        Assert.Equal("Box<(1 > 2)> box", CppEmitter.BuildDeclarator("Box<(1 > 2)>", "box"));
        Assert.Equal("void (Box<(1 > 2)>::*probe::mp())(int)", CppEmitter.BuildFunctionDeclaration(memberPointerFunction, "probe::mp"));
    }

    /// <summary>
    ///     Validates that a character or string literal holding a parenthesis, angle bracket, bracket, or comma inside
    ///     template arguments is not taken for a declarator group or array bounds, so the name goes into the group or
    ///     before the bounds that follow the template arguments, and after a type with none.
    /// </summary>
    /// <remarks>Regression test: the name was written after the whole type, or inside the literal.</remarks>
    [Fact]
    public void CppEmitter_BuildDeclarator_LiteralTemplateArguments_NameInsideDeclaratorGroup()
    {
        // Act / Assert: declarator groups after template arguments holding literals
        Assert.Equal("Box<'('> (*cb)(int)", CppEmitter.BuildDeclarator("Box<'('> (*)(int)", "cb"));
        Assert.Equal("Box<')'> (*cb)(int)", CppEmitter.BuildDeclarator("Box<')'> (*)(int)", "cb"));
        Assert.Equal("Box<')'> (&row)[3]", CppEmitter.BuildDeclarator("Box<')'> (&)[3]", "row"));
        Assert.Equal("Box<'<'> (*cb)(int)", CppEmitter.BuildDeclarator("Box<'<'> (*)(int)", "cb"));
        Assert.Equal("Box<'>'> (*cb)(int)", CppEmitter.BuildDeclarator("Box<'>'> (*)(int)", "cb"));
        Assert.Equal("Box<','> (*cb)(int)", CppEmitter.BuildDeclarator("Box<','> (*)(int)", "cb"));
        Assert.Equal("Str<\"a)b\"> (*cb)(int)", CppEmitter.BuildDeclarator("Str<\"a)b\"> (*)(int)", "cb"));
        Assert.Equal("Str<\",\"> (*cb)(int)", CppEmitter.BuildDeclarator("Str<\",\"> (*)(int)", "cb"));
        Assert.Equal("void (Box<'('>::*mp)(int)", CppEmitter.BuildDeclarator("void (Box<'('>::*)(int)", "mp"));

        // Act / Assert: array bounds after template arguments holding literals, and types with no declarator
        Assert.Equal("Box<')'> arr[2]", CppEmitter.BuildDeclarator("Box<')'>[2]", "arr"));
        Assert.Equal("Box<'['> arr[4]", CppEmitter.BuildDeclarator("Box<'['>[4]", "arr"));
        Assert.Equal("Box<'('> box", CppEmitter.BuildDeclarator("Box<'('>", "box"));
        Assert.Equal("decltype(')') c", CppEmitter.BuildDeclarator("decltype(')')", "c"));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> puts the name and parameters of a function
    ///     returning a function pointer to a class template specialization whose argument is a character or string
    ///     literal holding a parenthesis inside the return declarator, writes parameters of such types with their
    ///     names inside the groups and their defaults as given, and puts the ellipsis of such a pack inside the group.
    /// </summary>
    /// <remarks>Regression test: the name was written after the whole return type.</remarks>
    [Fact]
    public void CppEmitter_BuildMethodSignature_LiteralTemplateArgumentReturn_NameInsideReturnDeclarator()
    {
        // Arrange: return and parameter types as clang spells them
        var id = new CppParameter("id", "int");
        var take = MakeFunction(
            "take",
            "void",
            new CppParameter("cb", "Box<')'> (*)(int)"),
            new CppParameter("box", "Box<'('>", "Box<'('>{}"),
            new CppParameter("text", "const char *", "\"a)b\""),
            new CppParameter("comma", "const char *", "\",\""),
            new CppParameter("close", "char", "')'"));

        // Act / Assert
        Assert.Equal("Box<'('> (*get(int id))(double)", CppEmitter.BuildMethodSignature(MakeFunction("get", "Box<'('> (*)(double)", id)));
        Assert.Equal("Str<\"a)b\"> (*get(int id))(double)", CppEmitter.BuildMethodSignature(MakeFunction("get", "Str<\"a)b\"> (*)(double)", id)));
        Assert.Equal(
            "Box<')'> (*probe::get(int id) const noexcept)(int)",
            CppEmitter.BuildFunctionDeclaration(MakeFunction("get", "Box<')'> (*)(int)", id) with { Qualifiers = "const noexcept" }, "probe::get"));
        Assert.Equal(
            "void take(Box<')'> (*cb)(int), Box<'('> box = Box<'('>{}, const char *text = \"a)b\", const char *comma = \",\", char close = ')')",
            CppEmitter.BuildMethodSignature(take));
        Assert.Equal("Box<'('> (*...cbs)(int)", CppEmitter.BuildParameterDeclarator(new CppParameter("cbs", "Box<'('> (*)(int)...")));
    }

    /// <summary>
    ///     Validates that comparisons and shifts inside template arguments, parenthesized or not, inside array bounds,
    ///     or nested, neither hide nor fake a declarator group or array bounds, so the name goes before the bounds
    ///     that follow the template arguments, or inside the group that follows them, and that the parentheses of a
    ///     type specifier such as <c>_Atomic(...)</c> are not taken for a group of the declarator.
    /// </summary>
    /// <remarks>
    ///     Regression test: one depth counter for angle brackets and parentheses put the name after the whole array
    ///     type (<c>Box&lt;(1 &gt; 2)&gt;[2] values</c>), and an unparenthesized <c>&lt;</c> or a bracket hid the group.
    ///     The <c>_Atomic</c> row is an intentional change: the name was written inside the specifier's operand.
    /// </remarks>
    /// <param name="typeName">The type spelling as clang prints it.</param>
    /// <param name="name">The declared name.</param>
    /// <param name="expected">The declarator.</param>
    [Theory]
    [InlineData("Box<(1 > 2)>[2]", "values", "Box<(1 > 2)> values[2]")]
    [InlineData("Box<(1 < 2)>[2]", "values", "Box<(1 < 2)> values[2]")]
    [InlineData("Box<(a >> 1)>[2]", "values", "Box<(a >> 1)> values[2]")]
    [InlineData("std::array<int, (3 > 2)>[2]", "values", "std::array<int, (3 > 2)> values[2]")]
    [InlineData("Box<Inner<(1 > 2)>>[2]", "values", "Box<Inner<(1 > 2)>> values[2]")]
    [InlineData("TBox<int[N > 1 ? 1 : 2]>[2]", "values", "TBox<int[N > 1 ? 1 : 2]> values[2]")]
    [InlineData("Box<1 < 2>[2]", "values", "Box<1 < 2> values[2]")]
    [InlineData("IBox<1 << 2>[2]", "values", "IBox<1 << 2> values[2]")]
    [InlineData("decltype(a < b)[2]", "values", "decltype(a < b) values[2]")]
    [InlineData("TBox<int[N < 2 ? 1 : 2]> (*)(int)", "cb", "TBox<int[N < 2 ? 1 : 2]> (*cb)(int)")]
    [InlineData("Box<1 < 2> (*)(int)", "cb", "Box<1 < 2> (*cb)(int)")]
    [InlineData("void (TBox<int[N > 1 ? 1 : 2]>::*)(int)", "mp", "void (TBox<int[N > 1 ? 1 : 2]>::*mp)(int)")]
    [InlineData("Box<(1 > 2)> (*)(int)", "cb", "Box<(1 > 2)> (*cb)(int)")]
    [InlineData("Box<(1 < 2)> (*)(int)", "cb", "Box<(1 < 2)> (*cb)(int)")]
    [InlineData("Box<(1 > 2)> (&)[2]", "row", "Box<(1 > 2)> (&row)[2]")]
    [InlineData("_Atomic(void (*)(int))", "handler", "_Atomic(void (*)(int)) handler")]
    public void CppEmitter_BuildDeclarator_ComparisonTemplateArguments_NameAtDeclaratorPosition(string typeName, string name, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, CppEmitter.BuildDeclarator(typeName, name));
    }

    /// <summary>
    ///     Validates that a field and a variable whose array element type has a comparison inside its template
    ///     arguments are declared with the name before the array bounds.
    /// </summary>
    /// <remarks>Regression test: the name was written after the bounds (<c>Box&lt;(1 &gt; 2)&gt;[2] values;</c>).</remarks>
    [Fact]
    public void CppEmitter_BuildFieldDeclaration_ComparisonTemplateArgumentArrays_NameBeforeBounds()
    {
        // Arrange: a field and an inline variable typed as clang reports them
        var field = new CppField("values", "Box<(1 > 2)>[2]", CppAccessibility.Public, false, false, null, null, null);
        var variable = new CppVariable("values", "Box<1 < 2>[2]", [], false, true, null, null, false, null, null);

        // Act / Assert
        Assert.Equal("Box<(1 > 2)> values[2];", CppEmitter.BuildFieldDeclaration(field));
        Assert.Equal("inline Box<1 < 2> values[2];", CppEmitter.BuildVariableDeclaration(variable));
    }

    /// <summary>
    ///     Validates that the qualified name and parameters of a function returning an array reference, a function
    ///     pointer, or a member pointer whose template arguments hold a comparison go inside the return declarator.
    /// </summary>
    /// <remarks>Regression test: a comparison inside array bounds of the class qualifier hid the member-pointer group.</remarks>
    [Fact]
    public void CppEmitter_BuildFunctionDeclaration_ComparisonTemplateArgumentReturns_NameInsideReturnDeclarator()
    {
        // Arrange: return types as clang spells them
        var row = MakeFunction("f", "Box<(1 > 2)> (&)[2]");
        var handler = MakeFunction("f", "Box<(1 > 2)> (*)(int)", new CppParameter("id", "int"));
        var method = MakeFunction("f", "void (TBox<int[N > 1 ? 1 : 2]>::*)(int)");

        // Act / Assert
        Assert.Equal("Box<(1 > 2)> (&ns::f())[2]", CppEmitter.BuildFunctionDeclaration(row, "ns::f"));
        Assert.Equal("Box<(1 > 2)> (*ns::f(int id))(int)", CppEmitter.BuildFunctionDeclaration(handler, "ns::f"));
        Assert.Equal("void (TBox<int[N > 1 ? 1 : 2]>::*ns::f())(int)", CppEmitter.BuildFunctionDeclaration(method, "ns::f"));
    }

    /// <summary>
    ///     Validates that a parameter whose type has a parenthesized comparison inside its template arguments is
    ///     named inside its declarator group, and that a default value holding a less-than comparison is written as
    ///     given.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_ComparisonParametersAndDefaults_WrittenAsDeclared()
    {
        // Arrange
        var fn = MakeFunction(
            "f",
            "void",
            new CppParameter("cb", "Box<(1 > 2)> (*)(int)"),
            new CppParameter("x", "int", "(a < b)"));

        // Act / Assert
        Assert.Equal("void f(Box<(1 > 2)> (*cb)(int), int x = (a < b))", CppEmitter.BuildMethodSignature(fn));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildFieldDeclaration"/> puts the field name inside the
    ///     declarator of a function-pointer, array, member-pointer, and pointer-to-array type, keeps the
    ///     <c>const</c> of a pointer field that is not marked <c>constexpr</c>, appends a literal value, and writes the name after a
    ///     type whose template arguments hold a function pointer or an array pointer.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildFieldDeclaration_DeclaratorTypes_InsertsNameIntoDeclarator()
    {
        // Arrange: fields typed as clang reports them
        static CppField Field(string name, string type, string? value = null) =>
            new(name, type, CppAccessibility.Public, false, false, null, null, value);

        // Act / Assert
        Assert.Equal("void (*callback)(int);", CppEmitter.BuildFieldDeclaration(Field("callback", "void (*)(int)")));
        Assert.Equal("int values[4];", CppEmitter.BuildFieldDeclaration(Field("values", "int[4]")));
        Assert.Equal("void (Target::*method)(int);", CppEmitter.BuildFieldDeclaration(Field("method", "void (Target::*)(int)")));
        Assert.Equal("int Target::*member;", CppEmitter.BuildFieldDeclaration(Field("member", "int Target::*")));
        Assert.Equal("int (*table)[3];", CppEmitter.BuildFieldDeclaration(Field("table", "int (*)[3]")));
        Assert.Equal("void (*const noop)(int) = nullptr;", CppEmitter.BuildFieldDeclaration(Field("noop", "void (*const)(int)", "nullptr")));
        Assert.Equal("const int MaxCount = 42;", CppEmitter.BuildFieldDeclaration(Field("MaxCount", "const int", "42")));
        Assert.Equal("box<void (*)(int)> callbacks;", CppEmitter.BuildFieldDeclaration(Field("callbacks", "box<void (*)(int)>")));
        Assert.Equal("box<int, int (*)(char *)> cleanup;", CppEmitter.BuildFieldDeclaration(Field("cleanup", "box<int, int (*)(char *)>")));
        Assert.Equal("box<int (*)[3]> rows;", CppEmitter.BuildFieldDeclaration(Field("rows", "box<int (*)[3]>")));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> puts each parameter name inside the
    ///     declarator of a function-pointer, member-function-pointer, reference-to-array, and pointer-to-array
    ///     type, after a pointer type without a space, after a type whose template arguments hold a function
    ///     pointer, and before a default value, and writes an unnamed parameter as its type alone.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_DeclaratorParameters_NameInsideDeclarator()
    {
        // Arrange: parameters typed as clang reports them
        var fn = new CppFunction(
            "on_change",
            "void",
            [
                new CppParameter("cb", "void (*)(int)"),
                new CppParameter("handler", "void (Widget::*)(int)"),
                new CppParameter("values", "int (&)[4]"),
                new CppParameter("rows", "int (*)[3]"),
                new CppParameter("name", "const char *"),
                new CppParameter("callbacks", "box<void (*)(int)>"),
                new CppParameter(string.Empty, "void (*)(double)"),
                new CppParameter(string.Empty, "int"),
                new CppParameter("fallback", "void (*)(int)", "nullptr"),
            ],
            CppAccessibility.Public,
            false,
            false,
            false,
            false,
            false,
            false,
            null,
            null);

        // Act
        var signature = CppEmitter.BuildMethodSignature(fn);

        // Assert
        Assert.Equal(
            "void on_change(void (*cb)(int), void (Widget::*handler)(int), int (&values)[4], int (*rows)[3], " +
            "const char *name, box<void (*)(int)> callbacks, void (*)(double), int, void (*fallback)(int) = nullptr)",
            signature);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildFunctionDeclaration"/> writes a member function template's
    ///     header on its own line before the signature, and the signature alone for a non-template member.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildFunctionDeclaration_MemberTemplate_WritesHeaderLine()
    {
        // Arrange
        var plain = new CppFunction("get", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, null);
        var template = new CppFunction("as", "T", [], CppAccessibility.Public, false, false, false, false, false, false, null, null)
        {
            TemplateParams = [new CppTemplateParam("T") { Declaration = "typename T" }],
        };

        // Act / Assert
        Assert.Equal("int get()", CppEmitter.BuildFunctionDeclaration(plain));
        Assert.Equal("template <typename T>\nT as()", CppEmitter.BuildFunctionDeclaration(template));
    }

    /// <summary>Creates a public, non-static, non-virtual function with the given name, return type, and parameters.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="returnTypeName">The return type as clang spells it.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The function.</returns>
    private static CppFunction MakeFunction(string name, string returnTypeName, params CppParameter[] parameters) =>
        new(name, returnTypeName, parameters, CppAccessibility.Public, false, false, false, false, false, false, null, null);

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> puts the name and parameters of a function
    ///     returning a function pointer, member-function pointer, array reference, or pointer to a function returning
    ///     a function pointer inside the return type's declarator, and keeps a plain or template return type in front.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_DeclaratorReturnTypes_NameInsideReturnDeclarator()
    {
        // Arrange: return types as clang spells them
        var id = new CppParameter("id", "int");

        // Act / Assert
        Assert.Equal("void (*get_handler(int id))(int)", CppEmitter.BuildMethodSignature(MakeFunction("get_handler", "void (*)(int)", id)));
        Assert.Equal("void (Target::*method())(int)", CppEmitter.BuildMethodSignature(MakeFunction("method", "void (Target::*)(int)")));
        Assert.Equal("int (&row())[3]", CppEmitter.BuildMethodSignature(MakeFunction("row", "int (&)[3]")));
        Assert.Equal(
            "void (*(*factory(int kind))(double))(char)",
            CppEmitter.BuildMethodSignature(MakeFunction("factory", "void (*(*)(double))(char)", new CppParameter("kind", "int"))));
        Assert.Equal("std::function<void (int)> make()", CppEmitter.BuildMethodSignature(MakeFunction("make", "std::function<void (int)>")));
        Assert.Equal("const char * name()", CppEmitter.BuildMethodSignature(MakeFunction("name", "const char *")));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes the qualifiers after the parameter list
    ///     (inside a return declarator), <c>static</c> and <c>virtual</c> first, and <c>override</c>, <c>final</c>,
    ///     <c>= 0</c>, and <c>= delete</c> after the whole declarator, and a default argument as given.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_QualifiersAndSpecifiers_WrittenInGrammarPositions()
    {
        // Arrange
        var id = new CppParameter("id", "int");
        var qualified = MakeFunction("get", "void (*)(int)", id) with { Qualifiers = "const noexcept" };
        var pure = MakeFunction("pick", "void (*)(int)", id) with { IsVirtual = true, Qualifiers = "const", IsPure = true };
        var overrides = MakeFunction("pick", "void (*)(int)", id) with { Qualifiers = "const", IsOverride = true, IsFinal = true };
        var deleted = MakeFunction("del", "void (*)(int)", id) with { IsDeleted = true };
        var temporary = MakeFunction("row", "int (&)[3]") with { Qualifiers = "&&" };
        var shared = MakeFunction("shared", "void (*)(int)", new CppParameter("x", "int", "4")) with { IsStatic = true };
        var plain = MakeFunction("value", "int") with { Qualifiers = "const", IsFinal = true };

        // Act / Assert
        Assert.Equal("void (*get(int id) const noexcept)(int)", CppEmitter.BuildMethodSignature(qualified));
        Assert.Equal("virtual void (*pick(int id) const)(int) = 0", CppEmitter.BuildMethodSignature(pure));
        Assert.Equal("void (*pick(int id) const)(int) override final", CppEmitter.BuildMethodSignature(overrides));
        Assert.Equal("void (*del(int id))(int) = delete", CppEmitter.BuildMethodSignature(deleted));
        Assert.Equal("int (&row() &&)[3]", CppEmitter.BuildMethodSignature(temporary));
        Assert.Equal("static void (*shared(int x = 4))(int)", CppEmitter.BuildMethodSignature(shared));
        Assert.Equal("int value() const final", CppEmitter.BuildMethodSignature(plain));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes a trailing-return declaration in the
    ///     trailing form, with the qualifiers before the arrow, as it was declared.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_TrailingReturn_WrittenInTrailingForm()
    {
        // Arrange
        var trailing = MakeFunction("fetch", "void (*)(int)", new CppParameter("id", "int")) with
        {
            HasTrailingReturn = true,
            Qualifiers = "const",
        };
        var dependent = MakeFunction("next", "decltype(x + 1)", new CppParameter("x", "T")) with { HasTrailingReturn = true };

        // Act / Assert
        Assert.Equal("auto fetch(int id) const -> void (*)(int)", CppEmitter.BuildMethodSignature(trailing));
        Assert.Equal("auto next(T x) -> decltype(x + 1)", CppEmitter.BuildMethodSignature(dependent));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> keeps every use of <c>basic_string</c> and
    ///     <c>basic_string_view</c> as declared, and writes only the spelled-out standard string type
    ///     (<c>std::basic_string&lt;char, std::char_traits&lt;char&gt;, std::allocator&lt;char&gt;&gt;</c>, also through an
    ///     inline namespace, or unqualified) as <c>std::string</c> or <c>string</c>, keeping a <c>basic_string</c> of
    ///     another namespace.
    /// </summary>
    /// <remarks>
    ///     Regression test: every <c>basic_string</c> was replaced by <c>string</c>, giving the invalid
    ///     <c>std::string&lt;Char&gt;</c> and turning <c>basic_string_view&lt;Char&gt;</c> into a link to an unrelated
    ///     <c>string_view</c> alias; then a spelled-out <c>vendor::basic_string</c> was written as <c>vendor::string</c>.
    /// </remarks>
    [Fact]
    public void CppEmitter_BuildMethodSignature_BasicStringTypes_WrittenAsDeclared()
    {
        // Arrange
        var make = MakeFunction("make", "std::basic_string<Char>", new CppParameter("s", "const Char *")) with { HasTrailingReturn = true };
        var wide = MakeFunction("wide", "std::basic_string<wchar_t>");
        var use = MakeFunction("use", "void", new CppParameter("v", "basic_string_view<Char>"));
        var spelledOut = MakeFunction("name", "std::basic_string<char, std::char_traits<char>, std::allocator<char>>");
        var inlineNamespace = MakeFunction("text", "std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char>>");
        var unqualified = MakeFunction("raw", "basic_string<char, char_traits<char>, allocator<char>>");
        var vendor = MakeFunction("label", "vendor::basic_string<char, char_traits<char>, allocator<char>>");

        // Act / Assert
        Assert.Equal("auto make(const Char *s) -> std::basic_string<Char>", CppEmitter.BuildMethodSignature(make));
        Assert.Equal("std::basic_string<wchar_t> wide()", CppEmitter.BuildMethodSignature(wide));
        Assert.Equal("void use(basic_string_view<Char> v)", CppEmitter.BuildMethodSignature(use));
        Assert.Equal("basic_string_view<Char>", CppEmitter.BuildParameterTypeList(use));
        Assert.Equal("std::string name()", CppEmitter.BuildMethodSignature(spelledOut));
        Assert.Equal("std::string text()", CppEmitter.BuildMethodSignature(inlineNamespace));
        Assert.Equal("string raw()", CppEmitter.BuildMethodSignature(unqualified));

        // Assert: a basic_string of another namespace is another type, so it is kept
        Assert.Equal(
            "vendor::basic_string<char, char_traits<char>, allocator<char>> label()",
            CppEmitter.BuildMethodSignature(vendor));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes a conversion function and a constructor
    ///     without a return type, with their qualifiers, defaults, and C-style variadic ellipsis.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_ConversionFunction_OmitsReturnType()
    {
        // Arrange
        var conversion = MakeFunction("operator bool", "bool") with { IsConversion = true, Qualifiers = "const noexcept" };
        var constructor = new CppFunction(
            "Logger",
            "void",
            [new CppParameter("level", "int", "0")],
            CppAccessibility.Public,
            false,
            false,
            true,
            true,
            false,
            false,
            null,
            null);

        // Act / Assert
        Assert.Equal("operator bool() const noexcept", CppEmitter.BuildMethodSignature(conversion));
        Assert.Equal("Logger(int level = 0, ...)", CppEmitter.BuildMethodSignature(constructor));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes the explicit specifier as given before
    ///     the declarator of a constructor or conversion function, after <c>virtual</c>, with <c>= delete</c> still
    ///     last, and that <see cref="CppEmitter.BuildFunctionDeclaration"/> writes it after a template header line.
    /// </summary>
    /// <remarks>Regression test: the explicit specifier was never shown.</remarks>
    [Fact]
    public void CppEmitter_BuildMethodSignature_ExplicitSpecifier_WrittenBeforeDeclarator()
    {
        // Arrange
        static CppFunction Constructor(params CppParameter[] parameters) =>
            new("Widget", "void", parameters, CppAccessibility.Public, false, false, true, false, false, false, null, null);
        var fromInt = Constructor(new CppParameter("v", "int")) with { ExplicitSpecifier = "explicit" };
        var fromFloat = Constructor(new CppParameter(string.Empty, "float")) with { ExplicitSpecifier = "explicit", IsDeleted = true };
        var fromPointer = Constructor(new CppParameter("p", "T *")) with
        {
            ExplicitSpecifier = "explicit",
            TemplateParams = [new CppTemplateParam("T") { Declaration = "typename T" }],
        };
        var conditional = MakeFunction("operator long", "long") with
        {
            IsConversion = true,
            Qualifiers = "const",
            ExplicitSpecifier = "explicit(sizeof(int) == 4)",
        };
        var virtualConversion = MakeFunction("operator int", "int") with
        {
            IsConversion = true,
            IsVirtual = true,
            Qualifiers = "const",
            ExplicitSpecifier = "explicit",
        };

        // Act / Assert
        Assert.Equal("explicit Widget(int v)", CppEmitter.BuildMethodSignature(fromInt));
        Assert.Equal("explicit Widget(float) = delete", CppEmitter.BuildMethodSignature(fromFloat));
        Assert.Equal("explicit(sizeof(int) == 4) operator long() const", CppEmitter.BuildMethodSignature(conditional));
        Assert.Equal("virtual explicit operator int() const", CppEmitter.BuildMethodSignature(virtualConversion));
        Assert.Equal("template <typename T>\nexplicit Widget(T *p)", CppEmitter.BuildFunctionDeclaration(fromPointer));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildFunctionDeclaration"/> declares the given name, such as a
    ///     namespace-qualified one, inside a return declarator, after a template header, with defaults and the
    ///     C-style variadic ellipsis.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildFunctionDeclaration_DeclaredName_UsedInsideDeclarator()
    {
        // Arrange
        var handler = MakeFunction("get_handler", "void (*)(int)", new CppParameter("id", "int"));
        var log = MakeFunction("log", "void", new CppParameter("fmt", "const char *"), new CppParameter("level", "int", "0")) with
        {
            IsVariadic = true,
        };
        var make = MakeFunction("make", "T (*)(int)") with { TemplateParams = [new CppTemplateParam("T") { Declaration = "typename T" }] };

        // Act / Assert
        Assert.Equal("void (*probe::get_handler(int id))(int)", CppEmitter.BuildFunctionDeclaration(handler, "probe::get_handler"));
        Assert.Equal("void probe::log(const char *fmt, int level = 0, ...)", CppEmitter.BuildFunctionDeclaration(log, "probe::log"));
        Assert.Equal("template <typename T>\nT (*ns::make())(int)", CppEmitter.BuildFunctionDeclaration(make, "ns::make"));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildParameterDeclarator"/> puts the ellipsis of a parameter pack whose
    ///     type has a declarator group before the name inside the group, and keeps a plain pack as clang spells it.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildParameterDeclarator_PackWithDeclarator_EllipsisBeforeName()
    {
        // Act / Assert
        Assert.Equal("Ts (*...callbacks)(int)", CppEmitter.BuildParameterDeclarator(new CppParameter("callbacks", "Ts (*)(int)...")));
        Assert.Equal("Ts (&...rows)[3]", CppEmitter.BuildParameterDeclarator(new CppParameter("rows", "Ts (&)[3]...")));
        Assert.Equal("Ts (*...)(int)", CppEmitter.BuildParameterDeclarator(new CppParameter(string.Empty, "Ts (*)(int)...")));
        Assert.Equal("Args &&... args", CppEmitter.BuildParameterDeclarator(new CppParameter("args", "Args &&...")));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildParameterTypeList"/> lists the simplified parameter types and
    ///     ends the list of a C-style variadic function with <c>...</c>.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildParameterTypeList_Variadic_EndsWithEllipsis()
    {
        // Arrange
        var log = MakeFunction("log", "void", new CppParameter("fmt", "const char *"), new CppParameter("level", "int")) with
        {
            IsVariadic = true,
        };
        var onlyVariadic = MakeFunction("any", "void") with { IsVariadic = true };
        var plain = MakeFunction("set", "void", new CppParameter("name", "const std::string &"), new CppParameter("cb", "void (*)(int)"));

        // Act / Assert
        Assert.Equal("const char *, int, ...", CppEmitter.BuildParameterTypeList(log));
        Assert.Equal("...", CppEmitter.BuildParameterTypeList(onlyVariadic));
        Assert.Equal("const std::string &, void (*)(int)", CppEmitter.BuildParameterTypeList(plain));
        Assert.Equal(string.Empty, CppEmitter.BuildParameterTypeList(MakeFunction("none", "void")));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes <c>this</c> before an explicit object
    ///     parameter (deducing <c>this</c>), and that <see cref="CppEmitter.BuildParameterTypeList"/> keeps it, so the
    ///     parameter is not read as an argument.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_ExplicitObjectParameter_WritesThis()
    {
        // Arrange
        var get = MakeFunction("get", "auto &&", new CppParameter("self", "Self &&") { IsExplicitObject = true }) with
        {
            TemplateParams = [new CppTemplateParam("Self") { Declaration = "typename Self" }],
        };
        var val = MakeFunction("val", "int", new CppParameter("d", "D") { IsExplicitObject = true }, new CppParameter("x", "int"));

        // Act / Assert
        Assert.Equal("template <typename Self>\nauto && get(this Self &&self)", CppEmitter.BuildFunctionDeclaration(get));
        Assert.Equal("int val(this D d, int x)", CppEmitter.BuildMethodSignature(val));
        Assert.Equal("this Self &&", CppEmitter.BuildParameterTypeList(get));
        Assert.Equal("this D, int", CppEmitter.BuildParameterTypeList(val));
    }

    /// <summary>
    ///     Validates that a requires-clause after the template header is written on the header line of a function,
    ///     class, alias, and variable template, and that a trailing requires-clause follows the whole declarator,
    ///     after a trailing return type and before <c>= delete</c>.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildFunctionDeclaration_RequiresClauses_WritesLeadingAndTrailing()
    {
        // Arrange
        IReadOnlyList<CppTemplateParam> typeT = [new CppTemplateParam("T") { Declaration = "typename T" }];
        var copy = MakeFunction("copy", "T", new CppParameter("v", "const T &")) with { TemplateParams = typeT, RequiresClause = "std::copyable<T>" };
        var sink = MakeFunction("sink", "void", new CppParameter(string.Empty, "T")) with { TemplateParams = typeT, TrailingRequiresClause = "(sizeof(T) > 1)" };
        var next = MakeFunction("next", "T", new CppParameter("x", "T")) with
        {
            TemplateParams = typeT,
            HasTrailingReturn = true,
            TrailingRequiresClause = "Small<T>",
            IsDeleted = true,
        };
        var box = new CppClass("Box", [], typeT, [], [], [], [], false, false, null, null) { ClassKey = "struct", RequiresClause = "Sized<T>" };
        var alias = new CppTypeAlias("BoxOf", "Box<T>", false, null, null) { TemplateParams = typeT, RequiresClause = "Sized<T>" };
        var variable = new CppVariable("is_boxable", "const bool", typeT, true, false, null, "true", false, null, null) { RequiresClause = "Sized<T>" };

        // Act / Assert
        Assert.Equal("template <typename T> requires std::copyable<T>\nT copy(const T &v)", CppEmitter.BuildFunctionDeclaration(copy));
        Assert.Equal("template <typename T>\nvoid sink(T) requires (sizeof(T) > 1)", CppEmitter.BuildFunctionDeclaration(sink));
        Assert.Equal("template <typename T>\nauto next(T x) -> T requires Small<T> = delete", CppEmitter.BuildFunctionDeclaration(next));
        Assert.Equal("// ns::Box<T>\ntemplate <typename T> requires Sized<T>\nstruct Box", CppEmitter.BuildClassSignature(box, "ns::Box<T>", null));
        Assert.Equal("template <typename T> requires Sized<T>\nusing BoxOf = Box<T>", CppEmitter.BuildTypeAliasDeclaration(alias));
        Assert.Equal("template <typename T> requires Sized<T>\nconstexpr bool is_boxable = true;", CppEmitter.BuildVariableDeclaration(variable));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildFunctionDeclaration"/> writes an explicit specialization of a
    ///     function template with <c>template &lt;&gt;</c> and its template arguments after the name, also with a
    ///     declared name, and with no arguments when they are deduced.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildFunctionDeclaration_ExplicitSpecialization_WritesTemplateEmptyHeaderAndArguments()
    {
        // Arrange
        var maxOf = MakeFunction("max_of", "const int &", new CppParameter("a", "const int &"), new CppParameter("b", "const int &")) with
        {
            IsSpecialization = true,
            TemplateArguments = "<int>",
            IsConstexpr = true,
            Qualifiers = "noexcept",
        };
        var deduced = MakeFunction("print", "void", new CppParameter("v", "int")) with { IsSpecialization = true };

        // Act / Assert
        Assert.Equal(
            "template <>\nconstexpr const int & max_of<int>(const int &a, const int &b) noexcept",
            CppEmitter.BuildFunctionDeclaration(maxOf));
        Assert.Equal(
            "template <>\nconstexpr const int & ns::max_of<int>(const int &a, const int &b) noexcept",
            CppEmitter.BuildFunctionDeclaration(maxOf, "ns::max_of"));
        Assert.Equal("template <>\nvoid print(int v)", CppEmitter.BuildFunctionDeclaration(deduced));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes <c>= default</c> after the whole
    ///     declarator of an explicitly defaulted function, as it writes <c>= delete</c>.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_Defaulted_AppendsEqualsDefault()
    {
        // Arrange
        static CppFunction Constructor(params CppParameter[] parameters) =>
            new("Widget", "void", parameters, CppAccessibility.Public, false, false, true, false, false, false, null, null);
        var defaultConstructor = Constructor() with { IsDefaulted = true };
        var move = Constructor(new CppParameter(string.Empty, "Widget &&")) with { IsDefaulted = true, Qualifiers = "noexcept" };
        var compare = MakeFunction("operator<=>", "auto", new CppParameter(string.Empty, "const Widget &")) with { Qualifiers = "const", IsDefaulted = true };

        // Act / Assert
        Assert.Equal("Widget() = default", CppEmitter.BuildMethodSignature(defaultConstructor));
        Assert.Equal("Widget(Widget &&) noexcept = default", CppEmitter.BuildMethodSignature(move));
        Assert.Equal("auto operator<=>(const Widget &) const = default", CppEmitter.BuildMethodSignature(compare));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes the function specifiers in one order:
    ///     <c>static</c> or <c>virtual</c>, the explicit specifier, <c>inline</c>, then <c>constexpr</c> or
    ///     <c>consteval</c>, also on a constructor.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_Specifiers_WritesCanonicalOrder()
    {
        // Arrange
        var twice = MakeFunction("twice", "int", new CppParameter("v", "int")) with { IsStatic = true, IsConstexpr = true };
        var answer = MakeFunction("answer", "int") with { IsStatic = true, IsConsteval = true, IsConstexpr = true };
        var count = MakeFunction("count", "int") with { IsInline = true, IsConstexpr = true, Qualifiers = "const" };
        var constructor = new CppFunction("Widget", "void", [new CppParameter("v", "int")], CppAccessibility.Public, false, false, true, false, false, false, null, null)
        {
            ExplicitSpecifier = "explicit",
            IsConstexpr = true,
        };

        // Act / Assert
        Assert.Equal("static constexpr int twice(int v)", CppEmitter.BuildMethodSignature(twice));
        Assert.Equal("static consteval int answer()", CppEmitter.BuildMethodSignature(answer));
        Assert.Equal("inline constexpr int count() const", CppEmitter.BuildMethodSignature(count));
        Assert.Equal("explicit constexpr Widget(int v)", CppEmitter.BuildMethodSignature(constructor));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes each attribute in its own brackets
    ///     before the specifiers.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_Attributes_PrefixesAttributes()
    {
        // Arrange
        var value = MakeFunction("value", "int") with { Attributes = ["nodiscard", "deprecated(\"use g\")"], IsStatic = true, Qualifiers = "noexcept" };

        // Act / Assert
        Assert.Equal("[[nodiscard]] [[deprecated(\"use g\")]] static int value() noexcept", CppEmitter.BuildMethodSignature(value));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildFieldDeclaration"/> writes the attributes, then the specifiers in
    ///     one order, drops the <c>const</c> a <c>constexpr</c> member implies, and writes a bit-field's width before
    ///     any value.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildFieldDeclaration_SpecifiersAndBitWidth_WritesAsDeclared()
    {
        // Arrange
        static CppField Field(string name, string type, bool isStatic = false, string? value = null) =>
            new(name, type, CppAccessibility.Public, isStatic, false, null, null, value);

        // Act / Assert
        Assert.Equal("static constexpr int max_value = 100;", CppEmitter.BuildFieldDeclaration(Field("max_value", "const int", true, "100") with { IsConstexpr = true }));
        Assert.Equal("static inline int label;", CppEmitter.BuildFieldDeclaration(Field("label", "int", true) with { IsInline = true }));
        Assert.Equal("mutable int cache;", CppEmitter.BuildFieldDeclaration(Field("cache", "int") with { IsMutable = true }));
        Assert.Equal("unsigned int flags : 2 + 1;", CppEmitter.BuildFieldDeclaration(Field("flags", "unsigned int") with { BitWidth = "2 + 1" }));
        Assert.Equal(
            "[[maybe_unused]] static thread_local inline constinit int count = 7;",
            CppEmitter.BuildFieldDeclaration(Field("count", "int", true, "7") with
            {
                Attributes = ["maybe_unused"],
                IsThreadLocal = true,
                IsInline = true,
                IsConstinit = true,
            }));
        Assert.Equal("static constexpr auto value = V;", CppEmitter.BuildFieldDeclaration(Field("value", "auto", true, "V") with { IsConstexpr = true }));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> writes the attributes, then
    ///     <c>thread_local</c> and <c>constinit</c> in their places among the specifiers.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_ConstinitAndAttributes_Writes()
    {
        // Arrange
        var counter = new CppVariable("counter", "int", [], false, false, null, "0", false, null, null) { IsConstinit = true };
        var perThread = new CppVariable("g", "int", [], false, true, "static", null, false, null, null)
        {
            IsThreadLocal = true,
            Attributes = ["maybe_unused"],
        };

        // Act / Assert
        Assert.Equal("constinit int counter = 0;", CppEmitter.BuildVariableDeclaration(counter));
        Assert.Equal("[[maybe_unused]] static thread_local inline int g;", CppEmitter.BuildVariableDeclaration(perThread));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildClassDeclaration"/> and <see cref="CppEmitter.BuildEnumDeclaration"/>
    ///     write the attributes between the key and the name.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_Attributes_FollowClassKey()
    {
        // Arrange
        var cls = new CppClass("Old", [], [], [], [], [], [], true, false, null, null) { ClassKey = "struct", Attributes = ["deprecated(\"use New\")"] };
        var en = new CppEnum("Mode", [], true, null, null) { ScopedKeyword = "class", Attributes = ["deprecated"] };

        // Act / Assert
        Assert.Equal("struct [[deprecated(\"use New\")]] Old", CppEmitter.BuildClassDeclaration(cls));
        Assert.Equal("enum class [[deprecated]] Mode", CppEmitter.BuildEnumDeclaration(en));
    }

    /// <summary>
    ///     Validates that the typedef form of an unnamed record or enumeration keeps its attributes after the key
    ///     (<c>typedef struct [[deprecated]] { ... } point_t;</c>).
    /// </summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_TypedefNamedWithAttributes_KeepsAttributes()
    {
        // Arrange
        var cls = new CppClass("point_t", [], [], [], [], [], [], true, false, null, null)
        {
            ClassKey = "struct",
            IsTypedefNamed = true,
            Attributes = ["deprecated"],
        };
        var en = new CppEnum("mode_t", [], true, null, null) { IsTypedefNamed = true, Attributes = ["deprecated(\"use Mode\")"] };

        // Act / Assert
        Assert.Equal("typedef struct [[deprecated]] { ... } point_t;", CppEmitter.BuildClassDeclaration(cls));
        Assert.Equal("typedef enum [[deprecated(\"use Mode\")]] { ... } mode_t;", CppEmitter.BuildEnumDeclaration(en));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildMethodSignature"/> writes a placeholder return type
    ///     (<c>auto</c>, <c>decltype(auto)</c>, <c>const auto &amp;</c>) before the name, as declared.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildMethodSignature_PlaceholderReturn_WrittenBeforeName()
    {
        // Act / Assert
        Assert.Equal("auto deduced() const", CppEmitter.BuildMethodSignature(MakeFunction("deduced", "auto") with { Qualifiers = "const" }));
        Assert.Equal("decltype(auto) forward(int &x)", CppEmitter.BuildMethodSignature(MakeFunction("forward", "decltype(auto)", new CppParameter("x", "int &"))));
        Assert.Equal("const auto & first()", CppEmitter.BuildMethodSignature(MakeFunction("first", "const auto &")));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildVariableDeclaration"/> writes <c>template &lt;&gt;</c> before an
    ///     explicit variable template specialization and the own parameters before a partial one.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildVariableDeclaration_Specialization_WritesEmptyTemplateHeader()
    {
        // Arrange
        var explicitSpecialization = new CppVariable("size_v<int>", "const int", [], true, false, null, "4", false, null, null) { IsSpecialization = true };
        var partial = new CppVariable("size_v<T*>", "const int", [new CppTemplateParam("T")], true, false, null, "8", false, null, null) { IsSpecialization = true };

        // Act / Assert
        Assert.Equal("template <>\nconstexpr int size_v<int> = 4;", CppEmitter.BuildVariableDeclaration(explicitSpecialization));
        Assert.Equal("template <typename T>\nconstexpr int size_v<T*> = 8;", CppEmitter.BuildVariableDeclaration(partial));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.OrderVariables"/> places each variable template specialization
    ///     right after its primary template, ahead of a variable whose raw name sorts between them.
    /// </summary>
    [Fact]
    public void CppEmitter_OrderVariables_Specializations_FollowTheirPrimary()
    {
        // Arrange
        static CppVariable Variable(string name, bool isSpecialization = false) =>
            new(name, "int", [], false, false, null, null, false, null, null) { IsSpecialization = isSpecialization };
        CppVariable[] variables = [Variable("size_v<int>", true), Variable("size_v2"), Variable("size_v<T*>", true), Variable("size_v"), Variable("alpha")];

        // Act
        var ordered = CppEmitter.OrderVariables(variables).Select(v => v.Name);

        // Assert
        Assert.Equal(["alpha", "size_v", "size_v<T*>", "size_v<int>", "size_v2"], ordered);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.OrderClasses"/> places each specialization right after its
    ///     primary template, ahead of a class whose raw name sorts between them.
    /// </summary>
    [Fact]
    public void CppEmitter_OrderClasses_Specializations_FollowTheirPrimary()
    {
        // Arrange
        var classes = new[]
        {
            new CppClass("traits<int>", [], [], [], [], [], [], false, false, null, null) { IsSpecialization = true },
            new CppClass("traits2", [], [], [], [], [], [], false, false, null, null),
            new CppClass("traits<T *>", [], [], [], [], [], [], false, false, null, null) { IsSpecialization = true },
            new CppClass("traits", [], [], [], [], [], [], false, false, null, null),
            new CppClass("alpha", [], [], [], [], [], [], false, false, null, null),
        };

        // Act
        var ordered = CppEmitter.OrderClasses(classes).Select(c => c.Name);

        // Assert
        Assert.Equal(["alpha", "traits", "traits<T *>", "traits<int>", "traits2"], ordered);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildTemplateHeader"/> shows parameters as declared, falls
    ///     back to <c>typename</c> and the name without a declaration, and that the display suffix marks packs.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildTemplateHeader_DeclaredParameters_ShownAsWritten()
    {
        // Arrange
        CppTemplateParam[] parameters =
        [
            new("T") { Declaration = "class T" },
            new("N") { Declaration = "std::size_t N = 4" },
            new("U"),
            new(string.Empty) { Declaration = "typename" },
            new("Ts") { Declaration = "typename... Ts", IsPack = true },
        ];
        var cls = new CppClass("Buffer", [], parameters, [], [], [], [], false, false, null, null);

        // Act / Assert
        Assert.Equal(
            "template <class T, std::size_t N = 4, typename U, typename, typename... Ts>",
            CppEmitter.BuildTemplateHeader(parameters, isSpecialization: false));
        Assert.Equal("<T, N, U, Ts...>", CppEmitter.BuildTemplateParamDisplay(cls));
    }

    /// <summary>
    ///     Validates that the Template Parameters section lists named parameters with their
    ///     <c>@tparam</c> text or the placeholder, and writes nothing when no parameter is named.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteTemplateParametersSection_NamedParameters_WritesTable()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var empty = new InMemoryMarkdownWriter();
        var doc = new CppDocComment("A buffer.", null, [], null) { TemplateParams = [new CppParamDoc("T", "The element type.")] };

        // Act
        CppEmitter.WriteTemplateParametersSection(writer, 2, [new CppTemplateParam("T"), new CppTemplateParam(string.Empty), new CppTemplateParam("N")], doc);
        CppEmitter.WriteTemplateParametersSection(empty, 2, [new CppTemplateParam(string.Empty)], doc);

        // Assert
        Assert.Equal("Template Parameters", Assert.Single(writer.Operations.OfType<HeadingOperation>()).Text);
        var table = Assert.Single(writer.Operations.OfType<TableOperation>());
        Assert.Equal(["T", "N"], table.Rows.Select(r => r[0]));
        Assert.Equal("The element type.", table.Rows[0][1]);
        Assert.Equal("*No description provided.*", table.Rows[1][1]);
        Assert.Empty(empty.Operations);
    }

    /// <summary>
    ///     Validates that a class template specialization shows <c>template &lt;&gt;</c> (explicit) or its
    ///     own parameters (partial) and no extra template parameter suffix, because its name holds its arguments.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildTemplateDeclaration_Specialization_WritesSpecializationHeader()
    {
        // Arrange
        var explicitSpecialization = new CppClass("traits<int>", [], [], [], [], [], [], false, false, null, null) { IsSpecialization = true };
        var partial = new CppClass("traits<T *>", [], [new CppTemplateParam("T")], [], [], [], [], false, false, null, null) { IsSpecialization = true };

        // Act / Assert
        Assert.Equal("template <>", CppEmitter.BuildTemplateDeclaration(explicitSpecialization));
        Assert.Equal("template <typename T>", CppEmitter.BuildTemplateDeclaration(partial));
        Assert.Equal(string.Empty, CppEmitter.BuildTemplateParamDisplay(partial));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildTypeAliasDeclaration"/> writes a plain alias in
    ///     <c>using</c> form and puts the template header of an alias template on its own line first.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildTypeAliasDeclaration_PlainAndTemplate_WritesUsingForm()
    {
        // Arrange
        var plain = new CppTypeAlias("callback_t", "void (*)(int)", false, null, null);
        var template = new CppTypeAlias("vec_t", "std::vector<T>", false, null, null) { TemplateParams = [new CppTemplateParam("T")] };

        // Act / Assert
        Assert.Equal("using callback_t = void (*)(int)", CppEmitter.BuildTypeAliasDeclaration(plain));
        Assert.Equal("template <typename T>\nusing vec_t = std::vector<T>", CppEmitter.BuildTypeAliasDeclaration(template));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildTemplateHeader"/> writes a header for template
    ///     parameters, <c>template &lt;&gt;</c> for an explicit specialization, and nothing otherwise.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildTemplateHeader_ParametersAndSpecialization_WritesHeader()
    {
        // Act / Assert
        Assert.Equal(
            "template <typename T, typename U>",
            CppEmitter.BuildTemplateHeader([new CppTemplateParam("T"), new CppTemplateParam("U")], isSpecialization: false));
        Assert.Equal("template <>", CppEmitter.BuildTemplateHeader([], isSpecialization: true));
        Assert.Equal(string.Empty, CppEmitter.BuildTemplateHeader([], isSpecialization: false));
    }

    /// <summary>Validates that <see cref="CppEmitter.BuildClassDeclaration"/> appends "final" for a final class.</summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_FinalClass_AppendsFinalKeyword()
    {
        // Arrange
        var cls = new CppClass("FinalWidget", [], [], [], [], [], [], false, true, null, null);

        // Act
        var result = CppEmitter.BuildClassDeclaration(cls);

        // Assert: the exact declaration string for a final class with no bases
        Assert.Equal("class FinalWidget final", result);
    }

    /// <summary>Validates that <see cref="CppEmitter.BuildClassDeclaration"/> appends both final and inheritance list correctly.</summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_FinalClassWithBaseTypes_AppendsFinalAndInheritance()
    {
        // Arrange
        var cls = new CppClass(
            "FinalWidget",
            [new CppBaseType("Base") { Access = "public" }],
            [],
            [],
            [],
            [],
            [],
            false,
            true,
            null,
            null);

        // Act
        var result = CppEmitter.BuildClassDeclaration(cls);

        // Assert: final keyword precedes the inheritance list
        Assert.Equal("class FinalWidget final : public Base", result);
    }

    /// <summary>Validates that plain identifiers starting with "operator" are not mistaken for operator overloads.</summary>
    [Theory]
    [InlineData("operator+", true)]
    [InlineData("operator()", true)]
    [InlineData("operator bool", true)]
    [InlineData("operator\"\" _km", true)]
    [InlineData("operators", false)]
    [InlineData("operator_count", false)]
    [InlineData("operator2", false)]
    [InlineData("Get", false)]
    public void CppEmitter_IsOperatorName_DistinguishesOperatorsFromIdentifiers(string name, bool expected)
    {
        Assert.Equal(expected, CppEmitter.IsOperatorName(name));
    }

    /// <summary>Validates that overloads sharing a name are merged onto one combined page named after the member.</summary>
    [Fact]
    public void CppEmitter_WriteCombinedMemberPage_Overloads_ProducesSingleCombinedPage()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var cls = new CppClass(
            "CaseCollisionClass",
            [],
            [],
            [
                new CppFunction("Name", "int", [], CppAccessibility.Public, false, false, false, false, false, false, null, null),
                new CppFunction("Name", "int", [new CppParameter("value", "int")], CppAccessibility.Public, false, false, false, false, false, false, null, null),
            ],
            [],
            [],
            [],
            false,
            false,
            null,
            null);
        var (names, classKey) = BuildNames("fixtures", cls);

        // Act
        CppEmitter.WriteCombinedMemberPage(factory, names, classKey, "fixtures", cls, [cls.Members[0], cls.Members[1]], resolver);

        // Assert
        Assert.True(factory.HasWriter("fixtures/CaseCollisionClass", "Name"));
        var writer = factory.GetWriter("fixtures/CaseCollisionClass", "Name");
        var headings = writer.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Level == 2 && h.Text.StartsWith("Name()", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Level == 2 && h.Text.StartsWith("Name(int)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the H1 and H2 headings of a combined member page escape the Markdown-significant
    ///     characters of the member name and parameter types, so they render literally.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteCombinedMemberPage_MarkdownSignificantSignatures_EscapesHeadings()
    {
        // Arrange: two overloads of _M_get taking pointer and template types
        var factory = new InMemoryMarkdownWriterFactory();
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var cls = new CppClass(
            "Holder",
            [],
            [],
            [
                new CppFunction("_M_get", "int", [new CppParameter("p", "int *")], CppAccessibility.Public, false, false, false, false, false, false, null, null),
                new CppFunction("_M_get", "int", [new CppParameter("v", "Box<int> &")], CppAccessibility.Public, false, false, false, false, false, false, null, null),
            ],
            [],
            [],
            [],
            false,
            false,
            null,
            null);
        var (names, classKey) = BuildNames("fixtures", cls);

        // Act
        CppEmitter.WriteCombinedMemberPage(factory, names, classKey, "fixtures", cls, [cls.Members[0], cls.Members[1]], resolver);

        // Assert: the edge underscore, the asterisk, and the angle brackets are escaped
        var headings = Assert.Single(factory.Writers).Value.Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(new HeadingOperation(1, @"\_M_get"), headings);
        Assert.Contains(new HeadingOperation(2, @"\_M_get(int \*) (Method)"), headings);
        Assert.Contains(new HeadingOperation(2, @"\_M_get(Box\<int\> &) (Method)"), headings);
    }

    /// <summary>
    ///     Validates that the headings of a combined member page tell apart overloads that differ only in their cv-
    ///     and ref-qualifiers by showing those qualifiers after the parameter list, without the exception
    ///     specification, so each heading and the anchor made from it is distinct.
    /// </summary>
    /// <remarks>Regression test: the four overloads of <c>subset()</c> all had the heading <c>subset() (Method)</c>.</remarks>
    [Fact]
    public void CppEmitter_WriteCombinedMemberPage_QualifierOnlyOverloads_HeadingsShowQualifiers()
    {
        // Arrange: four overloads of subset that differ only in their qualifiers
        var factory = new InMemoryMarkdownWriterFactory();
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var cls = new CppClass(
            "variant",
            [],
            [],
            [
                MakeFunction("subset", "int") with { Qualifiers = "&" },
                MakeFunction("subset", "int") with { Qualifiers = "const &" },
                MakeFunction("subset", "int") with { Qualifiers = "&& noexcept" },
                MakeFunction("subset", "int") with { Qualifiers = "const && noexcept(true)" },
            ],
            [],
            [],
            [],
            false,
            false,
            null,
            null);
        var (names, classKey) = BuildNames("fixtures", cls);

        // Act
        CppEmitter.WriteCombinedMemberPage(factory, names, classKey, "fixtures", cls, [.. cls.Members], resolver);

        // Assert
        var headings = factory.GetWriter("fixtures/variant", "subset").Operations
            .OfType<HeadingOperation>()
            .Where(h => h.Level == 2)
            .Select(h => h.Text)
            .ToList();
        Assert.Equal(
            ["subset() & (Method)", "subset() const & (Method)", "subset() && (Method)", "subset() const && (Method)"],
            headings);
    }

    /// <summary>
    ///     Validates that the External Types table escapes the type and namespace cells, so a leading
    ///     underscore or template brackets render literally.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteExternalTypesSection_UnderscoredOrTemplateType_EscapesCells()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        using var writer = factory.CreateMarkdown("", "test");
        var externalTypes = new SortedSet<CppExternalTypeInfo>
        {
            new CppExternalTypeInfo("_Impl", "__detail"),
            new CppExternalTypeInfo("Holder<T>", "acme"),
        };

        // Act
        CppEmitter.WriteExternalTypesSection(writer, externalTypes);

        // Assert
        var table = Assert.Single(factory.GetWriter("", "test").Operations.OfType<TableOperation>());
        Assert.Contains(table.Rows, r => r[0] == @"\_Impl" && r[1] == @"\_\_detail");
        Assert.Contains(table.Rows, r => r[0] == @"Holder\<T\>" && r[1] == "acme");
    }

    /// <summary>Builds resolved names for a single class in the namespace <paramref name="nsKey"/>.</summary>
    /// <param name="nsKey">The namespace key.</param>
    /// <param name="cls">The class.</param>
    /// <returns>The names and the registry key of the class.</returns>
    private static (CppNames Names, string ClassKey) BuildNames(string nsKey, CppClass cls)
    {
        var decls = new CppEmitter.NamespaceDeclarations(nsKey);
        decls.Classes.Add(cls);
        var names = CppNames.Build(new Dictionary<string, CppEmitter.NamespaceDeclarations> { [nsKey] = decls });
        return (names, CppNames.ClassKey(CppNames.NamespaceKey(nsKey), cls.Name));
    }

    /// <summary>Validates that base-class names are appended to the class declaration line.</summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_WithBaseTypes_AppendsInheritanceList()
    {
        // Arrange
        var cls = new CppClass(
            "Circle",
            [new CppBaseType("Shape") { Access = "public" }, new CppBaseType("Renderable") { Access = "public" }],
            [],
            [],
            [],
            [],
            [],
            false,
            false,
            null,
            null);

        // Act
        var result = CppEmitter.BuildClassDeclaration(cls);

        // Assert
        Assert.Equal("class Circle : public Shape, public Renderable", result);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildClassDeclaration"/> writes the class key as declared and a base
    ///     written without an access specifier without one, as in <c>struct Crtp : Base&lt;Crtp&gt;</c>.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_StructWithUnwrittenAccess_OmitsAccess()
    {
        // Arrange
        var crtp = new CppClass("Crtp", [new CppBaseType("Base<Crtp>")], [], [], [], [], [], false, false, null, null) { ClassKey = "struct" };
        var value = new CppClass("Value", [], [], [], [], [], [], false, false, null, null) { ClassKey = "union" };

        // Act / Assert
        Assert.Equal("struct Crtp : Base<Crtp>", CppEmitter.BuildClassDeclaration(crtp));
        Assert.Equal("union Value", CppEmitter.BuildClassDeclaration(value));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildClassDeclaration"/> writes each base as written: its access,
    ///     <c>virtual</c>, and the ellipsis of a pack expansion.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_VirtualAndPackBases_RendersAsWritten()
    {
        // Arrange
        var mixed = new CppClass(
            "Mixed",
            [
                new CppBaseType("Point") { Access = "private" },
                new CppBaseType("Widget") { Access = "protected", IsVirtual = true },
                new CppBaseType("Bs") { IsPackExpansion = true },
            ],
            [],
            [],
            [],
            [],
            [],
            false,
            false,
            null,
            null)
        { ClassKey = "struct" };

        // Act
        var result = CppEmitter.BuildClassDeclaration(mixed);

        // Assert
        Assert.Equal("struct Mixed : private Point, protected virtual Widget, Bs...", result);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildClassDeclaration"/> writes an unnamed record named by a
    ///     <c>typedef</c> in the typedef form.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildClassDeclaration_TypedefNamedRecord_WritesTypedefForm()
    {
        // Arrange
        var point = new CppClass("point", [], [], [], [], [], [], false, false, null, null) { ClassKey = "struct", IsTypedefNamed = true };

        // Act
        var result = CppEmitter.BuildClassDeclaration(point);

        // Assert
        Assert.Equal("typedef struct { ... } point;", result);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildClassSignature"/> writes the qualified-name comment, the
    ///     <c>#include</c>, the template header, and the declaration line, in that order.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildClassSignature_Template_IncludeThenHeaderThenDeclaration()
    {
        // Arrange
        var array = new CppClass(
            "Array",
            [],
            [new CppTemplateParam("T") { Declaration = "typename T" }, new CppTemplateParam("N") { Declaration = "std::size_t N = 4" }],
            [],
            [],
            [],
            [],
            false,
            false,
            null,
            null);

        // Act
        var withInclude = CppEmitter.BuildClassSignature(array, "conf::Array<T, N>", "conf/conf.hpp");
        var withoutInclude = CppEmitter.BuildClassSignature(array, "conf::Array<T, N>", null);

        // Assert
        Assert.Equal("// conf::Array<T, N>\n#include \"conf/conf.hpp\"\ntemplate <typename T, std::size_t N = 4>\nclass Array", withInclude);
        Assert.Equal("// conf::Array<T, N>\ntemplate <typename T, std::size_t N = 4>\nclass Array", withoutInclude);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildEnumDeclaration"/> writes the scoped keyword and the fixed
    ///     underlying type of an enumeration as declared, and the typedef form for a typedef-named one.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildEnumDeclaration_ScopedWithUnderlyingType_ReturnsEnumClassLine()
    {
        // Arrange
        var mode = new CppEnum("Mode", [], false, null, null) { ScopedKeyword = "class", UnderlyingType = "unsigned char" };
        var flags = new CppEnum("Flags", [], false, null, null) { UnderlyingType = "unsigned" };
        var level = new CppEnum("Level", [], false, null, null) { ScopedKeyword = "struct" };
        var color = new CppEnum("Color", [], false, null, null);
        var typedefNamed = new CppEnum("mode_t", [], false, null, null) { IsTypedefNamed = true };

        // Act / Assert
        Assert.Equal("enum class Mode : unsigned char", CppEmitter.BuildEnumDeclaration(mode));
        Assert.Equal("enum Flags : unsigned", CppEmitter.BuildEnumDeclaration(flags));
        Assert.Equal("enum struct Level", CppEmitter.BuildEnumDeclaration(level));
        Assert.Equal("enum Color", CppEmitter.BuildEnumDeclaration(color));
        Assert.Equal("typedef enum { ... } mode_t;", CppEmitter.BuildEnumDeclaration(typedefNamed));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildEnumSignature"/> writes the qualified-name comment, the
    ///     <c>#include</c>, and the declaration line, and that <see cref="CppEmitter.BuildEnumValueRow"/> writes an
    ///     enumerator with its initializer as written, escaped.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildEnumSignature_WithInitializers_WritesDeclarationAndValues()
    {
        // Arrange
        var flags = new CppEnum(
            "Flags",
            [new CppEnumValue("F1", null) { Initializer = "1u << 0" }, new CppEnumValue("F2", null)],
            false,
            null,
            null)
        { UnderlyingType = "unsigned" };

        // Act
        var signature = CppEmitter.BuildEnumSignature(flags, "conf::Flags", "conf/conf.hpp");
        var rows = flags.Values.Select(CppEmitter.BuildEnumValueRow).ToList();

        // Assert
        Assert.Equal("// conf::Flags\n#include \"conf/conf.hpp\"\nenum Flags : unsigned", signature);
        Assert.Equal(@"F1 = 1u \<\< 0", rows[0][0]);
        Assert.Equal("F2", rows[1][0]);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.GetNamespaceDescription"/> gives the first prose paragraph
    ///     of a namespace's Markdown file, the summary of its doc comment otherwise, and the placeholder
    ///     when neither has text.
    /// </summary>
    [Fact]
    public void CppEmitter_GetNamespaceDescription_FileOrDocComment_UsesFileSummaryFirst()
    {
        // Arrange
        var withFile = new CppEmitter.NamespaceDeclarations("demo") { File = MarkdownFragment.Parse("# Demo\n\nFrom the file.") };
        var withDoc = new CppEmitter.NamespaceDeclarations("demo", new CppDocComment("From the comment.", null, [], null));
        var fileWithoutProse = new CppEmitter.NamespaceDeclarations("demo") { File = MarkdownFragment.Parse("# Only a heading") };

        // Act / Assert
        Assert.Equal("From the file.", CppEmitter.GetNamespaceDescription(withFile));
        Assert.Equal("From the comment.", CppEmitter.GetNamespaceDescription(withDoc));
        Assert.Equal(CppEmitter.NoDescriptionPlaceholder, CppEmitter.GetNamespaceDescription(fileWithoutProse));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.BuildInlineNamespaceNote"/> names the enclosing namespace of an inline
    ///     namespace (or the global namespace) and writes nothing for a namespace that is not inline.
    /// </summary>
    [Fact]
    public void CppEmitter_BuildInlineNamespaceNote_InlineNamespace_NamesEnclosingNamespace()
    {
        // Arrange
        var nested = new CppEmitter.NamespaceDeclarations("conf::v1") { IsInline = true };
        var topLevel = new CppEmitter.NamespaceDeclarations("v2") { IsInline = true };
        var plain = new CppEmitter.NamespaceDeclarations("conf::detail");

        // Act / Assert
        Assert.Equal("Inline namespace: its declarations are also members of `conf`.", CppEmitter.BuildInlineNamespaceNote(nested));
        Assert.Equal("Inline namespace: its declarations are also members of the global namespace.", CppEmitter.BuildInlineNamespaceNote(topLevel));
        Assert.Null(CppEmitter.BuildInlineNamespaceNote(plain));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.GetIncludePath"/> returns a root-relative path
    ///     when the source file resides under a configured public include root.
    /// </summary>
    [Fact]
    public void CppEmitter_GetIncludePath_MatchingRoot_ReturnsRelativePath()
    {
        // Arrange: emitter whose include root is the fixture include directory
        var (emitter, _, _) = BuildMinimalEmitter();
        var root = FixturePaths.GetFixtureIncludeDir();
        var headerFile = Path.Join(root, "mylib", "widget.h");

        // Act
        var result = emitter.GetIncludePath(headerFile);

        // Assert: path relative to the matching root, forward-slash separated
        Assert.Equal("mylib/widget.h", result);
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.GetIncludePath"/> returns the full normalized
    ///     forward-slash path when the source file does not reside under any configured root.
    /// </summary>
    [Fact]
    public void CppEmitter_GetIncludePath_NoMatchingRoot_ReturnsFileName()
    {
        // Arrange: header path completely outside any configured include root
        var (emitter, _, _) = BuildMinimalEmitter();
        var headerFile = Path.Join(Path.GetTempPath(), "standalone.h");

        // Act
        var result = emitter.GetIncludePath(headerFile);

        // Assert: when no root matches, the result contains the file name
        Assert.EndsWith("standalone.h", result, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that passing null to <see cref="CppEmitter.GetIncludePath"/> throws
    ///     <see cref="ArgumentNullException"/> before any path processing is attempted.
    /// </summary>
    [Fact]
    public void CppEmitter_GetIncludePath_NullSourceFile_ThrowsArgumentNullException()
    {
        // Arrange
        var (emitter, _, _) = BuildMinimalEmitter();

        // Act / Assert: null source file must be rejected immediately
        Assert.Throws<ArgumentNullException>(() => emitter.GetIncludePath(null!));
    }

    /// <summary>
    ///     Validates that passing a <paramref name="members"/> list with fewer than two elements to
    ///     <see cref="CppEmitter.WriteCombinedMemberPage"/> throws <see cref="ArgumentException"/>,
    ///     because a combined page by definition requires at least two members.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteCombinedMemberPage_TooFewMembers_ThrowsArgumentException()
    {
        // Arrange: a factory, resolver, class, and a list with only one member
        var factory = new InMemoryMarkdownWriterFactory();
        var resolver = new CppTypeLinkResolver(new Dictionary<string, string>(StringComparer.Ordinal));
        var cls = new CppClass("TestClass", [], [], [], [], [], [], false, false, null, null);
        var singleMember = new CppFunction(
            "GetCount", "int", [], CppAccessibility.Public,
            false, false, false, false, false, false, null, null);

        var (names, classKey) = BuildNames("ns", cls);

        // Act / Assert: one-element list must be rejected — combined page requires ≥ 2
        Assert.Throws<ArgumentException>(() =>
            CppEmitter.WriteCombinedMemberPage(
                factory, names, classKey, "ns", cls,
                [singleMember], resolver));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.WriteExternalTypesSection"/> emits an
    ///     "External Types" heading and a table when the external-types set is non-empty.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteExternalTypesSection_WithEntries_WritesExternalTypesSection()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        using var writer = factory.CreateMarkdown("", "test");
        var externalTypes = new SortedSet<CppExternalTypeInfo>
        {
            new CppExternalTypeInfo("Logger", "acme"),
        };

        // Act
        CppEmitter.WriteExternalTypesSection(writer, externalTypes);

        // Assert: an "External Types" H2 heading must appear in the written output
        var headings = factory.GetWriter("", "test").Operations.OfType<HeadingOperation>().ToList();
        Assert.Contains(headings, h => h.Text.Contains("External Types", StringComparison.Ordinal));
        Assert.Contains(headings, h => h.Level == 2 && h.Text.Contains("External Types", StringComparison.Ordinal));

        // Assert: the table must include a row for Logger in the acme namespace
        var tables = factory.GetWriter("", "test").Operations.OfType<TableOperation>().ToList();
        var allCells = tables.SelectMany(t => t.Rows).SelectMany(r => r).ToList();
        Assert.Contains(allCells, c => c.Contains("Logger", StringComparison.Ordinal));
        Assert.Contains(allCells, c => c.Contains("acme", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that <see cref="CppEmitter.WriteExternalTypesSection"/> writes no output
    ///     when the external-types set is empty.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteExternalTypesSection_EmptySet_WritesNothing()
    {
        // Arrange
        var factory = new InMemoryMarkdownWriterFactory();
        using var writer = factory.CreateMarkdown("", "empty");
        var externalTypes = new SortedSet<CppExternalTypeInfo>();

        // Act
        CppEmitter.WriteExternalTypesSection(writer, externalTypes);

        // Assert: no operations were written to the writer — empty set must produce no output
        var headings = factory.GetWriter("", "empty").Operations.OfType<HeadingOperation>().ToList();
        Assert.Empty(headings);
        var tables = factory.GetWriter("", "empty").Operations.OfType<TableOperation>().ToList();
        Assert.Empty(tables);
    }

    /// <summary>A function with one parameter and a non-void return type, documented by <see cref="FullDoc"/>.</summary>
    private static readonly CppFunction DocumentedFunction = new(
        "parse", "int", [new CppParameter("text", "const char *")], CppAccessibility.Public,
        false, false, false, false, false, false, null, null);

    /// <summary>A doc comment that fills every slot <see cref="CppEmitter.WriteDocumentation"/> writes.</summary>
    private static readonly CppDocComment FullDoc = new("Parses text.", "More detail.", [new CppParamDoc("text", "The text.")], "The value.")
    {
        Examples = [new CppCodeExample("parse(\"1\");", "cpp"), new CppCodeExample("parse(\"2\")", "py")],
        TemplateParams = [new CppParamDoc("T", "The type.")],
        Exceptions = [new CppParamDoc("std::invalid_argument", "When the text is empty.")],
        ReturnValues = [new CppParamDoc("-1", "Failure.")],
        SeeAlso = ["format", "the user guide"],
        Sections = [new CppDocSection("Warning", "Not thread-safe."), new CppDocSection("Deprecated", string.Empty)],
    };

    /// <summary>Describes a recorded write operation in one line, so tests can compare the sequence of operations.</summary>
    /// <param name="operation">The recorded operation.</param>
    /// <returns>A one-line description.</returns>
    private static string Describe(MarkdownOperation operation) => operation switch
    {
        HeadingOperation h => $"H{h.Level} {h.Text}",
        ParagraphOperation p => $"P {p.Text}",
        TableOperation t => $"T {string.Join("|", t.Headers)}: {string.Join("; ", t.Rows.Select(r => string.Join("|", r)))}",
        CodeBlockOperation c => $"C {c.Language}: {c.Code}",
        _ => operation.ToString(),
    };

    /// <summary>
    ///     Validates that the heading layout (gradual-disclosure pages) writes every doc slot in the shared order,
    ///     with each table and reference section under its own heading.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_HeadingLayout_WritesSectionsInOrder()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var layout = new CppDocLayout(2, type => $"<{type}>")
        {
            TemplateParams = [new CppTemplateParam("T")],
            Function = DocumentedFunction,
        };

        // Act
        CppEmitter.WriteDocumentation(writer, FullDoc, layout);

        // Assert
        Assert.Equal(
            [
                "P Parses text.",
                "P More detail.",
                "P > **Warning:** Not thread-safe.",
                "P > **Deprecated**",
                "C cpp: parse(\"1\");",
                "C py: parse(\"2\")",
                "H2 Template Parameters",
                "T Parameter|Description: T|The type.",
                "H2 Parameters",
                "T Parameter|Type|Description: text|<const char *>|The text.",
                "H2 Returns",
                "P The value.",
                "H2 Return Values",
                "T Value|Description: -1|Failure.",
                "H2 Exceptions",
                "T Exception|Description: <std::invalid_argument>|When the text is empty.",
                "H2 See Also",
                "P - `format`\n- the user guide",
            ],
            writer.Operations.Select(Describe));
    }

    /// <summary>
    ///     Validates that the inline layout (single-file sections and compact members) writes the same content in the
    ///     same order without headings: tables headed by their columns and one-line returns and see-also entries.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_InlineLayout_WritesLabelsWithoutHeadings()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var layout = new CppDocLayout(0, CppEmitter.RenderEscapedType)
        {
            TemplateParams = [new CppTemplateParam("T")],
            Function = DocumentedFunction,
        };

        // Act
        CppEmitter.WriteDocumentation(writer, FullDoc, layout);

        // Assert
        Assert.Empty(writer.Operations.OfType<HeadingOperation>());
        Assert.Equal(
            [
                "P Parses text.",
                "P More detail.",
                "P > **Warning:** Not thread-safe.",
                "P > **Deprecated**",
                "C cpp: parse(\"1\");",
                "C py: parse(\"2\")",
                "T Template Parameter|Description: T|The type.",
                "T Parameter|Type|Description: text|const char \\*|The text.",
                "P **Returns:** The value.",
                "T Return Value|Description: -1|Failure.",
                "T Exception|Description: std::invalid_argument|When the text is empty.",
                "P **See also:** `format`, the user guide",
            ],
            writer.Operations.Select(Describe));
    }

    /// <summary>
    ///     Validates that a function without a <c>@return</c> text shows its rendered return type as the returns
    ///     entry, while a constructor and a <c>void</c> function get none.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_ReturnsWithoutText_WritesRenderedTypeOnlyForValueReturningFunctions()
    {
        // Arrange
        var valueWriter = new InMemoryMarkdownWriter();
        var voidWriter = new InMemoryMarkdownWriter();
        var ctorWriter = new InMemoryMarkdownWriter();
        var doc = new CppDocComment("Does it.", null, [], null);
        var voidFunction = DocumentedFunction with { ReturnTypeName = "void", Parameters = [] };
        var constructor = DocumentedFunction with { Name = "Widget", ReturnTypeName = "Widget", Parameters = [], IsConstructor = true };

        // Act
        CppEmitter.WriteDocumentation(valueWriter, doc, new CppDocLayout(0, type => $"<{type}>") { Function = DocumentedFunction with { Parameters = [] } });
        CppEmitter.WriteDocumentation(voidWriter, doc, new CppDocLayout(0, type => $"<{type}>") { Function = voidFunction });
        CppEmitter.WriteDocumentation(ctorWriter, doc, new CppDocLayout(0, type => $"<{type}>") { Function = constructor });

        // Assert
        Assert.Equal(["P Does it.", "P **Returns:** <int>"], valueWriter.Operations.Select(Describe));
        Assert.Equal(["P Does it."], voidWriter.Operations.Select(Describe));
        Assert.Equal(["P Does it."], ctorWriter.Operations.Select(Describe));
    }

    /// <summary>
    ///     Validates that see-also references that are C++ names (qualified, with a parameter list, or a
    ///     comma-separated list of names) are written as code spans, and prose as written.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_SeeAlsoNames_RenderedAsCodeSpans()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var doc = new CppDocComment("S.", null, [], null)
        {
            SeeAlso = ["ns::Widget::resize(int)", "a, b", "~Widget", "Widget#size", "the *guide*", "see f()"],
        };

        // Act
        CppEmitter.WriteDocumentation(writer, doc, new CppDocLayout(0, type => type));

        // Assert
        Assert.Equal(
            "**See also:** `ns::Widget::resize(int)`, `a`, `b`, `~Widget`, `Widget#size`, the *guide*, see f()",
            writer.Operations.OfType<ParagraphOperation>().Last().Text);
    }

    /// <summary>
    ///     Validates that see-also references naming templates, operators, conversion functions, and functions with
    ///     nested parameter lists are written as code spans, with the list split only at the commas between names,
    ///     while prose that only looks like code stays as written.
    /// </summary>
    /// <remarks>
    ///     Regression test: the list was split at every comma and only plain identifiers were recognized, so
    ///     <c>std::map&lt;std::string, std::vector&lt;int&gt;&gt;</c> was cut in two and <c>operator&lt;&lt;</c> was
    ///     written as prose.
    /// </remarks>
    [Fact]
    public void CppEmitter_WriteDocumentation_SeeAlsoTemplateAndOperatorNames_RenderedAsCodeSpans()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var doc = new CppDocComment("S.", null, [], null)
        {
            SeeAlso =
            [
                "std::vector<int>",
                "std::map<std::string, std::vector<int>>, operator<<, operator()",
                "operator[], operator,, operator bool, operator const char *, operator new[], operator\"\"_km",
                "ns::Widget::operator==(const Widget&) const",
                "Box<int, char>::get(int, char) const &&, f(void (*)(int)) noexcept",
                "a < b",
                "see f()",
                "operator bool is used",
                "std::vector<int",
                "the *guide*",
            ],
        };

        // Act
        CppEmitter.WriteDocumentation(writer, doc, new CppDocLayout(2, type => type));

        // Assert
        Assert.Equal(
            "- `std::vector<int>`\n" +
            "- `std::map<std::string, std::vector<int>>`, `operator<<`, `operator()`\n" +
            "- `operator[]`, `operator,`, `operator bool`, `operator const char *`, `operator new[]`, `operator\"\"_km`\n" +
            "- `ns::Widget::operator==(const Widget&) const`\n" +
            "- `Box<int, char>::get(int, char) const &&`, `f(void (*)(int)) noexcept`\n" +
            "- a < b\n" +
            "- see f()\n" +
            "- operator bool is used\n" +
            "- std::vector<int\n" +
            "- the *guide*",
            writer.Operations.OfType<ParagraphOperation>().Last().Text);
    }

    /// <summary>
    ///     Validates that a declaration without a doc comment gets only the no-description placeholder, plus the
    ///     placeholder rows of its parameters, and that a layout without the placeholder writes nothing.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_NullDoc_WritesPlaceholderOnly()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var silent = new InMemoryMarkdownWriter();

        // Act
        CppEmitter.WriteDocumentation(writer, null, new CppDocLayout(0, type => type));
        CppEmitter.WriteDocumentation(silent, null, new CppDocLayout(2, type => type) { WritePlaceholder = false });

        // Assert
        Assert.Equal(["P *No description provided.*"], writer.Operations.Select(Describe));
        Assert.Empty(silent.Operations);
    }

    /// <summary>
    ///     Validates that exception types go through the layout's type renderer (which links them on gradual
    ///     pages), while return values are escaped and empty descriptions get the placeholder.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_ExceptionTypes_UseTypeRenderer()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var rendered = new List<string>();
        var doc = new CppDocComment("S.", null, [], null)
        {
            Exceptions = [new CppParamDoc("lib::Error", string.Empty)],
            ReturnValues = [new CppParamDoc("*ptr", "Set.")],
        };

        // Act
        CppEmitter.WriteDocumentation(writer, doc, new CppDocLayout(2, type =>
        {
            rendered.Add(type);
            return $"[{type}](Error.md)";
        }));

        // Assert
        Assert.Equal(["lib::Error"], rendered);
        var tables = writer.Operations.OfType<TableOperation>().ToList();
        Assert.Equal(["\\*ptr", "Set."], tables[0].Rows[0]);
        Assert.Equal(["[lib::Error](Error.md)", "*No description provided.*"], tables[1].Rows[0]);
    }

    /// <summary>
    ///     Validates that the parameters table gets a Direction column only when a <c>@param</c> entry has a direction,
    ///     with <c>in, out</c> for <c>in,out</c> and an empty cell for a parameter without one.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_ParameterDirections_AddsDirectionColumn()
    {
        // Arrange
        var withDirections = new InMemoryMarkdownWriter();
        var without = new InMemoryMarkdownWriter();
        var function = DocumentedFunction with { Parameters = [new CppParameter("a", "int *"), new CppParameter("b", "int")] };
        var doc = new CppDocComment("S.", null, [new CppParamDoc("a", "The a.") { Direction = "in,out" }, new CppParamDoc("b", "The b.")], "R.");

        // Act
        CppEmitter.WriteDocumentation(withDirections, doc, new CppDocLayout(0, type => type) { Function = function });
        CppEmitter.WriteDocumentation(without, doc with { Params = [new CppParamDoc("a", "The a.")] }, new CppDocLayout(0, type => type) { Function = function });

        // Assert
        Assert.Contains("T Parameter|Type|Direction|Description: a|int *|in, out|The a.; b|int||The b.", withDirections.Operations.Select(Describe));
        Assert.Contains("T Parameter|Type|Description: a|int *|The a.; b|int|*No description provided.*", without.Operations.Select(Describe));
    }

    /// <summary>
    ///     Validates that a see-also name whose doc text was escaped (<c>std::vector\&lt;int\&gt;</c>) is still written as
    ///     a code span of the name as written.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_SeeAlsoEscapedName_WritesCodeSpan()
    {
        // Arrange
        var writer = new InMemoryMarkdownWriter();
        var doc = new CppDocComment("S.", null, [], null) { SeeAlso = ["std::vector\\<int\\>", "a \\< b"] };

        // Act
        CppEmitter.WriteDocumentation(writer, doc, new CppDocLayout(0, type => type));

        // Assert
        Assert.Contains("P **See also:** `std::vector<int>`, a \\< b", writer.Operations.Select(Describe));
    }

    /// <summary>
    ///     Validates that a declaration with a <c>deprecated</c> attribute gets a deprecation note with its escaped
    ///     message, or without one, and none when its comment already has a <c>@deprecated</c> section.
    /// </summary>
    [Fact]
    public void CppEmitter_WriteDocumentation_Deprecated_WritesDeprecationNote()
    {
        // Arrange
        var withMessage = new InMemoryMarkdownWriter();
        var withoutMessage = new InMemoryMarkdownWriter();
        var withSection = new InMemoryMarkdownWriter();
        var doc = new CppDocComment("S.", null, [], null);
        var sectionDoc = doc with { Sections = [new CppDocSection("Deprecated", "Use g.")] };

        // Act
        CppEmitter.WriteDocumentation(withMessage, doc, new CppDocLayout(0, type => type) { Deprecation = "use <g>" });
        CppEmitter.WriteDocumentation(withoutMessage, doc, new CppDocLayout(0, type => type) { Deprecation = string.Empty });
        CppEmitter.WriteDocumentation(withSection, sectionDoc, new CppDocLayout(0, type => type) { Deprecation = "use g" });

        // Assert
        Assert.Equal(["P S.", "P > **Deprecated:** use \\<g\\>"], withMessage.Operations.Select(Describe));
        Assert.Equal(["P S.", "P > **Deprecated**"], withoutMessage.Operations.Select(Describe));
        Assert.Equal(["P S.", "P > **Deprecated:** Use g."], withSection.Operations.Select(Describe));
    }
}
