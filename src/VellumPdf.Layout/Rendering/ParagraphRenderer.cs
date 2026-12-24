// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Two-phase renderer for <see cref="Paragraph"/>.
/// Phase 1 (Layout): greedy word-wrap across all runs; produces a list of LineFragment arrays.
/// Phase 2 (Draw):   emits Tm/Tj/Tw PDF operators, switching font+colour only on change.
/// Supports Standard-14 fonts (Latin-1 ShowText) and embedded TrueType (hex glyph run).
/// Justification: Tw for Standard-14 lines; explicit per-word Tm for embedded-font lines.
/// </summary>
/// <remarks>
/// The document creates one for each <see cref="Paragraph"/>. The document calls
/// <see cref="Layout"/> during a save, so the exceptions on that method reach you from the save. A
/// negative start line makes <see cref="Draw"/> throw.
/// <para><b>In a tagged document the pieces of a split are one structure element</b>, with marked
/// content on each page, where each piece is drawn once, after the piece before it, on a page of
/// the same document. A piece drawn any other way starts an element of its own, as does one drawn
/// back on an earlier page of the split. A tagged save throws
/// <see cref="InvalidOperationException"/> where a second canvas drew tagged content on one page,
/// because each canvas counts its marked content from 0, and where a page is not one of the
/// document's (see <see cref="DrawContext"/>).</para>
/// </remarks>
public sealed partial class ParagraphRenderer : IRenderer, IPageBreakSource, IKeepSource, IPlacementSource, ISpaceAfterSource
{
    private readonly Paragraph _para;

    // Computed during Layout:
    private List<LineFragment[]>? _lines;

    // The value of LayoutContext.BreakLongWordsAtPlaces this renderer wrapped under, fixed by the
    // first Layout that wraps text and carried by every piece. A later Layout with the other value
    // is refused, so the lines, the line height taken from them and the start line of every piece
    // always belong to one wrap, and Draw and the line counts read the value they were made with.
    private bool _atPlaces;
    private bool _bound;

    // The value of LayoutContext.KeepSpacesInTheirRun, bound and refused as _atPlaces is.
    private bool _ownRunSpaces;

    /// <summary>The value this renderer is bound to; false until the first Layout that wraps.</summary>
    internal bool OwnRunSpaces => _ownRunSpaces;

    // With the setting on, the styles the last wrap measured spaces in. A space at a line break is
    // in no fragment, and its size is refused all the same.
    private List<TextStyle?>? _spaceStyles;

    /// <summary>The value this renderer is bound to; false until the first Layout that wraps.</summary>
    internal bool AtPlaces => _atPlaces;

    /// <summary>
    /// The calls of <see cref="Bind"/> this thread made, which a test reads to see that a list
    /// does not bind all its entries again for each page.
    /// </summary>
    [ThreadStatic]
    internal static int BindCalls;

    // Bind for a line count taken ahead of the layout, which is not one of the binds BindCalls
    // counts.
    internal void BindForCount(bool value, bool ownRunSpaces)
    {
        if (!_bound) (_atPlaces, _ownRunSpaces, _bound) = (value, ownRunSpaces, true);
    }

    // Fixes the value on first use and refuses the other afterwards.
    internal void Bind(bool value, bool ownRunSpaces)
    {
        BindCalls++;
        if (!_bound)
        {
            (_atPlaces, _ownRunSpaces, _bound) = (value, ownRunSpaces, true);
        }
        else if (_atPlaces != value)
        {
            throw new InvalidOperationException(
                "A paragraph renderer, or a piece it was split into, was first laid out with LayoutContext.BreakLongWordsAtPlaces set to "
                + (_atPlaces ? "true" : "false") + " and is now laid out with it set to " + (value ? "true" : "false")
                + ". Its lines and the start lines of its pieces belong to the first value. Lay a new renderer out for the other value.");
        }
        else if (_ownRunSpaces != ownRunSpaces)
        {
            throw new InvalidOperationException(
                "A paragraph renderer, or a piece it was split into, was first laid out with LayoutContext.KeepSpacesInTheirRun set to "
                + (_ownRunSpaces ? "true" : "false") + " and is now laid out with it set to " + (ownRunSpaces ? "true" : "false")
                + ". Its lines and the start lines of its pieces belong to the first value. Lay a new renderer out for the other value.");
        }
    }
    private List<LineEnd>? _lineEnds;  // one per entry of _lines

    /// <summary>
    /// True on the piece a split returns when the paragraph's line counts could not be met at the
    /// top of a page and the split was made where the page ends. The document reads it to report.
    /// </summary>
    internal bool MinLinesRelaxed { get; init; }

    /// <summary>How many times this instance wrapped its text; the cache keeps it at one.</summary>
    internal int WrapCalls { get; private set; }

    /// <summary>
    /// How many fragments this instance visited taking the line height; the wrap makes it one pass.
    /// </summary>
    internal int LeadingVisits { get; private set; }
    private double _lineHeight;      // max EffectiveLeading across the paragraph
    private bool _lineHeightTaken;   // _lineHeight is taken: max over all of _lines, or the default
    private LayoutBox _occupied;

    // How many runs with a null style yielded no word, found where the wrap is made and cached with
    // it. A split paragraph shares its wrap between its pieces, so only the piece that starts at
    // line 0 reports them; see Draw.
    private int _nullStyleRuns;

    // How many of the paragraph's tab stops lie beyond the width the wrap was made at, counted
    // only when its text holds a tab; reported once from Draw, like _nullStyleRuns.
    private int _tabStopsBeyond;

    // The labels of the page references the wrap read, or null when it read none. A wrap whose
    // labels the table no longer holds is made again. The pieces a split returns carry the wrap but
    // not this, so a piece never wraps again: its labels cannot change within the pass that
    // made it.
    private ReferenceReads? _reads;

    // The line each anchored run's first word character is drawn on, built with the wrap and
    // rebuilt with it when a page reference's label changes, since a wider label can move a run to
    // another line. Null when no run holds an anchor. Both halves of a split carry it, because the
    // piece that holds the line reports it.
    private RunAnchorLine[]? _runAnchors;

    // The runs and the tab setting the wrap was made from, for the descriptions of tagged links.
    private IReadOnlyList<TextRun>? _wrappedRuns;
    private bool _wrappedTabbed;

    // Whether a line holds text of a run with ActualText.
    private bool _replaces;

    /// <summary>
    /// The renderer whose text describes this one's link: the content of a list item, for its
    /// marker. Null otherwise.
    /// </summary>
    internal ParagraphRenderer? DescribedBy { get; set; }

    // Pagination window: only lines[_startLine.._endLine) are in this renderer.
    private readonly int _startLine;
    private int _endLine;  // exclusive

    /// <summary>Creates a renderer for the paragraph, optionally starting at <paramref name="startLine"/> for pagination.</summary>
    /// <remarks>
    /// A null <paramref name="para"/> is refused here. Nothing else is checked. A
    /// negative <paramref name="startLine"/> makes <see cref="Layout"/> count that many lines more
    /// than the text holds, and makes <see cref="Draw"/> throw. A start past the last line lays out
    /// as <see cref="LayoutResult.Outcome.Nothing"/>, so a document saving it throws
    /// <see cref="InvalidOperationException"/> saying the element is too tall to fit. A renderer
    /// built directly ignores the paragraph's <see cref="Paragraph.Language"/>.
    /// <para>Do not pass a start outside the paragraph's lines. 3.0 will throw
    /// from this call.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="para"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised later from <see cref="Draw"/>, not from this constructor, when
    /// <paramref name="startLine"/> is negative.
    /// </exception>
    public ParagraphRenderer(Paragraph para, int startLine = 0)
    {
        ArgumentNullException.ThrowIfNull(para);
        _para = para;
        _startLine = startLine;
    }

    // Explicit, because the renderer is a public class and an implicit member would be public API.
    // The mode belongs to the element, so a renderer added through Document.Add(IRenderer) honours
    // it as well.
    PageBreakMode IPageBreakSource.BreakBefore => _para.BreakBefore;

    // Explicit, because a public renderer would otherwise gain a public member. The gap belongs to
    // the element, so a renderer added through Document.Add(IRenderer) honours it as well.
    double ISpaceAfterSource.SpaceAfter => _para.SpaceAfter;

    // Explicit, as above, and for the same reason: a renderer added through Document.Add(IRenderer)
    // keeps the element's request.
    bool IKeepSource.KeepWithNext => _para.KeepWithNext;

    bool IKeepSource.KeepTogether => _para.KeepTogether;

    // Explicit, as above. The paragraph's anchor lands where its first line does, so only the piece
    // that starts at line 0 reports it; the overflow of a split paragraph starts later and reports
    // nothing, which is what keeps the destination on the page the first line is on.
    void IPlacementSource.ReportPlacements(PlacementSink sink)
    {
        if (_startLine == 0 && _para.Anchor is { } anchor)
            sink.ReportAnchor(_para, anchor, _occupied);
        if (_runAnchors is null) return;

        foreach (var placed in RunAnchorsPlaced())
            sink.ReportRunAnchor(placed.Run, AnchorOwner ?? _para, placed.Name, placed.Box);
    }

    /// <summary>
    /// The element the navigation plan read this renderer's runs in, when that is not the paragraph
    /// the renderer draws: a heading draws through a paragraph of its own making. Null otherwise.
    /// A run's anchor counts only when this is the element the plan holds the run in.
    /// </summary>
    internal object? AnchorOwner { get; set; }

    /// <summary>One anchored run whose line this renderer places: where the line is.</summary>
    internal readonly record struct PlacedRunAnchor(TextRun Run, string Name, int Line, LayoutBox Box);

    /// <summary>
    /// The anchored runs whose first word character is on a line this renderer places, which are
    /// the lines from its start line up to its end line, so a split paragraph reports a run from
    /// the one piece that holds its line. The box is the line itself: its top is the placed area's
    /// top plus the lines above it in this piece, which for the first line of the piece is the
    /// area's own top, the y the element's anchor is written at.
    /// </summary>
    internal List<PlacedRunAnchor> RunAnchorsPlaced()
    {
        var found = new List<PlacedRunAnchor>();
        if (_runAnchors is null) return found;
        foreach (var anchor in _runAnchors)
        {
            if (anchor.Line < _startLine || anchor.Line >= _endLine) continue;
            var top = anchor.Line == _startLine ? _occupied.Y : _occupied.Y + (anchor.Line - _startLine) * _lineHeight;
            found.Add(new PlacedRunAnchor(
                anchor.Run, anchor.Name, anchor.Line, new LayoutBox(_occupied.X, top, _occupied.Width, _lineHeight)));
        }

        return found;
    }

