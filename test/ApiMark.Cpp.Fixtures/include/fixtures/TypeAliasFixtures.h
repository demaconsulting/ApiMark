#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace fixtures {

/// @brief Alias for a 32-bit signed integer identifier.
using item_id_t = int32_t;

/// @brief Alias for a UTF-8 string label.
using label_t = std::string;

/// @brief A callback that receives an event code.
typedef void (*callback_t)(int);

/// @brief A growable list of items of one type.
template <typename T>
using vec_t = std::vector<T>;

} // namespace fixtures
