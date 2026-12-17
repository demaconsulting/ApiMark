// cspell:ignore cdecl stdcall fastcall vectorcall thiscall
// Fixture header that declares functions, methods, function pointers, and a typedef with calling
// conventions, as Windows headers and the Microsoft C++ unit test framework do. Conventions a target
// does not support (such as __stdcall on x64 or ARM) produce clang warnings, not errors.

#pragma once

namespace fixtures {

/// @brief Starts the module.
/// @return The start status.
int __cdecl cc_start(void);

/// @brief Gets the name of an item.
/// @param id The item identifier.
/// @return The item name.
const char* __stdcall cc_name(int id);

/// @brief Adds two values quickly.
/// @param a The first value.
/// @param b The second value.
/// @return The sum.
long __fastcall cc_fast(int a, int b);

/// @brief Scales a value with vector registers.
/// @param x The value.
/// @return The scaled value.
double __vectorcall cc_vector(double x);

/// @brief Declared with the attribute form of a calling convention.
/// @param v The value.
/// @return The value.
int __attribute__((cdecl)) cc_attribute(int v);

/// @brief Returns a pointer.
/// @return The pointer.
int* __stdcall cc_pointer(void);

/// @brief A callback with a calling convention.
typedef void (__stdcall *cc_callback_t)(int);

/// @brief The handler called for each event.
extern void (__cdecl *cc_handler)(int);

/// @brief Registers a callback.
/// @param callback The callback to register.
void __stdcall cc_register(void (__stdcall *callback)(int));

/// @brief A class whose members are declared with calling conventions.
class CallingConventionWidget {
public:
    /// @brief Gets the value.
    /// @return The value.
    int __thiscall Get() const;

    /// @brief Makes a value.
    /// @param seed The seed.
    /// @return The value.
    static int __stdcall Make(int seed);

    /// @brief Called when the value changes.
    void (__stdcall *on_change)(int);
};

} // namespace fixtures