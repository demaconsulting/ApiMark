// cspell:ignore MACROFW macrofw
// Fixture header that declares unit tests with the self-contained test-framework macros of
// macro-framework/macrofw/MacroFramework.h, followed by ordinary declarations. Parsed with the
// macro-framework folder as a system include path.

#pragma once
#include <macrofw/MacroFramework.h>

namespace fixtures {

/// @brief Tests produced by a test-class macro.
MACROFW_TEST_CLASS(MacroTestClass)
{
public:
    /// @brief Verifies that a macro-produced method takes its comment.
    /// @return Nothing to return.
    MACROFW_TEST_METHOD(DocumentedTestMethod) {}

    /** @brief Verifies a block comment above a macro use. */
    MACROFW_TEST_METHOD(BlockDocumentedTestMethod) {}

    /// @brief Separated from the macro use by a blank line.

    MACROFW_TEST_METHOD(UndocumentedTestMethod) {}
};

/// @brief Verifies a test produced by a test macro.
MACROFW_TEST(MacroSuite, MacroCase) {}

/// @brief A plain class declared after a macro use.
class PlainAfterMacro {
public:
    /// @brief Copying is not allowed.
    /// @param other The instance that cannot be copied.
    PlainAfterMacro(const PlainAfterMacro& other) = delete;

    /// @brief Gets the value.
    /// @return The value.
    int GetValue() const;

    /// @brief A count whose name starts with an underscore and a lowercase letter.
    int _lowercaseCount;

    /// @brief A helper whose name is reserved for the implementation.
    void __ReservedHelper();

    /// @brief A nested type whose name is reserved for the implementation.
    struct _ReservedDetail {};
};

} // namespace fixtures
