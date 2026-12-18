// C++20 fixture header whose declarations hold string literals with brackets, parentheses, quotes, commas, and runs of
// spaces as class-type template arguments, and a UTF-8 character literal as a template argument: functions returning
// function pointers to such class template specializations, a parameter of such a type, default arguments that hold
// them, and an exception specification that holds one.

#pragma once

namespace fixtures {

/// @brief Fixed-size text usable as a template argument.
/// @tparam N The number of characters, including the terminating null.
template <decltype(sizeof(0)) N>
struct FixedText {
    /// @brief The characters, including the terminating null.
    char text[N];

    /// @brief Copies a string literal.
    /// @param s The string literal.
    constexpr FixedText(const char (&s)[N]) {
        for (decltype(sizeof(0)) i = 0; i < N; ++i) {
            text[i] = s[i];
        }
    }
};

/// @brief A box selected by text.
/// @tparam Text The text that selects the box.
template <FixedText Text>
struct TextBox {};

/// @brief A box selected by a UTF-8 character.
/// @tparam C The UTF-8 character that selects the box.
template <char8_t C>
struct Utf8LiteralBox {};

/// @brief Returns the handler for an identifier, boxed by text that holds a closing parenthesis.
/// @param id The identifier.
/// @return The handler.
TextBox<"a)b"> (*text_close_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by text that holds a quote and an opening parenthesis.
/// @param id The identifier.
/// @return The handler.
TextBox<"x\"(y"> (*text_escaped_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by text that holds a comma.
/// @param id The identifier.
/// @return The handler.
TextBox<","> (*text_comma_handler(int id))(double);

/// @brief Returns the handler for an identifier, boxed by a UTF-8 opening parenthesis.
/// @param id The identifier.
/// @return The handler.
Utf8LiteralBox<u8'('> (*utf8_open_handler(int id))(double);

/// @brief Takes a callback that returns a box for text that holds a closing parenthesis.
/// @param callback The callback.
void text_take(TextBox<"a)b"> (*callback)(int));

/// @brief Configures the text boxes with default arguments that hold string template arguments.
/// @param box The box for text that holds a closing parenthesis.
/// @param comma The box for text that holds a comma.
void text_defaults(TextBox<"a)b"> box = TextBox<"a)b">{}, TextBox<","> comma = TextBox<",">{});

/// @brief Checks the text boxes, with an exception specification that holds text with two spaces in a row.
void text_spaced_check() noexcept(sizeof(TextBox<"a  b">) > 0);

} // namespace fixtures
