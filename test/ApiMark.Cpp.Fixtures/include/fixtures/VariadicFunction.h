#pragma once

namespace fixtures {

/// @brief Formats a message with printf-style arguments.
/// @param format The format string.
/// @return Number of characters written.
int Format(const char* format, ...);

/// @brief Formats a message with a parameter pack of arguments.
/// @tparam Args The argument types.
/// @param format The format string.
/// @param args The arguments.
/// @return Number of characters written.
template <typename... Args>
int FormatArgs(const char* format, Args&&... args);

/// @brief Calls each callback of a pack of function pointers.
/// @tparam Ts The callback return types.
/// @param callbacks The callbacks.
template <typename... Ts>
void ForEachCallback(Ts (*... callbacks)(int));

/// @brief Logs printf-style messages.
class VariadicLogger {
public:
    /// @brief Creates a logger with an optional level and printf-style arguments.
    /// @param level The log level.
    VariadicLogger(int level = 0, ...);

    /// @brief Logs a message with printf-style arguments.
    /// @param format The format string.
    void Log(const char* format, ...) const;
};
} // namespace fixtures
