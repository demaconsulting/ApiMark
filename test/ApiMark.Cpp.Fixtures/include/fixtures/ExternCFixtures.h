// cspell:ignore cplusplus
// Fixture header that declares functions and a record inside extern "C" and extern "C++" linkage
// blocks, including a nested block and a brace-less linkage specification. Members of a linkage
// block belong to the enclosing namespace.

#pragma once

#ifdef __cplusplus
extern "C" {
#endif

/// @brief Initializes the device.
/// @return Zero on success.
int device_init(void);

#ifdef __cplusplus
}
#endif

namespace fixtures {

extern "C" {

/// @brief A plain C record declared inside an extern "C" block.
struct CLinkageRecord {
    /// @brief The record identifier.
    int id;
};

extern "C++" {

/// @brief A C++ function in an extern "C++" block nested in an extern "C" block.
/// @return The answer.
int cpp_inside();

} // extern "C++"

} // extern "C"

/// @brief A function declared with a brace-less extern "C" linkage specification.
extern "C" void c_single();

} // namespace fixtures
