// Fixture header that declares using-declarations which name the types, a member template, and the
// constructors of a base declared in UsingDeclarationBaseFixtures.h, and using-declarations in class
// templates that name members of a dependent base, one of them a pack expansion and one a conversion
// operator whose type is qualified.
// The inline function at the end uses the inherited constructors, so clang declares them in the
// derived class.

#pragma once

#include "UsingDeclarationBaseFixtures.h"

namespace fixtures {

/// @brief A derived class that brings in the base types and constructors.
struct UsingTypeDerived : UsingTypeBase {
    /// @brief The value type, exposed from the base class.
    using UsingTypeBase::value_type;

    using UsingTypeBase::node;

    /// @brief The kinds, exposed from the base class.
    using UsingTypeBase::kind;

    /// @brief The size type, exposed from the base class.
    using UsingTypeBase::size_type;

    /// @brief Converts the derived object, exposed from the base class.
    using UsingTypeBase::convert;

    /// @brief Inherits the constructors of the base class.
    using UsingTypeBase::UsingTypeBase;

    /// @brief Creates a derived object from two values, hiding the inherited constructor.
    /// @param a The first value.
    /// @param b The second value.
    UsingTypeDerived(int a, double b);
};

/// @brief A base class template.
/// @tparam T The value type.
template <typename T>
struct DependentBase {
    /// @brief The value type.
    using value_type = T;

    /// @brief Runs the base.
    /// @param value The value.
    void run(T value);

    /// @brief Creates a base from a value.
    /// @param value The value.
    DependentBase(T value);
};

/// @brief A class template that brings in members of a dependent base.
/// @tparam T The value type.
template <typename T>
struct DependentDerived : DependentBase<T> {
    /// @brief Runs the base, exposed from the dependent base.
    using DependentBase<T>::run;

    /// @brief The value type, exposed from the dependent base.
    using typename DependentBase<T>::value_type;

    /// @brief Inherits the constructors of the dependent base.
    using DependentBase<T>::DependentBase;
};

/// @brief A base class template that converts to a size.
/// @tparam T The value type.
template <typename T>
struct ConvertingBase {
    /// @brief Converts the base to its size.
    /// @return The size.
    operator UsingTypeBase::size_type() const;
};

/// @brief A class template that brings in the conversion of a dependent base.
/// @tparam T The value type.
template <typename T>
struct ConvertingDerived : ConvertingBase<T> {
    /// @brief Converts to a size, exposed from the dependent base.
    using ConvertingBase<T>::operator UsingTypeBase::size_type;
};

/// @brief Combines the call operators of its bases.
/// @tparam Ts The base types.
template <typename... Ts>
struct Overloaded : Ts... {
    /// @brief The call operators of every base.
    using Ts::operator()...;
};

/// @brief Uses the inherited constructors, so clang declares them in the derived class.
inline void use_using_type_derived()
{
    UsingTypeDerived fromValue(1);
    int value = 0;
    UsingTypeDerived fromPointer(&value);
    (void)fromValue;
    (void)fromPointer;
}

} // namespace fixtures
