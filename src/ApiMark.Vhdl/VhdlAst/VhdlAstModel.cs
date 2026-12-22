namespace ApiMark.Vhdl.VhdlAst;

/// <summary>Holds a parameter name and its documentation text from a --! doc comment.</summary>
/// <param name="Name">Parameter name as it appears in the @param tag.</param>
/// <param name="Description">Trimmed description text from the @param tag.</param>
public record VhdlParamDoc(string Name, string Description);

/// <summary>Holds structured documentation extracted from a VHDL --! doc comment block.</summary>
/// <param name="Summary">Brief description from @brief or first plain paragraph.</param>
/// <param name="Details">Extended description body text.</param>
/// <param name="Params">One entry per @param tag.</param>
/// <param name="Returns">Return description from @return tag, or null.</param>
public record VhdlDocComment(string? Summary, string? Details, IReadOnlyList<VhdlParamDoc> Params, string? Returns = null)
{
    /// <summary>Gets the test descriptions, one per @test tag, in source order; empty when there are none.</summary>
    public IReadOnlyList<string> Tests { get; init; } = [];
}

/// <summary>Represents a port in a VHDL entity or component declaration.</summary>
/// <param name="Name">Port name.</param>
/// <param name="Direction">Port direction: one of IN, OUT, INOUT, BUFFER, or LINKAGE (uppercase). Defaults to IN per VHDL-2008 when no explicit direction is written.</param>
/// <param name="TypeName">Port type as declared in source.</param>
/// <param name="Doc">Documentation extracted from inline --! comment, or null.</param>
public record VhdlPortDoc(string Name, string Direction, string TypeName, VhdlDocComment? Doc)
{
    /// <summary>Gets the default value expression text as declared in source, or null when the port has none.</summary>
    public string? DefaultValue { get; init; }
}

/// <summary>Represents a constant generic in a VHDL entity, component, or generic package declaration.</summary>
/// <param name="Name">Generic name.</param>
/// <param name="TypeName">Generic type as declared in source.</param>
/// <param name="DefaultValue">Default value expression text, or null.</param>
/// <param name="Doc">Documentation extracted from inline --! comment, or null.</param>
public record VhdlGenericDoc(string Name, string TypeName, string? DefaultValue, VhdlDocComment? Doc);

/// <summary>Represents a VHDL entity declaration with its generics and ports.</summary>
/// <param name="Name">Entity name.</param>
/// <param name="Generics">List of generic parameters.</param>
/// <param name="Ports">List of ports.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlEntityDecl(string Name, IReadOnlyList<VhdlGenericDoc> Generics, IReadOnlyList<VhdlPortDoc> Ports, VhdlDocComment? Doc);

/// <summary>Represents a VHDL architecture body declaration.</summary>
/// <param name="Name">Architecture name.</param>
/// <param name="EntityName">Name of the entity this architecture implements.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
/// <remarks>
///     The internal declarations and processes cover only the items directly in the architecture's
///     declarative and statement parts; items nested in subprograms, blocks, generates or processes are not
///     collected. Internals are collected whether or not they are documented.
/// </remarks>
public record VhdlArchitectureDecl(string Name, string EntityName, VhdlDocComment? Doc)
{
    /// <summary>Gets the type and subtype declarations of the architecture's declarative part, in source order.</summary>
    public IReadOnlyList<VhdlTypeDecl> Types { get; init; } = [];

    /// <summary>Gets the constant declarations of the architecture's declarative part, one per name, in source order.</summary>
    public IReadOnlyList<VhdlConstantDecl> Constants { get; init; } = [];

    /// <summary>Gets the signal declarations of the architecture's declarative part, one per name, in source order.</summary>
    public IReadOnlyList<VhdlSignalDecl> Signals { get; init; } = [];

    /// <summary>Gets the labeled process statements of the architecture's statement part, in source order.</summary>
    public IReadOnlyList<VhdlProcessDecl> Processes { get; init; } = [];
}

/// <summary>Represents a signal declaration in a VHDL architecture's declarative part.</summary>
/// <param name="Name">Signal name.</param>
/// <param name="TypeName">Signal subtype indication as declared in source.</param>
/// <param name="DefaultValue">Default value expression text, or null.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlSignalDecl(string Name, string TypeName, string? DefaultValue, VhdlDocComment? Doc);

/// <summary>Represents a labeled process statement in a VHDL architecture's statement part.</summary>
/// <param name="Label">Process label.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlProcessDecl(string Label, VhdlDocComment? Doc);

