// Fixture header that declares namespace-scope variables and a variable template, covering the
// qualifiers, the literal-value rule (including a long field literal, which keeps its value), the
// deprecated filter, and out-of-line static member definitions (which document as fields of their
// class, not as variables).

#pragma once

namespace fixtures {

/// @brief The largest number of widgets a panel can hold.
inline constexpr int MaxWidgets = 16;

/// @brief The name given to a widget that has none.
inline constexpr const char* DefaultWidgetName = "widget";

/// @brief A constant whose initializer is computed, so no value is shown.
constexpr int ComputedWidgets = 2 * 21;

/// @brief The number of widgets created so far.
extern int WidgetCounter;

/// @brief The value of pi in the requested type.
/// @details A variable template, instantiated for each floating-point type.
template <typename T>
inline constexpr T Pi = T(3.14159L);

/// @brief A banner whose literal is longer than the shown-value limit.
inline constexpr const char* LongBanner = "This banner text is deliberately longer than sixty-four characters in total.";

/// @brief A retired limit.
[[deprecated("use MaxWidgets")]] inline constexpr int OldMaxWidgets = 8;

/// @brief Hosts a static data member that is defined out of line.
struct VarHost {
    /// @brief The number of hosts.
    static int count;

    /// @brief A field banner longer than the variable value limit, which fields do not apply.
    static constexpr const char* LongFieldBanner = "This field banner text is deliberately longer than sixty-four characters.";
};

inline int VarHost::count = 0;

} // namespace fixtures
