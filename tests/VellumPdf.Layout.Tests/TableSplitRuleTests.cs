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
/// The rule for the tree of a split table (#285), over small generated tables on two pages, cut after
/// each row, and on three, cut after each pair of rows. No row is cut between its lines here; that is
/// for <c>TableSplitTagsTests</c>.
/// The one Table is regular where each page's part is regular as drawn. Where the author's table is
/// regular, the one Table is too, and each of its cells stands in the author's column. Each
/// marked-content sequence of each page is in the tree once, and the ParentTree leads back to the
/// element that holds it. <c>AsDrawn</c> is the test's own model of one page: it does not call the
/// code that writes the tree.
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

    // One change that can leave the table irregular: a row a cell short, a row a cell too wide, or a
    // ColSpan one larger, which can run into a RowSpan from above.
    private static void Disturb(Random random, List<List<Spec>> spec)
    {
        var row = spec[random.Next(spec.Count)];
        var id = spec.Sum(r => r.Count);
        switch (random.Next(3))
        {
            case 0 when row.Count > 0:
                row.RemoveAt(random.Next(row.Count));
                break;
            case 1 when row.Count > 0:
                var i = random.Next(row.Count);
                row[i] = row[i] with { ColSpan = row[i].ColSpan + 1 };
                break;
            default:
                row.Add(new Spec(id, -1, 1, 1));
                break;
        }
    }

    // The pages of the table, a new one after each row in `cuts`, or null where it does not split there.
    private static byte[]? Save(List<List<Spec>> spec, int columns, int headerRows, int[] cuts, double rowHeight)
    {
        var table = new TableElement { DefaultCellStyle = Style }
            .SetColumnWidths([.. Enumerable.Repeat(40.0, columns)]);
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

        var pieces = new List<(IRenderer Piece, LayoutBox Area)>();
        IRenderer rest = new TableRenderer(table);
        for (var page = 0; page < cuts.Length; page++)
        {
            var held = page == 0 ? cuts[0] : headerRows + cuts[page] - cuts[page - 1];
            var box = new LayoutBox(0, 0, 200, held * rowHeight + 0.5);
            var result = rest.Layout(new LayoutContext(box));
            if (result.Status != LayoutResult.Outcome.Partial) return null;
            pieces.Add((result.SplitRenderer!, box));
            rest = result.OverflowRenderer!;
        }

        var last = new LayoutBox(0, 0, 200, 1000);
        if (rest.Layout(new LayoutContext(last)).Status != LayoutResult.Outcome.Full) return null;
        pieces.Add((rest, last));

        using var pdf = new PdfDocument { Tagged = true };
        foreach (var (piece, area) in pieces)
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
    public void TheOneTable_holdsTheRuleOverGeneratedTables()
    {
        var one = new TableElement { DefaultCellStyle = Style };
        one.AddRow().AddCell("a");
        var rowHeight = new TableRenderer(one).Layout(new LayoutContext(new LayoutBox(0, 0, 200, 1000)))
            .OccupiedArea!.Value.Height;
        var random = new Random(285);
        var (regular, disturbed, disturbedRegularAsDrawn) = (0, 0, 0);
        // Those of the two with a row on a later page that a header cell's RowSpan reaches.
        var (regularUnderSpan, disturbedUnderSpan) = (0, 0);

        // 1200 tables of 2 or 3 columns and 3 to 5 rows, every second one disturbed, each cut after
        // every row where it can be.
        for (var n = 0; n < 1200; n++)
        {
            var columns = 2 + random.Next(2);
            var headerRows = 1 + random.Next(2);
            var spec = Generate(random, columns, headerRows, 3 + random.Next(3));
            var asAuthored = n % 2 == 0;
            if (!asAuthored) Disturb(random, spec);
            // One cell that spans every row can be all a table has; without it the table is refused (#481).
            if (spec.All(r => r.Count == 0)) continue;
            var width = spec.Max(r => r.Sum(c => c.ColSpan));
            var spanEnd = spec.Take(headerRows).SelectMany((row, h) => row.Select(c => h + c.RowSpan)).DefaultIfEmpty(0).Max();
            var header = Enumerable.Range(0, headerRows).ToList();
            var after = Enumerable.Range(headerRows + 1, Math.Max(0, spec.Count - headerRows - 1)).ToList();
            var breaks = after.Select(cut => new[] { cut })
                .Concat(after.SelectMany(cut => after.Where(next => next > cut).Select(next => new[] { cut, next })));
            foreach (var cuts in breaks)
            {
                // No page ends inside a data cell's RowSpan.
                if (cuts.Any(cut => Enumerable.Range(headerRows, cut - headerRows)
                    .Any(r => spec[r].Any(c => r + c.RowSpan > cut))))
                    continue;
                if (Save(spec, columns, headerRows, cuts, rowHeight) is not { } pdf) continue;
                var name = $"table {n} cut after {string.Join(" and ", cuts)}: " + string.Join(
                    " / ", spec.Select(r => string.Join(' ', r.Select(c => $"{c.RowSpan}*{c.ColSpan}"))));
                var tree = Read(pdf, cuts.Length + 1, name);
                CheckMarkedContent(tree, name);

                List<List<int>> pages = [[.. Enumerable.Range(0, cuts[0])]];
                for (var i = 0; i < cuts.Length; i++)
                {
                    var end = i + 1 < cuts.Length ? cuts[i + 1] : spec.Count;
                    pages.Add([.. header, .. Enumerable.Range(cuts[i], end - cuts[i])]);
                }

                var drawn = pages.Select(page => AsDrawn(spec, width, page)).ToList();
                var underSpan = cuts[0] < spanEnd;
                if (asAuthored)
                {
                    regular++;
                    if (underSpan) regularUnderSpan++;
                    Assert.True(Grid(tree, spec.SelectMany(r => r).ToDictionary(c => c.Id, c => c.Column), name), name);
                    continue;
                }

                disturbed++;
                // The model stands for these pages only where each ended where it was asked to.
                if (drawn.Where((page, i) => !tree.CellsOnPage(i).SetEquals(page.Ids)).Any()) continue;
                if (!drawn.All(page => page.Regular)) continue;
                disturbedRegularAsDrawn++;
                if (underSpan) disturbedUnderSpan++;
                Assert.True(Grid(tree, null, name), name);
            }
        }

        Assert.True(
            regular > 200 && disturbed > 200 && disturbedRegularAsDrawn > 50
            && regularUnderSpan > 20 && disturbedUnderSpan > 0,
            $"{regular} author tables split ({regularUnderSpan} under a cut header span), {disturbed} disturbed " +
            $"ones, {disturbedRegularAsDrawn} regular as drawn ({disturbedUnderSpan} under a cut header span)");
    }

    // One page as the table draws it: a cell takes the first column that no RowSpan drawn above on
    // this page holds, a ColSpan stops at the last column, a RowSpan at the last row of the page's
    // run, and a row with no cell of its own has no TR.
    private static (bool Regular, HashSet<int> Ids) AsDrawn(List<List<Spec>> spec, int width, List<int> page)
    {
        var held = new Dictionary<(int Row, int Column), int>();
        var drawn = page.ToHashSet();
        var rows = new List<(int Row, List<(int ColSpan, int RowSpan)> Cells)>();
        var ids = new HashSet<int>();
        foreach (var r in page)
        {
            var cells = new List<(int, int)>();
            var (column, next) = (0, 0);
            while (column < width)
            {
                if (held.TryGetValue((r, column), out var skip))
                {
                    column += skip;
                    continue;
                }

                if (next >= spec[r].Count) break;
                var cell = spec[r][next++];
                var down = 1;
                while (down < cell.RowSpan && drawn.Contains(r + down)) down++;
                var across = Math.Min(cell.ColSpan, width - column);
                for (var y = 1; y < down; y++)
                    for (var x = 0; x < across; x++)
                        held[(r + y, column + x)] = cell.ColSpan;
                cells.Add((across, down));
                ids.Add(cell.Id);
                column += across;
            }

            if (cells.Count > 0) rows.Add((r, cells));
        }

        // Read as a TR grid, where a RowSpan counts the rows that have a TR.
        var withTr = rows.Select(r => r.Row).ToHashSet();
        var grid = rows.Select(r => r.Cells
            .Select(c => (c.ColSpan, RowSpan: Enumerable.Range(r.Row, c.RowSpan).Count(withTr.Contains), Column: (int?)null, Empty: false))
            .ToList()).ToList();
        return (IsRegular(grid), ids);
    }

    // A cell takes the first free column of its row. True where no two cells share a place, every
    // row fills the same columns from the first one on, each cell with a column stands in it, and
    // no empty cell stands next to another: one has the width of its whole stretch.
    private static bool IsRegular(List<List<(int ColSpan, int RowSpan, int? Column, bool Empty)>> rows)
    {
        var until = new List<int>();
        int? width = null;
        for (var index = 0; index < rows.Count; index++)
        {
            var (column, emptyEnd) = (0, -1);
            foreach (var (across, down, stands, empty) in rows[index])
            {
                while (column < until.Count && until[column] > index) column++;
                if (empty && column == emptyEnd) return false;
                emptyEnd = empty ? column + across : -1;
                if (stands is { } expected && expected != column) return false;
                for (var k = 0; k < across; k++, column++)
                {
                    while (until.Count <= column) until.Add(0);
                    if (until[column] > index) return false;
                    until[column] = index + down;
                }
            }

            var filled = until.Count(u => u > index);
            width ??= filled;
            if (filled != width || until.FindLastIndex(u => u > index) + 1 != filled) return false;
        }

        return true;
    }

    // The objects of a saved file, and for each page its number, its content and its ParentTree key.
    private sealed record Tree(
        Dictionary<int, string> Objects, List<(int Number, string Content, int? Key)> Pages, int Table)
    {
        public int[] Kids(int element) =>
            [.. Items(element).Where(i => i.Groups["ref"].Success)
                .Select(i => int.Parse(i.Groups["ref"].Value, CultureInfo.InvariantCulture))];

        // The items of /K: element references, MCIDs and marked-content references.
        public IEnumerable<Match> Items(int element)
        {
            var kids = Regex.Match(Objects[element], @"/K (\[(?<list>[^\]]*)\]|(?<list>\d+ 0 R|\d+))").Groups["list"].Value;
            return Regex.Matches(kids, @"<<(?<mcr>.*?)>>|(?<ref>\d+) 0 R|(?<mcid>\d+)", RegexOptions.Singleline);
        }

        // The cell an element stands for, from the /Lang the test gave it, written in UTF-16.
        public int? Id(int element) =>
            Regex.Match(Objects[element].Replace("\0", "", StringComparison.Ordinal), @"x-c(\d+)") is { Success: true } m
                ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

        public HashSet<int> CellsOnPage(int page) =>
            [.. Kids(Table).SelectMany(Kids)
                .Where(cell => Id(cell) is not null && Kids(cell).Any(p => Number(Objects[p], "Pg") == Pages[page].Number))
                .Select(cell => Id(cell)!.Value)];

        public static int? Number(string dictionary, string key) =>
            Regex.Match(dictionary, "/" + key + @" (\d+)") is { Success: true } m
                ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static Tree Read(byte[] pdf, int pageCount, string name)
    {
        var objects = Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?m)^(\d+) 0 obj\n(.*?)\nendobj", RegexOptions.Singleline)
            .ToDictionary(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m => m.Groups[2].Value);
        var table = Assert.Single(objects, o => Regex.IsMatch(o.Value, @"/S /Table\b")).Key;
        var pageList = Regex.Match(Encoding.Latin1.GetString(pdf), @"/Kids \[([^\]]*)\]").Groups[1].Value;
        var numbers = Regex.Matches(pageList, @"(\d+) 0 R")
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        var contents = PreformattedSupport.PageContents(pdf);
        Assert.True(numbers.Count == pageCount && contents.Count == pageCount, name);
        return new Tree(
            objects,
            [.. numbers.Select((number, i) => (number, contents[i], Tree.Number(objects[number], "StructParents")))],
            table);
    }

    // The one Table as a grid; with the authors' columns, each cell of theirs has to stand in its own.
    private static bool Grid(Tree tree, Dictionary<int, int>? columnOf, string name)
    {
        var identified = 0;
        var rows = tree.Kids(tree.Table).Select(row => tree.Kids(row).Select(cell =>
        {
            var text = tree.Objects[cell];
            var attributes = Tree.Number(text, "A") is { } a ? tree.Objects[a] : text;
            var id = tree.Id(cell);
            if (id is not null) identified++;
            return (Tree.Number(attributes, "ColSpan") ?? 1, Tree.Number(attributes, "RowSpan") ?? 1,
                columnOf is not null && id is { } known ? columnOf[known] : (int?)null,
                tree.Kids(cell).Length == 0);
        }).ToList()).ToList();
        Assert.True(identified > 0, name);
        return IsRegular(rows);
    }

    private static void CheckMarkedContent(Tree tree, string name)
    {
        var drawn = new HashSet<(int Page, int Mcid)>();
        foreach (var (number, content, _) in tree.Pages)
        {
            foreach (Match sequence in Regex.Matches(content, @"<</MCID (\d+)>> BDC"))
                Assert.True(drawn.Add((number, int.Parse(sequence.Groups[1].Value, CultureInfo.InvariantCulture))), name);
        }

        var held = new Dictionary<(int Page, int Mcid), int>();
        var seen = new HashSet<int>();
        var walk = new Stack<int>([tree.Table]);
        while (walk.Count > 0)
        {
            var element = walk.Pop();
            Assert.True(seen.Add(element), name);
            var page = Tree.Number(tree.Objects[element], "Pg");
            foreach (var item in tree.Items(element))
            {
                if (item.Groups["ref"].Success)
                {
                    walk.Push(int.Parse(item.Groups["ref"].Value, CultureInfo.InvariantCulture));
                    continue;
                }

                var key = item.Groups["mcid"].Success
                    ? (page!.Value, int.Parse(item.Groups["mcid"].Value, CultureInfo.InvariantCulture))
                    : (Tree.Number(item.Groups["mcr"].Value, "Pg")!.Value, Tree.Number(item.Groups["mcr"].Value, "MCID")!.Value);
                Assert.True(held.TryAdd(key, element), name);
            }
        }

        Assert.True(drawn.SetEquals(held.Keys), name);

        var root = Assert.Single(tree.Objects.Values, d => d.Contains("/Type /StructTreeRoot", StringComparison.Ordinal));
        var numberTree = tree.Objects[Tree.Number(root, "ParentTree")!.Value];
        var entries = Regex.Matches(Regex.Match(numberTree, @"/Nums \[([^\]]*)\]").Groups[1].Value, @"(\d+) (\d+) 0 R")
            .ToDictionary(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        foreach (var ((page, mcid), element) in held)
        {
            var parents = Regex.Matches(tree.Objects[entries[tree.Pages.Single(p => p.Number == page).Key!.Value]], @"(\d+) 0 R|null");
            Assert.True(mcid < parents.Count && parents[mcid].Value == $"{element} 0 R", name);
        }
    }
}
