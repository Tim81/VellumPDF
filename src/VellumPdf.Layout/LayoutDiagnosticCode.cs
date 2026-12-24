// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout;

/// <summary>
/// The condition a <see cref="LayoutDiagnostic"/> reports. A save reports each one through
/// <see cref="Document.Diagnostics"/> instead of an exception, and refuses it only when
/// <see cref="Document.StrictDiagnostics"/> is set.
/// </summary>
/// <remarks>
/// <b>The numeric values are append-only.</b> A value is what a caller persists, so a member is
/// never renumbered or reused, and a later release adds members without moving these. <b>Do not
/// switch exhaustively over this enumeration</b>: a value this release does not name can reach you.
/// <para>Values are allocated in hundred-wide blocks: 1xx text and fonts, 2xx lists, 3xx tables,
/// 4xx running bands, 5xx images, 6xx conformance claims, 7xx structure and tagging, 8xx
/// pagination, 9xx the channel's own bookkeeping. Numbers inside a block that this enumeration
/// does not name yet are reserved for later members, so do not assume a gap is free.</para>
/// <para>Each member below says which input it reports. The severity of every member is fixed;
/// see <see cref="LayoutDiagnostic.Severity"/>.</para>
/// </remarks>
public enum LayoutDiagnosticCode
{
    // Reserved, not defined here, so that later members do not collide:
    //   105 SymbolFontMeasuredAsZero (Error), 204 ListDepthCapped, 205 ListEntriesCapped, 206
    //   ListEntrySkipped (all Error). The rest of the 8xx block stays free for later pagination
    //   reports.

    /// <summary>
    /// A <see cref="Elements.TextRun"/> with a null style that yields no word, so it saved without
    /// a style. <see cref="LayoutDiagnostic.Count"/> is the number of such runs in the paragraph.
    /// </summary>
    /// <remarks>
    /// A run with a null style that does yield a word is refused by the save with
    /// <see cref="ArgumentNullException"/>, and is not reported here. Strict mode refuses this
    /// one. It is reported when the paragraph is drawn from its first line, so a
    /// <see cref="Rendering.ParagraphRenderer"/> you build to start at a later line reports
    /// nothing.
    /// </remarks>
    NullTextRunStyle = 101,

    /// <summary>
    /// A character that an embedded font has no glyph for was written as glyph 0, the
    /// <c>.notdef</c> glyph. Each distinct character in each font is one item, whose
    /// <see cref="LayoutDiagnostic.Count"/> is the number of times it was written, and whose
    /// message names the character and the font.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> Under a PDF/A claim the item's
    /// <see cref="LayoutDiagnostic.Clause"/> is <c>ISO 19005-2:2011, 6.2.11.8</c>, which forbids a
    /// reference to the <c>.notdef</c> glyph from any text-showing operator, and under PDF/UA-1 it
    /// is <c>ISO 14289-1:2014, 7.21.8</c>. With no claim the clause is null, because plain PDF
    /// permits showing glyph 0 and the item is still reported. The save writes the glyph anyway,
    /// and the font's ToUnicode map lists glyph 0 once, as U+FFFD, when a character was mapped to
    /// it. The entry is there because glyph 0 is itself what those clauses refuse; glyph ids a
    /// renderer passes itself add none.
    /// <para>The built-in elements, running bands and list markers report the character. A custom
    /// renderer that writes glyph ids with
    /// <see cref="VellumPdf.Canvas.PdfCanvas.ShowGlyphs(System.ReadOnlySpan{ushort})"/> on the
    /// document's canvas is reported with the character unknown, named by the resource name of the
    /// last font it selected. Glyph 0 written to a canvas that is not the document's, or by a
    /// renderer's own bytes on the page, is not seen. Text a font draws through a stand-in glyph,
    /// such as U+202F in a font without it, is not glyph 0 and is not reported. A Standard 14
    /// font has no glyph ids here: a character it cannot encode is
    /// <see cref="UnencodableCharacter"/>, and a control character such as U+0001 is written as
    /// its WinAnsi code, which the font has no glyph for and which is not reported.</para>
    /// <para>What is drawn is whatever the font's <c>.notdef</c> glyph holds. <b>Do not pass</b>
    /// text the font cannot draw to a PDF/A or PDF/UA document; give the element a font that covers
    /// it.</para>
    /// <para>A style with <see cref="VellumPdf.Layout.Core.TextStyle.FallbackFonts"/> draws a
    /// character with the first font of its chain that covers it, so the report is for a character
    /// no font of the chain covers, and its message names the fallback fonts that were tried. The
    /// item is one per character and primary font, so when two styles share a primary font and
    /// differ in their chains, its message is built at the first synchronisation after the
    /// character is drawn, and names the fallback fonts of the first style with a chain that drew
    /// it up to then. A synchronisation follows each part of an element drawn on one page and each
    /// running band, and in a list comes before and after each marker. A chain met after that, on
    /// a later page, in a later item of a list or in a later element does not change the message,
    /// so a chainless paragraph, or a chainless item of a list, that draws the character first
    /// lists it without fonts tried. Under a claim that character is refused by the save, not
    /// reported.</para>
    /// </remarks>
    NotdefGlyph = 102,

    /// <summary>
    /// A character that the font's encoding cannot represent was written as <c>?</c>. That is a
    /// character outside WinAnsiEncoding in Standard 14 text, and in text a custom renderer passes
    /// to the canvas whatever font is selected. Each distinct scalar value is one item, whose
    /// <see cref="LayoutDiagnostic.Count"/> is the number of times it was substituted. It mirrors
    /// <see cref="Document.TextEncodingWarnings"/>, except that it leaves out the characters past
    /// the channel's limit of 1,000 items, which <see cref="DiagnosticsDropped"/> counts, and the
    /// text the library wrote itself.
    /// </summary>
    /// <remarks>
    /// A character outside the Basic Multilingual Plane is one item and is written as two question
    /// marks. Text is substituted, so strict mode refuses it. Text the library wrote itself, such
    /// as a list marker, is not listed when the document draws the list; a list drawn through a
    /// <see cref="Core.DrawContext"/> you built can list it.
    /// <para>A style with <see cref="VellumPdf.Layout.Core.TextStyle.FallbackFonts"/> reports only a
    /// character no font of its chain covers, and the message names the fallback fonts tried.</para>
    /// </remarks>
    UnencodableCharacter = 103,