    // How far the font bounding boxes of the lines this renderer draws reach above and below the box
    // it occupies. A line's baseline is its largest font size below the line's top, so a descender of
    // 0.225 em passes a last line whose leading is 1.2 em (#587).
    internal (double Above, double Below) FontBoxOverhang()
    {
        var above = 0.0;
        var below = 0.0;
        if (_lines is null) return (above, below);

        var height = (_endLine - _startLine) * _lineHeight;
        for (var i = _startLine; i < _endLine; i++)
        {
            var fragments = _lines[i];
            if (fragments.Length == 0) continue;
            var top = (i - _startLine) * _lineHeight;
            var baseline = top + fragments.Max(f => f.Style.FontSize);
            foreach (var fragment in fragments)
            {
                var (ascent, descent) = BandFontExtent.Of(fragment.Style, fragment.Text);
                above = Math.Max(above, ascent * fragment.Style.FontSize - baseline);
                below = Math.Max(below, baseline + descent * fragment.Style.FontSize - height);
            }
        }

        return (above, below);
    }

    /// <summary>The first line this renderer places.</summary>
    internal int StartLine => _startLine;

    /// <summary>One past the last line this renderer placed in its last layout.</summary>
    internal int EndLine => _endLine;

    // ── Phase 1: Layout ───────────────────────────────────────────────────────

    /// <summary>Word-wraps the paragraph and fits as many lines as the area allows, splitting at line boundaries on overflow.</summary>
    /// <remarks>
    /// Overflow returns <see cref="LayoutResult.Partial"/> at a line boundary. When no line fits
    /// the area it returns <see cref="LayoutResult.Outcome.Nothing"/>; the document then retries on
    /// a new page, and, if that fails too, its save throws <see cref="InvalidOperationException"/>
    /// saying the element is too tall to fit.
    /// <para><see cref="Paragraph.MinLinesBeforeBreak"/> and <see cref="Paragraph.MinLinesAfterBreak"/>
    /// are read only when <see cref="DocumentRenderer"/> places this renderer, or the pieces it
    /// returns, itself. Below the top of a page this method then returns
    /// <see cref="LayoutResult.Outcome.Nothing"/> when the counts cannot be met there. A call you make, with a context
    /// you built or made with <see cref="LayoutContext.WithArea"/>, places as many lines as the area
    /// holds and never reads them, so a renderer of yours that wraps this one cannot make the save
    /// throw by setting them.</para>
    /// <para>When the document calls this method, the exceptions it lists reach you from the
    /// save.</para>
    /// <para><b>A page reference laid out outside a save is refused.</b> The wrap reads the label
    /// of each <see cref="TextRun.PageReference(string, TextStyle)"/> from the pagination of the
    /// layout in progress, and makes the wrap again when a label it read has changed. Called from
    /// anywhere else, this method throws <see cref="InvalidOperationException"/> naming the anchor,
    /// because there is no pagination to read. Called from a renderer of yours inside a save, it
    /// reads the placeholder label, and the save refuses the reference after the layout.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A page reference is laid out outside a save. A run that yields text has a
    /// <see cref="TextStyle.FontSize"/> or <see cref="TextStyle.Color"/> that is refused; see those
    /// members. It is also raised when the paragraph has a tab stop with a leader and a run has a
    /// font size the leader cannot be drawn at; see <see cref="Paragraph.TabStops"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Text this method measures in an embedded font holds an unpaired surrogate; see
    /// <see cref="TextStyle.FontRef"/>. It is also raised, by <see cref="VellumPdf.Canvas.PdfCanvas"/>,
    /// when a non-finite edge of <see cref="Paragraph.Margins"/> would be written; see
    /// <see cref="Document"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// A run that yields text has a null style; <c>ParamName</c> is <c>Style</c>. See
    /// <see cref="TextRun"/>.
    /// </exception>
    public LayoutResult Layout(LayoutContext context)
    {
        var area = context.Area.Deflate(_para.Margins);
        if (area.Width <= 0)
            return LayoutResult.Nothing();

        Bind(context.BreakLongWordsAtPlaces, context.KeepSpacesInTheirRun);
        EnsureWrapped(area.Width);

        // The line height is a property of the wrap, so it is taken once per wrap: every later
        // Layout on this renderer, and every piece a split hands on, reads the same _lines.
        // Walking the whole wrap on each call cost O(lines) per page the paragraph crossed. The
        // flag is set only after the walk completes, so a style the walk refuses is refused again
        // on the next call, as it was when the walk ran every time.
        if (!_lineHeightTaken)
        {
            TakeLineHeight();
            _lineHeightTaken = true;
        }

        var maxLines = (int)Math.Floor((area.Height + context.FitSlack) / _lineHeight);
        if (maxLines <= 0)
            return LayoutResult.Nothing();

        var remaining = _lines.Count - _startLine;
        if (remaining <= 0)
            return LayoutResult.Nothing();

        if (remaining <= maxLines)
        {
            _endLine = _lines.Count;
            _occupied = area.WithHeight(remaining * _lineHeight);
            return LayoutResult.Full(_occupied);
        }

        // Partial: the lines that fit go here, unless the paragraph asks for more on one side of
        // the break. The break moves up until enough lines carry over, and what is left on this
        // page must still reach its own minimum. When it cannot, below the top of a page the
        // paragraph moves whole, and at the top of one nothing is gained by moving it, so it splits
        // where the page ends and the document reports that the count was dropped.
        var fit = maxLines;
        var relaxed = false;
        if (context.HonourLineCounts && (_para.MinLinesBeforeBreak > 1 || _para.MinLinesAfterBreak > 1))
        {
            var kept = Math.Min(maxLines, remaining - _para.MinLinesAfterBreak);
            if (kept >= _para.MinLinesBeforeBreak)
                fit = kept;
            else if (!context.AtPageTop)
                return LayoutResult.Nothing();
            else
                relaxed = true;
        }

        _endLine = _startLine + fit;
        _occupied = area.WithHeight(fit * _lineHeight);

        var tags = Tags ?? new SplitTags();
        var overflow = new ParagraphRenderer(_para, _endLine)
        {
            _lines = _lines,
            _atPlaces = _atPlaces,
            _ownRunSpaces = _ownRunSpaces,
            _bound = _bound,
            SplitAs233 = SplitAs233,
            _isPiece = true,
            _lineEnds = _lineEnds,
            _runAnchors = _runAnchors,
            _wrappedRuns = _wrappedRuns,
            _wrappedTabbed = _wrappedTabbed,
            _replaces = _replaces,
            _lineHeight = _lineHeight,
            _lineHeightTaken = true,
            _nullStyleRuns = _nullStyleRuns,
            _tabStopsBeyond = _tabStopsBeyond,
            StructType = StructType,
            ParentStructElem = ParentStructElem,
            ElementLanguage = ElementLanguage,
            RunOwner = RunOwner,
            AnchorOwner = AnchorOwner,
            Tags = tags,
            PieceNumber = PieceNumber + 1,
        };
        var split = new ParagraphRenderer(_para, _startLine)
        {
            _lines = _lines,
            _atPlaces = _atPlaces,
            _ownRunSpaces = _ownRunSpaces,
            _bound = _bound,
            SplitAs233 = SplitAs233,
            _isPiece = true,
            _lineEnds = _lineEnds,
            _runAnchors = _runAnchors,
            _wrappedRuns = _wrappedRuns,
            _wrappedTabbed = _wrappedTabbed,
            _replaces = _replaces,
            _endLine = _endLine,
            _lineHeight = _lineHeight,
            _lineHeightTaken = true,
            _occupied = _occupied,
            _nullStyleRuns = _nullStyleRuns,
            _tabStopsBeyond = _tabStopsBeyond,
            MinLinesRelaxed = relaxed,
            StructType = StructType,
            ParentStructElem = ParentStructElem,
            ElementLanguage = ElementLanguage,
            RunOwner = RunOwner,
            AnchorOwner = AnchorOwner,
            Tags = tags,
            PieceNumber = PieceNumber,
        };
        return LayoutResult.Partial(_occupied, split, overflow);
    }

    // Where the last successful Layout left this renderer, which Draw reads when the Layout it
    // makes for itself answers Nothing. A caller that lays the paragraph out only to measure it,
    // and must not change what a later Draw does, reads this first and puts it back (ListRenderer,
    // for the page of its own it lays each entry out on). Removed in 3.0 (#688) with that analysis.
    internal (int EndLine, LayoutBox Occupied) Placement => (_endLine, _occupied);

    internal void RestorePlacement((int EndLine, LayoutBox Occupied) placement) =>
        (_endLine, _occupied) = placement;

    // Forgets where an earlier layout put the lines, so that Draw writes no line. A layout that
    // answers Nothing leaves the placement of the last one that placed something, and a
    // container that draws the paragraph after a layout of its own answered Nothing must not
    // draw that (#691).
    internal void ClearPlacement() => (_endLine, _occupied) = (0, default);

