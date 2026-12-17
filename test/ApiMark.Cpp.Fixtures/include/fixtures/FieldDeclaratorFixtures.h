// Fixture header that declares class fields whose types are written with declarators around the
// name: function pointers, arrays, member pointers, pointers to arrays, and arrays of function
// pointers, including static constexpr ones whose type clang reports with the implied top-level const,
// and fields and a variable whose template arguments hold function or array pointers.

#pragma once

namespace fixtures {

/// @brief Holds values of the given types.
/// @tparam Ts The held types.
template <typename... Ts>
struct DeclaratorBox {};

/// @brief The class the member-pointer fields of DeclaratorHolder point into.
struct DeclaratorTarget {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);

    /// @brief A counter.
    int counter;
};

/// @brief Holds fields whose declarators surround their names.
struct DeclaratorHolder {
    /// @brief Called on change.
    void (*callback)(int);

    /// @brief The stored values.
    int values[4];

    /// @brief The member function to call on the target.
    void (DeclaratorTarget::*method)(int);

    /// @brief The data member to read on the target.
    int DeclaratorTarget::*member;

    /// @brief Points to a row of three values.
    int (*table)[3];

    /// @brief The display names.
    const char* names[2];

    /// @brief The handlers, one per event.
    void (*handlers[4])(int);

    /// @brief A callback that does nothing.
    static constexpr void (*noop)(int) = nullptr;

    /// @brief The default sizes.
    static constexpr int sizes[2] = {1, 2};

    /// @brief The callbacks to run.
    DeclaratorBox<void (*)(int)> callbacks;

    /// @brief The handle and the function that releases it.
    DeclaratorBox<int, int (*)(char*)> cleanup;

    /// @brief The rows of three values.
    DeclaratorBox<int (*)[3]> rows;
};

/// @brief The callbacks registered for the whole program.
extern DeclaratorBox<void (*)(int)> g_declarator_callbacks;

} // namespace fixtures
