// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Rendering;

// What the pieces of one split table share (#285): the Table, what report 303 has read of it, and
// the TR and cells of the row that the last page end cut. TableRenderer.Layout makes one where it
// splits and numbers the pieces as ParagraphRenderer does.
internal sealed class SplitTableTags
{
    internal SplitTags Table { get; } = new();

    // The rows of the one Table element, read as they are added to it.
    internal TableGridCheck Grid { get; set; } = new();

    internal CutRowElements? CutRow { get; set; }

    private Dictionary<int, AuthorRow>? _authorRows;

    private ((int Version, int Rows, long SharedCells) Stamp, int Row)? _overflowingSpan;

    // The first data row with a cell whose RowSpan ends past int.MaxValue, or -1. Read once for each
    // state of the table.
    internal int OverflowingSpan(
        IReadOnlyList<Row> rows, int headerRows, (int Version, int Rows, long SharedCells) stamp)
    {
        if (_overflowingSpan is not { } read || read.Stamp != stamp)
        {
            var found = -1;
            for (var r = headerRows; r < rows.Count && found < 0; r++)
                foreach (var cell in rows[r].Cells)
                    if ((long)r + cell.RowSpan > int.MaxValue) found = r;
            _overflowingSpan = read = (stamp, found);
        }

        return read.Row;
    }

    // What _authorRows was read from. A renderer of the caller's can change the rows or the columns
    // between two pages (#894).
    private ((int Version, int Rows, long SharedCells) Stamp, int Columns) _readFrom;

    // Where row <paramref name="row"/> stands in the whole table, as its author laid it out, or null
    // when it is tagged as it is drawn. The rows are those a header cell's RowSpan reaches and, from
    // there, those a data cell's RowSpan joins to them. A cell fits when its whole ColSpan stands in
    // free columns, and one row that does not fit leaves every row of the range as drawn, so that the
    // rows of one range are never read from two layouts. The range is read once for each state of the
    // table.
    internal AuthorRow? Author(
        IReadOnlyList<Row> rows, int headerRows, (int Version, int Rows, long SharedCells) stamp, int row, int columns)
    {
        if (_authorRows is null || _readFrom != (stamp, columns))
        {
            _readFrom = (stamp, columns);
            _authorRows = Read(rows, headerRows, columns);
        }

        // A cell added without a change of the stamp leaves the row as drawn.
        return _authorRows.TryGetValue(row, out var author) && author.Cells == rows[row].Cells.Count ? author : null;
    }

    private static Dictionary<int, AuthorRow> Read(IReadOnlyList<Row> rows, int headerRows, int columns)
    {
        var read = new Dictionary<int, AuthorRow>();
        long end = 0;
        for (var h = 0; h < headerRows; h++)
            foreach (var cell in rows[h].Cells)
                end = Math.Max(end, (long)h + cell.RowSpan);
        if (end <= headerRows) return read;

        var until = new long[columns];
        var header = new bool[columns];
        for (var r = 0; r < rows.Count && r < end; r++)
        {
            var cells = rows[r].Cells;
            var gaps = new List<(int Before, int Width)>();
            var (column, width) = (0, 0);

            // Takes the columns that are not free up to the next free one. A column a header cell
            // holds counts as empty, because that cell is not drawn over this row's page; one a data
            // cell holds ends the stretch.
            void SkipHeld(int before)
            {
                for (; column < columns && until[column] > r; column++)
                {
                    if (header[column]) width++;
                    else End(before);
                }
            }

            void End(int before)
            {
                if (width > 0) gaps.Add((before, width));
                width = 0;
            }

            for (var i = 0; i < cells.Count; i++)
            {
                SkipHeld(i);
                End(i);
                var span = cells[i].ColSpan;
                if (span > columns - column) { read.Clear(); return read; }
                for (var k = 0; k < span; k++)
                    if (until[column + k] > r) { read.Clear(); return read; }
                for (var k = 0; k < span; k++, column++)
                    (until[column], header[column]) = ((long)r + cells[i].RowSpan, r < headerRows);
                if (r >= headerRows) end = Math.Max(end, (long)r + cells[i].RowSpan);
            }

            while (column < columns)
            {
                SkipHeld(cells.Count);
                if (column < columns)
                {
                    width++;
                    column++;
                }
            }

            End(cells.Count);
            if (r >= headerRows) read[r] = new AuthorRow(cells.Count, gaps);
        }

        return read;
    }
}

// Of a row of the author's table: how many cells it has, and each stretch of columns that the row
// writes an empty TD for, with the number of cells that stand before it.
internal sealed record AuthorRow(int Cells, IReadOnlyList<(int Before, int Width)> Gaps);

// The TR of a cut row, and for each of its cells the TH or TD and the paragraph, which is null
// while no page has drawn a line of the cell.
internal sealed class CutRowElements(int row, PdfStructElem tr)
{
    internal int Row { get; } = row;

    internal PdfStructElem Tr { get; } = tr;

    internal Dictionary<int, (PdfStructElem Cell, PdfStructElem? Paragraph)> Cells { get; } = [];
}
