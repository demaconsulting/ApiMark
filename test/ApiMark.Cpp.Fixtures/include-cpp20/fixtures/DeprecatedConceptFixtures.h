// C++20 deprecated-concept fixture. It is kept apart from ConceptFixtures.h so the parser and
// coverage tests over that header see only the concepts they list. The generator tests parse
// the whole include-cpp20 root and check that RetiredSmall is documented only when deprecated
// declarations are requested.

#pragma once

namespace fixtures {

/// @brief Satisfied by types of at most four bytes; superseded by Small.
template <class T>
concept RetiredSmall [[deprecated("use Small")]] = sizeof(T) <= 4;

} // namespace fixtures
