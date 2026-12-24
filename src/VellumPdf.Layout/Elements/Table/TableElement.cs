// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements.Table;

/// <summary>
/// A grid-layout table element. Supports:
///   • Fixed column widths or auto-sizing (min/max pre-pass)
///   • Column and row spanning
///   • Cross-page splitting, with the table's leading contiguous run of header rows repeated at
///     the top of each continuation page
///   • Collapsed (shared) border rendering
/// </summary>
/// <remarks>
/// A table that resolves to no columns is refused at save; see <see cref="Rows"/>. A table whose
/// rows are all headers has no repeatable header and draws each row once; see
/// <see cref="AddRow(bool)"/>.
/// The table is one element for the page limit described on <see cref="IRenderer.Layout"/>: a
/// table that needs more than <b>50,000</b> page continuations makes the save throw. A table whose
/// line breaks, read, would need more is laid out with every cell unbroken instead, as
/// <see cref="Cell.Content"/> says, and the save throws only when it then needs more.
/// <para>A row that does not fit the room left on a page, and fits neither box a fresh page
/// offers, is cut between its lines and continues on the next page. Those boxes are the page's
/// content area under the repeated header rows and inside <see cref="Margins"/>, so a row that
/// fits a page alone is still cut when a header row or a margin takes room from it. A row that
/// fits one of the boxes moves to the next page whole. A cut row starts on the page the rows
/// before it are on when at least one line of it fits there. Each cell is cut at its own line,
/// every slice is drawn as a whole cell with its background, border and padding, and the
/// repeated header rows are drawn above each slice. A tagged table is one <c>Table</c> over its
/// pages, and a cut row one <c>TR</c> with one <c>TH</c> or <c>TD</c> for each cell. A piece that a
/// renderer of yours draws twice, out of order, back on an earlier page of the split or into another
/// document starts a <c>Table</c> of its own. In a table that splits, a row with a cell of its own has an empty <c>TD</c> for the
/// columns that no cell and no span covers, one for each stretch of them. A <c>Table</c> that lies
/// on one page carries the bounding box of what is drawn there, and none under a transform from
/// <c>PdfCanvas.Concat</c>; one that continues on another page carries none; see
/// <see cref="Rendering.Table.TableRenderer.Draw"/>.</para>
/// <para>A carriage return or line feed in a cell ends a line, so it makes the row taller. A
/// table can make some cells give up their breaks and tabs, among them cells in rows that are
/// neither header rows nor joined by a <see cref="Cell.RowSpan"/>, and the save lists each as
/// <see cref="LayoutDiagnosticCode.CellWhiteSpaceDropped"/>; <see cref="Cell.Content"/> says when
/// and which.</para>
/// <para><b>Every group is judged on the heights the groups before it leave.</b> A header row, or
/// a group in an automatically sized column, that gives up a cell can change the width of a
/// column the next group is judged by, so the next group is judged on the widths that result,
/// however many groups there are. <see cref="Cell.Content"/> says which cells are given up.</para>
/// <para><b>These are refused, and never cut.</b> <see cref="Document.Save(System.IO.Stream)"/>
/// throws <see cref="InvalidOperationException"/> whose message starts with the standard
/// too-tall text and, without a <see cref="Caption"/>, ends with a sentence naming the rows. With a
/// caption a sentence about the caption can come last, so do not rely on which message the refusal
/// gives; the remarks of <see cref="Elements.Caption"/> say why. The refusals are for: header rows that together do not
/// fit a page, because they repeat on every page; a row that declares a
/// <see cref="Cell.RowSpan"/> above one, or lies under such a span, and does not fit a page,
/// because the group is held together; and a row with a cell whose vertical padding and one line
/// do not fit the page under the repeated header rows, because that cell would make no progress.
/// A table of nothing but header rows has no repeated header, so its rows are cut like any other.
/// A row is first cut only when the document lays the table out: a
/// <see cref="Rendering.Table.TableRenderer"/> given a context built through the public
/// constructor of <see cref="LayoutContext"/> cuts no row, so it returns
/// <see cref="LayoutResult.Nothing()"/> when the first row in its area does not fit it. A cut
/// row that began under the document's context keeps cutting in the overflow renderer when that
/// is laid out under a plain context at the width the row was cut at. At another width the row is
/// laid out again from its first line, and without the box it is not cut.</para>
/// <para>A table is laid out with its cells' breaks read only when the document lays it out. A
/// <see cref="Rendering.Table.TableRenderer"/> under a context you build with the public
/// constructor of <see cref="LayoutContext"/> or narrow with
/// <see cref="LayoutContext.WithArea"/>, or one that a renderer of yours holds and forwards
/// <see cref="IRenderer.Layout"/> to, reads every cell unbroken, as it did before the breaks
/// were read (#679). See <see cref="Rendering.Table.TableRenderer.Layout"/>.</para>
/// </remarks>
public sealed class TableElement
{
    /// <summary>Creates an empty table.</summary>
    /// <remarks>
    /// A save before a row holding a cell is added throws <see cref="InvalidOperationException"/>;
    /// see <see cref="Rows"/>.
    /// </remarks>
    public TableElement() { }

