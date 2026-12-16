#pragma once

namespace fixtures {

/// @brief A value that holds either an integer or a floating-point number.
union NumericValue {
    /// @brief The integer view of the value.
    int AsInt;

    /// @brief The floating-point view of the value.
    float AsFloat;

    /// @brief Resets the value to zero.
    void Reset();

private:
    /// @brief Reserved storage that is not part of the public interface.
    int Reserved;
};

/// @brief A value tagged with the kind of its payload.
struct TaggedValue {
    /// @brief The storage for the payload.
    union Payload {
        /// @brief The integer payload.
        int Integer;

        /// @brief The floating-point payload.
        float Real;
    };

    /// @brief The payload of the value.
    Payload Data;
};

} // namespace fixtures
