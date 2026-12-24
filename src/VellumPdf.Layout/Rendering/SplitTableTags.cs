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

    // Where row <paramref name="row"/>, under a header cell's RowSpan, stands in the whole table, as
    // its author laid it out; null when its cells do not fit the columns free there. The rows that
    // any header span reaches are read once.
    internal AuthorRow? Author(IReadOnlyList<Row> rows, int headerRows, int row, int columns)
    {
        if (_authorRows is null)
        {
            _authorRows = [];
            long end = 0;
            for (var h = 0; h < headerRows; h++)
                foreach (var cell in rows[h].Cells)
                    end = Math.Max(end, (long)h + cell.RowSpan);

            var until = new long[columns];
            var header = new bool[columns];
            for (var r = 0; r < rows.Count && r < end; r++)
            {
                var cells = rows[r].Cells;
                var before = new int[cells.Count];
                int column = 0, held = 0, free = 0;
                var fits = true;
                for (var i = 0; i < cells.Count; i++)
                {
                    for (; column < columns && until[column] > r; column++)
                        if (header[column]) held++;
                    if (column >= columns)
                    {
                        fits = false;
                        break;
                    }

                    before[i] = held;
                    var span = Math.Min(cells[i].ColSpan, columns - column);
                    for (var k = 0; k < span; k++, column++)
                        (until[column], header[column]) = ((long)r + cells[i].RowSpan, r < headerRows);
                }

                for (; column < columns; column++)
                {
                    if (until[column] <= r) free++;
                    else if (header[column]) held++;
                }

                if (fits && r >= headerRows) _authorRows[r] = new AuthorRow(before, held, free);
            }
        }

        return _authorRows.GetValueOrDefault(row);
    }
}

// Of a row under a header cell's RowSpan: for each of its cells, how many columns that header cells
// hold stand left of it, how many they hold in the row, and how many no cell covers.
internal sealed record AuthorRow(int[] HeldBefore, int Held, int Free);

// The TR of a cut row, and for each of its cells the TH or TD and the paragraph, which is null
// while no page has drawn a line of the cell.
internal sealed class CutRowElements(int row, PdfStructElem tr)
{
    internal int Row { get; } = row;

    internal PdfStructElem Tr { get; } = tr;

    internal Dictionary<int, (PdfStructElem Cell, PdfStructElem? Paragraph)> Cells { get; } = [];
}
