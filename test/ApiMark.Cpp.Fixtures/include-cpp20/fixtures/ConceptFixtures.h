// C++20 concept fixtures. This folder is a separate include root because it is parsed with
// -std=c++20; the shared include root is parsed with the default C++17 standard, where the
// concept keyword is an error. UndocumentedConcept deliberately has NO comment immediately
// preceding it because clang's "-fparse-all-comments" mode treats any such comment as its
// doc comment.

#pragma once

#define FIXTURES_IS_SMALL(T) (sizeof(T) <= 8)

namespace fixtures {

/// @brief Satisfied by types that provide a hash() member function.
/// @tparam T The type to check.
template <typename T>
concept Hashable = requires(T value) {
    value.hash();
} && (sizeof(T) > 0);

/// @brief Satisfied by types no larger than the given number of bytes.
template <class T, int MaxBytes>
concept SmallerThan = sizeof(T) <= MaxBytes;

/// @brief Satisfied by types of at most eight bytes, spelled through a macro.
template <class T>
concept Small = FIXTURES_IS_SMALL(T);

template <class T>
concept UndocumentedConcept = true;

} // namespace fixtures
