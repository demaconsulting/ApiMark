// Fixture header that declares functions and members whose return types are written with declarators
// around the name: functions returning function pointers, member-function pointers (including one into a class
// template specialization whose argument is a parenthesized comparison), array references, and
// pointers to functions returning function pointers; a trailing return type; and members with cv, ref, and
// exception-specification qualifiers, override and final specifiers, pure and deleted specifiers, and a
// conversion function.

#pragma once

namespace fixtures {

/// @brief The class a returned member-function pointer points into.
struct DeclaratorReturnTarget {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);
};

/// @brief Returns the handler for an identifier.
/// @param id The identifier.
/// @return The handler.
void (*declarator_handler(int id))(int);

/// @brief Returns the member function that handles values.
/// @return The member function.
void (DeclaratorReturnTarget::*declarator_method())(int);

/// @brief Returns a row of three values.
/// @return The row.
int (&declarator_row())[3];

/// @brief Returns a factory that makes handlers.
/// @param kind The kind of factory.
/// @return The factory.
void (*(*declarator_factory(int kind))(double))(char);

/// @brief A class template a returned member-function pointer points into, chosen by a comparison.
/// @tparam Flag The flag that selects the box.
template <bool Flag>
struct DeclaratorReturnBox {
    /// @brief Handles a value.
    /// @param value The value to handle.
    void handle(int value);
};

/// @brief Returns the member function of the box that a parenthesized comparison selects.
/// @return The member function.
void (DeclaratorReturnBox<(1 > 2)>::*declarator_box_method())(int);

/// @brief Returns the handler for an identifier, declared with a trailing return type.
/// @param id The identifier.
/// @return The handler.
auto declarator_trailing(int id) -> void (*)(int);

/// @brief Hands out handlers.
class DeclaratorReturnWidget {
public:
    /// @brief Returns the handler for an identifier.
    /// @param id The identifier.
    /// @return The handler.
    void (*handler(int id) const noexcept)(int);

    /// @brief Returns the handler a derived class chooses.
    /// @param id The identifier.
    /// @return The handler.
    virtual void (*virtual_handler(int id) const)(int) = 0;

    /// @brief Returns a value a derived class chooses.
    /// @return The value.
    virtual int value() const;

    /// @brief A handler lookup that cannot be called.
    /// @param id The identifier.
    /// @return The handler.
    void (*deleted_handler(int id))(int) = delete;

    /// @brief Returns the handler for an identifier, declared with a trailing return type.
    /// @param id The identifier.
    /// @return The handler.
    auto trailing_handler(int id) const -> void (*)(int);

    /// @brief Returns the row of a temporary widget.
    /// @return The row.
    int (&row() &&)[3];

    /// @brief Returns the shared handler for an identifier.
    /// @param id The identifier.
    /// @return The handler.
    static void (*static_handler(int id = 4))(int);

    /// @brief Returns the handler for an identifier when the widget is called.
    /// @param id The identifier.
    /// @return The handler.
    void (*operator()(int id))(int);

    /// @brief Tells whether the widget has handlers.
    /// @return True when the widget has handlers.
    operator bool() const noexcept;

    /// @brief Flushes the widget.
    void flush() noexcept(sizeof(int) == 4);
};

/// @brief Hands out handlers for a derived widget.
class DeclaratorReturnDerived : public DeclaratorReturnWidget {
public:
    /// @brief Returns the handler the derived widget chooses.
    /// @param id The identifier.
    /// @return The handler.
    void (*virtual_handler(int id) const)(int) override;

    /// @brief Returns the value the derived widget chooses.
    /// @return The value.
    int value() const final;
};

} // namespace fixtures
