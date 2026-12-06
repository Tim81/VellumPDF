// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Renderer for <see cref="Heading"/>. Delegates text layout/draw to
/// <see cref="ParagraphRenderer"/> and additionally registers a document
/// outline entry at the exact position where the heading lands.
/// </summary>
internal sealed class HeadingRenderer : IRenderer, IPlacementSource, IPageBreakSource, IKeepSource, ISpaceAfterSource
{
    private readonly Heading _heading;
    private readonly ParagraphRenderer _inner;
    private LayoutBox _occupied;

    /// <summary>
    /// The destination name a table of contents gave this placement of the heading when the heading
    /// holds no <see cref="Heading.Anchor"/> of its own, or null. Set by
    /// <see cref="GeneratedContents.Prepare"/> before any layout, once for each renderer, so a
    /// heading added twice has two names.
    /// </summary>
    internal string? GeneratedAnchor { get; set; }

    /// <summary>The name the heading's destination is registered under: its own anchor, else the
    /// generated one.</summary>
    internal string? DestinationName => _heading.Anchor ?? GeneratedAnchor;

    public HeadingRenderer(Heading heading)
    {
        ArgumentNullException.ThrowIfNull(heading);
        _heading = heading;
        var para = new Paragraph(heading.Runs)
        {
            Margins = heading.Margins,
            Alignment = heading.Alignment,
        };
        _inner = new ParagraphRenderer(para)
        {
            StructType = HeadingStructType(heading.Level),
            ElementLanguage = heading.Language,
            RunOwner = "A heading",
            AnchorOwner = heading,
        };
    }

    PageBreakMode IPageBreakSource.BreakBefore => _heading.BreakBefore;

    // Explicit, to match the public renderers.
    double ISpaceAfterSource.SpaceAfter => _heading.SpaceAfter;

    bool IKeepSource.KeepWithNext => _heading.KeepWithNext;

    bool IKeepSource.KeepTogether => _heading.KeepTogether;

    /// <summary>Maps a heading level (0-based) to a PDF structure type.</summary>
    private static string HeadingStructType(int level) => level switch
    {
        0 => "H1",
        1 => "H2",
        2 => "H3",
        3 => "H4",
        4 => "H5",
        _ => "H6",
    };

    // Private constructor used by the split path (inner already has StructType set). The split piece
    // draws the bookmark, so it carries the box it was placed in; without it the entry would target
    // layout y 0, the top of the page (#464).
    private HeadingRenderer(Heading heading, ParagraphRenderer inner, LayoutBox occupied, string? generatedAnchor)
    {
        _heading = heading;
        _inner = inner;
        _occupied = occupied;
        GeneratedAnchor = generatedAnchor;
    }

    public LayoutResult Layout(LayoutContext context)
    {
        var result = _inner.Layout(context);
        if (result.OccupiedArea.HasValue)
            _occupied = result.OccupiedArea.Value;

        // For Partial, wrap only the split piece (the part that fits) in a
        // HeadingRenderer so the outline entry fires once at first-draw.
        // The overflow is a plain ParagraphRenderer — no second bookmark entry.
        if (result.Status == LayoutResult.Outcome.Partial)
        {
            return LayoutResult.Partial(
                result.OccupiedArea!.Value,
                new HeadingRenderer(
                    _heading,
                    (ParagraphRenderer)result.SplitRenderer!,
                    result.OccupiedArea!.Value,
                    GeneratedAnchor),
                result.OverflowRenderer!);
        }

        return result;
    }

    // Explicit, and for the same y the outline entry below uses, so the plan and the /Dest it
    // writes are two routes to one fact. A split heading reports from the piece that holds its
    // first line; the overflow is a plain paragraph and reports nothing.
    void IPlacementSource.ReportPlacements(PlacementSink sink)
    {
        sink.Report(_heading, _occupied);
        if (DestinationName is { } anchor)
            sink.ReportAnchor(_heading, anchor, _occupied);

        // The runs' anchors are the inner paragraph's to report: it holds the lines, and a split
        // heading wraps the piece that holds the first of them.
        ((IPlacementSource)_inner).ReportPlacements(sink);
    }

    internal Heading Element => _heading;

    public void Draw(DrawContext ctx)
    {
        // Register outline entry at the top of the occupied area.
        // The unchecked core, not the validating overload: a heading's title is never null, and a
        // non-finite destination is refused later, by the writer, with ArgumentException.
        ctx.AddOutlineEntryCore(
            _heading.ResolvedBookmarkTitle, _heading.Level, _occupied.Y, _heading.BookmarkExpanded);
        _inner.Draw(ctx);
    }
}
