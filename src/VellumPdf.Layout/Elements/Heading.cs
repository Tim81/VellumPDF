// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A paragraph that also registers a document bookmark (outline entry) at the
/// position where it is drawn. The bookmark title defaults to the heading text.
/// </summary>
/// <remarks>
/// Laid out by the same code as <see cref="Paragraph"/>, so wrapping and
/// <see cref="HorizontalAlignment.Justify"/> behave the same. Every heading also adds a bookmark
/// and, in a tagged document, an <c>Hn</c> structure element chosen by <see cref="Level"/>.
/// <para>A heading holds one string in one style, or a sequence of <see cref="TextRun"/>s that
/// style and link parts of it, as a <see cref="Paragraph"/> does; see <see cref="Runs"/>. Runs
/// are drawn as the <see cref="Paragraph"/> remarks describe, including that a run boundary
/// draws a space only where the text has one. However many runs it holds, a tagged document gets
/// one structure element for the heading.</para>
/// </remarks>
public sealed class Heading
{
    /// <summary>Heading text (also used as the bookmark title unless <see cref="BookmarkTitle"/> is set).</summary>
    /// <remarks>
    /// Never null; the constructors refuse a null. White space is drawn as on
    /// <see cref="Paragraph"/>. An empty string draws no text, but the heading still adds a
    /// bookmark, titled by <see cref="BookmarkTitle"/> or else empty, and, in a tagged document,
    /// its structure element.
    /// <para>On a heading built from runs this is the text of every run, concatenated in order and
    /// as stored, as <see cref="Paragraph.Text"/> is. The bookmark title is that string, so the
    /// runs <c>De </c>, <c>Save</c> and <c>-methode</c> give <c>De Save-methode</c>. Nothing is
    /// added at a run boundary and nothing is collapsed, whatever is drawn there. A run with
    /// <see cref="TextRun.ActualText"/> gives the bookmark, and a band's <c>{chapter}</c>, that
    /// value in place of its text; this property keeps the text.</para>
    /// <para><b>An unpaired surrogate in a Standard 14 font gives the outline title U+FFFD.</b> The
    /// title is a text string (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot
    /// be part of, and the save succeeds, unless a running band prints the title in an embedded
    /// font, as below. In an embedded font the save throws, as below. <b>Do not pass</b> one:
    /// version 3.0 will refuse it in both.</para>
    /// <para><b>Under a PDF/A-2 claim an outline title taken from this text that is over 32,767 bytes as written is
    /// refused by the save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for the outline title over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the text holds an unpaired surrogate and is measured in an embedded
    /// font; see <see cref="TextStyle.FontRef"/>. A pair split between two runs that share one
    /// style instance is joined and does not throw. It is also raised, whatever font the heading is
    /// set in, when this is the title of a level-0 heading that a running band prints through
    /// <see cref="RunningBand.ChapterToken"/> in an embedded font.
    /// </exception>
    public string Text { get; }

    /// <summary>The heading's text style.</summary>
    /// <remarks>
    /// A null style passed to the string constructor becomes 14pt Helvetica; any other is stored as
    /// given. Refusals on size, leading, font and text colour are on <see cref="TextStyle"/> and
    /// are raised from the save.
    /// <para>On a heading built from runs this is the style of the first run, as
    /// <see cref="Paragraph.Style"/> is. It only reports that run: each run is drawn in its own
    /// style, and the save does not check the style of a run that draws no text, one that is
    /// empty or holds only white space, unless the document numbers this heading: the number is
    /// drawn in the style of the first run, so then its size, colour and
    /// <see cref="VellumPdf.Fonts.Standard14"/> value are checked as for a run that draws text, see
    /// <see cref="HeadingNumbering"/>. With <see cref="Document.KeepSpacesInTheirRun"/> a run of
    /// white space alone that stands between two words is checked too. A heading built from an empty sequence has the 14pt
    /// Helvetica style of an empty string heading.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style's size or leading is refused, or a channel of its text
    /// colour is not finite; see <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/>
    /// and <see cref="TextStyle.Color"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value
    /// the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>. A heading the document numbers is refused earlier, as
    /// <see cref="InvalidOperationException"/>; see <see cref="HeadingNumbering"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the heading's text holds an unpaired surrogate and is measured in
    /// an embedded font; see <see cref="TextStyle.FontRef"/>.
    /// </exception>
    public TextStyle Style => _runs[0].Style;

