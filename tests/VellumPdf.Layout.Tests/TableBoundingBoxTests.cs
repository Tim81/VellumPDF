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
    public void ASplitTableHasOneBoxForEachPage() =>
        Assert.Equal(["40 40 150 360", "40 280 150 360"], BoxesOf(Fill(Table(), 20)));

    [Fact]
    public void ARepeatedHeaderIsInTheBoxOfEachPage()
    {
        var table = Table();
        table.AddHeaderRow().AddCell("h").AddCell("i");
        Assert.Equal(["40 40 150 360", "40 240 150 360"], BoxesOf(Fill(table, 20)));
    }

    [Fact]
    public void ACutRowHasTheBoxOfItsPartOnEachPage()
    {
        var table = Table();
        table.AddRow().AddCell(string.Join("\n", Enumerable.Repeat("x", 40))).AddCell("b");
        // 26 lines fit the 320 of the first page, 8 of padding included; the other 14 follow.
        Assert.Equal(["40 40 150 360", "40 184 150 360"], BoxesOf(table));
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
}
