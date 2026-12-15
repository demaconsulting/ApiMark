#pragma once

namespace SampleLib {

/// @brief A sample class used as a fixture for ApiMark.MSBuild C++ package integration tests.
class SampleClass
{
public:
    /// @brief Gets the name of this sample instance.
    const char* name() const;
};

#ifdef X_CLANG_ARG_PROBE
/// @brief A class that exists only when clang receives -DX_CLANG_ARG_PROBE through ApiMarkClangArgs.
class ClangArgProbe
{
public:
    /// @brief Gets the probe value.
    int value() const;
};
#endif

} // namespace SampleLib