/// <summary>Represents an element (field) of a VHDL record type.</summary>
/// <param name="Name">Element name.</param>
/// <param name="TypeName">Element subtype indication as declared in source.</param>
/// <param name="Doc">Documentation extracted from inline --! comment, or null.</param>
public record VhdlRecordFieldDoc(string Name, string TypeName, VhdlDocComment? Doc);

/// <summary>Represents a type or subtype declaration in a VHDL package or architecture.</summary>
/// <param name="Name">Type name.</param>
/// <param name="Definition">Type definition text as declared in source, without comments.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlTypeDecl(string Name, string Definition, VhdlDocComment? Doc)
{
    /// <summary>
    ///     Gets the elements of a record type, one per name, in source order; empty for every other type and for
    ///     a subtype.
    /// </summary>
    public IReadOnlyList<VhdlRecordFieldDoc> Fields { get; init; } = [];

    /// <summary>
    ///     Gets a value indicating whether this is a protected type declaration (<c>type t is protected ... end
    ///     protected</c>); its <see cref="Definition"/> then holds the whole declaration text, and its methods are in
    ///     <see cref="Methods"/>.
    /// </summary>
    public bool IsProtected { get; init; }

    /// <summary>
    ///     Gets the constant generics of a protected type's VHDL-2019 generic clause, one per name, in source order;
    ///     empty for every other type and for a protected type without one.
    /// </summary>
    public IReadOnlyList<VhdlGenericDoc> Generics { get; init; } = [];

    /// <summary>
    ///     Gets the subprogram declarations (methods) of a protected type, in source order; empty for every other
    ///     type. Subprogram instantiations and the other items of the declaration are not collected.
    /// </summary>
    public IReadOnlyList<VhdlSubprogramDecl> Methods { get; init; } = [];
}

/// <summary>Represents a constant declaration in a VHDL package.</summary>
/// <param name="Name">Constant name.</param>
/// <param name="TypeName">Constant type as declared in source.</param>
/// <param name="Value">Default value expression text, or null.</param>
/// <param name="Doc">Documentation from inline --! comment, or null.</param>
public record VhdlConstantDecl(string Name, string TypeName, string? Value, VhdlDocComment? Doc);

/// <summary>Represents a component declaration in a VHDL package.</summary>
/// <param name="Name">Component name.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlComponentDecl(string Name, VhdlDocComment? Doc)
{
    /// <summary>Gets the constant generics of the component, one per name, in source order.</summary>
    public IReadOnlyList<VhdlGenericDoc> Generics { get; init; } = [];

    /// <summary>Gets the ports of the component, one per name, in source order.</summary>
    public IReadOnlyList<VhdlPortDoc> Ports { get; init; } = [];
}

/// <summary>Specifies the kind of a <see cref="VhdlOtherDecl"/>.</summary>
public enum VhdlOtherDeclKind
{
    /// <summary>Indicates a signal declaration.</summary>
    Signal,

    /// <summary>Indicates a shared variable declaration.</summary>
    SharedVariable,

    /// <summary>Indicates an alias declaration.</summary>
    Alias,

    /// <summary>Indicates an attribute declaration.</summary>
    Attribute,
}

/// <summary>
///     Represents a signal, shared variable, alias, or attribute declaration in a VHDL package: the package
///     items that are neither types, constants, components, nor subprograms.
/// </summary>
/// <param name="Name">Declared name; an alias of an operator keeps its quotes.</param>
/// <param name="Kind">The kind of declaration.</param>
/// <param name="TypeName">
///     Subtype indication (signal, shared variable, alias with a subtype) or type mark (attribute) as declared in
///     source, or null for an alias without a subtype.
/// </param>
/// <param name="Value">
///     Default value expression text of a signal or shared variable, or the aliased name (with its signature, if
///     any) of an alias; null when a signal or shared variable has no default value and for an attribute.
/// </param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlOtherDecl(string Name, VhdlOtherDeclKind Kind, string? TypeName, string? Value, VhdlDocComment? Doc);

/// <summary>Represents the instantiation of a generic package (<c>package p is new lib.q generic map (...)</c>).</summary>
/// <param name="PackageName">Name of the generic package as written, such as <c>work.gen_pkg</c>.</param>
/// <param name="GenericMap">The generic map aspect text as declared in source, without comments, or null when there is none.</param>
public record VhdlPackageInstantiation(string PackageName, string? GenericMap);

