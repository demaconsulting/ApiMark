// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Fields that hold references (C# 11), in every combination of ref, ref readonly, and a readonly
// field. Each one's signature and Type cell must keep its ref keyword. Ref fields need the runtime
// support of .NET 7 or later, so the type is left out of the netstandard2.0 build.

#if NET7_0_OR_GREATER

/// <summary>A ref struct whose fields are references to integers.</summary>
public ref struct RefFieldShapes
{
    /// <summary>A writable reference.</summary>
    public ref int Value;

    /// <summary>A reference to read-only data.</summary>
    public ref readonly int ReadOnlyValue;

    /// <summary>A writable reference that cannot be reassigned.</summary>
    public readonly ref int FixedValue;

    /// <summary>A reference to read-only data that cannot be reassigned.</summary>
    public readonly ref readonly int FixedReadOnlyValue;
}

#endif
