// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;

namespace VellumPdf.Layout.Core;

/// <summary>
/// Names the input a renderer cannot work with, at the point the renderer would otherwise give up.
///
/// A renderer that cannot place an element returns <c>Nothing</c>, and <c>DocumentRenderer</c> reads
/// that as "this element can never fit" and raises the too-tall message. For a font size of
/// <c>NaN</c> or a <c>ColSpan</c> of zero that message is wrong: the input is unusable, and
/// reducing the content or enlarging the page cannot help.
///
/// A check is made in the layout only where the input yields an invalid file or an exception, the
/// rule the <c>Document</c> remarks state, and it runs inside the element's own <c>Layout</c> call:
/// the font size and colour of text that is drawn, a <c>ColSpan</c> below one, a line separator's width, margins
/// and colour, a table cell's padding, a non-finite table border width, an image extent that is
/// zero or not finite. The other non-finite insets, indents, band heights and colours are not
/// checked here. A negative table border width, a table cell's text colour and a running band's
/// font size are refused where they are drawn, because a table or cell that is laid out and not
/// drawn writes none of them. <c>PdfCanvas</c> refuses what would be written as <c>NaN</c> or
/// <c>Infinity</c>.
///
/// What is left alone renders valid content, so refusing it would turn a working document into an
/// exception: a font size of zero or less, a <c>RowSpan</c> below one, a negative image extent, and
/// a positive-infinity image width, which the over-wide clamp resolves to the content box before
/// anything here sees it. Those are contract tightenings for the next major.
/// </summary>
internal static class LayoutValidation
{
    /// <summary>
    /// The magnitude below which <c>PdfCanvas</c>'s own number format writes the token <c>0</c>, or
    /// <c>-0</c> for a small negative: 5e-6 writes <c>0.00001</c>, 4.9e-6 writes <c>0</c>. The extent
    /// check tests this rather than equality with zero, because what makes the matrix singular is the
    /// token written, not the value held.
    /// </summary>
    private const double SmallestWrittenExtent = 5e-6;

    /// <summary>
    /// Returns <paramref name="count"/> when it is at least 1. Called from the line-count accessors
    /// of <see cref="Paragraph"/> so the refusal is raised at the call that wrote the value.
    /// </summary>
    internal static int MinLines(int count, string paramName) =>
        count >= 1
            ? count
            : throw new ArgumentOutOfRangeException(paramName, count, "A line count must be at least 1.");

