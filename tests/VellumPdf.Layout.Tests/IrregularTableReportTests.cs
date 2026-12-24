// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;
using VellumPdf.TestSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// <see cref="LayoutDiagnosticCode.IrregularTable"/>: a table that veraPDF refuses under a PDF/UA-1
/// claim is reported, and the file it judges is the one saved here (#900).
/// </summary>
public sealed class IrregularTableReportTests
{
    private const string Validator = "The validator veraPDF refuses the file";

    private const string Overlap =
        "Page 1: in table row 1, cell 0 has a ColSpan that runs into the cell a RowSpan holds from row 0, " +
        "and the two are drawn over each other. " + Validator + " under its rule 7.2-15. " +
        "Lower the ColSpan, or move the cell.";

    private const string Even =
        " Give every row cells for the same number of columns, an empty cell where it has nothing to say.";

    private const string ShortRow =
        "Page 1: table row 1 fills 1 column(s) and row 0 fills 2. " + Validator + " under its rule 7.2-43." + Even;

    private const string Hole =
        "Page 1: table row 1 fills 2 column(s) and row 0 fills 3. " + Validator + " under its rule 7.2-43." + Even;

    private const string LongRow =
        "Page 1: table row 1 fills 3 column(s) and row 0 fills 2. " + Validator + " under its rule 7.2-42." + Even;

    private const string LongRowSecond =
        "Page 1: table row 2 fills 3 column(s) and row 0 fills 2. " + Validator + " under its rule 7.2-42." + Even;

    private const string LaterOverlap =
        "Page 1: in table row 3, cell 0 has a ColSpan that runs into the cell a RowSpan holds from row 2, " +
        "and the two are drawn over each other. " + Validator + " under its rule 7.2-15. " +
        "Lower the ColSpan, or move the cell.";

    private const string FilledCutHeader =
        "Page 2: a page break cut the RowSpan of a header cell in table row 0. The rows it still covers " +
        "on this page are laid out without it, so any cell to its right is drawn moved left, out of " +
        "its column. The structure tree keeps each cell in its column. End the RowSpan on the page it starts on, or remove it, " +
        "and give each row it no longer covers a cell for its column.";

    // A header row with a cell that spans five rows, four rows under it and three full ones.
    private static string[] Cut(string header, string covered) =>
        [header, covered, covered, covered, covered, "1*1 1*1 1*1", "1*1 1*1 1*1", "1*1 1*1 1*1"];

