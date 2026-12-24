// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// An index the save builds from the entries it holds: for each term, the labels of the pages its
/// anchors are on, each a link to the place.
/// </summary>
/// <remarks>
/// <b>A line.</b> Each entry is one line, the term then a comma and the page labels separated by
/// commas, in ascending page order. An entry whose anchors fall on one page prints that label once,
/// and two pages that print the same label also print it once; the label is a link to the first
/// of the entry's anchors on the first of those pages, in the order the elements stand in the
/// document. A label is what <see cref="TextRun.PageReference(string, TextStyle)"/> prints, so a
/// page-label range shows its own label, and the labels settle in the layout passes a page
/// reference takes.
/// <para><b>The order.</b> The entries are sorted by term with <see cref="TermComparer"/>, ordinal
/// by default, which orders by UTF-16 code unit and is not a language's alphabetical order. A
/// comparer that treats two terms as equal leaves them in the order they were added. A line is
/// placed whole on the page that has room for it, and the index splits between two lines; a line
/// taller than a page is refused after the layout has started, so the document cannot be saved
/// again.</para>
/// <para><b>Tagging.</b> In a tagged document each line is a <c>P</c> structure element, with the
/// <see cref="IndexEntry.Language"/> of its entry as <c>/Lang</c> when it has one. The index
/// is not tagged as <c>Index</c> and the page labels are not <c>Reference</c> or <c>Link</c>
/// elements, because this library does not write that structure yet.</para>
/// <para><b>What the save refuses, before any layout, so the document can be saved once it is
/// changed.</b> It throws <see cref="InvalidOperationException"/> naming the index when the
/// document claims <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/> (the links would be
/// untagged, which ISO 14289-1, 7.18.5 does not allow, and the index cannot be tagged as one yet);
/// when it holds no entry; when <see cref="EntryStyle"/> sets <see cref="TextStyle.LinkUri"/> or
/// <see cref="TextStyle.LinkAnchor"/>; and, for an anchor of an entry, when no element of the
/// document holds that name or the name starts with the library's reserved prefix. A label that
/// prints nothing, because its range has neither digits nor a prefix, is refused after the layout,
/// as a page reference to it is.</para>
/// </remarks>
public sealed class IndexElement
{
    private readonly List<IndexEntry> _entries = [];
    private double _spaceAfter;
    private PageBreakMode _breakBefore;

    /// <summary>Creates an index with no entry.</summary>
    /// <remarks>An index with no entry is refused by the save; add entries with <see cref="Add(IndexEntry)"/>.</remarks>
    public IndexElement()
    {
    }

    /// <summary>The entries, in the order they were added.</summary>
    /// <remarks>
    /// A read-only view: adding after a save has started changes nothing it has already
    /// read. The order here is not the order printed; see <see cref="TermComparer"/>.
    /// </remarks>
    public IReadOnlyList<IndexEntry> Entries => _entries;

    /// <summary>Adds an entry. Returns this index for chaining.</summary>
    /// <remarks>
    /// <b>A null entry and a term already added are refused.</b> The method throws
    /// <see cref="ArgumentNullException"/> for a null entry and <see cref="ArgumentException"/>
    /// when an entry with the same term, compared ordinally, is already held, because two lines of
    /// one term would be two places to look. Give the second entry's anchors to the first instead.
    /// </remarks>
    /// <param name="entry">The entry to add.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An entry with the same term is already held.</exception>
    public IndexElement Add(IndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        foreach (var held in _entries)
            if (string.Equals(held.Term, entry.Term, StringComparison.Ordinal))
                throw new ArgumentException("An entry for this term is already in the index.", nameof(entry));
        _entries.Add(entry);
        return this;
    }

    /// <summary>Adds an entry for <paramref name="term"/>. Returns this index for chaining.</summary>
    /// <remarks>The same as <see cref="Add(IndexEntry)"/> with <c>new IndexEntry(term, anchors)</c>, with
    /// the refusals of both.</remarks>
    /// <param name="term">The text printed for the entry.</param>
    /// <param name="anchors">The anchors the term is found at.</param>
    /// <exception cref="ArgumentNullException"><paramref name="term"/> or <paramref name="anchors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The refusals of <see cref="IndexEntry.IndexEntry(string, string[])"/>, or an entry with the
    /// same term is already held.
    /// </exception>
    public IndexElement Add(string term, params string[] anchors) => Add(new IndexEntry(term, anchors));

    /// <summary>Orders the entries by term. Null, the default, is <see cref="StringComparer.Ordinal"/>.</summary>
    /// <remarks>
    /// <b>Nothing is refused here.</b> The comparer is called by the save, before any layout, and
    /// only when the index holds two entries or more. An exception it throws reaches the caller of
    /// the save inside an <see cref="InvalidOperationException"/>, as its
    /// <see cref="Exception.InnerException"/>, because the sort wraps it. No layout has started, so
    /// a later save calls the comparer again.
    /// <b>Do not pass</b> a comparer that is inconsistent, or that depends on state that changes
    /// during the save: the order of the printed lines is then unspecified.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the comparer throws; the exception it threw is the inner exception.
    /// </exception>
    public IComparer<string>? TermComparer { get; init; }

    /// <summary>The style of the lines. Null, the default, is <see cref="TextStyle.Default"/>.</summary>
    /// <remarks>
    /// <b>A style that sets a link is refused.</b> The save throws
    /// <see cref="InvalidOperationException"/> before any layout when
    /// <see cref="TextStyle.LinkUri"/> or <see cref="TextStyle.LinkAnchor"/> is set, because each
    /// page label is a link already and has one target. A style with a fallback chain is read as it
    /// is for a paragraph.
    /// <para><b>Do not leave it null</b> in a document that claims PDF/A: the default style is a
    /// Standard 14 font, which is not embedded, and the save reports it as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/>. Give it a style with an embedded font.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, as described above.
    /// </exception>
    public TextStyle? EntryStyle { get; init; }

    /// <summary>The gap, in points, between two lines. The default is 2.</summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>. A gap that does not fit below a line at
    /// the end of a page is dropped, as <see cref="Paragraph.SpaceAfter"/> is.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    public double EntrySpacing
    {
        get;
        init => field = LayoutValidation.SpaceAfter(value);
    } = 2;

    /// <summary>
    /// The gap, in points, between the index and the element the document places after it. The
    /// default, 0, leaves none.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>. The rule, where the gap is read and its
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

    /// <summary>Whether the index starts a new page, or the next right-hand page.</summary>
    /// <remarks>
    /// <b>An undefined value is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/>. The default, <see cref="PageBreakMode.None"/>,
    /// starts the index where the previous element ended. The rules are those of
    /// <see cref="Heading.BreakBefore"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is not one of the three
    /// <see cref="PageBreakMode"/> members.
    /// </exception>
    public PageBreakMode BreakBefore
    {
        get => _breakBefore;
        init => _breakBefore = PageBreakModes.Validate(value);
    }
}
