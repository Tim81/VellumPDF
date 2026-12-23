// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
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

    private const string CutHeader =
        "Page 2: a page break cut the RowSpan of a header cell in table row 0. The cells of the rows it " +
        "covered move into its column on this page and stand under the wrong header, and row 3 fills 1 of " +
        "2 column(s). " + Validator + " under its rule 7.2-43. End the RowSpan on the page it starts on, " +
        "or remove it.";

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
        { "cut header span", 80, CutHeaderRows, CutHeader, 2 },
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

            var failed = Regex.Matches(report, @"<rule\b[^>]*\bstatus=""failed""[^>]*>")
                .Select(m => Regex.Match(m.Value, @"clause=""([^""]*)""").Groups[1].Value + "-" +
                    Regex.Match(m.Value, @"testNumber=""([^""]*)""").Groups[1].Value)
                .ToArray();
            Assert.Contains("validationReport", report, StringComparison.Ordinal);
            if (message is null)
                Assert.Empty(failed);
            else
                Assert.Contains(Regex.Match(message, @"rule (7\.2-\d+)").Groups[1].Value, failed);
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
    [InlineData(5, 6, 96)]
    [InlineData(5, 6, 108)]
    [InlineData(4, 4, 78)]
    [InlineData(4, 4, 90)]
    [InlineData(5, 0, 80)]
    public void FollowingTheMessages_leavesNoItem(int span, int shortRow, double height)
    {
        var rows = shortRow == 0 ? CutHeaderRows : ShortBelowTheSpan(span, shortRow);

        for (var round = 0; round < 8; round++)
        {
            var reports = Reports(height, rows);
            if (reports.Count == 0) return;
            foreach (var report in reports)
            {
                // "Remove it" for the cut header, a cell more for a short row.
                if (report.Message.Contains("page break cut", StringComparison.Ordinal))
                    rows[0] = "H1*1 1*1";
                else
                    rows[int.Parse(Regex.Match(report.Message, @"table row (\d+) fills").Groups[1].Value)] += " 1*1";
            }
        }
        Assert.Fail("the messages did not lead to a regular table");
    }

    [Fact]
    public void WithTwoCutHeaders_theOneThatHoldsTheRowIsNamed()
    {
        // Row 0's span ends at row 4, which is full on its own; row 1's reaches row 6. Row 5 is
        // short only because of the second.
        string[] rows =
            ["H5*1 1*1 1*1", "H1*1 6*1", "1*1", "1*1", "1*1 1*1 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1 1*1"];

        var report = Assert.Single(Reports(96, rows), d => d.PageNumber == 2);

        Assert.StartsWith(
            "Page 2: a page break cut the RowSpan of a header cell in table row 1. ", report.Message,
            StringComparison.Ordinal);
        Assert.Contains("row 5 fills 2 of 3 column(s)", report.Message, StringComparison.Ordinal);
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