    /// <summary>Outline nesting level: 0 = top-level, 1 = sub-heading, etc.</summary>
    /// <remarks>
    /// Zero-based: level 0 is tagged <c>H1</c>, level 4 is <c>H5</c>, and every level at or
    /// above 5 is tagged <c>H6</c>. That ceiling is this library's, not the format's: ISO 32000-2
    /// Table 366 defines <c>Hn</c> for any unsigned integer from 1 upward. Its NOTE 2 says
    /// <c>H7</c> can be used for a seventh-level heading. That note is informative, not a
    /// requirement.
    /// <para><b>Attention</b>: a negative level is <b>not</b> refused by a document without
    /// <see cref="Document.HeadingNumbering"/>, unless the heading is numbered and sets
    /// <see cref="Numbering"/>, and it does not clamp the way you would expect. The
    /// mapping's catch-all sends it to <c>H6</c>, the deepest tag, where you almost certainly meant
    /// the shallowest. A later major version will reject it.</para>
    /// <para><b>With <see cref="Document.HeadingNumbering"/> set, a numbered heading at a level
    /// below 0 or above 5 is refused</b> by the save, before any layout, with
    /// <see cref="InvalidOperationException"/> naming the heading; under
    /// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/> a level that skips is refused for
    /// every heading. <b>A heading with <see cref="Numbered"/> false is not refused for its
    /// level</b>: the refusal exists because no number can be composed for such a level, and that
    /// heading gets none. It is tagged as without numbering, <c>H6</c> for a level below 0 or above
    /// 4, and under PDF/UA-1 the level check still reads it.</para>
    /// <para><b>A numbered heading at level 1 to 5 that sets <see cref="Numbering"/> is refused</b> by
    /// the save, before any layout, with <see cref="InvalidOperationException"/>.</para>
    /// <para><b>Under PDF/UA-1 the save reports a level that breaks ISO 14289-1, 7.4.2.</b> A
    /// heading that is the first one in the document and whose tag is not <c>H1</c>, or whose tag is
    /// more than one level below the tag of the heading added before it (levels 0, 2 give
    /// <c>H1</c>, <c>H3</c>), is listed in <see cref="Document.Diagnostics"/> as
    /// <see cref="LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa"/>, and
    /// <see cref="Document.StrictDiagnostics"/> refuses the save. The heading is written as given,
    /// with the tag its level maps to. Only a heading added with <see cref="Document.Add(Heading)"/>
    /// is read, in the order added. PDF/A-2a and an unclaimed document report nothing. <b>Do not
    /// pass</b> such a level under PDF/UA-1; a later major version refuses it.</para>
    /// <para>The raw value also reaches the outline builder, which hangs this heading's bookmark
    /// under the most recent earlier heading whose level is exactly one less, and puts it at the
    /// top level when there is none. A level 0 heading is always at the top level, also after a
    /// level -1 heading; see <see cref="DrawContext.AddOutlineEntry(string, int, double)"/>. So a level
    /// expresses depth only where the heading above it is one shallower: after a level 0 heading,
    /// levels 5 and 500 both land at the top level, beside it rather than under it. Every level
    /// from 5 upward is the same <c>H6</c> tag as well, so assistive technology cannot tell them
    /// apart either. Do not use a large level to express depth.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, before any layout, when <see cref="Document.HeadingNumbering"/> is set
    /// and the heading is numbered at a level below 0 or above 5, or sets <see cref="Numbering"/> at
    /// level 1 to 5, or the document is <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/> and this
    /// heading's tag skips a level; see <see cref="HeadingNumbering"/>. It is also raised when
    /// <see cref="Document.HeadingNumbering"/> is not set and a numbered heading sets
    /// <see cref="Numbering"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the same calls, not from this property, when
    /// <see cref="Document.StrictDiagnostics"/> is set, the document is
    /// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/> and a level breaks ISO 14289-1, 7.4.2
    /// as described above. The refusal comes before any layout, so the same document saves once
    /// <see cref="Document.StrictDiagnostics"/> is off.
    /// </exception>
    public int Level { get; init; }

