// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// Internal: the tagged links of one table cell as one page draws it. Made for each draw, so that
/// nothing about a cell's links is kept when the table changes.
/// </summary>
internal sealed class CellLinks
{
    private readonly TaggedLinks _writer;
    private readonly LinkSpan?[]? _runs;
    private readonly LinkSpan? _whole;
    private readonly double _cellX, _cellY, _cellRight, _cellBottom;
    private double _boxedLine = double.NaN;

    private CellLinks(
        DrawContext ctx, LinkSpan?[]? runs, LinkSpan? whole, double cellX, double cellY, double colW, double h)
    {
        _writer = new TaggedLinks(ctx, "P", null, LinkOwner.Cell);
        (_runs, _whole) = (runs, whole);
        (_cellX, _cellY, _cellRight, _cellBottom) = (cellX, cellY, cellX + colW, cellY + h);
    }

    /// <summary>
    /// Null when the cell is drawn without tagged links: no PDF/UA-1 claim, an untagged context, no
    /// page of the document, or no linked text in the cell.
    /// </summary>
    /// <summary>
    /// Whether links drawn on this context are tagged ones: under a PDF/UA-1 claim, in a tagged
    /// context that draws on a page of the document. No untagged link is written there.
    /// </summary>
    internal static bool Tags(DrawContext ctx) =>
        ctx.Tagged && ctx.DrawsOnOwnPage && ctx.Conformance == PdfConformance.PdfUA1;

    internal static CellLinks? For(
        DrawContext ctx, Cell cell, TextStyle cellStyle, bool honourBreaks,
        double cellX, double cellY, double colW, double h)
    {
        if (!Tags(ctx)) return null;

        // A cell built from runs links through its runs, so its style's link is not one.
        if (cell.RunText is { } runText)
        {
            return runText.Links(honourBreaks) is { } runs
                ? new CellLinks(ctx, runs, null, cellX, cellY, colW, h)
                : null;
        }

        if (!ParagraphRenderer.IsLinked(cellStyle)) return null;

        var text = cell.LaidOutContent;
        if (!honourBreaks) text = LayoutText.RemoveControlSpaces(text);
        if (text.All(LayoutText.IsWordSeparator)) return null;

        var whole = new LinkSpan(cellStyle.LinkUri, cellStyle.LinkAnchor);
        whole.Contents = LinkDescription.Of(text, whole.Target);
        return new CellLinks(ctx, null, whole, cellX, cellY, colW, h);
    }

    /// <summary>
    /// For each row, how many of its cells get a column, and so are drawn: the placement
    /// <c>TableRenderer.DrawRow</c> makes when the whole table stands on one page. A span from an
    /// earlier row can push the last cells of a row past the last column.
    /// </summary>
    internal static int[] DrawnCells(IReadOnlyList<Row> rows)
    {
        long columns = 0;
        foreach (var row in rows)
        {
            long sum = 0;
            foreach (var cell in row.Cells) sum += cell?.ColSpan ?? 1;
            columns = Math.Max(columns, sum);
        }

        var drawn = new int[rows.Count];
        var held = new Dictionary<(int Row, long Column), int>();
        for (var r = 0; r < rows.Count; r++)
        {
            var cells = rows[r].Cells;
            long col = 0;
            var next = 0;
            while (col < columns)
            {
                if (held.TryGetValue((r, col), out var span))
                {
                    col += span;
                    continue;
                }

                if (next >= cells.Count) break;
                var cell = cells[next++];
                var width = cell?.ColSpan ?? 1;
                for (var under = r + 1; under < rows.Count && under - r < (cell?.RowSpan ?? 1); under++)
                    for (var c = col; c < Math.Min(columns, col + width); c++)
                        held[(under, c)] = width;
                col += width;
            }

            drawn[r] = next;
        }

        return drawn;
    }

    /// <summary>The cell's paragraph, which holds its marked content and its Link elements.</summary>
    internal PdfStructElem Element => _writer.Element;

    /// <summary>
    /// Opens the sequence the text about to be shown belongs in, and adds what it covers inside the
    /// cell to its link. Text with no area inside the cell opens no link (there is nothing to click)
    /// and stays in the sequence that is open.
    /// </summary>
    internal void Show(string text, TextStyle style, int segment, double x, double width, double lineTop, double lineHeight)
    {
        var span = _runs is null ? _whole : _runs[segment];
        var left = Math.Max(x, _cellX);
        var right = Math.Min(x + width, _cellRight);
        var top = Math.Max(lineTop, _cellY);
        var bottom = Math.Min(lineTop + lineHeight, _cellBottom);

        // A NaN edge counts as an area, so that the save refuses it as it refuses any other.
        var area = !(right <= left) && !(bottom <= top);
        var boxed = area && span is not null && ParagraphRenderer.IsLinked(style) && width > 0;

        // StartX starts a box of its own, which the first box of a line takes: two lines cut at the
        // cell's top edge have the same top.
        var newLine = boxed && lineTop != _boxedLine;
        var fragment = new LineFragment(text, style, width) { Link = span, StartX = newLine ? x : null };
        _writer.Enter(fragment, area ? width : 0);
        if (!boxed) return;

        _boxedLine = lineTop;
        _writer.Cover(fragment, left, right - left, top, bottom - top);
    }

    /// <summary>Closes the last sequence and writes the annotations of the cell's links.</summary>
    internal void Finish() => _writer.Finish();
}