    private readonly List<Row> _rows = [];
    private readonly TableVersion _version = new();

    // Rows that another table had first, so that a cell added to one counts up that table's version
    // and not this one's.
    private List<Row>? _sharedRows;

    /// <summary>
    /// What changes when a row is added, a cell is added to a row or the column widths are set to
    /// other values through this library's methods.
    /// A list changed behind <see cref="Rows"/> or <see cref="Row.Cells"/> is seen only as far as
    /// it changes the number of rows, or the cells of a row another table had first.
    /// </summary>
    internal (int Version, int Rows, long SharedCells) RowStamp
    {
        get
        {
            var sharedCells = 0L;
            if (_sharedRows is { } shared)
                foreach (var row in shared)
                    sharedCells += row.Cells.Count;
            return (_version.Value, _rows.Count, sharedCells);
        }
    }

    private Row Take(Row row)
    {
        _rows.Add(row);
        if (!row.Follow(_version)) (_sharedRows ??= []).Add(row);
        return row;
    }

    private readonly List<double> _colWidths = [];   // 0 = auto

    /// <summary>Text style applied to cells that have no explicit style.</summary>
    /// <remarks>
    /// Null means <see cref="TextStyle.Default"/> for cells that have no style of their own.
    /// Refusals on size, leading, font and text colour are on <see cref="TextStyle"/> and are
    /// raised from the save. A <see cref="TextStyle.LinkUri"/> or
    /// <see cref="TextStyle.LinkAnchor"/> in it links every string cell that takes it, and a cell
    /// built from runs ignores it; see <see cref="Cell.Style"/>.
    /// <para>A table with no default cell style does not take
    /// <see cref="Document.SetDefaultFont"/>; its cells take <see cref="TextStyle.Default"/>. The
    /// font is then Helvetica, which is not embedded. While <see cref="Document.Conformance"/> is
    /// not <see cref="VellumPdf.Document.PdfConformance.None"/> the save reports the element as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/> in <see cref="Document.Diagnostics"/> and
    /// still saves; only <see cref="Document.StrictDiagnostics"/> refuses it. <b>Do not leave the
    /// style out</b> of an element in a PDF/A or PDF/UA document; give it a style with an embedded
    /// font. A later major version refuses an element that falls back to Helvetica under either
    /// claim.</para>
    /// </remarks>
    /// <inheritdoc cref="Heading.Style" path="/exception[@cref='T:System.InvalidOperationException' or @cref='T:System.IndexOutOfRangeException']"/>
    /// <inheritdoc cref="ListElement.DefaultStyle" path="/exception[@cref='T:System.ArgumentException']"/>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from here, when <see cref="Document.StrictDiagnostics"/> is set and text of the element is
    /// written as glyph 0, or the document has a conformance claim and the element writes Helvetica
    /// or another Standard 14 font; the save reports them as
    /// <see cref="LayoutDiagnosticCode.NotdefGlyph"/> and
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/>.
    /// It is also raised then, under PDF/A-2a, for a private-use character with no
    /// <see cref="VellumPdf.Layout.Elements.TextRun.ActualText"/>
    /// (<see cref="VellumPdf.Layout.LayoutDiagnosticCode.PrivateUseWithoutActualText"/>).
    /// </exception>
    public TextStyle? DefaultCellStyle { get; init; }

