// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The <c>/BBox</c> of the Table elements Layout writes (#587; ISO 32000-1, 14.8.5.4.3, Table 344). The page is
/// 300 by 400 with margins of 40, so the content box runs from x 40 to 260 and its top is at y 360. Cells are
/// 10 pt Helvetica with the default padding, so a row of one line is 4 + 12 + 4 = 20 high.
/// </summary>
public sealed class TableBoundingBoxTests
{
    private static readonly TextStyle Ten = new() { FontSize = 10 };

    private static Document Doc(bool tagged = true)
    {
        var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 400), Margins = new EdgeInsets(40) };
        doc.Tagged = tagged;
        doc.Language = "en-US";
        return doc;
    }

    private static TableElement Table(
        Caption? caption = null, CaptionPlacement placement = CaptionPlacement.Before, double borderWidth = 0.5,
        EdgeInsets? margins = null, params double[] widths)
    {
        var table = new TableElement
        {
            DefaultCellStyle = Ten,
            Caption = caption,
            CaptionPlacement = placement,
            BorderWidth = borderWidth,
            Margins = margins ?? EdgeInsets.Zero,
        };
        table.SetColumnWidths(widths.Length == 0 ? [50, 60] : widths);
        return table;
    }

    private static TableElement Fill(TableElement table, int rows)
    {
        for (var i = 0; i < rows; i++)
            table.AddRow().AddCell("a").AddCell("b");
        return table;
    }

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>The four numbers of each Table's Layout BBox as written, or "none" for one with no /A.</summary>
    private static string[] Boxes(byte[] pdf) =>
    [
        .. Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Where(d => d.Contains("/Type /StructElem", StringComparison.Ordinal) && Regex.IsMatch(d, @"/S /Table\b"))
            .Select(d =>
            {
                if (!Regex.IsMatch(d, @"/A\b")) return "none";
                var box = Regex.Match(d, @"/A <<\s*/O /Layout\s*/BBox \[([^\]]*)\]\s*>>");
                return box.Success ? box.Groups[1].Value : "other";
            }),
    ];

    private static string[] BoxesOf(TableElement table)
    {
        using var doc = Doc();
        doc.Add(table);
        return Boxes(Save(doc));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(8.0)]
    public void TheBoxIsTheUnionOfTheCells(double borderWidth) =>
        Assert.Equal(["40 320 150 360"], BoxesOf(Fill(Table(borderWidth: borderWidth), 2)));

    [Fact]
    public void TheBoxLeavesOutTheMargins() =>
        Assert.Equal(["46 314 156 354"], BoxesOf(Fill(Table(margins: new EdgeInsets(6)), 2)));

    [Fact]
    public void ARowSpanAndAColumnSpanAreInTheBox()
    {
        var table = Table();
        table.AddRow().AddCell(new Cell("wide") { ColSpan = 2 });
        table.AddRow().AddCell(new Cell("tall") { RowSpan = 2 }).AddCell("b");
        table.AddRow().AddCell("c");
        Assert.Equal(["40 300 150 360"], BoxesOf(table));
    }

    [Fact]
    public void ACaptionBeforeTheRowsIsInTheBox() =>
        // The caption is 12 high and its gap 6, so two rows run from 58 to 98 below the top of the page area.
        Assert.Equal(["40 302 150 360"], BoxesOf(Fill(Table(new Caption("T", Ten)), 2)));

    [Fact]
    public void ACaptionAfterTheRowsIsInTheBoxWithItsDescenders() =>
        // The caption starts 46 below the top. Its baseline is 10 lower and Helvetica's box ends 2.25 under
        // that, 0.25 past the caption's own 12.
        Assert.Equal(["40 301.75 150 360"], BoxesOf(Fill(Table(new Caption("T", Ten), CaptionPlacement.After), 2)));

    [Fact]
    public void ATableOverTwoPagesHasNoBox() =>
        Assert.Equal(["none"], BoxesOf(Fill(Table(), 20)));

    [Fact]
    public void ATableOverTwoPagesWithARepeatedHeaderHasNoBox()
    {
        var table = Table();
        table.AddHeaderRow().AddCell("h").AddCell("i");
        Assert.Equal(["none"], BoxesOf(Fill(table, 20)));
    }

    [Fact]
    public void ARowCutOverTwoPagesLeavesNoBox()
    {
        var table = Table();
        table.AddRow().AddCell(string.Join("\n", Enumerable.Repeat("x", 40))).AddCell("b");
        // 26 lines fit the 320 of the first page, 8 of padding included; the other 14 follow.
        Assert.Equal(["none"], BoxesOf(table));
    }

    [Fact]
    public void TextThatLeavesItsCellIsInTheBox()
    {
        // The cell is 14 wide with 12 of padding, and a W of 10 pt Helvetica is 9.44 wide from x 46.
        var table = Table(widths: [14]);
        table.AddRow().AddCell("W");
        Assert.Equal(["40 340 55.44 360"], BoxesOf(table));
    }

    [Fact]
    public void ADescenderBelowATightCellIsInTheBox()
    {
        var table = Table(widths: [50]);
        table.AddRow().AddCell(new Cell("g")
        {
            Padding = new EdgeInsets(0),
            Style = new TextStyle { FontSize = 10, Leading = 2 },
        });
        // The row is 2 high; the baseline is 10 below its top and Helvetica's box ends 2.25 under it.
        Assert.Equal(["40 347.75 90 360"], BoxesOf(table));
    }

    [Fact]
    public void AnUntaggedTableWritesNoElement()
    {
        using var doc = Doc(tagged: false);
        doc.Add(Fill(Table(), 2));
        Assert.Empty(Boxes(Save(doc)));
    }

    private sealed class Wrapper(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext ctx) => inner.Layout(ctx);

        public void Draw(DrawContext ctx)
        {
            ctx.Canvas.SaveState().Concat(1, 0, 0, 1, 10, 0);
            inner.Draw(ctx);
            ctx.Canvas.RestoreState();
        }
    }

    [Fact]
    public void ATableDrawnInsideACallersTransformHasNoBoxAndTheNextOneHasOne()
    {
        using var doc = Doc();
        doc.Add(new Wrapper(new TableRenderer(Fill(Table(), 2))));
        doc.Add(Fill(Table(), 2));
        Assert.Equal(["none", "40 280 150 320"], Boxes(Save(doc)));
    }

    [Fact]
    public void ARunThatLeavesItsCellIsInTheBox()
    {
        var table = Table(widths: [14]);
        table.AddRow().AddCell(new Cell([new TextRun("W", Ten)]));
        Assert.Equal(["40 340 55.44 360"], BoxesOf(table));
    }

    // DejaVu Sans' box runs from 2524 to -948 of 2048 units, so at 10 pt from 12.32422 above the
    // baseline to 4.62891 below it.
    private static TextStyle DejaVu(Document doc) =>
        new() { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10 };

    // U+0436 is not in Helvetica's encoding, so the DejaVu fallback draws it.
    private static TextStyle HelveticaThenDejaVu(Document doc) =>
        new() { FontSize = 10, FallbackFonts = [doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes)] };

    private static TableElement TightCell(Cell cell)
    {
        var table = Table(widths: [50]);
        table.AddRow().AddCell(cell);
        return table;
    }

    [Fact]
    public void AnAscenderAboveATightCellIsInTheBox()
    {
        using var doc = Doc();
        // The row is 12 high and the baseline 10 below its top.
        doc.Add(TightCell(new Cell("g") { Padding = new EdgeInsets(0), Style = DejaVu(doc) }));
        Assert.Equal(["40 345.37109 90 362.32422"], Boxes(Save(doc)));
    }

    [Fact]
    public void AFallbackFontInACellLineIsInTheBox()
    {
        using var doc = Doc();
        doc.Add(TightCell(new Cell("\u0436") { Padding = new EdgeInsets(0), Style = HelveticaThenDejaVu(doc) }));
        Assert.Equal(["40 345.37109 90 362.32422"], Boxes(Save(doc)));
    }

    [Fact]
    public void AFallbackFontInACellRunIsInTheBox()
    {
        using var doc = Doc();
        var run = new TextRun("\u0436", HelveticaThenDejaVu(doc));
        doc.Add(TightCell(new Cell([run]) { Padding = new EdgeInsets(0) }));
        Assert.Equal(["40 345.37109 90 362.32422"], Boxes(Save(doc)));
    }

    [Fact]
    public void AFallbackFontThatDrawsNothingOfTheLineLeavesTheBox()
    {
        using var doc = Doc();
        doc.Add(TightCell(new Cell("g")
        {
            Padding = new EdgeInsets(0),
            Style = HelveticaThenDejaVu(doc),
        }));
        // Helvetica draws the g: 9.31 above the baseline stays inside the row, 2.25 below it too.
        Assert.Equal(["40 347.75 90 360"], Boxes(Save(doc)));
    }

    [Fact]
    public void AnAscenderAboveACaptionIsInTheBox()
    {
        using var doc = Doc();
        doc.Add(Fill(Table(new Caption("T", DejaVu(doc))), 2));
        Assert.Equal(["40 302 150 362.32422"], Boxes(Save(doc)));
    }

    [Fact]
    public void AFallbackFontsDescenderIsInTheBox()
    {
        using var doc = Doc();
        // The baseline is 56 below the top.
        doc.Add(Fill(Table(new Caption("\u0436", HelveticaThenDejaVu(doc)), CaptionPlacement.After), 2));
        Assert.Equal(["40 299.37109 150 360"], Boxes(Save(doc)));
    }

    [Fact]
    public void ACaptionOfTwoSizesHangsFromTheLargest()
    {
        var caption = new Caption([new TextRun("T", Ten), new TextRun("U", new TextStyle { FontSize = 20 })]);
        // The line is 24 high with its baseline at 20, and 20 pt Helvetica ends 4.5 under it.
        Assert.Equal(["40 289.5 150 360"], BoxesOf(Fill(Table(caption, CaptionPlacement.After), 2)));
    }

    [Fact]
    public void ACaptionOfTwoLinesHangsFromItsLastLine() =>
        Assert.Equal(["40 289.75 150 360"], BoxesOf(Fill(Table(new Caption("T\nU", Ten), CaptionPlacement.After), 2)));

    [Theory]
    [InlineData(CaptionPlacement.Before)]
    [InlineData(CaptionPlacement.After)]
    public void ACaptionedTableOverTwoPagesHasNoBox(CaptionPlacement placement) =>
        Assert.Equal(["none"], BoxesOf(Fill(Table(new Caption("T", Ten), placement), 20)));

    // Two pieces of 40 points each, two rows to a piece.
    [Theory]
    [InlineData(false, "40 320 150 360")]
    [InlineData(true, "40 260 150 360")]
    public void PiecesOnOnePageShareOneBox(bool drawBoth, string expected)
    {
        var first = new LayoutBox(40, 40, 220, 45);
        var second = new LayoutBox(40, 100, 220, 200);
        var split = new TableRenderer(Fill(Table(), 4)).Layout(new LayoutContext(first));
        Assert.Equal(LayoutResult.Outcome.Partial, split.Status);
        Assert.Equal(LayoutResult.Outcome.Full, split.OverflowRenderer!.Layout(new LayoutContext(second)).Status);
        using var pdf = new PdfDocument { Tagged = true };
        var page = pdf.AddPage(new PdfRectangle(0, 0, 300, 400));
        var canvas = new PdfCanvas(page);
        // A DrawContext takes the bounds of the page, not the box the piece was laid out in.
        var bounds = new LayoutBox(0, 0, 300, 400);
        split.SplitRenderer!.Draw(new DrawContext(canvas, bounds, new RendererContext(page, pdf), pdf, page));
        if (drawBoth)
            split.OverflowRenderer!.Draw(new DrawContext(canvas, bounds, new RendererContext(page, pdf), pdf, page));
        canvas.Finish();
        using var ms = new MemoryStream();
        pdf.Save(ms);
        Assert.Equal([expected], Boxes(ms.ToArray()));
    }

    private sealed class Twice(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext ctx) => inner.Layout(ctx);

        public void Draw(DrawContext ctx)
        {
            inner.Draw(ctx);
            inner.Draw(ctx);
        }
    }

    [Fact]
    public void ATableDrawnTwiceHasABoxEachTime()
    {
        using var doc = Doc();
        doc.Add(new Twice(new TableRenderer(Fill(Table(), 2))));
        Assert.Equal(["40 320 150 360", "40 320 150 360"], Boxes(Save(doc)));
    }

    [Fact]
    public void AKeptRendererTakesTheBoxOfTheTableAsItIsAtEachSave()
    {
        var table = Fill(Table(), 2);
        var renderer = new TableRenderer(table);
        string[] SaveOne()
        {
            using var doc = Doc();
            doc.Add(renderer);
            return Boxes(Save(doc));
        }

        Assert.Equal(["40 320 150 360"], SaveOne());
        Fill(table, 1);
        Assert.Equal(["40 300 150 360"], SaveOne());

        // Narrower columns: a box kept from an earlier save would still reach x 150.
        table.SetColumnWidths(30, 40);
        Assert.Equal(["40 300 110 360"], SaveOne());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnExtentWithANumberThatIsNotFiniteGivesNoBox(double number)
    {
        using var pdf = new PdfDocument();
        var page = pdf.AddPage();
        var draw = new DrawContext(
            new PdfCanvas(page), new LayoutBox(0, 0, 300, 400), new RendererContext(page, pdf), pdf, page);
        var extent = new TableExtent();
        extent.Add(0, 0, 1, 1);
        extent.Add(number, 0, 1, 1);
        Assert.Null(extent.Box(draw));
    }
}
