// C++20 fixture header whose templates declare every kind of template parameter: typename and
// class, constrained, non-type with a default, template template, unnamed, and packs, with
// @tparam documentation on classes, functions, aliases, and variables.

#pragma once

namespace fixtures {

/// @brief Satisfied by types whose division truncates, such as the integer types.
/// @tparam T The type to check.
template <typename T>
concept Integral = static_cast<T>(1) / static_cast<T>(2) == static_cast<T>(0);

/// @brief A box that holds one value.
/// @tparam U The held type.
template <typename U>
struct Box {
    /// @brief The held value.
    U value;
};

/// @brief A fixed-capacity buffer.
/// @tparam T The element type.
/// @tparam N The capacity.
template <class T, unsigned long N = 4, Integral I = int, template <typename> class C = Box, typename... Ts>
class Buffer {
public:
    /// @brief Gets the capacity.
    /// @return The capacity.
    unsigned long capacity() const;
};

/// @brief A tag type whose template parameters are unnamed.
template <typename, int = 0>
struct UnnamedTag {};

/// @brief Returns the larger of two values.
/// @tparam T The value type.
/// @param a The first value.
/// @param b The second value.
/// @return The larger value.
template <typename T>
T larger(T a, T b);

/// @brief A buffer of integers.
/// @tparam Capacity The capacity.
template <unsigned long Capacity>
using IntBuffer = Buffer<int, Capacity>;

/// @brief The zero of a type.
/// @tparam T The type.
template <typename T>
inline constexpr T zero_of = T(0);

} // namespace fixtures
