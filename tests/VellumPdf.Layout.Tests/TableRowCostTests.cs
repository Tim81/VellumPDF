// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What a table costs per page (#517). The counts are of rows read by the scans that look for header
/// rows, row spans, page references and run anchors, and of the rows row spans are followed over. A
/// scan added later that counts nothing is seen here only where it allocates.
/// </summary>
public sealed class TableRowCostTests
{
    private static TextStyle Helvetica() => new() { FontRef = new FontReference(Standard14.Helvetica), FontSize = 10 };

    private static Document SmallPage(double height = 80) => new()
    {
        PageSize = new PdfRectangle(0, 0, 300, height),
        Margins = new EdgeInsets(10),
    };

    /// <summary>Builds the shape with <c>n</c> rows into the document and returns how many rows the table has.</summary>
    private static int Build(Document doc, string shape, int n)
    {
        var t = new TableElement { DefaultCellStyle = Helvetica() };
        switch (shape)
        {
            case "plain":
            case "anchored":
                t.AddHeaderRow().AddCell("A").AddCell("B").AddCell("C");
                for (var i = 0; i < n; i++) t.AddRow().AddCell("a").AddCell("b").AddCell("c");
                break;
            case "span-pairs":
                for (var i = 0; i < n / 2; i++)
                {
                    t.AddRow().AddCell(new Cell("s") { RowSpan = 2 }).AddCell("x");
                    t.AddRow().AddCell("y");
                }
                break;
            case "all-header":
                for (var i = 0; i < n; i++) t.AddHeaderRow().AddCell("a").AddCell("b");
                break;
            case "cut-rows":
                for (var i = 0; i < n / 4; i++)
                    t.AddRow().AddCell(string.Join("\n", Enumerable.Repeat("l", 14))).AddCell("b");
                break;
            case "row-span-of-every-row":
                for (var i = 0; i < n; i++) t.AddRow().AddCell(new Cell("s") { RowSpan = n }).AddCell("x");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
        }

        // Run anchors are looked for only where the save collects placements, which an anchor in the
        // document makes it do.
        if (shape == "anchored") doc.Add(new Paragraph("p", Helvetica()) { Anchor = "p" });
        doc.Add(t);
        return t.Rows.Count;
    }

    private static (long RowVisits, long SpanSteps, int Rows) Counted(
        string shape, int n, double pageHeight = 80, bool symbolEncodings = false)
    {
        using var doc = SmallPage(pageHeight);
        doc.UseSymbolFontEncodings = symbolEncodings;
        var rows = Build(doc, shape, n);
        var probe = new TableMeasureProbe();
        TableMeasureProbe.Current = probe;
        try
        {
            using var ms = new MemoryStream();
            if (shape == "row-span-of-every-row")
                Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
            else
                doc.Save(ms);
        }
        finally { TableMeasureProbe.Current = null; }
        return (probe.RowVisits, probe.SpanSteps, rows);
    }

    [Theory]
    [InlineData("plain", 7)]
    [InlineData("anchored", 7)]
    [InlineData("span-pairs", 7)]
    [InlineData("all-header", 7)]
    [InlineData("cut-rows", 7)]
    // Refused: the save also looks for the group that does not fit, to name it.
    [InlineData("row-span-of-every-row", 10)]
    public void RowsReadAndSpanStepsGrowLinearlyWithTheRows(string shape, int perRow)
    {
        var small = Counted(shape, 500);
        var large = Counted(shape, 2000);

        var a = small.RowVisits + small.SpanSteps;
        var b = large.RowVisits + large.SpanSteps;
        var report = $"{shape}: {small.Rows} rows read {small.RowVisits} and stepped {small.SpanSteps}; "
            + $"{large.Rows} rows read {large.RowVisits} and stepped {large.SpanSteps}.";
        Assert.True(b <= (perRow * (long)large.Rows) + 100, report);
        Assert.True(b < 5 * a, report);
    }

    /// <summary>The same rows on pages of another height, so another number of pages, are read as often.</summary>
    [Fact]
    public void RowsReadDoNotFollowThePageCount()
    {
        var onManyPages = Counted("plain", 1000);
        var onHalfAsMany = Counted("plain", 1000, pageHeight: 140);

        Assert.Equal(onManyPages.RowVisits, onHalfAsMany.RowVisits);
    }

    /// <summary><see cref="Document.UseSymbolFontEncodings"/> adds no read of the rows on any page.</summary>
    [Fact]
    public void RowsReadAreTheSameWithTheSymbolFontSettingOn()
    {
        var off = Counted("plain", 2000);
        var on = Counted("plain", 2000, symbolEncodings: true);

        Assert.Equal(off.RowVisits, on.RowVisits);
    }

