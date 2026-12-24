// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// Looks at the rows of one <c>Table</c> element as they are written and reports a table that is not
/// a regular grid (#900). An element that pages share is read a page at a time, and reported once (#285).
/// </summary>
/// <remarks>
/// A cell takes the first free column of its row, then as many columns and rows as its
/// <c>ColSpan</c> and <c>RowSpan</c> say. That is how veraPDF reads the tree, which can differ from
/// where a cell is drawn (#876). One fault is named for a table, as veraPDF 1.30.4 does: the first
/// cell, in tree order, that reaches past the width of the first row or that overlaps, else the first
/// row that is narrower.
/// </remarks>
internal sealed class TableGridCheck
{
    // For each column, the index of the first row in the tree that it is free in, and the table
    // row of the cell that holds it until then.
    private readonly List<int> _until = [];
    private readonly List<int> _owner = [];
    private int _rows;
    private int _firstRow;
    private int _first;
    private bool _reported;

    // A narrower row or a cut header, found on a page and kept until the last one: a wider row or an
    // overlap anywhere in the element is named before it.
    private (int? Page, Action Report)? _pending;

    /// <summary>Reads <paramref name="rows"/>, the rows added to the element since the last call.</summary>
    public void Report(
        LayoutDiagnosticSink sink, object table, List<(PdfStructElem Tr, int Row)> rows,
        Func<int, int> cutHeaderOver, (int Header, int Row)? filledCut = null, bool more = false)
    {
        if (_reported) return;
        var until = _until;
        var owner = _owner;
        (int Row, int Filled)? narrower = null;

        foreach (var (tr, row) in rows)
        {
            var i = _rows++;
            if (i == 0) _firstRow = row;
            var column = 0;
            var wider = false;
            for (var c = 0; c < tr.Children.Count; c++)
            {
                var cell = tr.Children[c];
                while (column < until.Count && until[column] > i) column++;

                var end = column + (cell.TableColSpan ?? 1);
                // Once a cell of this row reaches past the first row, what overlaps after it is not named.
                wider |= i > 0 && end > _first;
                for (; column < end; column++)
                {
                    if (column == until.Count) { until.Add(0); owner.Add(0); }
                    if (until[column] > i && !wider)
                    {
                        _reported = true;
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

            if (i == 0) _first = width;
            if (wider)
            {
                _reported = true;
                ReportRagged(sink, table, _firstRow, _first, row, filled, wider: true);
                return;
            }

            if (width < _first || filled < width) narrower ??= (row, filled);
        }

        if (_pending is null)
        {
            var page = sink.CurrentPage;
            if (filledCut is { } cut)
                _pending = (page, () => ReportFilledCutHeader(sink, table, cut.Header));
            else if (narrower is { } n)
            {
                var (firstRow, first) = (_firstRow, _first);
                if (cutHeaderOver(n.Row) is var header && header >= 0)
                    _pending = (page, () => ReportCutHeader(sink, table, header, n.Row, n.Filled, first));
                else
                    _pending = (page, () => ReportRagged(sink, table, firstRow, first, n.Row, n.Filled, wider: false));
            }
        }

        if (more || _pending is not { } pending) return;

        // Reported as of the page it was found on.
        _reported = true;
        var current = sink.CurrentPage;
        sink.CurrentPage = pending.Page;
        pending.Report();
        sink.CurrentPage = current;
    }

    private static void ReportFilledCutHeader(LayoutDiagnosticSink sink, object table, int header) =>
        Add(sink, table, string.Create(
            CultureInfo.InvariantCulture,
            $"Page {sink.CurrentPage}: a page break cut the RowSpan of a header cell in table row {header}. The " +
            $"data rows it still covers on this page are laid out without it, so any cell to its right is drawn moved " +
            $"left, out of its column. The structure tree keeps each cell in its column. End the RowSpan on the " +
            $"page it starts on, or remove it."));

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
