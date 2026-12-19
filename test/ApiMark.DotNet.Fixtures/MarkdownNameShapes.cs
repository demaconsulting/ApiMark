// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Runtime.CompilerServices;

namespace ApiMark.DotNet.Fixtures;

// Names that contain Markdown syntax characters: a pointer operand (*), names that start or end
// with underscores (_), default values that look like a link and an entity or hold a lone bracket,
// tuple element names with a leading underscore, and a base type without a page of its own, whose
// name the "Inherited from" heading writes in a code span.

/// <summary>A pair of unmanaged values, whose pointer type appears as an operator operand.</summary>
/// <typeparam name="T">The unmanaged element type.</typeparam>
public struct MarkdownPair<T>
    where T : unmanaged
{
    /// <summary>The first value.</summary>
    public T First;

    /// <summary>The second value.</summary>
    public T Second;
}

/// <summary>An operand type whose multiplication operator takes a pointer to a <see cref="MarkdownPair{T}"/>.</summary>
public readonly struct PointerOperand
{
    /// <summary>Scales a pair through a pointer.</summary>
    /// <param name="left">A pointer to the pair to scale.</param>
    /// <param name="right">The operand that scales it.</param>
    /// <returns>The operand.</returns>
    public static unsafe PointerOperand operator *(MarkdownPair<int>* left, PointerOperand right) => right;
}

#pragma warning disable IDE1006 // The underscore names are the point of this fixture.

/// <summary>A class whose member, parameter, type-parameter, and tuple element names start or end with underscores.</summary>
public class UnderscoreNames
{
    /// <summary>The raw value.</summary>
    public int _rawValue;

    /// <summary>Resets the instance.</summary>
    public void __Reset__()
    {
    }

    /// <summary>Loads a number of items.</summary>
    /// <param name="_count">The number of items.</param>
    public void Load(int _count)
    {
        _rawValue = _count;
    }

    /// <summary>Describes the instance with a template.</summary>
    /// <param name="template">The template, whose default looks like a Markdown link, an entity, and emphasis.</param>
    /// <returns>The description.</returns>
    public string Describe(string template = "[a](b) &amp; *c*") => template;

    /// <summary>Opens a bracketed list.</summary>
    /// <param name="bracket">The opening bracket, whose default has no closing partner.</param>
    /// <returns>The bracket.</returns>
    public string Open(string bracket = "[") => bracket;

    /// <summary>Closes a bracketed list.</summary>
    /// <param name="bracket">The closing bracket, whose default has no opening partner.</param>
    /// <returns>The bracket.</returns>
    public string Close(string bracket = "]") => bracket;

    /// <summary>Returns the identity pair.</summary>
    /// <returns>The pair.</returns>
    public (int _id, string name) Identity() => (_rawValue, string.Empty);

    /// <summary>Returns the value unchanged.</summary>
    /// <typeparam name="_TValue">The value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The value.</returns>
    public _TValue Echo<_TValue>(_TValue value) => value;
}

#pragma warning restore IDE1006

/// <summary>A host for a nested base type that is marked as generated, so it has no page of its own.</summary>
public class MarkdownGeneratedHost
{
    /// <summary>A generated generic base type.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    [CompilerGenerated]
    public class GeneratedBase<T>
    {
        /// <summary>Runs the base operation.</summary>
        public void Run()
        {
        }
    }
}

/// <summary>A class that derives from a base type without a page, so it lists the base's members by name only.</summary>
public class MarkdownGeneratedDerived : MarkdownGeneratedHost.GeneratedBase<int>
{
}
