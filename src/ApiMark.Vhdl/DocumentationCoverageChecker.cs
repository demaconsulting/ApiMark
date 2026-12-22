using ApiMark.Core;
using ApiMark.Vhdl.VhdlAst;

namespace ApiMark.Vhdl;

/// <summary>
///     Scans the file models parsed by <see cref="VhdlGenerator"/> for entities, ports,
///     generics, packages, and package-level exported declarations that lack a documentation
///     summary.
/// </summary>
/// <remarks>
///     <para>
///         <b>Public-interface-only scope (v1 simplification).</b> VHDL has no accessibility
///         concept analogous to C#/C++ visibility modifiers, so this checker has no visibility
///         tier parameter at all — it always checks the same set of declarations regardless of
///         the caller-supplied <c>--enforce-docs</c> value (<c>Public</c>,
///         <c>PublicAndProtected</c>, and <c>All</c> are all accepted by
///         <see cref="VhdlGenerator.CheckDocumentationCoverage"/> purely for CLI vocabulary
///         consistency with the .NET and C++ subcommands, then discarded).
///     </para>
///     <para>
///         <b>Architecture internals are never checked.</b> The documented internals of an
///         architecture (the types, subtypes, constants and signals of its declarative part and the
///         labeled processes of its statement part) are parsed into <see cref="VhdlArchitectureDecl"/>
///         and listed by the emitters, but they are an implementation detail, so this checker
///         deliberately does not check them at any tier: <c>--enforce-docs</c> requires only the
///         architecture's own summary (an architecture is a named, referenceable declaration
///         analogous to a class). Undocumented internals are simply left out of the output.
///     </para>
///     <para>
///         The v1 bar for "documented" mirrors .NET/C++: a declaration is considered documented
///         when its <see cref="VhdlDocComment.Summary"/> is a non-null, non-whitespace string.
///     </para>
/// </remarks>
internal static class DocumentationCoverageChecker
{
    /// <summary>
    ///     Scans <paramref name="fileModels"/> for entities (and their generics/ports),
    ///     architectures, and packages (and their generics, types with their record fields and the generics and
    ///     methods of protected types, constants, components with their generics/ports, and subprograms) that lack
    ///     a non-empty documentation summary.
    /// </summary>
    /// <param name="fileModels">
    ///     The file models collected by <see cref="VhdlGenerator.Parse"/>. May contain fewer
    ///     entries than the number of source files scanned, since <c>Parse</c> tolerates and
    ///     logs per-file parse failures without adding a model for the failed file.
    /// </param>
    /// <returns>
    ///     A <see cref="DocumentationCoverageResult"/> describing every undocumented declaration
    ///     found and the total number of declarations checked.
    /// </returns>
    internal static DocumentationCoverageResult Check(IReadOnlyList<VhdlFileModel> fileModels)
    {
        var undocumented = new List<UndocumentedApiItem>();
        var checkedCount = 0;

        foreach (var file in fileModels)
        {
            foreach (var entity in file.Entities)
            {
                CheckEntity(entity, undocumented, ref checkedCount);
            }

            // Architecture bodies are named, referenceable declarations in their own right, so
            // their own summary is checked. Their internals (types, constants, signals, processes)
            // are parsed but deliberately not checked at any tier: they are an implementation
            // detail. See the remarks on this class.
            foreach (var architecture in file.Architectures)
            {
                checkedCount++;
                if (string.IsNullOrWhiteSpace(architecture.Doc?.Summary))
                {
                    undocumented.Add(new UndocumentedApiItem("Architecture", $"{architecture.EntityName}({architecture.Name})"));
                }
            }

            foreach (var package in file.Packages)
            {
                CheckPackage(package, undocumented, ref checkedCount);
            }
        }

        return new DocumentationCoverageResult(undocumented, checkedCount);
    }

    /// <summary>Checks a single entity, and each of its generics and ports, for a missing summary.</summary>
    /// <param name="entity">The entity to check.</param>
    /// <param name="undocumented">The accumulator list to append violations to.</param>
    /// <param name="checkedCount">Running count of declarations checked, incremented by reference.</param>
    private static void CheckEntity(VhdlEntityDecl entity, List<UndocumentedApiItem> undocumented, ref int checkedCount)
    {
        checkedCount++;
        if (string.IsNullOrWhiteSpace(entity.Doc?.Summary))
        {
            undocumented.Add(new UndocumentedApiItem("Entity", entity.Name));
        }

        CheckGenericsAndPorts(entity.Name, entity.Generics, entity.Ports, undocumented, ref checkedCount);
    }

