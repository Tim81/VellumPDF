// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The rule for the tree of a split table (#285), over small generated tables cut after each row:
/// the one Table is regular where its author's table is, each of its cells stands in the author's
/// column, and each marked-content sequence has a paragraph.
/// </summary>
public sealed class TableSplitRuleTests
{
    private static readonly TextStyle Style = new() { Font = Standard14.Helvetica, FontSize = 10 };

    private sealed record Spec(int Id, int Column, int ColSpan, int RowSpan);

    // A regular table as its author sees it: every column of every row is held by one cell.
    private static List<List<Spec>> Generate(Random random, int columns, int headerRows, int rows)
    {
        var until = new int[columns];
        var result = new List<List<Spec>>();
        var id = 0;
        for (var r = 0; r < rows; r++)
        {
            var row = new List<Spec>();
            var bound = r < headerRows ? rows : rows - r;
            for (var column = 0; column < columns;)
            {
                if (until[column] > r)
                {
                    column++;
                    continue;
                }

                var span = column + 1 < columns && until[column + 1] <= r && random.Next(4) == 0 ? 2 : 1;
                var down = random.Next(3) == 0 ? Math.Min(1 + random.Next(1, 3), bound) : 1;
                row.Add(new Spec(id++, column, span, down));
                for (var k = 0; k < span; k++)
                    until[column++] = r + down;
            }

            result.Add(row);
        }

        return result;
    }

    // The two pages of the table, the first holding about `cut` rows, or null where it does not split.
    private static byte[]? Save(List<List<Spec>> spec, int columns, int headerRows, int cut, double rowHeight)
    {
        var table = new TableElement { DefaultCellStyle = Style }
            .SetColumnWidths([.. Enumerable.Repeat(50.0, columns)]);
        for (var r = 0; r < spec.Count; r++)
        {
            var row = r < headerRows ? table.AddHeaderRow() : table.AddRow();
            foreach (var cell in spec[r])
            {
                row.AddCell(new Cell("a")
                {
                    ColSpan = cell.ColSpan,
                    RowSpan = cell.RowSpan,
                    Language = "x-c" + cell.Id.ToString(CultureInfo.InvariantCulture),
                });
            }
        }

        var box = new LayoutBox(0, 0, 200, cut * rowHeight + 0.5);
        var result = new TableRenderer(table).Layout(new LayoutContext(box));
        if (result.Status != LayoutResult.Outcome.Partial) return null;
        var rest = new LayoutBox(0, 0, 200, 1000);
        if (result.OverflowRenderer!.Layout(new LayoutContext(rest)).Status != LayoutResult.Outcome.Full) return null;

        using var pdf = new PdfDocument { Tagged = true };
        foreach (var (piece, area) in new[] { (result.SplitRenderer!, box), (result.OverflowRenderer!, rest) })
        {
            var page = pdf.AddPage(new PdfRectangle(0, 0, 200, 1000));
            var canvas = new PdfCanvas(page);
            piece.Draw(new DrawContext(canvas, area, new RendererContext(page, pdf), pdf, page));
            canvas.Finish();
        }

        using var ms = new MemoryStream();
        pdf.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void TheOneTable_isRegularAndKeepsEachCellInItsAuthorsColumn()
    {
        var one = new TableElement { DefaultCellStyle = Style };
        one.AddRow().AddCell("a");
        var rowHeight = new TableRenderer(one).Layout(new LayoutContext(new LayoutBox(0, 0, 200, 1000)))
            .OccupiedArea!.Value.Height;
        var random = new Random(285);
        var checkedTables = 0;

        // 300 tables of 2 or 3 columns and 3 to 5 rows, each cut after every row where it can be.
        for (var n = 0; n < 300; n++)
        {
            var columns = 2 + random.Next(2);
            var headerRows = 1 + random.Next(2);
            var spec = Generate(random, columns, headerRows, 3 + random.Next(3));
            for (var cut = headerRows + 1; cut < spec.Count; cut++)
            {
                if (Save(spec, columns, headerRows, cut, rowHeight) is not { } pdf) continue;
                checkedTables++;
                var name = $"table {n} cut after {cut}: " + string.Join(
                    " / ", spec.Select(r => string.Join(' ', r.Select(c => $"{c.RowSpan}*{c.ColSpan}"))));
                Check(pdf, spec, name);
            }
        }

        Assert.True(checkedTables > 200, $"{checkedTables} tables split");
    }

    // Reads the Table as a grid, row by row: a cell takes the first free column.
    private static void Check(byte[] pdf, List<List<Spec>> spec, string name)
    {
        var objects = Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?m)^(\d+) 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .ToDictionary(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m => m.Groups[2].Value);
        var columnOf = spec.SelectMany(r => r).ToDictionary(c => c.Id, c => c.Column);
        var table = Assert.Single(objects.Values, d => Regex.IsMatch(d, @"/S /Table\b"));
        var until = new List<int>();
        int? width = null;
        var index = 0;
        foreach (var row in Kids(table))
        {
            var column = 0;
            foreach (var cell in Kids(row))
            {
                var text = objects[cell];
                var attributes = Regex.Match(text, @"/A (\d+) 0 R") is { Success: true } a
                    ? objects[int.Parse(a.Groups[1].Value, CultureInfo.InvariantCulture)] : text;
                while (column < until.Count && until[column] > index) column++;
                if (Regex.Match(text, @"x-c(\d+)") is { Success: true } id)
                    Assert.True(column == columnOf[int.Parse(id.Groups[1].Value, CultureInfo.InvariantCulture)], name);
                for (var k = Span(attributes, "ColSpan"); k > 0; k--, column++)
                {
                    while (until.Count <= column) until.Add(0);
                    Assert.True(until[column] <= index, name);
                    until[column] = index + Span(attributes, "RowSpan");
                }
            }

            var filled = until.Count(u => u > index);
            width ??= filled;
            Assert.True(filled == width && until.FindLastIndex(u => u > index) + 1 == filled, name);
            index++;
        }

        int[] Kids(string dict)
        {
            var kids = Regex.Match(dict, @"/K (\[[^\]]*\]|\d+ 0 R)").Groups[1].Value;
            return [.. Regex.Matches(kids, @"(\d+) 0 R").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))];
        }

        static int Span(string attributes, string key) =>
            Regex.Match(attributes, "/" + key + @" (\d+)") is { Success: true } m
                ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 1;

        var sequences = Regex.Count(PdfTestUtil.DecompressAllFlatStreams(pdf), @"/P <</MCID \d+>> BDC");
        Assert.True(sequences == objects.Values.Count(d => Regex.IsMatch(d, @"/S /P\b")), name);
    }
}
