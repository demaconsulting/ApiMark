// Fixture header that declares class fields whose types are written with declarators around the
// name: function pointers, arrays, member pointers, pointers to arrays, and arrays of function
// pointers, including static
// constexpr ones whose type clang reports with the implied top-level const.

#pragma once

namespace fixtures {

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
};

} // namespace fixtures