    /// <summary>
    ///     Checks each generic and port of an entity, component, or generic package for a missing summary.
    /// </summary>
    /// <param name="owner">The display name of the declaration that owns the generics and ports.</param>
    /// <param name="generics">The generics to check.</param>
    /// <param name="ports">The ports to check; empty for a package.</param>
    /// <param name="undocumented">The accumulator list to append violations to.</param>
    /// <param name="checkedCount">Running count of declarations checked, incremented by reference.</param>
    private static void CheckGenericsAndPorts(
        string owner,
        IReadOnlyList<VhdlGenericDoc> generics,
        IReadOnlyList<VhdlPortDoc> ports,
        List<UndocumentedApiItem> undocumented,
        ref int checkedCount)
    {
        foreach (var generic in generics)
        {
            checkedCount++;
            if (string.IsNullOrWhiteSpace(generic.Doc?.Summary))
            {
                undocumented.Add(new UndocumentedApiItem("Generic", $"{owner}.{generic.Name}"));
            }
        }

        foreach (var port in ports)
        {
            checkedCount++;
            if (string.IsNullOrWhiteSpace(port.Doc?.Summary))
            {
                undocumented.Add(new UndocumentedApiItem("Port", $"{owner}.{port.Name}"));
            }
        }
    }

    /// <summary>
    ///     Checks a single package, and each of its generics, types (with the fields of a record type and the
    ///     generics and methods of a protected type), constants, components (with their generics and ports), and
    ///     subprograms, for a missing summary.
    /// </summary>
    /// <remarks>
    ///     The signals, shared variables, aliases, and attributes of a package are listed in the output only
    ///     when they are documented, so, like architecture internals, they are not checked.
    /// </remarks>
    /// <param name="package">The package to check.</param>
    /// <param name="undocumented">The accumulator list to append violations to.</param>
    /// <param name="checkedCount">Running count of declarations checked, incremented by reference.</param>
    private static void CheckPackage(VhdlPackageDecl package, List<UndocumentedApiItem> undocumented, ref int checkedCount)
    {
        checkedCount++;
        if (string.IsNullOrWhiteSpace(package.Doc?.Summary))
        {
            undocumented.Add(new UndocumentedApiItem("Package", package.Name));
        }

        CheckGenericsAndPorts(package.Name, package.Generics, [], undocumented, ref checkedCount);

        foreach (var type in package.Types)
        {
            checkedCount++;
            if (string.IsNullOrWhiteSpace(type.Doc?.Summary))
            {
                undocumented.Add(new UndocumentedApiItem("Type", $"{package.Name}.{type.Name}"));
            }

            foreach (var field in type.Fields)
            {
                checkedCount++;
                if (string.IsNullOrWhiteSpace(field.Doc?.Summary))
                {
                    undocumented.Add(new UndocumentedApiItem("Field", $"{package.Name}.{type.Name}.{field.Name}"));
                }
            }

            // A protected type's generics and methods are part of the package interface, like record fields
            CheckGenericsAndPorts($"{package.Name}.{type.Name}", type.Generics, [], undocumented, ref checkedCount);
            CheckSubprograms("Method", $"{package.Name}.{type.Name}", type.Methods, undocumented, ref checkedCount);
        }

        foreach (var constant in package.Constants)
        {
            checkedCount++;
            if (string.IsNullOrWhiteSpace(constant.Doc?.Summary))
            {
                undocumented.Add(new UndocumentedApiItem("Constant", $"{package.Name}.{constant.Name}"));
            }
        }

        foreach (var component in package.Components)
        {
            checkedCount++;
            if (string.IsNullOrWhiteSpace(component.Doc?.Summary))
            {
                undocumented.Add(new UndocumentedApiItem("Component", $"{package.Name}.{component.Name}"));
            }

            CheckGenericsAndPorts(
                $"{package.Name}.{component.Name}",
                component.Generics,
                component.Ports,
                undocumented,
                ref checkedCount);
        }

        CheckSubprograms("Subprogram", package.Name, package.Subprograms, undocumented, ref checkedCount);
    }

    /// <summary>
    ///     Checks each subprogram of one declarative region (the subprograms of a package or the methods of a
    ///     protected type) for a missing summary, naming each violation <c>{owner}.{label}</c>.
    /// </summary>
    /// <remarks>
    ///     The label is the one the emitters show (<see cref="VhdlEmitter.BuildSubprogramLabels"/>): the plain
    ///     name, or, when the name is overloaded in the region, the name with its parameter types and the return
    ///     type of a function, such as <c>pkg.log(string, natural)</c>. Undocumented overloads are therefore
    ///     reported under distinct names that match the headings of the generated documentation.
    /// </remarks>
    /// <param name="kind">The violation kind: <c>Subprogram</c> or <c>Method</c>.</param>
    /// <param name="owner">The dotted name of the package or protected type that declares the subprograms.</param>
    /// <param name="subprograms">The subprograms of the region, in source order.</param>
    /// <param name="undocumented">The accumulator list to append violations to.</param>
    /// <param name="checkedCount">Running count of declarations checked, incremented by reference.</param>
    private static void CheckSubprograms(
        string kind,
        string owner,
        IReadOnlyList<VhdlSubprogramDecl> subprograms,
        List<UndocumentedApiItem> undocumented,
        ref int checkedCount)
    {
        var labels = VhdlEmitter.BuildSubprogramLabels(subprograms);
        for (var i = 0; i < subprograms.Count; i++)
        {
            checkedCount++;
            if (string.IsNullOrWhiteSpace(subprograms[i].Doc?.Summary))
            {
                undocumented.Add(new UndocumentedApiItem(kind, $"{owner}.{labels[i]}"));
            }
        }
    }
}
