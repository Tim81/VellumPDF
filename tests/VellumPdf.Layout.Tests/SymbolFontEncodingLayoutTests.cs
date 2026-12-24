// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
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
    public void AKeptParagraphWithNoSymbolFontKeepsItsLines()
    {
        var text = string.Join(' ', Enumerable.Repeat("a", 60));
        var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 10 };
        var renderer = new ParagraphRenderer(new Paragraph(text, style));
        using var off = Page(on: false);
        off.Add(renderer);
        var first = Lines(Content(off));
        using var on = Page(on: true);
        on.PageSize = new PdfRectangle(0, 0, 300, 200);
        on.Add(renderer);
        using var fresh = Page(on: true);
        fresh.PageSize = new PdfRectangle(0, 0, 300, 200);
        fresh.Add(new Paragraph(text, style));

        // 60 words are about 500 points: four lines of 160, two of 260.
        Assert.Equal(4, first);
        Assert.Equal(4, Lines(Content(on)));
        Assert.Equal(2, Lines(Content(fresh)));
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

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
        Assert.Contains("UnencodableCharacter", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AChangeAfterASaveIsRefused()
    {
        using var doc = Page(on: false);
        doc.Add(new Paragraph("a", Symbol));
        Content(doc);

        Assert.Throws<InvalidOperationException>(() => doc.UseSymbolFontEncodings = true);
    }

    // Values of the layout with the setting on, one for each place that measures. Alpha is 6.31
    // wide and a space 2.5; the content box is 160 wide and starts at x 20.

    [Fact]
    public void ACellWrapsAndRightAlignsByTheFontsWidths()
    {
        using var doc = Page(on: true);
        // In a 60 point column with 6 points of padding each side, 48 points hold five alphas
        // (41.55) and not six (50.36). The second line holds the other three (23.93).
        var table = new TableElement().SetColumnWidths(60);
        table.AddRow().AddCell(new Cell(string.Join(' ', Enumerable.Repeat("\u03B1", 8)))
        {
            Style = Symbol,
            Alignment = HorizontalAlignment.Right,
        });
        doc.Add(table);

        var content = Content(doc);

        Assert.Equal(32.45, X(content, "a a a a a"), 2);
        Assert.Equal(50.07, X(content, "a a a"), 2);
    }

    [Fact]
    public void AnAutomaticColumnIsSizedByTheFontsWidths()
    {
        using var doc = Page(on: true);
        // The widest lines are 6.31 and 85.6, with 12 points of padding each: the first column takes
        // 160 * 18.31 / 115.91 = 25.28 points, and the second cell's text starts 6 after it.
        var table = new TableElement();
        table.AddRow()
            .AddCell(new Cell("\u03B1") { Style = Symbol })
            .AddCell(new Cell(string.Join(' ', Enumerable.Repeat("\u03B1", 10))) { Style = Symbol });
        doc.Add(table);

        Assert.Equal(51.28, X(Content(doc), "a a a a a a a a a a"), 1);
    }

    [Fact]
    public void ACellsLinkCoversTheWidthItsTextIsDrawnAt()
    {
        using var doc = Page(on: true);
        var linked = new TextStyle
        {
            Font = Standard14.Symbol,
            FontSize = 10,
            LinkUri = "https://example.com/",
        };
        var table = new TableElement().SetColumnWidths(60);
        table.AddRow().AddCell(new Cell([new TextRun("\u03B1\u03B1", linked)]));
        doc.Add(table);
        using var ms = new MemoryStream();
        doc.Save(ms);

        var rect = Regex.Match(Encoding.Latin1.GetString(ms.ToArray()), @"/Rect \[\s*(\S+) \S+ (\S+) \S+?\s*\]");

        Assert.True(rect.Success);
        Assert.Equal(12.62, Number(rect.Groups[2].Value) - Number(rect.Groups[1].Value), 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABandIsCutByTheFontsWidths(bool zoned)
    {
        using var doc = Page(on: true);
        var alphas = new string('\u03B1', 40);
        doc.Footer = zoned
            ? new RunningBand(BandZone.Empty, BandZone.Empty, new BandZone(alphas, Symbol))
            : new RunningBand(alphas, Symbol);
        doc.Add(new Paragraph("x"));

        var content = Content(doc);

        // 25 alphas are 157.75 wide and 26 are 164.06.
        Assert.Contains("(" + new string('a', 25) + ") Tj", content, StringComparison.Ordinal);
        Assert.Single(doc.BandTruncations);
    }

    [Fact]
    public void ADecimalTabAlignsByTheFontsWidths()
    {
        using var doc = Page(on: true);
        // The two alphas before the full stop are 12.62, so the text starts that far left of the
        // stop at 100.
        doc.Add(new Paragraph("\t\u03B1\u03B1.\u03B1", Symbol)
        {
            TabStops = [new TabStop(100, TabAlignment.Decimal)],
        });

        Assert.Equal(107.38, X(Content(doc), "aa.a"), 2);
    }

    [Fact]
    public void ALongWordIsBrokenByTheFontsWidths()
    {
        using var doc = Page(on: true);
        doc.Add(new Paragraph(new string('\u03B1', 40), Symbol));

        var content = Content(doc);

        Assert.Equal(
            [25, 15],
            Regex.Matches(content, @"\((a+)\) Tj").Select(m => m.Groups[1].Length));
    }

    [Fact]
    public void ADirectCodeForTheSpaceIsStretchedLikeOne()
    {
        using var doc = Page(on: true);
        doc.Add(new Paragraph("\u03B1\uF020\u03B1 \u03B1 " + new string('\u03B1', 24), Symbol)
        {
            Alignment = HorizontalAlignment.Justify,
        });

        Assert.Equal("68.035", Regex.Match(Content(doc), @"(\S+) Tw").Groups[1].Value);
    }

    [Theory]
    [InlineData(Standard14.ZapfDingbats, ListStyle.OrderedDecimal, true)]
    [InlineData(Standard14.Symbol, ListStyle.OrderedAlpha, true)]
    [InlineData(Standard14.Symbol, ListStyle.OrderedDecimal, false)]
    [InlineData(Standard14.ZapfDingbats, ListStyle.Unordered, false)]
    public void ANumberedListThatLosesItsNumbersIsReported(Standard14 font, ListStyle listStyle, bool reported)
    {
        using var doc = Page(on: true);
        var text = new TextStyle { Font = font, FontSize = 10 };
        var letter = font == Standard14.Symbol ? "\u03B1" : "\u2713";
        doc.Add(new ListElement(listStyle) { DefaultStyle = text }.Add(letter, text));

        Content(doc);

        Assert.Equal(reported, doc.Diagnostics.Any(d => d.Code == LayoutDiagnosticCode.UnencodableCharacter));
    }

    [Fact]
    public void AKeptTableRendererIsMeasuredForEachDocument()
    {
        var renderer = new TableRenderer(StringTable());
        using var off = Page(on: false);
        off.Add(renderer);
        Content(off);
        using var on = Page(on: true);
        on.Add(renderer);
        using var fresh = Page(on: true);
        fresh.Add(new TableRenderer(StringTable()));

        Assert.Equal(Content(fresh), Content(on));
    }

    // Modes: the renderer's own thread, a pool thread, a thread of its own.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ARendererThatLaysOutOnAnotherThreadMeasuresTheSame(int mode)
    {
        using var doc = Page(on: true);
        doc.Add(new Caller(Alphas, layout => mode switch
        {
            0 => layout(),
            1 => OnPoolThread(layout),
            _ => Start(layout)(),
        }));

        Assert.Equal(3, Lines(Content(doc)));
    }

    [Fact]
    public void TwoDocumentsLaidOutAtOnceEachKeepTheirOwnSetting()
    {
        using var meet = new Barrier(2);
        LayoutResult Meet(Func<LayoutResult> layout)
        {
            // Both layouts are in progress here, or the wait ends the test.
            Assert.True(meet.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
            var result = layout();
            Assert.True(meet.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
            return result;
        }

        using var on = Page(on: true);
        using var off = Page(on: false);
        on.Add(new Caller(Alphas, Meet));
        off.Add(new Caller(Alphas, Meet));
        var other = Start(() => Lines(Content(off)));

        Assert.Equal(3, Lines(Content(on)));
        Assert.Equal(1, other());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASaveInsideALayoutLeavesTheOuterSettingAsItWas(bool outer)
    {
        using var doc = Page(on: outer);
        var inner = 0;
        doc.Add(new Caller(Alphas, layout =>
        {
            using var nested = Page(on: !outer);
            nested.Add(new Paragraph(Alphas, Symbol));
            inner = Lines(Content(nested));
            return layout();
        }));

        Assert.Equal(outer ? 3 : 1, Lines(Content(doc)));
        Assert.Equal(outer ? 1 : 3, inner);
    }

    [Fact]
    public void ALayoutThatThrowsLeavesNoSettingBehind()
    {
        using var doc = Page(on: true);
        doc.Add(new Caller(Alphas, _ => throw new InvalidOperationException("layout")));

        Assert.Throws<InvalidOperationException>(() => Content(doc));

        Assert.False(FontReference.BuiltInSymbolEncodings);
        using var off = Page(on: false);
        off.Add(new Paragraph(Alphas, Symbol));
        Assert.Equal(1, Lines(Content(off)));
    }

    // A renderer of a caller's that lays a Symbol paragraph out in a way of the caller's choosing.
    private sealed class Caller(string text, Func<Func<LayoutResult>, LayoutResult> run) : IRenderer
    {
        private readonly ParagraphRenderer _inner = new(new Paragraph(text, Symbol));

        public LayoutResult Layout(LayoutContext context) => run(() => _inner.Layout(context));

        public void Draw(DrawContext ctx) => _inner.Draw(ctx);
    }

    private static LayoutResult OnPoolThread(Func<LayoutResult> layout) => Task.Run(layout).GetAwaiter().GetResult();

    // Starts the work on a thread of its own, and returns what waits for it and hands back its
    // result or its exception.
    private static Func<T> Start<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.Start();
        return () =>
        {
            thread.Join();
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            return result;
        };
    }

    private static TableElement StringTable()
    {
        var table = new TableElement();
        table.AddRow().AddCell(new Cell(Alphas) { Style = Symbol });
        return table;
    }

    private static int Lines(string content) =>
        Regex.Matches(content, @"(?m)^1 0 0 1 \S+ (\S+) Tm").Select(m => m.Groups[1].Value).Distinct().Count();

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    // The x of the text matrix before the string shown.
    private static double X(string content, string shown)
    {
        var match = Regex.Match(content, @"1 0 0 1 (\S+) \S+ Tm\s+\(" + Regex.Escape(shown) + @"\) Tj");
        Assert.True(match.Success, content);
        return Number(match.Groups[1].Value);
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
