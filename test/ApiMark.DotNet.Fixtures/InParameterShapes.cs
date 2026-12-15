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

/// <summary>Fixture device that hides, rather than overrides, the read-only reference callbacks of its base.</summary>
/// <remarks>
///     The hiding methods are non-virtual, so the compiler emits their by-reference parameters without the
///     custom modifier carried by the virtual base methods; the signatures are nevertheless identical in C#.
///     Used to verify that the <c>new</c> modifier is rendered and the hidden base methods are not listed as
///     inherited members.
/// </remarks>
public class InParameterHidingDevice : InParameterDevice
{
    /// <summary>Hides the base callback that runs when a content scope begins.</summary>
    /// <param name="e">The scope event.</param>
    public new void BeginContent(in InParameterEvent e)
    {
        _ = e;
    }

    /// <summary>Hides the base callback that observes a content scope.</summary>
    /// <param name="e">The observed scope event.</param>
    public new void Observe(ref readonly InParameterEvent e)
    {
        _ = e;
    }
}

/// <summary>Fixture handler interface whose abstract callback takes an <c>in</c> parameter.</summary>
public interface IInParameterHandler
{
    /// <summary>Handles a scope event.</summary>
    /// <param name="e">The scope event to handle.</param>
    void Handle(in InParameterEvent e);
}
