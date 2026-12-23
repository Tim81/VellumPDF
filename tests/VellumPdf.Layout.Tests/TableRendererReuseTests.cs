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

    [Theory]
    [InlineData("heading title", false)]
    [InlineData("heading title", true)]
    [InlineData("caption", false)]
    [InlineData("caption", true)]
    public void AReferenceWhoseTextDiffersInTheNextSave_isLaidOutAgain(string kind, bool longFirst)
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(60);
        var reference = kind == "caption"
            ? TextRun.CaptionReference("t", S)
            : TextRun.HeadingReference("t", S, includeTitle: true);
        table.AddRow().AddCell(new Cell([new TextRun("see ", S), reference]));
        table.AddRow().AddCell("next");

        string Referring(TableRenderer renderer, bool isLong)
        {
            var document = NewDocument(300);
            document.HeadingNumbering = new HeadingNumbering();
            document.CaptionNumbering = new CaptionNumbering
            {
                Tables = new CaptionCounter { Label = isLong ? "A rather long label for a table" : "T" },
            };
            document.Add((IRenderer)renderer);
            if (kind == "caption")
            {
                var target = new TableElement { DefaultCellStyle = S, Caption = new Caption("c", S), Anchor = "t" };
                target.AddRow().AddCell("x");
                document.Add(target);
            }
            else
            {
                var title = isLong ? "A long title of many words that wraps over lines" : "T";
                document.Add(new Heading(title, S) { Anchor = "t" });
            }
            return Save(document);
        }

        var kept = new TableRenderer(table);
        Referring(kept, longFirst);

        Assert.Equal(Referring(new TableRenderer(table), !longFirst), Referring(kept, !longFirst));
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
    public void AChangeBetweenTwoPages_isDrawnFromTheNextPage(string what)
    {
        string Run(bool afresh)
        {
            var other = new TableElement();
            var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
            // Five rows of one line fit a page, so the second page starts at row 5.
            var shared = other.AddRow().AddCell("shared");
            for (var i = 0; i < 8; i++)
                table.AddRow().AddCell($"row {i}");
            table.Add(shared);

            Action change = what switch
            {
                "row" => () => table.AddRow().AddCell("added"),
                "cell" => () => table.Rows[6].AddCell("added"),
                "shared cell" => () => shared.AddCell("added"),
                _ => () => table.SetColumnWidths(40, 160),
            };
            return Save(new BetweenPages(
                new TableRenderer(table), change, afresh ? () => new TableRenderer(table, 5) : null));
        }

        Assert.Equal(Run(afresh: true), Run(afresh: false));
    }

    // Runs the change before each later page is laid out.
    private sealed class ChangedOnEveryPage(
        IRenderer inner, Action change, int[] calls, bool first, int most = 20) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            Assert.InRange(++calls[0], 1, most);
            if (!first) change();
            var result = inner.Layout(context);
            return result.Status != LayoutResult.Outcome.Partial
                ? result
                : LayoutResult.Partial(result.OccupiedArea!.Value, result.SplitRenderer!,
                    new ChangedOnEveryPage(result.OverflowRenderer!, change, calls, first: false, most));
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    // A row being continued keeps the lines and the widths it was cut with. Were it laid out again
    // after each change, a renderer that makes one on every page would never get past it.
    [Theory]
    [InlineData("cell")]
    [InlineData("column widths")]
    public void AChangeOnEveryPageOfACutRow_doesNotStartTheRowAgain(string what)
    {
        string Run(bool changing)
        {
            var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100);
            table.AddRow().AddCell(string.Join(' ', Enumerable.Range(0, 60).Select(i => $"word{i}")));
            var width = 100;
            Action change = !changing ? () => { }
            : what == "cell" ? () => table.Rows[0].AddCell("added")
            : () => table.SetColumnWidths(++width);
            return Save(new ChangedOnEveryPage(new TableRenderer(table), change, new int[1], first: true));
        }

        // The added cells get no column, as the row had one when it was cut.
        Assert.Equal(Run(changing: false), Run(changing: true));
    }

    // Widths that equal the ones the table has are no change: a continued row is followed by the
    // next rows on the page it ends, as without the call. The word counts move that page's end.
    [Fact]
    public void EqualColumnWidthsSetOnEveryPage_changeNothing()
    {
        for (var count = 55; count <= 80; count += 5)
        {
            string Run(bool setting)
            {
                var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100);
                table.AddRow().AddCell(Words(count));
                for (var i = 0; i < 3; i++) table.AddRow().AddCell($"short{i}");
                Action change = setting ? () => table.SetColumnWidths(100) : () => { };
                return Save(new ChangedOnEveryPage(new TableRenderer(table), change, new int[1], first: true));
            }

            var without = Run(setting: false);
            Assert.DoesNotContain(' ', without);   // a hash, not a refusal
            Assert.Equal(without, Run(setting: true));
        }
    }

    [Fact]
    public void OnlyOtherColumnWidths_countAsAChange()
    {
        double[] widths = [100, double.NaN];
        var table = new TableElement().SetColumnWidths(widths);
        var stamp = table.RowStamp;

        table.SetColumnWidths(100, double.NaN);
        Assert.Equal(stamp, table.RowStamp);

        // The table holds a copy, as before: a change of the caller's array reaches it only when the
        // array is passed again, and then counts.
        widths[0] = 101;
        Assert.Equal(100, table.ColWidths[0]);
        Assert.Equal(stamp, table.RowStamp);
        table.SetColumnWidths(widths);
        Assert.NotEqual(stamp, table.RowStamp);

        stamp = table.RowStamp;
        table.SetColumnWidths(101);
        Assert.NotEqual(stamp, table.RowStamp);

        stamp = table.RowStamp;
        table.SetColumnWidths();
        Assert.NotEqual(stamp, table.RowStamp);
    }

    // Runs the change before each later page is laid out, up to a number of times.
    private static Document CutRowDocument(
        TableElement table, Action change, int times, double pageHeight = 120, int most = 20)
    {
        var done = 0;
        var document = NewDocument(pageHeight);
        document.Add((IRenderer)new ChangedOnEveryPage(
            new TableRenderer(table), () => { if (done++ < times) change(); }, new int[1], first: true, most));
        return document;
    }

    // The text each page shows.
    private static List<List<ContentStreamReadback.TextPlacement>> Placements(Document document)
    {
        using (document)
        {
            using var ms = new MemoryStream();
            document.Save(ms);
            return [.. PreformattedSupport.PageContents(ms.ToArray())
                .Select(page => ContentStreamReadback.TextPlacements(page).ToList())];
        }
    }

    // What is added while a row is being continued is read after that row's page: the row goes on
    // with the lines and widths it was cut with, and no line is drawn off the page. The row lengths
    // cover every place on a page where the cut row can end, the bottom edge among them.
    [Theory]
    [InlineData("row", 1, false)]
    [InlineData("row", 99, false)]
    [InlineData("header row", 1, false)]
    [InlineData("header row", 99, false)]
    [InlineData("later cell", 1, false)]
    [InlineData("later cell", 3, false)]
    [InlineData("column widths", 1, false)]
    [InlineData("column widths", 99, false)]
    [InlineData("header cell", 1, false)]
    [InlineData("header span", 1, false)]
    [InlineData("headed row", 1, false)]
    [InlineData("headed row", 99, false)]
    [InlineData("row", 1, true)]
    [InlineData("later cell", 1, true)]
    public void AChangeWhileARowIsContinued_drawsEveryWordOfTheRowOnce(string what, int times, bool captioned)
    {
        for (var length = 60; length < 78; length++)
        {
            var table = new TableElement
            {
                DefaultCellStyle = S,
                Caption = captioned ? new Caption("caption", S) : null,
                CaptionPlacement = CaptionPlacement.After,
                KeepTogether = captioned,
            }.SetColumnWidths(100, 100);
            // The row a span is added to starts empty, so the span takes the first column.
            Row? header = what switch
            {
                "headed row" or "header cell" => table.AddHeaderRow().AddCell("h"),
                "header span" => table.AddHeaderRow(),
                _ => null,
            };
            table.AddRow()
                .AddCell(string.Join(' ', Enumerable.Range(0, length).Select(i => $"word{i}")))
                .AddCell("side");
            var later = table.AddRow().AddCell("later");
            table.AddRow().AddCell("last").AddCell("end");
            var width = 100;
            Action change = what switch
            {
                "row" or "headed row" => () => table.AddRow().AddCell("added"),
                "header row" => () => table.AddHeaderRow().AddCell("added"),
                "later cell" => () => later.AddCell(string.Join(' ', Enumerable.Repeat("long", 40))),
                "column widths" => () => table.SetColumnWidths(++width, 100),
                "header cell" => () => header!.AddCell(string.Join(' ', Enumerable.Repeat("tall", 12))),
                _ => () => header!.AddCell(new Cell("over") { RowSpan = 3 }),
            };

            var pages = Placements(CutRowDocument(table, change, times));
            var drawn = pages.SelectMany(p => p).ToList();

            var words = drawn.SelectMany(p => p.Text.Split(' ')).ToList();
            var cut = words.Where(w => w.StartsWith("word", StringComparison.Ordinal)).ToList();
            Assert.Equal(length, cut.Count);
            Assert.Equal(length, cut.Distinct().Count());
            Assert.Equal(1, words.Count(w => w == "last"));
            Assert.All(drawn, p => Assert.InRange(p.Y, 10, 110));
            // The cut row stays in its column, below the header cells of its page.
            var rowText = drawn.Where(p => p.Text.StartsWith("word", StringComparison.Ordinal)).ToList();
            Assert.All(rowText, p => Assert.Equal(rowText[0].X, p.X));
            foreach (var page in pages)
            {
                var row = page.Where(p => p.Text.StartsWith("word", StringComparison.Ordinal)).ToList();
                if (row.Count == 0) continue;
                Assert.All(
                    page.Where(p => p.Text.Contains("tall", StringComparison.Ordinal)),
                    p => Assert.True(p.Y > row.Max(w => w.Y), "a header line is drawn over the cut row"));
            }
        }
    }

    [Fact]
    public void ACellAddedToACutRowWithoutAColumnForIt_isListed()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100);
        table.AddRow().AddCell(string.Join(' ', Enumerable.Range(0, 60).Select(i => $"word{i}")));
        var added = false;
        using var document = NewDocument();
        document.Add((IRenderer)new ChangedOnEveryPage(
            new TableRenderer(table),
            () =>
            {
                if (added) return;
                added = true;
                table.Rows[0].AddCell("added");
            },
            new int[1], first: true));
        using var ms = new MemoryStream();
        document.Save(ms);

        var item = Assert.Single(document.Diagnostics, d => d.Code == LayoutDiagnosticCode.SurplusCell);
        Assert.Contains("Table row 0, cell 1 ", item.Message, StringComparison.Ordinal);
    }

    private static string Words(int count) =>
        string.Join(' ', Enumerable.Range(0, count).Select(i => $"word{i}"));

    // A table whose first cut row is the one named, and that row. A row with no "side" cell has a
    // free column.
    private static (TableElement Table, Row Cut, Row? Header) CutTable(string cut, bool side)
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
        Row? header = null;
        if (cut == "under header")
        {
            header = table.AddHeaderRow().AddCell("h");
        }
        else if (cut == "under spanned header")
        {
            header = table.AddHeaderRow().AddCell(new Cell("h") { RowSpan = 2 });
            table.AddHeaderRow().AddCell("i");
        }
        else if (cut == "after a row")
        {
            header = null;
            table.AddRow().AddCell("first");
        }

        var row = cut == "only header row" ? table.AddHeaderRow() : table.AddRow();
        row.AddCell(Words(70));
        if (side) row.AddCell("side");
        // The grid has as many columns as the widest row's own cells, so without a side cell another
        // row has to make the second column that the cut row then leaves free.
        var after = cut != "only header row" ? table.AddRow() : side ? null : table.AddHeaderRow();
        after?.AddCell("later");
        if (!side) after!.AddCell("x");
        return (table, row, header);
    }

    // What is cut, times what is changed before the next page. A null refusal is a file in which
    // every word of the cut row is drawn once.
    public static TheoryData<string, string, string?> ContinuedRowGrid()
    {
        var data = new TheoryData<string, string, string?>();
        foreach (var cut in new[] { "body", "after a row", "under header", "under spanned header", "only header row" })
        {
            var only = cut == "only header row";
            var cutRow = cut switch { "after a row" or "under header" => 1, "under spanned header" => 2, _ => 0 };
            data.Add(cut, "none", null);
            data.Add(cut, "data row", only ? "The repeated header (table row 0) is " : null);
            data.Add(cut, "header row", null);
            data.Add(cut, "header row and data row", only ? "The repeated header (table rows 0 to 1) is " : null);
            data.Add(cut, "cell to the cut row", null);
            data.Add(cut, "cell to the cut row, free column", $"Table row {cutRow} had 1 cell(s) when it was cut");
            data.Add(cut, "span on the cut row", null);
            data.Add(cut, "column widths", null);
            if (cut == "after a row") data.Add(cut, "span on the row before", null);
            if (!cut.EndsWith("header", StringComparison.Ordinal)) continue;
            data.Add(cut, "cell to a header row", null);
            data.Add(cut, "tall header", cut == "under header"
                ? "The repeated header (table row 0) is "
                : "The repeated header (table rows 0 to 1) is ");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(ContinuedRowGrid))]
    public void AChangeToATableWhileARowIsContinued(string cut, string what, string? refusal)
    {
        var (table, row, header) = CutTable(cut, side: what != "cell to the cut row, free column");
        void Change()
        {
            switch (what)
            {
                case "none":
                    break;
                case "data row":
                    table.AddRow().AddCell("added");
                    break;
                case "header row":
                    table.AddHeaderRow().AddCell("added");
                    break;
                case "header row and data row":
                    table.AddHeaderRow().AddCell("added");
                    table.AddRow().AddCell("added");
                    break;
                case "cell to the cut row" or "cell to the cut row, free column":
                    row.AddCell("added");
                    break;
                case "span on the cut row":
                    row.AddCell(new Cell("added") { RowSpan = 3 });
                    break;
                case "span on the row before":
                    table.Rows[0].AddCell(new Cell("added") { RowSpan = 3 });
                    break;
                case "column widths":
                    table.SetColumnWidths(101, 100);
                    break;
                case "cell to a header row":
                    header!.AddCell("added");
                    break;
                default:
                    header!.AddCell(string.Join(' ', Enumerable.Repeat("tall", 200)));
                    break;
            }
        }
        var document = CutRowDocument(table, Change, times: 1);

        if (refusal is not null)
        {
            using (document)
            {
                using var ms = new MemoryStream();
                var e = Assert.Throws<InvalidOperationException>(() => document.Save(ms));
                Assert.Contains(refusal, e.Message, StringComparison.Ordinal);
            }
            return;
        }

        var drawn = Placements(document).SelectMany(p => p).ToList();
        var words = drawn.SelectMany(p => p.Text.Split(' ')).ToList();
        Assert.Equal(70, words.Count(w => w.StartsWith("word", StringComparison.Ordinal)));
        Assert.Equal(70, words.Where(w => w.StartsWith("word", StringComparison.Ordinal)).Distinct().Count());
        Assert.All(drawn, p => Assert.InRange(p.Y, 10, 110));
    }

    // A header that grows while the row is continued leaves it less and less room, down to none.
    // The save then says which of the two does not fit.
    [Fact]
    public void AHeaderCellAddedWhileARowIsContinued_isDrawnOrTheRefusalSaysWhy()
    {
        var refused = 0;
        for (var count = 1; count <= 60; count++)
        {
            var (table, _, header) = CutTable("under header", side: true);
            var document = CutRowDocument(
                table, () => header!.AddCell(string.Join(' ', Enumerable.Repeat("tall", count))), times: 1,
                // A header that leaves room for one line makes a page of every line of the row, and
                // the row has at most one line a word.
                most: 80);
            try
            {
                var words = Placements(document).SelectMany(p => p).SelectMany(p => p.Text.Split(' '));
                Assert.Equal(70, words.Count(w => w.StartsWith("word", StringComparison.Ordinal)));
            }
            catch (InvalidOperationException e)
            {
                refused++;
                Assert.True(
                    e.Message.Contains("The repeated header (table row 0) is ", StringComparison.Ordinal)
                        || e.Message.Contains("so the row cannot be split between pages", StringComparison.Ordinal),
                    e.Message);
            }
        }

        Assert.InRange(refused, 1, 59);
    }

    [Fact]
    public void AHeaderCellAddedWithoutAColumnForIt_isListedOnce()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
        var header = table.AddHeaderRow().AddCell("h").AddCell("i");
        table.AddRow().AddCell(Words(70)).AddCell("side");
        using var document = CutRowDocument(table, () => header.AddCell("added"), times: 1);
        using var ms = new MemoryStream();
        document.Save(ms);

        var item = Assert.Single(document.Diagnostics, d => d.Code == LayoutDiagnosticCode.SurplusCell);
        Assert.Contains("Table row 0, cell 2 ", item.Message, StringComparison.Ordinal);
        Assert.Equal(1, item.Count);
    }

    // A header cell, a RowSpan on the cut row and a new row, all added while the row is continued.
    // The reason is the header's, taken without the span groups: the heights are older than them.
    [Fact]
    public void AHeaderThatFillsThePageWhileRowsAreAdded_isRefusedWithTheHeaderAsTheReason()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
        var header = table.AddHeaderRow().AddCell("h");
        var cut = table.AddRow().AddCell(Words(70)).AddCell("side");
        table.AddRow().AddCell("later");
        using var document = CutRowDocument(
            table,
            () =>
            {
                header.AddCell(string.Join(' ', Enumerable.Repeat("tall", 33)));
                cut.AddCell(new Cell("span") { RowSpan = 3 });
                table.AddRow().AddCell("added");
            },
            times: 1);
        using var ms = new MemoryStream();

        var e = Assert.Throws<InvalidOperationException>(() => document.Save(ms));

        Assert.Contains(
            "Table row 1, cell 0 needs 20.0pt for its vertical padding and one line, but a page leaves " +
            "8.0pt under the 92.0pt of repeated header rows",
            e.Message, StringComparison.Ordinal);
    }

    // Lays the table out in two columns of one page, changes it between the two, and draws both after.
    private sealed class TwoColumns(IRenderer inner, Action change) : IRenderer
    {
        private readonly List<IRenderer> _pieces = [];

        public LayoutResult Layout(LayoutContext context)
        {
            _pieces.Clear();
            var area = context.Area;
            var left = inner.Layout(context.WithArea(new LayoutBox(area.X, area.Y, 210, area.Height)));
            _pieces.Add(left.SplitRenderer ?? inner);
            if (left.OverflowRenderer is { } rest)
            {
                change();
                var right = rest.Layout(context.WithArea(new LayoutBox(area.X + 240, area.Y, 210, area.Height)));
                _pieces.Add(right.SplitRenderer ?? rest);
            }
            return LayoutResult.Full(area);
        }

        public void Draw(DrawContext context)
        {
            foreach (var piece in _pieces) piece.Draw(context);
        }
    }

    // The heights the first column was laid out with are not those the second column measures again.
    [Fact]
    public void AHeaderCellAddedBetweenTwoColumns_leavesTheFirstColumnWhereItWas()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
        var header = table.AddHeaderRow().AddCell("h");
        table.AddRow().AddCell(Words(120)).AddCell("side");
        table.AddRow().AddCell("later");
        var document = NewDocument();
        document.PageSize = new PdfRectangle(0, 0, 500, 120);
        document.Add((IRenderer)new TwoColumns(
            new TableRenderer(table),
            () => header.AddCell(string.Join(' ', Enumerable.Repeat("tall", 12)))));

        var words = Placements(document).SelectMany(p => p)
            .Where(p => p.Text.StartsWith("word", StringComparison.Ordinal)).ToList();
        var first = words.Where(p => p.X == words.Min(w => w.X)).ToList();

        Assert.Equal(6, first.Count);
        Assert.Equal(76, first.Max(p => p.Y), 0.01);
        Assert.Equal(16, first.Min(p => p.Y), 0.01);
    }

    [Fact]
    public void ARefusedSetColumnWidths_leavesTheTableAsItWas()
    {
        string Run(bool refused)
        {
            var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(120, 60);
            table.AddRow().AddCell("a").AddCell("b");
            var stamp = table.RowStamp;
            if (refused)
            {
                var e = Assert.Throws<ArgumentNullException>(() => table.SetColumnWidths(null!));
                Assert.Equal("collection", e.ParamName);
                Assert.Equal([120.0, 60.0], table.ColWidths);
                Assert.Equal(stamp, table.RowStamp);
            }
            return Save(new TableRenderer(table));
        }

        Assert.Equal(Run(refused: false), Run(refused: true));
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

    [Fact]
    public void ACellAddedToACutRowBetweenItsPages_isRefused()
    {
        var table = new TableElement { DefaultCellStyle = S }.SetColumnWidths(100, 100);
        table.AddRow().AddCell(string.Join(' ', Enumerable.Range(0, 60).Select(i => $"word{i}")));
        table.AddRow().AddCell("a").AddCell("b");
        var added = false;
        using var document = NewDocument();
        document.Add((IRenderer)new ChangedOnEveryPage(
            new TableRenderer(table),
            () =>
            {
                if (added) return;
                added = true;
                table.Rows[0].AddCell("added");
            },
            new int[1], first: true));
        using var ms = new MemoryStream();

        var e = Assert.Throws<InvalidOperationException>(() => document.Save(ms));
        Assert.StartsWith("Table row 0 had 1 cell(s) when it was cut", e.Message, StringComparison.Ordinal);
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
