// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The label ranges of one pass, keyed by the page index each starts at, and the label each page
/// reads (ISO 32000-2, 12.4.2). A range is a placement: it starts at the page the element after a
/// <see cref="PageBreak"/> lands on, so a map built from a pass's placements agrees with the pages
/// that pass drew.
/// </summary>
/// <remarks>
/// Indices are whatever the caller passes, so a map is consistent as long as its adds and its
/// lookups use the same base. A range that starts at an index that already has one replaces it,
/// and a lookup before the first range reads the implicit decimal numbering a viewer uses
/// without labels, which is what the kernel writes for page index 0 when no range starts there.
/// </remarks>
internal sealed class PageLabelMap
{
    // Ascending by start. A pass places pages in order, so Add only ever appends or replaces the
    // last entry.
    private readonly List<(int Start, PageLabelRange Range, int FirstNumber)> _ranges = [];

    internal bool IsEmpty => _ranges.Count == 0;

    /// <summary>
    /// The ranges, ascending by start. <c>FirstNumber</c> is the number of the start page: the
    /// range's own, or for a range that continues, the one worked out in <see cref="Add"/>.
    /// </summary>
    internal IReadOnlyList<(int Start, PageLabelRange Range, int FirstNumber)> Ranges => _ranges;

    /// <summary>
    /// Starts <paramref name="range"/> at <paramref name="start"/>. A range already there is
    /// replaced, which is the rule for two ranges that land on one page: the later one wins. A range
    /// that continues takes its number from the page before <paramref name="start"/>, so a range it
    /// replaces does not count.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="range"/> continues and its first number would pass
    /// <see cref="int.MaxValue"/>, or its first label 32,767 characters.
    /// </exception>
    internal void Add(int start, PageLabelRange range)
    {
        // Placements arrive in page order, so a start at or before the last one is the same page; a
        // start before it would be a placement out of order, which the loop cannot produce.
        if (_ranges.Count > 0 && _ranges[^1].Start >= start)
        {
            start = _ranges[^1].Start;
            _ranges.RemoveAt(_ranges.Count - 1);
        }

        _ranges.Add((start, range, range.ContinueNumbering ? NumberAfterPrevious(start, range) : range.FirstNumber));
    }

    // What to do about a number that a continued range leads to. It is found during the layout, so the
    // document is spent.
    private const string ContinuedFix =
        " Start an earlier range at a smaller number, or set firstNumber on this range instead of ContinueNumbering." +
        " The layout had started, so this document cannot be saved again: make the change in a new Document.";

    // The number of the page before the one at `start`, plus 1. With no range before, the page before
    // is numbered as a viewer numbers it without labels, its index plus 1.
    private int NumberAfterPrevious(int start, PageLabelRange range)
    {
        var number = _ranges.Count == 0
            ? (long)start + 1
            : (long)_ranges[^1].FirstNumber + (start - _ranges[^1].Start);

        var where = FormattableString.Invariant(
            $"The page-label range that starts at page {start + 1} continues the numbering, so it starts at number {number}");
        if (number > int.MaxValue)
            throw new InvalidOperationException(FormattableString.Invariant(
                $"{where}, above {int.MaxValue}, the largest number this library writes in /St.") + ContinuedFix);

        try
        {
            _ = PageLabelFormatter.Format(range.Style, range.Prefix, number);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"{where}, whose label would be longer than {PageLabelFormatter.MaxLength} characters, the most this library writes or prints for a label.") + ContinuedFix);
        }

        return (int)number;
    }

    /// <summary>
    /// The position in <see cref="Ranges"/> of the range the page at <paramref name="pageIndex"/>
    /// belongs to, or -1 when no range has started by then. A range is an occurrence: one instance
    /// that starts twice is two entries.
    /// </summary>
    internal int IndexAt(int pageIndex)
    {
        // The starts are ascending, so the last one at or before the page is found by bisection; a
        // band asks once per page and a document can hold thousands of ranges.
        int low = 0, high = _ranges.Count - 1, found = -1;
        while (low <= high)
        {
            var mid = low + (high - low) / 2;
            if (_ranges[mid].Start <= pageIndex)
            {
                found = mid;
                low = mid + 1;
            }
            else
                high = mid - 1;
        }

        return found;
    }

    /// <summary>
    /// The label of the page at <paramref name="pageIndex"/>: its range's prefix and numeral, or
    /// the decimal page number when no range has started yet.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The label would be longer than 32,767 characters, which a range whose first number is large
    /// reaches a few pages in.
    /// </exception>
    internal string LabelOf(int pageIndex)
    {
        var found = IndexAt(pageIndex);
        if (found < 0) return ((long)pageIndex + 1).ToString(CultureInfo.InvariantCulture);

        var (start, range, first) = _ranges[found];
        var number = (long)first + (pageIndex - start);
        try
        {
            return PageLabelFormatter.Format(range.Style, range.Prefix, number);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new InvalidOperationException(
                $"The label of page {pageIndex + 1} would be longer than {PageLabelFormatter.MaxLength} characters: " +
                $"its range starts at {first} and numbers up from there." +
                (range.ContinueNumbering ? ContinuedFix : " Start the range at a smaller number."));
        }
    }
}
