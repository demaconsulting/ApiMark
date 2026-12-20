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

/// @brief A record whose member functions are shown as declared.
struct Defaults {
    /// @brief Creates a default record; implicitly constexpr, but not declared so.
    Defaults() = default;

    /// @brief Moves a record.
    Defaults(Defaults &&) noexcept = default;

    /// @brief Copy assignment is not allowed.
    Defaults &operator=(const Defaults &) = delete;

    /// @brief Returns the answer; the return type is deduced.
    /// @return The answer.
    auto deduced() const { return 42; }

    /// @brief Returns its argument; decltype(auto) keeps the reference.
    /// @param x The argument.
    /// @return The argument.
    decltype(auto) forward(int &x) const { return (x); }

    /// @brief Returns its argument as a constant reference.
    /// @param x The argument.
    /// @return The argument.
    const auto &first(const int &x) const { return x; }

    /// @brief Doubles a value at compile time.
    /// @param v The value.
    /// @return Twice the value.
    static constexpr int twice(int v) { return 2 * v; }

    /// @brief Counts the records.
    /// @return The count.
    inline int count() const;
};

/// @brief Returns the greater of two values.
/// @tparam T The value type.
/// @param a The first value.
/// @param b The second value.
/// @return The greater value.
template <typename T>
constexpr const T &max_of(const T &a, const T &b) noexcept { return a < b ? b : a; }

/// @brief Returns the greater of two integers.
/// @param a The first integer.
/// @param b The second integer.
/// @return The greater integer.
template <>
constexpr const int &max_of<int>(const int &a, const int &b) noexcept { return a < b ? b : a; }

/// @brief Returns the answer; the return type is deduced.
/// @return The answer.
inline auto deduced() { return 42; }

/// @brief Returns its argument; decltype(auto) keeps the reference.
/// @param x The argument.
/// @return The argument.
inline decltype(auto) forward_ref(int &x) { return (x); }

/// @brief The first version of the API.
inline namespace v1 {

/// @brief Returns the version of the API.
int version();

} // namespace v1

/// @brief A record whose data members are shown with their specifiers, attributes, and values as written.
struct Specifiers {
    /// @brief An inline static label.
    static inline int label = 1;

    /// @brief The largest value; implicitly inline, but not declared so.
    static constexpr int max_value = 100;

    /// @brief An approximation of pi.
    static constexpr double pi = 3.14159;

    /// @brief A mask written in hexadecimal.
    static constexpr unsigned mask = 0x10;

    /// @brief A computed constant, whose value is not shown.
    static constexpr int computed = 2 * 21;

    /// @brief A cache that const members may update.
    mutable int cache;

    /// @brief Three bits of flags.
    unsigned flags : 2 + 1;

    /// @brief A counter per thread.
    static thread_local int per_thread;

    /// @brief A member that may go unused.
    [[maybe_unused]] int spare;

    /// @brief Returns the value.
    /// @return The value.
    [[nodiscard]] int value() const noexcept;

    /// @brief Returns the value; the result must be used.
    /// @return The value.
    [[nodiscard("the value is the point")]] int checked() const;

    /// @brief Stops the program.
    [[noreturn]] void fail();

    /// @brief Returns the value the old way.
    /// @return The value.
    [[deprecated("use value")]] int legacy() const;

    /// @brief Returns the value the oldest way.
    /// @return The value.
    [[deprecated]] int oldest() const;
};

/// @brief A constant of a non-type template argument.
/// @tparam V The value.
template <int V>
struct Constant {
    /// @brief The value, of the type the argument has.
    static constexpr auto value = V;
};

/// @brief A record that is no longer supported.
struct [[deprecated("use Specifiers")]] Retired {};

/// @brief An unnamed record, named by a typedef, that is no longer supported.
typedef struct [[deprecated("use Point")]] {
    /// @brief The coordinate.
    int x;
} old_point_t;

/// @brief An approximation of e at namespace scope.
inline constexpr double e = 2.71828;

/// @brief A namespace-scope variable per thread.
inline thread_local int g_per_thread = 0;

/// @brief A namespace-scope variable that may go unused.
[[maybe_unused]] inline int g_spare = 0;

/// @brief Returns the answer; internal to each translation unit.
/// @return The answer.
static inline int internal_answer() { return 42; }

/// @brief Returns the answer, computed with a GNU attribute spelling.
/// @return The answer.
__attribute__((warn_unused_result)) int gnu_answer();

/// @brief Copies values; a angle <T> and a < b && c > d.
///
/// Use `std::vector<int> &v` for *many* values.
///
/// # Not a heading
///
/// <h2>Raw</h2> heading tag.
///
/// @param[in] source The source.
/// @param[out] target The target.
/// @param[in,out] state The state.
/// @code
/// copy_values(a, b, c);
/// @endcode
/// Or in Python:
/// @code{.py}
/// copy_values(a, b, c)
/// @endcode
void copy_values(const int *source, int *target, int *state);

/// @brief Draws with \link Specifiers the specifiers\endlink.
void draw();

} // namespace fixtures::declarations