    // "rows*columns" for each cell; a row starting with H is a header row.
    private static (Document Document, TableElement Table) Build(
        PdfConformance claim, double height, params string[] rows)
    {
        var document = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, height),
            Margins = new EdgeInsets(10),
            Conformance = claim,
            Tagged = true,
            Language = "en-US",
        };
        document.Info.Title = "Tables";
        var style = new TextStyle { FontRef = document.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 9 };
        var table = new TableElement { DefaultCellStyle = style };
        foreach (var spec in rows)
        {
            var row = spec.StartsWith('H') ? table.AddHeaderRow() : table.AddRow();
            foreach (var cell in spec.TrimStart('H').Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var spans = cell.Split('*').Select(int.Parse).ToArray();
                row.AddCell(new Cell("c") { RowSpan = spans[0], ColSpan = spans[1] });
            }
        }
        document.Add(table);
        return (document, table);
    }

    private static string[] CutHeaderRows =>
        ["H5*1 1*1", "1*1", "1*1", "1*1", "1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1"];

    // A data cell whose RowSpan puts its last row past int.MaxValue leaves its rows free to be cut. The
    // cell is in row 2: from row 1 the last row is int.MaxValue, which keeps the rows together.
    private const string FilledCutCell =
        "Page 2: a page break cut the RowSpan of a cell in table row 2. The rows it still covers " +
        "on this page are laid out without it, so any cell to its right is drawn moved left, out of " +
        "its column. End the RowSpan on the page it starts on, or remove it, " +
        "and give each row it no longer covers a cell for its column.";

    private static string[] OverflowingSpanRows =>
        ["H1*1 1*1", "1*1 1*1", "2147483647*1 1*1", "1*1", "1*1", "1*1", "1*1", "1*1"];

    public static TheoryData<string, double, string[], string?, int> Tables => new()
    {
        { "regular", 400, ["1*1 1*1", "2*1 1*1", "1*1", "1*2"], null, 0 },
        { "overlap", 400, ["1*1 2*1 1*1", "1*2", "1*1 1*1 1*1"], Overlap, 1 },
        { "short row", 400, ["1*1 1*1", "1*1"], ShortRow, 1 },
        { "hole before a held cell", 400, ["1*1 1*1 2*1", "1*1"], Hole, 1 },
        { "long row", 400, ["1*1 1*1", "1*1 1*1 1*1"], LongRow, 1 },
        // The first wider row or overlap in tree order is named, and a narrower row only without either.
        { "one cell too wide and overlapping", 400, ["1*1 2*1", "1*3"], LongRow, 1 },
        { "long row then overlap", 400, ["2*1 3*1", "1*1", "1*2 2*1", "1*1"], LongRow, 1 },
        { "short then long row", 400, ["1*1 1*1", "1*1", "1*1 1*1 1*1"], LongRowSecond, 1 },
        { "short row then overlap", 400, ["1*1 1*1 1*1", "1*1", "1*1 2*1 1*1", "1*2", "1*1 1*1 1*1"], LaterOverlap, 1 },
        { "row with no cell of its own", 400, ["2*2", "", "1*1 1*1"], null, 0 },
        // A page end inside a header cell's RowSpan: the pages are one Table, whose short rows are filled (#285), and it is still
        // reported, without a rule: the file passes.
        { "cut header span", 80, CutHeaderRows, FilledCutHeader, 2 },
        { "cut header in the first column", 80, Cut("H5*1 1*1 1*1", "1*1 1*1"), FilledCutHeader, 2 },
        { "cut header in a middle column", 80, Cut("H1*1 5*1 1*1", "1*1 1*1"), FilledCutHeader, 2 },
        { "cut header in the last column", 80, Cut("H1*1 1*1 5*1", "1*1 1*1"), FilledCutHeader, 2 },
        { "cut header two columns wide", 80, Cut("H5*2 1*1", "1*1"), FilledCutHeader, 2 },
        { "two cut headers side by side", 80, Cut("H5*1 5*1 1*1", "1*1"), FilledCutHeader, 2 },
        { "cut span of a data cell past int.MaxValue", 80, OverflowingSpanRows, FilledCutCell, 2 },
    };

    [Theory]
    [MemberData(nameof(Tables))]
    public void UnderPdfUa1_aTableThatIsNotAGridIsReportedAsAWarning(
        string name, double height, string[] rows, string? message, int page)
    {
        _ = name;
        var (document, _) = Build(PdfConformance.PdfUA1, height, rows);
        using var _d = document;
        document.StrictDiagnostics = true;
        using var ms = new MemoryStream();
        document.Save(ms);

        var reports = document.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.IrregularTable).ToList();
        if (message is null)
        {
            Assert.Empty(reports);
            return;
        }

        var report = Assert.Single(reports);
        Assert.Equal(message, report.Message);
        Assert.Equal(LayoutDiagnosticSeverity.Warning, report.Severity);
        Assert.Null(report.Clause);
        Assert.Equal(page, report.PageNumber);
        Assert.Equal(1, report.Count);
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void VeraPdf_refusesTheReportedTablesUnderTheNamedRule(
        string name, double height, string[] rows, string? message, int page)
    {
        _ = name;
        _ = page;
        var failed = FailedRules(height, rows);

        if (message is null || !message.Contains("rule 7.2-", StringComparison.Ordinal))
            Assert.Empty(failed);
        else
            Assert.Contains(Regex.Match(message, @"rule (7\.2-\d+)").Groups[1].Value, failed);
    }

    // The veraPDF rules the file of these rows fails under PDF/UA-1.
    private static string[] FailedRules(double height, string[] rows)
    {
        var (document, _) = Build(PdfConformance.PdfUA1, height, rows);
        using var _d = document;
        var path = Path.Combine(Path.GetTempPath(), $"irregular-{Guid.NewGuid():N}.pdf");
        try
        {
            using (var file = File.Create(path))
                document.Save(file);
            if (!ExternalTool.TryRun("verapdf", ["--version"], out _, out _, out _, out _))
                OracleGate.Unavailable("verapdf");
            ExternalTool.TryRun(
                "verapdf", ["--flavour", "ua1", path], out var exit, out var report, out var stderr, out var timedOut,
                timeoutMs: 120_000);
            Assert.False(timedOut, "veraPDF timed out");
            Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{stderr}");

            Assert.Contains("validationReport", report, StringComparison.Ordinal);
            return Regex.Matches(report, @"<rule\b[^>]*\bstatus=""failed""[^>]*>")
                .Select(m => Regex.Match(m.Value, @"clause=""([^""]*)""").Groups[1].Value + "-" +
                    Regex.Match(m.Value, @"testNumber=""([^""]*)""").Groups[1].Value)
                .ToArray();
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A header cell's RowSpan, one-cell rows under it, the last of them two columns wide so that it
    // is full on a later page, and one row below the span that is short by itself.
    private static string[] ShortBelowTheSpan(int span, int shortRow) =>
        [$"H{span}*1 1*1", .. Enumerable.Range(1, 7).Select(i =>
            i == span - 1 ? "1*2" : i < span || i == shortRow ? "1*1" : "1*1 1*1")];

    private static List<LayoutDiagnostic> Reports(double height, string[] rows)
    {
        var (document, _) = Build(PdfConformance.PdfUA1, height, rows);
        using var _d = document;
        using var ms = new MemoryStream();
        document.Save(ms);
        return [.. document.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.IrregularTable)];
    }

    // The two-column row under the span does not fit the author's grid, so the rows under the span are
    // tagged as drawn: full, so nothing is filled and nothing reported, and the short row is below them.
    [Theory]
    [InlineData(5, 6, 96)]
    [InlineData(5, 6, 108)]
    [InlineData(4, 4, 78)]
    [InlineData(4, 4, 90)]
    public void AShortRowBelowARangeTaggedAsDrawn_isNotReported(int span, int shortRow, double height)
    {
        var rows = ShortBelowTheSpan(span, shortRow);

        Assert.Empty(Reports(height, rows));
        Assert.Empty(FailedRules(height, rows));
    }

    [Fact]
    public void ARowOfASplitTableUnderACutHeader_isFilled()
    {
        Assert.Contains("a page break cut the RowSpan", Assert.Single(Reports(80, CutHeaderRows)).Message, StringComparison.Ordinal);
        Assert.Empty(FailedRules(80, CutHeaderRows));
    }

    // Row 0's span ends at row 4, which does not fit the author's grid; row 5 is under row 1's.
    [Fact]
    public void WithTwoCutHeaders_theOneOverTheFilledRowIsNamed()
    {
        string[] rows =
            ["H5*1 1*1 1*1", "H1*1 6*1", "1*1", "1*1", "1*1 1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1 1*1"];

        var report = Assert.Single(Reports(96, rows));

        Assert.Contains("header cell in table row 1.", report.Message, StringComparison.Ordinal);
        // Row 0's range does not fit the author's grid, so its rows are tagged as drawn.
        Assert.DoesNotContain("The structure tree keeps", report.Message, StringComparison.Ordinal);
        Assert.Empty(FailedRules(96, rows));
    }

    // The short header row is filled on every page and is not the row laid to the cut.
    [Theory]
    [InlineData(80)]
    [InlineData(96)]
    public void AShortHeaderRowInsideACutSpan_isFilled(double height)
    {
        string[] rows =
            ["H5*1 1*1 1*1", "H1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1 1*1", "1*1 1*1 1*1", "1*1 1*1 1*1"];

        Assert.Contains("header cell in table row 0.", Assert.Single(Reports(height, rows)).Message, StringComparison.Ordinal);
        Assert.Empty(FailedRules(height, rows));
    }

    [Fact]
    public void TwoOverlapsOnTwoPages_areOneItem()
    {
        var rows = Enumerable.Range(0, 14)
            .Select(i => i switch { 2 or 10 => "1*1 2*1", 3 or 11 => "1*2", _ => "1*1 1*1" }).ToArray();

        var report = Assert.Single(Reports(100, rows));

        Assert.Equal(1, report.PageNumber);
        Assert.Contains("in table row 3,", report.Message, StringComparison.Ordinal);
    }

    // What the message says to do, followed to the end.
    [Theory]
    [InlineData("H3*1 1*1", 3)]
    [InlineData("H1*1 1*1", 1)]
    public void FollowingTheCutHeaderMessage_leavesNoItemAndVeraPdfPasses(string header, int firstUncovered)
    {
        var rows = CutHeaderRows;
        Assert.Equal(FilledCutHeader, Assert.Single(Reports(80, rows)).Message);

        rows[0] = header;
        for (var r = firstUncovered; r < 5; r++)
            rows[r] += " 1*1";

        Assert.Empty(Reports(80, rows));
        Assert.Empty(FailedRules(80, rows));
    }

    // Two tables that one element of a caller's renderer draws one under the other.
    private sealed class TwoTables(TableRenderer first, TableRenderer second) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var area = context.Area;
            var above = first.Layout(context).OccupiedArea!.Value;
            var below = second.Layout(context.WithArea(
                new LayoutBox(area.X, above.Bottom, area.Width, area.Bottom - above.Bottom))).OccupiedArea!.Value;
            return LayoutResult.Full(new LayoutBox(area.X, area.Y, area.Width, below.Bottom - area.Y));
        }

        public void Draw(DrawContext context)
        {
            first.Draw(context);
            second.Draw(context);
        }
    }

    [Fact]
    public void TwoTablesInOneElement_areReportedEach()
    {
        using var both = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 400),
            Margins = new EdgeInsets(10),
            Conformance = PdfConformance.PdfUA1,
            Tagged = true,
            Language = "en-US",
        };
        both.Info.Title = "Tables";
        var style = new TextStyle { FontRef = both.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 9 };
        var one = new TableElement { DefaultCellStyle = style };
        one.AddRow().AddCell("c").AddCell("c");
        one.AddRow().AddCell("c");
        var two = new TableElement { DefaultCellStyle = style };
        two.AddRow().AddCell("c").AddCell("c").AddCell("c");
        two.AddRow().AddCell("c");
        both.Add((IRenderer)new TwoTables(new TableRenderer(one), new TableRenderer(two)));
        using var ms = new MemoryStream();
        both.Save(ms);

        var reports = both.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.IrregularTable).ToList();
        Assert.Equal(2, reports.Count);
        Assert.All(reports, d => Assert.Equal(1, d.Count));
        Assert.Contains("row 0 fills 2", reports[0].Message, StringComparison.Ordinal);
        Assert.Contains("row 0 fills 3", reports[1].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    public void WithoutAPdfUaClaim_nothingIsReported(PdfConformance claim)
    {
        var (document, _) = Build(claim, 400, "1*1 1*1", "1*1");
        using var _d = document;
        using var ms = new MemoryStream();
        document.Save(ms);

        Assert.DoesNotContain(document.Diagnostics, d => d.Code == LayoutDiagnosticCode.IrregularTable);
    }

    [Fact]
    public void ASplitTableWithShortRows_isOneTableWithATdInEveryColumn()
    {
        var rows = Enumerable.Range(0, 12).Select(i => i is 1 or 2 or 10 ? "1*1" : "1*1 1*1").ToArray();
        var (document, _) = Build(PdfConformance.PdfUA1, 100, rows);
        using var _d = document;
        using var ms = new MemoryStream();
        document.Save(ms);

        var flat = Regex.Replace(System.Text.Encoding.Latin1.GetString(ms.ToArray()), @"\s+", " ");
        Assert.Equal(1, PdfTestUtil.CountOccurrences(flat, "/S /Table"));
        Assert.Equal(12, PdfTestUtil.CountOccurrences(flat, "/S /TR"));
        Assert.Equal(24, PdfTestUtil.CountOccurrences(flat, "/S /TD"));
        Assert.DoesNotContain(document.Diagnostics, d => d.Code == LayoutDiagnosticCode.IrregularTable);
    }

    [Fact]
    public void AnOverlapOnALaterPage_isNamedBeforeACutHeader()
    {
        string[] rows =
        [
            "H5*1 1*1", "1*1", "1*1", "1*1", "1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1",
            "1*1 2*1", "1*2",
        ];

        var report = Assert.Single(Reports(80, rows));

        Assert.Contains("rule 7.2-15", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOverlapInASplitTable_isReportedOnce()
    {
        var rows = Enumerable.Range(0, 14).Select(i => i switch { 8 => "1*1 2*1", 9 => "1*2", _ => "1*1 1*1" }).ToArray();

        var report = Assert.Single(Reports(100, rows));

        Assert.Contains("rule 7.2-15", report.Message, StringComparison.Ordinal);
        Assert.Equal(1, report.Count);
    }
}
