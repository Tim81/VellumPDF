// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;
using VellumPdf.Reader.Fonts;

namespace VellumPdf.Reader.Tests.Fonts;

// The Kernel writes Symbol and ZapfDingbats from its own copy of the codes and widths. It has to
// agree with what the Reader decodes and measures, code by code and in both directions.
public sealed class SymbolFontEncodingTableTests
{
    [Fact]
    public void Symbol_holdsTheReadersCodesWidthsAndCharacters() =>
        Compare(
            Standard14.Symbol, SymbolFontEncoding.Symbol, SymbolFontMetrics.SymbolEncoding.ToArray(),
            SymbolFontMetrics.SymbolWidths, 189, static (_, name) => FromGlyphList(name));

    [Fact]
    public void ZapfDingbats_holdsTheReadersCodesWidthsAndCharacters() =>
        Compare(
            Standard14.ZapfDingbats, SymbolFontEncoding.ZapfDingbats, SymbolFontMetrics.ZapfDingbatsEncoding.ToArray(),
            SymbolFontMetrics.ZapfDingbatsWidths, 202,
            // Codes 0x80 to 0x8D are not in Annex D.6, so no character reaches them.
            static (code, name) => code is >= 0x80 and <= 0x8D ? 0
                : ZapfDingbatsGlyphList.TryMap(name, out var mapped) ? char.ConvertToUtf32(mapped, 0)
                : FromGlyphList(name));

    private static int FromGlyphList(string name)
    {
        Assert.True(AdobeGlyphList.TryMapToUnicode(name, out var mapped), name);
        return char.ConvertToUtf32(mapped, 0);
    }

    private static void Compare(
        Standard14 font,
        (byte Code, ushort CodePoint, ushort Width)[] kernel,
        IReadOnlyList<string?> encoding,
        IReadOnlyDictionary<string, int> widths,
        int count,
        Func<int, string, int> codePointOf)
    {
        var expected = Enumerable.Range(0, 256)
            .Where(code => encoding[code] is not null)
            .Select(code => ((byte)code, (ushort)codePointOf(code, encoding[code]!), (ushort)widths[encoding[code]!]))
            .ToArray();

        Assert.Equal(count, expected.Length);
        Assert.Equal(expected, kernel);

        foreach (var (code, codePoint, width) in expected)
        {
            Assert.True(SymbolFontEncoding.TryGetCode(font, 0xF000 + code, out var raw));
            Assert.Equal(code, raw);
            if (codePoint == 0) continue;
            Assert.True(SymbolFontEncoding.TryGetCode(font, codePoint, out var written));
            Assert.Equal(code, written);
            Assert.Equal(width, SymbolFontEncoding.Width(font, (char)codePoint));
        }
    }
}