    /// <summary>
    /// Override the bookmark title. When null the heading text is used.
    /// </summary>
    /// <remarks>
    /// Null means use <see cref="Text"/>, with the <see cref="TextRun.ActualText"/> of a run that
    /// has one in place of its text. Empty is an empty bookmark title.
    /// <para><b>An unpaired surrogate in the outline is written as U+FFFD.</b> The title is a
    /// text string (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot be part of.
    /// <b>Do not pass</b> one: it is substituted today, and version 3.0 will refuse it. A heading
    /// whose <see cref="Text"/> holds one is a different case, which <see cref="Text"/> describes: in
    /// an embedded font the save throws, and in a Standard 14 font it succeeds and, when this
    /// property is null, the outline title taken from <see cref="Text"/> gets U+FFFD, apart from the
    /// band case <see cref="Text"/> names.</para>
    /// <para><b>An unpaired surrogate is refused where a band prints the title.</b> When
    /// the heading is level 0 and a band sets <see cref="RunningBand.ChapterToken"/> and holds
    /// <c>{chapter}</c> in an embedded font, the save throws <see cref="ArgumentException"/>,
    /// whatever font the heading is set in. A document without such a band saves it. The same
    /// band throws <see cref="InvalidOperationException"/> when a template repeats
    /// <c>{chapter}</c> so often that the titles it prints add up to more than
    /// <see cref="int.MaxValue"/> characters; see <see cref="RunningBand.ChapterToken"/>.</para>
    /// <para><b>A page reference leaves a gap in the title.</b> The title is built from the text of
    /// the runs, and a <see cref="TextRun.PageReference(string, TextStyle)"/> has none, so the runs
    /// "See " and " end" around a reference give the title <c>See</c> and <c>end</c> joined by two
    /// spaces. Set this property to give the outline the title you want.</para>
    /// <para>With <see cref="Document.HeadingNumbering"/> on, a null value gives an outline title of
    /// the number, its suffix, <see cref="HeadingNumbering.TitleSeparator"/> and the text, with
    /// <see cref="HeadingNumbering.Prefix"/> before the number at level 0. A value
    /// set here is used as given, without the number. A <see cref="TableOfContents"/> line prints the
    /// number, with its prefix, before either, so <b>do not put the number in this property</b>.</para>
    /// <para><b>Under a PDF/A-2 claim an outline title, from this property or from the text, over 32,767 bytes as
    /// written is refused by the save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for the outline title over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, as described above.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, as described above.
    /// </exception>
    public string? BookmarkTitle { get; init; }

    /// <summary>
    /// Whether the heading takes part in <see cref="Document.HeadingNumbering"/>. The default,
    /// <see langword="true"/>, numbers it. With <see langword="false"/> it gets no number and does
    /// not advance any counter, so the next numbered heading continues where the last one stopped.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused by this setter.</b> A heading with this false is not refused for a
    /// level below 0 or above 5, because it gets no number to compose from the level. Without a
    /// <see cref="Document.HeadingNumbering"/> the property matters only on a heading that sets
    /// <see cref="Numbering"/>: true is refused, false saves. With it false,
    /// <see cref="Numbering"/> is ignored. A <see cref="TableOfContents"/> line prints the number of a numbered heading and none for a heading
    /// with this false: set it false on the heading that titles the contents. A heading with this false is still read by the
    /// level check of a PDF/UA-1 document (see <see cref="HeadingNumbering"/>), and a
    /// <see cref="TextRun.HeadingReference(string, TextStyle, bool)"/> to its anchor is refused at the
    /// save, because it has no number to print.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, before any layout, when <see cref="Document.HeadingNumbering"/> is set
    /// and this is <see langword="true"/> on a heading that is refused as numbered (see
    /// <see cref="HeadingNumbering"/>), when it is not set and this is <see langword="true"/> on a
    /// heading that sets <see cref="Numbering"/>, or when a heading reference names this heading's
    /// anchor while this is <see langword="false"/>.
    /// </exception>
    public bool Numbered { get; init; } = true;

