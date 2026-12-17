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

    /// @brief Prepares each test.
    MACROFW_TEST_METHOD_INITIALIZE(Setup) {}

    /// @brief The width of the test area.
    MACROFW_PROPERTY(width)

    /// @brief Counts the tests.
    MACROFW_DECLARE_COUNT()
};

/// @brief Prepares the test module.
MACROFW_TEST_MODULE_INITIALIZE(ModuleSetup) {}

/// @brief Cleans up the test module.
MACROFW_TEST_MODULE_CLEANUP(ModuleCleanup) {}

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

/// Spells the name of RenamedByMacro, so its hand-written members have names from a macro.
#define MACRO_FIXTURE_CLASS_NAME RenamedByMacro

/// @brief A class whose name is spelled through a macro, with hand-written special members.
class MACRO_FIXTURE_CLASS_NAME {
public:
    /// @brief Creates an instance.
    MACRO_FIXTURE_CLASS_NAME() = default;

    /// @brief Copying is not allowed.
    /// @param other The instance that cannot be copied.
    MACRO_FIXTURE_CLASS_NAME(const MACRO_FIXTURE_CLASS_NAME& other) = delete;
};

/// @brief A class whose data members are produced by a macro.
class MacroCounters {
public:
    /// @brief The number of retries, declared by a macro.
    MACROFW_COUNTER(retry);

    MACROFW_COUNTER(undocumented);
};

/// @brief Registers the alpha suite, declared by a macro.
/// @return The registration result.
MACROFW_REGISTER(Alpha);

MACROFW_REGISTER(Undocumented);

/// @brief The kinds of a widget, declared by a macro.
MACROFW_KIND(Widget);

MACROFW_KIND(Undocumented);

/// @brief The handle of a widget, declared by a macro.
MACROFW_HANDLE(Widget);

MACROFW_HANDLE(Undocumented);

} // namespace fixtures
