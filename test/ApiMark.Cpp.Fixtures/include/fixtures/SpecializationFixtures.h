// Fixture header that declares a class template with explicit and partial specializations, an
// explicit instantiation (which is not documented), and a derived class that brings base members
// into its public interface with using-declarations.

#pragma once

namespace fixtures {

/// @brief Describes a type.
/// @tparam T The described type.
template <typename T>
struct traits {
    /// @brief Whether the type is an integer.
    static constexpr bool is_integer = false;
};

/// @brief Describes int.
template <>
struct traits<int> {
    /// @brief Whether the type is an integer.
    static constexpr bool is_integer = true;
};

/// @brief Describes pointer types.
/// @tparam T The pointed-to type.
template <typename T>
struct traits<T *> {
    /// @brief Whether the type is a pointer.
    static constexpr bool is_pointer = true;
};

/// @brief Describes the traits of int, a nested template argument.
template <>
struct traits<traits<int>> {
    /// @brief Whether the type is a traits type.
    static constexpr bool is_traits = true;
};

template struct traits<long>;

/// @brief A base class whose members a derived class exposes.
class UsingBase {
public:
    /// @brief Runs a number of times.
    /// @param count The number of runs.
    void run(int count);

    /// @brief Runs once.
    void run();

    /// @brief The stored value.
    int value;
};

/// @brief A derived class that exposes base members through using-declarations.
class UsingDerived : private UsingBase {
public:
    /// @brief Runs, exposed from the base class.
    using UsingBase::run;

    using UsingBase::value;
};

} // namespace fixtures