    /// <summary>Whether the heading's bookmark is shown open (the default) or closed in the outline.</summary>
    /// <remarks>
    /// <b>No value is refused.</b> The value takes effect only when the bookmark gets children: a
    /// later bookmark at exactly <see cref="Level"/> + 1 whose most recent earlier bookmark at
    /// <see cref="Level"/> is this one, whether from a heading or from a custom renderer's
    /// <see cref="DrawContext.AddOutlineEntry(string, int, double, bool)"/>. Level 0 is always
    /// top-level and never has a parent, so a bookmark at level -1 never gets children: the
    /// bookmarks after it at level 0 sit beside it. Without children the bookmark has no
    /// <c>/Count</c>, because ISO 32000-2:2020, Table 151, requires it only for an item with
    /// descendants, and the value is not written. A closed bookmark writes a negative
    /// <c>/Count</c>.
    /// <para>A heading that splits across pages has one bookmark, and it carries this value.</para>
    /// </remarks>
    public bool BookmarkExpanded { get; init; } = true;

    /// <summary>Margins around the heading.</summary>
    /// <inheritdoc cref="Paragraph.Margins" path="/remarks"/>
    /// <inheritdoc cref="Paragraph.Margins" path="/exception"/>
    public EdgeInsets Margins { get; init; } = EdgeInsets.Zero;

    /// <summary>Whether the heading starts a new page, or the next right-hand page.</summary>
    /// <remarks>
    /// <b>An undefined value is refused.</b> A number <see cref="PageBreakMode"/> does not name
    /// makes this <c>init</c> accessor throw <see cref="ArgumentOutOfRangeException"/>. The
    /// default, <see cref="PageBreakMode.None"/>, starts the element where the previous one ended.
    /// <para>It is honoured when the heading is added with <see cref="Document.Add(Heading)"/>; its
    /// renderer is internal, so there is no other route. The overflow of a split heading and the
    /// paragraph the heading draws its text with never break. See <see cref="PageBreakMode"/> for
    /// what else is ignored and how parity is counted, and <see cref="PageBreak"/> for how breaks
    /// combine.</para>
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
    /// Whether the heading stays on the page the next element starts on. The default,
    /// <see langword="false"/>, places the heading without looking at what follows.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused, and a request the pages cannot hold is dropped and reported, not
    /// thrown.</b> The group, the order in which requests are dropped, the diagnostic and the extra
    /// layout are those of <see cref="Paragraph.KeepWithNext"/>.
    /// <para>The flag is read from a heading added with <see cref="Document.Add(Heading)"/>; its
    /// renderer is internal, so there is no other route. It is ignored on the overflow of a split
    /// heading.</para>
    /// </remarks>
    public bool KeepWithNext { get; init; }

    /// <summary>
    /// Whether the heading moves whole to the next page instead of splitting across two, when it
    /// fits there. The default, <see langword="false"/>, splits it wherever the page ends.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused, and a heading that cannot be kept whole is split and reported.</b> A
    /// heading that would split below the top of a page moves to the top of the next one when it
    /// fits on an empty page. When it does not fit on an empty page, or already starts at the top
    /// of one, it splits as it would without this flag, and the save lists
    /// <see cref="LayoutDiagnosticCode.KeepTogetherRelaxed"/>, a warning, against it. A heading
    /// has no line counts, so one that splits is cut where the page ends.
    /// <para>The flag is read from a heading added with <see cref="Document.Add(Heading)"/>, and
    /// ignored on the overflow of a split heading. The extra layout it costs is that of
    /// <see cref="Paragraph.KeepTogether"/>.</para>
    /// </remarks>
    public bool KeepTogether { get; init; }

