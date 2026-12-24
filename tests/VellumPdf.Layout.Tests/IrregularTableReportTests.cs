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

    private static string CutHeader(int filled, int columns) =>
        "Page 2: a page break cut the RowSpan of a header cell in table row 0. The data rows it still covers " +
        "on this page are laid out without it, so any cell to its right moves left, out of its column, and row " +
        $"3 fills only {filled} of {columns} column(s). " + Validator +
        " under its rule 7.2-43. End the RowSpan on the page it starts on, or remove it.";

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
        { "cut header span", 80, CutHeaderRows, CutHeader(1, 2), 2 },
        { "cut header in the first column", 80, Cut("H5*1 1*1 1*1", "1*1 1*1"), CutHeader(2, 3), 2 },
        { "cut header in a middle column", 80, Cut("H1*1 5*1 1*1", "1*1 1*1"), CutHeader(2, 3), 2 },
        { "cut header in the last column", 80, Cut("H1*1 1*1 5*1", "1*1 1*1"), CutHeader(2, 3), 2 },
        { "cut header two columns wide", 80, Cut("H5*2 1*1", "1*1"), CutHeader(1, 3), 2 },
        { "two cut headers side by side", 80, Cut("H5*1 5*1 1*1", "1*1"), CutHeader(1, 3), 2 },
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

        if (message is null)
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

    [Theory]
    [InlineData(5, 6, 96)]
    [InlineData(5, 6, 108)]
    [InlineData(4, 4, 78)]
    [InlineData(4, 4, 90)]
    public void ARowShortBelowTheCutSpan_isNotLaidToTheHeader(int span, int shortRow, double height)
    {
        var reports = Reports(height, ShortBelowTheSpan(span, shortRow));

        var named = Assert.Single(
            reports, d => d.Message.Contains($"row {shortRow} fills", StringComparison.Ordinal));
        Assert.Equal(
            $"Page {named.PageNumber}: table row {shortRow} fills 1 column(s) and row 0 fills 2. " + Validator +
            " under its rule 7.2-43." + Even,
            named.Message);
    }

    [Theory]
    [InlineData(5, 6, 96, false)]
    [InlineData(5, 6, 108, false)]
    [InlineData(4, 4, 78, false)]
    [InlineData(4, 4, 90, false)]
    [InlineData(5, 0, 80, false)]
    [InlineData(5, 6, 96, true)]
    [InlineData(4, 4, 78, true)]
    [InlineData(5, 0, 80, true)]
    public void FollowingTheMessages_leavesNoItemAndVeraPdfPasses(
        int span, int shortRow, double height, bool endTheSpan)
    {
        var rows = shortRow == 0 ? CutHeaderRows : ShortBelowTheSpan(span, shortRow);

        for (var round = 0; round < 8; round++)
        {
            var reports = Reports(height, rows);
            if (reports.Count == 0)
            {
                Assert.Empty(FailedRules(height, rows));
                return;
            }

            foreach (var report in reports)
            {
                // For a cut header, "End the RowSpan on the page it starts on" (the rows above the
                // named one are on that page) or "remove it"; a cell more for a short row.
                var cut = Regex.Match(report.Message, @"and row (\d+) fills only");
                if (cut.Success)
                    rows[0] = $"H{(endTheSpan ? int.Parse(cut.Groups[1].Value) : 1)}*1 1*1";
                else
                    rows[int.Parse(Regex.Match(report.Message, @"table row (\d+) fills").Groups[1].Value)] += " 1*1";
            }
        }
        Assert.Fail("the messages did not lead to a regular table");
    }

    // A header row short by itself inside the span, on a page that also has rows the span covered:
    // the header row is named, and not as a cut.
    [Theory]
    [InlineData(80)]
    [InlineData(96)]
    public void AShortHeaderRowInsideACutSpan_isNotLaidToTheCut(double height)
    {
        string[] rows =
        [
            "H5*1 1*1 1*1", "H1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1 1*1", "1*1 1*1 1*1", "1*1 1*1 1*1",
        ];

        var report = Assert.Single(Reports(height, rows), d => d.PageNumber == 2);

        Assert.Equal(
            "Page 2: table row 1 fills 2 column(s) and row 0 fills 3. " + Validator + " under its rule 7.2-43." +
            Even,
            report.Message);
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

    [Fact]
    public void WithTwoCutHeaders_theOneThatHoldsTheRowIsNamed()
    {
        // Row 0's span ends at row 4, which is full on its own; row 1's reaches row 6. Row 5 is
        // short only because of the second.
        string[] rows =
            ["H5*1 1*1 1*1", "H1*1 6*1", "1*1", "1*1", "1*1 1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1 1*1"];

        var report = Assert.Single(Reports(96, rows), d => d.PageNumber == 2);

        Assert.Equal(
            "Page 2: a page break cut the RowSpan of a header cell in table row 1. The data rows it still covers " +
            "on this page are laid out without it, so any cell to its right moves left, out of its column, and row " +
            "5 fills only 2 of 3 column(s). " + Validator + " under its rule 7.2-43. End the RowSpan on the " +
            "page it starts on, or remove it.",
            report.Message);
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
    public void ATableOverTwoPages_isReportedOncePerPageWithAFault()
    {
        var rows = Enumerable.Range(0, 12).Select(i => i is 1 or 2 or 10 ? "1*1" : "1*1 1*1").ToArray();
        var (document, _) = Build(PdfConformance.PdfUA1, 100, rows);
        using var _d = document;
        using var ms = new MemoryStream();
        document.Save(ms);

        var pages = document.Diagnostics
            .Where(d => d.Code == LayoutDiagnosticCode.IrregularTable)
            .Select(d => d.PageNumber);
        Assert.Equal([1, 3], pages);
    }
}