    /// <summary>
    /// A line of a <see cref="Elements.Preformatted"/> was wider than the content box, so the save
    /// split it into segments and drew a continuation marker after each but the last.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of source lines that needed a marker.
    /// </summary>
    /// <remarks>
    /// No character is lost, so this is a warning and strict mode saves. It is reported once per
    /// element, from the page its first line is drawn on, and its page number is that page. It is
    /// reported when the block is drawn from its first line.
    /// </remarks>
    PreformattedLineWrapped = 104,

    /// <summary>
    /// A <see cref="Elements.Paragraph"/> holds a tab stop beyond the width its renderer was laid
    /// out at, and a run of it that has a style holds a tab, so the stop was treated as absent.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of stops beyond that width.
    /// </summary>
    /// <remarks>
    /// The text is not where the stop said, so strict mode refuses it. A paragraph the document
    /// lays out itself never reaches this: the save refuses a stop beyond the content width before
    /// the layout starts, with <see cref="InvalidOperationException"/>. It arises from a
    /// <see cref="Rendering.ParagraphRenderer"/> that a renderer of yours lays out in a narrower
    /// area than the page's. A tab then uses the next stop within the width, and advances as one
    /// space only when no such stop lies to its right. It is reported when the paragraph is drawn
    /// from its first line, so a renderer you build to start at a later line reports nothing.
    /// </remarks>
    TabStopBeyondWidth = 106,

    /// <summary>
    /// A table cell holds a tab, a line break or another control white-space character, and the
    /// save left it out of what it drew, because reading it would have left a row that cannot be
    /// cut no room on a page, or would have taken the table more page continuations than one
    /// element may take.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of pages on which the cell was drawn from
    /// its first line, so a header row that repeats on every page counts once per page, and any
    /// other cell counts once, however many pages a cut row spans. The message names the row and
    /// the cell, counted from zero in the order they were added.
    /// </summary>
    /// <remarks>
    /// <b>The words such a character separated run together in the cell, in drawing and in
    /// extracted text, and nothing else is lost, so this is a warning and strict mode saves.</b>
    /// A cell that keeps its breaks is not reported. <see cref="Elements.Table.Cell.Content"/>
    /// says which rows, when, and which cells. <b>Do not pass</b> a repeated header row or a span
    /// group that has no room on a page: put the breaks in rows that can be cut, or shorten the
    /// text. A cell with more lines than a document can hold is the other case: shorten the text
    /// or split the table.
    /// </remarks>
    CellWhiteSpaceDropped = 301,

    /// <summary>
    /// A table cell that holds text, or has a background of its own, is not drawn, because it got
    /// no column. The message names the row and the cell, counted from zero in the order they were
    /// added.
    /// </summary>
    /// <remarks>
    /// <b>The cell is missing from the page and from extracted text, so this is an error and strict
    /// mode refuses the save.</b> <see cref="LayoutDiagnostic.Count"/> is 1 for a cell of a table
    /// the document draws, however many pages repeat its row. A cell with empty text and no
    /// background of its own is not listed, whatever its row's
    /// <see cref="Elements.Table.Row.Background"/>. A row that no page draws is not listed either.
    /// <para><b>The rule.</b> A row loses no cell when the
    /// <see cref="Elements.Table.Cell.ColSpan"/> values of its cells add up to no more than its
    /// free columns, and no <see cref="Elements.Table.Cell.ColSpan"/> cell of that row or an
    /// earlier one runs into a span from above. A free column is one that no
    /// <see cref="Elements.Table.Cell.RowSpan"/> from an earlier row covers.</para>
    /// <para><b>Do not pass</b> a row that breaks this rule. Today a cell that gets no column is
    /// not drawn and is listed as above, and a <see cref="Elements.Table.Cell.ColSpan"/> cell that
    /// runs into a span from above is drawn over that cell, which is not listed. A later major
    /// version refuses a cell that gets no column.</para>
    /// </remarks>
    SurplusCell = 302,

    /// <summary>
    /// Under a PDF/UA-1 claim, a table was written as something other than a regular grid: a cell
    /// runs into a cell that a <see cref="Elements.Table.Cell.RowSpan"/> holds, or two rows fill a
    /// different number of columns. The validator veraPDF refuses such a
    /// file under its rules 7.2-15, 7.2-42 and 7.2-43. The text of ISO 14289-1 and of the table
    /// clauses of ISO 32000-1 has no such rule, so <see cref="LayoutDiagnostic.Clause"/> is null. A
    /// warning: strict mode saves the file.
    /// </summary>
    /// <remarks>
    /// The message names the page, the rows and, for an overlap, the cell, counted from 0. There is
    /// one item for each table and page, for the first fault found on it, so correcting it can show
    /// another. The rows of one page are compared with each other, and each page's <c>Table</c>
    /// element by itself.
    /// <para>A page break inside the <see cref="Elements.Table.Cell.RowSpan"/> of a repeated header
    /// cell is reported here when a row on the later page then fills fewer columns than the first
    /// row there. The data rows the cell still covers on that page are laid out without it, so any
    /// cell to its
    /// right moves left, out of its column.</para>
    /// <para>Only tables that <see cref="Rendering.Table.TableRenderer"/> draws into the structure
    /// tree are looked at. Structure that a renderer of yours writes itself is not.</para>
    /// </remarks>
    IrregularTable = 303,

    /// <summary>
    /// A list item that is a child of a child, or deeper, holds a null text, and the save drew
    /// nothing of it. <see cref="LayoutDiagnostic.Count"/> is the number of such items the list's
    /// element reached first. An item is counted once in the whole save, under the first list the
    /// document draws, in drawing order, that reaches it, however many second-level items or lists
    /// reach it.
    /// </summary>
    /// <remarks>
    /// Items below the second level are not laid out or drawn, so this saves, unless the list is
    /// laid out with every level (<see cref="Core.LayoutContext.DrawNestedListLevels"/>), which
    /// refuses
    /// it. Strict mode refuses it. Only a list the document draws from its first item takes part. A
    /// <see cref="Rendering.ListRenderer"/> you build to start at an item other than the first, or
    /// that a renderer of yours lays out and does not draw, reports nothing and leaves its items
    /// for a list that does. Among the lists that take part, the total does not depend on their
    /// order.
    /// </remarks>
    NullGrandchildText = 201,

