// Fixture header that declares enums, typedef and using aliases (including an alias template), and
// anonymous union and struct members inside a class body, with public, protected, and private access.

#pragma once

namespace fixtures {

/// @brief A value that holds an integer or a double.
struct ScopedValue {
    /// @brief The kinds of value.
    enum class Kind {
        /// @brief An integer.
        Integer,
        /// @brief A double.
        Double,
    };

    /// @brief The size type.
    using size_type = unsigned long;

    /// @brief The integer type.
    typedef int int_type;

    /// @brief A pair of values of one type.
    /// @tparam T The type of both pair elements.
    template <typename T>
    using pair_type = T[2];

    /// @brief The kind of the stored value.
    Kind kind;

    union {
        /// @brief The integer value.
        int i;
        /// @brief The double value.
        double d;
    };

    /// @brief A field whose type is an unnamed struct.
    struct {
        /// @brief The coordinate.
        int x;
    } named;

protected:
    /// @brief A protected enum.
    enum class Hidden {
        /// @brief The only value.
        Only,
    };

    /// @brief A protected typedef.
    typedef long protected_type;

private:
    struct {
        /// @brief A private member of an anonymous struct.
        int hidden;
    };
};

} // namespace fixtures
