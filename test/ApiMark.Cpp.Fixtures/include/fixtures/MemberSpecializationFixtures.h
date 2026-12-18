// Fixture header that declares explicit and partial specializations of a member class template in a
// class, a partial specialization of a member class template of a class template named through a macro,
// and explicit and partial specializations, an explicit instantiation, and an implicit instantiation of a
// variable template. Only the specializations are documented.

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

/// Spells the name of a member partial specialization, so its template arguments cannot be read from the header.
#define FIXTURES_SPEC_PAIR_INNER pair_inner

/// @brief Hosts a member class template whose partial specialization is named through a macro.
/// @tparam A The host type.
template <typename A>
struct SpecializationTemplateHost {
    /// @brief Pairs two types.
    /// @tparam B The first type.
    /// @tparam C The second type.
    template <typename B, typename C>
    struct pair_inner {
        /// @brief The second value.
        C second;
    };

    /// @brief Pairs the host type with pointers.
    /// @tparam C The pointed-to type.
    template <typename C>
    struct FIXTURES_SPEC_PAIR_INNER<A, C*> {
        /// @brief The pointer value.
        C* pointer;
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