    /// <summary>
    /// A list item that is another item's child, or deeper, below the top level, was given a null
    /// child with <see cref="Elements.ListItem.AddChild(Elements.ListItem)"/>, and the save skipped
    /// it. <see cref="LayoutDiagnostic.Count"/> is the number of items that hold at least one null
    /// child, not the number of nulls. Each such item is counted once in the whole save, as for
    /// <see cref="NullGrandchildText"/>.
    /// </summary>
    /// <remarks>
    /// Items below the second level are not laid out or drawn, so this saves, unless the list is
    /// laid out with every level (<see cref="Core.LayoutContext.DrawNestedListLevels"/>), which
    /// refuses
    /// it. Strict mode refuses it. Only a list the document draws from its first item takes part. A
    /// <see cref="Rendering.ListRenderer"/> you build to start at an item other than the first, or
    /// that a renderer of yours lays out and does not draw, reports nothing and leaves its items
    /// for a list that does, as for <see cref="NullGrandchildText"/>.
    /// </remarks>
    NullGrandchild = 202,

    /// <summary>
    /// A list's <see cref="Elements.ListElement.Indent"/> left the text of one or more entries no
    /// width beside its gutter, so the save gave that text a width: the width of its widest word,
    /// or all the room right of its marker's inset when the word is wider.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of entries whose gutter was narrowed.
    /// </summary>
    /// <remarks>
    /// The text is drawn, and it may overprint its marker, so strict mode refuses it. It is
    /// reported once for a list the document draws from its first entry; a
    /// <see cref="Rendering.ListRenderer"/> you build to start at a later entry clamps its entries
    /// and reports nothing. An indent that leaves the text a width, however narrow, is not clamped
    /// and not reported. Neither is an entry with no word that measures wider than zero, or one
    /// with a run whose font size or colour channel is not finite, whose text is still discarded.
    /// No entry of a list that is laid out as it was before the clamp is clamped;
    /// <see cref="Elements.ListElement"/> lists the six cases, and
    /// <see cref="ListIndentClampSkipped"/> and <see cref="ListEntryPartDropped"/> report them.
    /// <b>Do not pass</b> an indent that leaves an entry's text no width: 3.0 will refuse it. See
    /// <see cref="Elements.ListElement.Indent"/>.
    /// </remarks>
    ListIndentClamped = 203,

    /// <summary>
    /// A list the document laid out without two changes, the clamp described at
    /// <see cref="ListIndentClamped"/> and the moving of entries that do not fit what is left of a
    /// page to the next page, and that left as it was at least one entry those changes would have
    /// altered. <see cref="LayoutDiagnostic.Count"/> is the number of such entries: those whose
    /// gutter the clamp would have narrowed, and those whose marker or text does not fit what is
    /// left of a page, which the list placed where they fall and the new layout would have moved
    /// to the next page. An entry is counted once. A list with no such entry does not report this
    /// code; the remarks give the exceptions.
    /// </summary>
    /// <remarks>
    /// <b>The text of the entries the clamp would have narrowed is discarded, and only their
    /// markers are drawn.</b> An entry that does not fit what is left of a page is placed there
    /// with the part that fits, as it was, and <see cref="ListEntryPartDropped"/> reports it. The
    /// list then saves, or throws <see cref="InvalidOperationException"/> for the continuation
    /// limit, as a list with every gutter left as <see cref="Elements.ListElement.Indent"/> and the
    /// marker widths give it would and every entry kept where it falls.
    /// <para>Why a list is laid out that way: either laying it out the new way would have needed
    /// more page continuations than one element may take, or the document holds a renderer of
    /// yours, a list entry in a font it cannot draw, or an element after a list that can need about
    /// as many continuations as the limit allows. The three document-wide causes turn every list of
    /// the document back, because a font the document cannot draw makes the save throw where its
    /// text is drawn, an element near the limit is refused or saved according to where it starts,
    /// and a renderer of yours reads where it starts, and the clamp or a moved entry ahead of any
    /// of them can change where that is. The document decides this once, before it lays anything
    /// out, from the elements added to it. The message names every cause it read there: the
    /// continuation limit for the list, or any of the font, the element near the limit and the
    /// renderer of yours.</para>
    /// <para><b>A list that left no such entry does not report this code</b>, whichever cause
    /// applied, so strict mode does not refuse a document on account of such a list: the save
    /// writes the bytes, or throws the exception, it does without strict mode. That covers an
    /// empty list and a list none of whose entries the clamp would have narrowed or the new layout
    /// would have moved. An entry counts unless drawing it in the new layout would draw text in a
    /// font the document cannot draw: that makes the save throw, so leaving it as it was gives
    /// nothing up.</para>
    /// <para>Three lists depart from the definition above: two do not report this code although
    /// they left such an entry, and one reports it although the new layout would have placed its
    /// entries as the twin did.</para>
    /// <list type="bullet">
    /// <item><description>A list a renderer of yours holds is laid out as before and does not report this code
    /// or <see cref="ListEntryPartDropped"/>, because the document did not place it.</description></item>
    /// <item><description>A <see cref="Rendering.ListRenderer"/> built to start at a later entry does not report
    /// this code, although it can report <see cref="ListEntryPartDropped"/>, so such a list can
    /// save under strict mode although it differs from the new layout.</description></item>
    /// <item><description>A list that holds an entry no page holds is placed where each entry falls by the new
    /// layout too. On its own it reports <see cref="ListEntryPartDropped"/> and not this code.
    /// When the continuation limit or a document-wide cause also lays it out as its twin, it
    /// reports this code, because the twin does not look for such an entry and counts that list's
    /// entries as it counts any other's. It reports <see cref="ListEntryPartDropped"/> only for a
    /// part it placed and could not draw. An entry whose text the clamp would have narrowed is
    /// counted here instead, so the same entries can report 208 alone, and 207 alone once a
    /// renderer of yours is added to the document.</description></item>
    /// </list>
    /// <para>A moved entry is counted by the piece of the list that starts it, in the layout the
    /// list was given, so the count of a list that runs over several pages adds up its pieces and
    /// the page is that of the first piece that reports. The count can differ from the number of
    /// entries the new layout would move, because once the first of them has moved the others fall
    /// elsewhere. The report is one item for each such list. Strict mode refuses this code.
    /// <b>Do not pass</b> an indent that leaves an entry's text no width, or a font the document
    /// cannot draw: 3.0 will refuse both. See <see cref="Elements.ListElement"/>.</para>
    /// </remarks>
    ListIndentClampSkipped = 207,

