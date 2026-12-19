// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

// Polyfills required to use C# 11 required members when targeting netstandard2.0.
// The compiler looks these attributes up by name; .NET 7 and later declare them in the
// framework, so they are only compiled for older targets.

#if !NET7_0_OR_GREATER

// ReSharper disable CheckNamespace
#pragma warning disable SA1402 // File may only contain a single type
#pragma warning disable SA1403 // File may only contain a single namespace
#pragma warning disable SA1649 // File name should match first type name

namespace System.Runtime.CompilerServices
{
    /// <summary>Polyfill of the attribute the compiler places on <c>required</c> members and their types.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute
    {
    }

    /// <summary>Polyfill of the attribute the compiler places on members that need a compiler feature.</summary>
    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        /// <summary>The feature name the compiler uses for required members.</summary>
        public const string RequiredMembers = nameof(RequiredMembers);

        /// <summary>Initializes a new instance for the named compiler feature.</summary>
        /// <param name="featureName">The name of the required compiler feature.</param>
        public CompilerFeatureRequiredAttribute(string featureName)
        {
            FeatureName = featureName;
        }

        /// <summary>Gets the name of the required compiler feature.</summary>
        public string FeatureName { get; }

        /// <summary>Gets a value indicating whether a compiler that does not understand the feature may ignore it.</summary>
        public bool IsOptional { get; init; }
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    /// <summary>Polyfill of the attribute that declares a constructor sets all required members.</summary>
    [AttributeUsage(AttributeTargets.Constructor, AllowMultiple = false, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute
    {
    }
}

#pragma warning restore SA1649
#pragma warning restore SA1403
#pragma warning restore SA1402

#endif
