// Fixture header that declares a function, a variable, an enum, a typedef, and a function template
// more than once (a declaration and then a definition), and a function declared in one namespace
// block and defined in a later one, so each is documented once. The first declarations of
// redeclared_sum, redeclared_counter, and RedeclaredMode deliberately have NO comment immediately
// preceding them, because clang's -fparse-all-comments mode attaches any such comment.

#pragma once

namespace fixtures {

int redeclared_sum(int, int = 2);

/// @brief Adds two values.
/// @param a The first value.
/// @param b The second value.
/// @return The sum.
inline int redeclared_sum(int a, int b) { return a + b; }

extern int redeclared_counter;

/// @brief Counts the calls.
inline int redeclared_counter = 3;

enum class RedeclaredMode : int;

/// @brief The modes of a redeclared enum.
enum class RedeclaredMode : int {
    /// @brief The first mode.
    First,

    /// @brief The second mode.
    Second,
};

/// @brief A handle declared twice.
typedef int redeclared_handle_t;
typedef int redeclared_handle_t;

/// @brief Returns its argument.
/// @tparam T The value type.
/// @param value The value.
/// @return The value.
template <typename T>
T redeclared_identity(T value);

template <typename T>
T redeclared_identity(T value) { return value; }

/// @brief Scales a value.
/// @param value The value.
/// @return The scaled value.
int redeclared_scale(int value);

} // namespace fixtures

namespace fixtures {

inline int redeclared_scale(int value) { return value * 2; }

} // namespace fixtures
