// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures.DocProse;

// Doc prose that Markdown would read as headings or as raw HTML: ATX heading lines, setext
// underlines, an XML-escaped HTML heading tag, a generic name written with XML-escaped angle
// brackets, and an XML-escaped character reference. The overloads share one overload page, whose
// computed headings and anchors must stay the only headings of the page. The fixture has its own
// namespace so the counts and listings of the other fixture namespaces stay unchanged.

/// <summary>A class whose doc prose holds Markdown heading syntax and XML-escaped characters.</summary>
public static class DocProseShapes
{
    /// <summary>Processes the default input.</summary>
    /// <remarks>
    /// # Usage
    /// Call it once.
    /// ## Process
    /// Title
    /// ---
    /// &lt;h2&gt;Raw&lt;/h2&gt; returns a List&lt;T&gt; and writes &amp;amp;.
    /// </remarks>
    public static void Process()
    {
        // Fixture: intentional empty implementation — exercises heading syntax in remarks
    }

    /// <summary>Processes a value.</summary>
    /// <param name="value">## The value to process.</param>
    /// <remarks>
    /// Steps
    /// ===
    /// # Done
    /// </remarks>
    public static void Process(int value)
    {
        // Fixture: intentional empty implementation — exercises heading syntax in a parameter and remarks
    }
}