    /// <summary>
    /// A list entry was placed with its marker or its text not drawn, because it does not fit where
    /// it falls and the list did not move it to the next page.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of such entries in the pieces the
    /// document drew.
    /// </summary>
    /// <remarks>
    /// <b>A part of the entry is missing from the page.</b> A line that does not fit is not drawn,
    /// while a marker or a text that wraps keeps the lines that fit. An entry is left where it
    /// falls, and reported, when its list is laid out as it was before the clamp and the moving of
    /// entries and the document placed the list; <see cref="Elements.ListElement"/> lists the
    /// six cases. In one of them no page holds the entry, because a line of its marker, or a line
    /// of its text at the width the clamp would give it, is taller than a page. A list that a
    /// renderer of yours lays out is laid out that way too, and reports nothing: the document did
    /// not place it. An entry whose text has no width is not reported, and neither is one that
    /// moves to the next page whole. It is reported from the piece of the list that holds the
    /// entry, once per list however many entries it counts. Where an
    /// empty page less a <see cref="Elements.ListElement.Caption"/> would make the renderer draw
    /// only part of the list's first entry, the save is refused instead, as
    /// <see cref="Elements.Caption"/> gives.
    /// Strict mode refuses this code.
    /// <b>Do not</b> give an entry a marker or a line of text taller than a page: the part that
    /// does not fit is not drawn.
    /// </remarks>
    ListEntryPartDropped = 208,

    /// <summary>
    /// A list holds items below its second level, which are not drawn: because
    /// <see cref="Document.DrawNestedListLevels"/> is off, or because the list was laid out as it
    /// was before the fixes <see cref="Elements.ListElement"/> names.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of second-level items of the list that
    /// hold children, not the items under them.
    /// </summary>
    /// <remarks>
    /// <b>The items below the second level are missing from the page.</b> A list draws two levels
    /// unless the document sets <see cref="Document.DrawNestedListLevels"/> and lays the list out
    /// with the new layout, and this reports each second-level item that holds children, in one
    /// report for the list. The save looks one level below the second for it and no deeper, so it
    /// does not read a loop or a deep chain, and the list itself refuses nothing there. The checks
    /// of anchors and links read every item as they always did, and which items the save reads for
    /// a <see cref="VellumPdf.Layout.Core.TextStyle.FallbackFonts"/> chain is on that property. A
    /// list laid out as its twin reports it with the setting on too, and the message names why the
    /// document chose that layout where it knows. It is reported only for a list the document
    /// draws from its first item. Strict mode refuses it. A list laid out with every level does not
    /// report it: its items are drawn, or the save is refused. <b>Do not pass</b> an item below the
    /// second level without turning the setting on, because 3.0 draws every level.
    /// </remarks>
    NestedListLevelsNotDrawn = 209,

    /// <summary>
    /// A running band's resolved text was cut to fit the content box. It mirrors
    /// <see cref="Document.BandTruncations"/>, and there is one item per band and kind: the document's
    /// header, its footer, and each band a page-label range carries. A band object that the document
    /// and a range, or two ranges, use as the same kind (both as a header, or both as a footer) is one
    /// band and counts once; one object used as a header in one place and as a footer in another is
    /// reported once for each. A range's band is named by the range in the message, and a band the
    /// document also uses is named as the document's. The items are in the order of
    /// <see cref="Document.BandTruncations"/>.
    /// </summary>
    /// <remarks>
    /// Text the caller wrote is lost, so strict mode refuses it.
    /// <see cref="LayoutDiagnostic.PageNumber"/> is the page that lost the most, as it is on
    /// <see cref="Elements.BandTruncationWarning.PageNumber"/>, not the first page cut.
    /// </remarks>
    BandTruncated = 401,

    /// <summary>
    /// A running band's text holds a brace token that the band does not replace, such as
    /// <c>{total}</c>, <c>{Page}</c> or <c>{ page }</c>. It is reported whether or not a page draws
    /// the band. The grammar of a token and the placeholders a band replaces are on
    /// <see cref="Elements.RunningBand.Template"/>. There is one item per band, kind (header or
    /// footer) and token, however many pages draw it, and <see cref="LayoutDiagnostic.Count"/> is
    /// how many times the token appears in the band's text. The message names the band and the
    /// token, cut after 64 characters.
    /// </summary>
    /// <remarks>
    /// The text is known before the layout, so the item is bound to no page and is raised before any
    /// page is laid out. <b>Strict mode refuses it, and the save then lays out nothing</b>, so the
    /// document can be saved once the text is fixed. A band that cannot be changed after it is built,
    /// such as one on a <see cref="Elements.PageBreak"/> range, saves with strict mode off. Without
    /// strict mode the band is drawn as written, as it always was.
    /// </remarks>
    UnknownBandToken = 402,

