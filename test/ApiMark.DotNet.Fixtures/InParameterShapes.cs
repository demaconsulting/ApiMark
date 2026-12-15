// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

/// <summary>Fixture event struct passed by read-only reference to the members of <see cref="InParameterDevice"/>.</summary>
public readonly struct InParameterEvent
{
    /// <summary>Initializes a new instance of the <see cref="InParameterEvent"/> struct.</summary>
    /// <param name="depth">The nesting depth of the scope.</param>
    public InParameterEvent(int depth)
    {
        Depth = depth;
    }

    /// <summary>Gets the nesting depth of the scope.</summary>
    public int Depth { get; }
}

/// <summary>Fixture device whose overridable callbacks take read-only reference parameters.</summary>
/// <remarks>
///     The C# compiler encodes the <c>in</c> and <c>ref readonly</c> modifiers of a virtual, abstract,
///     or interface member as a required custom modifier (naming <c>InAttribute</c>) wrapped around the
///     by-reference parameter or return type, unlike the non-virtual members of
///     <see cref="ByRefParameterClass"/>. Used to verify that the custom modifier never leaks into
///     rendered signatures, file names, or XML documentation member IDs (so this text deliberately
///     avoids spelling out the IL modifier keyword that tests scan the output for).
/// </remarks>
public class InParameterDevice
{
    /// <summary>The event returned by <see cref="GetCurrent"/>.</summary>
    private InParameterEvent _current = new(0);

    /// <summary>Called when a content scope begins.</summary>
    /// <param name="e">The scope event.</param>
    public virtual void BeginContent(in InParameterEvent e)
    {
        _current = e;
    }

    /// <summary>Called when a content scope is observed without being copied.</summary>
    /// <param name="e">The observed scope event.</param>
    public virtual void Observe(ref readonly InParameterEvent e)
    {
        _current = e;
    }

    /// <summary>Returns a read-only reference to the current scope event.</summary>
    /// <returns>A read-only reference to the current scope event.</returns>
    public virtual ref readonly InParameterEvent GetCurrent()
    {
        return ref _current;
    }
}

/// <summary>Fixture handler interface whose abstract callback takes an <c>in</c> parameter.</summary>
public interface IInParameterHandler
{
    /// <summary>Handles a scope event.</summary>
    /// <param name="e">The scope event to handle.</param>
    void Handle(in InParameterEvent e);
}
