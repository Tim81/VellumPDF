// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// What the layout and the drawing of a table ask of all its rows, found once and handed from page
/// to page (#517). Each answer is made the first time it is asked for. The object stands for the
/// rows as they were when it was made: <see cref="IsCurrent"/> says whether they still are.
/// </summary>
internal sealed class TableRowFacts(TableElement table)
{
    private readonly (int Version, int Rows, long SharedCells) _stamp = table.RowStamp;

    private List<int>? _headerRows;
    private HashSet<int>? _blockedAfter;
    private long[]? _spanReach;
    private bool? _holdsReferences;
    private bool? _holdsRunAnchors;

    public bool IsCurrent => table.RowStamp == _stamp;

    /// <summary>
    /// The indices of the repeatable header: the leading run of header rows when a row that is not a
    /// header follows it, and none otherwise.
    /// </summary>
    public List<int> HeaderRows => _headerRows ??= FindHeaderRowIndices(table.Rows);

    /// <summary>
    /// The rows after which the table is not split, because a span that starts in a data row at or
    /// before it continues into the next.
    /// </summary>
    public HashSet<int> BlockedAfter => _blockedAfter ??= FindBlockedAfter(table.Rows, HeaderRows.Count);

    public bool HoldsReferences => _holdsReferences ??= table.Rows.Any(r =>
    {
        TableMeasureProbe.VisitRow();
        return r.Cells.Any(c => c.HoldsReferences);
    });

    public bool HoldsRunAnchors => _holdsRunAnchors ??= table.Rows.Any(r =>
    {
        TableMeasureProbe.VisitRow();
        return r.Cells.Any(c => c is not null && c.HoldsRunAnchors);
    });

    /// <summary>
    /// True when row <paramref name="r"/> declares a <see cref="Cell.RowSpan"/> above one, or lies
    /// under one declared by an earlier row, header rows included.
    /// </summary>
    public bool InSpanGroup(int r) => (_spanReach ??= FindSpanReach(table.Rows))[r] >= r;

    // For each row, the last row that a span declared at or before it reaches. In long arithmetic,
    // so a span that would overflow int still counts here.
    private static long[] FindSpanReach(IReadOnlyList<Row> rows)
    {
        var reach = new long[rows.Count];
        var last = long.MinValue;
        for (var q = 0; q < rows.Count; q++)
        {
            TableMeasureProbe.VisitRow();
            var cells = rows[q].Cells;
            for (var c = 0; c < cells.Count; c++)
                if (cells[c].RowSpan > 1)
                    last = Math.Max(last, (long)q + cells[c].RowSpan - 1);
            reach[q] = last;
        }
        return reach;
    }

    // The end of a span is taken in int arithmetic: a span whose last row overflows int blocks
    // nothing (see Cell.RowSpan). Each row is added once, whatever the number of spans over it.
    private static HashSet<int> FindBlockedAfter(IReadOnlyList<Row> rows, int firstDataRow)
    {
        var blocked = new HashSet<int>();
        var next = firstDataRow;
        for (var r = firstDataRow; r < rows.Count; r++)
        {
            TableMeasureProbe.VisitRow();
            var cells = rows[r].Cells;
            for (var c = 0; c < cells.Count; c++)
            {
                if (cells[c].RowSpan <= 1) continue;
                var end = Math.Min(unchecked(r + cells[c].RowSpan - 1), rows.Count - 1);
                for (var row = Math.Max(r, next); row < end; row++)
                {
                    TableMeasureProbe.StepSpan();
                    blocked.Add(row);
                }
                next = Math.Max(next, end);
            }
        }
        return blocked;
    }

    // The leading run of header rows. A run that covers every row has no data below it to repeat
    // over; returning it would put the first data row past the last row, so the table would fit
    // nothing. The run stops at the first row that is not a header: header rows elsewhere in the
    // table draw as ordinary rows.
    internal static List<int> FindHeaderRowIndices(IReadOnlyList<Row> rows)
    {
        var indices = new List<int>();
        for (var i = 0; i < rows.Count; i++)
        {
            TableMeasureProbe.VisitRow();
            if (!rows[i].IsHeader) return indices;
            indices.Add(i);
        }
        return [];
    }
}
