// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Fonts;

/// <summary>
/// WinAnsi/AFM advance widths for the 14 standard PDF fonts, codes 32–255. The advance widths
/// come from the Adobe Core-14 Font Metrics (AFM) files, mapped onto WinAnsiEncoding (ISO
/// 32000-2 Annex D publishes the encoding's character set, not advance widths). Values are in
/// 1/1000 of a point per unit size. Lookup is byte-keyed via <see cref="WinAnsiEncoding"/>,
/// covering the 0x80–0x9F punctuation block (bullet, en/em dash, ellipsis, curly quotes, …) as
/// well as 0xA0–0xFF; the five codes WinAnsi leaves undefined (0x81, 0x8D, 0x8F, 0x90, 0x9D)
/// map to 0, and a glyph outside WinAnsi measures as '?' (see <see cref="GetWidth"/>).
/// </summary>
public static class Standard14Metrics
{
    // Helvetica — same widths as Arial (proportional sans-serif).
    // WinAnsi-mapped Adobe Core-14 AFM advance widths (public domain).
    private static readonly ushort[] Helvetica =
    [
        278,278,355,556,556,889,667,191,333,333,389,584,278,333,278,278, // 32-47
        556,556,556,556,556,556,556,556,556,556,278,278,584,584,584,556, // 48-63
        1015,667,667,722,722,667,611,778,722,278,500,667,556,833,722,778, // 64-79
        667,778,722,667,611,722,667,944,667,667,611,278,278,278,469,556, // 80-95
        333,556,556,500,556,556,278,556,556,222,222,500,222,833,556,556, // 96-111
        556,556,333,500,278,556,500,722,500,500,500,334,260,334,584,0, // 112-127
        556,0,222,556,333,1000,556,556,333,1000,667,333,1000,0,611,0, // 128-143
        0,222,222,333,333,350,556,1000,333,1000,500,333,944,0,500,667, // 144-159
        278,333,556,556,556,556,260,556,333,737,370,556,584,333,737,333, // 160-175
        400,584,333,333,333,556,537,278,333,333,365,556,834,834,834,611, // 176-191
        667,667,667,667,667,667,1000,722,667,667,667,667,278,278,278,278, // 192-207
        722,722,778,778,778,778,778,584,778,722,722,722,722,667,667,611, // 208-223
        556,556,556,556,556,556,889,500,556,556,556,556,278,278,278,278, // 224-239
        556,556,556,556,556,556,556,584,611,556,556,556,556,500,556,500, // 240-255
    ];

    // WinAnsi-mapped Adobe Core-14 AFM advance widths (public domain).
    private static readonly ushort[] HelveticaBold =
    [
        278,333,474,556,556,889,722,238,333,333,389,584,278,333,278,278, // 32-47
        556,556,556,556,556,556,556,556,556,556,333,333,584,584,584,611, // 48-63
        975,722,722,722,722,667,611,778,722,278,556,722,611,833,722,778, // 64-79
        667,778,722,667,611,722,667,944,667,667,611,333,278,333,584,556, // 80-95
        333,556,611,556,611,556,333,611,611,278,278,556,278,889,611,611, // 96-111
        611,611,389,556,333,611,556,778,556,556,500,389,280,389,584,0, // 112-127
        556,0,278,556,500,1000,556,556,333,1000,667,333,1000,0,611,0, // 128-143
        0,278,278,500,500,350,556,1000,333,1000,556,333,944,0,500,667, // 144-159
        278,333,556,556,556,556,280,556,333,737,370,556,584,333,737,333, // 160-175
        400,584,333,333,333,611,556,278,333,333,365,556,834,834,834,611, // 176-191
        722,722,722,722,722,722,1000,722,667,667,667,667,278,278,278,278, // 192-207
        722,722,778,778,778,778,778,584,778,722,722,722,722,667,667,611, // 208-223
        556,556,556,556,556,556,889,556,556,556,556,556,278,278,278,278, // 224-239
        611,611,611,611,611,611,611,584,611,611,611,611,611,556,611,556, // 240-255
    ];

