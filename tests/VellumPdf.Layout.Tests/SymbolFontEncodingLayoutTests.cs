// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Elements.Table;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// Document.UseSymbolFontEncodings (#762, #470). A 200 by 200 page with 20 point margins, size 10.
public sealed class SymbolFontEncodingLayoutTests
{
    private static readonly TextStyle Symbol = new() { Font = Standard14.Symbol, FontSize = 10 };
    private static readonly TextStyle Dingbats = new() { Font = Standard14.ZapfDingbats, FontSize = 10 };

    private static readonly string Alphas = string.Join(' ', Enumerable.Repeat("\u03B1", 40));

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    public void SymbolTextWrapsOnlyWithTheSettingOn(bool on, int lines)
    {
        using var doc = Page(on);
        // Forty alphas at 6.31 and 39 spaces at 2.5 are 349.9 points, in a box of 160.
        doc.Add(new Paragraph(Alphas, Symbol));

        var content = Content(doc);

        Assert.Equal(
            lines,
            Regex.Matches(content, @"(?m)^1 0 0 1 \S+ (\S+) Tm").Select(m => m.Groups[1].Value).Distinct().Count());
        Assert.Contains(on ? "(a" : "(?", content, StringComparison.Ordinal);
    }

    [Fact]
    public void TextStyleStillMeasuresZero()
    {
        using var doc = Page(on: true);
        doc.Add(new Paragraph("\u03B1", Symbol));
        Content(doc);

        Assert.Equal(0, Symbol.MeasureString("\u03B1"));
        Assert.Equal(0, Dingbats.MeasureString("\u2713"));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void ASymbolListDrawsItsBulletWithTheSettingOn(bool on, int strings)
    {
        using var doc = Page(on);
        doc.Add(new ListElement(ListStyle.UnorderedDisc) { DefaultStyle = Symbol }.Add("\u03B1", Symbol));

        var content = Content(doc);

        Assert.Equal(strings, Regex.Matches(content, @"\bTj\b").Count);
        Assert.Equal(on, content.Contains("(\u00B7) Tj", StringComparison.Ordinal));
    }

    [Fact]
    public void AJustifiedDingbatsLineSharesItsSlackOverEverySpaceWritten()
    {
        using var doc = Page(on: true);
        // "x" is not in the font and is written as a space, which Tw widens too. The first line is
        // 7.55 + 2.78 + 2.78 + 7.55 = 20.66 wide in a box of 160, over two written spaces.
        doc.Add(new Paragraph("\u2713x \u2713 " + new string('\u2713', 19), Dingbats)
        {
            Alignment = HorizontalAlignment.Justify,
        });

        var content = Content(doc);

        Assert.Equal("69.67", Regex.Match(content, @"(\S+) Tw").Groups[1].Value);
    }

    // The first line holds a no-break space and one space, both written as code 32. In Symbol it is
    // 6.31 + 2.5 + 6.31 + 2.5 + 6.31 = 23.93 wide; in ZapfDingbats 7.55 + 2.78 + 7.55 + 2.78 +
    // 7.55 = 28.21. The box is 160.
    [Theory]
    [InlineData(Standard14.Symbol, '\u03B1', 24, "68.035")]
    [InlineData(Standard14.ZapfDingbats, '\u2713', 19, "65.895")]
    public void AJustifiedLineStretchesANoBreakSpace(Standard14 font, char letter, int longWord, string tw)
    {
        using var doc = Page(on: true);
        var style = new TextStyle { Font = font, FontSize = 10 };
        doc.Add(new Paragraph($"{letter}\u00A0{letter} {letter} " + new string(letter, longWord), style)
        {
            Alignment = HorizontalAlignment.Justify,
        });

        var content = Content(doc);

        Assert.Equal(tw, Regex.Match(content, @"(\S+) Tw").Groups[1].Value);
        Assert.Empty(doc.TextEncodingWarnings);
    }

    [Fact]
    public void AParagraphRendererKeptAcrossTwoDocumentsIsWrappedForEach()
    {
        var renderer = new ParagraphRenderer(new Paragraph(Alphas, Symbol));
        using var off = Page(on: false);
        off.Add(renderer);
        Content(off);
        using var on = Page(on: true);
        on.Add(renderer);
        using var fresh = Page(on: true);
        fresh.Add(new Paragraph(Alphas, Symbol));

        Assert.Equal(Content(fresh), Content(on));
    }

    [Fact]
    public void ATableOfRunsKeptAcrossTwoDocumentsIsMeasuredForEach()
    {
        var table = MakeTable();
        using var off = Page(on: false);
        off.Add(table);
        Content(off);
        using var on = Page(on: true);
        on.Add(table);
        using var fresh = Page(on: true);
        fresh.Add(MakeTable());

        Assert.Equal(Content(fresh), Content(on));
    }

    private static TableElement MakeTable()
    {
        var table = new TableElement();
        table.AddRow().AddCell(new Cell([new TextRun(Alphas, Symbol)]));
        return table;
    }

    [Fact]
    public void ACharacterTheFontDoesNotHaveIsReportedWithTheFontsName()
    {
        using var doc = Page(on: true);
        doc.Add(new Paragraph("\u6F22", Symbol));
        doc.Add(new Paragraph("\u6F22", Dingbats));
        Content(doc);

        Assert.Equal(
            [
                "U+6F22 is not in the built-in encoding of Symbol and is written as '?' for each UTF-16 code unit.",
                "U+6F22 is not in the built-in encoding of ZapfDingbats and is written as a space for each UTF-16 code unit.",
            ],
            doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.UnencodableCharacter).Select(d => d.Message));
    }

    [Fact]
    public void StrictDiagnosticsRefusesTheSubstitution()
    {
        using var doc = Page(on: true);
        doc.StrictDiagnostics = true;
        doc.Add(new Paragraph("a", Symbol));
        using var ms = new MemoryStream();

        Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
    }

    [Fact]
    public void AChangeAfterASaveIsRefused()
    {
        using var doc = Page(on: false);
        doc.Add(new Paragraph("a", Symbol));
        Content(doc);

        Assert.Throws<InvalidOperationException>(() => doc.UseSymbolFontEncodings = true);
    }

    private static LayoutDocument Page(bool on) => new()
    {
        PageSize = new PdfRectangle(0, 0, 200, 200),
        Margins = new EdgeInsets(20),
        UseSymbolFontEncodings = on,
    };

    private static string Content(LayoutDocument doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return PdfTestUtil.DecompressAllFlatStreams(ms.ToArray());
    }
}