    /// <summary>
    /// Returns <paramref name="value"/> when it is finite and not below zero (negative zero
    /// passes). Called from the <c>SpaceAfter</c> accessors of the block elements, so the refusal
    /// is raised at the call that wrote the value. There is no upper bound: a gap that does not
    /// fit in what is left of a page is dropped before anything is written, so no value reaches
    /// the content stream.
    /// </summary>
    internal static double SpaceAfter(double value) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value), value, "The space after an element must be finite and not negative.");

    /// <summary>
    /// Rejects a paragraph with a tab stop beyond the content width, before any layout runs.
    ///
    /// A stop beyond the width could only be reached by text that overflows the line, so it is a
    /// stop the caller cannot have meant. A stop counts as beyond only when it is past the width by
    /// the scale <c>PdfCanvas</c> writes (5e-6 points): two ways of computing one width, such as
    /// <c>Width - Left - Right</c> and <c>Width - (Left + Right)</c>, differ by a rounding step,
    /// and a stop placed at the right edge must not depend on which one the caller used.
    /// </summary>
    /// <param name="paragraph">The paragraph to check.</param>
    /// <param name="contentWidth">
    /// The width the paragraph's content is laid out in, with its margins taken off. A width that
    /// is not finite or not positive skips the check, because the margin refusals deal with it.
    /// </param>
    internal static void ValidateTabStops(Paragraph paragraph, double contentWidth)
    {
        var stops = paragraph.TabStops;
        if (stops is not { Count: > 0 })
            return;

        if (double.IsFinite(contentWidth) && contentWidth > 0)
        {
            foreach (var stop in stops)
            {
                if (stop.Position - contentWidth >= SmallestWrittenExtent)
                {
                    var at = Format(stop.Position);
                    var width = Format(contentWidth);

                    // Two numbers that print alike would read as a stop inside the width.
                    if (at == width)
                    {
                        at = stop.Position.ToString("R", CultureInfo.InvariantCulture);
                        width = contentWidth.ToString("R", CultureInfo.InvariantCulture);
                    }

                    throw new InvalidOperationException(
                        $"A paragraph has a tab stop at {at} points, beyond its content " +
                        $"width of {width} points (the page width less the margins). " +
                        "A tab stop must lie within the content width.");
                }
            }
        }
    }

    /// <summary>
    /// Rejects a paragraph with a leader tab stop and a run whose font size the leader cannot be
    /// drawn at.
    ///
    /// A leader is stroked with a line width and a dash pattern that are fractions of the font
    /// size. A size of zero or less, or one so small that a number the leader writes formats as
    /// <c>0</c>, gives a negative or zero line width (ISO 32000-2, 8.4.3.2 needs a non-negative
    /// one) or a dash array that is negative or all zeros (8.4.3.6 needs non-negative numbers, not
    /// all zero). The number checked is the one written, as for <see cref="ValidateImageExtent"/>.
    /// The line width is the smallest number a leader writes for any kind, and the dash lengths and
    /// the period are larger multiples of the size, so one check on the width covers every number.
    /// Every run of the paragraph is checked, because the leader takes its size from the text after
    /// the tab.
    ///
    /// It runs before layout for a paragraph the document lays out itself, and again when a
    /// <c>ParagraphRenderer</c> builds its wrap, which is the only place a renderer of the
    /// caller's meets it.
    /// </summary>
    /// <param name="paragraph">The paragraph to check.</param>
    internal static void ValidateLeaderSizes(Paragraph paragraph)
    {
        var stops = paragraph.TabStops;
        if (stops is not { Count: > 0 } || !stops.Any(s => s.Leader != TabLeader.None))
            return;

        var smallest = SmallestWrittenExtent / Rendering.ParagraphRenderer.LeaderWidthFactor;
        for (var i = 0; i < paragraph.Runs.Count; i++)
        {
            var run = paragraph.Runs[i];

            // A reference holds text, its label, whatever it will turn out to be.
            if (run.Style is null || !run.HoldsText)
                continue;

            var size = run.Style.FontSize;
            if (!(size >= smallest))
            {
                throw new InvalidOperationException(
                    $"Run {i} of a paragraph with a leader tab stop has a font size of {Format(size)}, " +
                    "which a leader cannot be drawn at: its line width and dash lengths are fractions of " +
                    "the size and would be written as zero or less. A leader needs a font size of at " +
                    $"least {Format(smallest)} points; use a larger size, or a stop with no leader.");
            }
        }
    }

    /// <summary>
    /// Rejects a text style whose font size is not a finite number.
    ///
    /// The three non-finite values take different routes: a NaN size makes every height comparison
    /// false, so the renderer reports placing nothing; a positive-infinity size reports a height
    /// larger than any page; a negative-infinity size is clamped to zero by the line-height maximum
    /// and would write <c>/F1 -Infinity Tf</c>, which is not a PDF number.
    /// </summary>
    internal static void ValidateStyle(TextStyle style, string owner)
    {
        ValidateFontSize(style, owner);
        ValidateColor(style.Color, owner, "text colour");
    }

    /// <summary>
    /// True when <see cref="ValidateStyle"/> would accept every run of <paramref name="runs"/> that
    /// holds text, answered without throwing. A run with a null style that holds text counts as
    /// refused, because the wrap refuses it.
    /// </summary>
    /// <remarks>
    /// For a caller that must know, before it lets text be laid out, whether the layout would raise
    /// a refusal it has not raised so far. It reads the same two tests as
    /// <see cref="ValidateStyle"/> (a finite font size, a finite colour channel) on the runs that
    /// hold text. It is stricter than the walk: a run of only white space holds text and is read
    /// here, although the wrap yields no fragment for it and the walk never reads its style. A
    /// caller that tests with it keeps the layout it had for such a run, which is the safe side. A
    /// run with no text at all is not read.
    /// </remarks>
    internal static bool AreRunStylesAccepted(IReadOnlyList<TextRun> runs)
    {
        foreach (var run in runs)
        {
            if (run.Text.Length == 0) continue;
            if (run.Style is not { } style) return false;
            if (!double.IsFinite(style.FontSize)
                || !double.IsFinite(style.Color.R)
                || !double.IsFinite(style.Color.G)
                || !double.IsFinite(style.Color.B))
                return false;
        }

        return true;
    }

    /// <summary>
    /// True when <see cref="ValidateStyle"/> would accept <paramref name="style"/>, answered
    /// without throwing: a finite font size and a finite colour channel.
    /// </summary>
    internal static bool IsStyleAccepted(TextStyle style) =>
        double.IsFinite(style.FontSize)
        && double.IsFinite(style.Color.R)
        && double.IsFinite(style.Color.G)
        && double.IsFinite(style.Color.B);

    /// <summary>
    /// The font-size half of <see cref="ValidateStyle"/>, for the callers that check a colour only
    /// where it is written: a running band and a table cell.
    /// </summary>
    internal static void ValidateFontSize(TextStyle style, string owner)
    {
        // Non-finite only, deliberately. A font size of zero or less renders today and reaches the
        // stream verbatim -- "/F1 0 Tf" at zero, "/F1 -12 Tf" at -12 -- a valid operator either
        // way, so refusing it would turn a working document into an exception. Deferred.
        //
        // Leading is not checked: EffectiveLeading derives any non-finite leading from the font size.
        if (!double.IsFinite(style.FontSize))
        {
            throw new InvalidOperationException(
                $"{owner} has a font size of {Format(style.FontSize)}, which cannot be laid out. " +
                "A font size must be a finite number.");
        }
    }

    /// <summary>
    /// Rejects a colour with a channel that is not a finite number. A channel is written straight
    /// into an <c>rg</c> or <c>RG</c> operand, so <c>NaN</c> reached the stream as <c>NaN 0 0 rg</c>
    /// and infinity as <c>Infinity 0 0 rg</c>, neither of which is a PDF number.
    ///
    /// Finite is all this checks. A channel outside 0 to 1 still parses and renders, so refusing it
    /// would turn a working document into an exception; the range is documented on the colour
    /// types and its refusal is deferred to the next major. <c>PdfCanvas</c> refuses the same values
    /// when it writes the operand; this check names the element the caller wrote.
    /// </summary>
    /// <param name="color">The colour to check.</param>
    /// <param name="owner">What the colour belongs to, such as <c>A line separator</c>.</param>
    /// <param name="what">Which colour it is, such as <c>colour</c> or <c>border colour</c>.</param>
    internal static void ValidateColor(ColorRgb color, string owner, string what)
    {
        var channel = !double.IsFinite(color.R) ? ("red", color.R)
            : !double.IsFinite(color.G) ? ("green", color.G)
            : !double.IsFinite(color.B) ? ("blue", color.B)
            : default;
        if (channel.Item1 is null) return;

        throw new InvalidOperationException(
            $"{owner} has a {what} whose {channel.Item1} channel is {Format(channel.Item2)}, " +
            "which cannot be written to a content stream. Every colour channel must be a finite number.");
    }


    /// <summary>
    /// Rejects a cell that covers less than one column, or whose padding is not finite.
    ///
    /// The grid resolver takes the column count from the widest row's span sum, so a
    /// <c>ColSpan</c> of zero can leave it at zero: no width is allocated, nothing can be drawn,
    /// and the table reports that it placed nothing, which the caller saw as the too-tall message.
    /// In a row that does not set the column count, the same cell was instead dropped silently,
    /// with the rest of the table rendering normally.
    /// </summary>
    /// <param name="cell">The cell to check.</param>
    /// <param name="rowIndex">The row's index in the table.</param>
    /// <param name="cellIndex">
    /// The cell's index within its row <em>as the caller wrote it</em>, not the column it landed in.
    /// The two diverge as soon as an earlier cell spans more than one column, and naming the column
    /// would point the caller at a cell they never wrote.
    /// </param>
    internal static void ValidateCell(Cell cell, int rowIndex, int cellIndex)
    {
        // ColSpan only: a RowSpan below one renders, because nothing derives the column count from it.
        if (cell.ColSpan < 1)
        {
            throw new InvalidOperationException(
                $"Table row {rowIndex}, cell {cellIndex} has a ColSpan of {cell.ColSpan}. " +
                "A span must cover at least one column.");
        }

        ValidateInsets(cell.Padding, $"Table row {rowIndex}, cell {cellIndex}");

        // The background colour is not checked here; the canvas refuses a non-finite channel where it
        // is written.
    }

    /// <summary>
    /// Rejects an image whose drawn extent is written as zero, or is not finite.
    ///
    /// A zero extent gives a transformation matrix with no inverse: a zero width writes
    /// <c>0 0 0 0 10 390 cm</c>. ISO 32000-2, 8.3.4, NOTE 3 records that such a matrix has no
    /// unique inverse and that painting through one "can result in unpredictable behaviour"; the note
    /// is informative. A non-finite extent writes <c>NaN 0 0 NaN 10 NaN cm</c>, which is not a PDF
    /// number at all.
    /// </summary>
    internal static void ValidateImageExtent(double width, double height)
    {
        Check(width, "width");
        Check(height, "height");

        static void Check(double value, string which)
        {
            if (double.IsFinite(value) && Math.Abs(value) >= SmallestWrittenExtent) return;

            // No "leave it unset" advice: margins that consume the content box can reach zero
            // while the property was never set.
            throw new InvalidOperationException(
                $"An image would be drawn with a {which} of {Format(value)}, which cannot be " +
                $"painted. A drawn {which} must be finite and at least " +
                $"{Format(SmallestWrittenExtent)} points in magnitude; anything smaller is written " +
                "as zero, giving a transformation matrix with no inverse.");
        }
    }

    /// <summary>
    /// Rejects a non-finite line width, which reaches the stream as <c>NaN w</c>, and a negative
    /// one, which reaches it as <c>-3 w</c>.
    ///
    /// ISO 32000-2, 8.4.3.2 (Line width) says the operand "shall be a non-negative number", so a
    /// negative width is a non-conforming operand even though it parses. That is why this refuses
    /// it where the neighbouring out-of-range inputs, such as a colour channel above 1, are only
    /// documented (the one exception is a row background, which <c>TableElement.Add(Row)</c>
    /// refuses at the call): those render a valid file, and this writes an operand the standard
    /// forbids.
    ///
    /// Zero is left alone, unlike an image extent: <c>0 w</c> is a defined operator asking for the
    /// thinnest line the device renders, not a degenerate matrix. The same clause says such lines
    /// "should not be used" because the result is device-dependent, which is a caller warning
    /// rather than a refusal and is carried by the member documentation.
    /// </summary>
    internal static void ValidateLineWidth(double width, string owner)
    {
        ValidateLineWidthIsFinite(width, owner);

        if (width < 0)
        {
            throw new InvalidOperationException(
                $"{owner} has a line width of {Format(width)}, which cannot be drawn. " +
                "A line width must not be negative (ISO 32000-2, 8.4.3.2).");
        }
    }

    /// <summary>
    /// The finite half of <see cref="ValidateLineWidth"/>, for a caller that checks the sign where the
    /// width is written: a table's border width, whose sign is checked only where a cell border is drawn.
    /// </summary>
    internal static void ValidateLineWidthIsFinite(double width, string owner)
    {
        if (!double.IsFinite(width))
        {
            throw new InvalidOperationException(
                $"{owner} has a line width of {Format(width)}, which cannot be drawn. " +
                "A line width must be a finite number.");
        }
    }

    /// <summary>
    /// Rejects insets that are not finite, for the two elements where such an inset yields an invalid
    /// file or an exception for every edge and every one of <c>NaN</c>, positive and negative
    /// infinity: a line separator's margins and a table cell's padding. Every other inset is not
    /// checked here.
    /// </summary>
    internal static void ValidateInsets(EdgeInsets insets, string owner)
    {
        if (!double.IsFinite(insets.Left) || !double.IsFinite(insets.Top) ||
            !double.IsFinite(insets.Right) || !double.IsFinite(insets.Bottom))
        {
            throw new InvalidOperationException(
                $"{owner} has a non-finite inset. Every inset must be a finite number.");
        }
    }

    /// <summary>
    /// Rejects a table that resolves to no columns. This is the third refusal #481 names, and the
    /// one route to it that no span check covers: a table with no rows, or whose rows hold no
    /// cells, reaches a column count of zero without any bad <c>ColSpan</c>.
    /// </summary>
    internal static void ValidateColumnCount(int columnCount)
    {
        if (columnCount < 1)
        {
            throw new InvalidOperationException(
                "A table resolved to no columns, so it has nothing to draw. " +
                "Add a row holding at least one cell.");
        }
    }

    /// <summary>
    /// Rejects a row background whose channel is not a number from 0 to 1, the DeviceRGB component
    /// range of ISO 32000-2:2020, 8.6.4.3. The value is tested as given, not as the token
    /// <c>PdfCanvas</c> would write, so 1.000001 is refused although it is written as <c>1</c>.
    /// </summary>
    /// <param name="color">The row's background, or null for none.</param>
    /// <param name="paramName">The name of the parameter the row arrived through.</param>
    internal static void ValidateRowBackground(ColorRgb? color, string paramName)
    {
        if (color is not { } c) return;

        var channel = !IsUnit(c.R) ? ("red", c.R)
            : !IsUnit(c.G) ? ("green", c.G)
            : !IsUnit(c.B) ? ("blue", c.B)
            : default;
        if (channel.Item1 is null) return;

        throw new ArgumentOutOfRangeException(
            paramName,
            channel.Item2,
            $"The row's background has a {channel.Item1} channel of {FormatExact(channel.Item2)}. " +
            "ISO 32000-2:2020, 8.6.4.3 says each DeviceRGB component is a number from 0.0 to 1.0.");

        static bool IsUnit(double value) => value is >= 0 and <= 1;
    }

    /// <summary>
    /// Refuses a channel that is not a finite number from 0 to 1, where the member that takes the
    /// colour is set, with <see cref="ArgumentOutOfRangeException"/> naming it.
    /// </summary>
    internal static ColorRgb ValidateUnitColor(ColorRgb color, string paramName)
    {
        var channel = !IsUnit(color.R) ? ("red", color.R)
            : !IsUnit(color.G) ? ("green", color.G)
            : !IsUnit(color.B) ? ("blue", color.B)
            : default;
        if (channel.Item1 is null) return color;

        throw new ArgumentOutOfRangeException(
            paramName,
            channel.Item2,
            $"The colour has a {channel.Item1} channel of {FormatExact(channel.Item2)}. " +
            "ISO 32000-2:2020, 8.6.4.3 says each DeviceRGB component is a number from 0.0 to 1.0.");

        static bool IsUnit(double value) => value is >= 0 and <= 1;
    }

    /// <summary>
    /// Rejects the text colour of a table cell's run when a channel is not a number from 0 to 1,
    /// the DeviceRGB component range of ISO 32000-2:2020, 8.6.4.3. NaN and the infinities are
    /// outside it. The value is tested as given, not as the token <c>PdfCanvas</c> would write.
    /// </summary>
    internal static void ValidateRunColor(ColorRgb color, int index, string paramName)
    {
        var channel = !IsUnit(color.R) ? ("red", color.R)
            : !IsUnit(color.G) ? ("green", color.G)
            : !IsUnit(color.B) ? ("blue", color.B)
            : default;
        if (channel.Item1 is null) return;

        throw new ArgumentOutOfRangeException(
            paramName,
            channel.Item2,
            $"The style of the run at index {index} has a {channel.Item1} channel of " +
            $"{FormatExact(channel.Item2)}. ISO 32000-2:2020, 8.6.4.3 says each DeviceRGB component " +
            "is a number from 0.0 to 1.0.");

        static bool IsUnit(double value) => value is >= 0 and <= 1;
    }

    /// <summary>
    /// Renders a rejected number for a message. <c>NaN</c> and the infinities are the values this
    /// exists for and they have no useful "0.##" form, so they are named rather than formatted.
    /// </summary>
    private static string Format(double value) =>
        double.IsNaN(value) ? "NaN"
        : double.IsPositiveInfinity(value) ? "positive infinity"
        : double.IsNegativeInfinity(value) ? "negative infinity"
        : value.ToString("0.#######", CultureInfo.InvariantCulture);

    /// <summary>
    /// Renders a rejected number exactly, so a value that <see cref="Format"/> would round to zero
    /// is still told apart from zero.
    /// </summary>
    private static string FormatExact(double value) =>
        double.IsFinite(value)
            ? value.ToString("R", CultureInfo.InvariantCulture)
            : Format(value);
}
