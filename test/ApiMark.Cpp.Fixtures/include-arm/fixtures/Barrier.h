// ARM-only fixture. This folder is a separate include root because the header calls an ARM
// builtin: it parses only when clang targets ARM (for example --target=arm-none-eabi) and
// fails with an undeclared-identifier error on other targets.

#pragma once

namespace fixtures {

/// @brief Issues a full-system data synchronization barrier.
inline void barrier()
{
    __builtin_arm_dsb(15);
}

} // namespace fixtures