    /// <summary>Width of the table border lines, in points.</summary>
    /// <remarks>
    /// A non-finite width is refused, and so is a negative one. <see cref="Document.Save(System.IO.Stream)"/> throws
    /// <see cref="InvalidOperationException"/> and names the table. The non-finite width is refused
    /// when the table is laid out; the negative one where a cell border is drawn, so a table that is
    /// laid out and not drawn, such as one with an infinite top margin, saves with a negative width.
    /// <para><b>Attention</b>: zero does <b>not</b> hide the borders. It asks the device for its
    /// thinnest line, so the grid is still drawn. Each border stays one device pixel while
    /// everything around it shrinks, so the grid reads as proportionally heavier the further the
    /// page is scaled down.</para>
    /// <para>There is at present <b>no</b> way to draw a table without a grid. Every cell is
    /// stroked unconditionally and <see cref="BorderColor"/> is not nullable. If you need a
    /// gridless table, the nearest you can get is a border colour matching the page.</para>
    /// <para>A negative width is refused as well. ISO 32000-2, 8.4.3.2 says a line width
    /// "shall be a non-negative number", so a negative one would write an operand the standard forbids. The save
    /// throws <see cref="InvalidOperationException"/>, naming the table, the width and the clause.
    /// Zero stays accepted; see <see cref="LineSeparator.LineWidth"/> for why it is a caller
    /// warning and not a refusal.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> rather than from this
    /// property, when the width is not finite, or is negative and a cell border is drawn. The
    /// message names the table.
    /// </exception>
    public double BorderWidth { get; init; } = 0.5;

    /// <summary>Color of the table border lines.</summary>
    /// <remarks>
    /// Stored as given. Channels are not clamped. A channel that is not finite is refused where it is
    /// written; see <see cref="Document"/> and <see cref="ColorRgb"/>. <b>Do not pass</b> one: 3.0
    /// refuses it.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from a save, when a channel is <c>NaN</c> or infinite and a border is drawn. The message
    /// says PDF does not support NaN or Infinity as a real number. A finite channel outside 0 to 1 is
    /// not refused.
    /// </exception>
    public ColorRgb BorderColor { get; init; } = ColorRgb.Black;

    /// <summary>Outer margins applied around the whole table.</summary>
    /// <inheritdoc cref="Paragraph.Margins" path="/remarks"/>
    /// <inheritdoc cref="Paragraph.Margins" path="/exception"/>
    public EdgeInsets Margins { get; init; } = EdgeInsets.Zero;

    /// <summary>Whether the table starts a new page, or the next right-hand page.</summary>
    /// <remarks>
    /// <b>An undefined value is refused.</b> A number <see cref="PageBreakMode"/> does not name
    /// makes this <c>init</c> accessor throw <see cref="ArgumentOutOfRangeException"/>. The
    /// default, <see cref="PageBreakMode.None"/>, starts the element where the previous one ended.
    /// <para>It is honoured when the table is added with <see cref="Document.Add(TableElement)"/>,
    /// or when its <see cref="Rendering.Table.TableRenderer"/> is added with
    /// <see cref="Document.Add(IRenderer)"/> or
    /// <see cref="Rendering.DocumentRenderer.Add(IRenderer)"/>. It applies to the top of the table:
    /// the overflow of a split table never breaks again, and a renderer built to continue the table
    /// from a later row breaks like the first piece when it is added directly. See
    /// <see cref="PageBreakMode"/> for what else is ignored and how parity is counted, and
    /// <see cref="PageBreak"/> for how breaks combine.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is not one of
    /// <see cref="PageBreakMode.None"/>, <see cref="PageBreakMode.Page"/> and
    /// <see cref="PageBreakMode.Recto"/>.
    /// </exception>
    public PageBreakMode BreakBefore
    {
        get => _breakBefore;
        init => _breakBefore = PageBreakModes.Validate(value);
    }

