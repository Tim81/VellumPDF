// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>A table that a page end splits is one Table, and a cut row one TR (#285).</summary>
public sealed class TableSplitTagsTests
{
    private static readonly TextStyle Style = new() { Font = Standard14.Helvetica, FontSize = 10 };

    private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(i => "l" + i));

    // One word to a line. A table laid out without the document reads no line break of a cell.
    private static string Words(int count) => string.Join(' ', Enumerable.Repeat("wwwwwwwwwwwwwwww", count));

    private static TableElement NewTable(params double[] widths) =>
        new TableElement { DefaultCellStyle = Style }.SetColumnWidths(widths);

    private static byte[] Save(TableElement table)
    {
        using var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 100),
            Margins = new EdgeInsets(10),
            Tagged = true,
            Language = "en-US",
        };
        doc.Add(table);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void ACutRow_hasOneCellPerColumn_withOneParagraphEach()
    {
        var table = NewTable(60, 60, 60);
        table.AddRow().AddCell(Lines(20)).AddCell(Lines(20)).AddCell("x");

        var pdf = Save(table);

        Assert.True(PlacementLoopSupport.PageCount(pdf) > 2, "the row is cut more than once");
        Assert.Equal(["Table(TR(TD(P),TD(P),TD(P)))"], CaptionSupport.Subtrees(pdf, "Table"));
        // Each of the two long cells has a marked-content sequence on every page, the short one on one.
        var content = PdfTestUtil.DecompressAllFlatStreams(pdf);
        Assert.Equal(2 * PlacementLoopSupport.PageCount(pdf) + 1, Regex.Count(content, @"/P <</MCID \d+>> BDC"));
    }

    [Fact]
    public void AColumnLeftOfASpannedOne_isFilled()
    {
        var table = NewTable(60, 60, 60);
        table.AddRow().AddCell("a").AddCell("b").AddCell(new Cell("c") { RowSpan = 2 });
        table.AddRow().AddCell("d");
        for (var i = 0; i < 12; i++)
            table.AddRow().AddCell("e").AddCell("f").AddCell("g");

        var pdf = Save(table);

        // Row 1 has its own cell, then the filled column, and nothing for the column the span holds.
        var rows = CaptionSupport.Subtrees(pdf, "TR");
        Assert.Equal(14, rows.Count);
        Assert.Equal(2, Regex.Count(rows[1], "TD"));
        Assert.StartsWith(
            "Table(TR(TD(P),TD(P),TD(P)),TR(TD(P),TD", Assert.Single(CaptionSupport.Subtrees(pdf, "Table")),
            StringComparison.Ordinal);
    }

    // Rows 1 to 4 are meant for the second column. Those on a later page are drawn in the first, and
    // tagged in the second.
    [Fact]
    public void ARowUnderACutHeaderSpan_isTaggedInItsAuthorsColumn()
    {
        var table = NewTable(60, 60);
        table.AddHeaderRow().AddCell(new Cell("Name") { RowSpan = 5 }).AddCell("Value");
        for (var i = 0; i < 4; i++)
            table.AddRow().AddCell("x");
        for (var i = 0; i < 6; i++)
            table.AddRow().AddCell("a").AddCell("b");

        var pdf = Save(table);

        Assert.True(PlacementLoopSupport.PageCount(pdf) > 1);
        var rows = CaptionSupport.Subtrees(pdf, "TR");
        Assert.Contains("TR(TD,TD(P))", rows);
        Assert.DoesNotContain("TR(TD(P),TD)", rows);
    }

    // One empty TD for a stretch of columns, with a ColSpan for its width: under a cut header span,
    // and at the end of a short row.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStretchOfTwoColumns_isOneEmptyCell(bool underACutHeader)
    {
        var table = NewTable(60, 60, 60);
        if (underACutHeader)
        {
            table.AddHeaderRow().AddCell(new Cell("h") { RowSpan = 5, ColSpan = 2 }).AddCell("v");
            for (var i = 0; i < 4; i++)
                table.AddRow().AddCell("x");
        }

        for (var i = 0; i < 12; i++)
        {
            var row = table.AddRow().AddCell("a");
            if (underACutHeader || i != 9) row.AddCell("b").AddCell("c");
        }

        var pdf = Save(table);

        var empty = Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Where(d => Regex.IsMatch(d, @"/S /TD\b") && !d.Contains("/K ", StringComparison.Ordinal))
            .ToList();
        var rows = CaptionSupport.Subtrees(pdf, "TR");
        Assert.NotEmpty(empty);
        Assert.Equal(underACutHeader ? rows.Count(r => r == "TR(TD,TD(P))") : 1, empty.Count);
        Assert.All(empty, d => Assert.Contains("/ColSpan 2", d, StringComparison.Ordinal));
    }

    // A row short by itself, under no header span, is filled at its end.
    [Fact]
    public void ARowShortByItself_isFilledAtItsEnd()
    {
        var table = NewTable(60, 60);
        for (var i = 0; i < 12; i++)
        {
            var row = table.AddRow().AddCell("a");
            if (i != 9) row.AddCell("b");
        }

        Assert.Equal("TR(TD(P),TD)", CaptionSupport.Subtrees(Save(table), "TR")[9]);
    }

    // A cell whose first line comes on a later page than the row's: one cell, with its paragraph there.
    [Fact]
    public void ACellThatStartsOnALaterPage_isOneCellWithItsParagraph()
    {
        var table = NewTable(100, 100);
        for (var i = 0; i < 3; i++)
            table.AddRow().AddCell("a").AddCell("b");
        var large = new TextStyle { Font = Standard14.Helvetica, FontSize = 40 };
        table.AddRow().AddCell(Lines(20)).AddCell(new Cell("L") { Style = large });

        var rows = CaptionSupport.Subtrees(Save(table), "TR");

        Assert.Equal(4, rows.Count);
        Assert.Equal("TR(TD(P),TD(P))", rows[3]);
    }

    // The restarted row is cut again: its second page is a tail with no line drawn before.
    [Fact]
    public void ARowRestartedAtAnotherWidthAndCutAgain_startsOneNewRow()
    {
        var table = new TableElement { DefaultCellStyle = Style };
        table.AddRow().AddCell(Words(20));
        var box = new LayoutBox(0, 0, 200, 60);
        var first = new TableRenderer(table).Layout(new LayoutContext(box) { FreshPageArea = box });
        var narrower = new LayoutBox(0, 0, 150, 60);
        var second = first.OverflowRenderer!.Layout(new LayoutContext(narrower) { FreshPageArea = narrower });
        using var pdf = new PdfDocument { Tagged = true };
        foreach (var (piece, area) in new[] { (first.SplitRenderer!, box), (second.SplitRenderer ?? first.OverflowRenderer!, narrower) })
        {
            var page = pdf.AddPage(new PdfRectangle(0, 0, 200, 100));
            var canvas = new PdfCanvas(page);
            piece.Draw(new DrawContext(canvas, area, new RendererContext(page, pdf), pdf, page));
            canvas.Finish();
        }

        using var ms = new MemoryStream();
        pdf.Save(ms);

        Assert.Equal(["Table(TR(TD(P)),TR(TD(P)))"], CaptionSupport.Subtrees(ms.ToArray(), "Table"));
    }

    // Draws the first piece and throws where the second is drawn.
    private sealed class FailsAtTheSecondPiece(IRenderer inner, bool first = true) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);
            return result.Status != LayoutResult.Outcome.Partial
                ? result
                : LayoutResult.Partial(result.OccupiedArea!.Value, result.SplitRenderer!,
                    new FailsAtTheSecondPiece(result.OverflowRenderer!, first: false));
        }

        public void Draw(DrawContext context)
        {
            if (!first) throw new InvalidOperationException("the second piece");
            inner.Draw(context);
        }
    }

    // A table keeps nothing of a document it was saved to, a save that stopped between two of its
    // pieces included.
    [Fact]
    public void ATableSavedAgain_hasTheSameTree()
    {
        var table = NewTable(60, 60);
        table.AddHeaderRow().AddCell(new Cell("h") { RowSpan = 5 }).AddCell("v");
        for (var i = 0; i < 4; i++)
            table.AddRow().AddCell("x");
        for (var i = 0; i < 8; i++)
            table.AddRow().AddCell("a").AddCell("b");
        var first = CaptionSupport.Subtrees(Save(table), "Table");
        using (var failing = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 100),
            Margins = new EdgeInsets(10),
            Tagged = true,
            Language = "en-US",
        })
        {
            failing.Add((IRenderer)new FailsAtTheSecondPiece(new TableRenderer(table)));
            var thrown = Assert.Throws<InvalidOperationException>(() => failing.Save(new MemoryStream()));
            Assert.Equal("the second piece", thrown.Message);
        }

        Assert.Equal(first, CaptionSupport.Subtrees(Save(table), "Table"));
    }

    // Makes a change before each later page is laid out.
    private sealed class ChangedBeforeEachPage(IRenderer inner, Action change, bool first = true) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            if (!first) change();
            var result = inner.Layout(context);
            return result.Status != LayoutResult.Outcome.Partial
                ? result
                : LayoutResult.Partial(result.OccupiedArea!.Value, result.SplitRenderer!,
                    new ChangedBeforeEachPage(result.OverflowRenderer!, change, first: false));
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    // What was read of the rows under a cut span is read again when they change between two pages.
    [Theory]
    [InlineData("later cell", "TR(TD(P),TD(P))")]
    [InlineData("earlier cell", "TR(TD(P),TD)")]
    [InlineData("column widths", "TR(TD,TD(P))")]
    public void ATableChangedBetweenPages_savesTagged(string what, string lastRow)
    {
        var table = NewTable(100, 100);
        table.AddHeaderRow().AddCell(new Cell("h") { RowSpan = 50 }).AddCell("v");
        for (var i = 0; i < 20; i++)
            table.AddRow().AddCell("x");
        var changes = 0;
        Action change = () =>
        {
            if (++changes != 2) return;
            if (what == "later cell") table.Rows[^1].AddCell("y");
            // A second cell in a row under the span, which then fits no free column: the rows under
            // the span are read again and tagged as drawn.
            else if (what == "earlier cell") table.Rows[1].AddCell("y");
            else table.SetColumnWidths(90, 90);
        };
        using var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 100),
            Margins = new EdgeInsets(10),
            Tagged = true,
            Language = "en-US",
        };
        doc.Add((IRenderer)new ChangedBeforeEachPage(new TableRenderer(table), change));
        using var ms = new MemoryStream();

        doc.Save(ms);

        Assert.True(changes >= 2);
        Assert.Single(CaptionSupport.Subtrees(ms.ToArray(), "Table"));
        // The last row is tagged from the table as it was when its page was laid out.
        Assert.Equal(lastRow, CaptionSupport.Subtrees(ms.ToArray(), "TR")[^1]);
    }

    // The two pieces of a six-row table in a box that holds some of them, drawn by hand onto pages of
    // their own in the order given (0 the part that fits, 1 the rest).
    private static List<int> RowsPerTable(params int[] order)
    {
        var table = NewTable(100);
        for (var i = 0; i < 6; i++)
            table.AddRow().AddCell("r" + i);
        var box = new LayoutBox(0, 0, 200, 60);
        var result = new TableRenderer(table).Layout(new LayoutContext(box));
        var pieces = new[] { result.SplitRenderer!, result.OverflowRenderer! };
        Assert.Equal(LayoutResult.Outcome.Full, pieces[1].Layout(new LayoutContext(box)).Status);
        using var pdf = new PdfDocument { Tagged = true };
        foreach (var index in order)
        {
            var page = pdf.AddPage(new PdfRectangle(0, 0, 200, 100));
            var canvas = new PdfCanvas(page);
            pieces[index].Draw(new DrawContext(canvas, box, new RendererContext(page, pdf), pdf, page));
            canvas.Finish();
        }

        using var ms = new MemoryStream();
        pdf.Save(ms);
        return [.. CaptionSupport.Subtrees(ms.ToArray(), "Table").Select(t => Regex.Count(t, @"TR\("))];
    }

    [Fact]
    public void ThePiecesInOrder_areOneTable() => Assert.Equal([6], RowsPerTable(0, 1));

    [Fact]
    public void APieceDrawnTwice_startsATableOfItsOwn()
    {
        var tables = RowsPerTable(0, 1, 1);

        Assert.Equal(2, tables.Count);
        Assert.Equal(6, tables.Max());
        Assert.InRange(tables.Min(), 1, 5);
    }

    [Fact]
    public void APieceDrawnBeforeTheOneItFollows_isATableOfItsOwn()
    {
        var tables = RowsPerTable(1, 0);

        Assert.Equal(2, tables.Count);
        Assert.Equal(6, tables.Sum());
    }

    // The rest of a cut row, laid out at another width, starts again from its first line: a TR of its
    // own, so that no paragraph holds the text twice.
    [Fact]
    public void ACutRowResumedAtAnotherWidth_startsARowOfItsOwn()
    {
        var table = new TableElement { DefaultCellStyle = Style };
        table.AddRow().AddCell(Words(20));
        var box = new LayoutBox(0, 0, 200, 60);
        var result = new TableRenderer(table).Layout(new LayoutContext(box) { FreshPageArea = box });
        var wider = new LayoutBox(0, 0, 150, 1000);
        var rest = result.OverflowRenderer!;
        Assert.Equal(LayoutResult.Outcome.Full, rest.Layout(new LayoutContext(wider)).Status);
        using var pdf = new PdfDocument { Tagged = true };
        foreach (var (piece, area) in new[] { (result.SplitRenderer!, box), (rest, wider) })
        {
            var page = pdf.AddPage(new PdfRectangle(0, 0, 200, 1100));
            var canvas = new PdfCanvas(page);
            piece.Draw(new DrawContext(canvas, area, new RendererContext(page, pdf), pdf, page));
            canvas.Finish();
        }

        using var ms = new MemoryStream();
        pdf.Save(ms);

        Assert.Equal(["Table(TR(TD(P)),TR(TD(P)))"], CaptionSupport.Subtrees(ms.ToArray(), "Table"));
    }
}
