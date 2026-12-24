// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
using CaptionPlacement = VellumPdf.Layout.Elements.CaptionPlacement;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// Two-phase renderer for <see cref="TableElement"/>.
///
/// Layout:
///   • Resolves column widths.
///   • Computes row heights (max cell content height in each row).
///   • Splits at row boundaries if the table crosses a page break, and between the lines of a
///     row that is taller than a page.
///   • The leading run of header rows is repeated at the top of each continuation page, when a
///     row that is not a header follows it.
///   • Rowspan cells: the page break is not placed inside a rowspan group that starts in a
///     data row; see <see cref="Cell.RowSpan"/>.
///
/// Draw:
///   • Fills cell backgrounds.
///   • Draws cell text, word-wrapped to the cell inner width.
///   • Draws collapsed borders (single shared line between cells).
/// </summary>
/// <remarks>
/// A table that resolves to no columns is refused from <see cref="Layout"/>. A table whose rows
/// are all headers has no repeatable header: its rows are laid out and drawn as the body, each
/// once, and the table splits between rows like any other. A cell of those rows that holds a line
/// is tagged as a header cell. A table that has a row that is not a header after its leading
/// header rows repeats those header rows on every page.
/// </remarks>
public sealed class TableRenderer : IRenderer, IPageBreakSource, IKeepSource, IPlacementSource, IContinuationTwin, ISpaceAfterSource
{
    private readonly TableElement _table;
    private readonly int _startRow;  // first data row index (0-based)

    // True for an overflow renderer and for the split pieces made from one: it resumes a table
    // that an earlier renderer began, so it never holds the table's top.
    private bool _continuation;

    // The renderer a caller built that this one is a split, overflow or twin of; null on that one
    // itself. A start past the first row places the anchor only when the plan walked that renderer
    // (#825).
    private TableRenderer? _origin;

    private TableRenderer Origin => _origin ?? this;

    private double[] _colWidths = [];
    private double[] _rowHeights = [];
    private LayoutBox _occupied;

    // The caption this piece shows: above the rows in the piece that starts the table, below them
    // in the piece that ends it, and null in every other piece. Layout sets it and gives it to the
    // piece that is drawn.
    private CaptionBlock? _caption;

    // The height the caption of this call takes from the rows, for the reason a refusal gives.
    private double _captionReserve;

    // A row cut between two of its lines. The overflow renderer of a cut row carries the lines the
    // row was wrapped into and the line each of its cells resumes at, so a row of L lines over P
    // pages wraps its text once and not P times. _headSlice is the part of row _startRow this
    // renderer draws when that row resumes here; _tailSlice is the part of its last row, when that
    // row is cut again. Layout writes both, and gives them to the renderer that draws the page.
    private RowLines? _resumeLines;
    private int[]? _resumeFrom;

    // The table's stamp where the first piece was laid out, handed to the later pieces.
    private (int Version, int Rows, long SharedCells)? _stampAtStart;
    private RowSlice? _headSlice;
    private RowSlice? _tailSlice;

    // What this piece shares with the other pieces of its split, and its number among them (#285).
    private SplitTableTags? _tags;
    private int _pieceNumber;

    // Whether another piece of the table follows this one.
    private bool _more;

    // The cells, as (row, cell) in authoring order, that this table lays out unbroken: wrapped at
    // spaces alone and measured with their control characters, and drawn without them. Cell.Content
    // says why. Layout writes it and gives it to the renderers that draw the pages; null when every
    // break is kept.
    private HashSet<(int Row, int Cell)>? _oneLine;

    // True when every cell is laid out unbroken, as the table was measured before breaks were
    // honoured. Layout sets it when the decision finds that the table, so measured, is refused:
    // the table is then refused with that measurement's refusal. It is decided with _oneLine, so it
    // goes with it.
    private bool _allUnbroken;

    // True for the table's twin (IContinuationTwin): it reads every cell unbroken from the start,
    // as the table was laid out before breaks were honoured. The document chooses it when the
    // layout with breaks would take more page continuations than one element may where this one
    // would not, and a table laid out under a context the document did not address to it is the
    // twin too. Copies carry it. A 2.x compatibility device, removed in 3.0 (#688).
    private bool _readsUnbrokenForTheLimit;

    // The twin this renderer lays out as when it is not addressed (see Layout), made once so that
    // every call reaches the same object and a later page reuses its decision. Removed in 3.0
    // (#688).
    private TableRenderer? _twin;

    // Set while the last Layout call went to the twin, because Draw then belongs to it: the
    // document draws the instance it called, and only the twin holds what the layout decided. The
    // table's own anchor is not forwarded, because the delegating instance holds the element and
    // reports it; the anchors of cell runs are, because the twin drew the lines they sit on (see
    // ReportRunAnchors). Removed in 3.0 (#688).
    private TableRenderer? _laidOutBy;

    // The value of LayoutContext.BreakLongWordsAtPlaces this renderer wrapped under, fixed by the
    // first Layout and carried by every piece. A later Layout with the other value is refused, so
    // the grid, the row heights, the lines a cut row resumes at and what Draw wraps all belong to
    // one wrap.
    private bool _atPlaces;
    private bool _bound;

    private void Bind(bool value)
    {
        if (!_bound)
        {
            (_atPlaces, _bound) = (value, true);
        }
        else if (_atPlaces != value)
        {
            throw new InvalidOperationException(
                "A table renderer, or a piece it was split into, was first laid out with LayoutContext.BreakLongWordsAtPlaces set to "
                + (_atPlaces ? "true" : "false") + " and is now laid out with it set to " + (value ? "true" : "false")
                + ". Its measured heights and the lines of a row it cut belong to the first value. Lay a new renderer out for the other value.");
        }
    }

    // What the decision reports to the document: an upper bound on the continuations of the
    // placement in either layout, over the grid that keeps the breaks and the grid that reads every
    // cell unbroken, which is the twin's. Where the decision leaves no cell its breaks the two are
    // one grid. Removed in 3.0 (#688).
    private long _reportBound;

    // True for a twin the document chose, and for the pieces it makes: only then is the fallback
    // reported. A twin that a caller's renderer holds, or one laid out under a context the caller
    // built, reports nothing, as the table did before breaks were honoured. Removed in 3.0 (#688).
    private bool _placedAsTwin;

    // What the decision under way has measured of each cell; null outside it.
    private TableMeasureCache? _measured;

    // The per-column content widths the last resolution of the grid worked from, which the steps of
    // one decision keep up to date as cells give up their breaks. Null outside a decision and when
    // no column takes its width from its content.
    private (double[] MinW, double[] MaxW)? _content;

    // What _oneLine was decided for: the table width and the vertical extent of the two fresh
    // boxes. A renderer that carries the decision to the next page reuses it, with the grid and the
    // heights it was made with, when it lays out at the same width and heights; Layout says what
    // that leaves out. The boxes' x is left out of the key: the decision never reads it, and
    // mirrored margins move it on every other page. A table that holds a page reference adds the
    // epoch of the labels, so the grid resolved for one label is not reused for the next. The
    // table's stamp is in the key because the table can change while a caller keeps the renderer,
    // between two saves or between two pages of one. The save is in it too for a table that holds
    // a reference: the epoch starts over in every save, so it does not tell two saves' labels
    // apart (#894).
    private (double Width, double Top0, double Bottom0, double Top1, double Bottom1, long Labels,
        (int, int, long) Table, long Save)? _decidedFor;

    // What all the rows answer, handed to the pieces this renderer splits into, so that a page does
    // not read the whole table again (#517).
    private TableRowFacts? _facts;

    private TableRowFacts Facts => _facts is { IsCurrent: true } facts ? facts : _facts = new TableRowFacts(_table);

    // The epoch of the page-reference labels while this table holds a reference, else 0.
    private long LabelsEpoch() =>
        Facts.HoldsReferences && ListLayoutRun.Current?.References is { } table ? table.Epoch : 0;

    /// <summary>The lines each cell of one row wraps into, at one table width.</summary>
    private sealed class RowLines(int row, double width, List<string>?[] cells)
    {
        public int Row { get; } = row;
        public double Width { get; } = width;

        /// <summary>One entry per cell of the row; null for a cell past the last column.</summary>
        public List<string>?[] Cells { get; } = cells;

        /// <summary>
        /// The tagged links of each cell of a cut row, read when the first of its slices is drawn, so
        /// that a long link is not described again on every page.
        /// </summary>
        public CellLinks.Described?[] Links { get; } = new CellLinks.Described?[cells.Length];
    }

    /// <summary>
    /// The part of a cut row that one page draws: for each cell, <c>Count</c> lines from line
    /// <c>First</c>, and the height of the tallest cell slice.
    /// </summary>
    private sealed class RowSlice(RowLines source, int[] first, int[] count, double height, bool complete)
    {
        public RowLines Source { get; } = source;
        public int Row => Source.Row;
        public int[] First { get; } = first;
        public int[] Count { get; } = count;
        public double Height { get; } = height;

        /// <summary>True when every cell has all its remaining lines in this slice.</summary>
        public bool Complete { get; } = complete;

        public int TotalLines => Count.Sum();

        /// <summary>For each cell, the line a following slice resumes at.</summary>
        public int[] Next() => [.. First.Zip(Count, (f, c) => f + c)];
    }

