// Fixture header whose declarations hold comparison and shift expressions inside template arguments: parenthesized
// comparisons such as (1 > 2), unparenthesized less-than, shift, and less-or-equal comparisons such as 1 < 2, and
// greater-than comparisons inside array bounds and braces such as int[N > 1 ? 1 : 2]. It declares fields and a
// variable of array types, function pointers, functions returning array references, function pointers, and a member
// pointer of such types, default arguments holding comparisons, and explicit and partial class and variable
// specializations named by such types, some with spaces written around a template-id's angle brackets.

#pragma once

namespace fixtures {

/// @brief A box selected by a flag.
/// @tparam Flag The flag that selects the box.
template <bool Flag>
struct ComparisonBox {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);
};

/// @brief A box selected by a number.
/// @tparam N The number that selects the box.
template <int N>
struct ComparisonNumberBox {};

/// @brief A box selected by a type.
/// @tparam T The type that selects the box.
template <class T>
struct ComparisonTypeBox {};

/// @brief A box selected by a type and a flag.
/// @tparam T The type that selects the box.
/// @tparam Flag The flag that selects the box.
template <class T, bool Flag>
struct ComparisonPairBox {};

/// @brief The number of bits a comparison box is shifted by.
inline constexpr int comparison_shift = 8;

/// @brief The low bound of a comparison.
inline constexpr int comparison_low = 1;

/// @brief The high bound of a comparison.
inline constexpr int comparison_high = 2;

/// @brief Holds rows of boxes selected by comparisons.
struct ComparisonHolder {
    /// @brief The row of boxes selected by a greater-than comparison.
    ComparisonBox<(1 > 2)> greater_row[2];

    /// @brief The row of boxes selected by a less-than comparison.
    ComparisonBox<(1 < 2)> less_row[2];

    /// @brief The row of boxes selected by a shift.
    ComparisonNumberBox<(comparison_shift >> 1)> shift_row[2];

    /// @brief The row of boxes selected by a type and a greater-than comparison.
    ComparisonPairBox<int, (3 > 2)> pair_row[2];

    /// @brief The row of boxes selected by a nested box.
    ComparisonTypeBox<ComparisonBox<(1 > 2)>> nested_row[2];

    /// @brief The row of boxes selected by an unparenthesized less-than comparison.
    ComparisonBox<1 < 2> unparenthesized_row[2];

    /// @brief The row of boxes selected by an unparenthesized shift.
    ComparisonNumberBox<1 << 2> shifted_row[2];

    /// @brief The row of boxes selected by a less-or-equal comparison.
    ComparisonBox<comparison_low <= comparison_high> less_equal_row[2];

    /// @brief The callback that returns a box selected by a greater-than comparison.
    ComparisonBox<(1 > 2)> (*greater_callback)(int);

    /// @brief The callback that returns a box selected by a less-than comparison.
    ComparisonBox<(1 < 2)> (*less_callback)(int);

    /// @brief Takes a callback that returns a box selected by a greater-than comparison.
    /// @param callback The callback.
    void take_greater(ComparisonBox<(1 > 2)> (*callback)(int));

    /// @brief Takes a row of boxes selected by a less-than comparison.
    /// @param row The row.
    void take_less_row(ComparisonBox<(1 < 2)> (&row)[2]);

    /// @brief Takes a callback that returns a box selected by an unparenthesized less-than comparison.
    /// @param callback The callback.
    void take_unparenthesized(ComparisonBox<1 < 2> (*callback)(int));

    /// @brief Configures the holder with default arguments that hold comparisons.
    /// @param less Whether the low bound is less than the high bound.
    /// @param greater Whether the low bound is greater than the high bound.
    void configure(bool less = (comparison_low < comparison_high), bool greater = (comparison_low > comparison_high));
};

/// @brief Returns the row of boxes selected by a greater-than comparison.
/// @return The row.
ComparisonBox<(1 > 2)> (&comparison_row())[2];

