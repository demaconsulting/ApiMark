// cspell:ignore MACROFW macrofw CATNAME
// Self-contained stand-in for a unit-test framework header (such as the Microsoft C++ unit test
// framework's CppUnitTest.h or GoogleTest's gtest.h). This folder is passed to clang as a system
// include path and is never a public include root, so nothing declared here is documented: only
// the declarations the macros below produce where a fixture header uses them are.

#pragma once

/// Pastes two tokens together after expanding them.
#define MACROFW_CATNAME2(a, b) a##b

/// Pastes two tokens together.
#define MACROFW_CATNAME(a, b) MACROFW_CATNAME2(a, b)

/// Declares a namespace from this header before the user's class, as CppUnitTest.h does.
#define MACROFW_NAMESPACE_SCOPE \
    namespace ___MACROFW___ {   \
    extern int only_at_namespace_scope; \
    }

namespace macrofw {

/// Base class of every class declared with MACROFW_TEST_CLASS.
template <typename T>
class TestClass {
public:
    /// Gets the number of test methods.
    static int Count() { return 0; }
};

/// Base class of every class declared with MACROFW_TEST.
class Test {
public:
    /// Destroys the test.
    virtual ~Test() = default;

protected:
    /// Runs the body of the test.
    virtual void TestBody() = 0;
};

} // namespace macrofw

/// Declares a test class, like TEST_CLASS in CppUnitTest.h.
#define MACROFW_TEST_CLASS(c) MACROFW_NAMESPACE_SCOPE class c : public ::macrofw::TestClass<c>

/// Declares the hidden helper that registers a test method.
#define MACROFW_DECLARE_HELPER(m) \
    static int MACROFW_CATNAME(__GetTestMethodInfo_, m)() { return 0; }

/// Declares a test method, like TEST_METHOD in CppUnitTest.h, through a nested macro.
#define MACROFW_TEST_METHOD(m) MACROFW_DECLARE_HELPER(m) void m()

/// Declares the method that runs before each test method, like TEST_METHOD_INITIALIZE in
/// CppUnitTest.h: a public guard with a fixed name, which only one method may define, then the
/// user's method named by the argument.
#define MACROFW_TEST_METHOD_INITIALIZE(m) \
    public: static const int* MACROFW_ONLY_ONE_INITIALIZE_METHOD() { return nullptr; } void m()

/// Declares the function that runs before the tests of a module, like TEST_MODULE_INITIALIZE in
/// CppUnitTest.h: a namespace-scope guard with a fixed name, then the user's function.
#define MACROFW_TEST_MODULE_INITIALIZE(m) \
    inline const int* MACROFW_ONLY_ONE_MODULE_INITIALIZE() { return nullptr; } inline void m()

/// The calling convention of the framework's functions, like CALLING_CONVENTION in
/// CppUnitTestCommon.h.
#define MACROFW_CALLING_CONVENTION __stdcall

/// Declares the function that runs after the tests of a module, exactly as TEST_MODULE_CLEANUP in
/// CppUnitTest.h does: a prototype of the user's function, a namespace-scope guard with a fixed name,
/// then the definition head of the user's function, all with the calling convention, so the user's
/// function is declared twice.
#define MACROFW_TEST_MODULE_CLEANUP(m) \
    void MACROFW_CALLING_CONVENTION m(); \
    inline const int* MACROFW_CALLING_CONVENTION MACROFW_ONLY_ONE_MODULE_CLEANUP() { return nullptr; } \
    inline void MACROFW_CALLING_CONVENTION m()

/// Declares a property: a getter named by the argument and a setter whose name is pasted.
#define MACROFW_PROPERTY(n) \
    int n() const { return 0; } void MACROFW_CATNAME(set_, n)(int) {}

/// Declares a member with a fixed name and no argument, like Q_OBJECT.
#define MACROFW_DECLARE_COUNT() static int TestCount() { return 0; }

/// Builds the generated class name of a test, like GoogleTest.
#define MACROFW_TEST_CLASS_NAME(s, n) s##_##n##_Test

/// Declares a test, like TEST in GoogleTest: a generated class with generated special members.
#define MACROFW_TEST(s, n) \
    class MACROFW_TEST_CLASS_NAME(s, n) : public ::macrofw::Test { \
    public: \
        MACROFW_TEST_CLASS_NAME(s, n)() = default; \
        ~MACROFW_TEST_CLASS_NAME(s, n)() override = default; \
        MACROFW_TEST_CLASS_NAME(s, n)(const MACROFW_TEST_CLASS_NAME(s, n)&) = delete; \
        MACROFW_TEST_CLASS_NAME(s, n)& operator=(const MACROFW_TEST_CLASS_NAME(s, n)&) = delete; \
        MACROFW_TEST_CLASS_NAME(s, n)(MACROFW_TEST_CLASS_NAME(s, n)&&) noexcept = delete; \
        MACROFW_TEST_CLASS_NAME(s, n)& operator=(MACROFW_TEST_CLASS_NAME(s, n)&&) noexcept = delete; \
\
    private: \
        void TestBody() override; \
    }; \
    inline void MACROFW_TEST_CLASS_NAME(s, n)::TestBody()

/// Declares a counter data member whose name is pasted from the argument, like a fixture macro.
#define MACROFW_COUNTER(n) int MACROFW_CATNAME(n, Count)

/// Declares a registration function whose name is pasted from the argument, like a test macro.
#define MACROFW_REGISTER(n) int MACROFW_CATNAME(Register, n)()

/// Declares an empty scoped enum whose name is pasted from the argument.
#define MACROFW_KIND(n) enum class MACROFW_CATNAME(n, Kind) : int {}

/// Declares a type alias whose name is pasted from the argument.
#define MACROFW_HANDLE(n) using MACROFW_CATNAME(n, Handle) = int