    private static long AllocatedBySaving(string shape, int n)
    {
        using var doc = SmallPage();
        Build(doc, shape, n);
        using var ms = new MemoryStream();

        // Per thread: Save lays out and writes on the calling thread.
        var before = GC.GetAllocatedBytesForCurrentThread();
        doc.Save(ms);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("anchored")]
    [InlineData("span-pairs")]
    [InlineData("all-header")]
    [InlineData("cut-rows")]
    public void AllocationGrowsLinearlyWithTheRows(string shape)
    {
        // Warm up so one-time allocations are not charged to the small run.
        _ = AllocatedBySaving(shape, 200);

        var a = AllocatedBySaving(shape, 2000);
        var b = AllocatedBySaving(shape, 8000);

        // Linear is about 4. A scan of every row on every page that allocates is well over 6.
        Assert.True(
            b < 6 * a,
            $"{shape}: 2000 rows allocated {a / 1048576.0:F1} MiB and 8000 rows {b / 1048576.0:F1} MiB.");
    }

    // ── A table changed between two of its pages ──────────────────────────────

    private static TableElement TwelveRows(TableElement? rowsFrom = null)
    {
        var t = new TableElement { DefaultCellStyle = Helvetica() };
        for (var i = 0; i < 12; i++)
        {
            if (rowsFrom is null) t.AddRow().AddCell("r" + i);
            else t.Add(rowsFrom.AddRow().AddCell("r" + i));
        }
        return t;
    }

    private static void SpanFromRowFive(TableElement t) => t.Rows[5].AddCell(new Cell("s") { RowSpan = 2 });

    /// <summary>Forwards to a table renderer and runs <paramref name="onPartial"/> once, after its first page.</summary>
    private sealed class Changing(IRenderer inner, Action? onPartial, bool onNewThread = false) : IRenderer
    {
        private Action? _onPartial = onPartial;

        public LayoutResult Layout(LayoutContext context)
        {
            LayoutResult? result = null;
            if (onNewThread)
            {
                OnAThreadOfItsOwn(() => result = inner.Layout(context));
            }
            else
            {
                result = inner.Layout(context);
            }

            if (result!.Status != LayoutResult.Outcome.Partial) return result;
            _onPartial?.Invoke();
            var next = new Changing(result.OverflowRenderer!, null, onNewThread);
            _onPartial = null;
            return LayoutResult.Partial(result.OccupiedArea!.Value, result.SplitRenderer!, next);
        }

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    // What the thread throws is rethrown here, so that a failure ends the test.
    private static void OnAThreadOfItsOwn(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
        });
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static int PagesOf(IRenderer renderer)
    {
        using var doc = SmallPage();
        doc.Add(renderer);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return PlacementLoopSupport.PageCount(ms.ToArray());
    }

    // Five pages is what reading the whole table again on every page gives: the span keeps rows 5 and
    // 6 together.
    [Theory]
    [InlineData("same thread")]
    [InlineData("another thread")]
    [InlineData("layout on new threads")]
    public void ACellAddedBetweenTwoPagesIsReadOnTheNext(string how)
    {
        var t = TwelveRows();
        Action change = how == "another thread"
            ? () => Task.Run(() => SpanFromRowFive(t)).Wait(TestContext.Current.CancellationToken)
            : () => SpanFromRowFive(t);

        Assert.Equal(5, PagesOf(new Changing(new TableRenderer(t), change, how == "layout on new threads")));
    }

    [Fact]
    public void ACellAddedToARowSharedWithAnotherTableIsReadOnTheNextPage()
    {
        var t = TwelveRows(rowsFrom: new TableElement());

        Assert.Equal(5, PagesOf(new Changing(new TableRenderer(t), () => SpanFromRowFive(t))));
    }

    [Theory]
    [InlineData("Save")]
    [InlineData("SaveAsync")]
    [InlineData("SaveAsync on a thread of its own")]
    public async Task ARendererSavedAgainReadsTheCellAddedInBetween(string how)
    {
        var t = TwelveRows();
        var renderer = new TableRenderer(t);
        var pages = new List<int>();
        for (var k = 0; k < 2; k++)
        {
            using var doc = SmallPage();
            doc.Add((IRenderer)renderer);
            using var ms = new MemoryStream();
            if (how == "Save")
            {
                doc.Save(ms);
            }
            else if (how == "SaveAsync")
            {
                await doc.SaveAsync(ms, TestContext.Current.CancellationToken);
            }
            else
            {
                OnAThreadOfItsOwn(() => doc.SaveAsync(ms).GetAwaiter().GetResult());
            }
            pages.Add(PlacementLoopSupport.PageCount(ms.ToArray()));
            SpanFromRowFive(t);
        }

        Assert.Equal([4, 5], pages);
    }

    /// <summary>
    /// The limit of what a change is noticed by: a cell added to the list behind
    /// <see cref="Row.Cells"/>, around <see cref="Row.AddCell(Cell)"/>, is not seen by a later page of
    /// a save under way. Reading every row on every page gave five pages here.
    /// </summary>
    [Fact]
    public void ACellAddedAroundAddCellIsNotReadByALaterPage()
    {
        var t = TwelveRows();

        Assert.Equal(4, PagesOf(new Changing(
            new TableRenderer(t),
            () => ((List<Cell>)t.Rows[5].Cells).Add(new Cell("s") { RowSpan = 2 }))));
    }

