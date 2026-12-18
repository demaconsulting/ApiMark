// Fixture header whose constructors and conversion functions are declared with and without the
// explicit specifier: after constexpr and before it, after a macro and an attribute, with a comment
// in between, deleted, virtual, as templates, and inherited with a using-declaration, and with the
// word explicit only inside a comment (which must not count).

#pragma once

/// Expands to the inline specifier, so a declaration can start with a macro.
#define FIXTURES_INLINE inline

namespace fixtures {

/// @brief A widget with explicit and implicit constructors and conversions.
class ExplicitWidget {
public:
    /// @brief Creates a widget from an integer.
    /// @param value The value.
    explicit ExplicitWidget(int value);

    /// @brief Creates a widget from a floating-point value, implicitly.
    /// @param value The value.
    ExplicitWidget(double value);

    /// @brief Creates a widget from a character at compile time.
    /// @param c The character.
    constexpr explicit ExplicitWidget(char c) : value_(c) {}

    /// @brief Creates a widget from a flag at compile time.
    /// @param flag The flag.
    explicit constexpr ExplicitWidget(bool flag) : value_(flag ? 1 : 0) {}

    // A comment between the start of a declaration and its name hides the doc comment above it: clang
    // attaches no comment to this constructor, so it has no description (a documented limitation)
    /// @brief Creates a widget from a short value.
    /// @param s The value.
    explicit /* note */ ExplicitWidget(short s);

    /// @brief Creates a widget from a long value, declared after a macro.
    /// @param value The value.
    FIXTURES_INLINE explicit ExplicitWidget(long value);

    // The comment before the name hides the doc comment above it, as for the short constructor
    /// @brief Creates a widget from an unsigned value, implicitly.
    /// @param value The value.
    inline /* not explicit */ ExplicitWidget(unsigned value);

    /// @brief Forbids creating a widget from a float.
    explicit ExplicitWidget(float) = delete;

    /// @brief Creates a widget from a pointer of any type.
    /// @tparam T The pointed-to type.
    /// @param pointer The pointer.
    template <typename T>
    explicit ExplicitWidget(T *pointer);

    /// @brief Returns whether the widget holds a value.
    /// @return True when it holds a value.
    [[nodiscard]] explicit operator bool() const;

    /// @brief Returns the value, implicitly.
    /// @return The value.
    operator int() const;

    /// @brief Returns the value as a long number.
    /// @return The value.
    virtual explicit operator long() const;

    /// @brief Returns the value as a pointer of any type.
    /// @tparam T The pointed-to type.
    /// @return The pointer.
    template <typename T>
    explicit operator T *() const;

    /// @brief Destroys the widget.
    virtual ~ExplicitWidget();

private:
    int value_;
};

/// @brief A widget that inherits the constructors of ExplicitWidget.
class ExplicitDerived : public ExplicitWidget {
public:
    using ExplicitWidget::ExplicitWidget;
};

} // namespace fixtures
