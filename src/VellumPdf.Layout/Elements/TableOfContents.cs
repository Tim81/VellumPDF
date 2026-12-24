// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A table of contents the save builds from the headings of the document: one line for each
/// listed heading, with its title, a leader and the label of the page the heading is on.
/// </summary>
/// <remarks>
/// <b>Which headings are listed.</b> A <see cref="Heading"/> added to the same document is listed
/// when its <see cref="Heading.InContents"/> is true and its <see cref="Heading.Level"/> is at
/// least 0 and below <see cref="Depth"/>, wherever it stands in the document, before the table or
/// after it. A negative level is never listed. The lines follow the order the headings were added
/// in, and each is indented by <see cref="IndentPerLevel"/> for each level.
/// <para><b>A line.</b> With <see cref="Document.HeadingNumbering"/> set, a line starts with the
/// number its heading draws, with <see cref="HeadingNumbering.Prefix"/> before it at level 0 and with
/// the suffix and title separator. The title follows: the heading's
/// bookmark title (<see cref="Heading.BookmarkTitle"/>, else <see cref="Heading.Text"/>). Number
/// and title are one link, and each control white-space character in them is read as a space. A
/// heading with <see cref="Heading.Numbered"/> false has no number, so its line has none. <b>Do not
/// put the number in <see cref="Heading.BookmarkTitle"/></b>: the line would print it twice. The
/// heading that titles the table is numbered like any other: set <see cref="Heading.Numbered"/>
/// false on it. The leader follows, then the label of
/// the heading's page as <see cref="TextRun.PageReference(string, TextStyle)"/> prints it, so a page-label range
/// shows its own label and the numbers settle in the same layout
/// passes a page reference takes. The number with the title, and the label, are both links to the heading. A heading
/// without an <see cref="Heading.Anchor"/> is given a destination the library names, so the file
/// holds one more entry in its named destinations for it; those names start with a prefix that a
/// caller's own anchors may not use. The page numbers of every line end at the same right edge,
/// whatever the level.</para>
/// <para><b>One line stays on one page.</b> A line is placed whole on the page that has room for it,
/// and the table splits between two lines, except as the next paragraph says. A line taller than a
/// page, which a long title in a large style can make, is refused after the layout has started, so
/// the document cannot be saved again.</para>
/// <para><b>A line stays with a deeper line after it.</b> A page does not end between a line and
/// a deeper one that follows it, nor inside a longer run of such lines: they start the next page
/// together. The table's first run is not kept, so this rule never takes the lines away from a
/// heading above the table; set <see cref="Heading.KeepWithNext"/> on that heading to keep the
/// first line with it. To start those lines on a new page, set <see cref="Heading.BreakBefore"/> on
/// the heading, or <see cref="BreakBefore"/> on the table when nothing stands above it. A run that
/// no empty page holds breaks where the room ends too, and no diagnostic reports either.</para>
/// <para><b>A table whose numbers never settle is refused.</b> Page numbers change how many
/// lines wrap, and that can move a heading to another page, so a label can alternate between two
/// values. When what a layout pass prints and links, for the page references and the indexes of the
/// same document taken together, repeats what a pass two or more passes back printed and linked,
/// or is still changing at the fifth pass, <see cref="Document.Save(System.IO.Stream)"/> throws
/// <see cref="InvalidOperationException"/> naming each line whose label differs between the passes
/// that repeat (or, at the fifth pass, between the last two), up to three, with the labels that
/// line alone read. For a heading with no anchor it names the heading by its title, and for one
/// with an anchor by that anchor. The layout had started, so the document cannot be saved
/// again.</para>
/// <para><b>A label that prints nothing is refused after the layout has started.</b> When the
/// page-label range of a heading's page has no numbering style and no prefix, its label is empty,
/// and once the labels settle the save throws <see cref="InvalidOperationException"/> naming the
/// heading by its title, or by its anchor when it has one. The layout had started, so the document
/// cannot be saved again.</para>
/// <para><b>Tagging.</b> In a tagged document each line is a <c>P</c> structure element with one
/// marked-content sequence, and the leader is drawn outside it as an artifact. The table is not
/// tagged as <c>TOC</c> and the lines are not <c>TOCI</c>, <c>Reference</c> or <c>Link</c>
/// elements, and the link annotations are not in the structure tree, because this library does
/// not write that structure yet.</para>
/// <para><b>What the save refuses, before any layout, so the document can be saved once it is
/// changed.</b> It throws <see cref="InvalidOperationException"/> naming the table when the
/// document claims <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>, because the links of
/// the lines would be untagged and ISO 14289-1, 7.18.5 does not allow that, and the table cannot
/// be tagged as a table of contents yet; when no heading is listed; when a listed heading's title
/// is empty or only white space, whether or not it is numbered; when <see cref="EntryStyle"/> or a style of
/// <see cref="LevelStyles"/> sets <see cref="TextStyle.LinkUri"/> or
/// <see cref="TextStyle.LinkAnchor"/>, because a line is always a link to its own heading; when the
/// indent of a level leaves the line no width; and when a user anchor, a link or a page reference
/// elsewhere in the document uses a name that starts with the library's reserved prefix, which is
/// raised for that element.</para>
/// </remarks>
public sealed class TableOfContents
{
    private int _depth = 3;
    private double _indentPerLevel = 14;
    private double _entrySpacing = 2;
    private double _spaceAfter;
    private TabLeader _leader = TabLeader.Dots;
    private PageBreakMode _breakBefore;
    private IReadOnlyList<TextStyle>? _levelStyles;