    /// <summary>
    /// A name that a link or an outside reference can jump to: the save adds a named destination at
    /// the first line of this heading. <see langword="null"/>, the default, adds none.
    /// </summary>
    /// <remarks>
    /// The rule, the refusals and the position are those of <see cref="Paragraph.Anchor"/>. A
    /// heading that splits across pages is anchored on the page its first line is on.
    /// <para>A <see cref="TextStyle.LinkAnchor"/> or a
    /// <see cref="TextRun.PageReference(string, TextStyle)"/> names an anchor; the refusals and
    /// their limits are on <see cref="TextStyle.LinkAnchor"/>. A reference prints the page this
    /// element's first line is on.</para>
    /// </remarks>
    /// <inheritdoc cref="Paragraph.Anchor" path="/exception"/>
    public string? Anchor
    {
        get => _anchor;
        init => _anchor = AnchorNames.Validate(value);
    }

    private string? _anchor;

    /// <summary>
    /// Whether a <see cref="TableOfContents"/> of the document lists this heading. The default,
    /// <see langword="true"/>, lists it.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused here.</b> Any value is accepted, and a table of contents that lists no
    /// heading because every one is excluded or out of its depth is refused by the save; see
    /// <see cref="TableOfContents"/>. Set <see langword="false"/> on the heading that titles the
    /// contents itself, or on one that should not appear in it. The value changes nothing else: the
    /// heading keeps its bookmark, its structure element and its place in the outline, and, with
    /// <see cref="Document.HeadingNumbering"/> set, its number and its place in the count. To leave
    /// the contents' own heading unnumbered, set <see cref="Numbered"/> false.
    /// <para>It is read from a heading added with <see cref="Document.Add(Heading)"/>. A
    /// heading whose <see cref="Level"/> is negative is never listed, whatever this says; a
    /// heading listed by a table of contents is listed once for each time it was added.</para>
    /// </remarks>
    public bool InContents { get; init; } = true;

    /// <summary>Horizontal alignment of the heading text.</summary>
    /// <remarks>
    /// Same as <see cref="Paragraph.Alignment"/>.
    /// </remarks>
    public HorizontalAlignment Alignment { get; init; } = HorizontalAlignment.Left;

    /// <summary>
    /// Optional per-element language override, a language tag such as <c>"en-US"</c>. A file with no
    /// conformance claim is PDF 2.0, where ISO 32000-2, 14.9.2.2 names BCP 47; the PDF 1.7 file of a
    /// PDF/A-2 or PDF/UA-1 claim takes RFC 3066 (ISO 32000-1, 14.9.2.2).
    /// When set and the document is tagged, written as <c>/Lang</c> on the struct element.
    /// </summary>
    /// <remarks>
    /// The string is trimmed and written as given, so a value that is not a language tag reaches the
    /// file. A tag is a first subtag of 1 to 8 ASCII letters (A to Z, either case), then subtags of 1 to 8 ASCII
    /// letters or digits (0 to 9), each after a hyphen; no registry is read. <b>Under PDF/A-2a or PDF/UA-1
    /// the save reports such a value</b> as <see cref="LayoutDiagnosticCode.LanguageNotATag"/> when the save writes it, and <see cref="Document.StrictDiagnostics"/>
    /// refuses the save. The check runs only under a claim: a save without one is PDF 2.0, which names
    /// BCP 47, and nothing is checked. An
    /// empty or whitespace-only string is not written and is not reported, and nothing is written when the
    /// document is not tagged.
    /// <para>One part of the heading can be in another language: a level-0 number with the
    /// <see cref="HeadingNumbering.Prefix"/> of <see cref="Document.HeadingNumbering"/>, which declares
    /// the document's language; see that property.</para>
    /// <para>A <see cref="TextRun.HeadingReference(string, TextStyle, bool)"/> that shows this
    /// heading's title is in this language too, or in the document's when this is not set, and
    /// declares it where the element that holds the label has another. A value that is not a tag by
    /// RFC 5646 is not declared there. <b>Do not</b> rely on it for a link of your own with the same
    /// words.</para>
    /// <para><b>A lone UTF-16 surrogate is written as U+FFFD.</b> A <c>/Lang</c> value that holds
    /// one is written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which it cannot be part of, so the save
    /// writes U+FFFD in its place.</para>
    /// <para>Do not pass a value that is not a language tag, or a lone surrogate. A later major
    /// version will refuse them.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.
    /// It is written, and so refused, only in a tagged document.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from this
    /// property, before any layout, when <see cref="Document.StrictDiagnostics"/> is set, the document claims
    /// <see cref="VellumPdf.Document.PdfConformance.PdfA2a"/> or
    /// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>, and the value the save writes is not a language
    /// tag; the save reports it as <see cref="LayoutDiagnosticCode.LanguageNotATag"/>.
    /// </exception>
    public string? Language { get; init; }

