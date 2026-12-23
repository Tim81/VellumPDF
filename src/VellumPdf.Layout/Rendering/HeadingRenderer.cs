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
internal sealed class HeadingRenderer : IRenderer, IPlacementSource, IPageBreakSource, IKeepSource, ISpaceAfterSource, IContinuationTwin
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
        _inner = BuildInner(heading, heading.Runs);
    }

    private static ParagraphRenderer BuildInner(Heading heading, IEnumerable<TextRun> runs)
    {
        var para = new Paragraph(runs)
        {
            Margins = heading.Margins,
            Alignment = heading.Alignment,
        };
        return new ParagraphRenderer(para)
        {
            StructType = HeadingStructType(heading.Level),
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
        _inner = BuildInner(_heading, prefix is null ? _heading.Runs : [prefix, .. _heading.Runs]);
    }

    /// <summary>
    /// The title with its number, as the heading draws it and the outline shows it unless
    /// <see cref="Heading.BookmarkTitle"/> is set. Without a number it is the heading's text.
    /// <c>{chapter}</c> reads the title without the number (<see cref="Heading.Text"/>, or
    /// <see cref="Heading.BookmarkTitle"/> when it is set). A table of contents line prints the
    /// number, then that same title.
    /// </summary>
    internal string DisplayTitle => _numberPrefix + _heading.Text;

    /// <summary>The characters of the number drawn before the text; 0 for none.</summary>
    internal int NumberPrefixLength => _numberPrefix?.Length ?? 0;

    PageBreakMode IPageBreakSource.BreakBefore => _heading.BreakBefore;

    // Explicit, to match the public renderers.
    double ISpaceAfterSource.SpaceAfter => _heading.SpaceAfter;

    bool IKeepSource.KeepWithNext => _heading.KeepWithNext;

    bool IKeepSource.KeepTogether => _heading.KeepTogether;

    /// <summary>
    /// The zero-based number of the Hn tag a heading level is written as: 0 to 4 for H1 to H5, and 5,
    /// which is H6, for every other level, negative ones included.
    /// </summary>
    internal static int TagIndex(int level) => level is >= 0 and <= 4 ? level : 5;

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
    private HeadingRenderer(
        Heading heading, ParagraphRenderer inner, LayoutBox occupied, string? numberPrefix, string? generatedAnchor)
    {
        _heading = heading;
        _numberPrefix = numberPrefix;
        _inner = inner;
        _occupied = occupied;
        GeneratedAnchor = generatedAnchor;
    }

    internal string Describe() => _inner.Describe();

    // The heading split as 2.3.3 split it, the same object on every call. Removed in 3.0 (#688).
    private HeadingRenderer? _twin;

    IRenderer IContinuationTwin.Twin() =>
        _twin ??= new HeadingRenderer(_heading, _inner.TwinAs233(), _occupied, _numberPrefix, GeneratedAnchor);

    public LayoutResult Layout(LayoutContext context)
    {
        // A heading the document addressed reports for its paragraph, which it lays out under a
        // context of its own so that the paragraph reports nothing. Removed in 3.0 (#688).
        var session = context.Session;
        var reports = _inner.CouldReachTheLimit(context.BreakLongWordsAtPlaces)
            && session is not null && ReferenceEquals(session.Called, this)
            && session.Save == ListLayoutRun.CurrentSave;
        var result = _inner.Layout(
            reports ? context.Address(this, _inner, context.Area, context.AtPageTop, context.HonourLineCounts) : context);
        if (reports && session is { Mode: ContinuationMode.Undecided, Probing: false })
            session.Report(this, _inner.LineBound);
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