    /// <summary>
    /// A JPEG 2000 image of a JP2 file was drawn in a document whose conformance is PDF/A-2b,
    /// PDF/A-2u or PDF/A-2a, and the file has more than one colour specification and not exactly one
    /// with an APPROX of 1, or a colour specification whose METH is not 1, 2 or 3, or colour channels
    /// of different bit depths, or, for a file written with no <c>ColorSpace</c>, a number of colour channels
    /// other than 1, 3 or 4. Each distinct element and finding is one item. The message names the
    /// image by its size in pixels and quotes no alternative text;
    /// <see cref="LayoutDiagnostic.ElementKind"/>, <see cref="LayoutDiagnostic.ElementIndex"/> and
    /// <see cref="LayoutDiagnostic.PageNumber"/> say where it is.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> ISO 19005-2:2011, 6.2.8.3, the item's
    /// <see cref="LayoutDiagnostic.Clause"/>, requires exactly one colour specification with an APPROX
    /// of 1 when there are several, a METH of 1, 2 or 3, 1, 3 or 4 colour channels, and one bit depth,
    /// from 1 to 38, for all the colour channels. ISO 32000-2, 7.4.9, requires none of the first four, so
    /// <see cref="VellumPdf.Images.JpxImageLoader"/> writes such a file and the save reports it. It does limit
    /// bits per sample to 1 through 38, so the loader refuses a file with a deeper colour channel, read as the
    /// <see cref="VellumPdf.Images.JpxImageLoader"/> documentation states, before any save and the save never
    /// reports it. The report follows the text of 6.2.8.3, which does not depend on the
    /// image dictionary having a <c>ColorSpace</c>. veraPDF 1.30.4 differs: it checks the APPROX and METH rules
    /// only where the dictionary has no <c>ColorSpace</c>, and it also fails channels that differ only in sign
    /// or that are counted with an opacity channel, which the text does not. The colour channels are those
    /// that <see cref="VellumPdf.Images.JpxImageLoader"/> defines, under the reading that the file is kept
    /// under, and a file with a palette is not compared
    /// because its colour channels are not read. A file written with a device name has 1, 3 or 4 colour
    /// channels already, so the count is reported only for a file written with no <c>ColorSpace</c>. The depths
    /// come from the <c>bpcc</c> box, else from the codestream when the loader took the dimensions from it, else
    /// from the <c>ihdr</c> box. Without a PDF/A claim, and under PDF/UA-1, nothing is reported.
    /// <b>Do not pass</b> such a file to a PDF/A document: <see cref="VellumPdf.Images.JpxImageLoader"/>
    /// alone passes it through unreported, 3.0 will refuse it where the image is created, and #474
    /// tracks the loaders' own report. An image that a custom renderer registers itself is not
    /// reported.
    /// </remarks>
    JpxImageNotAllowedByPdfA = 501,

    /// <summary>
    /// A tagged PDF/UA-1 document writes a Figure that has no alternative text of its own: an image whose
    /// <see cref="Elements.LayoutImage.AltText"/> is null, empty or white space, or a pie chart with no
    /// slice label that holds text and no <see cref="Elements.PieChart.AltText"/>, or with one that is
    /// empty or white space. ISO 14289-1, 7.3 requires a text that represents the contents. One item per image or chart
    /// in an element; <see cref="LayoutDiagnostic.Count"/> counts the times it is drawn.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused: the file is written, with the word <c>Figure</c>, a text that begins
    /// with <c>Pie chart</c>, or the value given as <c>/Alt</c>, and does not comply.</b> This is an error, so
    /// <see cref="Document.StrictDiagnostics"/> refuses the save, from <c>Save</c>, <c>SaveAsync</c> and
    /// the signing calls. Set the text, or set <c>Decorative</c> on an image or chart that carries no
    /// meaning. Not reported: a band's logo, an image or chart in an artifact block, a decorative one,
    /// and a renderer drawn with a <see cref="Core.DrawContext"/> you construct. A barcode is not
    /// reported either: its <c>/Alt</c> is composed from its symbology and its content, and one made from
    /// bytes gets only the symbology's name. A text that is present and does not describe the figure is
    /// not detected.
    /// <para><b>Do not pass</b> a figure with no text under PDF/UA-1; version 3.0 will refuse it.</para>
    /// </remarks>
    FigureWithoutAltText = 502,

    /// <summary>
    /// The same Figure as <see cref="FigureWithoutAltText"/>, in a tagged document that does not claim
    /// PDF/UA-1. It is a warning: PDF/A-2a recommends a description (ISO 19005-2, 6.7.5), and
    /// PDF/A-2b and PDF/A-2u ask for none.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused</b>, and <see cref="Document.StrictDiagnostics"/> saves. An untagged
    /// document writes no Figure and reports nothing. There is one item for each image or chart, so
    /// many of them can fill the channel's 1,000 items and leave later reports dropped.
    /// </remarks>
    FigureWithPlaceholderAltText = 503,

    /// <summary>
    /// An element wrote a font selection for a named Standard 14 font while
    /// <see cref="Document.Conformance"/> is not
    /// <see cref="VellumPdf.Document.PdfConformance.None"/>, so the file refers to a font that is
    /// not embedded. Each distinct element and font is one item, and
    /// <see cref="LayoutDiagnostic.Count"/> is the number of font selections the element wrote in
    /// that font, which is not the number of runs or lines.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> The item's <see cref="LayoutDiagnostic.Clause"/> is <c>ISO
    /// 19005-2:2011, 6.2.11.4.1</c> under a PDF/A claim and <c>ISO 14289-1:2014, 7.21.4.1</c> under
    /// PDF/UA-1; both require the font programs of every font used for rendering to be embedded,
    /// and neither exempts the Standard 14. The save writes the file unchanged.
    /// <see cref="Document.SetDefaultFont(Core.TextStyle)"/> applies only to
    /// <see cref="Document.Add(string, Core.TextStyle?)"/> with a string, so a paragraph, heading,
    /// list, table, running band, <see cref="Elements.TableOfContents"/> or <see cref="Elements.IndexElement"/>
    /// without its own embedded style reaches this.
    /// <para>A selection is reported when the font operator is written, whether or not any text
    /// follows it, so an empty table cell in Helvetica is reported. That follows the validator,
    /// which flags a selected font even when no glyph is shown; ISO 14289-1, 7.21.4.1, counts a
    /// font as used only when a glyph is referenced from a content stream. Not reported: a Standard
    /// 14
    /// font that a custom renderer selects on the canvas itself, or fetches with
    /// <see cref="Core.DrawContext.GetFont(VellumPdf.Fonts.Standard14)"/> and never selects, a
    /// <see cref="Core.DrawContext"/> you construct, and a <see cref="VellumPdf.Fonts.Standard14"/>
    /// value the enumeration does not name, which makes the save throw
    /// <see cref="IndexOutOfRangeException"/>, and the human-readable text of a one-dimensional
    /// barcode, which is set in <c>Barcode1D.TextFont</c> (Helvetica by default) and selected
    /// without this channel. <b>Do not pass</b> a style with a Standard
    /// 14 font to an element of a PDF/A or PDF/UA document, and set the style of lists, tables,
    /// running bands, tables of contents and indexes yourself.</para>
    /// </remarks>
    UnembeddedFont = 601,