    private PageBreakMode _breakBefore;

    /// <summary>
    /// Whether the table stays on the page the next element starts on. The default,
    /// <see langword="false"/>, places the table without looking at what follows.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused, and a request the pages cannot hold is dropped and reported, not
    /// thrown.</b> The group, the order in which requests are dropped, the diagnostic and the extra
    /// layout are those of <see cref="Paragraph.KeepWithNext"/>.
    /// <para>The flag is read from a table added with <see cref="Document.Add(TableElement)"/>,
    /// and from a <see cref="Rendering.Table.TableRenderer"/> added with
    /// <see cref="Document.Add(IRenderer)"/> or
    /// <see cref="Rendering.DocumentRenderer.Add(IRenderer)"/>. It is ignored on the overflow of a
    /// split table.</para>
    /// </remarks>
    public bool KeepWithNext { get; init; }

    /// <summary>
    /// Whether the table moves whole to the next page instead of splitting across two, when it fits
    /// there. The default, <see langword="false"/>, splits it wherever the page ends.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused, and a table that cannot be kept whole is split and reported.</b> A
    /// table that would split below the top of a page moves to the top of the next one when it fits
    /// on an empty page. When it does not fit on an empty page, or already starts at the top of
    /// one, it splits as it would without this flag, and the save lists
    /// <see cref="LayoutDiagnosticCode.KeepTogetherRelaxed"/>, a warning, against it. Whether it
    /// fits is decided by laying the table out in the content area of an empty page.
    /// <para>The flag is read from a table added with <see cref="Document.Add(TableElement)"/>,
    /// and from a <see cref="Rendering.Table.TableRenderer"/> added with
    /// <see cref="Document.Add(IRenderer)"/> or
    /// <see cref="Rendering.DocumentRenderer.Add(IRenderer)"/>, and ignored on the overflow of a
    /// split table. The extra layout it costs is that of
    /// <see cref="Paragraph.KeepTogether"/>.</para>
    /// </remarks>
    public bool KeepTogether { get; init; }

    /// <summary>
    /// A name that a link or an outside reference can jump to: the save adds a named destination at
    /// the first placed row of this table, which is its top edge, or the repeated header row when
    /// it has one. <see langword="null"/>, the default, adds none.
    /// </summary>
    /// <remarks>
    /// The rule, the refusals and the position are those of <see cref="Paragraph.Anchor"/>. A table
    /// that splits across pages is anchored on the page of its first row. A
    /// <see cref="Rendering.Table.TableRenderer"/> built with a start row past the first draws from
    /// that row, so the destination is at the first row it draws.
    /// <para>A <see cref="TextStyle.LinkAnchor"/> or a
    /// <see cref="TextRun.PageReference(string, TextStyle)"/> names an anchor; the refusals and
    /// their limits are on <see cref="TextStyle.LinkAnchor"/>. A reference prints the page this
    /// element's first row is on.</para>
    /// </remarks>
    /// <inheritdoc cref="Paragraph.Anchor" path="/exception"/>
    public string? Anchor
    {
        get => _anchor;
        init => _anchor = AnchorNames.Validate(value);
    }

    private string? _anchor;

