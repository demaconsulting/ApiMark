#pragma once

#include <cstddef>

/// @brief Types whose declaration lines are shown as written in the header.
namespace fixtures::declarations {

/// @brief A point with public coordinates.
struct Point {
    /// @brief The horizontal coordinate.
    int x;

    /// @brief The vertical coordinate.
    int y;
};

/// @brief A value that is either an integer or a real number.
union Value {
    /// @brief The integer view of the value.
    int i;

    /// @brief The real view of the value.
    float f;
};

/// @brief A fixed-size array.
/// @tparam T The element type.
/// @tparam N The number of elements.
template <typename T, std::size_t N = 4>
class Array {
public:
    /// @brief Returns the number of elements.
    std::size_t size() const;

    /// @brief A node of the array, keyed by a key type.
    /// @tparam K The key type.
    template <typename K>
    struct Node {
        /// @brief The key of the node.
        K key;
    };
};

/// @brief A widget with nested types.
class Widget {
public:
    /// @brief A record nested in the widget.
    struct Inner {
        /// @brief The inner value.
        int z;
    };

    /// @brief The kind of a widget.
    enum class Kind : char {
        /// @brief The first kind.
        First = 'a',
        /// @brief The second kind.
        Second,
    };
};

/// @brief A widget that cannot be derived from.
class Derived final : public Widget {};

/// @brief A base of the curiously recurring template pattern.
/// @tparam D The derived class.
template <typename D>
struct Base {};

/// @brief A class whose base is written without an access specifier.
struct Crtp : Base<Crtp> {};

/// @brief A class with a private and a protected virtual base.
struct Mixed : private Point, protected virtual Widget {};

/// @brief A class that derives from each of its template arguments.
/// @tparam Bs The base classes.
template <typename... Bs>
struct Pack : Bs... {};

/// @brief A record with a member class template.
struct Outer {
    /// @brief The member class template.
    /// @tparam T The argument type.
    template <typename T>
    struct In {};

    /// @brief The member class template for int.
    template <>
    struct In<int> {
        /// @brief The value.
        int v;
    };
};

/// @brief A scoped mode with a fixed underlying type.
enum class Mode : unsigned char {
    /// @brief The mode is off.
    Off,
    /// @brief The mode is on.
    On = 0x10,
};

/// @brief Unscoped flags with a fixed underlying type.
enum Flags : unsigned {
    /// @brief The first flag.
    F1 = 1u << 0,
    /// @brief The second flag.
    F2 = 1u << 1,
};

/// @brief An unscoped color without a fixed underlying type.
enum Color {
    /// @brief The red color.
    Red = 1,
    /// @brief The green color.
    Green,
};

/// @brief A level declared with enum struct.
enum struct Level : short {
    /// @brief The lowest level.
    Low = -1,
};

/// @brief A scoped phase without a written underlying type.
enum class Phase {
    /// @brief The first phase.
    Start,
};

/// @brief The first version of the API.
inline namespace v1 {

/// @brief Returns the version of the API.
int version();

} // namespace v1

} // namespace fixtures::declarations
