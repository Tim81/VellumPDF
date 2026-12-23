// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// Looks at the rows of one <c>Table</c> element as they are written and reports a table that is not
/// a regular grid (#900).
/// </summary>
/// <remarks>
/// A cell takes the first free column of its row, then as many columns and rows as its
/// <c>ColSpan</c> and <c>RowSpan</c> say. That is how veraPDF reads the tree, which can differ from
/// where a cell is drawn (#876). One fault is named for a table, as veraPDF 1.30.4 does: the first
/// cell, in tree order, that reaches past the width of the first row or that overlaps, else the first
/// row that is narrower.
/// </remarks>
internal static class TableGridCheck
{
    public static void Report(
        LayoutDiagnosticSink sink, object table, List<(PdfStructElem Tr, int Row)> rows, int columns,
        Func<int, int> cutHeaderOver)
    {
        // For each column, the index of the first row in the tree that it is free in, and the table
        // row of the cell that holds it until then.
        var until = new List<int>(columns);
        var owner = new List<int>(columns);
        var first = 0;
        (int Row, int Filled)? narrower = null;

        for (var i = 0; i < rows.Count; i++)
        {
            var (tr, row) = rows[i];
            var column = 0;
            var wider = false;
            for (var c = 0; c < tr.Children.Count; c++)
            {
                var cell = tr.Children[c];
                while (column < until.Count && until[column] > i) column++;

                var end = column + (cell.TableColSpan ?? 1);
                // Once a cell of this row reaches past the first row, what overlaps after it is not named.
                wider |= i > 0 && end > first;
                for (; column < end; column++)
                {
                    if (column == until.Count) { until.Add(0); owner.Add(0); }
                    if (until[column] > i && !wider)
                    {
                        ReportOverlap(sink, table, row, c, owner[column]);
                        return;
                    }
                    until[column] = i + (cell.TableRowSpan ?? 1);
                    owner[column] = row;
                }
            }

            var filled = 0;
            var width = 0;
            for (var k = 0; k < until.Count; k++)
            {
                if (until[k] <= i) continue;
                filled++;
                width = k + 1;
            }

            if (i == 0) first = width;
            if (wider)
            {
                ReportRagged(sink, table, rows[0].Row, first, row, filled, wider: true);
                return;
            }

            if (width < first || filled < width) narrower ??= (row, filled);
        }

        if (narrower is not { } n)
            return;
        else if (cutHeaderOver(n.Row) is var header && header >= 0)
            ReportCutHeader(sink, table, header, n.Row, n.Filled, first);
        else
            ReportRagged(sink, table, rows[0].Row, first, n.Row, n.Filled, wider: false);
    }

    private static void ReportOverlap(LayoutDiagnosticSink sink, object table, int row, int cell, int from) =>
        Add(sink, table, string.Create(
            CultureInfo.InvariantCulture,
            $"Page {sink.CurrentPage}: in table row {row}, cell {cell} has a ColSpan that runs into the cell a " +
            $"RowSpan holds from row {from}, and the two are drawn over each other. The validator " +
            $"veraPDF refuses the file under its rule 7.2-15. Lower the ColSpan, or move the cell."));

    private static void ReportRagged(
        LayoutDiagnosticSink sink, object table, int firstRow, int first, int row, int filled, bool wider) =>
        Add(sink, table, string.Create(
            CultureInfo.InvariantCulture,
            $"Page {sink.CurrentPage}: table row {row} fills {filled} column(s) and row {firstRow} fills {first}. " +
            $"The validator veraPDF refuses the file under its rule " +
            $"{(wider ? "7.2-42" : "7.2-43")}. Give every row cells for the same number of columns, an empty " +
            $"cell where it has nothing to say."));

    private static void ReportCutHeader(
        LayoutDiagnosticSink sink, object table, int header, int row, int filled, int first) =>
        Add(sink, table, string.Create(
            CultureInfo.InvariantCulture,
            $"Page {sink.CurrentPage}: a page break cut the RowSpan of a header cell in table row {header}. The " +
            $"data rows it still covers on this page are laid out without it, so any cell to its right moves left, out of " +
            $"its column, and row {row} fills only {filled} of {first} column(s). The validator veraPDF " +
            $"refuses the file under its rule 7.2-43. End the RowSpan on the page it starts on, or remove it."));

    // One item for each table and page: an element of a caller's renderer can hold several tables.
    private static void Add(LayoutDiagnosticSink sink, object table, string message) =>
        sink.Report(
            LayoutDiagnosticCode.IrregularTable,
            ((long)(sink.CurrentPage ?? 0) << 32) | (uint)sink.TableOrdinal(table),
            message,
            perElement: true);
}
