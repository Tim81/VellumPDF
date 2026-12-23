// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A <see cref="TableRenderer"/> that is kept and saved again draws the table as it is at that save,
/// as a fresh renderer does (#894).
/// </summary>
public sealed class TableRendererReuseTests
{
    private static TextStyle S => new() { FontRef = new FontReference(Standard14.Helvetica), FontSize = 10 };

    private static Document NewDocument(double height = 120) => new()
    {
        PageSize = new PdfRectangle(0, 0, 300, height),
        Margins = new EdgeInsets(10),
        Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
    };

    // The hash of the file, or the exception the save threw.
    private static string Save(Document document)
    {
        using (document)
        {
            using var ms = new MemoryStream();
            try
            {
                document.Save(ms);
            }
            catch (InvalidOperationException e)
            {
                return e.Message;
            }
            return Convert.ToHexString(SHA256.HashData(ms.ToArray()));
        }
    }

    private static string Save(IRenderer renderer)
    {
        var document = NewDocument();
        document.Add(renderer);
        return Save(document);
    }

    // Every public way a table changes: a row, a header row, a row of another table, a cell of a row,
    // a cell of a row another table holds too, and the column widths.
    private static void Change(TableElement table, TableElement other, Random random)
    {
        switch (random.Next(7))
        {
            case 0:
                table.AddRow().AddCell("n");
                break;
            case 1:
                table.AddHeaderRow().AddCell("h");
                break;
            case 2:
                table.Add(other.AddRow().AddCell("s").AddCell(new Cell("p") { RowSpan = 1 + random.Next(4) }));
                break;
            case 3 when table.Rows.Count > 0:
                table.Rows[random.Next(table.Rows.Count)].AddCell(new Cell("m") { RowSpan = 1 + random.Next(3) });
                break;
            case 4 when other.Rows.Count > 0:
                other.Rows[random.Next(other.Rows.Count)].AddCell("q");
                break;
            case 5:
                table.SetColumnWidths(20 + random.Next(100), 20 + random.Next(100));
                break;
            default:
                table.AddRow().AddCell(new Cell("x\ny") { RowSpan = 1 + random.Next(3) }).AddCell("z");
                break;
        }
    }

    [Fact]
    public void RandomTables_aKeptRendererSavesAsAFreshOneDoes()
    {
        var different = new List<int>();
        for (var seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            var table = new TableElement { DefaultCellStyle = S };
            var other = new TableElement { DefaultCellStyle = S };
            for (var k = 3 + random.Next(15); k > 0; k--)
                Change(table, other, random);

            var kept = new TableRenderer(table);
            for (var round = 0; round < 3; round++)
            {
                if (Save(kept) != Save(new TableRenderer(table)))
                {
                    different.Add(seed);
                    break;
                }
                Change(table, other, random);
            }
        }

        Assert.Empty(different);
    }