    /// <summary>
    /// A character whose glyph a font's ToUnicode map would name with a value that
    /// ISO 19005-2, 6.2.11.7.2, and ISO 14289-1, 7.21.7, forbid, so the save wrote another value.
    /// Each distinct character is one item, whose <see cref="LayoutDiagnostic.Count"/> is the
    /// number of embedded fonts that took the substitution, and whose message names the character
    /// and the value written.
    /// </summary>
    /// <remarks>
    /// <b>Extraction reads the value written, not the character.</b> Under PDF/A-2u, PDF/A-2a and
    /// PDF/UA-1 a ToUnicode value may not be U+0000, U+FEFF or U+FFFE. The save writes U+2060, the
    /// word joiner, for U+FEFF, and U+FFFD for the other two, so text extraction returns that value
    /// where the text held the character. The drawing is unchanged. The clause is
    /// <c>ISO 14289-1:2014, 7.21.7</c> under PDF/UA-1 and <c>ISO 19005-2:2011, 6.2.11.7.2</c>
    /// otherwise. A character whose glyph another character that the document drew or measured in
    /// the same font also maps keeps that character's entry and is not reported; a font that maps
    /// an unused character to the same glyph does not prevent the report. When U+0000 and U+FEFF
    /// share a glyph the entry is for the lower, U+FFFD, and only U+0000 is reported. It is a
    /// warning, so strict mode saves, and a PDF/A-2b or unclaimed document is not reported and
    /// keeps the font's own mapping. It is reported after the save has written the font, so <see cref="Document.Diagnostics"/> lists it once a save
    /// has succeeded. <b>Do not pass</b> U+FEFF, a byte order mark, as text under these claims;
    /// remove it, or expect extraction to read U+2060. A <see cref="Elements.Preformatted"/> block
    /// refuses the character instead.
    /// </remarks>
    ToUnicodeValueSubstituted = 602,

    /// <summary>
    /// The document claims PDF/UA-1 and has no title, so the file has no <c>dc:title</c> in its
    /// metadata stream, which ISO 14289-1:2014, 7.1 requires. A document-wide item; its clause is
    /// <c>ISO 14289-1:2014, 7.1</c>.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> The title is missing exactly when
    /// <see cref="VellumPdf.Document.PdfDocumentInfo.Title"/> of <see cref="Document.Info"/> is
    /// <see langword="null"/> or empty, which is when the writer leaves out <c>dc:title</c>. A title
    /// of only white space is written as given, so it is not reported, although it identifies
    /// nothing. The save writes the file unchanged, and veraPDF refuses it under its rule 7.1-9.
    /// Only <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/> is read: PDF/A does not require
    /// <c>dc:title</c>. It is reported before any layout, so a document refused for it saves once
    /// the title is set. <b>Do not claim PDF/UA-1 without setting <see cref="Document.Info"/>
    /// <c>.Title</c></b>; a later major version refuses it.
    /// </remarks>
    MissingDocumentTitle = 603,

    /// <summary>
    /// The document claims PDF/UA-1, sets no <see cref="Document.Language"/>, and writes text with no
    /// language declared on itself or on an enclosing element, so ISO 14289-1:2014, 7.2 is not met:
    /// the natural language of that text cannot be determined. The item's element is the first one
    /// that writes such text, the running band when it is a band's, or the document when only the
    /// title or subject is; its clause is <c>ISO 14289-1:2014, 7.2</c>.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> Clause 7.2 reads "Natural language shall be declared as
    /// discussed in ISO 32000-1:2008, 14.9.2 and/or as described in ISO 32000-1:2008, 7.9.2". The
    /// catalog <c>/Lang</c> is the default of 14.9.2.3 for every text string and every piece of
    /// content, and the save writes none when <see cref="Document.Language"/> is
    /// <see langword="null"/>, empty or only white space. Without one, text meets the clause only if
    /// it carries a language of its own, so this is reported when no <c>/Lang</c> is written
    /// <b>and</b> the save writes text that does not. The rule is by what the save writes, not by
    /// element type:
    /// <list type="bullet">
    /// <item><description>Content text with no <c>/Lang</c> on its structure element or an ancestor: a
    /// <see cref="Elements.Paragraph"/>, <see cref="Elements.Heading"/>, <see cref="Elements.ListItem"/>
    /// or <see cref="Elements.Table.Cell"/> whose <c>Language</c> is <see langword="null"/>, empty or
    /// only white space, a <see cref="Elements.NoteBlock"/> or <see cref="Elements.AnchoredBlock"/>
    /// through its paragraphs, a <see cref="Elements.Preformatted"/> block and a
    /// <see cref="Elements.Caption"/> (none of which has a <c>Language</c>), and the alternate text of a
    /// <see cref="Elements.LayoutImage"/> or <see cref="Elements.PieChart"/> that is not decorative, which
    /// is written whether or not <c>AltText</c> is set. A list item's <c>Language</c> is written on the paragraph of its
    /// content only, so a marker written as characters, in a <c>Lbl</c>, never carries it: a list
    /// with such a marker writes undeclared text. A marker drawn as a path, and the missing marker of
    /// <see cref="Elements.ListStyle.UnorderedNone"/>, are no text. With
    /// <see cref="Document.DrawNestedListLevels"/> on, the items below the second level are read in
    /// every list, so a list that falls back to two levels can be named for an item it does not draw.
    /// The text of an <see cref="Elements.AnchoredBlock.IsArtifact"/> block is
    /// an artifact with no structure element, and veraPDF reads it as text all the same.</description></item>
    /// <item><description>Every heading writes an outline entry, a text string with no language, so a heading is
    /// undeclared whatever its <c>Language</c>.</description></item>
    /// <item><description>The text of a running band, which is an artifact that veraPDF also reads.</description></item>
    /// <item><description>A written <c>dc:title</c> or <c>dc:description</c>, from <c>Info.Title</c> or
    /// <c>Info.Subject</c> that is not null or empty: both are written as <c>rdf:Alt</c> with
    /// <c>xml:lang="x-default"</c>, which names no language.</description></item>
    /// </list>
    /// Text of only white space, U+00A0 included, and the output of a renderer you wrote are not read.
    /// The save writes
    /// the file unchanged. veraPDF refuses it under its rule 7.2-34 for content text, 7.2-2 for
    /// an outline entry, 7.2-22 for the alternate text of a Figure and 7.2-33 for a written title or subject; this is ISO 14289-1, 7.2 and not a
    /// reading of those rules. It is reported before any layout. <b>Do not claim PDF/UA-1 without
    /// setting <see cref="Document.Language"/></b>; a later major version refuses it.
    /// </remarks>
    MissingDocumentLanguage = 604,

