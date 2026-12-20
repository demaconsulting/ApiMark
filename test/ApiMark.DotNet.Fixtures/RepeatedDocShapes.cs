// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures.RepeatedDocs;

// Doc comments the compiler writes as repeated <summary> and <remarks> elements of one member entry:
// a partial class documented on both of its parts, and (on .NET targets) two C# 14 extension blocks
// with identical declarations, which share one marker type and so one documentation entry. The
// fixture has its own namespace so the counts and listings of the other fixture namespaces stay
// unchanged.

/// <summary>The first part's summary.</summary>
/// <remarks>The first part's remarks.</remarks>
public partial class RepeatedDocPartial
{
    /// <summary>Gets the first value.</summary>
    public int First => 1;
}

/// <summary>The second part's summary.</summary>
/// <remarks>The second part's remarks.</remarks>
public partial class RepeatedDocPartial
{
    /// <summary>Gets the second value.</summary>
    public int Second => 2;
}

// C# 14 extension blocks need the .NET targets' language version; the netstandard2.0 target keeps C# 12
#if NET10_0_OR_GREATER

/// <summary>Extension members for strings, declared in two blocks with identical declarations.</summary>
public static class RepeatedExtensionBlocks
{
    /// <summary>The first block's summary.</summary>
    /// <remarks>The first block's remarks.</remarks>
    /// <param name="text">The extended string.</param>
    extension(string text)
    {
        /// <summary>Gets the number of characters in the string.</summary>
        public int CharacterCount => text.Length;
    }

    /// <summary>The second block's summary.</summary>
    /// <remarks>The second block's remarks.</remarks>
    /// <param name="text">The extended string.</param>
    extension(string text)
    {
        /// <summary>Gets whether the string holds no characters.</summary>
        public bool HasNoCharacters => text.Length == 0;
    }
}
#endif