    [Fact]
    public void AnAnchoredRunAddedBetweenTwoSaves_isPlaced()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100);
        table.AddRow().AddCell("first");

        // The link makes the save ask the renderer where its anchors are.
        string Linked(TableRenderer renderer, string anchor)
        {
            var document = NewDocument();
            document.Add(new Paragraph("go", new TextStyle { FontRef = S.FontRef, LinkAnchor = anchor }) { Anchor = "p" });
            document.Add((IRenderer)renderer);
            return Save(document);
        }

        var kept = new TableRenderer(table);
        Linked(kept, "p");
        table.AddRow().AddCell(new Cell([new TextRun("named", S) { Anchor = "a" }]));

        Assert.Equal(Linked(new TableRenderer(table), "a"), Linked(kept, "a"));
    }

    [Fact]
    public void APageReferenceAddedBetweenTwoSaves_takesTheHeightOfItsLabel()
    {
        // The label of the first measuring run fits the column beside "aaaa", and "10" does not.
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(33);
        table.AddRow().AddCell("first");

        string Referring(TableRenderer renderer)
        {
            var document = NewDocument();
            document.Add((IRenderer)renderer);
            for (var i = 0; i < 9; i++)
            {
                document.Add(new PageBreak());
                document.Add(new Paragraph("filler"));
            }
            document.Add(new Paragraph("target") { Anchor = "t" });
            return Save(document);
        }

        var kept = new TableRenderer(table);
        Referring(kept);
        table.AddRow().AddCell(new Cell([new TextRun("aaaa ", S), TextRun.PageReference("t", S)])
        {
            Padding = new EdgeInsets(0),
        });
        table.AddRow().AddCell("next");

        Assert.Equal(Referring(new TableRenderer(table)), Referring(kept));
    }

    // Forwards to a table renderer, and after its first page either changes the table and goes on
    // with the renderer it was handed, or goes on with a renderer made after the change.
    private sealed class BetweenPages(IRenderer inner, Action change, Func<IRenderer>? fresh) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);
            if (result.Status != LayoutResult.Outcome.Partial) return result;
            change();
            return LayoutResult.Partial(
                result.OccupiedArea!.Value,
                result.SplitRenderer!,
                new BetweenPages(fresh?.Invoke() ?? result.OverflowRenderer!, () => { }, null));
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Theory]
    [InlineData("row")]
    [InlineData("cell")]
    [InlineData("shared cell")]
    [InlineData("column widths")]
    [InlineData("column widths of a cut row")]
    public void AChangeBetweenTwoPages_isDrawnFromTheNextPage(string what)
    {
        string Run(bool afresh)
        {
            var other = new TableElement();
            var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
            var cut = what == "column widths of a cut row";
            // Five rows of one line fit a page, so the second page starts at row 5.
            var shared = other.AddRow().AddCell("shared");
            if (cut)
            {
                // A renderer held by another reads a line feed as a space, so the lines come from wrapping.
                table.AddRow().AddCell(string.Join(' ', Enumerable.Range(0, 60).Select(i => $"word{i}")));
            }
            else
            {
                for (var i = 0; i < 8; i++)
                    table.AddRow().AddCell($"row {i}");
                table.Add(shared);
            }

            Action change = what switch
            {
                "row" => () => table.AddRow().AddCell("added"),
                "cell" => () => table.Rows[6].AddCell("added"),
                "shared cell" => () => shared.AddCell("added"),
                _ => () => table.SetColumnWidths(40, 160),
            };
            var start = cut ? 0 : 5;
            return Save(new BetweenPages(
                new TableRenderer(table), change, afresh ? () => new TableRenderer(table, start) : null));
        }

        Assert.Equal(Run(afresh: true), Run(afresh: false));
    }

    // Runs the change after the first page is laid out and before it is drawn.
    private sealed class ChangedBeforeDraw(IRenderer inner, Action change) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);
            if (result.Status != LayoutResult.Outcome.Partial) return result;
            change();
            return result;
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Fact]
    public void ACellAddedToACutRowBeforeItsPageIsDrawn_isRefused()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
        table.AddRow().AddCell(string.Join(' ', Enumerable.Range(0, 60).Select(i => $"word{i}")));
        table.AddRow().AddCell("a").AddCell("b");
        var renderer = new ChangedBeforeDraw(new TableRenderer(table), () => table.Rows[0].AddCell("added"));

        using var document = NewDocument();
        document.Add((IRenderer)renderer);
        using var ms = new MemoryStream();
        var e = Assert.Throws<InvalidOperationException>(() => document.Save(ms));
        Assert.Equal(
            "Table row 0 had 1 cell(s) when it was cut between its lines, and cell 1 was added to it " +
            "before that page was drawn. The page has no lines for the added cell, so it would be left " +
            "out of the file. Add every cell before the row is laid out, then save a new Document.",
            e.Message);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(160)]
    public void AnUnchangedTable_isDecidedOnce(int rows)
    {
        var table = new TableElement { DefaultCellStyle = S };
        table.AddHeaderRow().AddCell("h").AddCell("i");
        for (var i = 0; i < rows; i++)
            table.AddRow().AddCell("a\nb").AddCell("c");
        var kept = new TableRenderer(table);

        var counts = new List<(int Passes, int Reused, long RowVisits, long SpanSteps)>();
        for (var save = 0; save < 2; save++)
        {
            var probe = new TableMeasureProbe();
            TableMeasureProbe.Current = probe;
            try
            {
                var document = NewDocument();
                document.Add((IRenderer)kept);
                Save(document);
            }
            finally
            {
                TableMeasureProbe.Current = null;
            }
            counts.Add((probe.Passes, probe.GridsReused, probe.RowVisits, probe.SpanSteps));
        }

        // The first save decides the layout once, and each later page takes that decision, in the
        // next save too.
        Assert.Equal((2, rows / 2 - 1, 2 * rows + 5, 0L), counts[0]);
        Assert.Equal((0, rows / 2, 2L, 0L), counts[1]);
    }
}