/// <summary>Specifies whether a subprogram declaration is a function or procedure.</summary>
public enum VhdlSubprogramKind
{
    /// <summary>Indicates a function subprogram.</summary>
    Function,

    /// <summary>Indicates a procedure subprogram.</summary>
    Procedure,
}

/// <summary>Represents a parameter in a VHDL subprogram declaration.</summary>
/// <param name="Name">Parameter name.</param>
/// <param name="Mode">Parameter mode token(s): one of the direction keywords (IN, OUT, INOUT, BUFFER), one of the object-class keywords (SIGNAL, VARIABLE, CONSTANT, FILE), a combination of both (e.g., SIGNAL IN), or an empty string when no explicit mode is specified.</param>
/// <param name="TypeName">Parameter type as declared in source.</param>
public record VhdlParamDecl(string Name, string Mode, string TypeName)
{
    /// <summary>Gets the default value expression text as declared in source, or null when the parameter has none.</summary>
    public string? DefaultValue { get; init; }
}

/// <summary>Represents a subprogram (function or procedure) declaration in a VHDL package.</summary>
/// <param name="Name">Subprogram name.</param>
/// <param name="Kind">Whether this is a function or procedure.</param>
/// <param name="Signature">Full signature text as declared in source.</param>
/// <param name="Parameters">List of formal parameters.</param>
/// <param name="ReturnType">Return type for functions, or null for procedures.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
public record VhdlSubprogramDecl(string Name, VhdlSubprogramKind Kind, string Signature, IReadOnlyList<VhdlParamDecl> Parameters, string? ReturnType, VhdlDocComment? Doc)
{
    /// <summary>
    ///     Gets the subtype indication of every formal parameter as declared in source, one per name, in order,
    ///     including the file parameters that <see cref="Parameters"/> leaves out. Together with
    ///     <see cref="ReturnType"/> it is the parameter and result type profile that tells overloads apart.
    /// </summary>
    public IReadOnlyList<string> ParameterTypes { get; init; } = [];
}

/// <summary>Represents a VHDL package declaration or package instantiation.</summary>
/// <remarks>
///     A package instantiation design unit (<c>package p is new lib.q ...</c>) is represented as a package with
///     <see cref="Instantiation"/> set and no members, so that it is listed and named like any other package.
/// </remarks>
/// <param name="Name">Package name.</param>
/// <param name="Doc">Documentation from preceding --! block comment, or null.</param>
/// <param name="Types">Type and subtype declarations in the package.</param>
/// <param name="Constants">Constant declarations in the package.</param>
/// <param name="Components">Component declarations in the package.</param>
/// <param name="Subprograms">Subprogram (function/procedure) declarations in the package.</param>
public record VhdlPackageDecl(
    string Name,
    VhdlDocComment? Doc,
    IReadOnlyList<VhdlTypeDecl> Types,
    IReadOnlyList<VhdlConstantDecl> Constants,
    IReadOnlyList<VhdlComponentDecl> Components,
    IReadOnlyList<VhdlSubprogramDecl> Subprograms)
{
    /// <summary>Gets the constant generics of a generic package, one per name, in source order; empty otherwise.</summary>
    public IReadOnlyList<VhdlGenericDoc> Generics { get; init; } = [];

    /// <summary>
    ///     Gets the signal, shared variable, alias, and attribute declarations of the package, one per name, in
    ///     source order. They are collected whether or not they are documented; the emitters list only the
    ///     documented ones.
    /// </summary>
    public IReadOnlyList<VhdlOtherDecl> OtherDeclarations { get; init; } = [];

    /// <summary>Gets the instantiation details when this is a package instantiation, or null for a package declaration.</summary>
    public VhdlPackageInstantiation? Instantiation { get; init; }
}

/// <summary>Represents all VHDL declarations parsed from a single source file.</summary>
/// <param name="FilePath">Absolute path to the source file.</param>
/// <param name="Entities">All entity declarations found in this file.</param>
/// <param name="Architectures">All architecture body declarations found in this file.</param>
/// <param name="Packages">All package declarations found in this file.</param>
public record VhdlFileModel(
    string FilePath,
    IReadOnlyList<VhdlEntityDecl> Entities,
    IReadOnlyList<VhdlArchitectureDecl> Architectures,
    IReadOnlyList<VhdlPackageDecl> Packages)
{
    /// <summary>
    ///     Gets the file-level documentation from the first --! block that contains an @file tag, or null when
    ///     the file has none.
    /// </summary>
    public VhdlDocComment? FileDoc { get; init; }
}
