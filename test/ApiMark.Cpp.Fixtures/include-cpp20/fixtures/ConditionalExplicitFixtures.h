// C++20 fixture header whose constructors and conversion functions use the conditional explicit
// specifier explicit(expression): constant conditions, one after a comment, conditions with nested
// parentheses and a string literal, a condition on a constructor template, one written over two lines,
// one whose lines hold a line comment, and an attribute whose argument mentions explicit (which must
// not count).

#pragma once

namespace fixtures {

/// @brief A box whose constructors are explicit for some held types.
/// @tparam T The held type.
template <typename T>
class ConditionalBox {
public:
    /// @brief Creates a box from a value; explicit for types wider than four bytes.
    /// @param value The value.
    explicit(sizeof(T) > 4) ConditionalBox(T value);

    /// @brief Creates a box from text.
    /// @param text The text.
    explicit(true) ConditionalBox(const char *text);

    /// @brief Creates a box from a long value, implicitly.
    /// @param value The value.
    explicit(false) ConditionalBox(long value);

    // A comment between the start of a declaration and its name hides the doc comment above it: clang
    // attaches no comment to this constructor, so it has no description (a documented limitation)
    /// @brief Creates a box from a short value, implicitly; a comment precedes the condition.
    /// @param s The value.
    explicit /* c */ (false) ConditionalBox(short s);

    /// @brief Creates a box from a value of another type; explicit when the sizes differ.
    /// @tparam U The source type.
    /// @param value The value.
    /// @param tag A tag.
    template <typename U>
    explicit(sizeof(U) != sizeof(T)) ConditionalBox(U value, int tag);

    /// @brief Creates a box from two values; explicit for mid-sized types.
    /// @param a The first value.
    /// @param b The second value.
    explicit(sizeof(T) > 2 &&
             sizeof(T) < 16) ConditionalBox(T a, T b);

    /// @brief Creates a box from three values; explicit for wide types.
    /// @param a The first value.
    /// @param b The second value.
    /// @param c The third value.
    explicit(sizeof(T) > 8 // wide types
             || sizeof(T) == 0) ConditionalBox(T a, T b, T c);

    /// @brief Creates a box from a character; explicit unless a one-byte string literal fits.
    /// @param c The character.
    explicit((sizeof(")") == 2)) ConditionalBox(char c);

    /// @brief Returns whether the box holds a value; explicit for four-byte types.
    /// @return True when it holds a value.
    explicit(sizeof(T) == 4) operator bool() const;

    /// @brief Returns the value as a long number, implicitly.
    /// @return The value.
    [[nodiscard("explicit is not needed")]] operator long() const;
};

} // namespace fixtures
