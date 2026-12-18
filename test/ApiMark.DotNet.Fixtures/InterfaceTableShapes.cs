// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// A type's interface table holds the interfaces it declares and their base interfaces, but not the
// interfaces it implements only through its base class. Its declaration must list exactly that table.

/// <summary>A base contract inherited by <see cref="IInterfaceTableContract"/>.</summary>
public interface IInterfaceTableBaseContract
{
    /// <summary>Runs the base operation.</summary>
    void RunBase();
}

/// <summary>A contract that extends <see cref="IInterfaceTableBaseContract"/>.</summary>
public interface IInterfaceTableContract : IInterfaceTableBaseContract
{
    /// <summary>Runs the operation.</summary>
    void Run();
}

/// <summary>A class that declares <see cref="IInterfaceTableContract"/>.</summary>
public class InterfaceTableBase : IInterfaceTableContract
{
    /// <summary>Runs the base operation.</summary>
    public void RunBase()
    {
    }

    /// <summary>Runs the operation.</summary>
    public void Run()
    {
    }
}

/// <summary>A class that implements the contracts only through its base class.</summary>
public class InterfaceTableDerived : InterfaceTableBase
{
}