    /// <summary>
    /// The numbering run this level-0 heading belongs to. <see langword="null"/>, the default, is the
    /// run of <see cref="Document.HeadingNumbering"/>.
    /// </summary>
    /// <remarks>
    /// <b>On a numbered heading it is refused when the document has no
    /// <see cref="Document.HeadingNumbering"/>, or when <see cref="Level"/> is 1 to 5.</b> The save
    /// throws <see cref="InvalidOperationException"/> naming the heading, before any layout. Without the
    /// document's numbering no heading is numbered, and only a heading of level 0 chooses a run: a
    /// deeper one takes the run of the last numbered level-0 heading above it, or the document's when
    /// there is none. A level below 0 or above 5 on a numbered heading is refused for the level, as
    /// without this property.
    /// <para><see cref="Level"/> and this property are init-only, and an added element cannot be taken out
    /// of a document. So a save refused because this property is set at a level other than 0 needs the
    /// document built again. A heading of level 0 refused for the missing numbering is built again
    /// without this property, or saved once <see cref="Document.HeadingNumbering"/> is set.</para>
    /// <para>The object is the run. All numbered level-0 headings that hold the same
    /// <see cref="HeadingNumbering"/> instance count in one sequence, and a run goes on where it left
    /// off after headings of another run: a chapter after an appendix follows the last chapter. All
    /// settings of the numbers, the <see cref="HeadingNumbering.Prefix"/> among them, come from the
    /// run. Levels 1 to 5 start again after every numbered level-0 heading.</para>
    /// <para><b>Do not</b> make a new <see cref="HeadingNumbering"/> for each appendix: each object is a
    /// run of its own, so every one reads <c>Appendix A</c>.</para>
    /// <para>It is ignored on a heading with <see cref="Numbered"/> false, which starts no run, and on a
    /// heading that a renderer of yours holds.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from
    /// this property, as described above.
    /// </exception>
    public HeadingNumbering? Numbering { get; init; }

    /// <summary>Creates a heading with the given text and optional style (defaults to 14pt).</summary>
    /// <remarks>
    /// A null <paramref name="style"/> becomes 14pt Helvetica. A null <paramref name="text"/> is
    /// refused here. An empty string is not
    /// null and is accepted. The heading holds one run, <see cref="Runs"/>, of that text and style.
    /// <para>A null <paramref name="style"/> is not the style set with
    /// <see cref="Document.SetDefaultFont"/>. The font is then Helvetica, which is not embedded.
    /// While <see cref="Document.Conformance"/> is not
    /// <see cref="VellumPdf.Document.PdfConformance.None"/> the save reports the element as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/> in <see cref="Document.Diagnostics"/> and
    /// still saves; only <see cref="Document.StrictDiagnostics"/> refuses it. <b>Do not leave the
    /// style out</b> of an element in a PDF/A or PDF/UA document; give it a style with an embedded
    /// font. A later major version refuses an element that falls back to Helvetica under either
    /// claim.</para>
    /// <para><b>Under a PDF/A-2 claim an outline title taken from the text that is over 32,767 bytes as written is
    /// refused by the save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from here, under a PDF/A-2 claim, for
    /// the outline title over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    /// <inheritdoc cref="Paragraph.Paragraph(string, TextStyle)" path="/exception[@cref='T:System.ArgumentException' or @cref='T:System.IndexOutOfRangeException' or @cref='T:System.InvalidOperationException']"/>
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
    /// <exception cref="InvalidOperationException">
    /// Raised from the same calls, not from here, before any layout, when the document numbers the
    /// heading and the style has a font size or colour channel that is not finite, a
    /// <see cref="VellumPdf.Fonts.Standard14"/> value the enumeration does not name, or an embedded
    /// font another document made; see <see cref="HeadingNumbering"/>.
    /// </exception>
    public Heading(string text, TextStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        _runs = [new TextRun(text, style ?? DefaultStyle())];
    }