    /// <summary>
    /// A <c>Language</c> value of the document or of an element that is not a language identifier,
    /// under a claim of PDF/A-2a or PDF/UA-1, so the save writes a <c>/Lang</c> that the claim's
    /// standard forbids. The message names the value, cut after 40 characters, and the element; the
    /// clause is <c>ISO 19005-2:2011, 6.7.4</c> under PDF/A-2a and <c>ISO 14289-1:2014, 7.2</c>
    /// under PDF/UA-1. Each element and value is one item.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> ISO 32000-1:2008, 14.9.2.2 reads "A language identifier shall
    /// either be the empty text string, to indicate that the language is unknown, or a Language-Tag
    /// as defined in RFC 3066", and both standards are built on it. The check is the grammar of RFC
    /// 3066, section 2.1, and nothing more: a first subtag of 1 to 8 ASCII letters, then any number
    /// of subtags of 1 to 8 ASCII letters or digits, each after one hyphen, in either case. No
    /// registry is read, so <c>xx</c> is well-formed, and so is <c>en-1</c>; a later BCP 47
    /// grammar, which ISO 32000-2 names for the PDF 2.0 file a save without a claim writes, is not
    /// applied: the check runs only under a claim, where the file is PDF 1.7 and ISO 32000-1, 14.9.2
    /// governs. The value is read as the save writes it, after trimming white space at both ends, and
    /// a value that is empty or only white space writes no <c>/Lang</c> and is not reported. The members read are <see cref="Document.Language"/> and the
    /// <c>Language</c> of <see cref="Elements.Paragraph"/>, <see cref="Elements.Heading"/>,
    /// <see cref="Elements.ListItem"/> and <see cref="Elements.Table.Cell"/>; those of a
    /// <see cref="Elements.NoteBlock"/> or <see cref="Elements.AnchoredBlock"/> are its paragraphs'. A
    /// paragraph of an <see cref="Elements.AnchoredBlock.IsArtifact"/> block writes no structure
    /// element, and an item below the second list level writes nothing unless
    /// <see cref="Document.DrawNestedListLevels"/> is on, so a value there is not reported. <b>With
    /// that setting on, every level is read</b>, because the report runs before layout and cannot know
    /// which lists the layout draws as two levels: a value below the second level of such a list is
    /// reported, and <see cref="Document.StrictDiagnostics"/> refuses the save, though no
    /// <c>/Lang</c> holds it. A renderer
    /// you wrote is not read. The save writes the value as given, and veraPDF refuses the file under
    /// its rule 7.2-29 or 6.7.4-1. It is reported before any layout.
    /// One item stands for one element and one value, white space at its ends aside, and
    /// <see cref="LayoutDiagnostic.Count"/> is the number of places in the element that hold it,
    /// such as the cells of a table.
    /// <b>Do not pass a value that is not a Language-Tag</b>, such as <c>not a tag</c>,
    /// <c>en_US</c> or <c>en-</c>; a later major version refuses it.
    /// </remarks>
    LanguageNotATag = 605,

    /// <summary>
    /// A page uses an embedded font whose OS/2 <c>fsType</c> states Restricted License embedding or
    /// bitmap-only embedding, and the document claims PDF/A or PDF/UA-1. Both standards allow only
    /// a font program that may legally be embedded in a file for unlimited, universal rendering
    /// (ISO 19005-2, 6.2.11.4.1; ISO 14289-1, 7.21.4.1). One item per font, with
    /// <see cref="LayoutDiagnostic.ElementKind"/> <see cref="LayoutElementKind.Document"/>.
    /// </summary>
    /// <remarks>
    /// <b>The font is embedded and the file is written.</b> This is an error, so
    /// <see cref="Document.StrictDiagnostics"/> refuses the save, from <c>Save</c>, <c>SaveAsync</c>
    /// and the signing calls. A licence that permits the embedding is not recorded in the font file,
    /// so a caller who holds one can leave strict mode off. A font that no page uses is not
    /// reported, and neither is one without the claim.
    /// <para>A page uses a font when it selects it, also when no glyph of it is shown, as for a
    /// table cell with an empty text. A restricted font that is loaded and not used is still written
    /// into the file, so do not load one that the document does not need.</para>
    /// <para><see cref="Fonts.EmbeddedFontHandle.EmbeddingRestrictions"/> gives the same facts
    /// before anything is drawn. A save through <see cref="VellumPdf.Document.PdfDocument"/> alone
    /// has no diagnostics, so it reports nothing.</para>
    /// <para><b>Do not pass</b> such a font under a claim without the licence; a later major version
    /// refuses it.</para>
    /// </remarks>
    FontEmbeddingRestricted = 606,

    /// <summary>
    /// Text that holds a character of the Private Use Area (U+E000 to U+F8FF, U+F0000 to U+FFFFD,
    /// U+100000 to U+10FFFD) is drawn with no <see cref="Elements.TextRun.ActualText"/>, and the
    /// document claims PDF/A-2a, which asks for one (ISO 19005-2, 6.2.11.7.3). One item per element
    /// and character; <see cref="LayoutDiagnostic.Count"/> counts the strings drawn that hold it.
    /// The message quotes the string of the first one, cut after 40.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused: the file is written, and does not comply without the entry.</b> This is
    /// an error, so <see cref="Document.StrictDiagnostics"/> refuses the save, from <c>Save</c>,
    /// <c>SaveAsync</c> and the signing calls. Give the character a <see cref="Elements.TextRun"/>
    /// with <see cref="Elements.TextRun.ActualText"/>. An index term and a table cell, list item or
    /// band given as a string take none; use runs where the element takes them.
    /// <para>Two places refuse such text before this report: a <see cref="Elements.Preformatted"/>
    /// block, and a style with <see cref="Core.TextStyle.FallbackFonts"/> drawing it without a
    /// replacement. A character in a Standard 14 font is not reported here: the font is not
    /// embedded, which <see cref="UnembeddedFont"/> says. A character the font has no glyph for is
    /// not reported here either: it is drawn as glyph 0, whose ToUnicode value is U+FFFD, and
    /// <see cref="NotdefGlyph"/> reports it. Text your renderer draws on the canvas itself is not
    /// read. An <c>ActualText</c> your renderer opens on the canvas round a built-in renderer is
    /// not read either, so the text is still reported.</para>
    /// <para><b>Do not pass</b> such a character under PDF/A-2a without a replacement; version 3.0
    /// will refuse it.</para>
    /// </remarks>
    PrivateUseWithoutActualText = 607,

