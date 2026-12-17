// Fixture header that declares class fields whose types are written with declarators around the
// name: function pointers, arrays, member pointers, pointers to arrays, and arrays of function
// pointers, including static constexpr ones whose type clang reports with the implied top-level const,
// and fields and a variable whose template arguments hold function or array pointers; and a method and
// a free function whose parameters are written with such declarators.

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

    /// @brief Applies a handler to each value.
    /// @param values The values.
    /// @param handler The member function to call for each value.
    void apply(int (&values)[3], void (DeclaratorTarget::*handler)(int));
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

/// @brief Registers the handlers called on change.
/// @param cb Called on change.
/// @param rows Points to a row of three values.
/// @param legacy The legacy values, adjusted to a pointer.
/// @param callbacks The callbacks to run.
void on_declarator_change(void (*cb)(int), int (*rows)[3], int legacy[2], DeclaratorBox<void (*)(int)> callbacks);

} // namespace fixtures
