// Fixture header whose conversion functions convert to template parameters and aliases: conversion
// templates in a class and in a class template, conversions of class templates, nested class
// templates, a partial specialization, and a variadic class template, a conversion to an alias, and
// a conversion with a deduced type. clang spells these types canonically (type-parameter-0-0,
// unsigned long) in its name of the conversion; the documentation must show them as declared.

#pragma once

namespace fixtures {

/// @brief A pair of values, used as a conversion type.
/// @tparam A The first type.
/// @tparam B The second type.
template <typename A, typename B>
struct ConversionPair {
    /// @brief The first value.
    A first;

    /// @brief The second value.
    B second;
};

/// @brief A widget with conversion templates.
class ConversionWidget {
public:
    /// @brief The size type.
    using size_type = unsigned long;

    /// @brief Returns the widget as a pointer of any type.
    /// @tparam T The pointed-to type.
    /// @return The pointer.
    template <typename T>
    operator T *() const;

    /// @brief Returns the widget as a reference of any type.
    /// @tparam T The referenced type.
    /// @return The reference.
    template <typename T>
    operator const T &() const;

    /// @brief Returns the size.
    /// @return The size.
    operator size_type() const;

    /// @brief Returns the value with a deduced type.
    /// @return The value.
    operator auto() const { return 1; }
};

/// @brief A box with conversions to its held type.
/// @tparam T The held type.
template <typename T>
class ConversionBox {
public:
    /// @brief The pointer type.
    using pointer = T *;

    /// @brief Returns the pointer to the value.
    /// @return The pointer.
    operator pointer() const;

    /// @brief Returns the value.
    /// @return The value.
    operator T() const;

    /// @brief Returns the box as a pointer of any type.
    /// @tparam U The pointed-to type.
    /// @return The pointer.
    template <typename U>
    operator U *() const;

    /// @brief Returns the value paired with a value of any type.
    /// @tparam U The second type.
    /// @return The pair.
    template <typename U>
    operator ConversionPair<T, U>() const;

    /// @brief A nested class template with conversions.
    /// @tparam U The inner type.
    template <typename U>
    struct Inner {
        /// @brief Returns a reference of any type.
        /// @tparam V The referenced type.
        /// @return The reference.
        template <typename V>
        operator V &() const;

        /// @brief Returns the inner value.
        /// @return The value.
        operator U() const;
    };

    /// @brief A nested class with a conversion to the held type.
    struct Node {
        /// @brief Returns the value.
        /// @return The value.
        operator T() const;
    };
};

/// @brief A box of a pointer.
/// @tparam T The pointed-to type.
template <typename T>
class ConversionBox<T *> {
public:
    /// @brief Returns the pointer.
    /// @return The pointer.
    operator T *() const;

    /// @brief Returns the box as a value of any type.
    /// @tparam U The target type.
    /// @return The value.
    template <typename U>
    operator U() const;
};

/// @brief A tuple of values.
/// @tparam Ts The value types.
template <typename... Ts>
struct ConversionTuple {
    /// @brief Returns the tuple as a value of any type.
    /// @tparam U The target type.
    /// @return The value.
    template <typename U>
    operator U() const;
};

} // namespace fixtures
