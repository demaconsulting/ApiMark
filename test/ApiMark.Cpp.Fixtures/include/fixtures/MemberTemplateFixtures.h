// Fixture header that declares member function templates, a constructor template, a protected
// member template, a using-declaration that names a base member template, and a function template
// documented by its brief alone, with neither its parameter nor its template parameters described.
// The inline function at the end instantiates the templates, so clang lists instantiations after each
// templated member (older clang versions do not mark them as instantiations).

#pragma once

namespace fixtures {

/// @brief A widget with member function templates.
class TemplateMemberWidget {
public:
    /// @brief Creates a widget from a value of any type.
    /// @tparam U The source type.
    /// @param value The value.
    template <typename U>
    explicit TemplateMemberWidget(U value);

    /// @brief Converts the value.
    /// @tparam T The target type.
    /// @return The converted value.
    template <typename T>
    T as() const;

    /// @brief Makes a value.
    /// @tparam T The value type.
    /// @param seed The seed.
    /// @return The value.
    template <typename T, int N = 2>
    static T make(T seed);

protected:
    /// @brief Converts the value for derived classes.
    /// @tparam T The target type.
    /// @return The converted value.
    template <typename T>
    T protected_as() const;
};

/// @brief Exposes the conversion of a privately inherited widget.
class TemplateMemberDerived : private TemplateMemberWidget {
public:
    /// @brief Converts the value, exposed from the base class.
    using TemplateMemberWidget::as;
};

/// @brief Converts a value to another type.
template <typename T, typename U>
T convert_value(U value);

/// @brief Uses the member function templates, so clang instantiates them.
inline void use_template_member_widget()
{
    TemplateMemberWidget widget(1);
    (void)widget.as<int>();
    (void)TemplateMemberWidget::make<long>(1L);
}

} // namespace fixtures
