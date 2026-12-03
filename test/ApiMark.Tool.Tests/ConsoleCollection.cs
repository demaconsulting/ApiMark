using Xunit;

namespace ApiMark.Tool.Tests;

/// <summary>
///     xUnit collection definition that serializes tests that change process-wide state.
/// </summary>
/// <remarks>
///     Tests that replace <see cref="System.Console.Out"/> or <see cref="System.Console.Error"/>, set
///     <see cref="System.Environment.ExitCode"/>, change the current directory, set environment variables,
///     or use fixed file paths relative to the current directory race each other and every other test in
///     the assembly. Pair this definition with <c>[Collection("Console")]</c> on each affected test class;
///     <c>DisableParallelization</c> runs the classes of this collection one at a time and never alongside
///     any other test of the assembly.
/// </remarks>
[CollectionDefinition("Console", DisableParallelization = true)]
public class ConsoleCollection { }
