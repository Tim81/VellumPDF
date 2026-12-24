// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace VellumPdf.Canvas;

/// <summary>
/// Records a single Unicode scalar that <see cref="PdfCanvas.ShowText"/> could not represent in
/// the encoding of the text and therefore substituted. The encoding is WinAnsiEncoding and the
/// substitute '?'; characters that WinAnsi covers, including the 0x80–0x9F punctuation block,
/// never produce a warning. With <see cref="VellumPdf.Document.PdfDocument.UseSymbolFontEncodings"/>
/// on, Symbol and ZapfDingbats text is held to the font's built-in encoding instead, and the
/// substitute in ZapfDingbats is a space. Use an embedded font (via <c>SetFontByName</c> + <c>ShowGlyphs</c>) to render glyphs
/// outside WinAnsi.
/// </summary>
/// <remarks>
/// Only the Standard-14 <see cref="PdfCanvas.ShowText"/> path lists a character here. A glyph 0
/// that <see cref="PdfCanvas.ShowGlyphs(System.ReadOnlySpan{ushort})"/> writes is listed in
/// <see cref="PdfCanvas.NotdefGlyphs"/>, not in this type.
/// </remarks>
/// <param name="Character">
/// The unrepresentable scalar. A <see cref="Rune"/> rather than a <see cref="char"/> so that a
/// character outside the Basic Multilingual Plane is reported once, as itself, instead of twice as
/// its two UTF-16 surrogate halves — neither of which is a Unicode code point.
/// </param>
public readonly record struct TextEncodingWarning(Rune Character)
{
    /// <summary>
    /// The scalar value of the unmapped <see cref="Character"/>, in the range U+0000–U+10FFFF.
    /// Never a surrogate code unit.
    /// </summary>
    public int CodePoint => Character.Value;
}
