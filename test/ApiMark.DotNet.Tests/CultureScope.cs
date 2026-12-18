// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Globalization;

namespace ApiMark.DotNet.Tests;

/// <summary>
///     Runs test code under a fixed current culture and restores the previous culture afterwards, so a
///     test can show that output does not depend on the culture of the machine it runs on.
/// </summary>
/// <remarks>
///     <see cref="CultureInfo.CurrentCulture"/> flows with the current thread and asynchronous
///     context only, so tests that run in parallel are not affected.
/// </remarks>
internal static class CultureScope
{
    /// <summary>Runs <paramref name="action"/> with <paramref name="cultureName"/> as the current culture.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="cultureName">The culture name, for example <c>sv-SE</c>.</param>
    /// <param name="action">The code to run.</param>
    /// <returns>The result of <paramref name="action"/>.</returns>
    public static T Run<T>(string cultureName, Func<T> action)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}
