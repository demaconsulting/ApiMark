// Fixture header for the Doxygen block commands and inline markup that the documentation renders in both
// output formats: every tag of the supported set, plain paragraphs and lists after the brief, a formula,
// HTML code and link tags, references, a namespace comment on a nested namespace definition, an anonymous
// union with a comment, a using-declaration that names a member of a class template base, a declaration
// preceded only by plain comments (a separator banner and a TODO note, which are not documentation),
// Markdown fenced and indented code blocks, and C++ text in the form of a Markdown link, a link to a
// Doxygen page, and the Doxygen percent prefix.

#pragma once

/// @brief Declarations that show every supported Doxygen command.
namespace fixtures::doc_tags {

/// @brief Parses a value \f$x^2\f$ and keeps the text after the formula.
///
/// The detailed description starts here.
/// - first item
/// - second item
///
/// Text with <tt>TT</tt>, <code>CC</code>, <a href="https://example.com/doc">the docs</a>, @ref documented_tags,
/// and @ref DocTagWidget "the widget".
/// @param value The value to parse.
/// @return The parsed value.
/// @retval 0 Parsing failed.
/// @retval 1 Parsing succeeded.
/// @throws std::out_of_range When the value is out of range.
/// @exception std::bad_alloc When memory runs out.
/// @see DocTagWidget
/// @sa documented_tags
/// @warning Not thread-safe.
/// @pre The value is initialized.
/// @post The value is unchanged.
/// @deprecated Use DocTagWidget instead.
/// @since 2.0
/// @par Performance
/// Linear in the input size.
int documented_tags(int value);

/// Plain paragraph before the brief.
/// @brief Does nothing useful.
void plain_before_brief();

/// @brief Computes a ratio.
/// @param a The numerator.
/// @param b The denominator.
/// @return The ratio of the two values.
/// @see std::map<int, char>, operator<<, operator()
double free_ratio(double a, double b);

////////////////////////////////////////////
// Section: plain helpers
////////////////////////////////////////////
// TODO: describe plain_commented
void plain_commented();

/// @brief Shows Markdown code blocks.
///
/// Call it like this:
/// ```cpp
/// int total = markdown_examples();
/// ```
/// Or include the header first:
///
///     #include <fixtures/DocTagFixtures.h>
int markdown_examples();

/// @brief Equivalent to operator[](3).
///
/// Read [the guide](group__Foo.html) first. The %Matrix class is 50% faster.
/// @sa operator[](int)
void prose_literal();

/// @brief A widget documented with class-level tags.
/// @see documented_tags
/// @warning Widgets are not copyable.
class DocTagWidget {
public:
    /// @brief Resizes the widget.
    /// @param size The new size.
    /// @throws std::invalid_argument When the size is zero.
    void resize(int size);

    /// @brief The kind of the stored value.
    int kind;

    /// @brief The value storage, one member at a time.
    union {
        /// @brief The integer value.
        int i;
        /// @brief The floating value.
        float f;
    };
};

/// @brief A base, taking its derived class as an argument, whose members the derived class brings in.
/// @tparam Derived The derived class.
template <typename Derived>
struct DocTagBase {
    /// @brief Implements the operation for the derived class.
    void impl() {}

    /// @brief The shared count.
    int count = 0;
};

/// @brief A derived class that brings in the members of its class template base.
struct DocTagDerived : DocTagBase<DocTagDerived> {
    using DocTagBase<DocTagDerived>::impl;
    using DocTagBase<DocTagDerived>::count;
};

} // namespace fixtures::doc_tags
