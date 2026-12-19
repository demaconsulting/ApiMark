// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

#pragma warning disable CS0612, CS0618 // Obsolete attributes are intentional for testing the nested-type filters
/// <summary>A class whose nested types exercise the obsolete and exclude-pattern filters.</summary>
public class NestedFilterOuter
{
    /// <summary>Returns the obsolete nested class, see <see cref="OldNested"/>.</summary>
    /// <returns>Always <see langword="null"/>.</returns>
    public OldNested? GetOld() => null;

    /// <summary>An obsolete nested class, which has no page unless obsolete APIs are included.</summary>
    [Obsolete("Use Inner instead.")]
    public class OldNested
    {
        /// <summary>Gets a sample value.</summary>
        public int Value { get; }
    }

    /// <summary>A nested ref struct, which the compiler marks obsolete but which is still documented.</summary>
    public ref struct NestedRef
    {
        /// <summary>A sample value.</summary>
        public int Value;
    }

    /// <summary>A nested ref struct that the source marks obsolete.</summary>
    [Obsolete("Use NestedRef instead.")]
    public ref struct OldNestedRef
    {
        /// <summary>A sample value.</summary>
        public int Value;
    }

    /// <summary>A nested class with a nested class of its own, for exclude patterns.</summary>
    public class Inner
    {
        /// <summary>A class nested two levels deep.</summary>
        public class Deeper
        {
            /// <summary>Gets a sample value.</summary>
            public int Value { get; }
        }
    }
}

/// <summary>A current class derived from an obsolete nested class, which has no page by default.</summary>
public class OldNestedDerived : NestedFilterOuter.OldNested
{
}
#pragma warning restore CS0612, CS0618
