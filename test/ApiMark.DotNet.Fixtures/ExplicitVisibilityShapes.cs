// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

#pragma warning disable CS0067 // Fixture-only events are never raised.

namespace ApiMark.DotNet.Fixtures;

// Explicit interface implementations whose visibility comes from the implemented interface member:
// the interface's own accessibility (public, protected, protected internal, private protected,
// private, internal, or a public generic interface over an internal type argument), and, where the
// target frameworks allow it, the accessibility of the interface member itself (C# 8 interfaces
// can declare protected and internal members). One implementation is documented with <summary>,
// one with <inheritdoc/>, and one not at all, for the documentation coverage check.

/// <summary>A host type whose nested interfaces have every accessibility.</summary>
public class ExplicitVisibilityHost
{
    /// <summary>A public nested interface.</summary>
    public interface IPublicHook
    {
        /// <summary>Hooks in.</summary>
        void Hook();

        /// <summary>Gets or sets the hook level.</summary>
        int Level { get; set; }
    }

    /// <summary>A protected nested interface.</summary>
    protected interface IProtectedHook
    {
        /// <summary>Hooks in.</summary>
        void Hook();
    }

    /// <summary>A protected internal nested interface.</summary>
    protected internal interface IProtectedInternalHook
    {
        /// <summary>Hooks in.</summary>
        void Hook();
    }

    /// <summary>A private protected nested interface.</summary>
    private protected interface IPrivateProtectedHook
    {
        /// <summary>Hooks in.</summary>
        void Hook();
    }

    /// <summary>A private nested interface.</summary>
    private interface IPrivateHook
    {
        /// <summary>Hooks in.</summary>
        void Hook();
    }

    /// <summary>Implements every nested interface explicitly.</summary>
    /// <remarks>
    ///     The public hook is
    ///     <see cref="M:ApiMark.DotNet.Fixtures.ExplicitVisibilityHost.Implementer.ApiMark#DotNet#Fixtures#ExplicitVisibilityHost#IPublicHook#Hook"/>.
    /// </remarks>
    public class Implementer : IPublicHook, IProtectedHook, IProtectedInternalHook, IPrivateProtectedHook, IPrivateHook
    {
        /// <summary>Hooks in through the public interface.</summary>
        void IPublicHook.Hook()
        {
        }

        /// <summary>Gets or sets the level through the public interface.</summary>
        int IPublicHook.Level { get; set; }

        void IProtectedHook.Hook()
        {
        }

        /// <summary>Hooks in through the protected internal interface.</summary>
        void IProtectedInternalHook.Hook()
        {
        }

        /// <summary>Hooks in through the private protected interface.</summary>
        void IPrivateProtectedHook.Hook()
        {
        }

        /// <summary>Hooks in through the private interface.</summary>
        void IPrivateHook.Hook()
        {
        }
    }
}

/// <summary>Derives from the host so a nested type can implement its protected interface.</summary>
public class DerivedImplementer : ExplicitVisibilityHost
{
    /// <summary>Implements the protected interface of the base host explicitly.</summary>
    public class Worker : IProtectedHook
    {
        /// <summary>Hooks in through the protected interface.</summary>
        void IProtectedHook.Hook()
        {
        }
    }
}

/// <summary>An internal interface.</summary>
internal interface IInternalContract
{
    /// <summary>Runs the contract.</summary>
    void Run();
}

/// <summary>An internal type used as a type argument.</summary>
internal sealed class InternalPayload
{
}

/// <summary>A public generic interface.</summary>
/// <typeparam name="T">The payload type.</typeparam>
public interface IGenericContract<T>
{
    /// <summary>Runs the contract with a payload.</summary>
    /// <param name="payload">The payload.</param>
    void Run(T payload);
}

/// <summary>Implements an internal interface and a public generic interface over a public and an internal type.</summary>
public class ContractImplementer : IInternalContract, IGenericContract<InternalPayload>, IGenericContract<string>
{
    /// <summary>Runs the internal contract.</summary>
    void IInternalContract.Run()
    {
    }

    /// <summary>Runs the contract with an internal payload.</summary>
    /// <param name="payload">The payload.</param>
    void IGenericContract<InternalPayload>.Run(InternalPayload payload)
    {
    }

    /// <inheritdoc/>
    void IGenericContract<string>.Run(string payload)
    {
    }
}

#if NET5_0_OR_GREATER

/// <summary>A public interface whose members are public, protected, and internal.</summary>
public interface IMixedAccessContract
{
    /// <summary>Runs publicly.</summary>
    void Run();

    /// <summary>Hooks in for implementers only.</summary>
    protected void Hook();

    /// <summary>Tracks within the assembly.</summary>
    internal void Track();
}

/// <summary>Implements every member of the mixed-access interface explicitly.</summary>
public class MixedAccessImplementer : IMixedAccessContract
{
    /// <summary>Runs.</summary>
    void IMixedAccessContract.Run()
    {
    }

    /// <summary>Hooks in.</summary>
    void IMixedAccessContract.Hook()
    {
    }

    /// <summary>Tracks.</summary>
    void IMixedAccessContract.Track()
    {
    }
}

#endif