    /// <summary>
    /// A caption drawn with the table, or <see langword="null"/>, the default, for none.
    /// </summary>
    /// <remarks>
    /// <b>A caption whose text is empty or only white space is refused.</b> This <c>init</c>
    /// accessor throws <see cref="ArgumentException"/>, <c>ParamName</c> <c>Caption</c>, when no
    /// run of the caption holds a character for which <see cref="char.IsWhiteSpace(char)"/> is
    /// false and no run is a page, heading or caption reference, because the caption would draw nothing and be tagged
    /// as an empty <c>Caption</c> element. A page, heading or caption reference holds text the save fills in, so a
    /// caption that holds one is accepted.
    /// <para><b>Do not pass</b> a caption made only of characters that are not white space and
    /// show nothing, such as U+200B ZERO WIDTH SPACE. It is accepted today and tagged as a
    /// <c>Caption</c> element, and a later major version may refuse it.</para>
    /// <para>The caption is laid out at the width of the table, which is the sum of its resolved
    /// column widths, and is drawn above or below the table as <see cref="CaptionPlacement"/>
    /// says. A table that splits
    /// across pages shows it once: with the first part when it is placed before, with the last part
    /// when after. The caption is kept with the rows: a caption placed before is not left at the
    /// bottom of a page without the first row, and a caption placed after is not left at the top of
    /// a page without the last row, so that row moves with it.</para>
    /// <para>In a tagged document the <c>Caption</c> element is the first or last child of the
    /// <c>Table</c> element, as ISO 32000-1, Table 337 allows. A table that splits is one
    /// <c>Table</c>.</para>
    /// <para><b>The save refuses a table whose caption leaves an empty page no room for the rows
    /// held with it.</b> It throws <see cref="InvalidOperationException"/> as the remarks of
    /// <see cref="Elements.Caption"/> give, which also say which rows are held. Below other content
    /// the table moves to the next page.</para>
    /// <para>The caption's runs are read before the layout as a paragraph's are: a link, an anchor
    /// or a page, heading or caption reference in it is refused or resolved as it would be in a paragraph.
    /// <see cref="Anchor"/> still names the top of the table together with a caption placed before
    /// it, so a link to the table shows the caption.</para>
    /// <para><b>A caption that <see cref="Document.CaptionNumbering"/> counts is not given to a
    /// second element.</b> The save throws <see cref="InvalidOperationException"/> before any
    /// layout, naming two sites, for one counted <see cref="Elements.Caption"/> that two elements
    /// hold or that two placements both draw, because it would carry one number in two places. Give
    /// each element its own caption, or set <see cref="Elements.Caption.Numbered"/> to false.
    /// <see cref="CaptionNumbering"/> has the rule and the table of refusals.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor when no run of the caption holds a character that is
    /// not white space and none is a page, heading or caption reference.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, in the cases the remarks above give: a caption taller than the content
    /// height of a page, and a table the caption leaves no room on an empty page. Do not rely on
    /// which message a refusal gives; the remarks of <see cref="Elements.Caption"/> say why.
    /// With <see cref="Document.CaptionNumbering"/> set, also for the refusals on
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public Caption? Caption
    {
        get => _caption;
        init => _caption = Elements.Caption.Validate(value, nameof(Caption));
    }

    private Caption? _caption;

    /// <summary>Whether <see cref="Caption"/> is drawn above or below the table.</summary>
    /// <remarks>
    /// The default is <see cref="CaptionPlacement.Before"/>. <b>A value that is not a member of
    /// the enumeration is refused:</b> this <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/>. Both members are accepted for a table, as ISO
    /// 32000-1, Table 337 lets a table have a caption as its first or last child. The value does
    /// nothing while <see cref="Caption"/> is null. It decides which rows must fit with the
    /// caption, as the remarks of <see cref="Caption"/> describe.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor for a value the enumeration does not name.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the table and its caption do not fit an empty page; see
    /// <see cref="Caption"/>.
    /// </exception>
    public CaptionPlacement CaptionPlacement
    {
        get => _captionPlacement;
        init => _captionPlacement = Elements.Caption.ValidatePlacement(
            value, CaptionPlacement.After, false, nameof(CaptionPlacement), string.Empty);
    }

