// Fixture header that declares the base class whose types, member template, and constructors
// UsingDeclarationFixtures.h brings into a derived class. It is a header of its own, so the
// derived class's using-declarations name declarations written in another file.

#pragma once

namespace fixtures {

/// @brief A base whose types and constructors a derived class brings in.
struct UsingTypeBase {
    /// @brief The value type.
    using value_type = int;

    /// @brief A node of the base.
    struct node {
        /// @brief The node value.
        int n;
    };

    /// @brief The kinds of the base.
    enum class kind {
        /// @brief The first kind.
        first,
    };

    /// @brief The size type.
    typedef long size_type;

    /// @brief Creates an empty base.
    UsingTypeBase();

    /// @brief Creates a base from a value.
    /// @param value The value.
    explicit UsingTypeBase(int value);

    /// @brief Creates a base from two values.
    /// @param a The first value.
    /// @param b The second value.
    UsingTypeBase(int a, double b);

    /// @brief Creates a base from a pointer.
    /// @tparam T The pointed-to type.
    /// @param pointer The pointer.
    template <typename T>
    UsingTypeBase(T* pointer);

    /// @brief Converts the base to another type.
    /// @tparam U The target type.
    /// @return The converted value.
    template <typename U>
    U convert() const;

protected:
    /// @brief Creates a base from a name, for derived classes.
    /// @param name The name.
    UsingTypeBase(const char* name);
};

} // namespace fixtures
