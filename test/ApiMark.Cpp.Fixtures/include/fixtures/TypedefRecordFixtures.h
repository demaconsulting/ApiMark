// Fixture header that names unnamed records and an unnamed enum with typedef, as C headers do, at
// namespace scope and inside a class, and declares a typedef that names a record together with a
// pointer to it.

#pragma once

namespace fixtures {

/// @brief A point in the plane.
typedef struct {
    /// @brief The horizontal coordinate.
    int x;

    /// @brief The vertical coordinate.
    int y;
} point_t;

/// @brief A number stored as an integer or a float.
typedef union {
    /// @brief The integer value.
    int i;

    /// @brief The floating-point value.
    float f;
} number_t;

/// @brief The power modes.
typedef enum {
    /// @brief The device is on.
    power_on,

    /// @brief The device is off.
    power_off,
} power_mode_t;

/// @brief A record named together with a pointer to it.
typedef struct {
    /// @brief The count.
    int c;
} multi_t, *multi_ptr_t;

/// @brief Hosts a typedef-named record.
struct TypedefRecordHost {
    /// @brief A cell of the host.
    typedef struct {
        /// @brief The cell value.
        int a;
    } cell_t;

    /// @brief The cell kinds of the host.
    typedef enum {
        /// @brief An empty cell.
        cell_empty,
    } cell_kind_t;
};

} // namespace fixtures
