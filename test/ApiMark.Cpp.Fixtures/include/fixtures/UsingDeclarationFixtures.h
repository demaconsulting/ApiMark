// Fixture header that declares using-declarations which name base types and inherit base
// constructors, and using-declarations in a class template that name members of a dependent base.
// The inline function at the end uses the inherited constructors, so clang declares them in the
// derived class.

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

protected:
    /// @brief Creates a base from a name, for derived classes.
    /// @param name The name.
    UsingTypeBase(const char* name);
};

/// @brief A derived class that brings in the base types and constructors.
struct UsingTypeDerived : UsingTypeBase {
    /// @brief The value type, exposed from the base class.
    using UsingTypeBase::value_type;

    using UsingTypeBase::node;

    /// @brief The kinds, exposed from the base class.
    using UsingTypeBase::kind;

    /// @brief The size type, exposed from the base class.
    using UsingTypeBase::size_type;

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
