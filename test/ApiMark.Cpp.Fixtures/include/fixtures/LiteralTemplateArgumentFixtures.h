// Fixture header whose declarations hold character and string literals with brackets, parentheses, quotes, and
// commas inside template arguments, decltype operands, exception specifications, and default arguments: functions
// returning function pointers to such class template specializations, parameters of such types, a member pointer
// into one, a trailing return, conversion functions to them, fields and a variable of such declarator types, and
// explicit specializations named by such literals.

#pragma once

namespace fixtures {

/// @brief A box selected by a character.
/// @tparam C The character that selects the box.
template <char C>
struct LiteralBox {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);
};

/// @brief A box selected by a wide character.
/// @tparam C The wide character that selects the box.
template <wchar_t C>
struct WideLiteralBox {};

/// @brief A box selected by a UTF-16 character.
/// @tparam C The UTF-16 character that selects the box.
template <char16_t C>
struct Utf16LiteralBox {};

/// @brief A box selected by a UTF-32 character.
/// @tparam C The UTF-32 character that selects the box.
template <char32_t C>
struct Utf32LiteralBox {};

/// @brief The box for the greater-than character.
template <>
struct LiteralBox<'>'> {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);
};

/// @brief The box for the closing parenthesis.
template <>
struct LiteralBox<')'> {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);
};

/// @brief Returns the handler for an identifier, boxed by an opening parenthesis.
/// @param id The identifier.
/// @return The handler.
LiteralBox<'('> (*literal_open_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a closing parenthesis.
/// @param id The identifier.
/// @return The handler.
LiteralBox<')'> (*literal_close_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a less-than character.
/// @param id The identifier.
/// @return The handler.
LiteralBox<'<'> (*literal_less_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a greater-than character.
/// @param id The identifier.
/// @return The handler.
LiteralBox<'>'> (*literal_greater_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a comma.
/// @param id The identifier.
/// @return The handler.
LiteralBox<','> (*literal_comma_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a single quote.
/// @param id The identifier.
/// @return The handler.
LiteralBox<'\''> (*literal_quote_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a backslash.
/// @param id The identifier.
/// @return The handler.
LiteralBox<'\\'> (*literal_backslash_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a wide opening parenthesis.
/// @param id The identifier.
/// @return The handler.
WideLiteralBox<L'('> (*literal_wide_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a UTF-16 opening parenthesis.
/// @param id The identifier.
/// @return The handler.
Utf16LiteralBox<u'('> (*literal_utf16_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a UTF-32 closing parenthesis.
/// @param id The identifier.
/// @return The handler.
Utf32LiteralBox<U')'> (*literal_utf32_handler(int id))(double);

/// @brief Takes a callback that returns a box for an opening parenthesis.
/// @param callback The callback.
void literal_take_open(LiteralBox<'('> (*callback)(int));

/// @brief Takes a row of boxes for a closing parenthesis.
/// @param row The row.
void literal_take_row(LiteralBox<')'> (&row)[3]);

/// @brief Takes a character of the type of a closing-parenthesis literal.
/// @param c The character.
void literal_take_char(decltype(')') c);

/// @brief Takes text of the type of a string literal that holds a closing parenthesis.
/// @param text The text.
void literal_take_text(decltype("a)b") text);

/// @brief Returns the member function of the box for an opening parenthesis.
/// @return The member function.
void (LiteralBox<'('>::*literal_method())(int);

/// @brief Returns the handler for an identifier, declared with a trailing return type.
/// @param id The identifier.
/// @return The handler.
auto literal_trailing(int id) -> LiteralBox<'('> (*)(int);

/// @brief Flushes the boxes; does not throw when the box for a closing parenthesis has a size.
void literal_flush() noexcept(sizeof(LiteralBox<')'>) > 0);

/// @brief Configures the boxes with default arguments that hold literals.
/// @param box The box for an opening parenthesis.
/// @param greater The box for a greater-than character.
/// @param text Text holding a closing parenthesis.
/// @param open An opening parenthesis.
/// @param close A closing parenthesis.
/// @param less A less-than character.
/// @param more A greater-than character.
/// @param comma Text holding a comma.
/// @param raw Raw text holding a closing parenthesis and a quote.
void literal_defaults(LiteralBox<'('> box = LiteralBox<'('>{}, LiteralBox<'>'> greater = LiteralBox<'>'>{},
                      const char *text = "a)b", char open = '(', char close = ')', char less = '<', char more = '>',
                      const char *comma = ",", const char *raw = R"x(q)")x");

/// @brief Hands out boxes.
class LiteralWidget {
public:
    /// @brief The handler that returns a box for an opening parenthesis.
    LiteralBox<'('> (*open_field)(int);

    /// @brief The rows of boxes for a closing parenthesis.
    LiteralBox<')'> (*rows)[2];

    /// @brief Converts the widget to the box for an opening parenthesis.
    /// @return The box.
    explicit operator LiteralBox<'('>() const;

    /// @brief Converts the widget to the box for a less-than character.
    /// @return The box.
    operator LiteralBox<'<'>() const;

    /// @brief Returns the handler for an identifier.
    /// @param id The identifier.
    /// @return The handler.
    LiteralBox<')'> (*handler(int id) const noexcept)(int);
};

/// @brief The shared handler that returns a box for a closing parenthesis.
inline LiteralBox<')'> (*literal_callback)(int) = nullptr;

} // namespace fixtures
