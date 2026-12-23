// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A cell that gets no column beside cells spanning down from earlier rows is listed as
/// <see cref="LayoutDiagnosticCode.SurplusCell"/> (#487). The cases read which cell texts the
/// saved file shows and compare that with what was listed.
/// </summary>
public sealed class TableSurplusCellTests
{
    private static readonly DateTimeOffset s_pinned = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly byte[] s_pinnedId = [.. Enumerable.Range(1, 16).Select(i => (byte)i)];

    private static Cell C(string text, int rows = 1, int columns = 1) => new(text) { RowSpan = rows, ColSpan = columns };

    private static Document NewDocument(double height = 400, double width = 300) => new()
    {
        Timestamp = s_pinned,
        DocumentId = s_pinnedId,
        PageSize = new PdfRectangle(0, 0, width, height),
        Margins = new EdgeInsets(20),
    };

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static List<string> Shown(byte[] pdf) =>
        [.. ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(pdf)).Select(p => p.Text)];

    private static List<string> Listed(Document doc) =>
        [.. doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.SurplusCell)
            .Select(d =>
            {
                var words = d.Message.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                return words[2] + "." + words[4];
            })];

    // A cell of Table has the text "t{row}.{cell}", so a lost text names the cell.
    private static List<string> Lost(TableElement table, List<string> shown) =>
        [.. table.Rows.SelectMany((row, r) => row.Cells.Select((_, c) => $"{r}.{c}"))
            .Where(id => !shown.Contains("t" + id))];

    /// <summary>One string per row, "rows*columns" per cell; a leading H marks a header row.</summary>
    private static TableElement Table(params string[] rows)
    {
        var table = new TableElement();
        for (var r = 0; r < rows.Length; r++)
        {
            var row = rows[r].StartsWith('H') ? table.AddHeaderRow() : table.AddRow();
            var cells = rows[r].TrimStart('H').Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var c = 0; c < cells.Length; c++)
            {
                var parts = cells[c].Split('*');
                row.AddCell(C($"t{r}.{c}", int.Parse(parts[0]), int.Parse(parts[1])));
            }
        }
        // Every column the same width: a cell drawn in another column than it was measured in
        // then does not wrap, and its text can be read back whole.
        var columns = table.Rows.Max(row => row.Cells.Sum(cell => cell.ColSpan));
        table.SetColumnWidths([.. Enumerable.Repeat(40.0, columns)]);
        return table;
    }

    [Theory]
    // The span takes the first column, then the second.
    [InlineData(400, "1.1", new[] { "2*1 1*1", "1*1 1*1" })]
    [InlineData(400, "1.1", new[] { "1*1 2*1", "1*1 1*1" })]
    // A third cell widens the table, so one of the three is lost and not two.
    [InlineData(400, "1.2", new[] { "2*1 1*1", "1*1 1*1 1*1" })]
    // Two cells too many, and a row whose columns are all taken.
    [InlineData(400, "1.1 1.2", new[] { "2*1 2*1 1*1", "1*1 1*1 1*1" })]
    [InlineData(400, "1.0 1.1", new[] { "2*2", "1*1 1*1" })]
    // Three rows covered.
    [InlineData(400, "1.1 2.1", new[] { "3*1 1*1", "1*1 1*1", "1*1 1*1" })]
    // A ColSpan past the last column is cut to it, not lost; a cell after it is lost.
    [InlineData(400, "", new[] { "2*1 1*1 1*1", "1*5" })]
    [InlineData(400, "1.1", new[] { "2*1 1*2", "1*5 1*1" })]
    // A span that is both wide and tall.
    [InlineData(400, "1.1 1.2", new[] { "2*2 1*1", "1*1 1*1 1*1" })]
    // A span to the right of a row that stops short, and a later row under it.
    [InlineData(400, "2.2", new[] { "1*1 1*1 3*1", "1*1", "1*1 1*1 1*1" })]
    // A header span over data rows: they lose the cell beside it.
    [InlineData(400, "1.1 2.1", new[] { "H3*1 1*1", "1*1 1*1", "1*1 1*1" })]
    // A span among header rows that repeat on several pages.
    [InlineData(140, "1.1", new[] { "H2*1 1*1", "H1*1 1*1", "1*2", "1*2", "1*2", "1*2", "1*2", "1*2", "1*2" })]
    public void TheListedCellsAreTheOnesNotShown(int height, string expected, string[] rows)
    {
        using var doc = NewDocument(height);
        var table = Table(rows);
        doc.Add(table);

        var shown = Shown(Save(doc));

        var lost = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(lost, Lost(table, shown));
        Assert.Equal(lost, Listed(doc));
        Assert.All(doc.Diagnostics, d => Assert.Equal(1, d.Count));
    }

    [Fact]
    public void AHeaderRepeatedOnSeveralPagesIsListedOnceWithTheFirstPage()
    {
        using var doc = NewDocument(140);
        var table = Table(["H2*1 1*1", "H1*1 1*1", .. Enumerable.Repeat("1*2", 20)]);
        doc.Add(new Paragraph("p"));
        doc.Add(table);

        var shown = Shown(Save(doc));

        Assert.True(shown.Count(t => t == "t0.0") > 2, "the header must repeat");
        var item = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.SurplusCell, item.Code);
        Assert.Equal(LayoutDiagnosticSeverity.Error, item.Severity);
        Assert.Equal(LayoutElementKind.Table, item.ElementKind);
        Assert.Equal(1, item.ElementIndex);
        Assert.Equal(1, item.PageNumber);
        Assert.Equal(1, item.Count);
        Assert.Equal(
            NoColumn(1, 1),
            item.Message);
    }

    private static string NoColumn(int row, int cell) =>
        $"Table row {row}, cell {cell} is not drawn: it got no column. Give a row cells whose ColSpan values " +
        "add up to no more than the columns that spans from above leave free, and let no ColSpan cell of this " +
        "row or an earlier one run into such a span.";

    // A run anchor makes the save draw the rows a second time, to place the destination.
    [Fact]
    public void ASurplusCellBesideARunAnchorIsListedOnce()
    {
        using var doc = NewDocument();
        var table = Table("2*1 1*1", "1*1 1*1");
        table.AddRow().AddCell(new Cell([new TextRun("end", TextStyle.Default) { Anchor = "here" }]));
        doc.Add(table);

        var shown = Shown(Save(doc));

        Assert.Contains("end", shown);
        Assert.Equal(NoColumn(1, 1), Assert.Single(doc.Diagnostics).Message);
    }

    // Row 1 has two free columns and no ColSpan cell runs into the span. The ColSpan values of its
    // cells add up to three in the first two cases, and to the two free columns in the others.
    [Theory]
    [InlineData("1*2 1*1", "1.1", false)]
    [InlineData("1*2 1*1", "1.1", true)]
    [InlineData("1*2", "", false)]
    [InlineData("1*2", "", true)]
    public void ARowLosesACellWhenItsColSpanValuesExceedItsFreeColumns(string second, string expected, bool strict)
    {
        using var doc = NewDocument();
        doc.StrictDiagnostics = strict;
        var table = Table("2*1 1*1 1*1", second);
        doc.Add(table);
        var lost = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var messages = lost.Select(id => NoColumn(id[0] - '0', id[2] - '0')).ToList();

        if (strict && lost.Length > 0)
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
            Assert.Contains(messages[0], ex.Message);
        }
        else
        {
            Assert.Equal(lost, Lost(table, Shown(Save(doc))));
        }

        Assert.Equal(messages, doc.Diagnostics.Select(d => d.Message));
    }

    // The first cell of row 1 runs into the span of row 0. Row 2 then has two cells and two free
    // columns, and its second cell is still not drawn (#876).
    [Theory]
    [InlineData("1*2", "2.1", false)]
    [InlineData("1*2", "2.1", true)]
    [InlineData("1*2 1*1", "1.1 2.1", false)]
    [InlineData("1*2 1*1", "1.1 2.1", true)]
    public void AColSpanThatRunsIntoASpanLosesACellOfALaterRow(string second, string expected, bool strict)
    {
        using var doc = NewDocument();
        doc.StrictDiagnostics = strict;
        var table = Table("1*1 3*2 1*1", second, "1*1 1*1", "1*1 1*1 1*1 1*1");
        doc.Add(table);
        var lost = expected.Split(' ');
        var messages = lost.Select(id => NoColumn(id[0] - '0', id[2] - '0')).ToList();

        if (strict)
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
            Assert.Contains(messages[0], ex.Message);
        }
        else
        {
            Assert.Equal(lost, Lost(table, Shown(Save(doc))));
        }

        Assert.Equal(messages, doc.Diagnostics.Select(d => d.Message));
        Assert.All(doc.Diagnostics, d => Assert.Equal(LayoutDiagnosticSeverity.Error, d.Severity));
    }

    [Fact]
    public void TheSameTableWithoutTheWideCellLosesNothing()
    {
        using var doc = NewDocument();
        doc.StrictDiagnostics = true;
        var table = Table("1*1 3*2 1*1", "1*1 1*1", "1*1 1*1", "1*1 1*1 1*1 1*1");
        doc.Add(table);

        Assert.Empty(Lost(table, Shown(Save(doc))));
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void ARowUnderAHeaderSpanOnALaterPageDrawsItsCells()
    {
        // The repeated header is cut to its own row, so its span covers data rows on the first
        // page only.
        using var doc = NewDocument(140);
        var table = Table(["H40*1 1*1", .. Enumerable.Repeat("1*1 1*1", 12)]);
        doc.Add(table);

        var shown = Shown(Save(doc));

        var lost = Lost(table, shown);
        Assert.NotEmpty(lost);
        Assert.True(lost.Count < 12, "rows past the first page must draw both cells");
        Assert.Equal(lost, Listed(doc));
    }

    [Theory]
    [InlineData("empty", false)]
    [InlineData("emptyWithBackground", true)]
    [InlineData("emptyInARowWithBackground", false)]
    [InlineData("text", true)]
    [InlineData("space", true)]
    [InlineData("runs", true)]
    [InlineData("emptyRun", false)]
    [InlineData("pageReference", true)]
    [InlineData("null", false)]
    public void OnlyACellWithTextOrABackgroundOfItsOwnIsListed(string kind, bool listed)
    {
        var red = new ColorRgb(1, 0, 0);
        var surplus = kind switch
        {
            "empty" or "emptyInARowWithBackground" => new Cell(""),
            "emptyWithBackground" => new Cell("") { Background = red },
            "text" => new Cell("x"),
            "space" => new Cell(" "),
            "runs" => new Cell([new TextRun("x", TextStyle.Default)]),
            "emptyRun" => new Cell([new TextRun("", TextStyle.Default)]),
            "pageReference" => new Cell([TextRun.PageReference("a", TextStyle.Default)]),
            _ => new Cell((string)null!),
        };
        using var doc = NewDocument();
        doc.Add(new Paragraph("p") { Anchor = "a" });
        var table = new TableElement();
        // Both widths are set, so a null text is not measured for them.
        table.SetColumnWidths(100, 100);
        table.AddRow().AddCell(C("s", 2)).AddCell("y");
        var row = kind == "emptyInARowWithBackground" ? new Row { Background = red } : new Row();
        table.Add(row.AddCell("z").AddCell(surplus));
        doc.Add(table);

        Save(doc);

        Assert.Equal(listed ? ["1.1"] : [], Listed(doc));
    }

    [Fact]
    public void ARowInTwoTablesIsListedForEach()
    {
        var row = new Row().AddCell("a").AddCell("b");
        using var doc = NewDocument();
        for (var i = 0; i < 2; i++)
        {
            var table = new TableElement();
            table.AddRow().AddCell(C("s", 2)).AddCell("y");
            table.Add(row);
            doc.Add(table);
        }

        Save(doc);

        Assert.Equal([0, 1], doc.Diagnostics.Select(d => d.ElementIndex!.Value));
    }

    [Fact]
    public void ATableInASecondDocumentIsListedThereToo()
    {
        var table = Table("2*1 1*1", "1*1 1*1");
        for (var i = 0; i < 2; i++)
        {
            using var doc = NewDocument();
            doc.Add(table);

            Save(doc);

            Assert.Equal(["1.1"], Listed(doc));
            Assert.Equal(1, doc.Diagnostics[0].Count);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATableRendererOfTheCallerIsListed(bool forwarded)
    {
        using var doc = NewDocument();
        IRenderer renderer = new TableRenderer(Table("2*1 1*1", "1*1 1*1"));
        doc.Add(forwarded ? new Forwarding(renderer) : renderer);

        Save(doc);

        Assert.Equal(["1.1"], Listed(doc));
    }

    [Fact]
    public void StrictDiagnosticsRefusesASurplusCell()
    {
        using var doc = NewDocument();
        doc.StrictDiagnostics = true;
        doc.Add(Table("2*1 1*1", "1*1 1*1"));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.SurplusCell), ex.Message);
    }

    [Fact]
    public void TheListedCellsAreTheOnesNotShownInGeneratedTables()
    {
        var saved = 0;
        var listed = 0;
        for (var seed = 0; seed < 600; seed++)
        {
            var random = new Random(seed);
            var columns = random.Next(1, 5);
            var headers = random.Next(0, 3);
            var rows = Enumerable.Range(0, random.Next(2, 16)).Select(r =>
                (r < headers ? "H" : "") + string.Join(" ", Enumerable.Range(0, random.Next(1, columns + 2)).Select(_ =>
                    $"{(random.Next(4) == 0 ? random.Next(2, 5) : 1)}*{(random.Next(6) == 0 ? random.Next(2, 4) : 1)}"))).ToArray();
            // Wide enough for the fifteen columns a row here can declare.
            using var doc = NewDocument(random.Next(160, 400), 700);
            var table = Table(rows);
            doc.Add(table);

            byte[] pdf;
            try { pdf = Save(doc); }
            catch (InvalidOperationException) { continue; } // A span group taller than a page.

            saved++;
            var lost = Lost(table, Shown(pdf));
            listed += lost.Count;
            Assert.True(lost.Order().SequenceEqual(Listed(doc).Order()),
                $"seed {seed}: lost [{string.Join(" ", lost)}], listed [{string.Join(" ", Listed(doc))}]; {string.Join(" | ", rows)}");
        }

        Assert.True(saved > 400 && listed > 400, $"saved {saved}, listed {listed}");
    }

    private static byte[] Build(string claim)
    {
        using var doc = NewDocument(120);
        doc.Language = "en";
        doc.Info.Title = "t";
        switch (claim)
        {
            case "none": break;
            case "tagged": doc.Tagged = true; break;
            default: doc.Conformance = Enum.Parse<PdfConformance>(claim); break;
        }

        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(File.ReadAllBytes(TableRandomDocuments.DejaVu)), FontSize = 9 };
        var table = new TableElement { DefaultCellStyle = style };
        table.AddHeaderRow().AddCell(C("H", 2)).AddCell("I");
        table.AddHeaderRow().AddCell("J").AddCell("surplus");
        for (var i = 0; i < 8; i++)
        {
            table.AddRow().AddCell(C("s" + i, 2)).AddCell("x");
            table.AddRow().AddCell("y").AddCell(new Cell("lost") { Background = new ColorRgb(1, 0, 0) });
        }
        doc.Add(table);
        return Save(doc);
    }

    [Theory]
    // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
    [InlineData("none", "B243FA8F6666280650D4979C904F419C2243010D7BE3A4CE308FBAF1B56953E0")]
    [InlineData("tagged", "90D7DA17447328B0BA43C2CA06CA4701486A13EEA11C5219EA110241080D9851")]
    [InlineData("PdfA2b", "DB76C1071188A1CE8683E0FB61CEB4A1B4C75EF4D95FF15A327FA1B1CC23C5B6")]
    [InlineData("PdfA2u", "8732E4FE1580D04093CFE9262080F78BE43C8AAD91D2BC85E6FABD137519D10E")]
    [InlineData("PdfA2a", "D47E63FF4C3C85BCB8153498DABE4D1692ABF68FD0E819B0C5507CEB56B78488")]
    [InlineData("PdfUA1", "3DA386F785FF34647464DCC0A0F3425E974FC4DD256FA008EEBE290766D63ACA")]
    public void ATableWithSurplusCellsIsWrittenAsBefore(string claim, string expected)
    {
        var actual = PlacementLoopSupport.NormalisedSha256(Build(claim), foldToUnicodeLineEnds: true);

        Assert.True(expected == actual, $"{claim}: computed {actual}");
    }

    private sealed class Forwarding(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);
            return result.Status == LayoutResult.Outcome.Partial
                ? LayoutResult.Partial(result.OccupiedArea!.Value,
                    new Forwarding(result.SplitRenderer!), new Forwarding(result.OverflowRenderer!))
                : result;
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }
}