    private CaptionPlacement _captionPlacement = CaptionPlacement.Before;

    /// <summary>The rows in the table, in render order.</summary>
    /// <remarks>
    /// A table that resolves to no columns is refused at save: no rows, or every row empty.
    /// A mix of empty rows and rows that have cells is not that case.
    /// <see cref="Document.Save(System.IO.Stream)"/> throws
    /// <see cref="InvalidOperationException"/> when there is nothing to draw.
    /// <para><b>Do not</b> change the list behind this property or <see cref="Row.Cells"/> through a
    /// cast. A change made that way, after a renderer has first laid the table out, need not be
    /// noticed by that renderer, in the same save or a later one. <see cref="Row.AddCell(Cell)"/>
    /// is not noticed either on a row that was put in the table through such a cast.
    /// <see cref="Add(Row)"/> adds a row that has a <see cref="Row.Background"/>.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from a save, when this collection is empty or every row has no cells.
    /// </exception>
    public IReadOnlyList<Row> Rows => _rows;

    /// <summary>Configured column widths in points; a value of 0 means auto-size.</summary>
    /// <remarks>
    /// Entry <c>i</c> sets column <c>i</c>. A missing, zero, negative or non-finite entry means
    /// auto. Entries past the column count are ignored.
    /// <para>Each auto column first takes a share of the width the explicit entries leave, weighted
    /// by its content and at least its longest word plus the cell's horizontal padding. When the
    /// explicit widths exceed the width the auto columns leave them, they are all scaled by one
    /// ratio to that width, even when they fit the available width on their own. With no auto
    /// column, that width is the whole available width. So one very large entry leaves the other
    /// explicit columns near zero: <c>1e200, 60, 70</c> resolves to about 451, 0 and 0 on an A4
    /// page with the default margins, and nothing reports it. That is a contract tightening for 3.0, not
    /// a refusal in a patch, because the table still renders. Entries whose sum overflows to
    /// infinity are accepted, and every explicit column is written at width 0 while an auto column
    /// keeps its content width, so cells that start at the same x are drawn on top of one
    /// another. <b>Do not pass</b> widths whose sum overflows. Nothing reports
    /// it, because <see cref="Document.Diagnostics"/> has no code for it yet, and 3.0 will throw
    /// <see cref="InvalidOperationException"/>.
    /// When the auto columns take all of the available width or more, every column,
    /// auto ones included, is scaled by one ratio instead. A positive entry under 5e-6 is kept and
    /// written as width 0. None of this is reported.</para>
    /// <para>Do not rely on scaling to fit a table. Pass widths that fit the space you give
    /// it.</para>
    /// </remarks>
    public IReadOnlyList<double> ColWidths => _colWidths;

    /// <summary>Sets the column widths (0 = auto) and returns this instance for chaining.</summary>
    /// <remarks>
    /// Replaces every width. Called with no arguments it clears them, so every column is auto. A
    /// null array is refused and the table keeps the widths it had. The
    /// entries follow the rules on <see cref="ColWidths"/>; none is refused here, and a set whose
    /// sum overflows to infinity is accepted, with every explicit column written at width 0; see
    /// <see cref="ColWidths"/>. The array is copied, and setting the widths the table already has
    /// is no change to the table.
    /// <para>Widths set while a row is being continued over pages are used after that row; see
    /// <see cref="AddRow(bool)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="widths"/> is <see langword="null"/>. <c>ParamName</c> is <c>collection</c>,
    /// not <c>widths</c>.
    /// </exception>
    public TableElement SetColumnWidths(params double[] widths)
    {
        // Before anything is changed, so that a refused call leaves the table as it was. The name
        // is the one the copy below gave when it was the check.
        ArgumentNullException.ThrowIfNull(widths, "collection");

        // Equal widths are not counted: a renderer that sets them before every layout would
        // otherwise make each page of a continued row read the table as changed. Equals, so that
        // NaN is equal to NaN.
        var same = widths.Length == _colWidths.Count;
        for (var i = 0; same && i < _colWidths.Count; i++)
            same = _colWidths[i].Equals(widths[i]);

        _colWidths.Clear();
        _colWidths.AddRange(widths);
        if (!same) _version.Value++;
        return this;
    }

