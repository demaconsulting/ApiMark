// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

// A child namespace whose last segment is lower-case, so it sorts after its upper-case sibling
// ApiMark.DotNet.Fixtures.OrdinalSort.Beta in ordinal order, but before it by culture.
#pragma warning disable IDE1006 // The lower-case namespace name is the point of this fixture.
namespace ApiMark.DotNet.Fixtures.OrdinalSort.alpha;
#pragma warning restore IDE1006

/// <summary>A class in a namespace whose last segment is lower-case.</summary>
public class LowerNamespaceMember
{
}