    /// <summary>
    /// A limit, not a promise: the same cell added between two saves of one renderer is not seen by
    /// the second save. Reading every row on every page gave five pages there.
    /// </summary>
    [Fact]
    public void Limit_ACellAddedAroundAddCellBetweenTwoSavesIsNotReadByTheSameRenderer()
    {
        var t = TwelveRows();
        var renderer = new TableRenderer(t);
        Assert.Equal(4, PagesOf(renderer));

        ((List<Cell>)t.Rows[5].Cells).Add(new Cell("s") { RowSpan = 2 });

        Assert.Equal(4, PagesOf(renderer));
    }

    /// <summary>
    /// A limit, not a promise: <see cref="Row.AddCell(Cell)"/> on a row that was put in the table
    /// through a cast of <see cref="TableElement.Rows"/> is not seen by a later page of a save under
    /// way.
    /// </summary>
    [Fact]
    public void Limit_ACellAddedToARowPutInThroughACastIsNotReadByALaterPage()
    {
        var t = new TableElement { DefaultCellStyle = Helvetica() };
        for (var i = 0; i < 12; i++)
        {
            if (i == 5) ((List<Row>)t.Rows).Add(new Row().AddCell("r5"));
            else t.AddRow().AddCell("r" + i);
        }

        Assert.Equal(4, PagesOf(new Changing(new TableRenderer(t), () => SpanFromRowFive(t))));
    }

    /// <summary>
    /// A span whose last row overflows <see cref="int"/> holds no rows together (see
    /// <see cref="Cell.RowSpan"/>): the table saves.
    /// </summary>
    [Fact]
    public void ASpanWhoseLastRowOverflowsIntLeavesTheTableSplittable()
    {
        var t = new TableElement { DefaultCellStyle = Helvetica() };
        for (var i = 0; i < 12; i++)
        {
            var row = t.AddRow();
            if (i == 4) row.AddCell(new Cell("s") { RowSpan = int.MaxValue });
            else if (i < 4) row.AddCell("a" + i);
            row.AddCell("b" + i);
        }

        Assert.Equal(4, PagesOf(new TableRenderer(t)));
    }

    /// <summary>
    /// The same span still keeps the rows under it from being cut between their lines, which is read
    /// in <see cref="long"/> arithmetic: a row under it that is taller than a page is refused. With no
    /// span the table saves.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(int.MaxValue, true)]
    public void ATallRowUnderASpanWhoseLastRowOverflowsIntIsNotCut(int rowSpan, bool refused)
    {
        var t = new TableElement { DefaultCellStyle = Helvetica() }.SetColumnWidths(100, 40);
        for (var i = 0; i < 12; i++)
        {
            var row = t.AddRow();
            if (i == 4) row.AddCell(new Cell("s") { RowSpan = rowSpan });
            else if (i < 4) row.AddCell("a");
            row.AddCell(i == 6 ? string.Join(' ', Enumerable.Repeat("aaaa", 14)) : "b");
        }

        var error = Record.Exception(() => PagesOf(new TableRenderer(t)));

        if (refused)
            Assert.Contains(
                "too tall to fit on a single page", Assert.IsType<InvalidOperationException>(error).Message, StringComparison.Ordinal);
        else Assert.Null(error);
    }

    /// <summary>An empty row added between two pages is a row the facts about the table must cover.</summary>
    [Fact]
    public void ARowAddedBetweenTwoPagesIsDrawn()
    {
        var t = TwelveRows();

        Assert.Equal(5, PagesOf(new Changing(new TableRenderer(t), () => t.AddRow().AddCell("new"))));
    }

    /// <summary>
    /// A row that arrives with its cells already in it counts up nothing; the number of rows says
    /// that it came.
    /// </summary>
    [Fact]
    public void ARowThatArrivesWithItsCellsChangesTheTablesRowStamp()
    {
        var t = new TableElement();
        t.AddRow().AddCell("x");
        var extra = new Row().AddCell("new");
        var before = t.RowStamp;

        t.Add(extra);

        Assert.NotEqual(before, t.RowStamp);
    }

    /// <summary>
    /// A cell added to a row, however the row got into the table, changes what the table's row facts
    /// are checked against.
    /// </summary>
    [Theory]
    [InlineData("AddRow")]
    [InlineData("AddHeaderRow")]
    [InlineData("Add")]
    [InlineData("Add of a row another table had first")]
    public void ACellAddedToARowChangesTheTablesRowStamp(string how)
    {
        var t = new TableElement();
        var row = how switch
        {
            "AddRow" => t.AddRow(),
            "AddHeaderRow" => t.AddHeaderRow(),
            "Add" => t.Add(new Row()),
            _ => t.Add(new TableElement().AddRow()),
        };
        var before = t.RowStamp;

        row.AddCell("x");

        Assert.NotEqual(before, t.RowStamp);
    }
}
