// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Elements;

/// <summary>
/// How one number is written: one level of a heading number
/// (<see cref="HeadingNumbering.Formats"/>) or the count of a caption
/// (<see cref="CaptionCounter.Format"/>).
/// </summary>
/// <remarks>
/// A value this enumeration does not name is refused by the <c>init</c> accessor of both, so a number never holds one. Digits are the invariant
/// ASCII digits whatever the current culture.
/// </remarks>
public enum NumberingFormat
{
    /// <summary>Decimal digits: 1, 2, 10.</summary>
    Decimal,

    /// <summary>Upper-case Roman numerals: I, IV, MMMCMXCIX.</summary>
    /// <remarks>
    /// <b>Values above 3999 are refused.</b> The save throws
    /// <see cref="InvalidOperationException"/> naming the heading or the caption, before any layout,
    /// because 3999 is the largest value the subtractive notation writes with the symbols
    /// I, V, X, L, C, D and M.
    /// </remarks>
    UpperRoman,

    /// <summary>Lower-case Roman numerals: i, iv, mmmcmxcix.</summary>
    /// <remarks>Values above 3999 are refused, as for <see cref="UpperRoman"/>.</remarks>
    LowerRoman,

    /// <summary>Upper-case letters in bijective base 26: A to Z, then AA, AB, to AZ, BA.</summary>
    /// <remarks>
    /// The value 27 is <c>AA</c> and 28 is <c>AB</c>, as in the markers of
    /// <see cref="ListStyle.OrderedUpperAlpha"/>. The page labels of
    /// <see cref="VellumPdf.Document.PdfPageLabelStyle"/> repeat the letter instead (27 is
    /// <c>AA</c>, 28 is <c>BB</c>), so the two differ from 28 on.
    /// </remarks>
    UpperAlpha,

    /// <summary>Lower-case letters in bijective base 26: a to z, then aa, ab.</summary>
    /// <remarks>The scheme of <see cref="UpperAlpha"/> in lower case.</remarks>
    LowerAlpha,
}