/// @brief Returns the handler for an identifier, boxed by a less-than comparison.
/// @param id The identifier.
/// @return The handler.
ComparisonBox<(1 < 2)> (*comparison_less_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by an unparenthesized less-than comparison.
/// @param id The identifier.
/// @return The handler.
ComparisonBox<1 < 2> (*comparison_unparenthesized_handler(int id))(double);

/// @brief Takes a callback and a count chosen by a comparison.
/// @param callback The callback.
/// @param count The count.
void comparison_take(ComparisonBox<(1 > 2)> (*callback)(int), int count = (comparison_low < comparison_high) ? 1 : 2);

/// @brief The shared row of boxes selected by a greater-than comparison.
inline ComparisonBox<(1 > 2)> comparison_values[2] = {};

/// @brief Holds boxes whose array bounds compare a number.
/// @tparam N The number the bounds compare.
template <int N>
struct ComparisonBounds {
    /// @brief The row of boxes whose bound holds a greater-than comparison.
    ComparisonTypeBox<int[N > 1 ? 1 : 2]> greater_row[2];

    /// @brief The row of boxes whose bound holds a less-than comparison.
    ComparisonTypeBox<int[N < 2 ? 1 : 2]> less_row[2];

    /// @brief The callback that returns a box whose bound holds a less-than comparison.
    ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*less_callback)(int);

    /// @brief Takes a callback that returns a box whose bound holds a less-than comparison.
    /// @param callback The callback.
    void take_less(ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*callback)(int));

    /// @brief Returns the handler for an identifier, boxed by an unparenthesized less-than comparison.
    /// @param id The identifier.
    /// @return The handler.
    ComparisonBox<N < 2> (*less_handler(int id))(double);

    /// @brief Returns a member function of the box whose bound holds a greater-than comparison.
    /// @return The member function.
    void (ComparisonTypeBox<int[N > 1 ? 1 : 2]>::*greater_method())(int);
};

/// @brief Selects a type.
/// @tparam T The type to select.
template <class T>
struct ComparisonSelector {};

/// @brief The selector for a box whose bound holds a greater-than comparison.
template <>
struct ComparisonSelector<ComparisonTypeBox<int[2 > 1]>> {};

/// @brief The selector for a box whose braced flag holds a greater-than comparison.
template <>
struct ComparisonSelector<ComparisonBox<bool{2 > 1}>> {};

/// @brief The selector for a box selected by a parenthesized greater-than comparison.
template <>
struct ComparisonSelector<ComparisonBox<(1 > 2)>> {};

/// @brief The selector for a box selected by an unparenthesized shift.
template <>
struct ComparisonSelector<ComparisonNumberBox<1 << 2>> {};

/// @brief The selector for a box selected by a type, written with spaces around the box's angle brackets.
template <>
struct ComparisonSelector<ComparisonTypeBox < int > > {};

/// @brief The selector for a box selected by a pointer type, written with spaces around the box's angle brackets.
/// @tparam T The type the pointer points to.
template <class T>
struct ComparisonSelector<ComparisonTypeBox < T * > > {};

/// @brief Whether a type is selected.
/// @tparam T The type.
template <class T>
inline constexpr bool comparison_selected = false;

/// @brief Whether a box selected by a parenthesized greater-than comparison is selected.
template <>
inline constexpr bool comparison_selected<ComparisonBox<(1 > 2)>> = true;

/// @brief Whether a box selected by a type, written with spaces around the box's angle brackets, is selected.
template <>
inline constexpr bool comparison_selected<ComparisonTypeBox < int > > = true;

/// @brief Whether a box selected by a pointer type, written with spaces around the box's angle brackets, is selected.
/// @tparam T The type the pointer points to.
template <class T>
inline constexpr bool comparison_selected<ComparisonTypeBox < T * > > = true;

} // namespace fixtures