    // WinAnsi-mapped Adobe Core-14 AFM advance widths (public domain).
    private static readonly ushort[] TimesRoman =
    [
        250,333,408,500,500,833,778,180,333,333,500,564,250,333,250,278, // 32-47
        500,500,500,500,500,500,500,500,500,500,278,278,564,564,564,444, // 48-63
        921,722,667,667,722,611,556,722,722,333,389,722,611,889,722,722, // 64-79
        556,722,667,556,611,722,722,944,722,722,611,333,278,333,469,500, // 80-95
        333,444,500,444,500,444,333,500,500,278,278,500,278,778,500,500, // 96-111
        500,500,333,389,278,500,500,722,500,500,444,480,200,480,541,0, // 112-127
        500,0,333,500,444,1000,500,500,333,1000,556,333,889,0,611,0, // 128-143
        0,333,333,444,444,350,500,1000,333,980,389,333,722,0,444,722, // 144-159
        250,333,500,500,500,500,200,500,333,760,276,500,564,333,760,333, // 160-175
        400,564,300,300,333,500,453,250,333,300,310,500,750,750,750,444, // 176-191
        722,722,722,722,722,722,889,667,611,611,611,611,333,333,333,333, // 192-207
        722,722,722,722,722,722,722,564,722,722,722,722,722,722,556,500, // 208-223
        444,444,444,444,444,444,667,444,444,444,444,444,278,278,278,278, // 224-239
        500,500,500,500,500,500,500,564,500,500,500,500,500,500,500,500, // 240-255
    ];

    // Times-Bold AFM advance widths, WinAnsi-mapped (indices 0–223 = char 32–255).
    // Source: Adobe Core-14 AFM specification (public domain).
    private static readonly ushort[] TimesBold =
    [
        250,333,555,500,500,1000,833,278,333,333,500,570,250,333,250,278, // 32-47
        500,500,500,500,500,500,500,500,500,500,333,333,570,570,570,500, // 48-63
        930,722,667,722,722,667,611,778,778,389,500,778,667,944,722,778, // 64-79
        611,778,722,556,667,722,722,1000,722,722,667,333,278,333,581,500, // 80-95
        333,500,556,444,556,444,333,500,556,278,333,556,278,833,556,500, // 96-111
        556,556,444,389,333,556,500,722,500,500,444,394,220,394,520,0, // 112-127
        500,0,333,500,500,1000,500,500,333,1000,556,333,1000,0,667,0, // 128-143
        0,333,333,500,500,350,500,1000,333,1000,389,333,722,0,444,722, // 144-159
        250,333,500,500,500,500,220,500,333,747,300,500,570,333,747,333, // 160-175
        400,570,300,300,333,556,540,250,333,300,330,500,750,750,750,500, // 176-191
        722,722,722,722,722,722,1000,722,667,667,667,667,389,389,389,389, // 192-207
        722,722,778,778,778,778,778,570,778,722,722,722,722,722,611,556, // 208-223
        500,500,500,500,500,500,722,444,444,444,444,444,278,278,278,278, // 224-239
        500,556,500,500,500,500,500,570,500,556,556,556,556,500,556,500, // 240-255
    ];

    // Times-Italic AFM advance widths, WinAnsi-mapped (indices 0–223 = char 32–255).
    // Source: Adobe Core-14 AFM specification (public domain).
    private static readonly ushort[] TimesItalic =
    [
        250,333,420,500,500,833,778,214,333,333,500,675,250,333,250,278, // 32-47
        500,500,500,500,500,500,500,500,500,500,333,333,675,675,675,500, // 48-63
        920,611,611,667,722,611,611,722,722,333,444,667,556,833,667,722, // 64-79
        611,722,611,500,556,722,611,833,611,556,556,389,278,389,422,500, // 80-95
        333,500,500,444,500,444,278,500,500,278,278,444,278,722,500,500, // 96-111
        500,500,389,389,278,500,444,667,444,444,389,400,275,400,541,0, // 112-127
        500,0,333,500,556,889,500,500,333,1000,500,333,944,0,556,0, // 128-143
        0,333,333,556,556,350,500,889,333,980,389,333,667,0,389,556, // 144-159
        250,389,500,500,500,500,275,500,333,760,276,500,675,333,760,333, // 160-175
        400,675,300,300,333,500,523,250,333,300,310,500,750,750,750,500, // 176-191
        611,611,611,611,611,611,889,667,611,611,611,611,333,333,333,333, // 192-207
        722,667,722,722,722,722,722,675,722,722,722,722,722,556,611,500, // 208-223
        500,500,500,500,500,500,667,444,444,444,444,444,278,278,278,278, // 224-239
        500,500,500,500,500,500,500,675,500,500,500,500,500,444,500,444, // 240-255
    ];

