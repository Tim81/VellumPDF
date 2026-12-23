// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;

namespace VellumPdf.Layout.Core;

/// <summary>
/// Cuts a string into the runs of consecutive Unicode scalars that one font of a style's chain
/// draws: the first font of <see cref="TextStyle.FontRef"/> then
/// <see cref="TextStyle.FallbackFonts"/> whose cmap holds the scalar, or the primary when none
/// does. Allocation-free; the string is never copied.
/// </summary>
internal struct FontPieces
{
    private readonly TextStyle _style;
    private readonly string _text;
    private readonly bool _spaceJoins;
    private int _position;

    /// <param name="style">The style whose chain cuts the text.</param>
    /// <param name="text">The text to cut.</param>
    /// <param name="spaceJoins">True when the last character is a space added after a word: it then
    /// stands in the piece before it if that piece's font covers it, although an earlier font of the
    /// chain does too.</param>
    internal FontPieces(TextStyle style, string text, bool spaceJoins = false)
    {
        _style = style;
        _text = text;
        _spaceJoins = spaceJoins;
    }

    /// <summary>The font of the current piece.</summary>
    internal FontReference Font { get; private set; }

    /// <summary>The index of the current piece's first UTF-16 code unit.</summary>
    internal int Start { get; private set; }

    /// <summary>The number of UTF-16 code units in the current piece.</summary>
    internal int Length { get; private set; }

    /// <summary>True when the piece is the primary font's and holds a scalar it draws as a
    /// substitute: glyph 0 for an embedded font, <c>?</c> for a Standard 14 font.</summary>
    internal bool HasUncovered { get; private set; }

    /// <summary>
    /// The coverage lookups this thread has made, for the test that pins the cost of a chain.
    /// Not a count of anything the library reports.
    /// </summary>
    [ThreadStatic]
    internal static int Lookups;

    internal bool MoveNext()
    {
        if (_position >= _text.Length) return false;

        Start = _position;
        HasUncovered = false;
        var owner = int.MinValue;
        while (_position < _text.Length)
        {
            var c = _text[_position];
            int scalar;
            int units;
            if (char.IsHighSurrogate(c) && _position + 1 < _text.Length && char.IsLowSurrogate(_text[_position + 1]))
            {
                scalar = char.ConvertToUtf32(c, _text[_position + 1]);
                units = 2;
            }
            else
            {
                // An unpaired surrogate is no scalar: the primary measures and draws it as it
                // does without a chain.
                scalar = char.IsSurrogate(c) ? -1 : c;
                units = 1;
            }

            if (_spaceJoins && owner != int.MinValue && c == ' ' && _position == _text.Length - 1 && CoversSpace(owner))
            {
                _position++;
                break;
            }

            var index = scalar < 0 ? -1 : IndexOfCover(_style, scalar, c);

            // -1 is a scalar the primary covers, -2 one no font covers: both are the primary's.
            var font = index < 0 ? -1 : index;
            if (owner == int.MinValue) owner = font;
            else if (font != owner) break;

            if (index == -2 && PrimaryDrawsSubstitute(_style, scalar, c)) HasUncovered = true;
            _position += units;
        }

        Length = _position - Start;
        Font = owner < 0 ? _style.FontRef : new FontReference(_style.FallbackFontArray[owner]);
        return true;
    }

    // Whether the font of a piece, -1 for the primary or an index into the chain, has a space glyph.
    private readonly bool CoversSpace(int owner) =>
        owner < 0 ? PrimaryCovers(_style, ' ', ' ') : _style.FallbackFontArray[owner].Covers(' ');

    // The first font that covers the scalar: -1 for the primary, an index into the chain, or -2 when
    // none does. A scalar the primary covers costs one lookup and no read of its glyph id.
    private static int IndexOfCover(TextStyle style, int scalar, char first)
    {
        if (PrimaryCovers(style, scalar, first)) return -1;
        var chain = style.FallbackFontArray;
        for (var k = 0; k < chain.Length; k++)
        {
            Lookups++;
            if (chain[k].Covers(scalar)) return k;
        }

        return -2;
    }

    private static bool PrimaryCovers(TextStyle style, int scalar, char first)
    {
        Lookups++;
        var primary = style.FontRef;
        return primary.IsEmbedded
            ? primary.Embedded.Covers(scalar)
            : scalar <= 0xFFFF && WinAnsiEncoding.TryGetByte(first, out _);
    }

    // The primary draws the scalar as a substitute. An embedded font reads PeekGlyphId, which
    // counts the stand-in U+202F and U+2007 take, so a scalar drawn through it is not uncovered.
    private static bool PrimaryDrawsSubstitute(TextStyle style, int scalar, char first)
    {
        var primary = style.FontRef;
        return primary.IsEmbedded
            ? primary.Embedded.PeekGlyphId(scalar) == 0
            : scalar > 0xFFFF || !WinAnsiEncoding.TryGetByteWithSpaceFallback(first, out _);
    }

    /// <summary>
    /// True when no font of <paramref name="style"/>'s chain covers <paramref name="scalar"/> and
    /// the primary draws it as a substitute: glyph 0 for an embedded font, <c>?</c> for a
    /// Standard 14 font. Nothing is registered.
    /// </summary>
    internal static bool IsUncovered(TextStyle style, int scalar)
    {
        var first = scalar <= 0xFFFF ? (char)scalar : (char)0xD800;
        return IndexOfCover(style, scalar, first) == -2 && PrimaryDrawsSubstitute(style, scalar, first);
    }

    /// <summary>The font that draws the first scalar of <paramref name="text"/>, which is the
    /// primary for an empty string.</summary>
    internal static FontReference FirstFont(TextStyle style, string text)
    {
        var pieces = new FontPieces(style, text);
        return pieces.MoveNext() ? pieces.Font : style.FontRef;
    }

    /// <summary>
    /// The width of <paramref name="text"/> in points: each piece measured in its own font at the
    /// style's size, and the pieces summed. See <see cref="TextStyle.MeasureString"/> for the
    /// exceptions.
    /// </summary>
    internal static double Measure(TextStyle style, string text)
    {
        // A null string throws here, as it does without a chain; an empty span would measure 0.
        _ = text.Length;
        var register = !FontReference.MeasuringWithoutRegistering;
        var size = style.FontSize;
        var total = 0.0;
        var pieces = new FontPieces(style, text);
        while (pieces.MoveNext())
        {
            var units = pieces.Font.IsEmbedded
                ? pieces.Font.Embedded.MeasureUnits(text, pieces.Start, pieces.Length, register)
                : Standard14Metrics.MeasureUnits(pieces.Font.Standard14, text, pieces.Start, pieces.Length);
            total += units / 1000.0 * size;
        }

        return total;
    }
}
