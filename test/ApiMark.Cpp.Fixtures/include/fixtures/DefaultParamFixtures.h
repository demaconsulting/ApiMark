#pragma once

#include <cstdint>
#include <map>

/// @brief The default level a defaulted parameter names through an object-like macro.
#define FIXTURE_DEFAULT_LEVEL 3

/// @brief Doubles a value; a defaulted parameter calls it as a function-like macro.
#define FIXTURE_SCALE(x) ((x) * 2)

/// @brief Supplies a whole default argument, including the equals sign.
#define FIXTURE_DEFAULT_ARG(x) = x

namespace fixtures {

/// @brief Computes the CRC-32 checksum of a buffer.
/// @note Result depends on the seed value; use seed=0 for a standard CRC-32.
/// @param data Pointer to the input data.
/// @param length Number of bytes to process.
/// @param seed Initial CRC value.
/// @return The computed CRC-32 checksum.
uint32_t crc32(const uint8_t* data, uint32_t length, uint32_t seed = 0U);

/// @brief Counts occurrences with an optional maximum cap.
/// @param value The value to count.
/// @param max Maximum count before capping (default: no cap).
/// @return The capped count.
int count_capped(int value, int max = -1);

/// @brief Configures the module with an optional initial-state flag.
/// @param enabled Whether to enable the module.
/// @param initial Whether to apply the initial state (default: false).
void configure(bool enabled, bool initial = false);

/// @brief Scales a value by an optional factor.
/// @param value The input value.
/// @param factor Multiplier to apply (default: 1.5).
/// @return The scaled result.
float scale(float value, float factor = 1.5f);

/// @brief Computes the area of a rectangle; a default argument calls it.
/// @param w The width.
/// @param h The height.
/// @return The area.
int default_area(int w, int h);

/// @brief Takes default arguments that hold commas, parentheses, braces, literals, a lambda, and a line break.
/// @param table The lookup table.
/// @param close A closing-parenthesis string.
/// @param raw A raw string literal.
/// @param area The area of a 2 by 3 rectangle.
/// @param fn The callback.
/// @param bytes The size of four integers.
/// @param spread A sum written over two lines.
void defaults_as_written(std::map<int, int> table = std::map<int, int>{}, const char* close = ")",
                         const char* raw = R"(a)b)", int area = default_area(2, 3),
                         int (*fn)(int) = [](int x) { return x; }, int bytes = sizeof(int) * 4,
                         int spread = 2 +
                                      3);

/// @brief Takes default arguments written with macros.
/// @param level The level, from an object-like macro.
/// @param scaled The scaled value, from a function-like macro.
void defaults_from_macros(int level = FIXTURE_DEFAULT_LEVEL, int scaled = FIXTURE_SCALE(2));

/// @brief Takes a default argument whose equals sign comes from a macro.
/// @param value The value.
void default_from_macro_equals(int value FIXTURE_DEFAULT_ARG(5));

/// @brief Takes a default argument longer than a signature shows.
/// @param text The text.
void long_default(const char* text = "a default string literal that is much longer than sixty-four characters");

/// @brief Takes a default argument of exactly the longest length a signature shows, and one a character longer.
/// @param kept A default of exactly 64 characters.
/// @param elided A default of 65 characters.
void boundary_defaults(const char* kept = "a default string literal that is exactly sixty-four characters",
                       const char* elided = "a default string literal that is exactly sixty-five characters!");

/// @brief Takes a default argument whose expression spans a preprocessor conditional.
/// @param value The value.
void default_across_directive(int value = 1 +
#ifdef FIXTURE_DEFAULT_PROBE
                                          2
#else
                                          3
#endif
);

/// @brief Takes default arguments written over two lines that hold slashes and comments.
/// @param url A URL written as two adjacent string literals, with a // inside the first.
/// @param sum A sum with a block comment that holds a //.
/// @param noted A sum with a line comment.
void defaults_with_slashes(const char* url = "http://x"
                                             "y",
                           int sum = 1 + /* see http://x */
                                     2,
                           int noted = 1 + // a note
                                       2);
} // namespace fixtures