    // Times-BoldItalic AFM advance widths, WinAnsi-mapped (indices 0–223 = char 32–255).
    // Source: Adobe Core-14 AFM specification (public domain).
    private static readonly ushort[] TimesBoldItalic =
    [
        250,389,555,500,500,833,778,278,333,333,500,570,250,333,250,278, // 32-47
        500,500,500,500,500,500,500,500,500,500,333,333,570,570,570,500, // 48-63
        832,667,667,667,722,667,667,722,778,389,500,667,611,889,722,722, // 64-79
        611,722,667,556,611,722,667,889,667,611,611,333,278,333,570,500, // 80-95
        333,500,500,444,500,444,333,500,556,278,278,500,278,778,556,500, // 96-111
        500,500,389,389,278,556,444,667,500,444,389,348,220,348,570,0, // 112-127
        500,0,333,500,500,1000,500,500,333,1000,556,333,944,0,611,0, // 128-143
        0,333,333,500,500,350,500,1000,333,1000,389,333,722,0,389,611, // 144-159
        250,389,500,500,500,500,220,500,333,747,266,500,606,333,747,333, // 160-175
        400,570,300,300,333,576,500,250,333,300,300,500,750,750,750,500, // 176-191
        667,667,667,667,667,667,944,667,667,667,667,667,389,389,389,389, // 192-207
        722,722,722,722,722,722,722,570,722,722,722,722,722,611,611,500, // 208-223
        500,500,500,500,500,500,722,444,444,444,444,444,278,278,278,278, // 224-239
        500,556,500,500,500,500,500,570,500,556,556,556,556,444,500,444, // 240-255
    ];

    // Courier — all characters are 600 units wide (monospaced).
    private static readonly ushort[] Courier = Enumerable.Repeat((ushort)600, 224).ToArray();

    private static readonly Dictionary<Standard14, ushort[]> _tables = new()
    {
        [Standard14.Helvetica] = Helvetica,
        [Standard14.HelveticaBold] = HelveticaBold,
        [Standard14.HelveticaOblique] = Helvetica,        // same widths as regular
        [Standard14.HelveticaBoldOblique] = HelveticaBold,    // same widths as bold
        [Standard14.TimesRoman] = TimesRoman,
        [Standard14.TimesBold] = TimesBold,
        [Standard14.TimesItalic] = TimesItalic,
        [Standard14.TimesBoldItalic] = TimesBoldItalic,
        [Standard14.Courier] = Courier,
        [Standard14.CourierBold] = Courier,
        [Standard14.CourierOblique] = Courier,
        [Standard14.CourierBoldOblique] = Courier,
    };

    /// <summary>
    /// Returns the advance width of <paramref name="c"/> in 1/1000ths of a point. U+202F and U+2007
    /// measure as U+00A0, which is what <see cref="VellumPdf.Canvas.PdfCanvas.ShowText"/> draws for
    /// them. Any other character outside WinAnsiEncoding measures as the '?' glyph, matching
    /// the substitution <see cref="VellumPdf.Canvas.PdfCanvas.ShowText"/> makes when rendering it, so
    /// measured and rendered widths agree. Returns 0 for a control character (below 0x20) or when
    /// <paramref name="font"/> is not a text font (Symbol, ZapfDingbats). This method has no
    /// document, so it returns 0 for those two also when
    /// <see cref="VellumPdf.Document.PdfDocument.UseSymbolFontEncodings"/> is on.
    /// </summary>
    public static int GetWidth(Standard14 font, char c)
    {
        if (!_tables.TryGetValue(font, out var table)) return 0;
        if (!WinAnsiEncoding.TryGetByteWithSpaceFallback(c, out var b))
            b = (byte)'?'; // ShowText substitutes '?' for chars outside WinAnsi; measure that glyph
        var idx = b - 32;
        return idx >= 0 && idx < table.Length ? table[idx] : 0;
    }

    /// <summary>Measures a string width at the given point size.</summary>
    public static double MeasureString(Standard14 font, string text, double pointSize)
    {
        var w = 0.0;
        foreach (var c in text) w += GetWidth(font, c);
        return w / 1000.0 * pointSize;
    }

    /// <summary>
    /// The width of a range of <paramref name="text"/> in thousandths of a point at 1 pt, summed
    /// the way <see cref="MeasureString"/> sums it before it scales.
    /// </summary>
    internal static double MeasureUnits(Standard14 font, string text, int start, int length)
    {
        var w = 0.0;
        for (var i = start; i < start + length; i++) w += GetWidth(font, text[i]);
        return w;
    }
}