    /// <summary>
    /// A link in the <see cref="Core.TextStyle.LinkUri"/> of a table cell, of
    /// <see cref="Elements.Table.TableElement.DefaultCellStyle"/> or of a running band was not
    /// written, because the document's conformance is PDF/UA-1, where an untagged link breaks ISO
    /// 14289-1, 7.18.5. <see cref="LayoutDiagnostic.Count"/> is the number of links not written:
    /// the lines of the table's cells that would have carried one, or, for a band, the pages it was
    /// drawn on.
    /// </summary>
    /// <remarks>
    /// The text is drawn, and only the link is left out, as it was before cells and bands wrote
    /// links. It is reported once per table element and once per band kind. <b>Strict mode refuses
    /// it.</b> A link in a paragraph, heading or list item is written whatever the conformance, and
    /// is not reported here. <b>Do not pass</b> a link to a cell or band of a PDF/UA-1 document; a
    /// later major version refuses it where the style is set.
    /// </remarks>
    LinkNotWritten = 701,

    /// <summary>
    /// A <see cref="Elements.Heading"/> whose tag would be the first heading of a PDF/UA-1 document
    /// without being H1, or would descend more than one level below the heading before it. The
    /// message names the heading's text, cut after 40 characters, its level and the tag, and the
    /// clause is <c>ISO 14289-1:2014, 7.4.2</c>. The item's element is the heading, and
    /// <see cref="LayoutDiagnostic.Count"/> is 1.
    /// </summary>
    /// <remarks>
    /// <b>Strict mode refuses it.</b> The save writes the file as the levels say, and veraPDF
    /// refuses that file under its UA-1 rule 7.4.2-1. Only a document whose
    /// <see cref="Document.Conformance"/> is <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>
    /// is read. PDF/A-2a has no such rule, so it reports nothing. The headings read are the ones
    /// added with <see cref="Document.Add(Elements.Heading)"/>, in the order added; a heading
    /// holds no other element and no element holds one, so a list, a table, a running band, an
    /// anchored block, a note block and a generated table of contents contribute none. The tag is
    /// the one <see cref="Elements.Heading.Level"/> gives: levels 0 to 4 are <c>H1</c> to
    /// <c>H5</c>, and every other level, negative ones included, is <c>H6</c>. Each heading is
    /// compared with the tag of the one before it, whether or not that one was reported, so
    /// <c>H3, H1, H3</c> reports the first and the last. Moving to a shallower level, or repeating
    /// one, is allowed. A document whose <see cref="Document.HeadingNumbering"/> is set is refused
    /// by the save before any layout for the same two defects, with
    /// <see cref="InvalidOperationException"/>, so this item is not reached for it.
    /// <b>Do not give a PDF/UA-1 document a first heading below level 0, or a tag more than one level below the previous heading's tag (every level from 5 up, and every negative level, is H6)</b>; a later major version refuses it.
    /// </remarks>
    HeadingLevelNotAllowedByPdfUa = 702,

    /// <summary>
    /// A run of elements that asked to stay with the element after it, by
    /// <c>KeepWithNext</c>, was placed without that request, because the group of elements did not
    /// hold together on a page of its own, or the run already started at the top of a page, where
    /// moving it would leave that page empty. The element is the first of the run, and
    /// <see cref="LayoutDiagnostic.PageNumber"/> the page that element's first piece is placed
    /// on, after its own keep-together or line count has moved it.
    /// </summary>
    /// <remarks>
    /// Nothing the caller wrote is lost, so this is a warning and strict mode saves. When this
    /// request conflicts with a keep-together or a line count, this one is dropped and the other
    /// holds. The drawing pass reports it, and a pass that only measures reports nothing.
    /// </remarks>
    KeepWithNextRelaxed = 801,

    /// <summary>
    /// An element that asked to stay whole, by <c>KeepTogether</c>, was split across pages because
    /// it did not fit on an empty page, or because it already started at the top of one, where
    /// moving it gains nothing. <see cref="LayoutDiagnostic.PageNumber"/> is the page the element
    /// starts on.
    /// </summary>
    /// <remarks>
    /// Nothing the caller wrote is lost, so this is a warning and strict mode saves. An element
    /// that was moved to the next page, or that fitted where it stood, reports nothing.
    /// </remarks>
    KeepTogetherRelaxed = 802,

    /// <summary>
    /// A paragraph that set <c>MinLinesBeforeBreak</c> or <c>MinLinesAfterBreak</c> was split where
    /// the page ended, because no break inside it leaves that many lines on both sides, and it
    /// already started at the top of a page. <see cref="LayoutDiagnostic.PageNumber"/> is the page
    /// of the first such split. Each further split of the same paragraph adds to
    /// <see cref="LayoutDiagnostic.Count"/>.
    /// </summary>
    /// <remarks>
    /// Nothing the caller wrote is lost, so this is a warning and strict mode saves. A paragraph
    /// that was moved to the next page to meet the counts reports nothing.
    /// </remarks>
    MinLinesRelaxed = 803,

    /// <summary>
    /// The save dropped reports because the channel holds at most 1,000 distinct items.
    /// <see cref="LayoutDiagnostic.Count"/> is the number of occurrences dropped, not the number of
    /// subjects.
    /// </summary>
    /// <remarks>
    /// It is the last item, and present only when something was dropped. It is a warning, but
    /// strict mode still refuses a save whose dropped reports included an error.
    /// </remarks>
    DiagnosticsDropped = 901,
}