    /// <summary>Creates a heading from a sequence of runs, each with its own style.</summary>
    /// <remarks>
    /// <b>A null sequence, a null run and a run with a null style are refused here.</b> The first
    /// two throw <see cref="ArgumentNullException"/> and the third <see cref="ArgumentException"/>;
    /// <c>ParamName</c> is <c>runs</c> and the message of the last two names the index of the run.
    /// <see cref="TextRun"/> stores a null style, and a paragraph saves one on a run that draws no
    /// text; this constructor refuses it whatever the run's text, so an empty run needs a style
    /// too. An empty sequence is accepted and builds a heading with one empty run in 14pt
    /// Helvetica, as an empty string does. The sequence is copied: changing it afterwards changes
    /// nothing. A <see langword="null"/> literal binds to the string constructor, not to this one.
    /// <para>Each run is drawn in its own style, and <see cref="Style"/> does not style the others.
    /// A run is a link only through its own style's <see cref="TextStyle.LinkUri"/> or
    /// <see cref="TextStyle.LinkAnchor"/>, or as a
    /// <see cref="TextRun.PageReference(string, TextStyle)"/>. The annotation covers that run and
    /// also a space that opens the next run, because the space belongs to the run before it, as in
    /// a <see cref="Paragraph"/>. With <see cref="Document.KeepSpacesInTheirRun"/> set the space
    /// belongs to the run it is written in.</para>
    /// <para><b>A <see cref="TextRun.HeadingReference(string, TextStyle, bool)"/> or a
    /// <see cref="TextRun.CaptionReference(string, TextStyle, bool)"/> in the runs is
    /// refused</b> when the document is saved, before any layout, with
    /// <see cref="InvalidOperationException"/>, whatever heading it names: <see cref="Text"/> and the
    /// outline title built from it are fixed here and have no place for the label.</para>
    /// <para>The style of a run that draws no text, one that is empty or holds only white space,
    /// is not checked by the save: a size or colour it would refuse on a run that draws text does
    /// not throw here. With <see cref="Document.KeepSpacesInTheirRun"/> a run of white space alone that stands
    /// between two words is checked. <b>The exception is the first run of a heading the document numbers.</b>
    /// The number is drawn in that run's style, so with <see cref="Document.HeadingNumbering"/> set
    /// and <see cref="Numbered"/> true, a font size or colour channel that is not finite, a
    /// <see cref="VellumPdf.Fonts.Standard14"/> value the enumeration does not name, or an embedded
    /// font another document made, is refused whether or not the run draws text, before any
    /// layout.</para>
    /// <para>A tagged document gets one <c>Hn</c> structure element, and <see cref="Language"/>
    /// applies to all of the heading, except a level-0 number with the
    /// <see cref="HeadingNumbering.Prefix"/> of <see cref="Document.HeadingNumbering"/>, which declares
    /// the document's language. <b>Per-run language is not written.</b> Do not build a
    /// heading from runs in other languages expecting each to be marked as such.</para>
    /// <para><b>Under a PDF/A-2 claim an outline title taken from the text that is over 32,767 bytes as written is
    /// refused by the save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from here, under a PDF/A-2 claim, for
    /// the outline title over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/> is <see langword="null"/> or contains <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A run's <see cref="TextRun.Style"/> is <see langword="null"/>. It is also raised from
    /// <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from this
    /// constructor, when a run's text holds an unpaired surrogate and is measured in an embedded
    /// font; see <see cref="TextStyle.FontRef"/>. A pair split between two runs that share one
    /// style instance is joined and does not throw.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style of a run that draws text has its size or leading
    /// refused, or a channel of its text colour is not finite; see
    /// <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/> and
    /// <see cref="TextStyle.Color"/>. It is also raised from the same calls, before any layout,
    /// when a <see cref="TextRun.HeadingReference(string, TextStyle, bool)"/> or a
    /// <see cref="TextRun.CaptionReference(string, TextStyle, bool)"/> is among the runs, or
    /// when the heading is numbered and its first run's style is refused as the remarks say; see
    /// <see cref="HeadingNumbering"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when a run's style holds a <see cref="VellumPdf.Fonts.Standard14"/>
    /// value the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>. The first run of a heading the document numbers is refused
    /// earlier, as <see cref="InvalidOperationException"/>.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public Heading(IEnumerable<TextRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        _runs = TextRunList.Copy(runs, nameof(runs), DefaultStyle());
        Text = TextRunList.Concat(_runs);
    }

    /// <summary>The runs the heading is drawn from, in order.</summary>
    /// <remarks>
    /// Never empty and never holds a null, and every run has a style. A heading built from a
    /// string holds one run of that text in <see cref="Style"/>. The list is a read-only view of a
    /// copy: changing the sequence the constructor was given does not change it, and a cast of
    /// this property cannot change it either.
    /// <para><b>Per-run language is not written.</b> Every run is part of the one structure element
    /// of the heading, and <see cref="Language"/> is the only language it carries, apart from the
    /// document's on a level-0 number with the <see cref="HeadingNumbering.Prefix"/> of
    /// <see cref="Document.HeadingNumbering"/>.</para>
    /// </remarks>
    public IReadOnlyList<TextRun> Runs => _runs.AsReadOnly();

    /// <summary>The runs the heading holds, without the copy <see cref="Runs"/> makes.</summary>
    internal IReadOnlyList<TextRun> BackingRuns => _runs;

    private readonly List<TextRun> _runs;

    private static TextStyle DefaultStyle() => new() { FontSize = 14 };

    // The text a reader reads: each run's ActualText where it has one. The outline and a band's
    // {chapter} take it. A table of contents line and a reference draw Text and carry the values.
    internal string SpokenText => _runs.Exists(r => r.ActualText is not null)
        ? string.Concat(_runs.Select(r => r.ActualText ?? r.Text))
        : Text;

    internal string ResolvedBookmarkTitle => BookmarkTitle ?? Text;

    // The label of a heading reference with a title, in pieces: the number and its separator, then
    // each run of the heading with its ActualText. Null when no run has one: the label is one run.
    internal IReadOnlyList<(string Text, string? ActualText)>? LabelParts(string number)
    {
        if (!_runs.Exists(r => r.ActualText is not null)) return null;
        var parts = new List<(string, string?)> { (LayoutText.ControlSpacesToSpaces(number), null) };
        foreach (var run in _runs)
        {
            if (run.Text.Length > 0)
                parts.Add((LayoutText.ControlSpacesToSpaces(run.Text), run.ActualText));
        }

        return parts;
    }

    // The runs of a table of contents line's title, after the heading's number. A title read from
    // runs keeps each run's ActualText; otherwise it is the one run it always was.
    internal IEnumerable<TextRun> TitleRuns(string number, TextStyle style)
    {
        if (BookmarkTitle is not null || !_runs.Exists(r => r.ActualText is not null))
        {
            yield return new TextRun(number + LayoutText.ControlSpacesToSpaces(ResolvedBookmarkTitle), style);
            yield break;
        }

        if (number.Length > 0) yield return new TextRun(number, style);
        foreach (var run in _runs)
        {
            if (run.Text.Length == 0) continue;
            yield return new TextRun(LayoutText.ControlSpacesToSpaces(run.Text), style)
            {
                ActualText = run.ActualText,
            };
        }
    }

    private double _spaceAfter;

    /// <summary>
    /// The gap, in points, between this heading and the element the document places after it. The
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
