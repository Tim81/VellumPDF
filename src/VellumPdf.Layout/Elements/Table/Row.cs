// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements.Table;

/// <summary>A table row containing one or more cells.</summary>
/// <remarks>
/// <see cref="TableElement.AddRow(bool)"/> and <see cref="TableElement.AddHeaderRow"/> create a row
/// and add it. A row built with the constructor, to set <see cref="Background"/>, is added with
/// <see cref="TableElement.Add(Row)"/>.
/// </remarks>
public sealed class Row
{
    /// <summary>Creates an empty row.</summary>
    /// <remarks>
    /// The row is part of no table until it is passed to <see cref="TableElement.Add(Row)"/>, and a
    /// table does not draw a row it does not hold. Set <see cref="IsHeader"/> and
    /// <see cref="Background"/> in the object initialiser: both are <see langword="init"/>-only.
    /// </remarks>
    public Row() { }

    private readonly List<Cell> _cells = [];

    /// <summary>The cells in this row, in column order.</summary>
    /// <remarks>
    /// An empty row among rows that have cells is not refused. A table in which no row has a cell
    /// is; see <see cref="TableElement.Rows"/>. No cell is null: <see cref="AddCell(Cell)"/> refuses
    /// a null.
    /// <para><b>Do not</b> change the list behind this property or <see cref="TableElement.Rows"/>
    /// through a cast. A change made that way, after a renderer has first laid the table out, need
    /// not be noticed by that renderer, in the same save or a later one.
    /// <see cref="AddCell(Cell)"/> is not noticed either on a row that was put in the table through
    /// such a cast. <see cref="TableElement.Add(Row)"/> adds a row that has a
    /// <see cref="Background"/>.</para>
    /// </remarks>
    public IReadOnlyList<Cell> Cells => _cells;

    /// <summary>Whether this row is a header row (may be repeated on each page).</summary>
    /// <remarks>
    /// Only the leading run of header rows repeats on each continuation page, and only when a row
    /// that is not a header follows it. A header row after a data row is drawn once, where it is.
    /// A table whose rows are all headers has no run to repeat: each row is drawn once, in order,
    /// and the table splits between rows like any other. A tagged table marks a header row's
    /// cells that hold a line as header cells either way. A cell of a cut row is one cell over its
    /// pages, and a header cell whose lines start on a later page is a header cell too; see
    /// <see cref="TableElement"/>.
    /// <para><b>A run with a <see cref="TextRun.Anchor"/> in a row that repeats is refused.</b> The
    /// save throws <see cref="InvalidOperationException"/> naming the run before any layout, because
    /// the row would be drawn on every page and a name has one place. A header row that does not repeat
    /// accepts it.</para>
    /// </remarks>
    public bool IsHeader { get; init; }

    /// <summary>Optional background fill color for the row.</summary>
    /// <remarks>
    /// Null means no fill. The colour takes effect only when the row is added with
    /// <see cref="TableElement.Add(Row)"/>: <see cref="TableElement.AddRow(bool)"/> and
    /// <see cref="TableElement.AddHeaderRow"/> create rows with no background, and the property
    /// cannot be set afterwards. <see cref="TableElement.Add(Row)"/> refuses a channel that is not
    /// finite or lies outside 0 to 1, because ISO 32000-2:2020, 8.6.4.3 says each DeviceRGB
    /// component is a number in that range. Setting the property refuses nothing, and a row that is
    /// never added is never checked.
    /// <para>The fill is drawn cell by cell, in the rectangle of each cell the row draws, ahead of
    /// the cell's border and text. A cell that a <see cref="Cell.RowSpan"/> from an earlier row
    /// pushes past the last column is not drawn, so it is not filled either; see
    /// <see cref="AddCell(Cell)"/>. A cell's own <see cref="Cell.Background"/> replaces the row's
    /// for that cell. A column the row has no cell for, because the row is shorter than the table
    /// or a <see cref="Cell.RowSpan"/> from an earlier row covers it, gets no fill from this row. A
    /// cell that spans rows is filled over its whole height with the background of the row it
    /// starts in, and a cell that spans columns over its whole width. The row's fill is drawn again
    /// with the row when a leading run of header rows repeats on a continuation page.</para>
    /// <para>The check in <see cref="TableElement.Add(Row)"/> is the only one. A row that reaches a
    /// table another way, such as through a downcast of <see cref="TableElement.Rows"/> to
    /// <c>List&lt;Row&gt;</c>, is not checked: a channel that is not finite is refused from the
    /// save, and a finite channel outside 0 to 1 is written as given. <b>Do not</b> add rows that
    /// way.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from <see cref="TableElement.Add(Row)"/>, not from this accessor, for a channel that
    /// method refuses; see it.
    /// </exception>
    public ColorRgb? Background { get; init; }

    // The version of the first table that took this row, which AddCell counts up.
    private TableVersion? _version;

    /// <summary>
    /// Gives the row the version of a table that takes it. False when another table had the row
    /// first: its version is not the one this table reads.
    /// </summary>
    internal bool Follow(TableVersion version) =>
        Interlocked.CompareExchange(ref _version, version, null) is not { } first || first == version;

    /// <summary>Adds a cell to the row. Returns this row.</summary>
    /// <remarks>
    /// A null <paramref name="cell"/> is refused here. A cell added after the row is in a table is
    /// drawn by that table's next save. In a row that a cell
    /// above covers through <see cref="Cell.RowSpan"/>, the row's cells are placed in order past
    /// the columns taken from above, and a cell that gets no column is not drawn, though its text is
    /// still measured.
    /// The save lists such a cell as <see cref="LayoutDiagnosticCode.SurplusCell"/> when it holds
    /// text or has a background of its own; that code states the rule under which a row loses no
    /// cell.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="cell"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this method, when a renderer of yours adds a cell to a row
    /// that was cut between its lines, after that row was laid out, and the row has a free column
    /// for it: the lines were wrapped without the cell. Without a free column the cell is not drawn,
    /// and is listed as <see cref="LayoutDiagnosticCode.SurplusCell"/> when it holds text or has a
    /// background of its own. A cell added to a repeated header row can also leave the continued row
    /// no room, and the save then refuses the table.
    /// <b>Do not</b> change a row from a renderer while the table is being laid out.
    /// </exception>
    public Row AddCell(Cell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        _cells.Add(cell);
        if (_version is { } version) version.Value++;
        return this;
    }

    /// <summary>Adds a text cell to the row. Returns this row.</summary>
    /// <remarks>
    /// Creates the cell with <see cref="Cell(string)"/> and adds it, so a line break in the text
    /// ends a line, a tab is a space, and the rest is as <see cref="Cell.Content"/> describes. A
    /// null <paramref name="text"/> is added as an
    /// empty cell. In a row that a cell
    /// above covers through <see cref="Cell.RowSpan"/>, the row's cells are placed in order past
    /// the columns taken from above, and a cell that gets no column is not drawn, though its text is
    /// still measured.
    /// The save lists such a cell as <see cref="LayoutDiagnosticCode.SurplusCell"/> when it holds
    /// text or has a background of its own; that code states the rule under which a row loses no
    /// cell.
    /// </remarks>
    /// <inheritdoc cref="Paragraph.Add(string, TextStyle)" path="/exception[@cref='T:System.ArgumentException']"/>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save for the reasons given on <see cref="AddCell(Cell)"/>.
    /// </exception>
    public Row AddCell(string text) => AddCell(new Cell(text));
}
