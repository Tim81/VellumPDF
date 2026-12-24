// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;

namespace VellumPdf.Kernel.Tests;

// PdfDocument.UseSymbolFontEncodings (#762, #470): Symbol and ZapfDingbats written in their
// built-in encodings (ISO 32000-2, Annex D.5 and D.6) and measured with their widths.
public sealed class SymbolFontEncodingTests
{
    private const Standard14 S = Standard14.Symbol;
    private const Standard14 Z = Standard14.ZapfDingbats;

    public static TheoryData<Standard14, string, byte[], int[]> Encoded => new()
    {
        { S, "5+ ", [0x35, 0x2B, 0x20], [] },
        { Z, " ", [0x20], [] },
        { S, "\u2022\u00D7\u00B5", [0xB7, 0xB4, 0x6D], [] },
        { S, "\u20AC\u0192\u00F7\u2026\u00AC", [0xA0, 0xA6, 0xB8, 0xBC, 0xD8], [] },
        { S, "\u03B1\u2192", [0x61, 0xAE], [] },
        { Z, "\u2713\u2714\u25CF", [0x33, 0x34, 0x6C], [] },
        // The four aliases, then the characters the Glyph List gives the same four glyphs.
        { S, "\u0394\u03A9\u03BC-", [0x44, 0x57, 0x6D, 0x2D], [] },
        { S, "\u2206\u2126\u00B5\u2212", [0x44, 0x57, 0x6D, 0x2D], [] },
        { S, "a4l", [0x3F, 0x34, 0x3F], [0x61, 0x6C] },
        { Z, "a4l", [0x20, 0x20, 0x20], [0x61, 0x34, 0x6C] },
        { S, "\u2013\u201C\u201D\u2122", [0x3F, 0x3F, 0x3F, 0x3F], [0x2013, 0x201C, 0x201D, 0x2122] },
        { Z, "\u20AC\u2026\u2020\u0152", [0x20, 0x20, 0x20, 0x20], [0x20AC, 0x2026, 0x2020, 0x0152] },
        { S, "\u6F22\U0001F600\uD800", [0x3F, 0x3F, 0x3F, 0x3F], [0x6F22, 0x1F600, 0xFFFD] },
        { Z, "\U0001F600", [0x20, 0x20], [0x1F600] },
        { S, "\u0001\u001F\u007F\u0080", [0x3F, 0x3F, 0x3F, 0x3F], [0x01, 0x1F, 0x7F, 0x80] },
        // The no-break space is an alias of the space in both fonts.
        { S, "\u00A0", [0x20], [] },
        { Z, "\u00A0", [0x20], [] },
        { Z, "\u0001\u007F\u0080", [0x20, 0x20, 0x20], [0x01, 0x7F, 0x80] },
        { S, "\uF061\uF020\uF07F", [0x61, 0x20, 0x3F], [0xF07F] },
        { Z, "\uF080\uF08D\uF034", [0x80, 0x8D, 0x34], [] },
        // The 14 codes outside Annex D.6 have no Unicode route.
        { Z, "\u2768", [0x20], [0x2768] },
        // Glyph names the Glyph List maps into the Private Use Area.
        { S, "\uF8E5\uF6DA", [0x60, 0xD2], [] },
    };