    // Wraps once, at the width of the first Layout call, and keeps the lines for every later call
    // and for the pieces a split returns.
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_lines), nameof(_lineEnds))]
    private void EnsureWrapped(double width)
    {
        // The copy that splits as 2.3.3 did wraps at the width the paragraph was first wrapped at,
        // which a caller's own Layout call before the save may have set.
        if (SplitAs233 && !double.IsNaN(_wrapWidth)) width = _wrapWidth;

        // A list marker drawn as a shape is one line with no text to wrap.
        if (Shape is not null)
        {
            if (_lines is null || _lineEnds is null) (_lines, _lineEnds) = ([[]], [LineEnd.Hard]);
            return;
        }

        if (_lines is not null && _lineEnds is not null)
        {
            if (_reads is null || _reads.IsCurrent()) return;

            // A label this wrap read has changed, so the wrap, the line height taken from it and
            // the placement it made are all of the earlier text.
            _lineHeightTaken = false;
            ClearPlacement();
        }

        // The document checks this before any layout for its own paragraphs; a renderer of
        // yours that lays one out meets it here.
        LayoutValidation.ValidateLeaderSizes(_para);
        var stops = StopsWithin(_para, width, out _tabStopsBeyond);
        _reads = null;
        var runs = PageReferences.Effective(_para.Runs, ref _reads);
        var anchors = RunAnchorMap.Holds(runs) ? new RunAnchorMap() : null;
        _spaceStyles = _ownRunSpaces ? [] : null;
        (_lines, _lineEnds) = WordWrapWith(
            runs, width, out var nullStyleRuns, stops, _atPlaces, anchors, SplitAs233, _ownRunSpaces, _spaceStyles);
        _wrapWidth = width;
        _runAnchors = anchors?.Resolve(_lines.Count);
        _replaces = NoteReplacements(_lines);
        (_wrappedRuns, _wrappedTabbed) = (runs, stops is not null);
        _nullStyleRuns = nullStyleRuns;
        WrapCalls++;
    }

    // Everything about the split of 2.3.3 is a 2.x compatibility device, removed in 3.0 (#688).
    // #562 and #590 changed where a word ends, and so how many pages a long text takes. Where the
    // document places a paragraph that reaches the continuation limit with this version's split
    // and not with 2.3.3's, it places this copy, which ends words where 2.3.3 did.
    internal bool SplitAs233 { get; init; }

    private double _wrapWidth = double.NaN;

    // True on a piece a split returned. A piece holds some of the lines of its split, so it gets
    // no copy: the copy would lay the whole paragraph out again.
    private bool _isPiece;

    // The lines the document's placement of this renderer can take, or 0 where it gets no copy: a
    // start line counts lines of this version's split, and so do the lines of a piece.
    internal int LinesAt(double boxWidth, bool atPlaces, bool ownRunSpaces)
    {
        if (_startLine != 0 || _isPiece) return 0;
        BindForCount(atPlaces, ownRunSpaces);
        return LineCountAt(boxWidth);
    }

    internal ParagraphRenderer? SplitAs233Copy() => _startLine != 0 || _isPiece ? null : new ParagraphRenderer(_para)
    {
        SplitAs233 = true,
        _wrapWidth = _wrapWidth,
        StructType = StructType,
        ParentStructElem = ParentStructElem,
        ElementLanguage = ElementLanguage,
        RunOwner = RunOwner,
        AnchorOwner = AnchorOwner,
    };

    /// <summary>
    /// The number of lines <see cref="Layout"/> would wrap this paragraph into when it is offered a
    /// box <paramref name="boxWidth"/> wide, wrapping it now when it has not been wrapped. Zero
    /// where <see cref="Layout"/> returns Nothing for lack of width.
    /// </summary>
    internal int LineCountAt(double boxWidth)
    {
        // The subtraction Deflate makes, so the width is the one Layout would wrap at.
        var width = boxWidth - _para.Margins.Left - _para.Margins.Right;
        if (width <= 0) return 0;
        if (!_bound) Bind(false, false);
        EnsureWrapped(width);
        return _lines.Count;
    }

    // Line height = max EffectiveLeading across every fragment in every line. _lineHeight is
    // written as the walk goes, so a walk that throws leaves what it had reached.
    private void TakeLineHeight()
    {
        _lineHeight = 0;
        if (Shape is not null)
        {
            var style = _para.Runs[0].Style;
            LayoutValidation.ValidateStyle(style, RunOwner);
            _lineHeight = style.EffectiveLeading;
        }

        foreach (var line in _lines!)
            foreach (var frag in line)
            {
                // A non-finite size makes every height derived from it non-finite, every height
                // comparison false, and the paragraph reports that it placed nothing -- which the
                // document renderer reads as "too tall" (#481).
                LayoutValidation.ValidateStyle(frag.Style, RunOwner);
                _lineHeight = Math.Max(_lineHeight, frag.Style.EffectiveLeading);
                LeadingVisits++;
            }
        foreach (var space in _spaceStyles ?? [])
        {
            if (space is not null) LayoutValidation.ValidateStyle(space, RunOwner);
        }

        _spaceStyles = null;

        if (_lineHeight <= 0)
            _lineHeight = TextStyle.Default.EffectiveLeading;
    }

    // ── Phase 2: Draw ─────────────────────────────────────────────────────────

    /// <summary>
    /// Structure type used when tagging is enabled. "P" for normal paragraphs.
    /// Set to "H1"…"H6" by <see cref="HeadingRenderer"/> before calling Draw.
    /// </summary>
    internal string StructType { get; set; } = "P";

    // The structure element this piece of a split shares with the others, and the piece's place
    // among them (#285). Null for a paragraph that was not split.
    internal SplitTags? Tags { get; set; }

    internal int PieceNumber { get; set; }

    /// <summary>
    /// How each wrapped line ended, once <see cref="Layout"/> has run; null before.
    /// </summary>
    internal IReadOnlyList<LineEnd>? LineEnds => _lineEnds;

    /// <summary>
    /// When non-null, the struct elem produced by this renderer is added as a child
    /// of <see cref="ParentStructElem"/> instead of being registered at the document
    /// structure tree root. Used by table/list renderers to build nested hierarchies.
    /// </summary>
    internal PdfStructElem? ParentStructElem { get; set; }

    /// <summary>
    /// Per-element language override forwarded from <see cref="Paragraph.Language"/>
    /// (or <see cref="Heading.Language"/> via <see cref="HeadingRenderer"/>).
    /// Written as <c>/Lang</c> on the struct element when non-null.
    /// </summary>
    internal string? ElementLanguage { get; set; }

    /// <summary>
    /// What a refused run is called in the message: a paragraph's own run by default, and the heading
    /// or list item that built this renderer, so a caller is not pointed at a paragraph they did not
    /// add. Carried to both halves of a split, as the other per-element fields are.
    /// </summary>
    internal string RunOwner { get; set; } = "A paragraph run";

    /// <summary>Emits the wrapped lines as PDF text operators, applying alignment, justification, links and tagging.</summary>
    /// <remarks>See <see cref="IRenderer.Draw"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The renderer was constructed with a negative start line.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A run's style sets <see cref="TextStyle.LinkAnchor"/>, and the layout in progress for the
    /// document holds no element or run with that anchor; or, under PDF/UA-1, the drawn text of a
    /// link is blank and its <see cref="TextStyle.LinkUri"/> is empty or only white space and control
    /// characters, so the
    /// link has no description. <b>A link to an anchor is
    /// checked where it is registered</b>, so a renderer of yours that the walk over the added
    /// elements cannot see is refused here, after the layout started. A style with
    /// <see cref="TextStyle.FallbackFonts"/> is refused here for what only drawing can check: a font
    /// no chain can extend, and under a claim a character the chain cannot draw correctly; see
    /// <see cref="TextStyle.FallbackFonts"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// A linked run is drawn through a <see cref="DrawContext"/> built with a null page;
    /// <c>ParamName</c> is <c>key</c>, whether the link is to a URI or to an anchor.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A position written here is <c>NaN</c> or infinite, which
    /// <see cref="VellumPdf.Canvas.PdfCanvas"/> refuses (<c>ParamName</c> is null). A
    /// <see cref="TextStyle.FallbackFonts"/> entry that belongs to another document is refused too,
    /// with <c>ParamName</c> <c>FallbackFonts</c>.
    /// </exception>
    public void Draw(DrawContext ctx)
    {
        if (_lines is null) return;

        // Reported from the drawing pass, once per paragraph: a page-counting pass lays the same
        // renderer out again, and every piece of a split shares the wrap but only the first starts
        // at line 0.
        if (_startLine == 0 && _nullStyleRuns > 0)
        {
            ctx.Diagnostics?.Report(
                LayoutDiagnosticCode.NullTextRunStyle,
                0,
                "A paragraph run with a null style yields no text and was saved without a style.",
                _nullStyleRuns,
                perElement: true);
        }

        if (_startLine == 0 && _tabStopsBeyond > 0)
        {
            ctx.Diagnostics?.Report(
                LayoutDiagnosticCode.TabStopBeyondWidth,
                0,
                "A tab stop lies beyond the width the paragraph was laid out at, so it was treated as absent.",
                _tabStopsBeyond,
                perElement: true);
        }

        if (Shape is { } shape)
        {
            DrawShape(ctx, shape);
            return;
        }

        var area = _occupied;
        var canvas = ctx.Canvas;
        var leading = _lineHeight;
        List<(LineLeader Leader, double BaselineY)>? leaders = null;
        var isLastLine = false;

        // Under PDF/UA-1 a paragraph with a link writes each link as a Link element with marked
        // content of its own, which TaggedLinks opens and closes as the lines are drawn.
        var tags = SplitTags.For(Tags, ctx);
        var continued = tags?.Continued(ctx, ParentStructElem, PieceNumber);
        var links = TaggedLinksFor(ctx, continued);

        // The Span sequences of the runs with ActualText, inside the sequences opened above.
        var spans = _replaces ? new ActualTextSpans() : null;
        if (links is not null) links.Spans = spans;

        // The words cut over lines of this piece, each in one Span sequence, in a tagged file.
        var words = ctx.Tagged ? FindBrokenWords(ctx, links is not null) : null;
        if (links is not null) links.Words = words;

        // Tagged PDF: BDC must open BEFORE BeginText so the BDC…EMC actually encloses BT…ET.
        int mcid = -1;
        if (links is null)
        {
            if (ctx.Tagged)
                mcid = canvas.BeginMarkedContent(StructType);

            canvas.BeginText();
        }

        // Track current font/colour to suppress redundant operators.
        TextEmitter.SelectedFont? currentFont = null;
        ColorRgb? currentColor = null;

        for (var lineIdx = _startLine; lineIdx < _endLine; lineIdx++)
        {
            var fragments = _lines![lineIdx];
            if (fragments.Length == 0) continue;
            words?.StartLine(lineIdx);

            isLastLine = lineIdx == _lines.Count - 1;

            // Per-line metrics
            var lineWidth = fragments.Sum(f => f.Width);
            var maxFontSize = fragments.Max(f => f.Style.FontSize);

            // Justify only non-last lines
            // A line with a tab placed at a stop is positioned from the left edge and is not
            // stretched: its pieces already sit where the stops put them.
            var tabbed = HoldsPlacedFragment(fragments);
            var isJustified = _para.Alignment == HorizontalAlignment.Justify && !isLastLine && !tabbed;
            var slack = area.Width - lineWidth;

            // Count inter-word gaps in this line (gaps between fragments that end/start with space-adjacent text)
            // We count total word-tokens in the line to compute spacing.
            var wordGapCount = CountWordGaps(fragments, _ownRunSpaces);

            // The Tw path spreads the slack over SPACE CHARACTERS, not over word gaps. A gap is a
            // pair of adjacent tokens where either is a space, so every space is counted twice by
            // CountWordGaps, which is right for the embedded path (it adds the extra after both
            // neighbours of a space) and wrong here: Tw applies once per space, so dividing by the
            // gap count handed out half the slack and the line stopped short of the right edge
            // (#548). The divisor must match what Tw draws.
            //
            // Symbol and ZapfDingbats measure every glyph as zero (#470), so the slack on a line that
            // holds either is the whole line width, not the room the text leaves. Handing all of it
            // out per space, as above, pushed such a line twice as far past the right edge as the old
            // divisor did. There is no right answer without metrics, so these lines keep the divisor
            // they always had and are no worse than before. Real metrics would fix both.
            var zeroMeasured = isJustified && HoldsZeroMeasuredFont(fragments);
            var spaceCount = isJustified ? CountSpaces(fragments) : 0;
            var divisor = zeroMeasured ? wordGapCount : spaceCount;
            var wordSpacing = divisor > 0 ? slack / divisor : 0.0;

            // Baseline X for left, center, right — for Justify treat as Left (we use Tw or Tm).
            //
            // Center and Right are floored at zero. The precondition is a single rune wider than
            // the box, not a word: HardBreakWord flushes whenever lineW + charW > maxWidth, so
            // every line it emits stays within maxWidth except the one line consisting of a
            // single over-wide rune, and that is the only way (area.Width - lineWidth) goes
            // negative here. Measured: "W" at 160pt in a 150pt box gives x 50, the floor; "WWW" at
            // 30pt in the same box is one line at x 82.52, an ordinary fit that never reaches
            // HardBreakWord at all. No placement keeps a single over-wide rune's line fully inside
            // the box, so the floor keeps the one thing it can: the line's origin stays inside,
            // and the overflow goes right instead of the line hanging off the left edge. This is
            // the same clamp the running-band fix (#469) chose not to make on its own alignment
            // formula, and the two are not the same decision: there the fitted width is proven not
            // to exceed the box, so a floor would assert the opposite of the proof standing next
            // to it; here a single over-wide rune is proven capable of exceeding it, so nothing is
            // asserted false by keeping the origin legal.
            //
            // The floor moves no bytes for a line that already fits, but the reason is the number
            // format rather than an equality of sums. For a word of one piece, the acceptance
            // check, lineWidth + prevSpaceW + wordW, and the fragment width the merge arm records,
            // last.Width + prevSpaceW + pieceWidths[0], associate identically, both left to right,
            // so they cannot diverge from each other on their own. For a word of several pieces
            // wordW is the sum of the piece widths while each fragment keeps its own width, so the
            // two can differ in the last bit. What can also diverge is the running total
            // itself: lineWidth += prevSpaceW + wordW groups the space and word together before
            // adding them to the total, and that total becomes the left operand of the next
            // word's own check, so the check and the recorded fragment width can part company
            // only from the third word on. What that cannot do is move a byte: the offset is added
            // to area.X before PdfCanvas formats it to five decimals, so a divergence at that scale
            // is absorbed unless the origin itself lies within that divergence of a five-decimal
            // rounding boundary -- at an origin of 50.000005, a difference as small as 1e-13
            // changes "50.00001" to "50" -- and 0 is the boundary instance the corpus behind this
            // release covers, and it is not hypothetical there: at a zero-margin origin this floor
            // emits "0" where the unfloored formula emitted "-0", measured on 93 of 1,600 generated
            // single-line zero-margin paragraphs. Both parse as zero, so the change is invisible to
            // a viewer, but it is a changed byte on a line that fits, and the first version of this
            // comment claimed there were none.
            //
            // The 211-document corpus behind this release does not show it, and the reason is worth
            // knowing rather than reassuring: its zero-margin case is a line filling its box
            // exactly, which emits "0" on both sides, so the corpus covers the geometry and not the
            // divergence. Six of its documents do differ, every one a chart, image or list case
            // named in the changelog, none of them reaching this arm.
            //
            // Justify is excluded by the switch's own `_ => 0` arm above, not because an over-wide
            // line has no inter-word gap to count -- the caveat below shows an ordinary wrapped
            // line can reach this floor too.
            //
            // One caveat on that proof: _lines is cached at the width of the first Layout call,
            // while xOffset above uses area.Width from whichever call is current, so the two
            // widths are the same only because no caller lays one ParagraphRenderer instance out
            // twice at different widths. Grepping `new ParagraphRenderer` across src/ returns four
            // call sites, not three: Document.cs, HeadingRenderer and ListRenderer, plus this
            // file's own Partial arm above, whose overflow renderer carries the cached _lines
            // forward and calls Layout again on whatever area a later page offers. That call site
            // does not widen the risk in practice, because DocumentRenderer holds one PageSize and
            // one set of margins for the whole document, so the later area's width matches the
            // first. DocumentRenderer reuses one ContentArea for both of its own passes,
            // ListRenderer lays out every item at one constant width, and HeadingRenderer
            // delegates here without relaying it out. A caller that did lay this renderer out at
            // two different widths -- a future per-page geometry, or a direct caller of this
            // public renderer -- could bring an ordinary wrapped line to this arm over-wide, and
            // the floor would move it to the left edge. That is the same trade this fix makes
            // deliberately, reached by a different route.
            double xOffset = tabbed ? 0 : _para.Alignment switch
            {
                HorizontalAlignment.Center => Math.Max(0, (area.Width - lineWidth) / 2),
                HorizontalAlignment.Right => Math.Max(0, area.Width - lineWidth),
                _ => 0,  // Left and Justify start at 0
            };

            var linePdfY = ctx.ToPdfY(area.Y) - maxFontSize - (lineIdx - _startLine) * leading;
            var curX = area.X + xOffset;

            // Layout-space top of this text line for link annotation rects.
            var lineLayoutTop = area.Y + (lineIdx - _startLine) * leading;
            links?.Line(lineLayoutTop, leading);

            // Check if ANY fragment on this line uses an embedded font.
            var hasEmbedded = fragments.Any(f => f.Style.FontRef.IsEmbedded);

            // Tagged PDF asks for the space between two words to be in the text, at the end of a
            // show string too (ISO 32000-1, 14.8.2.5; ISO 32000-2, 14.8.2.6.2). The wrap keeps none at a line's
            // end, and an element's last word has none after it; a line that ends inside a word
            // needs none. It is added to the string shown and to no width.
            var wordEndAt = ctx.Tagged && _lineEnds![lineIdx] != LineEnd.Forced
                ? Array.FindLastIndex(fragments, f => f.Text.Length > 0)
                : -1;

            if (isJustified && hasEmbedded)
            {
                // Embedded fonts: Tw does not work with 2-byte CID encoding.
                // Position each word-token explicitly with Tm.
                var extents = DrawJustifiedEmbeddedLine(canvas, ctx, fragments, curX, linePdfY, area.Width, slack, wordEndAt, ref currentFont, ref currentColor, links, spans, words);
                if (links is null)
                    RegisterLineLinks(ctx, fragments, extents, lineLayoutTop, leading);
                else
                    for (var i = 0; i < fragments.Length; i++)
                        if (extents[i].Drawn)
                            links.Cover(fragments[i], extents[i].Start, extents[i].End - extents[i].Start, lineLayoutTop, leading);
            }
            else
            {
                // Standard-14 path (or non-justified): use Tw for word spacing.
                if (spaceCount > 0)
                    canvas.SetWordSpacing(wordSpacing);

                var linkStartX = curX;
                // The fragment whose first space the word before it shows.
                var spaceTaken = -1;
                for (var i = 0; i < fragments.Length; i++)
                {
                    var frag = fragments[i];
                    if (frag.StartX is { } placedX)
                        curX = area.X + placedX;
                    if (frag.Leader is { } leader)
                        (leaders ??= []).Add((leader, linePdfY));

                    // A fragment with no text exists only to carry a leader.
                    if (frag.Text.Length > 0)
                    {
                        spans?.CloseUnless(canvas, frag.Style.Replacement, DeclaredLanguage(ctx, frag.Style));
                        links?.Enter(frag, frag.Width, curX);
                        var text = frag.Text;
                        var textX = curX;
                        if (i == spaceTaken)
                        {
                            text = text[1..];
                            textX += frag.Style.MeasureString(" ") + wordSpacing;
                        }

                        var next = SharesWordSpaces(ctx)
                            ? Array.FindIndex(fragments, i + 1, f => f.Text.Length > 0)
                            : -1;
                        var takes = ShowsNextSpace(ctx, text, frag.Style, fragments, next);
                        // A fragment that was one space has nothing left to show.
                        if (text.Length > 0)
                        {
                            var shown = takes || i == wordEndAt ? WithWordSpace(text, frag.Style) : text;
                            TextEmitter.SelectFont(ctx, canvas, frag.Style, shown, ref currentFont);
                            SwitchColor(canvas, frag.Style, ref currentColor);

                            canvas.SetTextMatrix(1, 0, 0, 1, textX, linePdfY);
                            if (spans is not null) EnterSpan(ctx, canvas, spans, links, frag.Style);
                            words?.Open(canvas);
                            TextEmitter.Show(ctx, canvas, frag.Style, shown, ref currentFont, shown.Length > text.Length,
                                new TextEmitter.LineOrigin(textX, linePdfY));
                        }

                        if (takes) spaceTaken = next;
                    }

                    // Tw widens every space the fragment holds, so the fragment is drawn that much
                    // wider than the width it was measured at. The next fragment starts after the
                    // drawn width, not the measured one, or it overprints the end of this one
                    // (#555); the link rectangle covers the same drawn width. wordSpacing is zero
                    // on a line that is not justified, so ordinary lines advance as before.
                    var drawnWidth = frag.Width + (CountSpaces(frag.Text) * wordSpacing);

                    // Register link annotation for this fragment if it has a URI or an anchor. A
                    // tagged link covers it here and writes its annotation after the last line.
                    if (links is not null)
                    {
                        links.Cover(frag, curX, drawnWidth, lineLayoutTop, leading);
                    }
                    else if (frag.Text.Length > 0)
                    {
                        if (frag.Style.LinkUri is not null)
                            ctx.AddUntaggedUriLinkAnnotation(new LayoutBox(curX, lineLayoutTop, drawnWidth, leading), frag.Style.LinkUri);
                        else if (frag.Style.LinkAnchor is not null)
                            ctx.AddAnchorLinkAnnotation(new LayoutBox(curX, lineLayoutTop, drawnWidth, leading), frag.Style.LinkAnchor);
                    }

                    curX += drawnWidth;
                }

                if (spaceCount > 0)
                    canvas.SetWordSpacing(0);
            }

            words?.EndLine(canvas);
        }

        spans?.Close(canvas);

        if (links is not null)
        {
            links.Finish();
            if (continued is null) Register(ctx, links.Element);
            tags?.Drew(ctx, ParentStructElem, links.Element, PieceNumber);
        }
        else
        {
            canvas.EndText();

            // Tagged PDF: close the BDC sequence after ET and register the /StructElem.
            if (ctx.Tagged && mcid >= 0)
            {
                canvas.EndMarkedContent();
                if (tags is null)
                {
                    Register(ctx, new PdfStructElem(StructType) { Mcid = mcid });
                }
                else
                {
                    var element = continued ?? new PdfStructElem(StructType);
                    if (continued is null) Register(ctx, element);
                    element.AddMarkedContent(ctx.Page!, mcid);
                    tags.Drew(ctx, ParentStructElem, element, PieceNumber);
                }
            }
        }

        // Leaders follow the paragraph's own marked content, so they stay out of its structure
        // element.
        if (leaders is not null)
            DrawLeaders(canvas, ctx.Tagged, area.X, leaders);
    }

    private void Register(DrawContext ctx, PdfStructElem elem)
    {
        if (ElementLanguage is not null)
            elem.Language = ElementLanguage;
        if (ParentStructElem is not null)
        {
            // Nested mode: add as child of the provided parent (table/list use case).
            ctx.StampStructElemPage(elem);
            ParentStructElem.AddChild(elem);
        }
        else
        {
            // Top-level mode: register at the document structure tree root.
            ctx.RegisterStructElem(elem);
        }
    }

    // ── Link annotation registration ──────────────────────────────────────────

    /// <summary>
    /// For each fragment of an embedded-font justified line that carries a
    /// <see cref="TextStyle.LinkUri"/>, registers a link annotation over the span
    /// <see cref="DrawJustifiedEmbeddedLine"/> measured while drawing it: from the x of the
    /// fragment's first glyph to the x at which the next fragment's first glyph is drawn, or, for
    /// the last fragment of the line, to where its last glyph ends. That is the rectangle the
    /// <c>Tw</c> path gives a standard-14 fragment, so a space that closes the fragment is covered
    /// together with the stretch added after it. A fragment that drew no glyph run on the line gets
    /// no rectangle, because there is no drawn text to cover. A fragment that opens the line draws
    /// its spaces and gets a rectangle. A fragment of only spaces that does not open the line gets
    /// none, because the wrap gave those spaces the style of the fragment before it. With
    /// <see cref="LayoutContext.KeepSpacesInTheirRun"/> such a fragment can have a link of its
    /// own, and then it gets a rectangle.
    /// </summary>
    private static void RegisterLineLinks(
        DrawContext ctx,
        LineFragment[] fragments,
        FragmentSpan[] spans,
        double lineTop,
        double lineHeight)
    {
        for (var i = 0; i < fragments.Length; i++)
        {
            if (!spans[i].Drawn || (fragments[i].Style.LinkUri is null && fragments[i].Style.LinkAnchor is null))
                continue;

            var box = new LayoutBox(spans[i].Start, lineTop, spans[i].End - spans[i].Start, lineHeight);
            if (fragments[i].Style.LinkUri is { } uri)
                ctx.AddUntaggedUriLinkAnnotation(box, uri);
            else
                ctx.AddAnchorLinkAnnotation(box, fragments[i].Style.LinkAnchor!);
        }
    }

    /// <summary>
    /// The horizontal extent one fragment occupies on a justified embedded-font line, as drawn.
    /// <paramref name="Drawn"/> is set when a glyph run of the fragment was shown; a fragment with
    /// no word token never sets it, and its extent stays zero.
    /// </summary>
    private readonly record struct FragmentSpan(double Start, double End, bool Drawn = false);

    // ── Justified embedded draw ───────────────────────────────────────────────

    private FragmentSpan[] DrawJustifiedEmbeddedLine(
        PdfCanvas canvas,
        DrawContext ctx,
        LineFragment[] fragments,
        double startX,
        double linePdfY,
        double lineAreaWidth,
        double slack,
        int wordEndAt,
        ref TextEmitter.SelectedFont? currentFont,
        ref ColorRgb? currentColor,
        TaggedLinks? links,
        ActualTextSpans? actualText,
        BrokenWords? words)
    {
        // Tokenise fragments into word-tokens; inter-token gaps get extra spacing.
        // A "word gap" is any transition between tokens where the left token ends without
        // trailing space and the right starts without leading space — we add slack/gaps there.
        var owners = new List<int>();
        var tokens = SplitToWordTokens(fragments, owners, drawEverySpace: true);

        // Every pair of neighbours that holds a space takes one share of the slack per space in it,
        // so a space with a neighbour on each side stretches by two shares, as Tw stretches it by
        // one. A space that closes the line has no neighbour on its right and takes one share, where
        // Tw gives it a whole one; that was so before. A space that opens the line has no
        // neighbour on its left to carry its first share, so it takes that share after itself.
        var shares = 0;
        for (var t = 0; t < tokens.Count - 1; t++)
            shares += GapShares(tokens[t], tokens[t + 1]);
        var leadingSpace = tokens.Count > 1 && tokens[0].Text == " ";
        if (leadingSpace)
            shares++;
        var extraPerGap = shares > 0 ? slack / shares : 0.0;
        var curX = startX;

        // Where each fragment is drawn: its first token's x, and the x at which the next
        // fragment with a token starts (or, for the last one, where its own last token ends).
        var spans = new FragmentSpan[fragments.Length];
        var open = -1;

        // A space token that the word before it has already written.
        var written = false;

        // Where the stretch before the current token starts.
        var gapStart = startX;

        for (var t = 0; t < tokens.Count; t++)
        {
            var (text, style, width) = tokens[t];
            var owner = owners[t];
            if (owner != open)
            {
                actualText?.CloseUnless(canvas, style.Replacement, DeclaredLanguage(ctx, style));
                links?.Enter(fragments[owner], fragments[owner].Width, curX);
                // With the setting on a fragment can open with its space. The stretch on both
                // sides of a space goes with the space, as Tw gives it in a Standard 14 font.
                var from = _ownRunSpaces && text == " " ? gapStart : curX;
                if (open >= 0)
                    spans[open] = spans[open] with { End = from };
                spans[owner] = new FragmentSpan(from, curX, true);
                open = owner;
            }

            if (written)
            {
                written = false;
            }
            else
            {
                // In a tagged document a word and its space are one string: the space that
                // follows in the same fragment, or the one that ends the line.
                var shown = text;
                if (ctx.Tagged && text != " ")
                {
                    var followed = t + 1 < tokens.Count && tokens[t + 1].Text == " " && owners[t + 1] == owner;
                    followed |= t + 1 < tokens.Count && tokens[t + 1].Text == " " && owners[t + 1] != owner
                        && ShowsNextSpace(ctx, text, style, fragments, owners[t + 1]);
                    if (followed || (t == tokens.Count - 1 && owner == wordEndAt))
                        shown = WithWordSpace(text, style);
                    written = followed && shown.Length > text.Length;
                }

                TextEmitter.SelectFont(ctx, canvas, style, shown, ref currentFont);
                SwitchColor(canvas, style, ref currentColor);
                canvas.SetTextMatrix(1, 0, 0, 1, curX, linePdfY);
                if (actualText is not null) EnterSpan(ctx, canvas, actualText, links, style);
                words?.Open(canvas);
                TextEmitter.Show(ctx, canvas, style, shown, ref currentFont, shown.Length > text.Length);
            }

            curX += width;

            // A fragment ends where its last glyph ends, until a later fragment starts.
            spans[owner] = spans[owner] with { End = curX };

            gapStart = curX;

            // Add extra spacing after this token if there's a gap before the next
            if (t < tokens.Count - 1)
                curX += extraPerGap * (GapShares(tokens[t], tokens[t + 1]) + (t == 0 && leadingSpace ? 1 : 0));
        }

        return spans;
    }

    // Under PDF/A-2a, ISO 19005-2, 6.7.3.2 asks for a word's space in the word's string. With
    // KeepSpacesInTheirRun the space can open the next fragment, so it is shown here, as a table
    // cell does it. Widths, link areas and the place of the next text do not change.
    private bool ShowsNextSpace(DrawContext ctx, string text, TextStyle style, LineFragment[] fragments, int next) =>
        SharesWordSpaces(ctx) && next >= 0 && fragments[next].Style.Replacement is null
        && TableRenderer.TakesNextSpace(ctx, text, style, fragments[next].Text);

    // Whether the last string of a replaced run takes the space after it, so that its value ends
    // in one too.
    private bool ReplacementTakesSpace(DrawContext ctx, RunReplacement replacement)
    {
        if (!SharesWordSpaces(ctx)) return false;
        var line = _lines![replacement.LastLine];
        var last = Array.FindLastIndex(
            line, f => ReferenceEquals(f.Style.Replacement, replacement) && f.Text.Length > 0);
        return last >= 0 && ShowsNextSpace(
            ctx, line[last].Text, line[last].Style, line, Array.FindIndex(line, last + 1, f => f.Text.Length > 0));
    }

    // Only PDF/A-2a needs this.
    private bool SharesWordSpaces(DrawContext ctx) => _ownRunSpaces && ctx.Conformance == PdfConformance.PdfA2a;

    private string? DeclaredLanguage(DrawContext ctx, TextStyle style) =>
        LabelLanguages.Declared(style.LabelLanguage, ElementLanguage, ctx);

    // Opens the sequence of the language the style declares, and in it that of the run the style
    // draws, or closes what is open. The first piece that shows the run's first line writes the
    // replacement; every other writes an empty one, so that the value is not read twice.
    private void EnterSpan(
        DrawContext ctx, PdfCanvas canvas, ActualTextSpans spans, TaggedLinks? links, TextStyle style)
    {
        spans.Declare(canvas, links?.CarriesLanguage == true ? null : DeclaredLanguage(ctx, style));
        if (style.Replacement is not { } replacement)
        {
            spans.CloseReplacement(canvas);
            return;
        }

        // The space that follows the run is shown with it, so the replacement ends with one too:
        // without it the replaced word runs into the next.
        // The value needs no glyph, so it ends the word also where no font can show the space.
        var space = replacement.LastShown.EndsWith(' ')
            || ReplacementTakesSpace(ctx, replacement)
            || (ctx.Tagged && replacement.ClosesLine && _lineEnds![replacement.LastLine] != LineEnd.Forced);
        spans.Enter(canvas, replacement, replacement.FirstLine >= _startLine, space);
    }

    private BrokenWords? FindBrokenWords(DrawContext ctx, bool taggedLinks)
    {
        var lines = _lines!;
        var ends = _lineEnds!;
        return BrokenWords.Find(
            _startLine, _endLine,
            line => ends[line] == LineEnd.Forced,
            line => Array.ConvertAll(
                lines[line], f => new LinePiece(
                    f.Text, f.Style, taggedLinks && !(f.Width > 0), DeclaredLanguage(ctx, f.Style))));
    }

    // Records on each replacement the lines that show its run; false when no line holds one, nor a
    // label with a language of its own.
    private static bool NoteReplacements(List<LineFragment[]> lines)
    {
        var any = false;
        for (var line = 0; line < lines.Count; line++)
        {
            var fragments = lines[line];
            for (var i = 0; i < fragments.Length; i++)
            {
                // A label with a title can need a language sequence, which the same writer opens.
                any |= fragments[i].Style.LabelLanguage is not null;
                if (fragments[i].Text.Length == 0 || fragments[i].Style.Replacement is not { } replacement)
                    continue;

                var last = i + 1;
                while (last < fragments.Length && fragments[last].Text.Length == 0) last++;
                replacement.Note(line, fragments[i].Text, last == fragments.Length);
                any = true;
            }
        }

        return any;
    }

    // The string shown for the text that ends a word. None is added to a string that ends in a
    // space, nor where no font of the style has a space glyph: glyph 0 would be drawn instead
    // (ISO 19005-2, 6.2.11.8).
    internal static string WithWordSpace(string text, TextStyle style)
    {
        if (text.EndsWith(' ') || FontPieces.IsUncovered(style, ' ')) return text;
        WordSpacesAdded++;
        return text + " ";
    }

    // The spaces this thread has added, for the test that holds an untagged file to adding none.
    [ThreadStatic]
    internal static int WordSpacesAdded;

    // ── Font / colour switching helpers ──────────────────────────────────────

    private static void SwitchColor(PdfCanvas canvas, TextStyle style, ref ColorRgb? current)
    {
        if (current.HasValue && current.Value == style.Color)
            return;
        canvas.SetFillColorRgb(style.Color.R, style.Color.G, style.Color.B);
        current = style.Color;
    }

    // ── Word-gap / word-token helpers (shared by measure and draw) ───────────

    /// <summary>
    /// Tokenises <paramref name="fragments"/> into word-tokens (non-space text) and
    /// space-tokens (" "), using the same split logic for both the gap-count path and
    /// the draw path so the two always agree on the number of inter-word gaps.
    /// </summary>
    private static List<(string Text, TextStyle Style, double Width)> SplitToWordTokens(
        LineFragment[] fragments,
        List<int>? owners = null,
        bool drawEverySpace = false)
    {
        var tokens = new List<(string, TextStyle, double)>();
        for (var f = 0; f < fragments.Length; f++)
        {
            var frag = fragments[f];
            var parts = frag.Text.Split(' ');
            for (var i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Length > 0)
                {
                    var w = frag.Style.MeasureString(part);
                    tokens.Add((part, frag.Style, w));
                    owners?.Add(f);
                }
                else if (!drawEverySpace)
                {
                    // Empty between two spaces: no visible token, and the space after it is
                    // not counted. The gap count behind the Tw divisor for a zero-measured font
                    // keeps this reading.
                    continue;
                }

                // If there is a space after this part (not the last split segment),
                // insert a space token so the gap is explicit and countable. With
                // drawEverySpace an empty part still yields its space, so a leading space and
                // each space of a run of spaces is a token, drawn and advanced like any other.
                if (i < parts.Length - 1)
                {
                    var sw = frag.Style.MeasureString(" ");
                    tokens.Add((" ", frag.Style, sw));
                    owners?.Add(f);
                }
            }
        }
        return tokens;
    }

    /// <summary>
    /// Whether a fragment of the line is set in Symbol or ZapfDingbats, which have no width metrics
    /// and measure as zero.
    /// </summary>
    private static bool HoldsZeroMeasuredFont(LineFragment[] fragments)
    {
        foreach (var frag in fragments)
        {
            var font = frag.Style.FontRef;
            if (!font.IsEmbedded && font.Standard14 is Standard14.Symbol or Standard14.ZapfDingbats)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Counts the space characters (U+0020) a line draws, which is what <c>Tw</c> acts on. Other
    /// white space is not counted: <c>Tw</c> applies to the single-byte code 32 alone.
    /// </summary>
    private static int CountSpaces(LineFragment[] fragments)
    {
        var count = 0;
        foreach (var frag in fragments) count += CountSpaces(frag.Text);
        return count;
    }

    private static int CountSpaces(string text)
    {
        var count = 0;
        foreach (var c in text)
            if (c == ' ') count++;
        return count;
    }

    /// <summary>
    /// The shares of a justified line's slack that fall between two neighbouring tokens: one per
    /// space token among the two. A space between two words holds two such shares, one on each side.
    /// </summary>
    private static int GapShares(
        (string Text, TextStyle Style, double Width) left,
        (string Text, TextStyle Style, double Width) right) =>
        (left.Text == " " ? 1 : 0) + (right.Text == " " ? 1 : 0);

    private static bool IsWordGap(
        (string Text, TextStyle Style, double Width) left,
        (string Text, TextStyle Style, double Width) right) =>
        left.Text == " " || right.Text == " ";

    /// <summary>
    /// Counts the number of inter-word gaps on a line by tokenising via
    /// <see cref="SplitToWordTokens"/> — the same model used by the draw path —
    /// so the count is always consistent with the gaps actually distributed.
    /// </summary>
    private static int CountWordGaps(LineFragment[] fragments, bool ownRunSpaces)
    {
        // With the setting on a fragment can start with its space, which is counted like any other.
        var tokens = SplitToWordTokens(fragments, drawEverySpace: ownRunSpaces);
        var count = 0;
        for (var t = 0; t < tokens.Count - 1; t++)
        {
            if (IsWordGap(tokens[t], tokens[t + 1]))
                count++;
        }
        return count;
    }

    // ── Word-wrap ─────────────────────────────────────────────────────────────

    // 2.3.3 read every white-space character but U+00A0 as a space between words.
    private static bool SeparatesWords(char c, bool as233) =>
        as233 ? c != '\u00A0' && char.IsWhiteSpace(c) : LayoutText.IsWordSeparator(c);

    /// <summary>
    /// Replaces whitespace characters that are word-split points with a plain ASCII space
    /// so that word splitting via <c>Split(' ')</c> handles them uniformly.
    /// <para>
    /// Characters that are <em>not</em> normalised (pass through unchanged):
    /// <list type="bullet">
    ///   <item><c>\n</c> — consumed as the hard-break sentinel by the caller.</item>
    ///   <item>The no-break spaces, which must keep words together: U+00A0 NO-BREAK SPACE,
    ///   U+202F NARROW NO-BREAK SPACE and U+2007 FIGURE SPACE. These are the white-space
    ///   characters in UAX #14 line-breaking class GL; see <see cref="NoBreakSpaces"/>. With
    ///   <paramref name="as233"/> only U+00A0 passes through: 2.3.3 ended a word at the other two.</item>
    ///   <item>Any non-whitespace character.</item>
    /// </list>
    /// All other characters for which <see cref="char.IsWhiteSpace(char)"/> returns
    /// <see langword="true"/> (tab, thin space, en/em space, …) are mapped to <c>' '</c>.
    /// </para>
    /// </summary>
    private static string NormaliseWhitespace(string s, bool as233)
    {
        // Fast path: if there is nothing but regular printable chars and plain spaces, return as-is.
        var needsNorm = false;
        foreach (var c in s)
        {
            if (c != '\n' && SeparatesWords(c, as233))
            {
                needsNorm = true;
                break;
            }
        }
        if (!needsNorm) return s;

        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s)
        {
            // \n is the hard-break sentinel; a no-break space is a non-breaking word character.
            if (c != '\n' && SeparatesWords(c, as233))
                sb.Append(' ');
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    private enum TokenKind : byte
    {
        /// <summary>The first piece of a word.</summary>
        WordStart,

        /// <summary>
        /// A further piece of the word before it, from a run whose text continued it.
        /// </summary>
        WordContinue,

        /// <summary>A line break; it carries no text.</summary>
        HardBreak,

        /// <summary>
        /// A tab character that a tab stop places the next text at; it carries no text and the
        /// style of the run that held it. Produced only when the paragraph has tab stops.
        /// </summary>
        Tab,
    }

    // The tokens WordWrap places, before anything is measured: the word pieces, line breaks and
    // tabs of the runs, each with the style it is drawn in. A break has no style, and a run of
    // white space alone yields no word token, so the style of a word token is one that draws text.
    // A tab token, made only when there are tab stops, carries its run's style and draws no text.
    //
    // When marks is given, it receives, for each run that holds an anchor, the token and the offset
    // in it of the run's first word character. A run that yields no word has none of its own, so
    // its mark waits for the next word character of any run; a mark nothing follows is the end.
    private static List<(string Text, TextStyle? Style, TokenKind Kind)> Tokenise(
        IReadOnlyList<TextRun> runs, bool tabbed, out int nullStyleRuns, bool as233, List<RunMark>? marks = null,
        List<TextStyle?>? spaces = null)
    {
        // With spaces given, it receives for each token the style of the space written before it: the
        // run that holds the first separator since the word before. Null where there is none, or
        // where that run has no style.
        var tokens = new List<(string Text, TextStyle? Style, TokenKind Kind)>();
        TextStyle? space = null;
        var separated = false;

        // The run's own style where the word before is in it, so that the space stays with that
        // word; else the style without the run's replacement, which covers its words alone.
        TextStyle? SpaceStyle(TextStyle? drawn, TextStyle? written) =>
            tokens.Count > 0 && ReferenceEquals(tokens[^1].Style, drawn) ? drawn : written;

        void Separate(TextStyle? drawn, TextStyle? written)
        {
            if (spaces is null || separated || tokens.Count == 0) return;
            (space, separated) = (SpaceStyle(drawn, written), true);
        }

        nullStyleRuns = 0;
        List<TextRun>? pending = null;
        // Flatten all runs into a sequence of word pieces and line breaks. Pieces of one word that
        // share a style instance are joined here, before anything is measured, so that two runs
        // sharing an instance measure and draw as the single run holding their text would. A piece
        // from another instance stays a piece of its own even when its values are equal.
        var openWord = false;
        foreach (var run in runs)
        {
            // 2.3.3 split the words of each run on its own, so a run never continued a word.
            if (as233) openWord = false;
            if (marks is not null && run.Anchor is not null) (pending ??= []).Add(run);

            // A run with a replacement is drawn in a style of its own, so that nothing joins it and
            // each of its fragments says which replacement it belongs to.
            var style = run.ActualText is { } replacement && run.Style is not null
                ? run.Style.WithReplacement(replacement)
                : run.Style;

            // Normalise line endings: \r\n => \n, lone \r => \n.
            var normalised = run.Text.Replace("\r\n", "\n").Replace('\r', '\n');

            // Split on \n first to honour hard line breaks.
            var hardLines = normalised.Split('\n');
            for (var hl = 0; hl < hardLines.Length; hl++)
            {
                // A line break ends the word before it. An empty hard line (two consecutive \n)
                // still forces a break.
                if (hl > 0)
                {
                    openWord = false;
                    tokens.Add((string.Empty, null, TokenKind.HardBreak));
                    spaces?.Add(null);
                    (space, separated) = (null, false);
                }

                // With tab stops, a tab ends the word and the text before it, and is a token of
                // its own; the text between two tabs is read as below. A run with no style cannot
                // hold a placed tab, so its tabs stay the separators they are without stops.
                var tabParts = tabbed && run.Style is not null ? hardLines[hl].Split('\t') : null;
                for (var tp = 0; tp < (tabParts?.Length ?? 1); tp++)
                {
                    if (tp > 0)
                    {
                        openWord = false;
                        // The space the draw writes before a tab is the one in the text, or the tab's.
                        spaces?.Add(separated ? space : SpaceStyle(style, run.Style));
                        tokens.Add((string.Empty, style, TokenKind.Tab));
                        (space, separated) = (null, false);
                    }

                    // Normalise all Unicode whitespace (except \n and the three no-break spaces)
                    // to plain spaces, then split on space so tabs, en/em spaces, etc. all act as
                    // word separators. A space ends the word before it; a run that starts or ends
                    // without one continues or leaves the word open for the next run.
                    var segments = NormaliseWhitespace(tabParts is null ? hardLines[hl] : tabParts[tp], as233).Split(' ');
                    for (var si = 0; si < segments.Length; si++)
                    {
                        if (si > 0)
                        {
                            openWord = false;
                            // No space follows a tab: the tab is the separator.
                            if (tokens.Count > 0 && tokens[^1].Kind is TokenKind.WordStart or TokenKind.WordContinue)
                                Separate(style, run.Style);
                        }

                        var segment = segments[si];
                        if (segment.Length == 0)
                            continue;

                        // Only a run that yields a word is refused; empty text, or text of word
                        // separators alone, saves with a null style.
                        if (run.Style is null)
                            throw new ArgumentNullException("Style", "A paragraph run with text has a null style.");

                        var joins = openWord && ReferenceEquals(tokens[^1].Style, style);
                        if (pending is { Count: > 0 })
                        {
                            foreach (var anchored in pending)
                                marks!.Add(joins
                                    ? new RunMark(anchored, tokens.Count - 1, tokens[^1].Text.Length)
                                    : new RunMark(anchored, tokens.Count, 0));
                            pending.Clear();
                        }

                        if (joins)
                            tokens[^1] = (tokens[^1].Text + segment, style, tokens[^1].Kind);
                        else
                        {
                            spaces?.Add(space);
                            tokens.Add((segment, style, openWord ? TokenKind.WordContinue : TokenKind.WordStart));
                            (space, separated) = (null, false);
                        }
                        openWord = true;
                    }
                }
            }

            // A null style that yielded a word threw above, so what is left here yielded none.
            if (run.Style is null) nullStyleRuns++;
        }

        if (pending is { Count: > 0 })
            foreach (var anchored in pending)
                marks!.Add(new RunMark(anchored, -1, 0));

        return tokens;
    }

    /// <summary>
    /// Whether the wrap of <paramref name="runs"/> draws a word in a style for which
    /// <paramref name="refused"/> is true. It reads the tokens the wrap places and measures
    /// nothing, so it records no glyph. A style that is only in a run of line breaks, white space
    /// the wrap collapses or no text is not drawn, and does not count. A page reference holds no
    /// text, so it yields no token here, and is read as a word in its own style instead.
    /// </summary>
    /// <remarks>
    /// The draw replaces a reference by its label, and the label is what the pagination makes it:
    /// a measuring pass reads another string from the one the last pass does, and the table that
    /// holds them exists only inside a layout. Reading the label would make the answer depend on
    /// the pass and on that table. A reference is one word of text whatever the label is, which is
    /// also how <c>ListRenderer.CanDrawEntry</c> reads it, so the two predicates agree on what a
    /// reference draws. The style the label is drawn in is the reference's own with a link added,
    /// and the link does not change which font the style names.
    /// <para>With <see cref="LayoutContext.KeepSpacesInTheirRun"/> a space between words is drawn
    /// in its own run's style, and that style is not asked here. So an entry whose only such font
    /// is that of a run of spaces alone is answered false, and the count of 207 holds such an
    /// entry. That is the side to err on: the other way an entry is lost without a report.</para>
    /// </remarks>
    internal static bool DrawsWordInStyle(IReadOnlyList<TextRun> runs, Func<TextStyle, bool> refused)
    {
        foreach (var run in runs)
        {
            if (run.IsReference && run.Style is { } style && refused(style)) return true;
        }

        foreach (var token in Tokenise(runs, tabbed: false, out _, as233: false))
        {
            if (token.Kind is TokenKind.WordStart or TokenKind.WordContinue && refused(token.Style!)) return true;
        }

        return false;
    }

    /// <summary>
    /// Greedy word-wrap across all runs. A word is a maximal sequence of characters other than
    /// U+0020 and line feed, counted across the runs, so it can change style part-way; each style
    /// change inside it is a fragment boundary, and nothing is drawn between the pieces.
    /// <para>
    /// Hard line breaks: <c>\n</c>, <c>\r\n</c>, and lone <c>\r</c> all produce explicit line
    /// breaks. The normalisation is per run, so a <c>\r</c> ending one run and a <c>\n</c> starting
    /// the next are two breaks. Input is normalised so that <c>\r\n</c> and lone <c>\r</c> are
    /// replaced with <c>\n</c> before splitting, preventing stray <c>\r</c> glyphs in Standard-14
    /// output.
    /// </para>
    /// <para>
    /// Word splitting uses <see cref="NormaliseWhitespace"/> to convert Unicode whitespace
    /// (tab, thin space, en/em space, etc.) to plain spaces, then splits on space. The no-break
    /// spaces (U+00A0, U+202F and U+2007) are intentionally <em>not</em> split points because they
    /// are semantically a non-breaking join between words: <c>Pourquoi ?</c> written with U+202F
    /// before the question mark cannot wrap between the two.
    /// </para>
    /// </summary>
    /// <returns>
    /// The lines, and for each line how it ended. A line that holds a word's last piece after a
    /// forced cut ends where the word ends, so what follows decides its kind.
    /// </returns>
    internal static (List<LineFragment[]> Lines, List<LineEnd> Ends) WordWrap(
        IReadOnlyList<TextRun> runs, double maxWidth, out int nullStyleRuns,
        IReadOnlyList<TabStop>? stops = null) =>
        WordWrapWith(runs, maxWidth, out nullStyleRuns, stops, atPlaces: false);

    // The wrap, cutting a word wider than the line after a place when atPlaces is set.
    internal static (List<LineFragment[]> Lines, List<LineEnd> Ends) WordWrapWith(
        IReadOnlyList<TextRun> runs, double maxWidth, out int nullStyleRuns,
        IReadOnlyList<TabStop>? stops, bool atPlaces, RunAnchorMap? anchors = null, bool as233 = false,
        bool ownRunSpaces = false, List<TextStyle?>? spaceStyles = null)
    {
        var tabbed = stops is not null;
        var lines = new List<LineFragment[]>();
        var ends = new List<LineEnd>();

        var spaces = ownRunSpaces ? spaceStyles ?? [] : null;
        var tokens = Tokenise(runs, tabbed, out nullStyleRuns, as233, anchors?.Marks, spaces);
        anchors?.Begin(tokens.Count);

        if (tokens.Count == 0)
        {
            lines.Add([]);
            ends.Add(LineEnd.Last);
            return (lines, ends);
        }

        if (tabbed)
            return WrapWithTabs(tokens, spaces, maxWidth, stops!, lines, ends, atPlaces, anchors);

        // Greedy wrap
        var lineFrags = new List<(string Word, TextStyle Style, double Width)>();
        var lineWidth = 0.0;
        var pieceWidths = new List<double>();

        // The line that holds the last piece of a word cut by HardBreakWord: it ends where the
        // word ends, which is only known once the next token is.
        var unresolved = -1;

        void CommitLine(LineEnd end)
        {
            lines.Add(BuildFragments(lineFrags));
            ends.Add(end);
            lineFrags.Clear();
        }

        void ResolveCutWord(LineEnd end)
        {
            if (unresolved >= 0)
                ends[unresolved] = end;
            unresolved = -1;
        }

        for (var ti = 0; ti < tokens.Count;)
        {
            // Hard break: commit current line and start a new one.
            if (tokens[ti].Kind == TokenKind.HardBreak)
            {
                ResolveCutWord(LineEnd.Hard);
                CommitLine(LineEnd.Hard);
                lineWidth = 0.0;
                ti++;
                continue;
            }

            var tj = ti + 1;
            while (tj < tokens.Count && tokens[tj].Kind == TokenKind.WordContinue)
                tj++;

            // A word's width is its pieces' widths, each measured in its own style. A one-piece
            // word is measured by the one call the unsplit word always made.
            pieceWidths.Clear();
            var wordW = 0.0;
            for (var k = ti; k < tj; k++)
            {
                var (pieceText, pieceStyle, _) = tokens[k];

                // The width is not used. Measuring in an embedded font records the glyphs
                // measured, so this keeps the space in the font's subset (its /W and ToUnicode
                // entries) as the wrap has always done, and a document with no glued boundary
                // keeps its bytes.
                _ = pieceStyle!.MeasureString(" ");
                var w = pieceStyle.MeasureString(pieceText);
                pieceWidths.Add(w);
                wordW = k == ti ? w : wordW + w;
            }

            // A word follows a word that ended, so a space the wrap drops ended the line before it.
            ResolveCutWord(LineEnd.Soft);

            if (lineFrags.Count == 0)
            {
                if (wordW > maxWidth)
                {
                    // Hard-break oversized word
                    unresolved = HardBreakWord(tokens, ti, tj, maxWidth, lines, ends, atPlaces, anchors);
                    lineWidth = 0.0;
                }
                else
                {
                    anchors?.Place(ti, tj, lines.Count);
                    for (var k = ti; k < tj; k++)
                        lineFrags.Add((tokens[k].Text, tokens[k].Style!, pieceWidths[k - ti]));
                    lineWidth = wordW;
                }
            }
            else
            {
                // Check if adding a space + this word still fits. The space is in the style of the
                // PRECEDING word's last piece, or of the run it is written in (spaces).
                var spaceStyle = spaces?[ti] ?? lineFrags[^1].Style;
                var prevSpaceW = spaceStyle.MeasureString(" ");

                if (lineWidth + prevSpaceW + wordW <= maxWidth)
                {
                    // Fits — append to current line
                    anchors?.Place(ti, tj, lines.Count);
                    var firstStyle = tokens[ti].Style!;
                    var before = lineFrags[^1].Style;
                    if (spaceStyle == before && before == firstStyle)
                    {
                        // One style: the space and the piece join the fragment before them.
                        var last = lineFrags[^1];
                        lineFrags[^1] = (last.Word + " " + tokens[ti].Text, firstStyle, last.Width + prevSpaceW + pieceWidths[0]);
                    }
                    else if (spaceStyle == before)
                    {
                        // Different style: append a space to the preceding fragment and start a new one
                        var last = lineFrags[^1];
                        lineFrags[^1] = (last.Word + " ", last.Style, last.Width + prevSpaceW);
                        lineFrags.Add((tokens[ti].Text, firstStyle, pieceWidths[0]));
                    }
                    else if (spaceStyle == firstStyle)
                    {
                        lineFrags.Add((" " + tokens[ti].Text, firstStyle, prevSpaceW + pieceWidths[0]));
                    }
                    else
                    {
                        lineFrags.Add((" ", SpaceAlone(spaceStyle, before, firstStyle), prevSpaceW));
                        lineFrags.Add((tokens[ti].Text, firstStyle, pieceWidths[0]));
                    }

                    for (var k = ti + 1; k < tj; k++)
                        lineFrags.Add((tokens[k].Text, tokens[k].Style!, pieceWidths[k - ti]));
                    lineWidth += prevSpaceW + wordW;
                }
                else
                {
                    // Doesn't fit — commit current line and start new one
                    CommitLine(LineEnd.Soft);

                    if (wordW > maxWidth)
                    {
                        unresolved = HardBreakWord(tokens, ti, tj, maxWidth, lines, ends, atPlaces, anchors);
                        lineWidth = 0.0;
                    }
                    else
                    {
                        anchors?.Place(ti, tj, lines.Count);
                        for (var k = ti; k < tj; k++)
                            lineFrags.Add((tokens[k].Text, tokens[k].Style!, pieceWidths[k - ti]));
                        lineWidth = wordW;
                    }
                }
            }

            ti = tj;
        }

        if (lineFrags.Count > 0)
            CommitLine(LineEnd.Last);
        else
            ResolveCutWord(LineEnd.Last);

        return (lines, ends);
    }

    // The style of a space that is a fragment of its own. Spaces alone make no link, as in a table
    // cell, so the link is taken off unless the text on a side of the space has the same target.
    private static TextStyle SpaceAlone(TextStyle space, TextStyle before, TextStyle? after)
    {
        if (!IsLinked(space) || SameTarget(before) || (after is not null && SameTarget(after))) return space;
        return space.WithoutLink();

        bool SameTarget(TextStyle other) => other.LinkUri == space.LinkUri && other.LinkAnchor == space.LinkAnchor;
    }

    private static LineFragment[] BuildFragments(List<(string Word, TextStyle Style, double Width)> frags)
    {
        var result = new LineFragment[frags.Count];
        for (var i = 0; i < frags.Count; i++)
            result[i] = new LineFragment(frags[i].Word, frags[i].Style, frags[i].Width);
        return result;
    }

    /// <summary>
    /// Hard-breaks a single word wider than maxWidth at character granularity, or after a place
    /// when the document set <see cref="VellumPdf.Layout.Document.BreakLongWordsAtPlaces"/>
    /// (<see cref="HardBreakWordAtPlaces"/>). The word is the
    /// pieces <paramref name="first"/> up to <paramref name="end"/> of <paramref name="tokens"/>;
    /// each rune is measured in its piece's style and a line holds one fragment for each style
    /// change. Every line but the last is recorded as ending inside the word. Returns the index
    /// of the last line, whose end the caller settles.
    /// </summary>
    private static int HardBreakWord(
        List<(string Text, TextStyle? Style, TokenKind Kind)> tokens,
        int first,
        int end,
        double maxWidth,
        List<LineFragment[]> lines,
        List<LineEnd> ends,
        bool atPlaces,
        RunAnchorMap? anchors = null)
    {
        // The word starts on the line the next one added will be.
        anchors?.Place(first, end, lines.Count);
        if (atPlaces) return HardBreakWordAtPlaces(tokens, first, end, maxWidth, lines, ends, anchors);

        var lineFragments = new List<LineFragment>();
        var fragment = new System.Text.StringBuilder();
        var fragmentW = 0.0;
        var lineW = 0.0;
        TextStyle? fragmentStyle = null;

        void CloseFragment()
        {
            if (fragment.Length == 0)
                return;
            lineFragments.Add(new LineFragment(fragment.ToString(), fragmentStyle!, fragmentW));
            fragment.Clear();
            fragmentW = 0.0;
        }

        for (var k = first; k < end; k++)
        {
            var style = tokens[k].Style!;

            // A piece in another style starts a fragment of its own.
            CloseFragment();
            fragmentStyle = style;

            var offset = 0;
            foreach (var rune in tokens[k].Text.EnumerateRunes())
            {
                var ch = rune.ToString();
                var charW = style.MeasureString(ch);
                if ((fragment.Length > 0 || lineFragments.Count > 0) && lineW + charW > maxWidth)
                {
                    CloseFragment();
                    lines.Add([.. lineFragments]);
                    ends.Add(LineEnd.Forced);
                    lineFragments.Clear();
                    lineW = 0.0;

                    // This rune opens the line just added to the list.
                    anchors?.Cut(k, offset, lines.Count);
                }
                offset += rune.Utf16SequenceLength;
                fragment.Append(ch);
                fragmentW += charW;
                lineW += charW;
            }
        }

        CloseFragment();
        if (lineFragments.Count > 0)
        {
            lines.Add([.. lineFragments]);
            ends.Add(LineEnd.Last);
        }
        return lines.Count - 1;
    }

    /// <summary>
    /// Cuts a single word wider than maxWidth, for a document that set
    /// <see cref="VellumPdf.Layout.Document.BreakLongWordsAtPlaces"/>. The word is the pieces <paramref name="first"/> up
    /// to <paramref name="end"/> of <paramref name="tokens"/>; each character is measured in its
    /// piece's style and a line holds one fragment for each style change. A line ends after the
    /// last solidus, reverse solidus or hyphen-minus that leaves it no wider than the line
    /// (<see cref="LongWordBreaks"/>), and at the character that does not fit when the word has
    /// none; no glyph is added at the cut. Every line but the last is recorded as ending inside
    /// the word. Returns the index of the last line, whose end the caller settles.
    /// </summary>
    private static int HardBreakWordAtPlaces(
        List<(string Text, TextStyle? Style, TokenKind Kind)> tokens,
        int first,
        int end,
        double maxWidth,
        List<LineFragment[]> lines,
        List<LineEnd> ends,
        RunAnchorMap? anchors)
    {
        // Each character is measured once, in order, so the fonts record the glyphs they always
        // did, and the cut is chosen from the widths.
        var length = 0;
        for (var k = first; k < end; k++) length += tokens[k].Text.Length;
        using var word = new LongWordBreaks.Word(length);

        // The number of characters up to the end of each piece, so that a character's piece is found
        // by walking forward and no list holds one entry per character.
        var pieceEnds = new int[end - first];
        for (var k = first; k < end; k++)
        {
            var style = tokens[k].Style!;
            foreach (var rune in tokens[k].Text.EnumerateRunes())
                word.Add(rune, style.MeasureString(LongWordBreaks.RuneText(rune)));
            pieceEnds[k - first] = word.Count;
        }

        var from = double.NegativeInfinity;
        var below = double.PositiveInfinity;
        var starts = new List<int>();
        word.Lines(maxWidth, ref from, ref below, starts);
        var runes = word.Runes;
        var widths = word.Widths;

        var lineFragments = new List<LineFragment>();
        var fragment = new System.Text.StringBuilder();
        var pieceAt = 0;
        for (var s = 0; s < starts.Count; s++)
        {
            if (s > 0 && anchors is not null)
            {
                // The line about to be added opens at rune starts[s], which sits in one piece.
                var cutPiece = 0;
                while (starts[s] >= pieceEnds[cutPiece]) cutPiece++;
                var pieceStart = cutPiece == 0 ? 0 : pieceEnds[cutPiece - 1];
                var utf16 = 0;
                for (var r = pieceStart; r < starts[s]; r++) utf16 += runes[r].Utf16SequenceLength;
                anchors.Cut(first + cutPiece, utf16, lines.Count);
            }

            var lineEnd = s + 1 < starts.Count ? starts[s + 1] : runes.Length;
            lineFragments.Clear();
            fragment.Clear();
            var fragmentW = 0.0;
            var piece = -1;
            for (var i = starts[s]; i < lineEnd; i++)
            {
                while (i >= pieceEnds[pieceAt]) pieceAt++;

                // A piece in another style starts a fragment of its own.
                if (pieceAt != piece)
                {
                    if (fragment.Length > 0)
                    {
                        lineFragments.Add(new LineFragment(fragment.ToString(), tokens[first + piece].Style!, fragmentW));
                        fragment.Clear();
                        fragmentW = 0.0;
                    }

                    piece = pieceAt;
                }

                fragment.Append(LongWordBreaks.RuneText(runes[i]));
                fragmentW += widths[i];
            }

            lineFragments.Add(new LineFragment(fragment.ToString(), tokens[first + piece].Style!, fragmentW));
            lines.Add([.. lineFragments]);
            ends.Add(s + 1 < starts.Count ? LineEnd.Forced : LineEnd.Last);
        }

        return lines.Count - 1;
    }
}
