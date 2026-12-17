// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Second parts of the partial classes started in ImplicitDefaultConstructorClass.cs: their
// sequence points belong to this document, not that one, so implicit-constructor detection
// must compare spans only within the same document

public sealed partial class ImplicitDefaultConstructorPartialClass
{
    /// <summary>Gets the multiplying function.</summary>
    public Func<int, int> Multiplier { get; } = value => value * 3;

    /// <summary>The scale.</summary>
    public int Scale = Environment.ProcessorCount > 1 ? 2 : 1;
}

public sealed partial class ExplicitPartialConstructorClass
{
    /// <summary>The other value.</summary>
    public int Other;

    /// <summary>Initializes a new instance of the <see cref="ExplicitPartialConstructorClass"/> class.</summary>
    public ExplicitPartialConstructorClass() => Other = Environment.ProcessorCount > 1 ? 1 : 2;
}