    /// <summary>
    /// Creates a renderer for the table, optionally starting at row <paramref name="startRow"/>
    /// of <see cref="TableElement.Rows"/> for pagination.
    /// </summary>
    /// <remarks>
    /// <paramref name="startRow"/> indexes <see cref="TableElement.Rows"/> with the header rows
    /// counted. When a row that is not a header follows the leading header rows, those rows are
    /// drawn first on every page, then the other rows from <paramref name="startRow"/> on, so a
    /// start below zero or inside the header run draws every row. A table whose rows are all
    /// headers has no header run, so its rows are drawn from <paramref name="startRow"/> on, once
    /// each. A start past the last row lays out as <see cref="LayoutResult.Outcome.Nothing"/>, so a
    /// document saving it throws <see cref="InvalidOperationException"/> saying the element is too
    /// tall to fit. A null <paramref name="table"/> is refused here.
    /// <para><b>A caption placed before the table is drawn only by a renderer that starts at the
    /// first row.</b> With a later start it is not drawn, and under
    /// <see cref="Document.CaptionNumbering"/> that placement takes no number and advances no
    /// count, and a <see cref="Elements.TextRun.CaptionReference(string, Core.TextStyle, bool)"/> to it is
    /// refused by the save; a caption placed after the rows is drawn by every renderer that saves. Two renderers
    /// of one table that both draw its caption are refused when it is numbered; see
    /// <see cref="Elements.CaptionNumbering"/>.</para>
    /// <para><b>An anchored table started at a row from 1 on is placed at the first row this
    /// renderer draws,</b> or the header row drawn above it, when this renderer is one the document
    /// is given, or a piece the document splits from one. For such a start the document drops the
    /// report of a renderer it was not given, such as one inside an <see cref="IRenderer"/> of
    /// yours, and of a piece you split off a renderer of yours and add, so the destination stays
    /// with a renderer it was given, if there is one. A piece you split off and add is refused as
    /// before: <see cref="Document.Save(Stream)"/> throws <see cref="InvalidOperationException"/>
    /// saying the anchor was never placed. At start 0 nothing changed: a renderer inside one of
    /// yours still places the destination. An instance you both add and wrap is one the document
    /// was given, so its report counts wherever it is drawn first. <b>A negative start places none
    /// either,</b> though its rows are drawn, with the same exception. Two
    /// renderers of one anchored table that are both added to the document make
    /// <see cref="Document.Save(Stream)"/> throw the same exception, for a name held by two
    /// elements.</para>
    /// <para>Do not pass a start outside the table's rows. 3.0 will throw from
    /// this call.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="table"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(Stream)"/>, not from this call, for an anchored table
    /// when <paramref name="startRow"/> is negative or two renderers hold the table.
    /// </exception>
    public TableRenderer(TableElement table, int startRow = 0)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
        _startRow = startRow;
    }

    // Explicit, because the renderer is a public class and an implicit member would be public API.
    // The mode belongs to the element, so a renderer added through Document.Add(IRenderer) honours
    // it as well.
    PageBreakMode IPageBreakSource.BreakBefore => _table.BreakBefore;

    // Explicit, because a public renderer would otherwise gain a public member. The gap belongs to
    // the element, so a renderer added through Document.Add(IRenderer) honours it as well.
    double ISpaceAfterSource.SpaceAfter => _table.SpaceAfter;

    bool IKeepSource.KeepWithNext => _table.KeepWithNext;

    bool IKeepSource.KeepTogether => _table.KeepTogether;

    // Explicit, as above. The anchor lands on the first line the table draws, which is its top
    // edge, so only the renderer the caller built, or the split piece made from it, reports it,
    // from any start row but a negative one: a renderer that starts at row 2 draws row 2 first, and
    // the anchor names that (#825). An overflow renderer never does, and a row cut between its lines
    // resumes in an overflow renderer whose start row is the cut row, which is row 0 when the
    // first row is the one cut: a test on the start row alone would report the table again from
    // the next page. When the
    // overflow is laid out at another width the cut row restarts from its first line (see
    // Layout), but the table's top was already drawn by the first piece, so that restart is not
    // the top and reports nothing either.
    void IPlacementSource.ReportPlacements(PlacementSink sink)
    {
        // The destination is the top of the unit, so a caption placed before the rows is in view.
        // A start past the first row counts only for a piece of a renderer the navigation plan
        // walked or of a twin of one, so a renderer inside one of the caller's places none,
        // wherever it stands among the walked ones. A negative start reports nothing, so it is
        // refused as it was (#825).
        if (!_continuation && _startRow >= 0 && _table.Anchor is { } anchor)
            sink.ReportAnchor(_table, anchor, CaptionBefore ? WithCaptionAbove(_occupied) : _occupied, walkedOrigin: _startRow > 0 ? Origin : null);
        (_laidOutBy ?? this)._caption?.ReportPlacements(sink);

        // The anchors of cell runs are reported from the rows this piece draws, in the order Draw
        // draws them. A table the twin laid out is drawn by the twin, and so is reported by it.
        ReportRunAnchors(sink);
    }

    private bool CaptionBefore => (_laidOutBy ?? this)._caption is not null && _table.CaptionPlacement == CaptionPlacement.Before;

    private LayoutBox WithCaptionAbove(LayoutBox body)
    {
        var caption = (_laidOutBy ?? this)._caption!;
        return new LayoutBox(body.X, caption.Y, body.Width, body.Bottom - caption.Y);
    }

    private void ReportRunAnchors(PlacementSink sink)
    {
        if (_laidOutBy is { } twin)
        {
            twin.ReportRunAnchors(sink);
            return;
        }

        if (Facts.HoldsRunAnchors)
            DrawRows(null, sink);
    }

    internal TableElement Element => _table;

    /// <summary>
    /// Whether a renderer made with this start row draws the table's caption: one placed after the
    /// rows is drawn by every piece that saves, one placed before only by the piece that starts at
    /// the first row. Read by the caption numbering before any layout, so it states what
    /// <see cref="Layout"/> does with the caption and must change with it.
    /// </summary>
    internal bool DrawsCaptionAtStart =>
        _table.CaptionPlacement == CaptionPlacement.After || (!_continuation && _startRow == 0);

    // Explicit, as above. The twin reads every cell unbroken from this renderer's start row, which
    // is what the table did before breaks were honoured. Removed in 3.0 (#688).
    IRenderer IContinuationTwin.Twin() =>
        _readsUnbrokenForTheLimit
            ? this
            : _twin ??= new TableRenderer(_table, _startRow) { _continuation = _continuation, _readsUnbrokenForTheLimit = true, _origin = Origin, _stampAtStart = _stampAtStart, _tags = _tags, _pieceNumber = _pieceNumber };

    /// <summary>Resolves column widths and row heights, fitting as many rows as possible and splitting at row boundaries on overflow, or between the lines of a row that fits no fresh page.</summary>
    /// <remarks>
    /// Overflow splits at a row boundary. A row that does not fit the area is cut between its
    /// lines instead when it fits neither box a fresh page offers, and at least one line of one
    /// of its cells fits the area; otherwise the table breaks before it. Each cell is cut at its
    /// own line, and the split renderer and the overflow renderer between them draw every line of
    /// the row once. An area with no width returns <see cref="LayoutResult.Outcome.Nothing"/>
    /// before anything is checked. When the document calls this method, the exceptions it lists
    /// reach you from the save.
    /// <para><b>A row is first cut only under a context the document built.</b> The document
    /// tells the renderer what a fresh page offers through the context; a context built with the
    /// public constructor of <see cref="LayoutContext"/> carries no such box, so a row that does
    /// not fit is not cut. The table splits before that row as it does for any row that does not
    /// fit, keeping a <see cref="Cell.RowSpan"/> group whole; when it is the first row in the
    /// area the call returns <see cref="LayoutResult.Outcome.Nothing"/>. A row that was already
    /// cut keeps cutting under such a context only at the width it was cut at. At another width
    /// the saved lines are dropped and the row is laid out again from its first line, which
    /// under a context without the box is not cut.</para>
    /// <para>With <see cref="TableElement.Caption"/> set, this renderer lays the caption out at the
    /// width the columns resolve to and draws it, so a renderer of yours that forwards to this one
    /// draws it too. A caption placed before the rows is reserved at the top of the part that
    /// starts the table, and one placed after the rows at the bottom of the part that ends it;
    /// the last row moves to the next page with the caption when the two do not fit together.
    /// With the caption after the rows, every slice of a last row that is cut keeps the reserve
    /// at the bottom of its page, so a page that holds such a slice leaves the whole reserve, the
    /// caption's lines and its gap, empty whether or not the caption is drawn on it. Parts that
    /// hold no part of the last row are laid out without the reserve.</para>
    /// <para>A carriage return or line feed in a cell ends a line. A table can make some cells give
    /// up their breaks, among them cells in rows that are neither header rows nor joined by a
    /// <see cref="Cell.RowSpan"/>, and the save reports each as
    /// <see cref="LayoutDiagnosticCode.CellWhiteSpaceDropped"/>;
    /// <see cref="Cell.Content"/> says when and which.</para>
    /// <para><b>A table that you lay out, and not the document, reads no cell's breaks.</b>
    /// Under a context you build with the public constructor of <see cref="LayoutContext"/> or
    /// narrow with <see cref="LayoutContext.WithArea"/>, and from a renderer of yours that holds a
    /// <see cref="TableRenderer"/> and forwards <see cref="Layout"/> to it, every cell is wrapped
    /// at spaces alone and measured with its control characters, and drawn without them, as the
    /// table was laid out before the breaks were read (#679). Nothing is reported for it, and the
    /// characters it leaves out are listed as neither
    /// <see cref="LayoutDiagnosticCode.NotdefGlyph"/> nor
    /// <see cref="LayoutDiagnosticCode.UnencodableCharacter"/>, so
    /// <see cref="Document.StrictDiagnostics"/> does not refuse the table for them. The two
    /// layouts can take a different number of pages. <b>Do not pass</b> a table to a renderer
    /// of yours in the expectation that its line breaks are drawn: add it with
    /// <see cref="Document.Add(TableElement)"/>. A renderer of yours that forwards
    /// <see cref="Layout"/> must forward <see cref="Draw"/> to the same table as well. 3.0 lays a
    /// table out one way under every context.</para>
    /// <para>These are refused with the too-tall exception, extended with a sentence naming the
    /// rows or the cell, and are never cut: the repeated header rows when they do not fit a page;
    /// a row that declares a <see cref="Cell.RowSpan"/> above one, or lies under one; a row with a
    /// cell that cannot hold one line and its vertical padding on a page under the header rows.
    /// See <see cref="TableElement"/>.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The table resolves to no columns, or a cell's span, padding or font size, or the table's
    /// border width when it is not finite, is refused; see <see cref="TableElement.Rows"/>,
    /// <see cref="Cell.ColSpan"/>, <see cref="Cell.Padding"/>,
    /// <see cref="TableElement.BorderWidth"/>. A cell's text colour, and a negative border width,
    /// are refused the same way where the cell is drawn. The retry on a new page also throws it,
    /// saying the element is too tall, when the rows that remain cannot be placed on a page; the
    /// message then, without a caption on the table, ends with the rows or the cell it names; with
    /// one, do not rely on which message it gives. A cell built from runs holds a page
    /// reference and this method runs outside a save; see <see cref="ListRenderer.Layout"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <see cref="VellumPdf.Canvas.PdfCanvas"/> refuses a non-finite <see cref="Cell.Background"/> or
    /// <see cref="TableElement.BorderColor"/> channel, or a non-finite edge of
    /// <see cref="TableElement.Margins"/>, where it would be written; see <see cref="Document"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// A cell's text is null and a column is sized automatically; <c>ParamName</c> is <c>content</c>.
    /// See <see cref="Cell"/>.
    /// </exception>
    /// <exception cref="OverflowException">
    /// A row's column spans sum past <see cref="int.MaxValue"/>; see <see cref="Cell.ColSpan"/>.
    /// </exception>
    /// <exception cref="OutOfMemoryException">
    /// The resolved column count is too large to allocate; see <see cref="Cell.ColSpan"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Text this method measures in an embedded font holds an unpaired surrogate; see
    /// <see cref="TextStyle.FontRef"/>.
    /// </exception>
    public LayoutResult Layout(LayoutContext context)
    {
        // The new layout, which reads the breaks of the cells, runs only for the instance the
        // document called, in a placement it has not decided for the twin. Under any other context
        // (a caller's renderer that forwards here, WithArea, the public constructor) the table is
        // laid out as it was before breaks were honoured, by its twin. Removed in 3.0 (#688).
        var mode = context.ModeFor(this);
        _laidOutBy = null;
        Bind(context.BreakLongWordsAtPlaces);
        if (mode == ContinuationMode.Twin && !_readsUnbrokenForTheLimit)
        {
            _laidOutBy = (TableRenderer)((IContinuationTwin)this).Twin();
            return _laidOutBy.Layout(context);
        }

        if (_readsUnbrokenForTheLimit) _placedAsTwin = context.IsPlacedAsTwin(this);

        _caption = null;
        _captionReserve = 0;
        var area = context.Area.Deflate(_table.Margins);
        if (area.Width <= 0) return LayoutResult.Nothing();

        _headSlice = null;
        _tailSlice = null;

        var rows = _table.Rows;
        var style = _table.DefaultCellStyle ?? TextStyle.Default;

        // A cut row resumed at the width it was cut at keeps the grid and heights the cut was made
        // with, and the lines it wrapped into. At another width they no longer describe the area,
        // so the row is laid out from its first line, like any other. Equals, not ==, because a
        // width that is NaN is the same width on the next page, and == would restart the row on
        // every page until the continuation limit. The table's stamp is not compared here: a
        // renderer that changes the table on every page would restart the row on every page too.
        // Rows added since the cut leave the heights short, which is why only the cut row is asked
        // for. A table of header rows alone that gets a data row makes the cut row part of the
        // repeated header, which is never split, so the table is laid out again from there.
        var resumed = _resumeLines is { } carried
            && carried.Width.Equals(area.Width)
            && _resumeFrom is not null
            && _colWidths.Length > 0
            && _rowHeights.Length > carried.Row
            && carried.Row >= Facts.HeaderRows.Count;

        // After a change to the table, a page that resumes the cut row takes no later row: their
        // heights are from before the change, and the next page resolves them again. A row is cut
        // only where the key was made, since a cut needs the fresh boxes.
        var stale = resumed && _decidedFor is { } then && !then.Table.Equals(_table.RowStamp);
        if (!_continuation) _stampAtStart = _table.RowStamp;

        // The boxes a fresh page offers, when the caller says so. A row is cut between its lines
        // only when neither box would hold it whole, so a row that fits one of them still moves to
        // the next page intact.
        var fresh = FreshBoxes(context);

        if (!resumed)
        {
            _resumeLines = null;
            _resumeFrom = null;

            // A decision made for this width and these boxes by the renderer that handed the table
            // over stands: the cells it read unbroken are the cells this layout reads unbroken.
            var key = fresh is { Length: 2 }
                ? (area.Width, fresh[0].Y, fresh[0].Bottom, fresh[1].Y, fresh[1].Bottom, LabelsEpoch(), _table.RowStamp,
                    Facts.HoldsReferences ? ListLayoutRun.CurrentSave : 0)
                : ((double, double, double, double, double, long, (int, int, long), long)?)null;
            var decided = key is not null && _decidedFor is { } was && was.Equals(key.Value);
            if (!decided)
            {
                _oneLine = null;
                _allUnbroken = false;
            }

            // The grid and the heights that decision was made with stand too: they follow from the
            // table, the width and the cells read unbroken, which are all the same. The renderer
            // that made the decision resolved the grid and ran every check below on it, so a
            // renderer that carries it to a later page checks and resolves nothing again.
            if (decided && _colWidths.Length > 0 && _rowHeights.Length == rows.Count)
            {
                if (TableMeasureProbe.Current is { } held) held.GridsReused++;
            }
            else
            {
                var oneLineBound = 0L;

                // Before the grid resolves: a ColSpan of zero gives a column count of zero, so
                // Resolve returns no widths and Layout gives up below, and the caller was told the
                // table was too tall to fit (#481). Checking here names the cell instead.
                for (var r = 0; r < _table.Rows.Count; r++)
                {
                    var cells = _table.Rows[r].Cells;
                    for (var c = 0; c < cells.Count; c++)
                        LayoutValidation.ValidateCell(cells[c], r, c);
                }

                LayoutValidation.ValidateLineWidthIsFinite(_table.BorderWidth, "A table");

                // A decision that reads some cells unbroken measures the table once per step, so
                // it keeps what each cell measures: nothing else depends on the cells' text, and
                // the cache is dropped with the decision. A table that reads no cell unbroken
                // measures once.
                var passesNeeded = !decided && fresh is not null && AnyControlSpace(rows);

                // A test measures the table as it was before breaks were honoured: every cell as
                // one line, with nothing to decide. So does the renderer made for a table whose
                // breaks would take it past the limit of page continuations.
                if (_readsUnbrokenForTheLimit
                    || (passesNeeded && TableMeasureProbe.Current is { ReadEveryCellUnbroken: true }))
                {
                    _allUnbroken = true;
                    passesNeeded = false;
                }

                var cache = passesNeeded ? new TableMeasureCache(rows.Count) : null;

                ResolveGrid(area.Width, style, cache);

                // Rows that cannot be cut between their lines must not be left without room on a
                // page by reading a cell's line breaks, or its other control white space as
                // spaces; Cell.Content says when, and which cells give them up. The cells that
                // would leave them so are laid out unbroken, and the grid and the heights are
                // taken again. Each pass adds cells, so this ends; most tables, which hold no
                // control white space, take no second pass.
                if (passesNeeded)
                {
                    while (CellsToReadAsOneLine(fresh!, style, area.Width, cache!) is { } more)
                    {
                        _oneLine ??= [];
                        _oneLine.UnionWith(more);
                        ResolveGrid(area.Width, style, cache);
                    }

                    // A table that 2.3.3 refused stays refused: the decision above keeps the breaks
                    // of the cells that left every header and group room, and that can leave the
                    // table fit where it measures every cell as one line and is refused.
                    // Cell.Content says why.
                    if (AnyControlSpaceKeepsItsBreaks(rows))
                    {
                        var (widths, heights) = (_colWidths, _rowHeights);
                        _allUnbroken = true;

                        // A trial that is dropped must leave nothing in the file: a tab measured
                        // in an embedded font would otherwise add glyph 0 to its subset.
                        FontReference.MeasuringWithoutRegistering = true;
                        try
                        {
                            ResolveGrid(area.Width, style, cache);
                        }
                        finally
                        {
                            FontReference.MeasuringWithoutRegistering = false;
                        }
                        if (!RefusedOnAFreshPage(fresh!, style))
                        {
                            // The table keeps some breaks, so its layout differs from the twin's
                            // and the bound must cover both: the grid read unbroken, which is the
                            // twin's, and the grid that keeps the breaks, taken below. A table
                            // that is refused here is laid out unbroken, which is the twin's.
                            // Removed in 3.0 (#688).
                            oneLineBound = ContinuationBoundOf(fresh!);
                            _allUnbroken = false;
                            (_colWidths, _rowHeights) = (widths, heights);
                        }
                    }
                }
                _measured = null;
                _content = null;
                _decidedFor = key;
                if (fresh is not null && !_readsUnbrokenForTheLimit)
                    _reportBound = Math.Max(oneLineBound, ContinuationBoundOf(fresh)) + (_table.Caption is null ? 0 : 2);
            }

            // Every first call of a placement reports, not only the call that made the decision:
            // the document places this instance again for each pass and each simulation of the
            // keep rules, and a decision it carries would otherwise read as a call with no report,
            // which fixes the twin. Removed in 3.0 (#688).
            if (fresh is not null && mode == ContinuationMode.Undecided)
                context.Session!.Report(this, _reportBound);
        }

        // The caption is laid out at the width the table resolved to, which no height changes.
        // Before the rows it takes the top of the piece that starts the table, and the rows are
        // laid out below it and its gap. After the rows it takes the bottom of the piece that ends
        // the table, so the last row is fitted above it, and moves to the next page with it when
        // the two do not fit together. A caption that fits a page and not what is left of this one
        // moves on with the rows; one that fits no page is refused.
        var captionAfter = 0.0;
        CaptionBlock? captionBlock = null;
        if (_table.Caption is { } captionElement && _colWidths.Length > 0)
        {
            var page = (context.FreshPageArea ?? context.Area).Deflate(_table.Margins).Height;
            var tableWidth = _colWidths.Sum();
            captionBlock = CaptionBlock.Measure(captionElement, area.X, tableWidth, Math.Max(page, area.Height), _atPlaces,
                context.KeepSpacesInTheirRun);
            if (captionBlock is null)
                return context.AtPageTop
                    ? LayoutResult.Nothing("The table's caption does not fit the content height of an empty page.")
                    : LayoutResult.Nothing();

            if (_table.CaptionPlacement == CaptionPlacement.After)
            {
                captionAfter = captionBlock.Reserve;
                _captionReserve = captionAfter;
            }
            else if (!_continuation && _startRow == 0)
            {
                _caption = captionBlock.PlaceAt(area.Y);
                _captionReserve = captionBlock.Reserve;
                area = new LayoutBox(area.X, area.Y + captionBlock.Reserve, area.Width, area.Height - captionBlock.Reserve);
                if (!(area.Height > 0))
                    return context.AtPageTop
                        ? LayoutResult.Nothing("The table's caption and its first row do not fit the content height of an empty page together.")
                        : LayoutResult.Nothing();
            }
        }

        // The repeatable header is the leading contiguous run of IsHeader rows — see
        // TableRowFacts.FindHeaderRowIndices for why a header row elsewhere in the table is not part of it.
        var headerRowIndices = Facts.HeaderRows;

        // A header cell added while the row was continued makes its row taller, and the cut row has
        // to start below it. The array is shared with the piece that drew the page before.
        if (stale && headerRowIndices.Count > 0)
        {
            _rowHeights = (double[])_rowHeights.Clone();
            foreach (var i in headerRowIndices)
                _rowHeights[i] = MeasureRow(i, style);
        }
        var headerHeight = headerRowIndices.Sum(i => _rowHeights[i]);
        var lastHeaderRow = headerRowIndices.Count > 0 ? headerRowIndices[^1] + 1 : 0;
        var dataStartRow = Math.Max(_startRow, lastHeaderRow);

        // Build a set of rows that are part of a rowspan group (cannot break inside a span).
        // For each rowspan cell, mark all rows from startRow+1 through startRow+rowSpan-1
        // as "rowspan continuation" — we must not split after any row that has a span
        // that continues into the next row.
        var rowspanBlockedAfter = Facts.BlockedAfter;

        var refusal = new RefusalContext(fresh, headerRowIndices, headerHeight, lastHeaderRow);

        var y = area.Y;

        // Where a row may end: the last row of the table stops above the caption that follows it.
        double BottomFor(int row) => row == rows.Count - 1 ? area.Bottom - captionAfter : area.Bottom;
        var lastFit = dataStartRow - 1;
        var runHeight = headerHeight;
        var next = dataStartRow;
        RowSlice? head = null;
        RowSlice? tail = null;

        if (resumed)
        {
            // The cut row goes first, with as much of it as this area holds.
            var slice = CutRow(rows[_startRow], _resumeLines!, _resumeFrom!, y + runHeight, BottomFor(_startRow), style);
            if (slice.TotalLines == 0)
                return NothingFor(dataStartRow, refusal, style, spanGroups: !stale);

            runHeight += slice.Height;
            lastFit = dataStartRow;
            next = dataStartRow + 1;
            if (slice.Complete) head = slice;
            else tail = slice;
        }

        // Fit as many data rows as possible
        var breakRow = -1;
        if (tail is null && !stale)
        {
            for (var r = next; r < rows.Count; r++)
            {
                // The last row leaves room for a caption below it.
                var limit = area.Bottom + 0.001;
                if (r == rows.Count - 1) limit -= captionAfter;
                if (y + runHeight + _rowHeights[r] > limit)
                {
                    breakRow = r;
                    break;
                }
                runHeight += _rowHeights[r];
                lastFit = r;
            }
        }

        // The first row that did not fit is cut between its lines when it fits neither fresh box,
        // and at least one line of it fits here. When no line fits, the table breaks before the
        // row, as it does for a row that fits a fresh box.
        if (breakRow >= 0 && CanCut(breakRow, refusal, style))
        {
            var lines = WrapRow(rows[breakRow], breakRow, area.Width, style);
            var slice = CutRow(rows[breakRow], lines, new int[lines.Cells.Length], y + runHeight, BottomFor(breakRow), style);
            if (slice.TotalLines > 0)
            {
                runHeight += slice.Height;
                lastFit = breakRow;
                tail = slice;
            }
        }

        // Walk back from lastFit to find a row we're allowed to break after.
        while (tail is null && !stale && lastFit >= dataStartRow && rowspanBlockedAfter.Contains(lastFit))
        {
            // Can't break after lastFit — back up one row.
            runHeight -= _rowHeights[lastFit];
            lastFit--;
        }

        if (lastFit < dataStartRow)
        {
            // Nothing fits beyond headers (or all fitted rows are inside a span)
            return NothingFor(dataStartRow, refusal, style);
        }

        _headSlice = head;
        _tailSlice = tail;
        _occupied = area.WithHeight(runHeight);

        if (tail is null && lastFit == rows.Count - 1)
        {
            if (captionBlock is not null && _table.CaptionPlacement == CaptionPlacement.After)
            {
                _caption = captionBlock.PlaceAt(_occupied.Bottom + captionBlock.Caption.Spacing);
                return LayoutResult.Full(_occupied.WithHeight(_occupied.Height + captionBlock.Reserve));
            }

            return LayoutResult.Full(_caption is null ? _occupied : WithCaptionAbove(_occupied));
        }

        // Partial. A table that a page end splits is one Table (#285).
        var tags = _tags ?? new SplitTableTags();
        var split = Carrying(new TableRenderer(_table, _startRow)
        {
            _continuation = _continuation,
            _occupied = _occupied,
            _headSlice = head,
            _tailSlice = tail,
            _caption = _caption,
            _tags = tags,
            _pieceNumber = _pieceNumber,
            _more = true,
        });
        var overflow = tail is null
            ? Carrying(new TableRenderer(_table, lastFit + 1) { _continuation = true })
            : Carrying(new TableRenderer(_table, tail.Row)
            {
                _continuation = true,
                _resumeLines = tail.Source,
                _resumeFrom = tail.Next(),
            });
        overflow._tags = tags;
        overflow._pieceNumber = _pieceNumber + 1;
        return LayoutResult.Partial(_caption is null ? _occupied : WithCaptionAbove(_occupied), split, overflow);
    }

    /// <summary>
    /// Gives a renderer for a later page what this layout decided: the grid, the heights, the
    /// cells read unbroken and the reason they are, with the key they were decided for.
    /// </summary>
    private TableRenderer Carrying(TableRenderer next)
    {
        next._origin = Origin;
        next._facts = _facts;
        next._colWidths = _colWidths;
        next._rowHeights = _rowHeights;
        next._oneLine = _oneLine;
        next._allUnbroken = _allUnbroken;
        next._readsUnbrokenForTheLimit = _readsUnbrokenForTheLimit;
        next._placedAsTwin = _placedAsTwin;
        next._reportBound = _reportBound;
        next._decidedFor = _decidedFor;
        next._stampAtStart = _stampAtStart;
        next._atPlaces = _atPlaces;
        next._bound = _bound;
        return next;
    }

    /// <summary>
    /// Resolves the column widths and every row's height, reading the breaks of the cells in
    /// <c>_oneLine</c> unbroken. The checks run in the order the exceptions are documented in.
    /// </summary>
    private void ResolveGrid(double areaWidth, TextStyle style, TableMeasureCache? cache)
    {
        if (TableMeasureProbe.Current is { } probe) probe.Passes++;
        _measured = cache;
        var rows = _table.Rows;
        var grid = new TableGridResolver { OneLineCells = _allUnbroken ? EveryCell.Instance : _oneLine, Cache = cache };
        grid.Resolve(_table, areaWidth);
        _colWidths = grid.ColWidths;
        _content = grid.ContentUsed;

        // #481's third refusal, and the one route to it that no span check covers: a table with no
        // rows, or rows holding no cells, resolves to no columns without any bad ColSpan, and
        // reporting Nothing here made DocumentRenderer blame the page size.
        LayoutValidation.ValidateColumnCount(_colWidths.Length);

        // Compute row heights
        _rowHeights = new double[rows.Count];

        for (var r = 0; r < rows.Count; r++)
            _rowHeights[r] = MeasureRow(r, style);
    }

    private double MeasureRow(int r, TextStyle style)
    {
        var row = _table.Rows[r];
        var maxH = 0.0;
        var col = 0;
        var cellIndex = -1;
        var rowCells = row.Cells;
        for (var k = 0; k < rowCells.Count; k++)
        {
            var cell = rowCells[k];
            cellIndex++;
            if (col >= _colWidths.Length) break;
            var cs = cell.Style ?? style;

            // The owner text is built only for the refusal: this runs for every cell on every pass.
            if (cell.RunText is { HasText: true } runText)
            {
                foreach (var runStyle in runText.Relevant)
                    if (!double.IsFinite(runStyle.FontSize))
                        LayoutValidation.ValidateFontSize(runStyle, $"Table row {r}, cell {cellIndex}");
            }
            else if (!double.IsFinite(cs.FontSize))
            {
                LayoutValidation.ValidateFontSize(cs, $"Table row {r}, cell {cellIndex}");
            }
            var colW = ColSpanWidth(col, cell.ColSpan);
            var innerW = colW - cell.Padding.Horizontal;
            var honourBreaks = HonoursBreaks(r, cellIndex);
            var wrapWidth = Math.Max(1, innerW);
            var lines = _measured is null
                ? CellLineCount(cell, cs, wrapWidth, honourBreaks, _atPlaces)
                : CachedLineCount(_measured, (r, cellIndex, row.Cells.Count), cell, cs, wrapWidth, honourBreaks, _atPlaces);
            var cellH = lines * LeadingOf(cell, cs) + cell.Padding.Vertical;
            maxH = Math.Max(maxH, cellH);
            col += cell.ColSpan;
        }
        return maxH;
    }

    /// <summary>
    /// The number of lines <see cref="WordWrapLines"/> wraps the text into at
    /// <paramref name="width"/>, from the decision's cache when the width lies in the interval the
    /// cached count was found for.
    /// </summary>
    private static int CachedLineCount(
        TableMeasureCache cache, (int Row, int Cell, int CellCount) at, Cell cell, TextStyle style,
        double width, bool honourBreaks, bool atPlaces)
    {
        ref var entry = ref cache.Of(at.Row, at.Cell, at.CellCount, honourBreaks);
        var probe = TableMeasureProbe.Current;
        var text = cell.LaidOutContent;

        // A cell of runs is counted by its own wrap, which finds the same interval of widths as the
        // string's, so the cache answers it as it answers a string.
        if (cell.RunText is { } runText)
        {
            if (entry.Holds(width))
            {
                if (probe is not null)
                {
                    probe.WrapHits++;
                    if (probe.Verify && runText.CountLines(width, honourBreaks, atPlaces) != entry.Lines)
                        throw new InvalidOperationException(
                            $"A cached line count of {entry.Lines} does not hold at width {width:R}.");
                }
                return entry.Lines;
            }

            if (probe is not null) probe.WrapMisses++;
            entry.Lines = runText.CountLines(width, honourBreaks, out entry.From, out entry.Below, atPlaces);
            entry.HasLines = true;
            return entry.Lines;
        }

        if (entry.Holds(width))
        {
            if (probe is not null)
            {
                probe.WrapHits++;
                if (probe.Verify && WordWrapCount(text, style, width, honourBreaks, atPlaces) != entry.Lines)
                    throw new InvalidOperationException(
                        $"A cached line count of {entry.Lines} does not hold at width {width:R}.");
            }
            return entry.Lines;
        }

        if (probe is not null) probe.WrapMisses++;
        entry.Lines = CountLines(text, style, width, honourBreaks, out entry.From, out entry.Below, atPlaces);
        entry.HasLines = true;
        return entry.Lines;
    }

    /// <summary>
    /// The number of lines <see cref="WordWrapLines"/> returns, without building them, and the
    /// widths over which the count is the same. Every comparison of a width against a measurement
    /// that the wrap makes, including the ones that decide where a word wider than the width is
    /// broken at its characters, narrows <paramref name="from"/> and <paramref name="below"/>:
    /// the wrap takes the same path at every width in [from, below), and so returns the same
    /// lines. This method follows <see cref="WrapLine"/> and <see cref="HardBreakWord"/> step for
    /// step, an empty word included, and takes the same measurements from the font in the same
    /// order.
    /// </summary>
    internal static int CountLines(
        string text, TextStyle style, double maxWidth, bool honourBreaks,
        out double from, out double below) =>
        CountLines(text, style, maxWidth, honourBreaks, out from, out below, atPlaces: false);

    // The count, with a word wider than the line cut after a place when atPlaces is set.
    internal static int CountLines(
        string text, TextStyle style, double maxWidth, bool honourBreaks,
        out double from, out double below, bool atPlaces)
    {
        from = double.NegativeInfinity;
        below = double.PositiveInfinity;
        if (string.IsNullOrEmpty(text)) return 1;

        var total = 0;
        foreach (var line in CellLines(text, honourBreaks))
            total += CountLine(line, style, maxWidth, ref from, ref below, atPlaces);
        return total;
    }

    private static int CountLine(
        string text, TextStyle style, double maxWidth, ref double from, ref double below, bool atPlaces)
    {
        if (string.IsNullOrEmpty(text)) return 1;

        var words = text.Split(' ');
        var spaceW = style.MeasureString(" ");

        // The length of the line under way, as WrapLine's buffer holds it: an empty word at the
        // start of a line leaves the buffer empty, so the next word starts a line again.
        var length = 0;
        var lineW = 0.0;
        var lines = 0;

        foreach (var word in words)
        {
            var ww = style.MeasureString(word);
            if (length > 0)
            {
                var joined = lineW + spaceW + ww;
                if (joined <= maxWidth)
                {
                    from = Math.Max(from, joined);
                    length += 1 + word.Length;
                    lineW += spaceW + ww;
                    continue;
                }

                below = Math.Min(below, joined);
                lines++;
                length = 0;
                lineW = 0.0;
            }

            // The start of a line. A word wider than the line is broken at its characters, which
            // adds its fragments and leaves no line under way.
            if (ww > maxWidth)
            {
                below = Math.Min(below, ww);
                lines += CountHardBreakFragments(word, style, maxWidth, ref from, ref below, atPlaces);
                continue;
            }
            from = Math.Max(from, ww);
            length = word.Length;
            lineW = ww;
        }
        if (length > 0) lines++;
        return lines == 0 ? 1 : lines;
    }

    /// <summary>
    /// The number of lines <see cref="HardBreakWord"/> adds for a word. A fragment is cut where
    /// the next character no longer fits, so each such comparison narrows the widths the count
    /// holds over, like the ones in <see cref="CountLine"/>.
    /// </summary>
    private static int CountHardBreakFragments(
        string word, TextStyle style, double maxWidth, ref double from, ref double below, bool atPlaces)
    {
        if (atPlaces)
        {
            using var measured = MeasureRunes(word, style);
            return measured.Lines(maxWidth, ref from, ref below, null);
        }

        var fragments = 0;
        var open = false;
        var fragmentW = 0.0;
        foreach (var rune in word.EnumerateRunes())
        {
            var charW = style.MeasureString(RuneString(rune));
            if (open)
            {
                var grown = fragmentW + charW;
                if (grown > maxWidth)
                {
                    below = Math.Min(below, grown);
                    fragments++;
                    fragmentW = 0.0;
                    open = false;
                }
                else
                {
                    from = Math.Max(from, grown);
                }
            }
            open = true;
            fragmentW += charW;
        }
        if (open) fragments++;
        return fragments;
    }

    // The text of a rune, taken from a table for the characters below U+0100 so that measuring a
    // long word one character at a time does not allocate a string per character.
    private static readonly string[] s_latin1Strings = BuildLatin1Strings();

    private static string[] BuildLatin1Strings()
    {
        var table = new string[256];
        for (var i = 0; i < table.Length; i++) table[i] = ((char)i).ToString();
        return table;
    }

    private static string RuneString(System.Text.Rune rune) =>
        rune.Value < s_latin1Strings.Length ? s_latin1Strings[rune.Value] : rune.ToString();

    /// <summary>
    /// True when the cell's line breaks are kept; false when the table lays the cell out unbroken.
    /// </summary>
    private bool HonoursBreaks(int row, int cell) => !_allUnbroken && _oneLine?.Contains((row, cell)) != true;

    /// <summary>
    /// True when some cell holds control white space and the table reads its breaks.
    /// </summary>
    private bool AnyControlSpaceKeepsItsBreaks(IReadOnlyList<Row> rows)
    {
        for (var r = 0; r < rows.Count; r++)
        {
            var cells = rows[r].Cells;
            for (var c = 0; c < cells.Count; c++)
                if (HonoursBreaks(r, c) && LayoutText.HasControlSpace(cells[c].LaidOutContent)) return true;
        }
        return false;
    }

    /// <summary>The set of every cell, for a table that lays out every cell unbroken.</summary>
    private sealed class EveryCell : IReadOnlySet<(int Row, int Cell)>
    {
        public static readonly EveryCell Instance = new();

        public int Count => throw new NotSupportedException();
        public bool Contains((int Row, int Cell) item) => true;
        public bool IsProperSubsetOf(IEnumerable<(int Row, int Cell)> other) => throw new NotSupportedException();
        public bool IsProperSupersetOf(IEnumerable<(int Row, int Cell)> other) => throw new NotSupportedException();
        public bool IsSubsetOf(IEnumerable<(int Row, int Cell)> other) => throw new NotSupportedException();
        public bool IsSupersetOf(IEnumerable<(int Row, int Cell)> other) => throw new NotSupportedException();
        public bool Overlaps(IEnumerable<(int Row, int Cell)> other) => throw new NotSupportedException();
        public bool SetEquals(IEnumerable<(int Row, int Cell)> other) => throw new NotSupportedException();
        public IEnumerator<(int Row, int Cell)> GetEnumerator() => throw new NotSupportedException();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw new NotSupportedException();
    }

    private static bool AnyControlSpace(IReadOnlyList<Row> rows)
    {
        foreach (var row in rows)
            foreach (var cell in row.Cells)
                if (LayoutText.HasControlSpace(cell.LaidOutContent)) return true;
        return false;
    }

    // ── Cells that read their breaks as spaces ──

    /// <summary>
    /// The cells to lay out unbroken in the next pass, or null when there are none that are not
    /// already laid out unbroken. Which cells, and why, <see cref="Cell.Content"/> says. This
    /// method judges the header rows first and then each <see cref="Cell.RowSpan"/> group in
    /// order, and a group again after its own breaks are given up in fixed-width columns. A step
    /// that adds a cell in a header row, or in an automatically sized column, ends the pass,
    /// because every height has to be taken again before the next group is judged. The one
    /// exception is a step whose cells all lie in the group's own rows and leave every column
    /// width as it was, bit for bit: no other row measures differently then, so the group's rows
    /// are measured again and the next group is judged in the same pass. Each of the two header
    /// steps takes every cell it reaches at once, so the header ends at most two passes. When a
    /// pass finds nothing to change and a header or a group still has no room, the last step takes
    /// every cell in an automatically sized column that holds control white space.
    /// </summary>
    private HashSet<(int Row, int Cell)>? CellsToReadAsOneLine(
        LayoutBox[] fresh, TextStyle style, double areaWidth, TableMeasureCache cache)
    {
        var rows = _table.Rows;
        var header = Facts.HeaderRows;
        var lastHeaderRow = header.Count > 0 ? header[^1] + 1 : 0;
        var headerHeight = 0.0;
        foreach (var i in header) headerHeight += _rowHeights[i];

        HashSet<(int Row, int Cell)>? found = null;

        // The cells the step under way has added to found, in the order it added them.
        var step = new List<(int Row, int Cell)>();

        // The rows of the group being judged, and whether a cell was added that another group's
        // height can depend on: one in a row outside the group, which is a header row, or one in an
        // automatically sized column, whose width every row that has a cell in an automatic column
        // can follow. A cell added in a row of the group and in fixed-width columns only changes
        // that group's rows, so the groups after it are judged on the heights already taken.
        var own = (First: -1, Last: -1);
        var shared = false;

        // Whether a cell was added in a row outside the group, which changes that row's height
        // whatever the columns do.
        var outside = false;

        // True when the cells found so far, read unbroken, leave every column the width it has.
        // Then no row outside the group measures differently, so a step that stayed in the group's
        // rows does not end the pass: going on judges the next group on the heights a new pass
        // would start from. The widths are compared bit for bit, because a width that moved by
        // one unit in the last place can move a line break.
        bool ColumnWidthsHold()
        {
            if (outside) return false;

            // The widths the table would have with the cells of this step read unbroken. Each
            // column's minimum and maximum is the greatest of what its cells contribute, and a
            // cell read unbroken contributes at least what it did, so the step raises them to the
            // greater of the two and nothing else needs to be measured. When a cell would
            // contribute less, the table is measured again from scratch.
            var widths = WidthsWithStep(step);
            if (widths is null)
            {
                if (TableMeasureProbe.Current is { } again) again.WidthsMeasuredAgain++;
                widths = WidthsMeasuredAgain();
            }
            else if (TableMeasureProbe.Current is { } raised)
            {
                raised.WidthsRaised++;
                if (raised.Verify)
                {
                    var fresh = WidthsMeasuredAgain();
                    for (var i = 0; i < fresh.Length; i++)
                        if (fresh.Length != widths.Length || BitConverter.DoubleToInt64Bits(fresh[i]) != BitConverter.DoubleToInt64Bits(widths[i]))
                            throw new InvalidOperationException("Column widths raised by a step differ from the table measured again.");
                }
            }
            if (widths.Length != _colWidths.Length) return false;
            for (var i = 0; i < _colWidths.Length; i++)
                if (BitConverter.DoubleToInt64Bits(widths[i]) != BitConverter.DoubleToInt64Bits(_colWidths[i]))
                    return false;
            if (TableMeasureProbe.Current is { } probe) probe.StepsKeptPassGoing++;
            return true;
        }

        // The column widths with every cell of the pass so far read unbroken, measuring the whole
        // table. The step's cells are in neither _oneLine nor the measurements until the step is
        // taken, so they come from the set found.
        double[] WidthsMeasuredAgain()
        {
            var trial = new HashSet<(int Row, int Cell)>(_oneLine ?? []);
            trial.UnionWith(found!);
            var grid = new TableGridResolver { OneLineCells = trial, Cache = cache };
            grid.Resolve(_table, areaWidth);
            _content = grid.ContentUsed;
            return grid.ColWidths;
        }

        // The column widths with the cells of the step read unbroken, taken from the content widths
        // kept for the pass, or null when a cell would contribute less than it did.
        double[]? WidthsWithStep(List<(int Row, int Cell)> cells)
        {
            if (_content is not { } content) return null;
            foreach (var (r, c) in cells)
                if (!RaiseContentWidths(content, r, c, cache))
                    return null;

            var grid = new TableGridResolver { Content = content };
            grid.Resolve(_table, areaWidth);
            return grid.ColWidths;
        }

        void Note(int r, int c, int col, int span)
        {
            step.Add((r, c));
            if (r < own.First || r > own.Last) { shared = true; outside = true; return; }
            for (var k = 0; k < span && col + k < _colWidths.Length; k++)
                if (IsAutoColumn(col + k)) { shared = true; return; }
        }

        // True when a cell was added that the table did not already lay out unbroken. The cells of
        // rows first to last that hold a line break qualify.
        bool CollectBreaks(int first, int last)
        {
            var added = false;
            for (var r = first; r <= last && r < rows.Count; r++)
            {
                var cells = rows[r].Cells;
                var col = 0;
                for (var c = 0; c < cells.Count; c++)
                {
                    var span = cells[c].ColSpan;
                    if (HonoursBreaks(r, c) && LayoutText.HasLineBreak(cells[c].LaidOutContent) && (found ??= []).Add((r, c)))
                    {
                        added = true;
                        Note(r, c, col, span);
                    }
                    col += span;
                }
            }
            return added;
        }

        // The cells that hold any control white space, in rows first to last or in the header rows,
        // or in an automatically sized column that one of those cells is in.
        bool CollectControlSpace(int first, int last)
        {
            var reach = new bool[_colWidths.Length];
            void Reach(int from, int to)
            {
                for (var r = from; r <= to && r < rows.Count; r++)
                {
                    var col = 0;
                    foreach (var cell in rows[r].Cells)
                    {
                        for (var k = 0; k < cell.ColSpan && col + k < reach.Length; k++) reach[col + k] = true;
                        col += cell.ColSpan;
                        if (col >= reach.Length) break;
                    }
                }
            }
            Reach(first, last);
            if (header.Count > 0) Reach(0, header[^1]);

            var added = false;
            for (var r = 0; r < rows.Count; r++)
            {
                var inside = (r >= first && r <= last) || (header.Count > 0 && r <= header[^1]);
                var cells = rows[r].Cells;
                var col = 0;
                for (var c = 0; c < cells.Count && col < reach.Length; c++)
                {
                    var span = cells[c].ColSpan;
                    if (HonoursBreaks(r, c) && LayoutText.HasControlSpace(cells[c].LaidOutContent) && (inside || SharesAutoColumn(col, span, reach))
                        && (found ??= []).Add((r, c)))
                    {
                        added = true;
                        Note(r, c, col, span);
                    }
                    col += span;
                }
            }
            return added;
        }

        // True when a header or a group has no room and the steps above could take nothing more
        // from it. It is read only when the pass finds nothing else to change.
        var exhausted = false;

        // The header rows have no room when they do not fit a page, and when they leave a row below
        // them no room for one line of one of its cells.
        if (header.Count > 0 && (!FitsFresh(fresh, 0, headerHeight) || LeavesNoRoomForALine(fresh, headerHeight, lastHeaderRow, style)))
        {
            if (CollectBreaks(0, header[^1]) || CollectControlSpace(0, header[^1])) return found;
            exhausted = true;
        }

        foreach (var (first, last) in SpanGroups(lastHeaderRow))
        {
            // A group is judged again after its own breaks are given up, on its rows' new heights:
            // the steps after that one read them. The last step takes every cell it can reach in
            // one go, so judging the group again after it would find nothing more to take.
            while (true)
            {
                var height = 0.0;
                for (var i = first; i <= last; i++) height += _rowHeights[i];
                if (FitsFresh(fresh, headerHeight, height)) break;

                // A step that adds a cell the other groups' heights can depend on ends the pass,
                // because the next group would be judged by heights that the step changes, a
                // column's width among them, unless the widths come out as they were and the step
                // stays in this group's rows (ColumnWidthsHold). The header steps below end it too.
                // A step that stays in this group's rows and in fixed-width columns changes no
                // other group's height, so the next group is judged in the same pass.
                own = (first, last);
                shared = false;
                outside = false;
                step.Clear();
                if (CollectBreaks(first, last))
                {
                    if (shared && !ColumnWidthsHold()) return found;

                    // Only this group's rows are measured again, in the columns they have.
                    (_oneLine ??= []).UnionWith(found!);
                    for (var r = first; r <= last; r++) _rowHeights[r] = MeasureRow(r, style);
                    continue;
                }
                own = (-1, -1);
                if (header.Count > 0 && CollectBreaks(0, header[^1])) return found;
                own = (first, last);
                shared = false;
                outside = false;
                step.Clear();
                if (CollectControlSpace(first, last) && shared)
                {
                    // The last step takes every cell it can reach, so the group is not judged
                    // again after it; the cells are applied here when the pass goes on.
                    if (ColumnWidthsHold())
                    {
                        (_oneLine ??= []).UnionWith(found!);
                        for (var r = first; r <= last; r++) _rowHeights[r] = MeasureRow(r, style);
                    }
                    else
                    {
                        return found;
                    }
                }
                exhausted = true;
                break;
            }
        }

        // The widths of the columns that are not fixed follow from every cell in an automatically
        // sized column, whichever row it is in, and the columns that are fixed are scaled by what
        // those leave. When a header or a group still has no room, a cell in a row of no group
        // that is reached can be what made the columns too narrow: the widest line of it is
        // narrower than its whole text, so reading its breaks leaves less to share out than 2.3.3
        // measured. The last step reads every such cell unbroken (see Cell.Content), which gives
        // the widths 2.3.3 measured, and the heights it measured for each header or group that
        // still has no room. A group that fits keeps its breaks, so it can be taller than that.
        return found ?? (exhausted ? CollectAutoColumnControlSpace() : null);
    }

    /// <summary>
    /// Raises the per-column content widths by what cell <paramref name="c"/> of row
    /// <paramref name="r"/> contributes when it is read unbroken, as
    /// <see cref="TableGridResolver"/> would take it, and returns false, leaving the widths
    /// unusable, when the cell contributes less to some column than it did read as it is. A
    /// column's width is the greatest contribution of its cells, so a contribution that does not
    /// fall leaves that greatest equal to the one a measurement of the whole table finds, bit for
    /// bit, and one that is not a number is left to that measurement.
    /// </summary>
    private bool RaiseContentWidths((double[] MinW, double[] MaxW) content, int r, int c, TableMeasureCache cache)
    {
        var cells = _table.Rows[r].Cells;
        var cols = content.MinW.Length;
        var col = 0;
        for (var k = 0; k < c; k++) col += cells[k].ColSpan;
        if (col >= cols) return true;

        var cell = cells[c];
        ref var before = ref cache.Of(r, c, cells.Count, honourBreaks: true);
        if (!before.HasWidths) return false;

        ref var after = ref cache.Of(r, c, cells.Count, honourBreaks: false);
        if (!after.HasWidths)
        {
            var style = cell.Style ?? _table.DefaultCellStyle ?? TextStyle.Default;
            (after.LongestWord, after.WidestLine) = TableGridResolver.MeasureCell(cell, style, honourBreaks: false);
            after.HasWidths = true;
            if (TableMeasureProbe.Current is { } miss) miss.WidthMisses++;
        }

        var share = cell.ColSpan;
        var padding = cell.Padding.Horizontal;
        var minBefore = (before.LongestWord / share) + padding;
        var minAfter = (after.LongestWord / share) + padding;
        var maxBefore = (before.WidestLine + padding) / share;
        var maxAfter = (after.WidestLine + padding) / share;
        if (!(minAfter >= minBefore) || !(maxAfter >= maxBefore)) return false;

        for (var s = 0; s < share && col + s < cols; s++)
        {
            content.MinW[col + s] = Math.Max(content.MinW[col + s], minAfter);
            content.MaxW[col + s] = Math.Max(content.MaxW[col + s], maxAfter);
        }
        return true;
    }

    /// <summary>
    /// Every cell that holds control white space and has a column that is sized automatically
    /// among those it spans, and is not laid out unbroken yet, or null when there is none. The
    /// widths of the columns come out of the cells of these columns alone, so with these cells
    /// unbroken, and those of the rows that have no room, every column is as wide as it was when
    /// every cell was measured as one line.
    /// </summary>
    private HashSet<(int Row, int Cell)>? CollectAutoColumnControlSpace()
    {
        var rows = _table.Rows;
        HashSet<(int Row, int Cell)>? found = null;
        for (var r = 0; r < rows.Count; r++)
        {
            var cells = rows[r].Cells;
            var col = 0;
            for (var c = 0; c < cells.Count && col < _colWidths.Length; c++)
            {
                var span = cells[c].ColSpan;
                if (HonoursBreaks(r, c) && LayoutText.HasControlSpace(cells[c].LaidOutContent) && TouchesAutoColumn(col, span))
                    (found ??= []).Add((r, c));
                col += span;
            }
        }
        return found;
    }

    /// <summary>
    /// True when a column that a cell at <paramref name="col"/> for <paramref name="span"/>
    /// columns is in is sized automatically.
    /// </summary>
    private bool TouchesAutoColumn(int col, int span)
    {
        for (var k = 0; k < span && col + k < _colWidths.Length; k++)
            if (IsAutoColumn(col + k)) return true;
        return false;
    }

    /// <summary>
    /// True when a column of <paramref name="reach"/> that a cell at <paramref name="col"/> for
    /// <paramref name="span"/> columns is in is automatically sized and is one that a relieved row
    /// reaches.
    /// </summary>
    private bool SharesAutoColumn(int col, int span, bool[] reach)
    {
        for (var k = 0; k < span && col + k < reach.Length; k++)
            if (reach[col + k] && IsAutoColumn(col + k)) return true;
        return false;
    }

    /// <summary>True when column <paramref name="i"/> takes its width from its content.</summary>
    private bool IsAutoColumn(int i)
    {
        var widths = _table.ColWidths;
        if (widths.Count == 0 || i >= widths.Count) return true;
        return !double.IsFinite(widths[i]) || widths[i] <= 0;
    }

    /// <summary>
    /// True when a row from <paramref name="firstDataRow"/> on has a cell that cannot hold one line
    /// under the header rows.
    /// </summary>
    private bool LeavesNoRoomForALine(LayoutBox[] fresh, double headerHeight, int firstDataRow, TextStyle style)
    {
        for (var r = firstDataRow; r < _table.Rows.Count; r++)
            if (CellBeyondProgress(r, fresh, headerHeight, style) is not null) return true;
        return false;
    }

    /// <summary>
    /// The runs of rows that the layout keeps whole, which the decision judges one at a time: the
    /// runs of rows held together by <see cref="Cell.RowSpan"/> declarations in the data rows,
    /// merged where one reaches into another, and each data row that lies under a span declared in
    /// a header row. The same runs as <see cref="TableRowFacts.BlockedAfter"/> never splits, found in
    /// one pass over the rows, in order.
    /// </summary>
    /// <remarks>
    /// A span declared in a header row holds the data rows under it together as far as the cut is
    /// concerned (<see cref="InSpanGroup"/>), but the layout may still end a page between them, so
    /// each of those rows is judged alone: a run of them is not a group, and counting one as a
    /// group made rows that fit a page on their own give up their breaks.
    /// </remarks>
    private List<(int First, int Last)> SpanGroups(int firstDataRow)
    {
        var rows = _table.Rows;
        var groups = new List<(int First, int Last)>();
        var headerReach = -1;
        for (var q = 0; q < rows.Count; q++)
        {
            var reach = 1;
            var qCells = rows[q].Cells;
            for (var k = 0; k < qCells.Count; k++) reach = Math.Max(reach, qCells[k].RowSpan);
            if (reach <= 1) continue;

            var end = (int)Math.Min((long)q + reach - 1, rows.Count - 1);
            if (q < firstDataRow)
            {
                headerReach = Math.Max(headerReach, end);
                continue;
            }

            if (groups.Count > 0 && q <= groups[^1].Last)
                groups[^1] = (groups[^1].First, Math.Max(groups[^1].Last, end));
            else
                groups.Add((q, end));
        }

        if (headerReach < firstDataRow) return groups;

        // The data rows under a header span that no group holds, each alone, in order with the
        // rest.
        var all = new List<(int First, int Last)>(groups.Count + headerReach - firstDataRow + 1);
        var next = 0;
        for (var r = firstDataRow; r <= headerReach; r++)
        {
            while (next < groups.Count && groups[next].Last < r) all.Add(groups[next++]);
            if (next < groups.Count && groups[next].First <= r)
            {
                r = groups[next].Last;
                continue;
            }
            all.Add((r, r));
        }
        while (next < groups.Count) all.Add(groups[next++]);
        return all;
    }

    // ── Cutting a row between its lines ──

    /// <summary>What a layout call knows about the page a refused row would have to fit.</summary>
    private readonly record struct RefusalContext(
        LayoutBox[]? Fresh, List<int> HeaderRows, double HeaderHeight, int LastHeaderRow);

    /// <summary>
    /// The two boxes a fresh page can offer this table, or null when the caller did not say. The
    /// document offers the content area to the retry. At a page top it offers the taller of the
    /// content area and the area from the top of the content area to its bottom, which can differ
    /// from it by a rounding step. This method builds both heights, so either one is covered.
    /// </summary>
    private LayoutBox[]? FreshBoxes(LayoutContext context)
    {
        if (context.FreshPageArea is not { } page) return null;
        var pageTop = new LayoutBox(page.X, page.Y, page.Width, page.Bottom - page.Y);
        return [page.Deflate(_table.Margins), pageTop.Deflate(_table.Margins)];
    }

    /// <summary>True when a block of <paramref name="height"/> fits a fresh box.</summary>
    private static bool FitsFresh(LayoutBox[] fresh, double headerHeight, double height)
    {
        foreach (var box in fresh)
            if (!(box.Y + headerHeight + height > box.Bottom + 0.001))
                return true;
        return false;
    }

    /// <summary>
    /// An upper bound on the page continuations that laying the table out from
    /// <c>_rowHeights</c> and <c>_colWidths</c> takes, over every page.
    /// </summary>
    /// <remarks>
    /// A continuation is a layout call that answers Partial, or Nothing and is retried on the next
    /// page. Every Partial takes at least one row, or at least one line of a row cut between its
    /// lines, so the Partials number at most the units less one, where a row is one unit unless
    /// it fits neither fresh box, when it is cut and counts a unit for each of its lines. A
    /// Nothing is followed by a call that makes progress, which is a Partial or the last call, so
    /// the Nothings number at most the Partials and one. Together at most twice the units less
    /// one.
    /// <para>When no row is cut, each page but the first is filled until the next row, or run of
    /// rows that is never split, does not fit, so two pieces in a row are taller together than
    /// what a page leaves under the header rows. Over the pieces after the first that gives at
    /// most <c>2H / A</c> pieces more than one, where <c>H</c> is the height of all the rows and
    /// <c>A</c> what the smaller fresh box leaves under the header, so at most
    /// <c>3 + 4H / A</c> continuations. A table of many short rows takes far fewer than its
    /// units.</para>
    /// </remarks>
    private long ContinuationBoundOf(LayoutBox[] fresh)
    {
        var rows = _table.Rows;
        var header = Facts.HeaderRows;
        var headerHeight = 0.0;
        foreach (var i in header) headerHeight += _rowHeights[i];
        var style = _table.DefaultCellStyle ?? TextStyle.Default;

        var units = 0L;
        var height = 0.0;
        var cutAny = false;
        for (var r = Math.Max(_startRow, header.Count > 0 ? header[^1] + 1 : 0); r < rows.Count; r++)
        {
            if (FitsFresh(fresh, headerHeight, _rowHeights[r]))
            {
                units++;
                height += _rowHeights[r];
                continue;
            }

            cutAny = true;
            var lines = 0L;
            var cells = rows[r].Cells;
            var col = 0;
            for (var c = 0; c < cells.Count && col < _colWidths.Length; c++)
            {
                var cell = cells[c];
                var innerW = ColSpanWidth(col, cell.ColSpan) - cell.Padding.Horizontal;
                lines += CellLineCount(cell, cell.Style ?? style, Math.Max(1, innerW), HonoursBreaks(r, c), _atPlaces);
                col += cell.ColSpan;
            }
            units += Math.Max(1, lines);
        }

        var bound = (2 * units) - 1;
        if (!cutAny)
        {
            var room = Math.Min(fresh[0].Bottom - fresh[0].Y, fresh[1].Bottom - fresh[1].Y) - headerHeight - 0.001;
            if (room > 0 && double.IsFinite(height))
            {
                var byHeight = Math.Ceiling(3 + (4 * height / room));
                if (byHeight < bound) bound = (long)byHeight;
            }
        }
        return bound;
    }

    /// <summary>
    /// True when laying the table out from <c>_rowHeights</c> and <c>_colWidths</c>, page after
    /// page, ends with a page that answers <see cref="LayoutResult.Outcome.Nothing"/> from the top
    /// of a fresh page, which the save refuses with the too-tall exception.
    /// </summary>
    /// <remarks>
    /// The layout answers Nothing where no row fits the page it is given and the first row cannot
    /// be cut. It is given a fresh page after every break, and a break falls only where
    /// <see cref="TableRowFacts.BlockedAfter"/> allows one, so the layout is refused exactly when a
    /// run of rows it never breaks inside does not fit a page under the header rows, and the run
    /// is not a single row that can be cut between its lines. Header rows that do not fit a page
    /// leave every run without room and are the same case. Fitting is the fit loop's own test,
    /// row by row on the running height, on each of the two boxes a fresh page can offer.
    /// </remarks>
    private bool RefusedOnAFreshPage(LayoutBox[] fresh, TextStyle style)
    {
        var rows = _table.Rows;
        var header = Facts.HeaderRows;
        var lastHeaderRow = header.Count > 0 ? header[^1] + 1 : 0;
        var headerHeight = 0.0;
        foreach (var i in header) headerHeight += _rowHeights[i];

        var first = Math.Max(_startRow, lastHeaderRow);
        if (first >= rows.Count) return false;

        var blocked = Facts.BlockedAfter;
        var ctx = new RefusalContext(fresh, header, headerHeight, lastHeaderRow);
        for (var s = first; s < rows.Count;)
        {
            var last = s;
            while (blocked.Contains(last)) last++;
            if (!RunFitsFresh(fresh, headerHeight, s, last) && (last != s || !CanCut(s, ctx, style)))
                return true;
            s = last + 1;
        }
        return false;
    }

    /// <summary>
    /// True when rows <paramref name="first"/> to <paramref name="last"/>, taken one after the
    /// other under the header rows, fit one of the fresh boxes by the fit loop's own arithmetic.
    /// </summary>
    private bool RunFitsFresh(LayoutBox[] fresh, double headerHeight, int first, int last)
    {
        foreach (var box in fresh)
        {
            var run = headerHeight;
            var fits = true;
            for (var r = first; r <= last && fits; r++)
            {
                fits = !(box.Y + run + _rowHeights[r] > box.Bottom + 0.001);
                run += _rowHeights[r];
            }
            if (fits) return true;
        }
        return false;
    }

    /// <summary>
    /// True when row <paramref name="r"/>, which did not fit the area, can be cut between its
    /// lines: the caller supplied the fresh boxes, the row would fit neither of them whole, nothing
    /// forbids cutting it, and every cell of it holds a line on a fresh page.
    /// </summary>
    private bool CanCut(int r, RefusalContext ctx, TextStyle style)
    {
        if (ctx.Fresh is not { } fresh) return false;
        if (FitsFresh(fresh, ctx.HeaderHeight, _rowHeights[r])) return false;
        if (ctx.HeaderRows.Contains(r)) return false;
        if (InSpanGroup(r)) return false;
        return CellBeyondProgress(r, fresh, ctx.HeaderHeight, style) is null;
    }

    /// <summary>
    /// True when row <paramref name="r"/> declares a <see cref="Cell.RowSpan"/> above one, or lies
    /// under one declared by an earlier row, header rows included.
    /// </summary>
    private bool InSpanGroup(int r) => Facts.InSpanGroup(r);

    /// <summary>
    /// The first cell of row <paramref name="r"/> that cannot hold one line, with its padding, in a
    /// fresh box under the header rows, or null when every cell can. Such a cell would make no
    /// progress however many pages the row was given.
    /// </summary>
    private (int Cell, double Needed, double Available)? CellBeyondProgress(
        int r, LayoutBox[] fresh, double headerHeight, TextStyle style)
    {
        var cells = _table.Rows[r].Cells;
        var col = 0;
        for (var c = 0; c < cells.Count; c++)
        {
            if (col >= _colWidths.Length) break;
            var cell = cells[c];
            var cs = cell.Style ?? style;
            var needed = 1 * LeadingOf(cell, cs) + cell.Padding.Vertical;
            foreach (var box in fresh)
                if (box.Y + headerHeight + needed > box.Bottom + 0.001)
                    return (c, needed, Math.Min(fresh[0].Bottom, fresh[1].Bottom) - fresh[0].Y - headerHeight);
            col += cell.ColSpan;
        }
        return null;
    }

    // The lines a cell of a cut row was wrapped into. A cell added after the row was wrapped has
    // none, and drawing the page without it would drop it, so the save is refused.
    private static List<string> SliceLines(RowSlice slice, int row, int cell)
    {
        var wrapped = slice.Source.Cells.Length;
        if (cell < wrapped) return slice.Source.Cells[cell] ?? [];

        throw new InvalidOperationException(string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"Table row {row} had {wrapped} cell(s) when it was cut between its lines, and cell {cell} " +
            $"was added to it before that page was drawn. The page has no lines for the added cell, so " +
            $"it would be left out of the file. Add every cell before the row is laid out, then save a " +
            $"new Document."));
    }

    /// <summary>
    /// Wraps every cell of a row once, at the widths the grid gave it. The lines are what a cut row
    /// is drawn from, on every page it spans.
    /// </summary>
    private RowLines WrapRow(Row row, int rowIndex, double width, TextStyle style)
    {
        var cells = new List<string>?[row.Cells.Count];
        var col = 0;
        for (var c = 0; c < row.Cells.Count; c++)
        {
            if (col >= _colWidths.Length) break;
            var cell = row.Cells[c];
            var cs = cell.Style ?? style;
            var innerW = ColSpanWidth(col, cell.ColSpan) - cell.Padding.Horizontal;
            cells[c] = WrapCell(cell, cs, Math.Max(1, innerW), HonoursBreaks(rowIndex, c), _atPlaces);
            col += cell.ColSpan;
        }
        return new RowLines(rowIndex, width, cells);
    }

    /// <summary>
    /// Takes from each cell of the row, starting at the line given for it, the most lines whose
    /// height with the cell's padding fits between <paramref name="top"/> and
    /// <paramref name="bottom"/>, by the same test the fit loop applies to a whole row.
    /// </summary>
    private static RowSlice CutRow(Row row, RowLines lines, int[] from, double top, double bottom, TextStyle style)
    {
        var count = new int[lines.Cells.Length];
        var height = 0.0;
        var complete = true;
        for (var c = 0; c < lines.Cells.Length; c++)
        {
            if (lines.Cells[c] is not { } cellLines) continue;
            var cell = row.Cells[c];
            var cs = cell.Style ?? style;
            var remaining = cellLines.Count - from[c];
            var leading = LeadingOf(cell, cs);
            var n = LinesThatFit(top, bottom, leading, cell.Padding.Vertical, remaining);
            count[c] = n;
            if (n < remaining) complete = false;
            if (n > 0) height = Math.Max(height, n * leading + cell.Padding.Vertical);
        }
        return new RowSlice(lines, from, count, height, complete);
    }

    /// <summary>
    /// The largest number of lines, up to <paramref name="remaining"/>, for which
    /// <c>top + (n * leading + padding) &gt; bottom + 0.001</c> is false: the fit loop's test for a
    /// whole row, so a cut and a fit agree on a block sitting exactly on the boundary.
    /// </summary>
    private static int LinesThatFit(double top, double bottom, double leading, double padding, int remaining)
    {
        if (remaining <= 0) return 0;
        bool Fits(int n) => !(top + (n * leading + padding) > bottom + 0.001);

        // A leading that is not positive makes a taller block no taller, so all of it fits or none.
        if (!(leading > 0)) return Fits(remaining) ? remaining : 0;

        var estimate = Math.Floor((bottom + 0.001 - top - padding) / leading);
        var n = double.IsNaN(estimate) ? 0 : (int)Math.Clamp(estimate, 0, remaining);
        while (n > 0 && !Fits(n)) n--;
        while (n < remaining && Fits(n + 1)) n++;
        return n;
    }

    // ── Refusals ──

    /// <summary>
    /// <see cref="LayoutResult.Nothing()"/>, with the reason when the content starting at
    /// <paramref name="row"/> could not be placed on a fresh page either.
    /// </summary>
    private LayoutResult NothingFor(int row, RefusalContext ctx, TextStyle style, bool spanGroups = true)
    {
        var reason = RefusalReason(row, ctx, style, spanGroups);
        if (_captionReserve > 0)
        {
            // The caption took part of the page the rows needed, which the reason above, worked out
            // for a page without it, does not say.
            var share = $"The table's caption and its gap take {CaptionPt(_captionReserve)} of the content height, " +
                "and the rows that stay with the caption do not fit what is left.";
            reason = reason is null ? share : reason + " " + share;
        }

        return reason is not null ? LayoutResult.Nothing(reason) : LayoutResult.Nothing();
    }

    /// <summary>
    /// Why the content starting at data row <paramref name="r"/> cannot be placed on a page of its
    /// own, or null when a fresh page holds it, or the caller did not supply the fresh boxes.
    /// </summary>
    private string? RefusalReason(int r, RefusalContext ctx, TextStyle style, bool spanGroups)
    {
        if (ctx.Fresh is not { } fresh || r >= _table.Rows.Count) return null;
        var smallest = fresh[0].Bottom <= fresh[1].Bottom ? fresh[0] : fresh[1];
        var pageHeight = smallest.Bottom - smallest.Y;

        if (ctx.HeaderRows.Count > 0 && !FitsFresh(fresh, 0, ctx.HeaderHeight))
        {
            return $"The repeated header ({RowRange(ctx.HeaderRows[0], ctx.HeaderRows[^1])}) is {Pt(ctx.HeaderHeight)} tall, " +
                $"but a page leaves {Pt(pageHeight)} for the table. Header rows repeat on every page and are never split.";
        }

        var below = ctx.HeaderRows.Count > 0 ? $" under the {Pt(ctx.HeaderHeight)} of repeated header rows" : "";

        if (spanGroups && InSpanGroup(r))
        {
            var (first, last) = SpanGroupOf(r, ctx.LastHeaderRow);
            var groupHeight = 0.0;
            for (var i = first; i <= last; i++) groupHeight += _rowHeights[i];
            if (FitsFresh(fresh, ctx.HeaderHeight, groupHeight)) return null;
            var leaves = Pt(pageHeight - ctx.HeaderHeight);
            return first == last
                ? $"Table row {first} takes part in a RowSpan, so it is never split between pages. " +
                  $"It is {Pt(groupHeight)} tall, but a page leaves {leaves}{below}."
                : $"Table rows {first} to {last} are joined by a RowSpan, so they are never split between pages. " +
                  $"Together they are {Pt(groupHeight)} tall, but a page leaves {leaves}{below}.";
        }

        if (FitsFresh(fresh, ctx.HeaderHeight, _rowHeights[r])) return null;

        if (CellBeyondProgress(r, fresh, ctx.HeaderHeight, style) is { } stuck)
        {
            return $"Table row {r}, cell {stuck.Cell} needs {Pt(stuck.Needed)} for its vertical padding and one line, " +
                $"but a page leaves {Pt(stuck.Available)}{below}, so the row cannot be split between pages.";
        }

        return null;
    }

    private static string Pt(double points) =>
        points.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "pt";

    // The caption's gap can be any finite value, and "F1" prints a magnitude of 1e15 or more with
    // every digit (309 of them for double.MaxValue), so such a figure prints as the shortest
    // string that round-trips.
    private static string CaptionPt(double points) =>
        Math.Abs(points) >= 1e15
            ? points.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "pt"
            : Pt(points);

    private static string RowRange(int first, int last) =>
        first == last ? $"table row {first}" : $"table rows {first} to {last}";

    /// <summary>
    /// The data rows from the first to the last of the run of rows held together by RowSpan
    /// declarations that includes <paramref name="r"/>; the row alone when none holds it. A span
    /// declared in a header row starts the run at the first data row, because the header rows are
    /// counted separately.
    /// </summary>
    private (int First, int Last) SpanGroupOf(int r, int firstDataRow)
    {
        var rows = _table.Rows;
        var first = r;
        var last = r;
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var q = 0; q < rows.Count; q++)
            {
                var reach = 1;
                foreach (var cell in rows[q].Cells) reach = Math.Max(reach, cell.RowSpan);
                var end = (int)Math.Min((long)q + reach - 1, rows.Count - 1);
                if (reach <= 1 || end < first || q > last) continue;
                var start = Math.Max(q, firstDataRow);
                if (start < first) { first = start; changed = true; }
                if (end > last) { last = end; changed = true; }
            }
        }
        return (first, last);
    }

    private static string DroppedForRoom(long subject) => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"Table row {subject >> 32}, cell {subject & 0xFFFFFFFF} holds a tab, a line break or another control white-space character that is left out of what is drawn, because reading its line breaks, or its other control white space as spaces, would leave a row that cannot be cut no room on a page. The words it separated run together.");

    // The message for a cell the document gave up for the continuation limit. Removed in 3.0
    // (#688), with the twin that reports it.
    private static string DroppedForTheLimit(long subject) => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"Table row {subject >> 32}, cell {subject & 0xFFFFFFFF} holds a tab, a line break or another control white-space character that is left out of what is drawn, because reading the table's line breaks would take it more page continuations than one element may take. The words it separated run together.");

    /// <summary>Draws cell backgrounds, borders and text (repeating header rows) and builds the tagged Table struct tree when tagging is enabled.</summary>
    /// <remarks>
    /// See <see cref="IRenderer.Draw"/>.
    /// <para><b>In a tagged document a Table element that lies on one page carries a
    /// <see cref="PdfStructElem.BoundingBox"/>, and one that continues on another page carries
    /// none</b> (ISO 32000-1, Table 344). The box holds the cells drawn and the caption, without
    /// borders and backgrounds, made larger where a cell line's advance width, or the font bounding box
    /// of a cell or caption line above or below, reaches past them. The font bounding boxes are those of
    /// the style's font and of its <see cref="TextStyle.FallbackFonts"/> that draw the line. It is not
    /// set while a transform from <c>PdfCanvas.Concat</c> applies to the canvas.</para>
    /// <para><b>Some ink can pass the box.</b> Ink that leans past a line's advance width is not counted.
    /// Text in Symbol or ZapfDingbats measures 0 wide (#470), so only its start is. The width of a
    /// caption line is not counted, so a character wider than the table passes it.</para>
    /// <para><b>Calling this method before <see cref="Layout"/> draws nothing when the table has no
    /// repeatable header, and throws <see cref="IndexOutOfRangeException"/> when it has one.</b>
    /// A repeatable header is a leading run of header rows followed by a row that is not a header.
    /// A table with no header row, or whose every row is a header, has none, and no area was laid
    /// out for it to draw into.</para>
    /// <para><b>A link in a cell is registered here.</b> A string cell whose style sets
    /// <see cref="TextStyle.LinkUri"/> or <see cref="TextStyle.LinkAnchor"/> links each line it
    /// draws, and a cell built from runs links the runs whose style sets one. A string cell's link
    /// writes nothing through a <see cref="DrawContext"/> built with no page, and reports nothing.
    /// Without a PDF/UA-1 claim it also writes nothing for a rectangle that would be written with a
    /// value that is not finite, and reports nothing; under the claim that value is not dropped, and the
    /// draw or the save throws <see cref="ArgumentException"/>. A run's link throws
    /// <see cref="ArgumentNullException"/> without a page, as a paragraph's does. <b>Do not pass</b> a
    /// context with no page or a box that large; 3.0 refuses both. In a tagged PDF/UA-1 document a link
    /// that covers something inside its cell is a <c>Link</c> element in the cell's paragraph, with one
    /// annotation for each link on each page; <see cref="TextStyle.LinkUri"/> says which blank links are
    /// not.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// A run of a cell built from runs links, and this method is drawn through a
    /// <see cref="DrawContext"/> built with a null page; <c>ParamName</c> is <c>key</c>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// This method is called before <see cref="Layout"/> on a table with a repeatable header, that
    /// is, leading header rows followed by a row that is not a header; see
    /// <see cref="IRenderer.Draw"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A cell was added to a row that a page break cuts between its lines, after the lines were laid
    /// out and before the last page of the row was drawn, and the row has a free column for it. That
    /// page has no lines for the cell, so the save stops instead of leaving it out; see
    /// <see cref="Row.AddCell(Cell)"/>.
    /// <b>A cell's text colour with a non-finite channel, and a negative table border width, are
    /// refused here and not in <see cref="Layout"/>,</b> because each is checked where it is
    /// written; a table that is laid out and not drawn is not refused for either. See
    /// <see cref="Document"/>. A style of a cell or run sets <see cref="TextStyle.LinkAnchor"/>,
    /// and the layout in progress holds no element or run with that
    /// anchor; see <see cref="ParagraphRenderer.Draw"/>. Under a PDF/UA-1 claim, a link that covers
    /// something inside its cell and has no description (ISO 14289-1, 7.18.5) is refused: the link of a
    /// run whose text and <see cref="TextStyle.LinkUri"/> are both blank, where it also covers something
    /// on the page, or a link whose text and <see cref="TextStyle.LinkAnchor"/> are both blank. A cell style with
    /// <see cref="TextStyle.FallbackFonts"/> is refused here as it is there.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A cell background, the table's border colour or a coordinate written here is <c>NaN</c> or
    /// infinite, which <see cref="VellumPdf.Canvas.PdfCanvas"/> refuses (<c>ParamName</c> is null).
    /// A row background reaches here unchecked only if the row was put into the table some way
    /// other than <see cref="TableElement.Add(Row)"/>, which refuses such a channel. A
    /// <see cref="TextStyle.FallbackFonts"/> entry of a cell style that belongs to another document
    /// is refused too, with <c>ParamName</c> <c>FallbackFonts</c>.
    /// </exception>
    public void Draw(DrawContext ctx)
    {
        // Laid out by the twin, which holds what was decided. Removed in 3.0 (#688).
        if (_laidOutBy is { } twin)
        {
            twin.Draw(ctx);
            return;
        }

        DrawRows(ctx, null);
    }

    // The rows this page draws, in the order Draw draws them: the repeated header run, then the data
    // rows. With a sink and no context nothing is drawn: each cell reports the anchors of its runs
    // from the wrap Draw would use and the position Draw would put them at, so the destination and
    // the line cannot disagree (#719).
    private void DrawRows(DrawContext? ctx, PlacementSink? report)
    {
        // Layout already deflated context.Area by _table.Margins and stored the result in
        // _occupied; deflating again here took the table's own margin out of the box twice. The
        // vertical half was the one that lost content rather than merely shifting it: _occupied's
        // height is exactly the rows that fit, with no margin allowance baked in, so a second top
        // deflate ate into that height directly and past a margin equal to the row's own height
        // left nothing to draw.
        var area = _occupied;
        var style = _table.DefaultCellStyle ?? TextStyle.Default;
        var rows = _table.Rows;

        // Determine which rows to draw (headers + data rows starting at _startRow)
        var headerRowIndices = Facts.HeaderRows;
        var dataStartRow = Math.Max(_startRow, headerRowIndices.Count > 0 ? headerRowIndices[^1] + 1 : 0);

        // RowSpan occupancy: tracks which (row, col) slots are covered by a span from a prior row.
        // Key: (rowIndex, colIndex), Value: the cell + the Y position where the span started.
        var spanMap = new Dictionary<(int row, int col), (Cell cell, Row originRow, double startY, int remainingRows)>();

        // Tagged PDF: build the Table → TR → TH/TD → P hierarchy.
        PdfStructElem? tableElem = null;
        SplitTags? tableTags = null;
        SplitTableTags? shared = null;
        PdfStructElem? continued = null;
        if (ctx is { Tagged: true })
        {
            tableTags = SplitTags.For(_tags?.Table, ctx);
            shared = tableTags is null ? null : _tags;
            continued = tableTags?.Continued(ctx, null, _pieceNumber);
            tableElem = continued ?? new PdfStructElem("Table");
            // A piece drawn out of turn starts a Table of its own, which is read by itself.
            if (shared is not null && continued is null)
                (shared.Grid, shared.CutRow) = (new TableGridCheck(), null);
        }

        // What this piece draws, for the Table's BBox; null when no element is written.
        var extent = tableElem is not null ? new TableExtent() : null;

        // A caption placed before the rows is the first thing drawn, and the first child of Table.
        var captionBefore = _table.CaptionPlacement == CaptionPlacement.Before;
        if (ctx is not null && captionBefore)
            _caption?.Draw(ctx, tableElem);

        var rowY = area.Y;

        // Which rows this page draws, resolved before any of them is drawn. A RowSpan is measured
        // against this set rather than taken from the cell: on a continuation page the repeated
        // header run is followed by the split row, not by the row the header's span was declared
        // over, so a span declared there covers nothing that this page puts below it. See
        // EffectiveRowSpan. The data half repeats the stop test the loop below uses, so the two
        // agree by construction — including the accumulation itself, which adds one row height at a
        // time rather than summing them, because a sum starting from zero and a running total
        // starting from the area's own Y can differ in the last bits and so disagree about a row
        // sitting exactly on the boundary.
        var stamp = _table.RowStamp;
        var changed = _continuation && _stampAtStart is { } start && !start.Equals(stamp);
        HashSet<int>? authored = null;
        var drawnRows = new HashSet<int>(headerRowIndices);
        var probeY = rowY;
        foreach (var hi in headerRowIndices)
            probeY += _rowHeights[hi];
        for (var r = dataStartRow; r < rows.Count; r++)
        {
            if (probeY >= _occupied.Bottom - 0.001) break;
            drawnRows.Add(r);
            probeY += HeightOf(r);
            if (_tailSlice?.Row == r) break;
        }

        // The TR elements added to the table, each with the index of its row.
        var trRows = tableElem is not null ? new List<(PdfStructElem Tr, int Row)>() : null;

        // Draw the leading contiguous run of header rows; every later row, header-flagged or not,
        // is drawn by the data loop below. The TR is added to the tree only once DrawRow has
        // populated it: a row entirely covered by a span from an earlier row draws no cell of its
        // own, and a TR with no /K and no /Pg is a struct elem describing nothing.
        // A header cell's RowSpan stops before a cut row. A cut is never made inside a span, so only
        // a cell added while the row was continued reaches one, and it would move the row's cells.
        var headerSpans = (_headSlice ?? _tailSlice) is { } cut && headerRowIndices.Count > 0
            ? [.. drawnRows.Where(r => r != cut.Row)]
            : drawnRows;

        foreach (var hi in headerRowIndices)
        {
            var trElem = tableElem is not null ? new PdfStructElem("TR") : null;
            DrawRow(ctx!, rows[hi], hi, rowY, area.X, style, spanMap, trElem, headerSpans, report,
                fill: shared is not null,
                // A repeated header row loses the same cells on every page: listed on the first.
                // A cell added to a header row after the first page can be left without a column
                // here and on no page where the table is read again, so it is listed once.
                reportSurplus: !_continuation || changed, surplusOnce: _continuation, extent: extent);
            if (trElem is not null && trElem.Children.Count > 0)
            {
                tableElem!.AddChild(trElem);
                trRows!.Add((trElem, hi));
            }
            rowY += _rowHeights[hi];
        }

        // Then data rows. A row cut between its lines is drawn from its slice, and is the last row
        // drawn when the cut falls inside it, whatever the accumulated height says.
        for (var r = dataStartRow; r < rows.Count; r++)
        {
            if (rowY >= _occupied.Bottom - 0.001) break;
            // A cut row is one TR over its pages. A row resumed with no line drawn before, as at
            // another width, starts again with a TR of its own.
            CutRowElements? cutRow = null;
            var resumed = false;
            if (shared is not null && SliceOf(r) is not null)
            {
                resumed = continued is not null && shared.CutRow?.Row == r
                    && SliceOf(r)!.First.Any(first => first > 0);
                cutRow = resumed ? shared.CutRow : null;
            }

            var trElem = cutRow?.Tr ?? (tableElem is not null ? new PdfStructElem("TR") : null);
            if (cutRow is null && shared is not null && SliceOf(r) is not null)
                cutRow = shared.CutRow = new CutRowElements(r, trElem!);
            // A row that a page end leaves under a header cell's RowSpan is drawn in the columns that
            // are free on this page. Its TR keeps the columns the author gave its cells: an empty TD
            // stands where the header cell holds one (#877 is the drawing).
            var author = shared is not null && !resumed && SliceOf(r) is null && _startRow > headerRowIndices.Count
                ? shared.Author(rows, headerRowIndices.Count, stamp, r, _colWidths.Length)
                : null;
            if (author is not null) (authored ??= []).Add(r);
            DrawRow(ctx!, rows[r], r, rowY, area.X, style, spanMap, trElem, drawnRows, report,
                author: author, fill: shared is not null && !resumed, cutRow: cutRow,
                extent: extent);
            if (!resumed && trElem is not null && trElem.Children.Count > 0)
            {
                tableElem!.AddChild(trElem);
                trRows!.Add((trElem, r));
            }
            rowY += HeightOf(r);
            if (_tailSlice?.Row == r) break;
        }

        if (ctx is not null && !captionBefore)
            _caption?.Draw(ctx, tableElem);

        if (trRows is not null)
        {
            CountRowSpansInTrs(trRows);
            if (ctx!.Diagnostics is { Conformance: VellumPdf.Document.PdfConformance.PdfUA1 } sink)
                (shared?.Grid ?? new TableGridCheck()).Report(
                    sink, _table, trRows,
                    shared is null ? null : FilledUnderCutSpan(shared, trRows, headerRowIndices, dataStartRow, authored),
                    more: shared is not null && _more);
        }

        // Register the complete Table struct elem tree with the document.
        if (tableElem is not null)
        {
            SetBoundingBox(ctx!, tableElem, extent!, joined: continued is null ? null : tableTags);
            if (continued is null) ctx!.RegisterStructElemTree(tableElem);
            tableTags?.Drew(ctx!, null, tableElem, _pieceNumber);
        }
    }

    // The one place that decides a Table's BBox (#587). ISO 32000-1, Table 344 gives the attribute to
    // an element that lies on a single page. A piece that joins the element of an earlier one adds its
    // box to it where they are all on this page, and removes it where one is on another page (#285).
    private void SetBoundingBox(DrawContext ctx, PdfStructElem table, TableExtent extent, SplitTags? joined)
    {
        if (joined is not null && !joined.IsOnlyOn(ctx.Page!))
        {
            table.BoundingBox = null;
            return;
        }

        if (_caption is { } caption)
        {
            var (above, below) = caption.Overhang;
            var box = caption.Box;
            extent.Add(box.X, box.Y - above, box.X + box.Width, box.Bottom + below);
        }

        var drawn = extent.Box(ctx);
        if (joined is not null)
        {
            drawn = drawn is { } b && table.BoundingBox is { } a
                ? new VellumPdf.Document.PdfRectangle(
                    Math.Min(a.LlX, b.LlX), Math.Min(a.LlY, b.LlY), Math.Max(a.UrX, b.UrX), Math.Max(a.UrY, b.UrY))
                : null;
        }

        table.BoundingBox = drawn;
    }

    // The first repeated header row holding a RowSpan that covers the given data row of a later
    // page, or -1. The row is laid out without it here. A row that a span covers is never split, so
    // a later page under such a header starts below the first data row.
    private int CutHeaderOver(int row, int dataStartRow, IReadOnlyList<int> headerRows)
    {
        if (!_continuation || row < dataStartRow) return -1;

        foreach (var header in headerRows)
            foreach (var cell in _table.Rows[header].Cells)
                if (cell.RowSpan > 1 && (long)header + cell.RowSpan > row)
                    return header;
        return -1;
    }

    // The first row of this page that was given an empty TD while a cell's cut RowSpan covers it: the
    // grid is regular, and the row's cells can still stand under the wrong columns (#877). Only the
    // fill writes a TD with no kid in a row that is not cut. A header cell's span is cut by any later
    // page; a data cell's only when its last row overflows int, which leaves its rows unblocked.
    private (int Row, bool Header, bool Kept)? FilledUnderCutSpan(
        SplitTableTags shared, List<(PdfStructElem Tr, int Row)> trRows, IReadOnlyList<int> headerRows,
        int dataStartRow, HashSet<int>? authored)
    {
        foreach (var (tr, row) in trRows)
        {
            if (SliceOf(row) is not null || !tr.Children.Any(cell => cell.StructType == "TD" && cell.Children.Count == 0))
                continue;
            if (CutHeaderOver(row, dataStartRow, headerRows) is var header && header >= 0)
                return (header, true, authored?.Contains(row) == true);
            if (shared.OverflowingSpan(_table.Rows, headerRows.Count, _table.RowStamp) is var origin && origin >= 0
                && origin < dataStartRow && row >= dataStartRow && _continuation)
            {
                return (origin, false, false);
            }
        }

        return null;
    }

    /// <summary>
    /// Sets each cell's <see cref="PdfStructElem.TableRowSpan"/> to the number of TR elements among
    /// the rows it was drawn across. A row with no cell of its own has none, and ISO 32000-1 and
    /// ISO 32000-2, 14.8.5.7 count the rows of the table.
    /// </summary>
    private static void CountRowSpansInTrs(List<(PdfStructElem Tr, int Row)> trRows)
    {
        var withTr = new HashSet<int>();
        foreach (var (_, row) in trRows)
            withTr.Add(row);
        foreach (var (tr, row) in trRows)
        {
            foreach (var cell in tr.Children)
            {
                if (cell.TableRowSpan is not { } drawn) continue;
                var count = 0;
                for (var r = row; r < row + drawn; r++)
                    if (withTr.Contains(r)) count++;
                cell.TableRowSpan = count;
            }
        }
    }

    /// <summary>
    /// The slice of row <paramref name="r"/> this renderer draws, when the row is cut: the part it
    /// ends with when it is cut here, else the part it resumes with. Null for a row drawn whole.
    /// </summary>
    private RowSlice? SliceOf(int r) =>
        _tailSlice?.Row == r ? _tailSlice : _headSlice?.Row == r ? _headSlice : null;

    /// <summary>The height row <paramref name="r"/> takes on this page.</summary>
    private double HeightOf(int r) => SliceOf(r)?.Height ?? _rowHeights[r];

    private static PdfStructElem EmptyCell(int columns)
    {
        var cell = new PdfStructElem("TD");
        if (columns > 1) cell.TableColSpan = columns;
        return cell;
    }

    private void DrawRow(DrawContext ctx, Row row, int rowIdx, double rowY, double startX,
        TextStyle style,
        Dictionary<(int row, int col), (Cell cell, Row originRow, double startY, int remainingRows)> spanMap,
        PdfStructElem? trElem, HashSet<int> drawnRows, PlacementSink? report = null,
        bool reportSurplus = true, bool surplusOnce = false, bool fill = false, CutRowElements? cutRow = null,
        AuthorRow? author = null, TableExtent? extent = null)
    {
        var x = startX;
        var col = 0;

        // Advance x past any columns that are occupied by row-spanning cells from prior rows.
        // We iterate columns the same way as the source row's cells, but skip occupied slots.
        var cellIdx = 0;
        var cells = row.Cells;
        var gap = 0;

        // Build a column-x map for this row to resolve span-origin x positions.
        var colXPositions = new double[_colWidths.Length + 1];
        colXPositions[0] = startX;
        for (var i = 0; i < _colWidths.Length; i++)
            colXPositions[i + 1] = colXPositions[i] + _colWidths[i];

        while (col < _colWidths.Length)
        {
            // Check if this column is occupied by a span from a prior row
            if (spanMap.TryGetValue((rowIdx, col), out var span))
            {
                // Last row of a multi-row span. The cell was already drawn once, at the origin
                // row, spanning the full combined height (see the RowSpan > 1 branch below) — this
                // only clears the slots it occupied in this row so the column can resume ordinary
                // cells on the next row.
                if (span.remainingRows == 1)
                {
                    for (var sc = col; sc < col + span.cell.ColSpan; sc++)
                        spanMap.Remove((rowIdx, sc));
                }
                else
                {
                    // Still spanning — forward remaining rows
                    for (var sc = col; sc < col + span.cell.ColSpan && sc < _colWidths.Length; sc++)
                    {
                        spanMap[(rowIdx + 1, sc)] = span with { remainingRows = span.remainingRows - 1 };
                        spanMap.Remove((rowIdx, sc));
                    }
                }
                col += span.cell.ColSpan;
                continue;
            }

            // No span — process the next cell from this row
            if (cellIdx >= cells.Count)
            {
                // In a table that pages share, a row with a cell of its own has one for every
                // column that no cell and no span covers, so that the one Table stays a regular
                // grid where its pages' rows were not the same width.
                if (!fill || cellIdx == 0 || author is not null) break;
                var free = 1;
                while (col + free < _colWidths.Length && !spanMap.ContainsKey((rowIdx, col + free)))
                    free++;
                trElem?.AddChild(EmptyCell(free));
                col += free;
                continue;
            }

            var cell = cells[cellIdx++];
            if (col >= _colWidths.Length) break;
            for (; author is not null && gap < author.Gaps.Count && author.Gaps[gap].Before < cellIdx; gap++)
                trElem?.AddChild(EmptyCell(author.Gaps[gap].Width));

            // The rows and columns this cell actually covers, which is what both the paint and the
            // structure attribute are taken from. A declared span is a request: ColSpanWidth and the
            // combined-height loop already stopped at what exists, while the attribute was written
            // from the declared number, so a cell could claim rows and columns that are not there.
            //
            // The column bound is not simply the grid's width. TableGridResolver sets the column
            // count to the widest row's own span sum (#485), so a row whose cells are all its own
            // can never overrun it. But col is not always the running total of this row's cells: a
            // span from an earlier row advances it by that cell's ColSpan instead. A row of one
            // ColSpan-2 cell, sitting under a row that sums to three columns and spans its first
            // two down into this one, starts at column 2 of 3 and asks for two. It gets one.
            var rowSpan = EffectiveRowSpan(cell.RowSpan, rowIdx, drawnRows);
            var colSpan = Math.Min(cell.ColSpan, _colWidths.Length - col);
            var colW = ColSpanWidth(col, colSpan);
            var slice = SliceOf(rowIdx);
            var h = slice?.Height ?? _rowHeights[rowIdx];

            if (rowSpan <= 1)
            {
                // Normal single-row cell — draw immediately
                DrawCell(ctx, cell, row, col, colXPositions[col], rowY, colW, h, style, trElem,
                    rowSpan, colSpan, rowIdx, cellIdx - 1, slice, report, cutRow, extent);
            }
            else
            {
                // Multi-row span: drawn once here, spanning the combined height of the rows it
                // covers, with the rows below marked occupied so they skip this column range.
                var totalSpanH = 0.0;
                for (var sr = rowIdx; sr < rowIdx + rowSpan; sr++)
                    totalSpanH += HeightOf(sr);

                DrawCell(ctx, cell, row, col, colXPositions[col], rowY, colW, totalSpanH, style,
                    trElem, rowSpan, colSpan, rowIdx, cellIdx - 1, null, report, extent: extent);

                for (var sr = rowIdx + 1; sr < rowIdx + rowSpan; sr++)
                    for (var sc = col; sc < col + colSpan; sc++)
                        spanMap[(sr, sc)] = (cell, row, rowY, rowSpan - (sr - rowIdx));
            }

            col += colSpan;
        }

        // The cells the loop did not reach got no column.
        if (report is null && reportSurplus)
            for (var i = cellIdx; i < cells.Count; i++)
                ReportSurplusCell(ctx, cells[i], rowIdx, i, surplusOnce);

        // What the author's row holds after its last cell: the columns header cells hold, and the
        // ones nothing covers.
        if (author is not null && cellIdx > 0)
        {
            for (; gap < author.Gaps.Count; gap++)
                trElem?.AddChild(EmptyCell(author.Gaps[gap].Width));
        }
    }

    private static void ReportSurplusCell(DrawContext ctx, Cell cell, int rowIndex, int cellIndex, bool once)
    {
        // A cell with no text and no background of its own loses nothing.
        if (cell.Background is null && cell.LaidOutContent is not { Length: > 0 }) return;
        var key = ((long)rowIndex << 32) | (uint)cellIndex;
        if (once && ctx.Diagnostics?.Lists(LayoutDiagnosticCode.SurplusCell, key) == true) return;
        ctx.Diagnostics?.Report(
            LayoutDiagnosticCode.SurplusCell,
            key,
            static subject => string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"Table row {(int)(subject >> 32)}, cell {(int)subject} is not drawn: it got no column. Give a row cells whose ColSpan values add up to no more than the columns that spans from above leave free, and let no ColSpan cell of this row or an earlier one run into such a span."),
            perElement: true);
    }

    /// <summary>
    /// How many rows a cell at <paramref name="rowIdx"/> declaring <paramref name="declared"/> rows
    /// actually covers on this page: the longest run of consecutive rows from its own, all of which
    /// this page draws, capped by the declared count.
    ///
    /// A page break does not clip a span that starts in a data row and whose last row does not
    /// overflow int, because <c>Layout</c> walks the break back out of such a group; a group taller
    /// than the page leaves below the repeated header rows raises <c>ElementTooTall</c> instead of
    /// splitting. A span from the leading header rows is not walked back out of, so it is clipped
    /// on each continuation page (see <c>Cell.RowSpan</c>). What this also clips, on a data row as
    /// readily as a header row, is a span reaching past the last row of the table. Measured on a
    /// 300x170pt page at 20pt margins with a repeated header, where the box holds five 20pt rows
    /// under it: groups of two to five keep their declared span, six and up raise.
    ///
    /// The repeated header run is the case this exists for. <c>Draw</c> draws that run again at the
    /// top of every continuation page, but
    /// the row below it there is the split row rather than row 1, so a header cell declaring
    /// <c>RowSpan = 2</c> covers nothing the page puts under it. Painting it two rows tall overlaps
    /// the first data row's own rectangle, and tagging it as two rows made the header declare one
    /// column fewer than the row below it, which fails ISO 14289-1:2014 clause 7.5 through the
    /// column-count check veraPDF applies to each row of a table.
    /// </summary>
    private static int EffectiveRowSpan(int declared, int rowIdx, HashSet<int> drawnRows)
    {
        var span = 1;
        while (span < declared && drawnRows.Contains(rowIdx + span))
            span++;
        return span;
    }

    // The link of a string cell's style over one drawn line, cut to the cell like a run's, where it is
    // not a tagged one (CellLinks). An unwritten one is a link with nothing to describe it under a
    // PDF/UA-1 claim: it is reported instead. Where the document has no page to put it on, or the rectangle
    // would be written with a value that is not finite, nothing is written and nothing is reported.
    // That is removed in 3.0 (#688), which refuses what it drops where the cell is built.
    private static void LinkCellLine(
        DrawContext ctx, TextStyle style, double x, double width, double lineTop, double lineHeight,
        double cellX, double cellY, double colW, double h, bool unwritten)
    {
        if (style.LinkUri is null && style.LinkAnchor is null) return;

        var left = Math.Max(x, cellX);
        var right = Math.Min(x + width, cellX + colW);
        var top = Math.Max(lineTop, cellY);
        var bottom = Math.Min(lineTop + lineHeight, cellY + h);
        if (!(right > left) || !(bottom > top)) return;

        if (unwritten)
        {
            ctx.Diagnostics?.Report(
                LayoutDiagnosticCode.LinkNotWritten, 0, BlankCellLinkNotWrittenMessage, 1, perElement: true);
            return;
        }

        ctx.TryAddLinkAnnotation(
            new LayoutBox(left, top, right - left, bottom - top), style.LinkUri, style.LinkAnchor, LinkOwner.Cell);
    }

    internal const string LinkNotWrittenMessage =
        "A link in the style of a running band was not written, because the document claims PDF/UA-1 and the " +
        "link would be untagged.";

    internal const string BlankCellLinkNotWrittenMessage =
        "A link in the style of a table cell was not written, because the cell's text and its LinkUri are both " +
        "blank, so nothing describes the link, which a PDF/UA-1 claim requires (ISO 14289-1, 7.18.5). Give the " +
        "cell text, or the style a LinkUri that is not blank.";

    private static bool SameColor(ColorRgb a, ColorRgb b) => a.R == b.R && a.G == b.G && a.B == b.B;

    // Under PDF/A-2a a word that ends at the end of a show string has its space in that string
    // (ISO 19005-2, 6.7.3.2). The runs of a cell keep a space in the run that holds it, so it is
    // shown after the word and the next run starts after its width. No other claim asks for it:
    // ISO 32000-1, 14.8.2.5 is met with the space in either string. A paragraph's wrap leaves the
    // space with the string before unless Document.KeepSpacesInTheirRun is set, and then the
    // paragraph asks this too. A word whose last font has no space glyph is left
    // alone.
    internal static bool TakesNextSpace(DrawContext ctx, string text, TextStyle style, string next)
    {
        if (!ctx.Tagged || ctx.Conformance != PdfConformance.PdfA2a || !next.StartsWith(' ')
            || text.Length == 0 || text.EndsWith(' '))
        {
            return false;
        }

        var font = style.FontRef;
        if (style.HasChain)
        {
            var pieces = new FontPieces(style, text);
            while (pieces.MoveNext()) font = pieces.Font;
        }

        return !font.IsEmbedded || font.Embedded.Covers(' ');
    }

    // Whether the string of a run cell's fragment shows the space that opens the fragment at next.
    // A run with ActualText keeps its space: its value stands for it, so under PDF/A-2a ISO
    // 19005-2, 6.7.3.2 stays open for the word before it (#938).
    private static bool TakesSpaceOf(
        DrawContext ctx, string text, TextStyle style, CellFragment[] fragments, int next) =>
        next >= 0 && fragments[next].Style.Replacement is null && TakesNextSpace(ctx, text, style, fragments[next].Text);

    // Whether the value of a replaced run ends in a space: its last string does, the run after it
    // gives its space to that string, or a line ends there that no word was cut at. The value
    // needs no glyph for it.
    private static bool ReplacedValueEndsInSpace(
        DrawContext ctx, CellRunLines runLines, RunReplacement replacement, int lastLine)
    {
        var line = runLines.Fragments[lastLine];
        var last = Array.FindLastIndex(
            line, f => ReferenceEquals(f.Style.Replacement, replacement) && f.Text.Length > 0);
        if (last < 0) return false;
        var text = line[last].Text;
        if (text.EndsWith(' ')) return true;
        if (!ctx.Tagged) return false;

        var next = Array.FindIndex(line, last + 1, f => f.Text.Length > 0);
        return next < 0 ? !runLines.CutAfter(lastLine) : TakesSpaceOf(ctx, text, line[last].Style, line, next);
    }

    private void DrawCell(DrawContext ctx, Cell cell, Row row, int colIdx,
        double cellX, double cellY, double colW, double h,
        TextStyle style, PdfStructElem? trElem, int rowSpan, int colSpan,
        int rowIndex, int cellIndex, RowSlice? slice, PlacementSink? report = null, CutRowElements? cutRow = null,
        TableExtent? extent = null)
    {
        var cs = cell.Style ?? style;
        if (report is not null)
        {
            ReportCellAnchors(report, cell, cs, cellX, cellY, colW, rowIndex, cellIndex, slice);
            return;
        }

        extent?.Add(cellX, cellY, cellX + colW, cellY + h);

        // Background fill (decorative — wrapped as /Artifact when tagged)
        var bg = cell.Background ?? row.Background;
        if (bg.HasValue)
        {
            var (bx, by, bw, bh) = ctx.ToPdfRect(new LayoutBox(cellX, cellY, colW, h));
            if (ctx.Tagged) ctx.Canvas.BeginArtifactMarkedContent();
            ctx.Canvas
                .SetFillColorRgb(bg.Value.R, bg.Value.G, bg.Value.B)
                .Rectangle(bx, by, bw, bh)
                .Fill();
            if (ctx.Tagged) ctx.Canvas.EndMarkedContent();
        }

        // Where the border is written, so a table that is never drawn is not refused for a negative
        // width. The finite check is in Layout.
        LayoutValidation.ValidateLineWidth(_table.BorderWidth, "A table");

        // Cell border (decorative — wrapped as /Artifact when tagged)
        var (rx, ry, rw, rh) = ctx.ToPdfRect(new LayoutBox(cellX, cellY, colW, h));
        if (ctx.Tagged) ctx.Canvas.BeginArtifactMarkedContent();
        ctx.Canvas
            .SetStrokeColorRgb(_table.BorderColor.R, _table.BorderColor.G, _table.BorderColor.B)
            .SetLineWidth(_table.BorderWidth)
            .Rectangle(rx, ry, rw, rh)
            .Stroke();
        if (ctx.Tagged) ctx.Canvas.EndMarkedContent();

        // Cell text — word-wrapped to the cell inner width so draw matches measurement.
        var innerBox = new LayoutBox(
            cellX + cell.Padding.Left, cellY + cell.Padding.Top,
            colW - cell.Padding.Horizontal, h - cell.Padding.Vertical);

        // A cell of a cut row draws the lines this page was given of the ones the row was wrapped
        // into when it was cut, so the page break falls where the cut put it. Every other cell
        // wraps here.
        List<string> wrappedLines;
        var firstLine = 0;
        int lineCount;
        if (slice is not null)
        {
            wrappedLines = SliceLines(slice, rowIndex, cellIndex);
            firstLine = slice.First[cellIndex];
            lineCount = slice.Count[cellIndex];
        }
        else
        {
            wrappedLines = WrapCell(cell, cs, Math.Max(1, innerBox.Width), HonoursBreaks(rowIndex, cellIndex), _atPlaces);
            lineCount = wrappedLines.Count;
        }

        // A cell the table laid out unbroken is reported where it is first drawn: once per page for
        // a repeated header row, and from its first slice for a cut row. Only a cell that holds a
        // control character loses anything by it, which is the separation its words had.
        // A twin reports it only where the document chose the twin (#688); one a caller holds is
        // the table as it was before breaks were honoured, which reports nothing.
        var holdsControlSpace = LayoutText.HasControlSpace(cell.LaidOutContent);
        if ((!_readsUnbrokenForTheLimit || _placedAsTwin)
            && !HonoursBreaks(rowIndex, cellIndex) && holdsControlSpace
            && (slice is null || slice.First[cellIndex] == 0))
        {
            ctx.Diagnostics?.Report(
                LayoutDiagnosticCode.CellWhiteSpaceDropped,
                ((long)rowIndex << 32) | (uint)cellIndex,
                _readsUnbrokenForTheLimit ? DroppedForTheLimit : DroppedForRoom,
                perElement: true);
        }

        // A cell with no line on this page keeps its rectangle and writes no text, and is tagged as
        // an empty cell: a marked-content sequence around nothing would describe nothing.
        if (lineCount == 0)
        {
            // A cell of a cut row that an earlier page tagged has nothing to add. TH or TD is decided
            // by the cell's text, not by what the first page of the row shows.
            if (ctx.Tagged && cutRow?.Cells.ContainsKey(cellIndex) != true)
            {
                var empty = NewCellElement(
                    cell, row, rowSpan, colSpan, null, header: cutRow is not null && row.IsHeader && wrappedLines.Count > 0);
                trElem?.AddChild(empty);
                cutRow?.Cells.Add(cellIndex, (empty, null));
            }

            return;
        }

        // Tagged PDF: TH (header) or TD (data), containing a P with the MCID.
        // Structure: TR → TH/TD → P
        // With tagged links the paragraph's marked content is opened and closed stretch by stretch,
        // as the lines are drawn (CellLinks).
        var tags = CellLinks.Tags(ctx);
        var described = !tags ? null
            : slice is null ? CellLinks.Describe(cell, cs, HonoursBreaks(rowIndex, cellIndex))
            : slice.Source.Links[cellIndex] ??= CellLinks.Describe(cell, cs, HonoursBreaks(rowIndex, cellIndex));
        // The paragraph an earlier page made for this cell of a cut row. The cell keeps it, with links
        // or without them.
        var continued = cutRow is not null && cutRow.Cells.TryGetValue(cellIndex, out var earlier)
            ? earlier.Paragraph
            : null;
        var links = described is null ? null
            : CellLinks.For(
                ctx, described, cell.Language, (rowIndex, cellIndex), cellX, cellY, colW, h, continued);
        int mcid = -1;
        if (ctx.Tagged && links is null)
            mcid = ctx.Canvas.BeginMarkedContent("P");

        var canvas = links is null ? ctx.Canvas.BeginText() : ctx.Canvas;

        // A cell of runs opens with the style of its first text; the string cell's own style
        // otherwise.
        var openStyle = cell.RunText?.FirstStyle ?? cs;

        // A fresh reference, so the font operator is written for every cell.
        TextEmitter.SelectedFont? cellFont = null;
        TextEmitter.SelectFont(
            ctx, canvas, openStyle,
            wrappedLines.Count > firstLine
                ? (wrappedLines as CellRunLines)?.Fragments[firstLine] is { Length: > 0 } first ? first[0].Text : wrappedLines[firstLine]
                : string.Empty,
            ref cellFont);

        // Where the text colour is written, so a cell that is never drawn is not refused for it.
        // The font size is checked in Layout.
        LayoutValidation.ValidateColor(openStyle.Color, $"Table row {rowIndex}, cell {cellIndex}", "text colour");
        canvas.SetFillColorRgb(openStyle.Color.R, openStyle.Color.G, openStyle.Color.B);
        var currentColor = openStyle.Color;

        var runLines = wrappedLines as CellRunLines;
        var stringLines = wrappedLines as CellStringLines;
        // Asked of the lines, so that a reference's label with ActualText counts too.
        var spans = runLines is { Replaces: true } ? new ActualTextSpans() : null;
        links?.Nest(spans);
        // A cell read unbroken is cut with its control characters in the text, and a line of them
        // alone is then left out, so its words are not rebuilt from its lines.
        var words = ctx.Tagged && !(holdsControlSpace && !HonoursBreaks(rowIndex, cellIndex))
            ? BrokenWords.Find(
                firstLine, firstLine + lineCount,
                i => runLines?.CutAfter(i) ?? stringLines?.CutAfter(i) ?? false,
                i => runLines is null
                    ? [new LinePiece(wrappedLines[i], openStyle)]
                    : Array.ConvertAll(
                        runLines.Fragments[i],
                        f => new LinePiece(
                            f.Text, f.Style, links is not null && !(f.Style.MeasureString(f.Text) > 0),
                            LabelLanguages.Declared(f.Style.LabelLanguage, cell.Language, ctx))))
            : null;
        var lineHeight = LeadingOf(cell, cs);
        var baselineSize = cell.RunText is { HasText: true } baseline ? baseline.FontSize : cs.FontSize;
        for (var lineIdx = 0; lineIdx < lineCount; lineIdx++)
        {
            var line = wrappedLines[firstLine + lineIdx];

            // Every empty line of a cell that holds control white space writes no text: an empty
            // string would only be a show operator that draws nothing. Those are the line of
            // control characters a cell laid out unbroken leaves out, the blank line between two
            // line breaks, and a line of spaces alone in such a cell, which the wrap empties. A
            // cell that holds no control white space is not touched, so a table without any keeps
            // its bytes, an empty cell and one of spaces alone included.
            if (line.Length == 0 && holdsControlSpace) continue;

            // In a tagged file the show string that ends a word ends in a space (ISO 32000-1,
            // 14.8.2.5; ISO 19005-2, 6.7.3.2). A line that a word was cut at gets none. The space
            // is added to the shown string only, so no width or link box holds it.
            var at = firstLine + lineIdx;
            var endsWord = ctx.Tagged && line.Length > 0
                && !(runLines?.CutAfter(at) ?? stringLines?.CutAfter(at) ?? false);

            var fragments = runLines is null ? null : runLines.Fragments[firstLine + lineIdx];
            var lineW = 0.0;
            if (fragments is null)
            {
                lineW = cs.MeasureString(line);
            }
            else
            {
                foreach (var fragment in fragments)
                    lineW += fragment.Style.MeasureString(fragment.Text);
            }

            // Floored at the cell's own left edge (#473), the same clamp #472 applied to a
            // paragraph line for the same reason. Unlike the paragraph, this does not transfer as
            // "the only way": WordWrapLines is called against Math.Max(1, innerBox.Width) above,
            // while lineW is compared here against innerBox.Width itself, so the two only agree
            // when the cell's own inner width is already at least 1pt. Every line WordWrapLines
            // emits stays within that max(1pt, innerBox.Width) bound, but two kinds of line can
            // still exceed innerBox.Width proper: a single over-wide rune that cannot be broken any
            // further, the case the paragraph shares, and any line drawn in a cell whose inner
            // width has fallen below 1pt — an empty line included, since MeasureString("") is 0 and
            // 0 > innerBox.Width once the latter goes negative. The floor moves nothing for a line
            // that already fits and keeps the one thing it can for both residues: the line's origin
            // stays inside the cell instead of starting left of it.
            double txOffset = cell.Alignment switch
            {
                HorizontalAlignment.Center => Math.Max(0, (innerBox.Width - lineW) / 2),
                HorizontalAlignment.Right => Math.Max(0, innerBox.Width - lineW),
                _ => 0
            };

            words?.StartLine(at);
            var baselineY = innerBox.Y + baselineSize + lineIdx * lineHeight;
            var pdfTextY = ctx.ToPdfY(baselineY);
            // With tagged links a line with nothing to show opens no sequence, so it writes no
            // text operator either: one outside a text object is not allowed.
            if (links is not null && line.Length == 0) continue;

            if (fragments is null || fragments.Length == 0)
            {
                if (line.Length > 0) extent?.AddText(innerBox.X + txOffset, lineW, baselineY, openStyle, line);
                links?.Show(line, openStyle, 0, innerBox.X + txOffset, lineW, innerBox.Y + lineIdx * lineHeight, lineHeight);
                canvas.SetTextMatrix(1, 0, 0, 1, innerBox.X + txOffset, pdfTextY);
                var shownLine = endsWord ? ParagraphRenderer.WithWordSpace(line, openStyle) : line;
                var origin = new TextEmitter.LineOrigin(innerBox.X + txOffset, pdfTextY);
                words?.Open(canvas);
                TextEmitter.Show(ctx, canvas, openStyle, shownLine, ref cellFont, shownLine.Length > line.Length, origin);
                words?.EndLine(canvas);

                // A string cell is a link through its own style, over the line it drew. A cell
                // built from runs links through its runs, so its style's link is not drawn here.
                var unwritten = described is { Unwritten: true };
                if ((!tags || unwritten) && runLines is null && line.Length > 0)
                    LinkCellLine(ctx, cs, innerBox.X + txOffset, lineW, innerBox.Y + lineIdx * lineHeight, lineHeight,
                        cellX, cellY, colW, h, unwritten);
                continue;
            }

            // A fragment is placed by its own text matrix, one after the other along the line, and
            // the link of a run covers the width its text is drawn at on this line, as tall as the
            // line and cut to the cell.
            var x = innerBox.X + txOffset;
            var lineTop = innerBox.Y + lineIdx * lineHeight;
            // The fragment whose first space the word before it shows.
            var spaceTaken = -1;
            for (var i = 0; i < fragments.Length; i++)
            {
                var fragment = fragments[i];
                var text = fragment.Text;
                var textX = x;
                if (i == spaceTaken)
                {
                    text = text[1..];
                    textX += fragment.Style.MeasureString(" ");
                }

                var fragmentW = fragment.Style.MeasureString(fragment.Text);
                extent?.AddText(x, fragmentW, baselineY, fragment.Style, fragment.Text);
                links?.Show(fragment.Text, fragment.Style, fragment.Segment, x, fragmentW, lineTop, lineHeight);

                var next = Array.FindIndex(fragments, i + 1, f => f.Text.Length > 0);
                var takes = TakesSpaceOf(ctx, text, fragment.Style, fragments, next);
                if (takes) spaceTaken = next;

                // A fragment that was one space has nothing left to show.
                if (text.Length > 0 || i != spaceTaken)
                {
                    var shown = takes || (endsWord && i == fragments.Length - 1)
                        ? ParagraphRenderer.WithWordSpace(text, fragment.Style)
                        : text;
                    var language = spans is null || links?.CarriesLanguage == true
                        ? null
                        : LabelLanguages.Declared(fragment.Style.LabelLanguage, cell.Language, ctx);
                    spans?.CloseLanguageUnless(canvas, language);
                    TextEmitter.SelectFont(ctx, canvas, fragment.Style, shown, ref cellFont);
                    if (!SameColor(currentColor, fragment.Style.Color))
                    {
                        canvas.SetFillColorRgb(fragment.Style.Color.R, fragment.Style.Color.G, fragment.Style.Color.B);
                        currentColor = fragment.Style.Color;
                    }

                    canvas.SetTextMatrix(1, 0, 0, 1, textX, pdfTextY);
                    if (spans is not null)
                    {
                        spans.Declare(canvas, language);
                        if (fragment.Style.Replacement is { } replacement)
                        {
                            var (firstShown, lastShown) = runLines!.Shown(replacement);
                            spans.Enter(canvas, replacement, firstShown >= firstLine,
                                ReplacedValueEndsInSpace(ctx, runLines, replacement, lastShown));
                        }
                        else
                        {
                            spans.CloseReplacement(canvas);
                        }
                    }

                    var origin = new TextEmitter.LineOrigin(textX, pdfTextY);
                    words?.Open(canvas);
                    TextEmitter.Show(ctx, canvas, fragment.Style, shown, ref cellFont, shown.Length > text.Length, origin);
                }

                if (!tags && (fragment.Style.LinkUri is not null || fragment.Style.LinkAnchor is not null))
                {
                    var left = Math.Max(x, cellX);
                    var right = Math.Min(x + fragmentW, cellX + colW);
                    var top = Math.Max(lineTop, cellY);
                    var bottom = Math.Min(lineTop + lineHeight, cellY + h);

                    // A box with no area is skipped; a NaN edge is not, so the save refuses it as
                    // it refuses any non-finite link rectangle.
                    if (!(right <= left) && !(bottom <= top))
                    {
                        var box = new LayoutBox(left, top, right - left, bottom - top);
                        if (fragment.Style.LinkUri is { } uri)
                            ctx.AddUntaggedUriLinkAnnotation(box, uri);
                        else
                            ctx.AddAnchorLinkAnnotation(box, fragment.Style.LinkAnchor!, LinkOwner.Cell);
                    }
                }
                x += fragmentW;
            }

            words?.EndLine(canvas);
        }

        spans?.Close(canvas);
        if (links is not null)
        {
            links.Finish();
            if (cutRow is null)
                trElem?.AddChild(NewCellElement(cell, row, rowSpan, colSpan, links.Element));
            else
                HoldCellElement(cutRow, cellIndex, trElem!, cell, row, rowSpan, colSpan, links.Element);
            return;
        }

        canvas.EndText();

        if (ctx.Tagged && mcid >= 0)
        {
            ctx.Canvas.EndMarkedContent();

            // Build: TR → TH/TD → P
            if (cutRow is null)
            {
                var pElem = new PdfStructElem("P") { Mcid = mcid };
                ctx.StampStructElemPage(pElem);
                trElem?.AddChild(NewCellElement(cell, row, rowSpan, colSpan, pElem));
                return;
            }

            var paragraph = continued ?? new PdfStructElem("P");
            paragraph.AddMarkedContent(ctx.Page!, mcid);
            HoldCellElement(cutRow, cellIndex, trElem!, cell, row, rowSpan, colSpan, paragraph);
        }
    }

    // A cell of a cut row is one TH or TD with one P, which has content on every page that draws a
    // line of it. The first piece that has the paragraph attaches it.
    private static void HoldCellElement(
        CutRowElements cutRow, int cellIndex, PdfStructElem trElem, Cell cell, Row row, int rowSpan, int colSpan,
        PdfStructElem paragraph)
    {
        if (!cutRow.Cells.TryGetValue(cellIndex, out var held))
        {
            var cellElem = NewCellElement(cell, row, rowSpan, colSpan, paragraph);
            trElem.AddChild(cellElem);
            cutRow.Cells.Add(cellIndex, (cellElem, paragraph));
        }
        else if (held.Paragraph is null)
        {
            held.Cell.AddChild(paragraph);
            cutRow.Cells[cellIndex] = (held.Cell, paragraph);
        }
    }

    // The anchors of the runs of one cell, from the lines DrawCell draws: the cut row's saved lines
    // for a slice, the wrap DrawCell makes otherwise. A line is drawn at the top of the cell's text
    // box plus the lines above it on this page, so the first line is where the cell's text starts.
    private void ReportCellAnchors(
        PlacementSink sink, Cell cell, TextStyle cs, double cellX, double cellY, double colW,
        int rowIndex, int cellIndex, RowSlice? slice)
    {
        if (cell.RunText is not { HasAnchors: true } runText) return;

        var innerWidth = colW - cell.Padding.Horizontal;
        List<string> wrapped;
        var firstLine = 0;
        int lineCount;
        var honour = HonoursBreaks(rowIndex, cellIndex);
        if (slice is not null)
        {
            wrapped = SliceLines(slice, rowIndex, cellIndex);
            firstLine = slice.First[cellIndex];
            lineCount = slice.Count[cellIndex];
        }
        else
        {
            wrapped = WrapCell(cell, cs, Math.Max(1, innerWidth), honour, _atPlaces);
            lineCount = wrapped.Count;
        }

        if (wrapped is not CellRunLines lines) return;

        var leading = LeadingOf(cell, cs);
        var textTop = cellY + cell.Padding.Top;
        foreach (var (run, name, line) in runText.AnchorLines(lines, honour))
        {
            if (line < firstLine || line >= firstLine + lineCount) continue;
            var top = line == firstLine ? textTop : textTop + (line - firstLine) * leading;
            sink.ReportRunAnchor(run, cell, name, new LayoutBox(cellX, top, colW, leading));
        }
    }

    /// <summary>
    /// The TH or TD for a cell, with its attributes and the paragraph it holds. A cell that holds
    /// nothing is always a TD, never a TH: the table checklist in the Tagged PDF Best Practice
    /// Guide (4.2.6.2) says "empty cells are always &lt;TD&gt; cells, never &lt;TH&gt; cells".
    /// Only a slice with no line on its page passes no paragraph; a header cell of a cut row whose
    /// lines come on a later page is a TH there.
    /// </summary>
    private static PdfStructElem NewCellElement(
        Cell cell, Row row, int rowSpan, int colSpan, PdfStructElem? paragraph, bool header = false)
    {
        header |= row.IsHeader && paragraph is not null;
        var cellElem = new PdfStructElem(header ? "TH" : "TD");
        if (cell.Language is not null)
            cellElem.Language = cell.Language;
        if (header)
            cellElem.TableHeaderScope = "Column";
        if (rowSpan > 1)
            cellElem.TableRowSpan = rowSpan;
        if (colSpan > 1)
            cellElem.TableColSpan = colSpan;
        if (paragraph is not null)
            cellElem.AddChild(paragraph);
        return cellElem;
    }

    /// <summary>
    /// How many leading rows the table draws again on every page: the length of the run
    /// <see cref="TableRowFacts.FindHeaderRowIndices"/> returns, so the two cannot disagree about which rows
    /// repeat.
    /// </summary>
    internal static int RepeatedHeaderRows(IReadOnlyList<Row> rows) => TableRowFacts.FindHeaderRowIndices(rows).Count;

    private double ColSpanWidth(int startCol, int span)
    {
        var w = 0.0;
        for (var i = 0; i < span && startCol + i < _colWidths.Length; i++)
            w += _colWidths[startCol + i];
        return w;
    }

    /// <summary>The lines a cell wraps into: its string, or its runs.</summary>
    private static List<string> WrapCell(Cell cell, TextStyle style, double maxWidth, bool honourBreaks, bool atPlaces) =>
        cell.RunText is { } runText
            ? runText.Lines(maxWidth, honourBreaks, atPlaces)
            : WordWrapLines(cell.LaidOutContent, style, maxWidth, honourBreaks, atPlaces);

    /// <summary>The number of lines <see cref="WrapCell"/> returns.</summary>
    private static int CellLineCount(Cell cell, TextStyle style, double maxWidth, bool honourBreaks, bool atPlaces) =>
        cell.RunText is { } runText
            ? runText.CountLines(maxWidth, honourBreaks, atPlaces)
            : WordWrapCount(cell.LaidOutContent, style, maxWidth, honourBreaks, atPlaces);

    /// <summary>
    /// The height of one line of the cell: its style's, or for a cell of runs the largest of the
    /// runs that hold text.
    /// </summary>
    private static double LeadingOf(Cell cell, TextStyle style) =>
        cell.RunText is { HasText: true } runText ? runText.Leading : style.EffectiveLeading;

    /// <summary>
    /// Delegates to <see cref="WordWrapLines"/> rather than carrying its own line-counting walk.
    /// The two used to be separate algorithms, and they did not merely risk drifting apart — they
    /// already disagreed. The old walk counted a line for every word it moved to a fresh line,
    /// including a trailing empty token from a cell string ending in a space that does not fit,
    /// which <see cref="WordWrapLines"/>'s own trailing <c>if (lineBuilder.Length &gt; 0)</c> never
    /// turns into a drawn line. The disagreement is one-sided: across random sweeps of cell
    /// strings in a 40pt column at Helvetica 12, comparing the old walk's count against the old
    /// <c>WordWrapLines</c>'s own <c>.Count</c>, every case found had the walk counting a taller
    /// row than the lines actually drawn and none a shorter one. The count itself belongs to the
    /// sample and not to the defect, so it is not quoted: two sweeps over different alphabets gave
    /// 152 and 744 in 4,000. The known-answer case does not move: <c>"AAAAii "</c> in the same column
    /// counted 2 lines (a 28.8pt row) while only 1 was drawn; delegating resolves the row to the
    /// 14.4pt height the single drawn line actually needs. <c>Layout</c>'s row height (built from
    /// this count) has to match what <c>Draw</c> actually emits or a cell's text overruns the row
    /// it was measured against, so this also silently shortens the row for any document whose cell
    /// text ends in a space that does not fit — the corrected height, not a side effect, but one
    /// the CHANGELOG has to carry since it moves geometry a caller could depend on. One walk also
    /// removes the chance of separate algorithms drifting further apart than this, which is what
    /// let the hard-break below (#473) reach both call sites from a single change instead of two
    /// that would otherwise have to be kept in step by hand.
    /// </summary>
    internal static int WordWrapCount(string text, TextStyle style, double maxWidth, bool honourBreaks, bool atPlaces = false) =>
        WordWrapLines(text, style, maxWidth, honourBreaks, atPlaces).Count;

    /// <summary>
    /// Word-wraps text into lines for drawing. A word wider than <paramref name="maxWidth"/> on
    /// its own — the "start of a fresh line" arms below, reached both for the text's first word and
    /// for the word starting a fresh line after a wrap — used to be emitted whole regardless, which
    /// is #473: the line then drew past the cell's own right edge, and past the page once the
    /// column was narrow enough. <see cref="HardBreakWord"/> now breaks it at character granularity
    /// instead, the same behaviour <c>ParagraphRenderer.HardBreakWord</c> already has for a
    /// paragraph line — kept as its own copy rather than shared, since the two callers differ in
    /// what they know about their own box and a shared version would be a third code path to
    /// review for this pull request alone.
    ///
    /// "Start of a fresh line" is tested on <c>lineBuilder.Length == 0</c>, not on <c>lineW == 0</c>
    /// as an earlier version of this method did: <c>lineW</c> is a measured advance, not an
    /// emptiness flag, and a character whose advance is zero — 38 of the first 256 codes in the
    /// Helvetica and Times faces, 32 in Courier, and every one of the 256 in Symbol and
    /// ZapfDingbats, which is the metrics gap #470 is about — leaves the buffer holding a
    /// pending, un-flushed line while <c>lineW</c> still reads 0. Testing <c>lineW</c> there made
    /// the next over-wide word believe it was starting fresh too, so it pushed its own hard-break
    /// fragments into <paramref name="maxWidth"/> ahead of the pending line, which was flushed only
    /// at the end of the loop — the zero-advance token then drew last, after content that followed
    /// it in the source. <c>ParagraphRenderer</c> already guards on <c>lineFrags.Count == 0</c> for
    /// the same reason, which is why it never had this.
    /// </summary>
    private static CellStringLines WrapLine(string text, TextStyle style, double maxWidth, bool atPlaces)
    {
        var result = new CellStringLines();
        if (string.IsNullOrEmpty(text)) { result.Add(string.Empty); return result; }

        var words = text.Split(' ');
        var spaceW = style.MeasureString(" ");
        var lineBuilder = new System.Text.StringBuilder();
        var lineW = 0.0;

        foreach (var word in words)
        {
            var ww = style.MeasureString(word);
            if (lineBuilder.Length == 0)
            {
                if (ww > maxWidth)
                {
                    result.AddCutWord(word, style, maxWidth, atPlaces);
                    continue;
                }
                lineBuilder.Append(word);
                lineW = ww;
            }
            else if (lineW + spaceW + ww <= maxWidth)
            {
                lineBuilder.Append(' ');
                lineBuilder.Append(word);
                lineW += spaceW + ww;
            }
            else
            {
                result.Add(lineBuilder.ToString());
                lineBuilder.Clear();
                lineW = 0.0;

                if (ww > maxWidth)
                {
                    result.AddCutWord(word, style, maxWidth, atPlaces);
                    continue;
                }
                lineBuilder.Append(word);
                lineW = ww;
            }
        }
        if (lineBuilder.Length > 0)
            result.Add(lineBuilder.ToString());
        if (result.Count == 0)
            result.Add(string.Empty);
        return result;
    }

    /// <summary>
    /// The lines a cell's text is drawn in: each hard line of the text, wrapped by
    /// <see cref="WrapLine"/>. A hard line ends at a carriage return and line feed pair, a lone
    /// carriage return or a lone line feed. An empty hard line is a blank line, and so is the one
    /// after a trailing break, which a paragraph drops. Runs of spaces are kept as written, where a
    /// paragraph collapses them. Every other white-space control character is a space; the no-break
    /// spaces and the other space separators are written as they are. A null text, and text with
    /// nothing in it, is one empty line. With <paramref name="honourBreaks"/> false the text is
    /// wrapped at spaces alone, measuring each control white-space character at its own width, and
    /// the lines are drawn without them, so a line is never wider than it was measured.
    /// </summary>
    internal static List<string> WordWrapLines(string text, TextStyle style, double maxWidth, bool honourBreaks, bool atPlaces = false)
    {
        if (string.IsNullOrEmpty(text)) return WrapLine(string.Empty, style, maxWidth, atPlaces);

        var hardLines = CellLines(text, honourBreaks);
        if (!honourBreaks)
        {
            var wrapped = WrapLine(hardLines[0], style, maxWidth, atPlaces);
            for (var i = 0; i < wrapped.Count; i++)
                wrapped[i] = LayoutText.RemoveControlSpaces(wrapped[i]);
            return wrapped;
        }

        if (hardLines.Length == 1) return WrapLine(hardLines[0], style, maxWidth, atPlaces);

        var result = new CellStringLines();
        foreach (var line in hardLines)
            result.Append(WrapLine(line, style, maxWidth, atPlaces));
        return result;
    }

    /// <summary>
    /// The lines a cell's text is measured in. When <paramref name="honourBreaks"/> is true, the
    /// hard lines of the text with their control white space turned into spaces. Otherwise the text
    /// itself as the one line it is measured as, control characters and all.
    /// </summary>
    internal static string[] CellLines(string text, bool honourBreaks)
    {
        if (!honourBreaks) return [text];

        var lines = LayoutText.SplitHardLines(text);
        for (var i = 0; i < lines.Length; i++)
            lines[i] = LayoutText.ControlSpacesToSpaces(lines[i]);
        return lines;
    }

    /// <summary>
    /// Hard-breaks a word wider than <paramref name="maxWidth"/> at character granularity, or after
    /// a place when the document set <see cref="VellumPdf.Layout.Document.BreakLongWordsAtPlaces"/>.
    /// </summary>
    internal static void HardBreakWord(string word, TextStyle style, double maxWidth, List<string> lines, bool atPlaces)
    {
        if (atPlaces)
        {
            HardBreakWordAtPlaces(word, style, maxWidth, lines);
            return;
        }

        var fragment = new System.Text.StringBuilder();
        var fragmentW = 0.0;

        foreach (var rune in word.EnumerateRunes())
        {
            var ch = rune.ToString();
            var charW = style.MeasureString(ch);
            if (fragment.Length > 0 && fragmentW + charW > maxWidth)
            {
                lines.Add(fragment.ToString());
                fragment.Clear();
                fragmentW = 0.0;
            }
            fragment.Append(ch);
            fragmentW += charW;
        }
        if (fragment.Length > 0)
            lines.Add(fragment.ToString());
    }

    /// <summary>
    /// Cuts a word wider than <paramref name="maxWidth"/> after the last solidus, reverse solidus or
    /// hyphen-minus that leaves the line no wider than the width (<see cref="LongWordBreaks"/>), and
    /// at the character that does not fit when the word has none. No glyph is added at the cut.
    /// </summary>
    private static void HardBreakWordAtPlaces(string word, TextStyle style, double maxWidth, List<string> lines)
    {
        using var measured = MeasureRunes(word, style);
        var from = double.NegativeInfinity;
        var below = double.PositiveInfinity;
        var starts = new List<int>();
        measured.Lines(maxWidth, ref from, ref below, starts);
        var runes = measured.Runes;

        var fragment = new System.Text.StringBuilder();
        for (var s = 0; s < starts.Count; s++)
        {
            var lineEnd = s + 1 < starts.Count ? starts[s + 1] : runes.Length;
            fragment.Clear();
            for (var i = starts[s]; i < lineEnd; i++)
                fragment.Append(RuneString(runes[i]));
            lines.Add(fragment.ToString());
        }
    }

    // The characters of a word and the width of each in the style, measured once and in order.
    private static LongWordBreaks.Word MeasureRunes(string word, TextStyle style)
    {
        var measured = new LongWordBreaks.Word(word.Length);
        foreach (var rune in word.EnumerateRunes())
            measured.Add(rune, style.MeasureString(RuneString(rune)));
        return measured;
    }
}