    /// <summary>Creates a table of contents with the defaults the properties name.</summary>
    public TableOfContents()
    {
    }

    /// <summary>The number of heading levels listed, counted from level 0. The default is 3.</summary>
    /// <remarks>
    /// <b>A depth below 1 or above 6 is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/>, because six is the deepest heading tag the
    /// library writes (<see cref="Heading.Level"/>). A depth of 2 lists the headings of level 0 and
    /// level 1.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is outside 1 to 6.
    /// </exception>
    public int Depth
    {
        get => _depth;
        init => _depth = value is >= 1 and <= 6
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "A table of contents lists 1 to 6 levels.");
    }

    /// <summary>The style of every line that <see cref="LevelStyles"/> does not give one.</summary>
    /// <remarks>
    /// Null, the default, is <see cref="TextStyle.Default"/>. The style is checked as the style of
    /// a paragraph is, from the save. <b>A style that sets a link is refused.</b> The save throws
    /// <see cref="InvalidOperationException"/> before any layout when
    /// <see cref="TextStyle.LinkUri"/> or <see cref="TextStyle.LinkAnchor"/> is set, because a line
    /// is a link to its heading already and a line has one target. A style with a fallback chain
    /// is read as it is for a paragraph. <b>A style whose font size is below what a leader needs,
    /// while <see cref="Leader"/> is not <see cref="TabLeader.None"/>, is refused</b> before any
    /// layout, with the message <see cref="Paragraph.TabStops"/> describes.
    /// <para><b>Do not leave it null</b> in a document that claims PDF/A: the default style is a
    /// Standard 14 font, which is not embedded, and the save reports it as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/>. Give it a style with an embedded font.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, as described above.
    /// </exception>
    public TextStyle? EntryStyle { get; init; }

    /// <summary>
    /// The style of the lines of each level, by level: the first item for level 0, the second for
    /// level 1. A level with no item uses <see cref="EntryStyle"/>.
    /// </summary>
    /// <remarks>
    /// <b>A null list item is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentException"/> naming the index, and copies the list, so changing the one
    /// you passed has no effect. Items past <see cref="Depth"/> are accepted and never used. The
    /// refusals of <see cref="EntryStyle"/> apply to each item, from the save.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor when an item is null.
    /// </exception>
    public IReadOnlyList<TextStyle>? LevelStyles
    {
        get => _levelStyles;
        init
        {
            if (value is null)
            {
                _levelStyles = null;
                return;
            }

            var copy = new TextStyle[value.Count];
            for (var i = 0; i < copy.Length; i++)
                copy[i] = value[i] ?? throw new ArgumentException(
                    $"Item {i.ToString(System.Globalization.CultureInfo.InvariantCulture)} of the level styles is null.",
                    nameof(value));
            _levelStyles = copy;
        }
    }

    /// <summary>
    /// How far, in points, each level is indented from the one above. The default is 14.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>. An indent so large that the deepest listed
    /// level leaves its line no width is refused by the save, before any layout, with
    /// <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    public double IndentPerLevel
    {
        get => _indentPerLevel;
        init => _indentPerLevel = double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "The indent must be a finite number of points, zero or more.");
    }

    /// <summary>What fills the space between a title and its page label. The default is dots.</summary>
    /// <remarks>
    /// <b>A value the enumeration does not name is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/>. <see cref="TabLeader.None"/> leaves the space
    /// empty. The leader is drawn as the leader of a <see cref="TabStop"/> is, and in a tagged
    /// document it is an artifact outside the line's marked content.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is not a defined
    /// <see cref="TabLeader"/>.
    /// </exception>
    public TabLeader Leader
    {
        get => _leader;
        init => _leader = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "The tab leader is not a defined value.");
    }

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
        get => _entrySpacing;
        init => _entrySpacing = LayoutValidation.SpaceAfter(value);
    }

    /// <summary>
    /// The gap, in points, between the table and the element the document places after it. The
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

    /// <summary>Whether the table starts a new page, or the next right-hand page.</summary>
    /// <remarks>
    /// <b>An undefined value is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/>. The default, <see cref="PageBreakMode.None"/>,
    /// starts the table where the previous element ended. The rules are those of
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
