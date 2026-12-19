// Fixture header for type spellings that must not depend on the machine or the clang version: lambda-typed
// variables, unnamed types, member pointers in every scope, the global namespace, and a namespace named global.

#pragma once

/// @brief A function in the global namespace, declared with C linkage.
/// @param x The value.
/// @return The same value.
extern "C" int spelling_c_api(int x);

/// @brief A function in the global namespace.
void spelling_global_function();

/// @brief A class in the global namespace, with the same name as a class of the namespace named global.
struct Widget {};

/// @brief A namespace named global, which is not the global namespace.
namespace global {
/// @brief A function in the namespace named global.
void in_namespace_global();

/// @brief A class in the namespace named global, with the same name as a class of the global namespace.
struct Widget {};

/// @brief A function that names the class unqualified, which C++ finds in this namespace, not the global one.
/// @param widget The widget.
void f(Widget* widget);
} // namespace global

namespace fixtures::spelling {

/// @brief A class whose members are reached through member pointers.
struct Thing {
    /// @brief A value.
    int value;
};

/// @brief A lambda held in an inline variable.
inline auto on_event = [](int x) { return x; };

/// @brief A lambda held in a constexpr variable.
constexpr auto square = [](int x) { return x * x; };

/// @brief Declares member pointers to itself, a nested class, and another class.
struct Statics {
    /// @brief A pointer to an int member of this class.
    int Statics::*self_member;

    /// @brief A pointer to an int member of this class, written fully qualified.
    int fixtures::spelling::Statics::*qualified_member;

    /// @brief A pointer to an int member of this class, written with a global qualifier.
    int ::fixtures::spelling::Statics::*rooted_member;

    /// @brief A pointer to an int member of another class.
    int Thing::*thing_member;

    /// @brief A pointer to a const member function of this class.
    using Method = void (Statics::*)() const;

    /// @brief A nested class.
    struct Inner {
        /// @brief A pointer to an int member of the nested class.
        int Inner::*inner_member;
    };

    // A field of an unnamed struct type, whose type clang names after the header path
    struct {
        /// @brief The value.
        int a;
    } unnamed_field;

    /// @brief A lambda held in a static data member.
    static inline auto callback = [](int x) { return x + 1; };
};

/// @brief Applies a member pointer.
/// @param member The member to read.
/// @return The value of the member.
int apply(int Statics::*member);

/// @brief A class template that points to its own members.
/// @tparam T The value type.
template <typename T>
struct Box {
    /// @brief A pointer to a member of the template.
    T Box::*box_member;
};

/// @brief An inline namespace, left out of member-pointer classes by some clang versions.
inline namespace v1 {
/// @brief A class in an inline namespace.
struct Versioned {
    /// @brief A pointer to a member of the class.
    int Versioned::*versioned_member;
};
} // namespace v1

} // namespace fixtures::spelling
