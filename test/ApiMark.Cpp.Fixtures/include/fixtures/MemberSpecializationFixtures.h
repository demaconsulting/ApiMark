// Fixture header that declares explicit and partial specializations of a member class template in a
// class, and explicit and partial specializations, an explicit instantiation, and an implicit
// instantiation of a variable template. Only the specializations are documented.

#pragma once

namespace fixtures {

/// @brief Hosts a member class template and its specializations.
struct SpecializationHost {
    /// @brief Describes a type.
    /// @tparam T The described type.
    template <typename T>
    struct inner {
        /// @brief The value.
        T value;
    };

    /// @brief Describes int.
    template <>
    struct inner<int> {
        /// @brief The integer value.
        int number;
    };

    /// @brief Describes pointers.
    /// @tparam T The pointed-to type.
    template <typename T>
    struct inner<T*> {
        /// @brief The pointer value.
        T* pointer;
    };
};

/// @brief The size class of a type.
/// @tparam T The type.
template <typename T>
constexpr int spec_size_v = 0;

/// @brief The size class of int.
template <>
constexpr int spec_size_v<int> = 4;

/// @brief The size class of pointers.
/// @tparam T The pointed-to type.
template <typename T>
constexpr int spec_size_v<T*> = 8;

template const int spec_size_v<long>;

/// @brief The size class of char, which instantiates the variable template.
inline constexpr int spec_size_char = spec_size_v<char>;

/// @brief The size class of int pointers, which instantiates the partial specialization.
inline constexpr int spec_size_int_pointer = spec_size_v<int*>;

} // namespace fixtures
