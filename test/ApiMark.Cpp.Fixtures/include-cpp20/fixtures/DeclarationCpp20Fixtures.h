// C++20 fixture header whose function, class, alias, and variable heads are shown as written: leading
// requires-clauses (one on the line after the template header, one joined from two lines), trailing
// requires-clauses, abbreviated function templates (alone and after an explicit template parameter), a
// consteval function, constinit variables, an attribute with a reason, and defaulted comparison operators
// with a deduced return type. It uses its own namespace so the tests over the other C++20 fixtures see only
// the declarations they list.

#pragma once

#include <compare>

/// @brief Declarations whose heads are shown as written in the header.
namespace fixtures::declarations {

/// @brief Satisfied by types that have a size.
/// @tparam T The type.
template <typename T>
concept Sized = sizeof(T) > 0;

/// @brief Returns a copy of a value.
/// @tparam T The value type.
/// @param v The value.
/// @return The copy.
template <typename T>
    requires Sized<T>
T copy(const T &v) { return v; }

/// @brief Consumes a value wider than one byte.
/// @tparam T The value type.
/// @param value The value.
template <typename T>
void sink(T value) requires (sizeof(T) > 1) {}

/// @brief Returns whether two values have the same size.
/// @tparam T The first type.
/// @tparam U The second type.
/// @param a The first value.
/// @param b The second value.
/// @return True when the sizes are equal.
template <typename T, typename U>
    requires Sized<T> &&
             Sized<U>
bool same_size(const T &a, const U &b) { return sizeof(a) == sizeof(b); }

/// @brief A box of a sized value.
/// @tparam T The value type.
template <typename T>
    requires Sized<T>
struct Box {
    /// @brief Stores a value wider than one byte.
    /// @tparam U The value type.
    /// @param value The value.
    template <typename U>
    void put(U value) requires (sizeof(U) > 1) {}

    /// @brief Takes any sized value.
    /// @param value The value.
    void take(Sized auto value) {}
};

/// @brief A box of a sized value.
/// @tparam T The value type.
template <typename T>
    requires Sized<T>
using BoxOf = Box<T>;

/// @brief Whether a sized type can be boxed.
/// @tparam T The type.
template <typename T>
    requires Sized<T>
constexpr bool is_boxable = true;

/// @brief Consumes any sized value.
/// @param x The value.
inline void abbreviated(Sized auto x) {}

/// @brief Consumes a value of a declared type and any sized value.
/// @tparam T The type of the first value.
/// @param first The first value.
/// @param second The second value.
template <typename T>
void mixed(T first, Sized auto second) {}

/// @brief Returns the answer at compile time only.
/// @return The answer.
consteval int answer() { return 42; }

/// @brief A counter initialized at compile time.
constinit int counter = 0;

/// @brief Returns the answer; the reason is given.
/// @return The answer.
[[nodiscard("the answer matters")]] int reasoned();

/// @brief A record with a static member initialized at compile time.
struct Initialized {
    /// @brief The static counter of the record.
    static constinit inline int count = 7;
};

/// @brief A record that compares by its value.
struct Ordered {
    /// @brief The value.
    int value;

    /// @brief Compares two records.
    /// @return The ordering of the values.
    auto operator<=>(const Ordered &) const = default;

    /// @brief Returns whether two records are equal.
    /// @return True when the values are equal.
    bool operator==(const Ordered &) const = default;
};

} // namespace fixtures::declarations