    /// <summary>
    /// Appends a new row, optionally flagged as a header, and returns it. A header row repeats at
    /// the top of each continuation page only while it belongs to the table's leading contiguous
    /// run of header rows and a row that is not a header follows that run; a header row added after
    /// a data row draws once, where it occurs.
    /// </summary>
    /// <remarks>
    /// A table whose rows are all headers has no repeatable header: each row draws once, in order,
    /// and the table splits between rows like any other.
    /// <para>A change that a renderer of yours makes between two pages is read from the next page.
    /// While a row is being continued over pages it is read after that row, which can take a page
    /// more.</para>
    /// </remarks>
    public Row AddRow(bool isHeader = false)
    {
        var row = new Row { IsHeader = isHeader };
        return Take(row);
    }

    /// <summary>
    /// Appends a row you built, so that its <see cref="Row.Background"/> takes effect, and returns
    /// it.
    /// </summary>
    /// <remarks>
    /// <b>A null row is refused, and so is a row whose <see cref="Row.Background"/> has a channel
    /// that is not finite or lies outside 0 to 1.</b> This call throws
    /// <see cref="ArgumentNullException"/> or <see cref="ArgumentOutOfRangeException"/>, and the
    /// table is left as it was. The range is that of ISO 32000-2:2020, 8.6.4.3, which says each
    /// DeviceRGB component is a number from 0.0 to 1.0. The check is on the value as given, not on
    /// the token written, so 1.000001 is refused although it would be written as <c>1</c>. A
    /// background of exactly 0 or 1 in a channel is accepted.
    /// <para>The table holds the row itself, not a copy. A cell added to the row afterwards is
    /// drawn, and adding the same row twice draws it twice. A row with no cells is accepted, as
    /// <see cref="AddRow(bool)"/> accepts one. <see cref="Row.IsHeader"/> is honoured as it is for
    /// <see cref="AddRow(bool)"/>. A cell's own <see cref="Cell.Background"/> is drawn in place of
    /// the row's; see <see cref="Row.Background"/> for which cells get the row's fill.</para>
    /// <para>See <see cref="AddRow(bool)"/> for a row added while the table is being laid out.</para>
    /// </remarks>
    /// <param name="row">The row to append.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="row"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A channel of <c>row.Background</c> is <c>NaN</c>, infinite, below 0 or above 1.
    /// <c>ParamName</c> is <c>row</c>, <c>ActualValue</c> is the channel's value, and the message
    /// names the channel.
    /// </exception>
    public Row Add(Row row)
    {
        ArgumentNullException.ThrowIfNull(row);
        LayoutValidation.ValidateRowBackground(row.Background, nameof(row));
        return Take(row);
    }

    /// <summary>
    /// Appends a new header row and returns it. See <see cref="AddRow(bool)"/> for when a header row
    /// repeats across continuation pages.
    /// </summary>
    /// <remarks>
    /// A table whose rows are all headers has no repeatable header: each row draws once, in order,
    /// and the table splits between rows like any other.
    /// <para>See <see cref="AddRow(bool)"/> for a row added while the table is being laid out.</para>
    /// </remarks>
    public Row AddHeaderRow()
    {
        var row = new Row { IsHeader = true };
        return Take(row);
    }

    private double _spaceAfter;

    /// <summary>
    /// The gap, in points, between this table and the element the document places after it. The
    /// default, 0, leaves none.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>, so the exception is raised by the
    /// statement that set the value. The rule, the keep requests, where the gap is read and its
    /// removal in 3.0 are those of <see cref="Paragraph.SpaceAfter"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    public double SpaceAfter
    {
        get => _spaceAfter;
        init => _spaceAfter = LayoutValidation.SpaceAfter(value);
    }
}
