// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

// Names whose order depends on the comparison: in ordinal order an upper-case letter sorts before every
// lower-case one (Beta < alpha), while a culture-aware comparison sorts by letter first
// (alpha < Beta). The member, type, and child namespace names here mix the two cases, so output
// sorted with the machine's culture differs from the ordinal order ApiMark promises.
namespace ApiMark.DotNet.Fixtures.OrdinalSort;

#pragma warning disable IDE1006 // The lower-case names are the point of this fixture.

/// <summary>A class whose method names sort differently by ordinal value and by culture.</summary>
public class SortedMembers
{
    /// <summary>Runs the first step.</summary>
    public void alpha()
    {
    }

    /// <summary>Runs the second step.</summary>
    public void Beta()
    {
    }
}

/// <summary>A type whose name starts with a lower-case letter.</summary>
public class alphaShape
{
}

/// <summary>A type whose name starts with an upper-case letter late in the alphabet.</summary>
public class Zulu
{
}

#pragma warning restore IDE1006
