// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore undertie

namespace ApiMark.DotNet.Fixtures.Anchors;

// Overload groups whose names hold C# identifier characters outside ASCII that GitHub keeps in a
// heading id: a letter number (U+216B ROMAN NUMERAL TWELVE), connector punctuation (U+203F
// UNDERTIE), a capital I with dot above (U+0130), and a combining mark (U+0301 COMBINING ACUTE
// ACCENT). The names are written with Unicode escapes so the source stays ASCII. Each group has a
// parameterless overload (whose heading slug repeats the page heading's) and an int overload. The
// fixture has its own namespace so the counts and listings of the other fixture namespaces stay
// unchanged.

#pragma warning disable IDE1006 // Names that do not start with an upper-case letter are the point of this fixture.

/// <summary>A class whose overload groups are named with identifier characters outside ASCII.</summary>
public static class AnchorSlugShapes
{
    /// <summary>Runs the twelfth step.</summary>
    public static void \u216B()
    {
        // Fixture: intentional empty implementation — exercises the anchor of a letter-number name
    }

    /// <summary>Runs the twelfth step with a value.</summary>
    /// <param name="value">The value.</param>
    public static void \u216B(int value)
    {
        // Fixture: intentional empty implementation — exercises the anchor of a letter-number name
    }

    /// <summary>Joins with an undertie.</summary>
    public static void x\u203Fy()
    {
        // Fixture: intentional empty implementation — exercises the anchor of a connector-punctuation name
    }

    /// <summary>Joins with an undertie and a value.</summary>
    /// <param name="value">The value.</param>
    public static void x\u203Fy(int value)
    {
        // Fixture: intentional empty implementation — exercises the anchor of a connector-punctuation name
    }

    /// <summary>Starts with a dotted capital I.</summary>
    public static void \u0130x()
    {
        // Fixture: intentional empty implementation — exercises the anchor of a dotted-capital-I name
    }

    /// <summary>Starts with a dotted capital I and a value.</summary>
    /// <param name="value">The value.</param>
    public static void \u0130x(int value)
    {
        // Fixture: intentional empty implementation — exercises the anchor of a dotted-capital-I name
    }

    /// <summary>Ends with a combining acute accent.</summary>
    public static void Cafe\u0301()
    {
        // Fixture: intentional empty implementation — exercises the anchor of a combining-mark name
    }

    /// <summary>Ends with a combining acute accent and a value.</summary>
    /// <param name="value">The value.</param>
    public static void Cafe\u0301(int value)
    {
        // Fixture: intentional empty implementation — exercises the anchor of a combining-mark name
    }
}
#pragma warning restore IDE1006