    [Theory]
    [MemberData(nameof(Encoded))]
    public void WithTheSettingOn_textIsWrittenInTheFontsOwnCodes(
        Standard14 font, string text, byte[] codes, int[] reported)
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };

        var (bytes, canvas) = Show(doc, doc.UseFont(font), text);

        Assert.Equal(codes, bytes);
        Assert.Equal(reported, canvas.TextEncodingWarnings.Select(w => w.CodePoint));
    }

    [Theory]
    [InlineData(S, "a\u2022\u00D7", new byte[] { 0x61, 0x95, 0xD7 }, 0)]
    [InlineData(Z, "4l\u25CF", new byte[] { 0x34, 0x6C, 0x3F }, 1)]
    [InlineData(S, "\u03B1", new byte[] { 0x3F }, 1)]
    public void WithTheSettingOff_theBytesAreWinAnsi(Standard14 font, string text, byte[] codes, int warnings)
    {
        using var doc = new PdfDocument();

        var (bytes, canvas) = Show(doc, doc.UseFont(font), text);

        Assert.Equal(codes, bytes);
        Assert.Equal(warnings, canvas.TextEncodingWarnings.Count);
        Assert.Equal(0, doc.UseFont(font).MeasureString(text, 1000));
    }

    [Fact]
    public void TheSettingChangesNothingForATextFont()
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };
        var font = doc.UseFont(Standard14.Helvetica);

        var (bytes, _) = Show(doc, font, "a\u2022\u03B1");

        Assert.Equal(new byte[] { 0x61, 0x95, 0x3F }, bytes);
        Assert.Equal(
            Standard14Metrics.MeasureString(Standard14.Helvetica, "a\u2022\u03B1", 10),
            font.MeasureString("a\u2022\u03B1", 10));
    }

    [Theory]
    [InlineData(S, "\u2022", 460)]
    [InlineData(S, "\u03B1\u03B2", 631 + 549)]
    [InlineData(S, "a", 444)] // the replacement, question
    [InlineData(S, "\U0001F600", 888)]
    [InlineData(Z, "\u2713", 755)]
    [InlineData(Z, "\u25CF ", 791 + 278)]
    [InlineData(Z, "a", 278)] // the replacement, space
    [InlineData(Z, "\uF080", 390)]
    [InlineData(S, "\u00A0", 250)]
    [InlineData(Z, "\u00A0", 278)]
    public void TheWidthIsThatOfTheCodesWritten(Standard14 font, string text, int units)
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };

        Assert.Equal(units, doc.UseFont(font).MeasureString(text, 1000), 9);
        Assert.Equal(0, new PdfFontResource(font, "X").MeasureString(text, 1000));
        Assert.Equal(0, Standard14Metrics.MeasureString(font, text, 1000));
    }

    [Fact]
    public void ShowTextAligned_usesTheSymbolWidth_forAResourceTheCallerMade()
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFont(new PdfFontResource(S, "X"), 10);

        canvas.ShowTextAligned("\u2022", 100, 50, TextAlignment.Right);
        canvas.EndText();
        canvas.Finish();

        var content = Encoding.Latin1.GetString(page.ContentBytes!);
        Assert.Contains("1 0 0 1 95.4 50 Tm\n(\u00B7) Tj", content, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTextAligned_doesNotBorrowTheWidthsOfAnotherDocumentsResource()
    {
        using var on = new PdfDocument { UseSymbolFontEncodings = true };
        using var off = new PdfDocument();
        var page = off.AddPage();
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFont(on.UseFont(S), 10);

        canvas.ShowTextAligned("\u2022", 100, 50, TextAlignment.Right);
        canvas.EndText();
        canvas.Finish();

        var content = Encoding.Latin1.GetString(page.ContentBytes!);
        Assert.Contains("1 0 0 1 100 50 Tm\n(\u0095) Tj", content, StringComparison.Ordinal);
    }

    [Fact]
    public void RestoreState_bringsTheFontsEncodingBack()
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        canvas.SetFont(doc.UseFont(Standard14.Helvetica), 10);
        canvas.SaveState().SetFont(doc.UseFont(S), 10).RestoreState();

        canvas.BeginText().ShowText("a").EndText();
        canvas.Finish();

        Assert.Contains("(a) Tj", Encoding.Latin1.GetString(page.ContentBytes!), StringComparison.Ordinal);
    }

    [Fact]
    public void AFontSelectedByName_isWrittenInWinAnsi()
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        var font = doc.UseFont(S);

        canvas.SetFont(font, 10).SetFontByName(font.ResourceName, 10);
        canvas.BeginText().ShowText("\u2022").EndText();
        canvas.Finish();

        Assert.Contains("(\u0095) Tj", Encoding.Latin1.GetString(page.ContentBytes!), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(S)]
    [InlineData(Z)]
    public void AChangeAfterUseFontIsRefused(Standard14 font)
    {
        using var doc = new PdfDocument();
        doc.UseFont(font);

        var ex = Assert.Throws<InvalidOperationException>(() => doc.UseSymbolFontEncodings = true);

        Assert.Equal(
            "UseSymbolFontEncodings cannot be changed to true: this document has already used Symbol or "
            + "ZapfDingbats, and one file would then hold text in two encodings, WinAnsiEncoding and the "
            + "fonts' built-in ones (ISO 32000-2:2020, Annex D.5 and D.6). Set the property before the "
            + "first use of either font. The document is unchanged and can still be saved.",
            ex.Message);
        Assert.False(doc.UseSymbolFontEncodings);
        doc.UseSymbolFontEncodings = false; // the value it has
    }

    [Fact]
    public void AChangeAfterTextShownThroughACallersResourceIsRefused()
    {
        using var doc = new PdfDocument { UseSymbolFontEncodings = true };
        Show(doc, new PdfFontResource(Z, "X"), "\u2713");

        var ex = Assert.Throws<InvalidOperationException>(() => doc.UseSymbolFontEncodings = false);

        Assert.StartsWith("UseSymbolFontEncodings cannot be changed to false:", ex.Message, StringComparison.Ordinal);
        Assert.True(doc.UseSymbolFontEncodings);
    }

    [Fact]
    public void ATextFontDoesNotFixTheSetting()
    {
        using var doc = new PdfDocument();
        Show(doc, doc.UseFont(Standard14.Helvetica), "a");

        doc.UseSymbolFontEncodings = true;

        Assert.True(doc.UseSymbolFontEncodings);
    }

    // The bytes of the one literal string shown, unescaped; no case here writes a byte that is escaped.
    private static (byte[] Bytes, PdfCanvas Canvas) Show(PdfDocument doc, PdfFontResource font, string text)
    {
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFont(font, 10).ShowText(text).EndText();
        canvas.Finish();
        var content = Encoding.Latin1.GetString(page.ContentBytes!);
        var start = content.IndexOf('(', StringComparison.Ordinal) + 1;
        var end = content.IndexOf(") Tj", StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(content[start..end]), canvas);
    }
}
