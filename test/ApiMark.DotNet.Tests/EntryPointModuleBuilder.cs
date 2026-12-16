using System.CodeDom.Compiler;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Builds small in-memory executable modules with a chosen entry-point type, used to verify the
///     handling of tool-generated program entry points.
/// </summary>
/// <remarks>
///     A test-SDK-generated entry point only exists in an executable test assembly, which the fixture
///     libraries cannot reproduce; synthesizing the module with Mono.Cecil gives each test exact control
///     over the entry-point type's namespace, name, and attributes. Every module also contains one
///     ordinary public type, <c>Sample.App.Widget</c>, so generator-level tests have user content to emit.
/// </remarks>
internal static class EntryPointModuleBuilder
{
    /// <summary>The namespace of the ordinary public type added to every built module.</summary>
    public const string WidgetNamespace = "Sample.App";

    /// <summary>The name of the ordinary public type added to every built module.</summary>
    public const string WidgetName = "Widget";

    /// <summary>Creates an in-memory executable module with the requested entry-point type.</summary>
    /// <param name="entryPointNamespace">Namespace of the entry-point type; empty for the global namespace.</param>
    /// <param name="entryPointName">Simple name of the entry-point type.</param>
    /// <param name="markGeneratedCode">Whether to mark the entry-point type with <see cref="GeneratedCodeAttribute"/>.</param>
    /// <param name="setEntryPoint">Whether to register the type's <c>Main</c> method as the module entry point.</param>
    /// <returns>The new module; the caller owns and must dispose it.</returns>
    public static ModuleDefinition Create(
        string entryPointNamespace,
        string entryPointName,
        bool markGeneratedCode = false,
        bool setEntryPoint = true)
    {
        var module = ModuleDefinition.CreateModule("EntryPointFixture", ModuleKind.Console);
        var objectType = module.TypeSystem.Object;

        // Entry-point type: an internal class with a static void Main(string[]) method, matching
        // the shape of the class Microsoft.NET.Test.Sdk generates for test projects
        var program = new TypeDefinition(
            entryPointNamespace,
            entryPointName,
            TypeAttributes.NotPublic | TypeAttributes.Class | TypeAttributes.BeforeFieldInit,
            objectType);
        var main = new MethodDefinition(
            "Main",
            MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig,
            module.TypeSystem.Void);
        main.Parameters.Add(new ParameterDefinition("args", ParameterAttributes.None, new ArrayType(module.TypeSystem.String)));
        main.Body.GetILProcessor().Emit(OpCodes.Ret);
        program.Methods.Add(main);
        module.Types.Add(program);

        if (markGeneratedCode)
        {
            var constructor = module.ImportReference(
                typeof(GeneratedCodeAttribute).GetConstructor([typeof(string), typeof(string)]));
            var attribute = new CustomAttribute(constructor);
            attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, "SampleGenerator"));
            attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, "1.0.0"));
            program.CustomAttributes.Add(attribute);
        }

        if (setEntryPoint)
        {
            module.EntryPoint = main;
        }

        // Ordinary user type that must always remain documented
        module.Types.Add(new TypeDefinition(
            WidgetNamespace,
            WidgetName,
            TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.BeforeFieldInit,
            objectType));

        return module;
    }
}
