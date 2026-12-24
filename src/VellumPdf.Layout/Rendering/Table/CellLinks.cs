// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// Internal: the tagged links of one table cell as one page draws it. Made for each draw, and for a
/// later piece of a cut row it writes into the paragraph the cell already has. What the
/// links of a cell are (<see cref="Described"/>) is read at each draw too, except for a cut row, which
/// keeps it with its lines.
/// </summary>
internal sealed class CellLinks
{
    private readonly TaggedLinks _writer;
    private readonly LinkSpan?[]? _runs;
    private readonly LinkSpan? _whole;
    private readonly double _cellX, _cellY, _cellRight, _cellBottom;

    /// <summary>
    /// The links of a cell: <paramref name="Runs"/> by run segment for a cell of runs,
    /// <paramref name="Whole"/> for a string cell. <paramref name="Unwritten"/> is true for a string
    /// cell whose link to a URI has nothing to describe it, which is left out and reported.
    /// </summary>
    internal sealed record Described(LinkSpan?[]? Runs, LinkSpan? Whole, bool Unwritten = false);

    private static readonly Described NoLink = new(null, null);

    /// <summary>How often this thread has read the links of a cell; the tests read it.</summary>
    [ThreadStatic]
    internal static int Descriptions;

    private CellLinks(
        DrawContext ctx, string? language, Described links, (int Row, int Cell) at,
        double cellX, double cellY, double colW, double h, PdfStructElem? continued)
    {
        _writer = new TaggedLinks(ctx, "P", language, LinkOwner.Cell, at, continued);
        (_runs, _whole) = (links.Runs, links.Whole);
        (_cellX, _cellY, _cellRight, _cellBottom) = (cellX, cellY, cellX + colW, cellY + h);
    }

    /// <summary>
    /// Whether links drawn on this context are tagged ones: under a PDF/UA-1 claim, in a tagged
    /// context that draws on a page of the document. No untagged link is written there.
    /// </summary>
    internal static bool Tags(DrawContext ctx) =>
        ctx.Tagged && ctx.DrawsOnOwnPage && ctx.Conformance == PdfConformance.PdfUA1;

    /// <summary>
    /// The links of <paramref name="cell"/>, for a cell that is drawn where <see cref="Tags"/> is true.
    /// </summary>
    internal static Described Describe(Cell cell, TextStyle cellStyle, bool honourBreaks)
    {
        Descriptions++;

        // A cell built from runs links through its runs, so its style's link is not one.
        if (cell.RunText is { } runText)
            return new Described(runText.Links(honourBreaks), null);

        if (!ParagraphRenderer.IsLinked(cellStyle)) return NoLink;

        var text = cell.LaidOutContent;
        if (!honourBreaks) text = LayoutText.RemoveControlSpaces(text);
        var whole = new LinkSpan(cellStyle.LinkUri, cellStyle.LinkAnchor);
        whole.Contents = LinkDescription.Of(text, whole.Target);

        // A released version wrote no link for a string cell, so a blank one stays a file that saves:
        // the link is left out and reported (#550). An anchor link is new in 2.4 and is refused. This is
        // asked first, so that a cell of wide spaces is reported: it draws a line, where one of ordinary
        // spaces draws none and reports nothing.
        if (whole.Contents is null && whole.Uri is not null) return new Described(null, null, Unwritten: true);

        return text.All(LayoutText.IsWordSeparator) ? NoLink : new Described(null, whole);
    }

    /// <summary>
    /// Null when the cell has no tagged link. <paramref name="at"/> names the cell in a refusal.
    /// <paramref name="continued"/> is the paragraph an earlier page made for the cell, or null.
    /// </summary>
    internal static CellLinks? For(
        DrawContext ctx, Described links, string? language, (int Row, int Cell) at,
        double cellX, double cellY, double colW, double h, PdfStructElem? continued) =>
        links.Runs is null && links.Whole is null
            ? null
            : new CellLinks(ctx, language, links, at, cellX, cellY, colW, h, continued);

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

        var fragment = new LineFragment(text, style, width) { Link = span };
        _writer.Line(top, bottom - top);
        _writer.Enter(fragment, area ? right - left : 0, left);
        if (!boxed) return;

        _writer.Cover(fragment, left, right - left, top, bottom - top);
    }

    /// <summary>Whether the open sequence is that of a Link which declares its language itself.</summary>
    internal bool CarriesLanguage => _writer.CarriesLanguage;

    /// <summary>Takes the sequences of the cell's replaced runs, so that none stays open where a link changes.</summary>
    internal void Nest(ActualTextSpans? spans) => _writer.Spans = spans;

    /// <summary>Closes the last sequence and writes the annotations of the cell's links.</summary>
    internal void Finish() => _writer.Finish();
}
