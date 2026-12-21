## Mono.Cecil

Mono.Cecil is a .NET library for reading, writing, and generating CIL (Common
Intermediate Language) assemblies. In ApiMark, it is used exclusively for reading
— it enables the DotNet Generator to reflect on a compiled assembly's types,
members, and accessibility modifiers without loading the assembly into the current
process, thereby avoiding AppDomain pollution and file-locking issues during a build.

### Purpose

Mono.Cecil was chosen because it provides full type-reflection capabilities
(including generic parameters, nested types, method signatures, and custom
attributes) without requiring the assembly to be loaded into the host process.
The standard .NET reflection API (`System.Reflection`) loads assemblies into the
calling AppDomain and cannot be unloaded without restarting the process, which is
unacceptable in an MSBuild task context. Mono.Cecil reads assemblies as data
structures from disk, giving ApiMark complete metadata access with no runtime
coupling to the documented assembly.

### Features Used

- **Type reflection** — enumerate all `TypeDefinition` objects in an assembly to
  discover namespaces, class/interface/enum/struct/delegate definitions, and their
  inheritance relationships.
- **Member enumeration** — iterate `MethodDefinition`, `PropertyDefinition`,
  `FieldDefinition`, and `EventDefinition` collections on each type.
- **Method signatures** — read parameter lists (`ParameterDefinition`), return
  types, and generic parameter constraints to produce accurate C# signatures.
- **Accessibility modifiers** — inspect `IsPublic`, `IsFamily`, `IsAssembly`, and
  related flags to apply the `Visibility` filter from DotNetGeneratorOptions.
- **Declaration flags and modifiers** — read `IsVirtual`, `IsNewSlot`, `IsFinal`, `IsAbstract`, and the
  explicit `Overrides` of methods (covariant-return overrides, `sealed override`, finalizers), the
  `IsCovariant`/`IsContravariant` variance of generic parameters, and the custom modifiers
  (`RequiredModifierType`/`OptionalModifierType`, for example `modreq(IsVolatile)` of a `volatile` field).
- **Compiler attributes** — read the attributes through which the C# compiler records what metadata
  cannot: `NullableAttribute`, `TupleElementNamesAttribute`, `DynamicAttribute`, and
  `NativeIntegerAttribute` (per-position type transforms), `FixedBufferAttribute`, `DecimalConstantAttribute`,
  `IsReadOnlyAttribute`, `PreserveBaseOverridesAttribute`, and `FlagsAttribute`, plus the assembly's
  `TargetFrameworkAttribute`, and `ObsoleteAttribute` with its constructor arguments and named
  `DiagnosticId`/`UrlFormat` arguments (`CustomAttribute.Properties`), decoded without loading the
  attribute's assembly. Mono.Cecil decodes a metadata string constant with lone surrogates
  replaced by `U+FFFD`.
- **Custom attribute argument decoding** — for the contract attributes shown in signatures, read every
  argument shape of `CustomAttribute`: `ConstructorArguments`, then the named `Properties` and `Fields`,
  each a `CustomAttributeArgument` whose value is a primitive, a string, a `TypeReference` (`System.Type`
  arguments), a `CustomAttributeArgument[]` (arrays), or a nested `CustomAttributeArgument` (boxed `object`
  arguments). An enum argument is decoded by resolving the enum through the module's assembly resolver; when
  its assembly is missing, Mono.Cecil raises `AssemblyResolutionException` or leaves
  `CustomAttribute.IsResolved` false, and the attribute is left out. The attributes of return values
  (`MethodReturnType.CustomAttributes`) and parameters are read the same way.
- **P/Invoke metadata** — read `MethodDefinition.IsPInvokeImpl`, `PInvokeInfo` (module name, entry point,
  character set, calling convention, `SupportsLastError`, `IsNoMangle`, best-fit mapping, and
  unmappable-character flags), and `IsPreserveSig` to rebuild a `[DllImport]` declaration, which the
  compiler stores as metadata flags rather than as a custom attribute.

### Integration Pattern

Mono.Cecil is consumed via direct API calls. It is consumed principally by `DotNetAstModel`
(holds the `AssemblyDefinition`), `TypeLinkResolver` (resolves type references),
`DotNetEmitter`/sub-emitters (reads member metadata), and `TypeNameSimplifier`
(simplifies type names). No wrapper class is introduced.

1. At the start of `DotNetGenerator.Parse`, call
   `AssemblyDefinition.ReadAssembly(options.AssemblyPath)` to open the assembly
   file as a Cecil object graph.
2. Iterate `AssemblyDefinition.MainModule.Types` to discover all type definitions.
3. For each type, check accessibility flags against the configured Visibility level
   before proceeding.
4. For each visible type, iterate its members and read signature metadata to build
   the output.
5. The `AssemblyDefinition` implements `IDisposable`; it remains open after `Parse`
   and is disposed during `IApiEmitter.Emit` (in `DotNetEmitter.Emit`) to release
   the file handle promptly.
