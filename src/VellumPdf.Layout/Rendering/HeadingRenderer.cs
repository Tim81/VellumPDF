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
    private ParagraphRenderer _inner;
    private LayoutBox _occupied;

    // What the walk of this save drew before the text: the number, its suffix and the title
    // separator. Null for a heading with no number. It lives here and not on the Heading, so each
    // placement has its own and a later save starts from the elements.
    private string? _numberPrefix;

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
        // The tag of a renderer that no document tags: the one its level gives.
        Tag = OwnTag(heading.Level);
        _inner = BuildInner(heading, heading.Runs, Tag);
    }

    private static ParagraphRenderer BuildInner(Heading heading, IEnumerable<TextRun> runs, long tag)
    {
        var para = new Paragraph(runs)
        {
            Margins = heading.Margins,
            Alignment = heading.Alignment,
        };
        return new ParagraphRenderer(para)
        {
            StructType = StructTypeOf(tag),
            ElementLanguage = heading.Language,
            RunOwner = "A heading",
            AnchorOwner = heading,
        };
    }

    /// <summary>
    /// Draws <paramref name="prefix"/> before the heading's text, or, with null, nothing: the
    /// heading as it was built. Called by the walk of every save before any layout, so the
    /// renderer is always rebuilt from the heading and a number never accumulates.
    /// </summary>
    internal void ApplyNumber(TextRun? prefix)
    {
        if (prefix is null && _numberPrefix is null) return;
        _numberPrefix = prefix?.Text;
        _inner = BuildInner(_heading, prefix is null ? _heading.Runs : [prefix, .. _heading.Runs], Tag);
    }

    /// <summary>
    /// The title with its number, as the outline shows it unless
    /// <see cref="Heading.BookmarkTitle"/> is set. A run with <see cref="TextRun.ActualText"/> is
    /// read as that text. Without a number and without one it is the heading's text.
    /// <c>{chapter}</c> reads the same title without the number (<see cref="Heading.BookmarkTitle"/>
    /// when it is set, else the text with each run's value). A table of contents line prints the
    /// number, then <see cref="Heading.BookmarkTitle"/>, or the drawn text with each run's
    /// <see cref="TextRun.ActualText"/> on it.
    /// </summary>
    internal string DisplayTitle => _numberPrefix + _heading.SpokenText;

    /// <summary>The characters of the number drawn before the text; 0 for none.</summary>
    internal int NumberPrefixLength => _numberPrefix?.Length ?? 0;

    PageBreakMode IPageBreakSource.BreakBefore => _heading.BreakBefore;

    // Explicit, to match the public renderers.
    double ISpaceAfterSource.SpaceAfter => _heading.SpaceAfter;

    bool IKeepSource.KeepWithNext => _heading.KeepWithNext;

    bool IKeepSource.KeepTogether => _heading.KeepTogether;

    /// <summary>
    /// The zero-based number of the Hn tag of this heading in the save under way: the heading is
    /// <c>H</c>(Tag + 1).
    /// </summary>
    internal long Tag { get; private set; }

    /// <summary>
    /// Sets the tag; <paramref name="pastSixthAsH6"/> writes a level past the sixth as <c>H6</c>.
    /// Called for every heading of every save before anything reads a tag.
    /// </summary>
    internal void ApplyTag(bool pastSixthAsH6)
    {
        Tag = pastSixthAsH6 && _heading.Level > 5 ? 5 : OwnTag(_heading.Level);
        _inner.StructType = StructTypeOf(Tag);
    }

    // The tag a level has by itself: the level, and H6 for a negative one (#514). A long, so that
    // the number of the largest level can be composed.
    internal static long OwnTag(int level) => level < 0 ? 5 : level;

    private static string StructTypeOf(long tag) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"H{tag + 1}");

    // ISO 14289-1, 7.1: a non-standard type is mapped to the nearest standard one. H7 and up are not
    // types of ISO 32000-1, and H6 is its last heading type (#514). Null for every other type.
    internal static string? RoleOf(string structType) =>
        structType is ['H', _, ..] and not ("H1" or "H2" or "H3" or "H4" or "H5" or "H6") ? "H6" : null;

    // Private constructor used by the split path (inner already has StructType set). The split piece
    // draws the bookmark, so it carries the box it was placed in; without it the entry would target
    // layout y 0, the top of the page (#464).
    private HeadingRenderer(
        Heading heading, ParagraphRenderer inner, LayoutBox occupied, string? numberPrefix, string? generatedAnchor)
    {
        _heading = heading;
        _numberPrefix = numberPrefix;
        _inner = inner;
        _occupied = occupied;
        GeneratedAnchor = generatedAnchor;
    }

    // See ParagraphRenderer.LinesAt and SplitAs233Copy. Removed in 3.0 (#688).
    internal int LinesAt(double boxWidth, bool atPlaces) => _inner.LinesAt(boxWidth, atPlaces);

    internal HeadingRenderer? SplitAs233Copy() =>
        _inner.SplitAs233Copy() is { } inner
            ? new HeadingRenderer(_heading, inner, _occupied, _numberPrefix, GeneratedAnchor)
            : null;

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
                    _numberPrefix,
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
            _heading.BookmarkTitle ?? DisplayTitle, _heading.Level, _occupied.Y, _heading.BookmarkExpanded);
        _inner.Draw(ctx);
    }
}
